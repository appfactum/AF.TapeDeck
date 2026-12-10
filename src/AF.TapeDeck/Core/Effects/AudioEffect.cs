using NAudio.Wave;

namespace AF.TapeDeck.Core.Effects;

/// <summary>
/// Abstrakte Basis aller Audioeffekte. Trennt zwei Lebensdauern sauber:
/// Die Effekt-Instanz selbst (Einstellungen, Ereignisse) lebt so lange wie
/// der Player; der eigentliche DSP-Prozessor hängt vom Format des Titels ab
/// (Abtastrate, Kanäle) und wird bei jedem Titelwechsel über
/// <see cref="Attach"/> neu erzeugt. Einstellungen bleiben so über
/// Titelwechsel hinweg erhalten. Ereignisse werden synchron im Thread des
/// Aufrufers ausgelöst.
/// </summary>
public abstract class AudioEffect
{
    private readonly List<EffectParameter> parameters = [];

    /// <summary>
    /// Initialisiert den Effekt.
    /// </summary>
    /// <param name="name">Anzeigename.</param>
    /// <param name="description">Optionaler Hinweis, z. B. "nur Stereo".</param>
    protected AudioEffect(string name, string? description = null)
    {
        Name = name;
        Description = description;
    }

    /// <summary>Anzeigename des Effekts.</summary>
    public string Name { get; }

    /// <summary>Optionaler Hinweis zur Nutzung (oder <c>null</c>).</summary>
    public string? Description { get; }

    /// <summary>Alle einstellbaren Parameter in Anzeige-Reihenfolge.</summary>
    public IReadOnlyList<EffectParameter> Parameters => parameters;

    /// <summary>
    /// Schaltet den Effekt zu oder ab (ausgeschaltet = Bypass ohne Rechenaufwand).
    /// </summary>
    public bool Enabled
    {
        get;
        set
        {
            if (field == value)
            {
                return;
            }

            field = value;
            ApplySettings();
            EnabledChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>Wird ausgelöst, nachdem sich <see cref="Enabled"/> geändert hat.</summary>
    public event EventHandler? EnabledChanged;

    /// <summary>
    /// Registriert einen Parameter; jede Wertänderung wird automatisch an den
    /// aktiven Prozessor übertragen.
    /// </summary>
    /// <returns>Der registrierte Parameter.</returns>
    protected EffectParameter AddParameter(string name, float minimum, float maximum, float step, float defaultValue, Func<float, string> format)
    {
        var parameter = new EffectParameter(name, minimum, maximum, step, defaultValue, format);
        parameter.Changed += (_, _) => ApplySettings();
        parameters.Add(parameter);
        return parameter;
    }

    /// <summary>
    /// Formatiert einen Anteil 0..1 als Prozentangabe.
    /// </summary>
    /// <param name="value">Anteil 0..1.</param>
    /// <returns>Z. B. "35 %".</returns>
    protected static string FormatPercent(float value) => $"{value * 100f:0} %";

    /// <summary>
    /// Erzeugt den Prozessor für das Format der Quelle, überträgt die
    /// aktuellen Einstellungen und liefert ihn als nächstes Kettenglied.
    /// </summary>
    /// <param name="source">Vorgelagertes Kettenglied.</param>
    /// <returns>Der neue Prozessor.</returns>
    internal abstract ISampleProvider Attach(ISampleProvider source);

    /// <summary>Löst die Verbindung zum Prozessor (beim Entladen eines Titels).</summary>
    internal abstract void Detach();

    /// <summary>Leert den internen Zustand des Prozessors (nach Stop/Spulen).</summary>
    internal abstract void ResetState();

    /// <summary>Überträgt alle Einstellungen auf den aktiven Prozessor (sofern vorhanden).</summary>
    protected abstract void ApplySettings();
}
