using NAudio.Wave;

namespace AF.TapeDeck.Core.Dsp;

/// <summary>
/// Flanger-Prozessor: Eine sehr kurze, per Sinus-LFO modulierte Verzögerung
/// wird dem Original beigemischt (wandernde Kammfilterung). Pro Kanal ein
/// kleiner Ringpuffer, einmalig angelegt – keine Allokationen im Audiopfad.
/// </summary>
internal sealed class FlangerSampleProvider : ISampleProvider
{
    /// <summary>Feste Grundverzögerung in Millisekunden.</summary>
    private const float BaseDelayMs = 1.0f;

    /// <summary>Maximal einstellbare Modulationstiefe in Millisekunden.</summary>
    public const float MaxDepthMs = 5f;

    private readonly ISampleProvider source;

    /// <summary>Ein Ringpuffer je Kanal.</summary>
    private readonly float[][] delayBuffers;

    private readonly int bufferLength;
    private readonly int channels;

    /// <summary>Gemeinsame Schreibposition aller Kanalpuffer (in Frames).</summary>
    private int writeIndex;

    /// <summary>Aktuelle Phase des LFO in Radiant.</summary>
    private double lfoPhase;

    /// <inheritdoc/>
    public WaveFormat WaveFormat => source.WaveFormat;

    /// <summary>Schaltet den Effekt ein oder aus (Bypass ohne Signalveränderung).</summary>
    public bool Enabled { get; set; }

    /// <summary>LFO-Geschwindigkeit in Hertz (0,01–5).</summary>
    public float RateHz { get; set => field = Math.Clamp(value, 0.01f, 5f); }

    /// <summary>Modulationstiefe in Millisekunden (0,1–5).</summary>
    public float DepthMs { get; set => field = Math.Clamp(value, 0.1f, MaxDepthMs); }

    /// <summary>Effektanteil 0..1.</summary>
    public float Mix { get; set => field = Math.Clamp(value, 0f, 1f); }

    /// <summary>
    /// Erstellt den Prozessor und reserviert die Kanalpuffer.
    /// </summary>
    /// <param name="source">Vorgelagerter Sample-Lieferant.</param>
    public FlangerSampleProvider(ISampleProvider source)
    {
        this.source = source;
        channels = source.WaveFormat.Channels;

        // Grundverzögerung + maximale Tiefe + Reserve für die Interpolation
        bufferLength = (int)((BaseDelayMs + MaxDepthMs) / 1000f * source.WaveFormat.SampleRate) + 4;
        delayBuffers = new float[channels][];
        for (int channel = 0; channel < channels; channel++)
        {
            delayBuffers[channel] = new float[bufferLength];
        }

        RateHz = 0.25f;
        DepthMs = 2.0f;
        Mix = 0.5f;
    }

    /// <inheritdoc/>
    public int Read(float[] buffer, int offset, int count)
    {
        int samplesRead = source.Read(buffer, offset, count);

        if (!Enabled || samplesRead == 0)
        {
            return samplesRead;
        }

        int sampleRate = WaveFormat.SampleRate;

        // Parameter einmalig lokal kopieren
        double phaseIncrement = 2.0 * Math.PI * RateHz / sampleRate;
        float baseFrames = BaseDelayMs / 1000f * sampleRate;
        float depthFrames = DepthMs / 1000f * sampleRate;
        float mix = Mix;

        int frames = samplesRead / channels;

        for (int frame = 0; frame < frames; frame++)
        {
            // LFO auf 0..1 abbilden und Phase weiterdrehen
            float lfo = (float)(0.5 * (1.0 + Math.Sin(lfoPhase)));
            lfoPhase += phaseIncrement;
            if (lfoPhase > 2.0 * Math.PI)
            {
                lfoPhase -= 2.0 * Math.PI;
            }

            float delayFrames = baseFrames + depthFrames * lfo;

            // Leseposition mit Nachkommaanteil (lineare Interpolation)
            float readPosition = writeIndex - delayFrames;
            if (readPosition < 0)
            {
                readPosition += bufferLength;
            }

            int indexA = (int)readPosition;
            float fraction = readPosition - indexA;
            int indexB = indexA + 1 == bufferLength ? 0 : indexA + 1;

            for (int channel = 0; channel < channels; channel++)
            {
                float[] delayLine = delayBuffers[channel];
                int sampleIndex = offset + frame * channels + channel;
                float input = buffer[sampleIndex];

                float delayed = delayLine[indexA] + (delayLine[indexB] - delayLine[indexA]) * fraction;
                delayLine[writeIndex] = input;
                buffer[sampleIndex] = input + delayed * mix;
            }

            if (++writeIndex >= bufferLength)
            {
                writeIndex = 0;
            }
        }

        return samplesRead;
    }

    /// <summary>
    /// Leert die Delay-Lines und setzt den LFO zurück.
    /// </summary>
    public void Reset()
    {
        foreach (float[] delayLine in delayBuffers)
        {
            Array.Clear(delayLine);
        }

        writeIndex = 0;
        lfoPhase = 0.0;
    }
}
