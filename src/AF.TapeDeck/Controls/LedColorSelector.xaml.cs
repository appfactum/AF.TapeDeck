using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using AF.TapeDeck.Infrastructure;

namespace AF.TapeDeck.Controls;

/// <summary>
/// Wahl der LED-Farbe über drei Farbpunkte (Rot, Grün, Blau). Der aktive
/// Punkt wird mit Ring und Glimmen hervorgehoben. Die Umschaltung und
/// Speicherung übernimmt <see cref="LedColorScheme"/>; mehrere Wähler
/// (z. B. in verschiedenen Fenstern) bleiben über dessen Ereignis synchron.
/// </summary>
public partial class LedColorSelector : UserControl
{
    /// <summary>Ring um den aktiven Farbpunkt.</summary>
    private static readonly Brush ActiveRingBrush = createFrozenBrush(Color.FromRgb(0xB4, 0xB9, 0xC2));

    /// <summary>
    /// Erstellt den Wähler; die Punkte zeigen jeweils ihre Leuchtfarbe.
    /// </summary>
    public LedColorSelector()
    {
        InitializeComponent();

        redDot.Background = createFrozenBrush(LedColorScheme.GetOnColor(LedColor.Red));
        greenDot.Background = createFrozenBrush(LedColorScheme.GetOnColor(LedColor.Green));
        blueDot.Background = createFrozenBrush(LedColorScheme.GetOnColor(LedColor.Blue));

        // Statisches Ereignis nur abonnieren, solange das Steuerelement angezeigt wird (kein Speicherleck)
        Loaded += (_, _) =>
        {
            LedColorScheme.CurrentChanged += onSchemeChanged;
            refresh();
        };
        Unloaded += (_, _) => LedColorScheme.CurrentChanged -= onSchemeChanged;
    }

    private void onRedClicked(object sender, RoutedEventArgs e) => LedColorScheme.Select(LedColor.Red);

    private void onGreenClicked(object sender, RoutedEventArgs e) => LedColorScheme.Select(LedColor.Green);

    private void onBlueClicked(object sender, RoutedEventArgs e) => LedColorScheme.Select(LedColor.Blue);

    private void onSchemeChanged(object? sender, EventArgs e) => refresh();

    /// <summary>
    /// Hebt den aktiven Farbpunkt hervor.
    /// </summary>
    private void refresh()
    {
        markDot(redDot, LedColorScheme.Current == LedColor.Red, LedColor.Red);
        markDot(greenDot, LedColorScheme.Current == LedColor.Green, LedColor.Green);
        markDot(blueDot, LedColorScheme.Current == LedColor.Blue, LedColor.Blue);
    }

    /// <summary>
    /// Setzt Ring, Glimmen und Aktiv-Markierung eines Farbpunkts.
    /// </summary>
    /// <param name="dot">Farbpunkt.</param>
    /// <param name="isActive">True für den aktiven Punkt.</param>
    /// <param name="color">Farbe des Punkts.</param>
    private static void markDot(Button dot, bool isActive, LedColor color)
    {
        dot.BorderBrush = isActive ? ActiveRingBrush : Brushes.Transparent;
        dot.Tag = isActive ? "Active" : null;
        dot.Effect = isActive
            ? new DropShadowEffect { Color = LedColorScheme.GetOnColor(color), BlurRadius = 8, ShadowDepth = 0, Opacity = 0.9 }
            : null;
    }

    /// <summary>
    /// Erzeugt einen eingefrorenen Pinsel.
    /// </summary>
    /// <param name="color">Farbe.</param>
    /// <returns>Pinsel.</returns>
    private static SolidColorBrush createFrozenBrush(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }
}
