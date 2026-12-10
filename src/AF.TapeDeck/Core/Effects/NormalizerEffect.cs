using NAudio.Wave;
using AF.TapeDeck.Core.Dsp;

namespace AF.TapeDeck.Core.Effects;

/// <summary>
/// Adaptive Lautstärke-Normalisierung: gleicht unterschiedlich laute Titel
/// in Echtzeit an (ohne Voranalyse). Besitzt keine Parameter – nur Ein/Aus.
/// </summary>
public sealed class NormalizerEffect : AudioEffect
{
    /// <summary>Aktiver Prozessor des geladenen Titels.</summary>
    private NormalizerSampleProvider? processor;

    /// <summary>
    /// Erstellt den Effekt.
    /// </summary>
    public NormalizerEffect() : base("Normalize volume")
    {
    }

    /// <inheritdoc/>
    internal override ISampleProvider Attach(ISampleProvider source)
    {
        processor = new NormalizerSampleProvider(source);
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
        if (processor is null || processor.Enabled == Enabled)
        {
            return;
        }

        // Beim Umschalten die Messung frisch beginnen
        processor.Reset();
        processor.Enabled = Enabled;
    }
}
