using NAudio.Wave;

namespace AF.TapeDeck.Core.Dsp;

/// <summary>
/// Echo-/Hall-Prozessor mit Ringpuffer (Delay-Line) und Rückkopplung.
/// Der Puffer wird einmalig in maximaler Größe angelegt – keine Allokationen
/// während der Wiedergabe (GC-frei, konstanter Speicher).
/// </summary>
internal sealed class EchoSampleProvider : ISampleProvider
{
    /// <summary>Maximal einstellbare Verzögerung in Millisekunden.</summary>
    public const float MaxDelayMs = 1000f;

    private readonly ISampleProvider source;

    /// <summary>Ringpuffer in Interleaved-Anordnung (alle Kanäle verschachtelt).</summary>
    private readonly float[] delayBuffer;

    private readonly int channels;

    /// <summary>Aktuelle Schreib-/Leseposition im Ringpuffer.</summary>
    private int position;

    /// <summary>Wirksame Länge der Delay-Line in Interleaved-Samples (volatile: wird vom UI-Thread geändert).</summary>
    private volatile int delaySamples;

    /// <inheritdoc/>
    public WaveFormat WaveFormat => source.WaveFormat;

    /// <summary>Schaltet den Effekt ein oder aus (Bypass ohne Signalveränderung).</summary>
    public bool Enabled { get; set; }

    /// <summary>
    /// Verzögerungszeit in Millisekunden (1–1000). Der Setter begrenzt den Wert
    /// und berechnet die Pufferlänge direkt neu (C#-14-'field').
    /// </summary>
    public float DelayMs
    {
        get;
        set
        {
            field = Math.Clamp(value, 1f, MaxDelayMs);
            // Interleaved-Länge = Frames * Kanalanzahl (mindestens ein Frame)
            int frames = (int)(field / 1000f * WaveFormat.SampleRate);
            delaySamples = Math.Max(channels, frames * channels);
        }
    }

    /// <summary>Rückkopplungsanteil 0..0,95 – je höher, desto länger der Nachklang.</summary>
    public float Feedback { get; set => field = Math.Clamp(value, 0f, 0.95f); }

    /// <summary>Effektanteil 0..1 (Lautstärke des Echos relativ zum Original).</summary>
    public float Mix { get; set => field = Math.Clamp(value, 0f, 1f); }

    /// <summary>
    /// Erstellt den Prozessor und legt den Ringpuffer einmalig in Maximalgröße an.
    /// </summary>
    /// <param name="source">Vorgelagerter Sample-Lieferant.</param>
    public EchoSampleProvider(ISampleProvider source)
    {
        this.source = source;
        channels = source.WaveFormat.Channels;

        int maxFrames = (int)(MaxDelayMs / 1000f * source.WaveFormat.SampleRate) + 1;
        delayBuffer = new float[maxFrames * channels];

        DelayMs = 300f;
        Feedback = 0.4f;
        Mix = 0.35f;
    }

    /// <inheritdoc/>
    public int Read(float[] buffer, int offset, int count)
    {
        int samplesRead = source.Read(buffer, offset, count);

        // Bypass: Signal unverändert durchreichen
        if (!Enabled || samplesRead == 0)
        {
            return samplesRead;
        }

        // Parameter einmalig lokal kopieren (konsistent für den gesamten Block)
        int length = delaySamples;
        float feedback = Feedback;
        float mix = Mix;

        // Falls die Verzögerung verkürzt wurde, Position in den gültigen Bereich holen
        if (position >= length)
        {
            position = 0;
        }

        for (int i = 0; i < samplesRead; i++)
        {
            float input = buffer[offset + i];
            float delayed = delayBuffer[position];

            // Rückkopplung: Das Echo wandert erneut (leiser) in die Delay-Line
            delayBuffer[position] = input + delayed * feedback;

            // Ausgabe = Original + gewichtetes Echo
            buffer[offset + i] = input + delayed * mix;

            if (++position >= length)
            {
                position = 0;
            }
        }

        return samplesRead;
    }

    /// <summary>
    /// Leert die Delay-Line (nach Stop oder Positionssprung).
    /// </summary>
    public void Reset()
    {
        Array.Clear(delayBuffer);
        position = 0;
    }
}
