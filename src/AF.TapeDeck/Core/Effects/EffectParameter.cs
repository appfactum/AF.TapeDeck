namespace AF.TapeDeck.Core.Effects;

/// <summary>
/// Ein einstellbarer Effektparameter mit Wertebereich, Schrittweite und
/// Formatierung. Die Beschreibung ist bewusst UI-neutral: Eine Oberfläche
/// kann daraus selbstständig passende Regler erzeugen, ein Skript setzt
/// einfach <see cref="Value"/>.
/// </summary>
public sealed class EffectParameter
{
    /// <summary>Formatiert einen Wert inklusive Einheit für die Anzeige.</summary>
    private readonly Func<float, string> format;

    /// <summary>
    /// Erstellt den Parameter (nur innerhalb der Effekt-Klassen).
    /// </summary>
    /// <param name="name">Anzeigename.</param>
    /// <param name="minimum">Kleinster Wert.</param>
    /// <param name="maximum">Größter Wert.</param>
    /// <param name="step">Sinnvolle Schrittweite (z. B. für Regler).</param>
    /// <param name="defaultValue">Startwert.</param>
    /// <param name="format">Formatierung inklusive Einheit.</param>
    internal EffectParameter(string name, float minimum, float maximum, float step, float defaultValue, Func<float, string> format)
    {
        Name = name;
        Minimum = minimum;
        Maximum = maximum;
        Step = step;
        this.format = format;
        DefaultValue = Math.Clamp(defaultValue, minimum, maximum);
        Value = DefaultValue;
    }

    /// <summary>Anzeigename des Parameters.</summary>
    public string Name { get; }

    /// <summary>Kleinster zulässiger Wert.</summary>
    public float Minimum { get; }

    /// <summary>Größter zulässiger Wert.</summary>
    public float Maximum { get; }

    /// <summary>Empfohlene Schrittweite.</summary>
    public float Step { get; }

    /// <summary>Startwert des Parameters.</summary>
    public float DefaultValue { get; }

    /// <summary>
    /// Aktueller Wert; wird auf [Minimum, Maximum] begrenzt. Nur echte
    /// Änderungen lösen <see cref="Changed"/> aus (verhindert Rückkopplungen
    /// zwischen Logik und gebundener Oberfläche).
    /// </summary>
    public float Value
    {
        get;
        set
        {
            float clamped = Math.Clamp(value, Minimum, Maximum);
            if (clamped == field)
            {
                return;
            }

            field = clamped;
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>Aktueller Wert, formatiert inklusive Einheit (z. B. "300 ms").</summary>
    public string FormattedValue => format(Value);

    /// <summary>Wird ausgelöst, nachdem sich <see cref="Value"/> geändert hat.</summary>
    public event EventHandler? Changed;

    /// <summary>
    /// Setzt den Parameter auf seinen Startwert zurück.
    /// </summary>
    public void ResetToDefault() => Value = DefaultValue;
}
