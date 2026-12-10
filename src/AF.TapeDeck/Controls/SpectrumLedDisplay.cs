using System.Windows;
using System.Windows.Media;
using AF.TapeDeck.Core.Analysis;

namespace AF.TapeDeck.Controls;

/// <summary>
/// Spectrum-Analyzer als blaue LED-Segmentanzeige, wie in den
/// Equalizer-Geräten der späten 80er. Zeichnet je Band eine Säule aus
/// Segmenten (leuchtend, Peak-Segment hell, unbeleuchtet gedimmt). Die Farben
/// stammen aus dem LED-Farbschema (impliziter Stil im Theme). Die Werte
/// stammen fertig geglättet aus dem <see cref="SpectrumAnalyzer"/>; das
/// Element zeichnet nur. Rendering direkt per DrawingContext mit
/// eingefrorenen Pinseln – rund 300 Rechtecke 30-mal pro Sekunde sind so
/// sehr günstig.
/// </summary>
public sealed class SpectrumLedDisplay : FrameworkElement
{
    /// <summary>Bezeichnet die Eigenschaft <see cref="LitBrush"/>.</summary>
    public static readonly DependencyProperty LitBrushProperty =
        DependencyProperty.Register(nameof(LitBrush), typeof(Brush), typeof(SpectrumLedDisplay),
            new FrameworkPropertyMetadata(freeze(new SolidColorBrush(Color.FromRgb(0x48, 0xC8, 0xFF))), FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>Bezeichnet die Eigenschaft <see cref="PeakBrush"/>.</summary>
    public static readonly DependencyProperty PeakBrushProperty =
        DependencyProperty.Register(nameof(PeakBrush), typeof(Brush), typeof(SpectrumLedDisplay),
            new FrameworkPropertyMetadata(freeze(new SolidColorBrush(Color.FromRgb(0xC8, 0xF0, 0xFF))), FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>Bezeichnet die Eigenschaft <see cref="OffBrush"/>.</summary>
    public static readonly DependencyProperty OffBrushProperty =
        DependencyProperty.Register(nameof(OffBrush), typeof(Brush), typeof(SpectrumLedDisplay),
            new FrameworkPropertyMetadata(freeze(new SolidColorBrush(Color.FromArgb(0x80, 0x0B, 0x1E, 0x29))), FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>Bezeichnet die Eigenschaft <see cref="Analyzer"/>.</summary>
    public static readonly DependencyProperty AnalyzerProperty =
        DependencyProperty.Register(nameof(Analyzer), typeof(SpectrumAnalyzer), typeof(SpectrumLedDisplay),
            new PropertyMetadata(null, static (d, e) => ((SpectrumLedDisplay)d).onAnalyzerChanged(e)));

    /// <summary>Bezeichnet die Eigenschaft <see cref="SegmentCount"/>.</summary>
    public static readonly DependencyProperty SegmentCountProperty =
        DependencyProperty.Register(nameof(SegmentCount), typeof(int), typeof(SpectrumLedDisplay),
            new FrameworkPropertyMetadata(16, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>Farbe leuchtender Segmente (setzt der implizite Stil aus dem LED-Farbschema).</summary>
    public Brush LitBrush
    {
        get => (Brush)GetValue(LitBrushProperty);
        set => SetValue(LitBrushProperty, value);
    }

    /// <summary>Farbe des Spitzenwert-Segments.</summary>
    public Brush PeakBrush
    {
        get => (Brush)GetValue(PeakBrushProperty);
        set => SetValue(PeakBrushProperty, value);
    }

    /// <summary>Farbe unbeleuchteter Segmente.</summary>
    public Brush OffBrush
    {
        get => (Brush)GetValue(OffBrushProperty);
        set => SetValue(OffBrushProperty, value);
    }

    /// <summary>Darzustellender Analyzer.</summary>
    public SpectrumAnalyzer? Analyzer
    {
        get => (SpectrumAnalyzer?)GetValue(AnalyzerProperty);
        set => SetValue(AnalyzerProperty, value);
    }

    /// <summary>Anzahl der LED-Segmente je Säule.</summary>
    public int SegmentCount
    {
        get => (int)GetValue(SegmentCountProperty);
        set => SetValue(SegmentCountProperty, value);
    }

    /// <summary>
    /// Zeichnet alle Säulen.
    /// </summary>
    /// <param name="drawingContext">Zeichenkontext.</param>
    protected override void OnRender(DrawingContext drawingContext)
    {
        SpectrumAnalyzer? analyzer = Analyzer;
        int bandCount = analyzer?.BandCount ?? 20;
        int segments = Math.Max(1, SegmentCount);
        double width = ActualWidth;
        double height = ActualHeight;
        if (width <= 0 || height <= 0 || bandCount == 0)
        {
            return;
        }

        // Pinsel einmal je Bild lesen (Abhängigkeitseigenschaften nicht in der Schleife abfragen)
        Brush litBrush = LitBrush;
        Brush peakBrush = PeakBrush;
        Brush offBrush = OffBrush;

        double columnWidth = width / bandCount;
        double barWidth = columnWidth * 0.7;
        double segmentHeight = height / segments;
        double segmentGap = Math.Max(1, segmentHeight * 0.28);

        for (int band = 0; band < bandCount; band++)
        {
            double level = analyzer?.Levels[band] ?? 0;
            double peak = analyzer?.PeakLevels[band] ?? 0;
            int litSegments = (int)Math.Round(level * segments);
            int peakSegment = (int)Math.Round(peak * segments) - 1;
            double x = band * columnWidth + (columnWidth - barWidth) / 2;

            for (int segment = 0; segment < segments; segment++)
            {
                Brush brush = segment < litSegments ? litBrush
                    : segment == peakSegment ? peakBrush
                    : offBrush;

                double y = height - (segment + 1) * segmentHeight + segmentGap / 2;
                drawingContext.DrawRectangle(brush, null, new Rect(x, y, barWidth, segmentHeight - segmentGap));
            }
        }
    }

    /// <summary>
    /// Wechselt das Abonnement auf den neuen Analyzer.
    /// </summary>
    /// <param name="e">Alter und neuer Wert.</param>
    private void onAnalyzerChanged(DependencyPropertyChangedEventArgs e)
    {
        if (e.OldValue is SpectrumAnalyzer oldAnalyzer)
        {
            oldAnalyzer.LevelsUpdated -= onLevelsUpdated;
        }

        if (e.NewValue is SpectrumAnalyzer newAnalyzer)
        {
            newAnalyzer.LevelsUpdated += onLevelsUpdated;
        }

        InvalidateVisual();
    }

    /// <summary>
    /// Neue Pegel liegen vor (Ereignis kommt bereits im UI-Thread an); nur
    /// sichtbare Anzeigen werden neu gezeichnet (z. B. nicht bei aktivem VU-Meter).
    /// </summary>
    private void onLevelsUpdated(object? sender, EventArgs e)
    {
        if (IsVisible)
        {
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Friert einen Pinsel ein.
    /// </summary>
    /// <param name="brush">Pinsel.</param>
    /// <returns>Der eingefrorene Pinsel.</returns>
    private static Brush freeze(Brush brush)
    {
        brush.Freeze();
        return brush;
    }
}
