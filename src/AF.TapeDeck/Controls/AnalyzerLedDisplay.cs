using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using AF.TapeDeck.Core.Analysis;
using AF.TapeDeck.Infrastructure;

namespace AF.TapeDeck.Controls;

/// <summary>
/// Pegelanzeige, die je nach <see cref="AnalyzerView"/> den Spektrum-Analyzer
/// oder das VU-Meter zeigt. Beide Anzeigen nutzen denselben Analyzer; die
/// jeweils unsichtbare wird nicht gezeichnet.
/// </summary>
public sealed class AnalyzerLedDisplay : Grid
{
    /// <summary>Bezeichnet die Eigenschaft <see cref="Analyzer"/>.</summary>
    public static readonly DependencyProperty AnalyzerProperty =
        DependencyProperty.Register(nameof(Analyzer), typeof(SpectrumAnalyzer), typeof(AnalyzerLedDisplay), new PropertyMetadata(null));

    /// <summary>Bezeichnet die Eigenschaft <see cref="SegmentCount"/>.</summary>
    public static readonly DependencyProperty SegmentCountProperty =
        DependencyProperty.Register(nameof(SegmentCount), typeof(int), typeof(AnalyzerLedDisplay), new PropertyMetadata(16));

    private readonly SpectrumLedDisplay spectrum = new();
    private readonly VuMeterLedDisplay vuMeter = new();

    /// <summary>
    /// Erstellt die Anzeige und reicht Analyzer und Segmentzahl an das Spektrum weiter.
    /// </summary>
    public AnalyzerLedDisplay()
    {
        spectrum.SetBinding(SpectrumLedDisplay.AnalyzerProperty, new Binding(nameof(Analyzer)) { Source = this });
        spectrum.SetBinding(SpectrumLedDisplay.SegmentCountProperty, new Binding(nameof(SegmentCount)) { Source = this });
        vuMeter.SetBinding(VuMeterLedDisplay.AnalyzerProperty, new Binding(nameof(Analyzer)) { Source = this });

        Children.Add(spectrum);
        Children.Add(vuMeter);
        updateView();

        // Statisches Ereignis nur abonnieren, solange die Anzeige sichtbar im Baum ist (kein Speicherleck)
        Loaded += (_, _) =>
        {
            AnalyzerView.CurrentChanged += onViewChanged;
            updateView();
        };
        Unloaded += (_, _) => AnalyzerView.CurrentChanged -= onViewChanged;
    }

    /// <summary>Darzustellender Analyzer.</summary>
    public SpectrumAnalyzer? Analyzer
    {
        get => (SpectrumAnalyzer?)GetValue(AnalyzerProperty);
        set => SetValue(AnalyzerProperty, value);
    }

    /// <summary>Anzahl der LED-Segmente je Spektrum-Säule.</summary>
    public int SegmentCount
    {
        get => (int)GetValue(SegmentCountProperty);
        set => SetValue(SegmentCountProperty, value);
    }

    private void onViewChanged(object? sender, EventArgs e) => updateView();

    /// <summary>
    /// Zeigt die gewählte Anzeige und blendet die andere aus.
    /// </summary>
    private void updateView()
    {
        bool showVuMeter = AnalyzerView.Current == AnalyzerViewMode.VuMeter;
        spectrum.Visibility = showVuMeter ? Visibility.Collapsed : Visibility.Visible;
        vuMeter.Visibility = showVuMeter ? Visibility.Visible : Visibility.Collapsed;
    }
}
