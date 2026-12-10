using NAudio.Wave;
using AF.TapeDeck.Core.Dsp;

namespace AF.TapeDeck.Core.Effects;

/// <summary>
/// Ereignisdaten für die Änderung eines Equalizer-Bandes.
/// </summary>
/// <param name="band">Index des geänderten Bandes.</param>
/// <param name="gainDb">Neue Verstärkung in dB.</param>
public sealed class EqualizerBandEventArgs(int band, float gainDb) : EventArgs
{
    /// <summary>Index des geänderten Bandes (0 = tiefstes Band).</summary>
    public int Band { get; } = band;

    /// <summary>Neue Verstärkung in dB.</summary>
    public float GainDb { get; } = gainDb;
}

/// <summary>
/// Grafischer Equalizer mit derselben Bandaufteilung wie der
/// Spectrum-Analyzer. Verwaltet zusätzlich die Klangprofile: Manuelle
/// Änderungen einzelner Bänder schalten <see cref="PresetName"/> automatisch
/// auf <see cref="CustomPresetName"/> – diese Logik liegt bewusst hier und
/// nicht in der Oberfläche.
/// </summary>
public sealed class EqualizerEffect : AudioEffect
{
    /// <summary>Profilname nach manuellen Eingriffen.</summary>
    public const string CustomPresetName = "Custom";

    /// <summary>Name des neutralen Profils (alle Bänder 0 dB).</summary>
    public const string NeutralPresetName = EqualizerPresets.NeutralName;

    /// <summary>Maximale Anhebung/Absenkung je Band in dB.</summary>
    public const float MaxGainDb = EqualizerSampleProvider.MaxGainDb;

    /// <summary>Eingestellte Verstärkung je Band in dB.</summary>
    private readonly float[] gainsDb;

    /// <summary>Nominelle Mittenfrequenzen je Band.</summary>
    private readonly float[] centerFrequencies;

    /// <summary>Aktiver Prozessor des geladenen Titels.</summary>
    private EqualizerSampleProvider? processor;

    /// <summary>True, solange ein Profil angewendet wird (unterdrückt "Benutzerdefiniert").</summary>
    private bool applyingPreset;

    /// <summary>
    /// Erstellt den Equalizer mit neutraler Einstellung.
    /// </summary>
    /// <param name="bandCount">Anzahl der Bänder (identisch zum Spectrum-Analyzer).</param>
    public EqualizerEffect(int bandCount) : base("Equalizer")
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(bandCount, 1);
        BandCount = bandCount;
        gainsDb = new float[bandCount];

        // Nominelle Mitten (für 44,1/48 kHz identisch, da Obergrenze 16 kHz)
        float[] edges = FrequencyBands.ComputeEdges(bandCount, 22050f);
        centerFrequencies = new float[bandCount];
        for (int band = 0; band < bandCount; band++)
        {
            centerFrequencies[band] = FrequencyBands.CenterFrequency(edges[band], edges[band + 1]);
        }
    }

    /// <summary>Namen aller vordefinierten Profile.</summary>
    public static IReadOnlyList<string> PresetNames { get; } = [.. EqualizerPresets.All.Select(static preset => preset.Name)];

    /// <summary>Anzahl der Frequenzbänder.</summary>
    public int BandCount { get; }

    /// <summary>Mittenfrequenz je Band in Hz.</summary>
    public IReadOnlyList<float> CenterFrequencies => centerFrequencies;

    /// <summary>
    /// Name des aktiven Profils oder <see cref="CustomPresetName"/> nach
    /// manuellen Änderungen.
    /// </summary>
    public string PresetName
    {
        get;
        private set
        {
            if (field == value)
            {
                return;
            }

            field = value;
            PresetChanged?.Invoke(this, EventArgs.Empty);
        }
    } = NeutralPresetName;

    /// <summary>Wird ausgelöst, nachdem sich die Verstärkung eines Bandes geändert hat.</summary>
    public event EventHandler<EqualizerBandEventArgs>? BandGainChanged;

    /// <summary>Wird ausgelöst, nachdem sich <see cref="PresetName"/> geändert hat.</summary>
    public event EventHandler? PresetChanged;

    /// <summary>
    /// Liefert die Verstärkung eines Bandes.
    /// </summary>
    /// <param name="band">Bandindex.</param>
    /// <returns>Verstärkung in dB.</returns>
    public float GetGain(int band) => gainsDb[band];

    /// <summary>
    /// Setzt die Verstärkung eines Bandes (begrenzt auf ±<see cref="MaxGainDb"/>).
    /// </summary>
    /// <param name="band">Bandindex.</param>
    /// <param name="gainDb">Verstärkung in dB.</param>
    public void SetGain(int band, float gainDb)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(band);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(band, BandCount);

        float clamped = Math.Clamp(gainDb, -MaxGainDb, MaxGainDb);
        if (clamped == gainsDb[band])
        {
            return;
        }

        gainsDb[band] = clamped;
        processor?.SetGain(band, clamped);
        BandGainChanged?.Invoke(this, new EqualizerBandEventArgs(band, clamped));

        // Manuelle Eingriffe machen aus dem Profil ein benutzerdefiniertes
        if (!applyingPreset)
        {
            PresetName = CustomPresetName;
        }
    }

    /// <summary>
    /// Wendet ein vordefiniertes Profil an.
    /// </summary>
    /// <param name="presetName">Name aus <see cref="PresetNames"/>.</param>
    /// <returns>True, wenn das Profil existiert und angewendet wurde.</returns>
    public bool ApplyPreset(string presetName)
    {
        if (!EqualizerPresets.TryGet(presetName, out float[] presetGains))
        {
            return false;
        }

        applyingPreset = true;
        try
        {
            for (int band = 0; band < BandCount; band++)
            {
                SetGain(band, band < presetGains.Length ? presetGains[band] : 0f);
            }
        }
        finally
        {
            applyingPreset = false;
        }

        PresetName = presetName;
        return true;
    }

    /// <inheritdoc/>
    internal override ISampleProvider Attach(ISampleProvider source)
    {
        processor = new EqualizerSampleProvider(source, BandCount);
        ApplySettings();
        return processor;
    }

    /// <inheritdoc/>
    internal override void Detach() => processor = null;

    /// <inheritdoc/>
    internal override void ResetState() => processor?.Reset();

    /// <inheritdoc/>
    protected override void ApplySettings()
    {
        if (processor is null)
        {
            return;
        }

        for (int band = 0; band < BandCount; band++)
        {
            processor.SetGain(band, gainsDb[band]);
        }

        processor.Enabled = Enabled;
    }
}
