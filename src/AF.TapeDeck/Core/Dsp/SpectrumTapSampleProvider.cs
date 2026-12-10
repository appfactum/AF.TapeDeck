using NAudio.Dsp;
using NAudio.Wave;

namespace AF.TapeDeck.Core.Dsp;

/// <summary>
/// Transparenter Abgriff am Ende der Signalkette: reicht das Signal unverändert
/// durch und sammelt eine Mono-Mischung im Ringpuffer. Die FFT läuft erst auf
/// Anforderung (<see cref="ComputeBands"/>) außerhalb des Audiopfads.
/// </summary>
internal sealed class SpectrumTapSampleProvider : ISampleProvider
{
    /// <summary>FFT-Größe (2^11 = 2048 Samples).</summary>
    private const int FftLength = 2048;

    /// <summary>Zweierlogarithmus der FFT-Größe.</summary>
    private const int FftExponent = 11;

    /// <summary>Untere Grenze des dB-Anzeigebereichs.</summary>
    private const float MinDb = -60f;

    private readonly ISampleProvider source;
    private readonly int channels;
    private readonly int bandCount;
    private readonly float[] sampleRing = new float[FftLength];
    private int ringPosition;

    /// <summary>Summe der quadrierten Samples links bzw. rechts seit der letzten Abfrage (für RMS).</summary>
    private double sumSquaresLeft;
    private double sumSquaresRight;

    /// <summary>Höchster Betrag links bzw. rechts seit der letzten Abfrage.</summary>
    private float peakLeft;
    private float peakRight;

    /// <summary>Anzahl der seit der letzten Abfrage gemessenen Frames.</summary>
    private int levelFrames;

    /// <summary>Schützt Ringpuffer und Pegelsummen (Audio-Thread schreibt, Analyse liest).</summary>
    private readonly Lock ringLock = new();

    private readonly float[] window = new float[FftLength];
    private readonly Complex[] fftWorkspace = new Complex[FftLength];
    private readonly int[] bandStartBin;
    private readonly int[] bandEndBin;

    /// <inheritdoc/>
    public WaveFormat WaveFormat => source.WaveFormat;

    /// <summary>
    /// Erstellt den Abgriff, berechnet Fenster und Bin-Zuordnung der Bänder.
    /// </summary>
    /// <param name="source">Vorgelagerter Sample-Lieferant.</param>
    /// <param name="bandCount">Anzahl der Frequenzbänder.</param>
    public SpectrumTapSampleProvider(ISampleProvider source, int bandCount)
    {
        this.source = source;
        this.bandCount = bandCount;
        channels = source.WaveFormat.Channels;

        // Hann-Fenster einmalig vorberechnen
        for (int i = 0; i < FftLength; i++)
        {
            window[i] = 0.5f * (1f - MathF.Cos(2f * MathF.PI * i / (FftLength - 1)));
        }

        // Bandgrenzen aus der gemeinsamen Definition (identisch mit dem Equalizer)
        float nyquist = source.WaveFormat.SampleRate / 2f;
        float[] edges = FrequencyBands.ComputeEdges(bandCount, nyquist);
        int usableBins = FftLength / 2;

        bandStartBin = new int[bandCount];
        bandEndBin = new int[bandCount];

        for (int band = 0; band < bandCount; band++)
        {
            int startBin = Math.Clamp((int)(edges[band] / nyquist * usableBins), 1, usableBins - 1);
            int endBin = Math.Clamp((int)(edges[band + 1] / nyquist * usableBins), startBin + 1, usableBins);

            bandStartBin[band] = startBin;
            bandEndBin[band] = endBin;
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

        int frames = samplesRead / channels;

        // Bei Mono-Quellen zeigen beide Kanäle des VU-Meters denselben Pegel
        int rightChannel = channels > 1 ? 1 : 0;

        // Mono-Mischung in den Ringpuffer schreiben und nebenbei die Kanalpegel messen
        lock (ringLock)
        {
            for (int frame = 0; frame < frames; frame++)
            {
                float sum = 0f;
                int baseIndex = offset + frame * channels;
                for (int channel = 0; channel < channels; channel++)
                {
                    float sample = buffer[baseIndex + channel];
                    sum += sample;

                    if (channel == 0)
                    {
                        sumSquaresLeft += sample * sample;
                        peakLeft = MathF.Max(peakLeft, MathF.Abs(sample));
                    }

                    if (channel == rightChannel)
                    {
                        sumSquaresRight += sample * sample;
                        peakRight = MathF.Max(peakRight, MathF.Abs(sample));
                    }
                }

                sampleRing[ringPosition] = sum / channels;
                if (++ringPosition >= FftLength)
                {
                    ringPosition = 0;
                }
            }

            levelFrames += frames;
        }

        return samplesRead;
    }

    /// <summary>
    /// Liefert RMS und Spitzenwert je Kanal seit der letzten Abfrage und setzt
    /// die Messung zurück (für das VU-Meter; Aufruf je Anzeigebild).
    /// </summary>
    /// <returns>Kanalpegel als lineare Amplituden (0..1).</returns>
    public ChannelLevels ReadChannelLevels()
    {
        lock (ringLock)
        {
            ChannelLevels levels = levelFrames == 0
                ? default
                : new ChannelLevels(
                    (float)Math.Sqrt(sumSquaresLeft / levelFrames),
                    (float)Math.Sqrt(sumSquaresRight / levelFrames),
                    peakLeft,
                    peakRight);

            sumSquaresLeft = 0;
            sumSquaresRight = 0;
            peakLeft = 0;
            peakRight = 0;
            levelFrames = 0;
            return levels;
        }
    }

    /// <summary>
    /// Berechnet das aktuelle Spektrum und schreibt je Band einen normierten
    /// Pegel (0..1 entsprechend -60..0 dB) in das Zielarray.
    /// </summary>
    /// <param name="destination">Zielarray mit genau bandCount Elementen.</param>
    public void ComputeBands(float[] destination)
    {
        if (destination.Length != bandCount)
        {
            throw new ArgumentException($"Exactly {bandCount} bands are expected.", nameof(destination));
        }

        // Zeitlich geordnet und gefenstert in den FFT-Arbeitsspeicher kopieren
        lock (ringLock)
        {
            int readPosition = ringPosition;
            for (int i = 0; i < FftLength; i++)
            {
                fftWorkspace[i].X = sampleRing[readPosition] * window[i];
                fftWorkspace[i].Y = 0f;
                if (++readPosition >= FftLength)
                {
                    readPosition = 0;
                }
            }
        }

        FastFourierTransform.FFT(true, FftExponent, fftWorkspace);

        for (int band = 0; band < bandCount; band++)
        {
            // Größte Amplitude im Band (Wurzel erst nach der Maximumsuche)
            float maxMagnitude = 0f;
            for (int bin = bandStartBin[band]; bin < bandEndBin[band]; bin++)
            {
                float re = fftWorkspace[bin].X;
                float im = fftWorkspace[bin].Y;
                float magnitude = re * re + im * im;
                if (magnitude > maxMagnitude)
                {
                    maxMagnitude = magnitude;
                }
            }

            // Korrektur: 2 (einseitiges Spektrum) / 0,5 (Hann-Fenstergewinn) = 4
            float amplitude = 4f * MathF.Sqrt(maxMagnitude);
            float db = 20f * MathF.Log10(MathF.Max(amplitude, 1e-10f));
            destination[band] = Math.Clamp((db - MinDb) / -MinDb, 0f, 1f);
        }
    }
}

/// <summary>
/// Kanalpegel eines Messintervalls als lineare Amplituden (0..1).
/// </summary>
/// <param name="RmsLeft">Effektivwert links.</param>
/// <param name="RmsRight">Effektivwert rechts.</param>
/// <param name="PeakLeft">Spitzenwert links.</param>
/// <param name="PeakRight">Spitzenwert rechts.</param>
internal readonly record struct ChannelLevels(float RmsLeft, float RmsRight, float PeakLeft, float PeakRight);
