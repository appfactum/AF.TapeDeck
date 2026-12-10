using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace AF.TapeDeck.Infrastructure;

/// <summary>
/// Farbe der LED-Anzeigen.
/// </summary>
public enum LedColor
{
    /// <summary>Blau (Standard).</summary>
    Blue,

    /// <summary>Rot.</summary>
    Red,

    /// <summary>Grün.</summary>
    Green
}

/// <summary>
/// Verwaltet das LED-Farbschema aller WPF-Oberflächen. Beim Umschalten werden
/// die LED-Ressourcen (Farbe, Ein-/Aus-Pinsel, Spitzenwert, Glimmen) in den
/// Anwendungsressourcen ersetzt; da sie überall per DynamicResource
/// referenziert werden, übernehmen alle Anzeigen die Farbe sofort. Die Wahl
/// wird in %AppData%\AF.TapeDeck\display.json gespeichert und beim
/// Programmstart mit <see cref="Restore"/> wiederhergestellt.
/// </summary>
public static class LedColorScheme
{
    /// <summary>
    /// Deckkraft nicht aktiver LEDs (0x80 = 50 %): Sie treten dadurch dezent
    /// hinter den leuchtenden zurück, bleiben aber als Segmente erkennbar.
    /// </summary>
    private const byte OffAlpha = 0x80;

    /// <summary>Aktuelles Farbschema.</summary>
    public static LedColor Current { get; private set; } = LedColor.Blue;

    /// <summary>Das Farbschema hat sich geändert.</summary>
    public static event EventHandler? CurrentChanged;

    /// <summary>
    /// Stellt das zuletzt gewählte Farbschema wieder her (beim Programmstart,
    /// vor dem Anzeigen des ersten Fensters aufrufen).
    /// </summary>
    public static void Restore() => apply(DisplaySettingsStore.Load().LedColor);

    /// <summary>
    /// Schaltet das Farbschema um und speichert die Wahl.
    /// </summary>
    /// <param name="color">Neue LED-Farbe.</param>
    public static void Select(LedColor color)
    {
        if (color == Current)
        {
            return;
        }

        apply(color);
        DisplaySettingsStore.Update(settings => settings.LedColor = color);
    }

    /// <summary>
    /// Liefert die Leuchtfarbe eines Schemas (z. B. für die Farbpunkte).
    /// </summary>
    /// <param name="color">LED-Farbe.</param>
    /// <returns>Leuchtfarbe.</returns>
    public static Color GetOnColor(LedColor color) => getPalette(color).On;

    /// <summary>
    /// Ersetzt die LED-Ressourcen in den Anwendungsressourcen.
    /// </summary>
    /// <param name="color">LED-Farbe.</param>
    private static void apply(LedColor color)
    {
        (Color on, Color off, Color peak) = getPalette(color);
        ResourceDictionary resources = Application.Current.Resources;

        var glow = new DropShadowEffect { Color = on, BlurRadius = 9, ShadowDepth = 0, Opacity = 0.85 };
        glow.Freeze();

        resources["LedColor"] = on;
        resources["LedOnBrush"] = frozenBrush(on);
        resources["LedOffBrush"] = frozenBrush(off);
        resources["LedPeakBrush"] = frozenBrush(peak);
        resources["LedGlow"] = glow;

        Current = color;
        CurrentChanged?.Invoke(null, EventArgs.Empty);
    }

    /// <summary>
    /// Farbwerte je Schema: Leuchtfarbe, unbeleuchtetes Segment, Spitzenwert.
    /// </summary>
    /// <param name="color">LED-Farbe.</param>
    /// <returns>Farbtripel.</returns>
    private static (Color On, Color Off, Color Peak) getPalette(LedColor color) => color switch
    {
        LedColor.Red => (Color.FromRgb(0xFF, 0x3B, 0x30), Color.FromArgb(OffAlpha, 0x3A, 0x0E, 0x0C), Color.FromRgb(0xFF, 0xC8, 0xC0)),
        LedColor.Green => (Color.FromRgb(0x3D, 0xFF, 0x6E), Color.FromArgb(OffAlpha, 0x0C, 0x33, 0x16), Color.FromRgb(0xC8, 0xFF, 0xD6)),
        _ => (Color.FromRgb(0x48, 0xC8, 0xFF), Color.FromArgb(OffAlpha, 0x0E, 0x2A, 0x3A), Color.FromRgb(0xC8, 0xF0, 0xFF))
    };

    /// <summary>
    /// Erzeugt einen eingefrorenen Pinsel.
    /// </summary>
    /// <param name="color">Farbe.</param>
    /// <returns>Pinsel.</returns>
    private static SolidColorBrush frozenBrush(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }
}
