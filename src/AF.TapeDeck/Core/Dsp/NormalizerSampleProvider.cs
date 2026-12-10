using NAudio.Wave;

namespace AF.TapeDeck.Core.Dsp;

/// <summary>
/// Adaptive Lautstärke-Normalisierung (Automatic Gain Control): fortlaufende
/// RMS-Messung, sanfte Gain-Nachführung auf eine Ziellautheit und ein weicher
/// Begrenzer gegen Übersteuerung. Keine Allokationen im Audiopfad.
/// </summary>
internal sealed class NormalizerSampleProvider : ISampleProvider
{
    /// <summary>Ziellautheit in dBFS (RMS).</summary>
    private const float TargetRmsDb = -16f;

    /// <summary>Maximale Anhebung in dB.</summary>
    private const float MaxGainDb = 18f;

    /// <summary>Maximale Absenkung in dB.</summary>
    private const float MinGainDb = -18f;

    /// <summary>Zeitfenster der RMS-Messung in Sekunden.</summary>
    private const float RmsWindowSeconds = 1.5f;

    /// <summary>Zeitkonstante für das Absenken (schnell).</summary>
    private const float AttackSeconds = 0.3f;

    /// <summary>Zeitkonstante für das Anheben (langsam, verhindert "Pumpen").</summary>
    private const float ReleaseSeconds = 3.0f;

    /// <summary>Ab diesem Betrag greift der weiche Begrenzer.</summary>
    private const float LimiterThreshold = 0.95f;

    private readonly ISampleProvider source;
    private readonly float targetRms;
    private readonly float maxGain;
    private readonly float minGain;
    private readonly float rmsCoefficient;
    private readonly float attackCoefficient;
    private readonly float releaseCoefficient;

    /// <summary>Gleitender Mittelwert der quadrierten Samples.</summary>
    private float meanSquare;

    /// <summary>Aktuell wirksame Verstärkung.</summary>
    private float currentGain = 1f;

    /// <inheritdoc/>
    public WaveFormat WaveFormat => source.WaveFormat;

    /// <summary>Schaltet die Normalisierung ein oder aus.</summary>
    public bool Enabled { get; set; }

    /// <summary>
    /// Erstellt den Prozessor und berechnet alle Koeffizienten einmalig.
    /// </summary>
    /// <param name="source">Vorgelagerter Sample-Lieferant.</param>
    public NormalizerSampleProvider(ISampleProvider source)
    {
        this.source = source;

        targetRms = dbToLinear(TargetRmsDb);
        maxGain = dbToLinear(MaxGainDb);
        minGain = dbToLinear(MinGainDb);

        // Einpolige Glättung: coeff = 1 - e^(-1 / (tau * Samplerate)), bezogen auf Interleaved-Samples
        float samplesPerSecond = source.WaveFormat.SampleRate * source.WaveFormat.Channels;
        rmsCoefficient = 1f - MathF.Exp(-1f / (RmsWindowSeconds * samplesPerSecond));
        attackCoefficient = 1f - MathF.Exp(-1f / (AttackSeconds * samplesPerSecond));
        releaseCoefficient = 1f - MathF.Exp(-1f / (ReleaseSeconds * samplesPerSecond));

        meanSquare = targetRms * targetRms;
    }

    /// <inheritdoc/>
    public int Read(float[] buffer, int offset, int count)
    {
        int samplesRead = source.Read(buffer, offset, count);

        if (!Enabled || samplesRead == 0)
        {
            return samplesRead;
        }

        for (int i = 0; i < samplesRead; i++)
        {
            float input = buffer[offset + i];

            meanSquare += (input * input - meanSquare) * rmsCoefficient;
            float rms = MathF.Sqrt(meanSquare);

            // Bei (nahezu) Stille den Gain halten, statt auf Maximum hochzulaufen
            float desiredGain = rms > 1e-4f
                ? Math.Clamp(targetRms / rms, minGain, maxGain)
                : currentGain;

            // Absenken schnell, Anheben langsam
            float coefficient = desiredGain < currentGain ? attackCoefficient : releaseCoefficient;
            currentGain += (desiredGain - currentGain) * coefficient;

            buffer[offset + i] = softClip(input * currentGain);
        }

        return samplesRead;
    }

    /// <summary>
    /// Setzt Messung und Verstärkung auf den Startzustand zurück.
    /// </summary>
    public void Reset()
    {
        meanSquare = targetRms * targetRms;
        currentGain = 1f;
    }

    /// <summary>
    /// Weicher Begrenzer: oberhalb der Schwelle per Tanh gestaucht, garantiert innerhalb ±1,0.
    /// </summary>
    /// <param name="sample">Zu begrenzendes Sample.</param>
    /// <returns>Das begrenzte Sample.</returns>
    private static float softClip(float sample)
    {
        float magnitude = MathF.Abs(sample);
        if (magnitude <= LimiterThreshold)
        {
            return sample;
        }

        float headroom = 1f - LimiterThreshold;
        float limited = LimiterThreshold + headroom * MathF.Tanh((magnitude - LimiterThreshold) / headroom);
        return MathF.CopySign(limited, sample);
    }

    /// <summary>
    /// Rechnet Dezibel in einen linearen Faktor um.
    /// </summary>
    /// <param name="db">Wert in Dezibel.</param>
    /// <returns>Linearer Faktor.</returns>
    private static float dbToLinear(float db) => MathF.Pow(10f, db / 20f);
}
