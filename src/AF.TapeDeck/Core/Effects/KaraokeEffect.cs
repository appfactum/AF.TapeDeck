using NAudio.Wave;
using AF.TapeDeck.Core.Dsp;

namespace AF.TapeDeck.Core.Effects;

/// <summary>
/// Karaoke-Effekt (Gesangsunterdrückung per Center-Cancellation). Muss als
/// erstes Glied der Kette auf dem Originalsignal arbeiten; wirkt nur bei
/// Stereomaterial.
/// </summary>
public sealed class KaraokeEffect : AudioEffect
{
    /// <summary>Aktiver Prozessor des geladenen Titels.</summary>
    private KaraokeSampleProvider? processor;

    /// <summary>
    /// Erstellt den Effekt mit Standardwerten.
    /// </summary>
    public KaraokeEffect() : base("Karaoke", "stereo only")
    {
        BassCutoff = AddParameter("Keep bass", 40f, 400f, 1f, 150f, static v => $"{v:0} Hz");
        Strength = AddParameter("Strength", 0f, 1f, 0.01f, 1f, FormatPercent);
    }

    /// <summary>Grenzfrequenz des Bass-Erhalts in Hz.</summary>
    public EffectParameter BassCutoff { get; }

    /// <summary>Effektstärke 0..1.</summary>
    public EffectParameter Strength { get; }

    /// <inheritdoc/>
    internal override ISampleProvider Attach(ISampleProvider source)
    {
        processor = new KaraokeSampleProvider(source);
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

        processor.BassCutoffHz = BassCutoff.Value;
        processor.Mix = Strength.Value;
        processor.Enabled = Enabled;
    }
}
