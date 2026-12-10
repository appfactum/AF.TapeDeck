using System.Windows;
using System.Windows.Controls;
using AF.TapeDeck.Infrastructure;

namespace AF.TapeDeck.Controls;

/// <summary>
/// Wahl der Pegelanzeige über zwei LED-Tasten ("SPEC" / "VU"). Umschaltung
/// und Speicherung übernimmt <see cref="AnalyzerView"/>; mehrere Wähler
/// bleiben über dessen Ereignis synchron.
/// </summary>
public partial class AnalyzerViewSelector : UserControl
{
    /// <summary>
    /// Erstellt den Wähler.
    /// </summary>
    public AnalyzerViewSelector()
    {
        InitializeComponent();

        // Statisches Ereignis nur abonnieren, solange das Steuerelement angezeigt wird (kein Speicherleck)
        Loaded += (_, _) =>
        {
            AnalyzerView.CurrentChanged += onViewChanged;
            refresh();
        };
        Unloaded += (_, _) => AnalyzerView.CurrentChanged -= onViewChanged;
    }

    private void onSpectrumClicked(object sender, RoutedEventArgs e) => AnalyzerView.Select(AnalyzerViewMode.Spectrum);

    private void onVuMeterClicked(object sender, RoutedEventArgs e) => AnalyzerView.Select(AnalyzerViewMode.VuMeter);

    private void onViewChanged(object? sender, EventArgs e) => refresh();

    /// <summary>
    /// Lässt die Taste der aktiven Anzeige leuchten.
    /// </summary>
    private void refresh()
    {
        spectrumKey.Tag = AnalyzerView.Current == AnalyzerViewMode.Spectrum ? "Active" : null;
        vuMeterKey.Tag = AnalyzerView.Current == AnalyzerViewMode.VuMeter ? "Active" : null;
    }
}
