using System.Windows.Media;

namespace AF.TapeDeck.Infrastructure;

/// <summary>
/// Farben der Kassetten: Jedes Mixtape erhält anhand seines Namens eine feste
/// Farbe aus einer kleinen 80er-Palette. Dieselbe Farbe erscheint auf dem
/// Rücken im Regal, auf dem Farbband der Kassette im Deck und auf der
/// Einlegekarte. Die Pinsel werden einmalig erzeugt und eingefroren
/// (threadsicher, keine Änderungsverfolgung, keine Allokation je Abfrage).
/// </summary>
public static class CassetteColors
{
    /// <summary>Palette (Blau, Rot, Gold, Grün, Violett, Orange, Türkis).</summary>
    private static readonly Color[] Palette =
    [
        Color.FromRgb(0x27, 0x57, 0xBE), // Blau
        Color.FromRgb(0xC0, 0x39, 0x2B), // Rot
        Color.FromRgb(0xD4, 0xA0, 0x17), // Gold
        Color.FromRgb(0x2E, 0x8B, 0x57), // Grün
        Color.FromRgb(0x8E, 0x44, 0xAD), // Violett
        Color.FromRgb(0xE6, 0x7E, 0x22), // Orange
        Color.FromRgb(0x16, 0xA5, 0xB8)  // Türkis
    ];

    /// <summary>Eingefrorene Pinsel passend zur Palette.</summary>
    private static readonly SolidColorBrush[] Brushes = createBrushes();

    /// <summary>Farbe einer Kassette ohne Namen (neue, ungespeicherte Kassette).</summary>
    public static Color Default => Palette[0];

    /// <summary>
    /// Liefert die Farbe einer Kassette anhand ihres Namens (Dateiname ohne
    /// Erweiterung). Leerer Name ergibt <see cref="Default"/>.
    /// </summary>
    /// <param name="name">Name des Mixtapes bzw. Tapes.</param>
    /// <returns>Kassettenfarbe.</returns>
    /// <example><c>CassetteColors.ForName("Summer 86")</c> liefert bei jedem Programmstart dieselbe Farbe.</example>
    public static Color ForName(string? name) => Palette[indexOf(name)];

    /// <summary>
    /// Liefert den (eingefrorenen) Pinsel einer Kassette anhand ihres Namens.
    /// </summary>
    /// <param name="name">Name des Mixtapes bzw. Tapes.</param>
    /// <returns>Gemeinsam genutzter Pinsel.</returns>
    public static SolidColorBrush BrushForName(string? name) => Brushes[indexOf(name)];

    /// <summary>
    /// Ermittelt den Paletten-Index. Verwendet einen stabilen Hash
    /// (string.GetHashCode ist je Prozess zufällig) – so behält jedes Mixtape
    /// über Programmstarts hinweg seine Farbe.
    /// </summary>
    /// <param name="name">Name oder <c>null</c>.</param>
    /// <returns>Index in der Palette.</returns>
    private static int indexOf(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return 0;
        }

        int hash = 17;
        foreach (char character in name)
        {
            hash = unchecked(hash * 31 + character);
        }

        return (hash & int.MaxValue) % Palette.Length;
    }

    /// <summary>
    /// Erzeugt die eingefrorenen Pinsel der Palette.
    /// </summary>
    /// <returns>Ein Pinsel je Palettenfarbe.</returns>
    private static SolidColorBrush[] createBrushes()
    {
        var brushes = new SolidColorBrush[Palette.Length];
        for (int index = 0; index < Palette.Length; index++)
        {
            brushes[index] = new SolidColorBrush(Palette[index]);
            brushes[index].Freeze();
        }

        return brushes;
    }
}
