using NAudio.Wave;
using AF.TapeDeck.Core.Dsp;

namespace AF.TapeDeck.Core.Effects;

/// <summary>
/// Flanger-Effekt: LFO-modulierte Kurzzeitverzögerung ("Düsenjet"-Klang).
/// </summary>
public sealed class FlangerEffect : AudioEffect
{
    /// <summary>Aktiver Prozessor des geladenen Titels.</summary>
    private FlangerSampleProvider? processor;

    /// <summary>
    /// Erstellt den Effekt mit Standardwerten.
    /// </summary>
    public FlangerEffect() : base("Flanger")
    {
        Rate = AddParameter("Rate", 0.05f, 2f, 0.01f, 0.25f, static v => $"{v:0.00} Hz");
        Depth = AddParameter("Depth", 0.1f, FlangerSampleProvider.MaxDepthMs, 0.1f, 2f, static v => $"{v:0.0} ms");
        Mix = AddParameter("Mix", 0f, 1f, 0.01f, 0.5f, FormatPercent);
    }

    /// <summary>LFO-Geschwindigkeit in Hertz.</summary>
    public EffectParameter Rate { get; }

    /// <summary>Modulationstiefe in Millisekunden.</summary>
    public EffectParameter Depth { get; }

    /// <summary>Effektanteil 0..1.</summary>
    public EffectParameter Mix { get; }

    /// <inheritdoc/>
    internal override ISampleProvider Attach(ISampleProvider source)
    {
        processor = new FlangerSampleProvider(source);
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

        processor.RateHz = Rate.Value;
        processor.DepthMs = Depth.Value;
        processor.Mix = Mix.Value;
        processor.Enabled = Enabled;
    }
}
