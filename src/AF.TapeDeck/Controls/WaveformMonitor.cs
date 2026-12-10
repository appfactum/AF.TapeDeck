using System.Windows;
using System.Windows.Media;
using AF.TapeDeck.Core.Recording;

namespace AF.TapeDeck.Controls;

/// <summary>
/// Laufende Wellenform des aufgenommenen Signals im LED-Display: je Spalte
/// Minimum und Maximum, neueste Daten rechts, gezeichnet als gefüllte
/// Hüllkurve. Titelgrenzen erscheinen als senkrechte Linie. Neu gezeichnet
/// wird nur, wenn sich <see cref="Revision"/> ändert; Puffer werden einmalig
/// angelegt.
/// </summary>
/// <example>
/// <code>
/// &lt;controls:WaveformMonitor Monitor="{Binding Monitor}" Revision="{Binding WaveformRevision}"
///                           Fill="{DynamicResource LedOnBrush}" Height="46"/&gt;
/// </code>
/// </example>
public sealed class WaveformMonitor : FrameworkElement
{
    /// <summary>Bezeichnet die Eigenschaft <see cref="Monitor"/>.</summary>
    public static readonly DependencyProperty MonitorProperty =
        DependencyProperty.Register(nameof(Monitor), typeof(SignalMonitor), typeof(WaveformMonitor),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>Bezeichnet die Eigenschaft <see cref="Revision"/>.</summary>
    public static readonly DependencyProperty RevisionProperty =
        DependencyProperty.Register(nameof(Revision), typeof(int), typeof(WaveformMonitor),
            new FrameworkPropertyMetadata(0, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>Bezeichnet die Eigenschaft <see cref="Fill"/>.</summary>
    public static readonly DependencyProperty FillProperty =
        DependencyProperty.Register(nameof(Fill), typeof(Brush), typeof(WaveformMonitor),
            new FrameworkPropertyMetadata(Brushes.DeepSkyBlue, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>Bezeichnet die Eigenschaft <see cref="MarkerBrush"/>.</summary>
    public static readonly DependencyProperty MarkerBrushProperty =
        DependencyProperty.Register(nameof(MarkerBrush), typeof(Brush), typeof(WaveformMonitor),
            new FrameworkPropertyMetadata(Brushes.White, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>Minima der Spalten (Arbeitspuffer).</summary>
    private readonly float[] minimums = new float[SignalMonitor.ColumnCount];

    /// <summary>Maxima der Spalten (Arbeitspuffer).</summary>
    private readonly float[] maximums = new float[SignalMonitor.ColumnCount];

    /// <summary>Titelgrenzen der Spalten (Arbeitspuffer).</summary>
    private readonly bool[] markers = new bool[SignalMonitor.ColumnCount];

    /// <summary>Quelle der Hüllkurve.</summary>
    public SignalMonitor? Monitor
    {
        get => (SignalMonitor?)GetValue(MonitorProperty);
        set => SetValue(MonitorProperty, value);
    }

    /// <summary>Änderungszähler der Quelle; jede Änderung zeichnet neu.</summary>
    public int Revision
    {
        get => (int)GetValue(RevisionProperty);
        set => SetValue(RevisionProperty, value);
    }

    /// <summary>Farbe der Wellenform.</summary>
    public Brush Fill
    {
        get => (Brush)GetValue(FillProperty);
        set => SetValue(FillProperty, value);
    }

    /// <summary>Farbe der Titelgrenzen.</summary>
    public Brush MarkerBrush
    {
        get => (Brush)GetValue(MarkerBrushProperty);
        set => SetValue(MarkerBrushProperty, value);
    }

    /// <summary>
    /// Zeichnet Nulllinie, Hüllkurve und Titelgrenzen.
    /// </summary>
    /// <param name="drawingContext">Zeichenfläche.</param>
    protected override void OnRender(DrawingContext drawingContext)
    {
        double width = ActualWidth;
        double height = ActualHeight;
        if (width < 2 || height < 2)
        {
            return;
        }

        // Unsichtbare Fläche: macht das Element für Tooltips trefferfähig
        drawingContext.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, width, height));

        double middle = height / 2;
        var baselinePen = new Pen(Fill, 0.6) { DashStyle = DashStyles.Dot };
        drawingContext.PushOpacity(0.35);
        drawingContext.DrawLine(baselinePen, new Point(0, middle), new Point(width, middle));
        drawingContext.Pop();

        int count = Monitor?.CopyEnvelope(minimums, maximums, markers) ?? 0;
        if (count == 0)
        {
            return;
        }

        // Neueste Spalte am rechten Rand
        double columnWidth = width / SignalMonitor.ColumnCount;
        double startX = width - count * columnWidth;
        double scale = middle * 0.95;

        var geometry = new StreamGeometry();
        using (StreamGeometryContext context = geometry.Open())
        {
            context.BeginFigure(new Point(startX, middle - maximums[0] * scale), isFilled: true, isClosed: true);
            for (int column = 1; column < count; column++)
            {
                context.LineTo(new Point(startX + column * columnWidth, middle - maximums[column] * scale), isStroked: true, isSmoothJoin: false);
            }

            for (int column = count - 1; column >= 0; column--)
            {
                // Mindestens ein halber Pixel Dicke, damit auch leise Stellen sichtbar bleiben
                double top = middle - maximums[column] * scale;
                double bottom = Math.Max(middle - minimums[column] * scale, top + 0.5);
                context.LineTo(new Point(startX + column * columnWidth, bottom), isStroked: true, isSmoothJoin: false);
            }
        }

        geometry.Freeze();
        drawingContext.DrawGeometry(Fill, new Pen(Fill, 0.6), geometry);

        var markerPen = new Pen(MarkerBrush, 1.2) { DashStyle = DashStyles.Dash };
        for (int column = 0; column < count; column++)
        {
            if (markers[column])
            {
                double markerPosition = startX + column * columnWidth;
                drawingContext.DrawLine(markerPen, new Point(markerPosition, 0), new Point(markerPosition, height));
            }
        }
    }
}
