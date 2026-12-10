using NAudio.Wave;
using AF.TapeDeck.Core.Dsp;

namespace AF.TapeDeck.Core.Effects;

/// <summary>
/// Echo-/Hall-Effekt: kurze Verzögerung mit hoher Rückkopplung klingt
/// hallartig, lange Verzögerung erzeugt deutliche Echos.
/// </summary>
public sealed class EchoEffect : AudioEffect
{
    /// <summary>Aktiver Prozessor des geladenen Titels.</summary>
    private EchoSampleProvider? processor;

    /// <summary>
    /// Erstellt den Effekt mit Standardwerten.
    /// </summary>
    public EchoEffect() : base("Echo / Reverb")
    {
        Delay = AddParameter("Delay", 1f, EchoSampleProvider.MaxDelayMs, 1f, 300f, static v => $"{v:0} ms");
        Feedback = AddParameter("Feedback", 0f, 0.95f, 0.01f, 0.4f, FormatPercent);
        Mix = AddParameter("Mix", 0f, 1f, 0.01f, 0.35f, FormatPercent);
    }

    /// <summary>Verzögerungszeit in Millisekunden.</summary>
    public EffectParameter Delay { get; }

    /// <summary>Rückkopplungsanteil 0..0,95.</summary>
    public EffectParameter Feedback { get; }

    /// <summary>Effektanteil 0..1.</summary>
    public EffectParameter Mix { get; }

    /// <inheritdoc/>
    internal override ISampleProvider Attach(ISampleProvider source)
    {
        processor = new EchoSampleProvider(source);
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

        processor.DelayMs = Delay.Value;
        processor.Feedback = Feedback.Value;
        processor.Mix = Mix.Value;
        processor.Enabled = Enabled;
    }
}
