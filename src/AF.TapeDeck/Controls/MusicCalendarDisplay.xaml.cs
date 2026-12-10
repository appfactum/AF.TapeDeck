using System.Windows.Controls;
using System.Windows.Input;
using AF.TapeDeck.ViewModels;

namespace AF.TapeDeck.Controls;

/// <summary>
/// Musikkalender im LED-Display: 5×5-Matrix der Titelnummern mit
/// gedimmten, leuchtenden und blinkenden Positionen (DataContext:
/// <see cref="MusicCalendarViewModel"/>). Der Code-Behind übernimmt nur das
/// Blättern per Mausrad.
/// </summary>
public partial class MusicCalendarDisplay : UserControl
{
    /// <summary>
    /// Erstellt die Anzeige.
    /// </summary>
    public MusicCalendarDisplay()
    {
        InitializeComponent();
    }

    /// <summary>
    /// Mausrad: bei mehr als 25 Titeln blockweise blättern (nach unten = nächster Block).
    /// </summary>
    private void onPreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (DataContext is MusicCalendarViewModel calendar && calendar.IsOver)
        {
            calendar.ScrollPages(e.Delta > 0 ? -1 : 1);
            e.Handled = true;
        }
    }
}
