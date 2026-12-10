using NAudio.Dsp;
using NAudio.Wave;

namespace AF.TapeDeck.Core.Dsp;

/// <summary>
/// Karaoke-Prozessor (Center-Cancellation): Die Kanaldifferenz L−R löscht
/// mittig gemischten Gesang aus; der Tiefbass der Monosumme wird per
/// Tiefpass zurückgemischt. Mono-Quellen werden unverändert durchgereicht.
/// </summary>
internal sealed class KaraokeSampleProvider : ISampleProvider
{
    /// <summary>Güte des Bass-Tiefpasses (0,707 = Butterworth).</summary>
    private const float FilterQ = 0.707f;

    private readonly ISampleProvider source;
    private readonly int channels;
    private readonly int sampleRate;

    /// <summary>Tiefpass, der den Bassanteil der Monosumme zurückgewinnt.</summary>
    private BiQuadFilter bassFilter;

    /// <summary>Zuletzt auf den Filter angewendete Grenzfrequenz (Abgleich im Audio-Thread).</summary>
    private float appliedCutoffHz;

    /// <inheritdoc/>
    public WaveFormat WaveFormat => source.WaveFormat;

    /// <summary>Schaltet den Effekt ein oder aus.</summary>
    public bool Enabled { get; set; }

    /// <summary>Grenzfrequenz des Bass-Erhalts in Hz (40–400).</summary>
    public float BassCutoffHz { get; set => field = Math.Clamp(value, 40f, 400f); }

    /// <summary>Effektstärke 0..1 (Überblendung Original ↔ Karaoke).</summary>
    public float Mix { get; set => field = Math.Clamp(value, 0f, 1f); }

    /// <summary>
    /// Erstellt den Prozessor und initialisiert den Bass-Tiefpass.
    /// </summary>
    /// <param name="source">Vorgelagerter Sample-Lieferant.</param>
    public KaraokeSampleProvider(ISampleProvider source)
    {
        this.source = source;
        channels = source.WaveFormat.Channels;
        sampleRate = source.WaveFormat.SampleRate;

        BassCutoffHz = 150f;
        Mix = 1f;

        appliedCutoffHz = BassCutoffHz;
        bassFilter = BiQuadFilter.LowPassFilter(sampleRate, appliedCutoffHz, FilterQ);
    }

    /// <inheritdoc/>
    public int Read(float[] buffer, int offset, int count)
    {
        int samplesRead = source.Read(buffer, offset, count);

        // Mono hat keine Kanaldifferenz – Center-Cancellation ist dann unmöglich
        if (!Enabled || channels != 2 || samplesRead == 0)
        {
            return samplesRead;
        }

        // Geänderte Grenzfrequenz im Audio-Thread übernehmen (keine halb geschriebenen Koeffizienten)
        float cutoff = BassCutoffHz;
        if (cutoff != appliedCutoffHz)
        {
            appliedCutoffHz = cutoff;
            bassFilter.SetLowPassFilter(sampleRate, cutoff, FilterQ);
        }

        float mix = Mix;

        for (int i = 0; i < samplesRead; i += 2)
        {
            float left = buffer[offset + i];
            float right = buffer[offset + i + 1];

            // Seitensignal: Mittiges (Gesang) löscht sich aus
            float side = 0.5f * (left - right);

            // Bassanteil der Monosumme zurückgewinnen
            float bass = bassFilter.Transform(0.5f * (left + right));

            buffer[offset + i] = left * (1f - mix) + (side + bass) * mix;
            buffer[offset + i + 1] = right * (1f - mix) + (-side + bass) * mix;
        }

        return samplesRead;
    }

    /// <summary>
    /// Setzt den Filterzustand zurück (der BiQuad-Filter wird neu erzeugt).
    /// </summary>
    public void Reset()
    {
        bassFilter = BiQuadFilter.LowPassFilter(sampleRate, appliedCutoffHz, FilterQ);
    }
}
