using System.Windows;
using System.Windows.Media;

namespace AF.TapeDeck.Controls;

/// <summary>
/// Kleines, zurückhaltendes Zeigerinstrument des Tuners (SIGNAL, TUNING):
/// dunkles Zifferblatt, feine Skala in gedimmter LED-Farbe, schmaler Zeiger.
/// Bewusst unauffälliger als die VU-Meter des Recorders.
/// </summary>
/// <example>
/// <code>
/// &lt;controls:TunerMeter Width="104" Height="58" Value="{Binding SignalLevel}" ScaleBrush="{DynamicResource LedOnBrush}"/&gt;
/// </code>
/// </example>
public sealed class TunerMeter : FrameworkElement
{
    /// <summary>Halber Ausschlag des Zeigers in Grad.</summary>
    private const double HalfSweepDegrees = 48.0;

    /// <summary>Anzahl der Skalenstriche.</summary>
    private const int TickCount = 9;

    /// <summary>Zifferblatt.</summary>
    private static readonly Brush FaceBrush = freeze(new LinearGradientBrush(Color.FromRgb(0x0A, 0x12, 0x18), Color.FromRgb(0x04, 0x08, 0x0B), 90));

    /// <summary>Rand des Zifferblatts.</summary>
    private static readonly Pen BezelPen = freeze(new Pen(new SolidColorBrush(Color.FromRgb(0x24, 0x2B, 0x31)), 1));

    /// <summary>Zeiger (silbern, leicht transparent).</summary>
    private static readonly Pen NeedlePen = freeze(new Pen(new SolidColorBrush(Color.FromArgb(0xD8, 0xC9, 0xCC, 0xD2)), 1.2)
    {
        StartLineCap = PenLineCap.Round,
        EndLineCap = PenLineCap.Round
    });

    /// <summary>Achse des Zeigers.</summary>
    private static readonly Brush PivotBrush = freeze(new SolidColorBrush(Color.FromRgb(0x2B, 0x2B, 0x30)));

    /// <summary>Bezeichnet die Eigenschaft <see cref="Value"/>.</summary>
    public static readonly DependencyProperty ValueProperty =
        DependencyProperty.Register(nameof(Value), typeof(double), typeof(TunerMeter),
            new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>Bezeichnet die Eigenschaft <see cref="ScaleBrush"/>.</summary>
    public static readonly DependencyProperty ScaleBrushProperty =
        DependencyProperty.Register(nameof(ScaleBrush), typeof(Brush), typeof(TunerMeter),
            new FrameworkPropertyMetadata(Brushes.SteelBlue, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>Zeigerstellung 0 (links) bis 1 (rechts).</summary>
    public double Value
    {
        get => (double)GetValue(ValueProperty);
        set => SetValue(ValueProperty, value);
    }

    /// <summary>Farbe der Skala (in der Regel die LED-Farbe; wird gedimmt gezeichnet).</summary>
    public Brush ScaleBrush
    {
        get => (Brush)GetValue(ScaleBrushProperty);
        set => SetValue(ScaleBrushProperty, value);
    }

    /// <summary>
    /// Zeichnet Zifferblatt, Skala und Zeiger.
    /// </summary>
    /// <param name="drawingContext">Zeichenfläche.</param>
    protected override void OnRender(DrawingContext drawingContext)
    {
        double width = ActualWidth;
        double height = ActualHeight;
        if (width < 10 || height < 10)
        {
            return;
        }

        drawingContext.DrawRoundedRectangle(FaceBrush, BezelPen, new Rect(0.5, 0.5, width - 1, height - 1), 3, 3);

        var pivot = new Point(width / 2, height - 6);
        double radius = Math.Min(height - 14, width / 2 / Math.Sin(HalfSweepDegrees * Math.PI / 180) - 8);

        // Skala: feiner Bogen und Striche, gedimmt
        var scalePen = new Pen(ScaleBrush, 0.9);
        drawingContext.PushOpacity(0.55);
        var arc = new StreamGeometry();
        using (StreamGeometryContext context = arc.Open())
        {
            context.BeginFigure(pointOnArc(pivot, radius, -HalfSweepDegrees), false, false);
            context.ArcTo(pointOnArc(pivot, radius, HalfSweepDegrees), new Size(radius, radius), 0, false, SweepDirection.Clockwise, true, false);
        }

        arc.Freeze();
        drawingContext.DrawGeometry(null, scalePen, arc);
        for (int tick = 0; tick < TickCount; tick++)
        {
            double angle = -HalfSweepDegrees + tick * (2 * HalfSweepDegrees / (TickCount - 1));
            double length = tick % 2 == 0 ? 5 : 3;
            drawingContext.DrawLine(scalePen, pointOnArc(pivot, radius, angle), pointOnArc(pivot, radius - length, angle));
        }

        drawingContext.Pop();

        // Zeiger
        double needleAngle = -HalfSweepDegrees + Math.Clamp(Value, 0, 1) * 2 * HalfSweepDegrees;
        drawingContext.DrawLine(NeedlePen, pivot, pointOnArc(pivot, radius + 2, needleAngle));
        drawingContext.DrawEllipse(PivotBrush, null, pivot, 3, 3);
    }

    /// <summary>
    /// Punkt auf dem Skalenbogen.
    /// </summary>
    /// <param name="pivot">Achse.</param>
    /// <param name="radius">Abstand.</param>
    /// <param name="angleDegrees">Winkel, 0 = senkrecht nach oben.</param>
    /// <returns>Punkt.</returns>
    private static Point pointOnArc(Point pivot, double radius, double angleDegrees)
    {
        double radians = angleDegrees * Math.PI / 180;
        return new Point(pivot.X + Math.Sin(radians) * radius, pivot.Y - Math.Cos(radians) * radius);
    }

    /// <summary>
    /// Friert ein Zeichenobjekt ein (schneller, threadsicher).
    /// </summary>
    /// <typeparam name="T">Typ.</typeparam>
    /// <param name="freezable">Objekt.</param>
    /// <returns>Dasselbe Objekt, eingefroren.</returns>
    private static T freeze<T>(T freezable) where T : Freezable
    {
        freezable.Freeze();
        return freezable;
    }
}
