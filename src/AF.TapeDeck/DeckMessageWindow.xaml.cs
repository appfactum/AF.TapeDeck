using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace AF.TapeDeck;

/// <summary>
/// Art einer Meldung (bestimmt die Farbe der Statuslampe).
/// </summary>
public enum DeckMessageKind
{
    /// <summary>Hinweis – Lampe in der LED-Farbe des Displays.</summary>
    Info,

    /// <summary>Warnung – gelbe Lampe.</summary>
    Warning,

    /// <summary>Fehler – rote Lampe.</summary>
    Error
}

/// <summary>
/// Meldungsfenster im Look von AF.TAPEDECK (statt der Windows-MessageBox).
/// </summary>
public partial class DeckMessageWindow : Window
{
    /// <summary>Farbe der Warnlampe.</summary>
    private static readonly SolidColorBrush WarningBrush = createFrozen(Color.FromRgb(0xE8, 0xA8, 0x20));

    /// <summary>Farbe der Fehlerlampe.</summary>
    private static readonly SolidColorBrush ErrorBrush = createFrozen(Color.FromRgb(0xD0, 0x20, 0x20));

    /// <summary>
    /// Erstellt die Meldung.
    /// </summary>
    /// <param name="title">Titel (wird in Großbuchstaben angezeigt).</param>
    /// <param name="message">Nachricht.</param>
    /// <param name="kind">Art der Meldung.</param>
    public DeckMessageWindow(string title, string message, DeckMessageKind kind)
    {
        InitializeComponent();
        titleText.Text = title.ToUpperInvariant();
        messageText.Text = message;

        if (kind == DeckMessageKind.Info)
        {
            statusLamp.SetResourceReference(Shape.FillProperty, "LedOnBrush");
        }
        else
        {
            statusLamp.Fill = kind == DeckMessageKind.Warning ? WarningBrush : ErrorBrush;
        }
    }

    /// <summary>
    /// Rahmenloses Fenster: Ziehen an freien Flächen verschiebt die Meldung.
    /// </summary>
    private void onWindowMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed)
        {
            DragMove();
        }
    }

    /// <summary>
    /// Schließt die Meldung.
    /// </summary>
    private void onOkClicked(object sender, RoutedEventArgs e) => DialogResult = true;

    /// <summary>
    /// Erzeugt einen eingefrorenen Pinsel.
    /// </summary>
    /// <param name="color">Farbe.</param>
    /// <returns>Pinsel.</returns>
    private static SolidColorBrush createFrozen(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }
}

/// <summary>
/// Zeigt Meldungen im Look von AF.TAPEDECK an.
/// </summary>
/// <example>
/// <code>
/// DeckMessage.Show(this, "Stop the CD first", "Please stop playback and then press REC.", DeckMessageKind.Warning);
/// </code>
/// </example>
public static class DeckMessage
{
    /// <summary>
    /// Zeigt eine Meldung modal über dem Besitzerfenster (oder dem aktiven Fenster der Anwendung).
    /// </summary>
    /// <param name="owner">Besitzerfenster oder <c>null</c> für das aktive Fenster.</param>
    /// <param name="title">Titel.</param>
    /// <param name="message">Nachricht.</param>
    /// <param name="kind">Art der Meldung.</param>
    public static void Show(Window? owner, string title, string message, DeckMessageKind kind = DeckMessageKind.Info)
    {
        owner ??= Application.Current?.Windows.OfType<Window>().FirstOrDefault(static window => window.IsActive)
                  ?? Application.Current?.MainWindow;

        var window = new DeckMessageWindow(title, message, kind);
        if (owner is { IsVisible: true })
        {
            window.Owner = owner;
        }
        else
        {
            window.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        }

        window.ShowDialog();
    }
}
