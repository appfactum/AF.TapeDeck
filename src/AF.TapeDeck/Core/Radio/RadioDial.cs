namespace AF.TapeDeck.Core.Radio;

/// <summary>
/// Aufteilung der Senderskala des Tuners: Statt Frequenzen trägt sie
/// Genre-Bereiche; jeder Sender bekommt darin eine feste Stelle (aus seinem
/// Namen abgeleitet, damit er immer an derselben Stelle steht).
/// </summary>
/// <example>
/// <code>
/// double needle = RadioDial.PositionOf(station);   // 0 = ganz links, 1 = ganz rechts
/// foreach ((string label, double center) in RadioDial.Zones) { … }
/// </code>
/// </example>
public static class RadioDial
{
    /// <summary>Halbe Breite des Bereichs um die Mitte eines Genres, in der Sender verteilt werden.</summary>
    private const double ZoneSpread = 0.045;

    /// <summary>Beschriftung und Mitte (0..1) jedes Genre-Bereichs, von links nach rechts.</summary>
    public static IReadOnlyList<(string Label, double Center)> Zones { get; } =
    [
        ("POP", 0.08), ("ROCK", 0.215), ("NEWS · TALK", 0.35), ("JAZZ · SOUL", 0.49),
        ("CLASSICAL", 0.63), ("ELECTRONIC", 0.775), ("ALTERNATIVE", 0.915)
    ];

    /// <summary>
    /// Stelle eines Senders auf der Skala.
    /// </summary>
    /// <param name="station">Sender.</param>
    /// <returns>Position 0..1.</returns>
    public static double PositionOf(RadioStation station)
    {
        ArgumentNullException.ThrowIfNull(station);
        double center = Zones[(int)station.Genre].Center;

        // Stabiler Versatz aus dem Namen (string.GetHashCode ist je Programmstart verschieden)
        uint hash = 2166136261;
        foreach (char character in station.Name)
        {
            hash = (hash ^ char.ToUpperInvariant(character)) * 16777619;
        }

        double offset = (hash % 1000 / 999.0 * 2 - 1) * ZoneSpread;
        return Math.Clamp(center + offset, 0.02, 0.98);
    }
}
