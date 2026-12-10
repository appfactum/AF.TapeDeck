using System.Globalization;
using System.Windows;
using System.Windows.Media;
using AF.TapeDeck.Core.Analysis;

namespace AF.TapeDeck.Controls;

/// <summary>
/// VU-Meter als LED-Segmentanzeige: je ein waagerechter Balken für den linken
/// und rechten Kanal (Effektivwert), dazu ein Spitzenwert-Segment. Die
/// obersten Segmente ("roter Bereich") leuchten in der hellen Spitzenfarbe.
/// Die Werte stammen fertig geglättet aus dem <see cref="SpectrumAnalyzer"/>;
/// die Farben aus dem LED-Farbschema (impliziter Stil im Theme). Gezeichnet
/// wird direkt per DrawingContext mit eingefrorenen Pinseln.
/// </summary>
public sealed class VuMeterLedDisplay : FrameworkElement
{
    /// <summary>Breite der Kanalbeschriftung ("L"/"R") in Pixeln.</summary>
    private const double LabelWidth = 16;

    /// <summary>Maximale Höhe eines Kanalbalkens (bei hohen Anzeigeflächen wird zentriert).</summary>
    private const double MaxRowHeight = 26;

    /// <summary>Anteil der Skala, ab dem der "rote Bereich" beginnt.</summary>
    private const double HotZoneStart = 0.8;

    /// <summary>Schrift der Kanalbeschriftung.</summary>
    private static readonly Typeface LabelTypeface = new(new FontFamily("Consolas"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);

    /// <summary>Bezeichnet die Eigenschaft <see cref="Analyzer"/>.</summary>
    public static readonly DependencyProperty AnalyzerProperty =
        DependencyProperty.Register(nameof(Analyzer), typeof(SpectrumAnalyzer), typeof(VuMeterLedDisplay),
            new PropertyMetadata(null, static (d, e) => ((VuMeterLedDisplay)d).onAnalyzerChanged(e)));

    /// <summary>Bezeichnet die Eigenschaft <see cref="SegmentCount"/>.</summary>
    public static readonly DependencyProperty SegmentCountProperty =
        DependencyProperty.Register(nameof(SegmentCount), typeof(int), typeof(VuMeterLedDisplay),
            new FrameworkPropertyMetadata(32, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>Bezeichnet die Eigenschaft <see cref="LitBrush"/>.</summary>
    public static readonly DependencyProperty LitBrushProperty =
        DependencyProperty.Register(nameof(LitBrush), typeof(Brush), typeof(VuMeterLedDisplay),
            new FrameworkPropertyMetadata(Brushes.DeepSkyBlue, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>Bezeichnet die Eigenschaft <see cref="PeakBrush"/>.</summary>
    public static readonly DependencyProperty PeakBrushProperty =
        DependencyProperty.Register(nameof(PeakBrush), typeof(Brush), typeof(VuMeterLedDisplay),
            new FrameworkPropertyMetadata(Brushes.LightCyan, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>Bezeichnet die Eigenschaft <see cref="OffBrush"/>.</summary>
    public static readonly DependencyProperty OffBrushProperty =
        DependencyProperty.Register(nameof(OffBrush), typeof(Brush), typeof(VuMeterLedDisplay),
            new FrameworkPropertyMetadata(Brushes.Black, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>Darzustellender Analyzer.</summary>
    public SpectrumAnalyzer? Analyzer
    {
        get => (SpectrumAnalyzer?)GetValue(AnalyzerProperty);
        set => SetValue(AnalyzerProperty, value);
    }

    /// <summary>Anzahl der LED-Segmente je Kanal.</summary>
    public int SegmentCount
    {
        get => (int)GetValue(SegmentCountProperty);
        set => SetValue(SegmentCountProperty, value);
    }

    /// <summary>Farbe leuchtender Segmente.</summary>
    public Brush LitBrush
    {
        get => (Brush)GetValue(LitBrushProperty);
        set => SetValue(LitBrushProperty, value);
    }

    /// <summary>Farbe des Spitzenwerts und des "roten Bereichs".</summary>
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

    /// <summary>
    /// Zeichnet beide Kanalbalken samt Beschriftung.
    /// </summary>
    /// <param name="drawingContext">Zeichenkontext.</param>
    protected override void OnRender(DrawingContext drawingContext)
    {
        double width = ActualWidth;
        double height = ActualHeight;
        if (width <= LabelWidth || height <= 0)
        {
            return;
        }

        SpectrumAnalyzer? analyzer = Analyzer;
        double rowGap = Math.Max(3, height * 0.1);
        double rowHeight = Math.Min((height - rowGap) / 2, MaxRowHeight);
        double top = (height - (2 * rowHeight + rowGap)) / 2;

        // Pinsel einmal je Bild lesen
        Brush litBrush = LitBrush;
        Brush peakBrush = PeakBrush;
        Brush offBrush = OffBrush;
        double pixelsPerDip = VisualTreeHelper.GetDpi(this).PixelsPerDip;

        drawChannel(drawingContext, "L", analyzer?.LeftLevel ?? 0, analyzer?.LeftPeak ?? 0, top, rowHeight,
            litBrush, peakBrush, offBrush, pixelsPerDip);
        drawChannel(drawingContext, "R", analyzer?.RightLevel ?? 0, analyzer?.RightPeak ?? 0, top + rowHeight + rowGap, rowHeight,
            litBrush, peakBrush, offBrush, pixelsPerDip);
    }

    /// <summary>
    /// Zeichnet einen Kanal: Beschriftung, Segmentbalken und Spitzenwert.
    /// </summary>
    private void drawChannel(DrawingContext drawingContext, string label, double level, double peak, double top, double rowHeight,
        Brush litBrush, Brush peakBrush, Brush offBrush, double pixelsPerDip)
    {
        var text = new FormattedText(label, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, LabelTypeface,
            Math.Min(rowHeight * 0.75, 13), litBrush, pixelsPerDip);
        drawingContext.DrawText(text, new Point(0, top + (rowHeight - text.Height) / 2));

        int segments = Math.Max(1, SegmentCount);
        double segmentWidth = (ActualWidth - LabelWidth) / segments;
        double segmentGap = Math.Max(1, segmentWidth * 0.25);
        int litSegments = (int)Math.Round(level * segments);
        int peakSegment = (int)Math.Round(peak * segments) - 1;
        int hotStart = (int)(segments * HotZoneStart);

        for (int segment = 0; segment < segments; segment++)
        {
            Brush brush = segment < litSegments ? (segment >= hotStart ? peakBrush : litBrush)
                : segment == peakSegment ? peakBrush
                : offBrush;

            double x = LabelWidth + segment * segmentWidth + segmentGap / 2;
            drawingContext.DrawRectangle(brush, null, new Rect(x, top, segmentWidth - segmentGap, rowHeight));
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
    /// Neue Pegel liegen vor; nur sichtbare Anzeigen werden neu gezeichnet.
    /// </summary>
    private void onLevelsUpdated(object? sender, EventArgs e)
    {
        if (IsVisible)
        {
            InvalidateVisual();
        }
    }
}
