using NAudio.Dsp;
using NAudio.Wave;

namespace AF.TapeDeck.Core.Dsp;

/// <summary>
/// Equalizer-Prozessor: Kaskade von Peaking-Filtern (BiQuad), je Band und
/// Kanal einer. Bandaufteilung aus <see cref="FrequencyBands"/> (identisch mit
/// dem Spectrum-Analyzer), Güte je Band aus der Bandbreite abgeleitet.
/// Neutrale Bänder werden übersprungen; keine Allokationen im Audiopfad.
/// </summary>
internal sealed class EqualizerSampleProvider : ISampleProvider
{
    /// <summary>Maximale Anhebung/Absenkung je Band in dB.</summary>
    public const float MaxGainDb = 12f;

    /// <summary>Unterhalb dieses Betrags gilt ein Band als neutral.</summary>
    private const float NeutralThresholdDb = 0.05f;

    private readonly ISampleProvider source;
    private readonly int channels;
    private readonly int sampleRate;
    private readonly int bandCount;
    private readonly float[] centerFrequencies;
    private readonly float[] bandQ;

    /// <summary>Peaking-Filter: erste Dimension Band, zweite Dimension Kanal.</summary>
    private readonly BiQuadFilter[][] filters;

    /// <summary>Vom Logik-Thread gewünschte Verstärkung je Band (float-Schreibzugriffe sind atomar).</summary>
    private readonly float[] targetGainsDb;

    /// <summary>Vom Audio-Thread zuletzt in Koeffizienten umgesetzte Verstärkung je Band.</summary>
    private readonly float[] appliedGainsDb;

    /// <inheritdoc/>
    public WaveFormat WaveFormat => source.WaveFormat;

    /// <summary>Schaltet den Equalizer ein oder aus.</summary>
    public bool Enabled { get; set; }

    /// <summary>
    /// Erstellt den Prozessor und legt alle Filter (Band × Kanal) einmalig an.
    /// </summary>
    /// <param name="source">Vorgelagerter Sample-Lieferant.</param>
    /// <param name="bandCount">Anzahl der Frequenzbänder.</param>
    public EqualizerSampleProvider(ISampleProvider source, int bandCount)
    {
        this.source = source;
        this.bandCount = bandCount;
        channels = source.WaveFormat.Channels;
        sampleRate = source.WaveFormat.SampleRate;

        centerFrequencies = new float[bandCount];
        bandQ = new float[bandCount];
        filters = new BiQuadFilter[bandCount][];
        targetGainsDb = new float[bandCount];
        appliedGainsDb = new float[bandCount];

        float[] edges = FrequencyBands.ComputeEdges(bandCount, sampleRate / 2f);

        for (int band = 0; band < bandCount; band++)
        {
            centerFrequencies[band] = FrequencyBands.CenterFrequency(edges[band], edges[band + 1]);

            // Q = fc / Bandbreite → benachbarte Bänder schließen nahtlos an
            bandQ[band] = centerFrequencies[band] / (edges[band + 1] - edges[band]);

            filters[band] = new BiQuadFilter[channels];
            for (int channel = 0; channel < channels; channel++)
            {
                filters[band][channel] = BiQuadFilter.PeakingEQ(sampleRate, centerFrequencies[band], bandQ[band], 0f);
            }
        }
    }

    /// <summary>
    /// Setzt die gewünschte Verstärkung eines Bandes; die Koeffizienten
    /// aktualisiert der Audio-Thread selbst zu Blockbeginn.
    /// </summary>
    /// <param name="band">Bandindex.</param>
    /// <param name="gainDb">Verstärkung in dB.</param>
    public void SetGain(int band, float gainDb)
    {
        if (band >= 0 && band < bandCount)
        {
            targetGainsDb[band] = Math.Clamp(gainDb, -MaxGainDb, MaxGainDb);
        }
    }

    /// <inheritdoc/>
    public int Read(float[] buffer, int offset, int count)
    {
        int samplesRead = source.Read(buffer, offset, count);
        if (samplesRead == 0)
        {
            return samplesRead;
        }

        // Geänderte Werte in Filterkoeffizienten umsetzen (Audio-Thread)
        for (int band = 0; band < bandCount; band++)
        {
            float target = targetGainsDb[band];
            if (target != appliedGainsDb[band])
            {
                appliedGainsDb[band] = target;
                for (int channel = 0; channel < channels; channel++)
                {
                    filters[band][channel].SetPeakingEq(sampleRate, centerFrequencies[band], bandQ[band], target);
                }
            }
        }

        if (!Enabled)
        {
            return samplesRead;
        }

        for (int band = 0; band < bandCount; band++)
        {
            // Neutrale Bänder überspringen
            if (MathF.Abs(appliedGainsDb[band]) < NeutralThresholdDb)
            {
                continue;
            }

            BiQuadFilter[] channelFilters = filters[band];
            int channel = 0;
            for (int i = 0; i < samplesRead; i++)
            {
                buffer[offset + i] = channelFilters[channel].Transform(buffer[offset + i]);
                if (++channel == channels)
                {
                    channel = 0;
                }
            }
        }

        return samplesRead;
    }

    /// <summary>
    /// Setzt den Zustand aller Filter zurück; die Verstärkungen bleiben erhalten.
    /// </summary>
    public void Reset()
    {
        for (int band = 0; band < bandCount; band++)
        {
            for (int channel = 0; channel < channels; channel++)
            {
                filters[band][channel] = BiQuadFilter.PeakingEQ(
                    sampleRate, centerFrequencies[band], bandQ[band], appliedGainsDb[band]);
            }
        }
    }
}
