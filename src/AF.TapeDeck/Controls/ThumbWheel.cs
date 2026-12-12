using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace AF.TapeDeck.Controls;

/// <summary>
/// Senkrechtes Lautstärkerad an der Gehäuseseite, wie bei tragbaren
/// Kassettenspielern: ein geriffeltes Rad, von dem nur ein Ausschnitt aus dem
/// Gehäuse ragt. Als RangeBase-Ableitung verhält es sich wie ein Slider
/// (Value bindet standardmäßig TwoWay). Bedienung: senkrecht ziehen oder Mausrad;
/// die Riffelung wandert dabei mit, als würde sich das Rad drehen.
/// </summary>
/// <example>
/// <code>
/// &lt;controls:ThumbWheel Width="22" Height="110" Minimum="0" Maximum="1" Value="{Binding Deck.Volume}"/&gt;
/// </code>
/// </example>
public sealed class ThumbWheel : RangeBase
{
    /// <summary>Abstand der Rillen in Pixeln.</summary>
    private const double RidgeSpacing = 5.0;

    /// <summary>Mausweg in Pixeln für den vollen Wertebereich.</summary>
    private const double DragPixelsForFullRange = 180.0;

    /// <summary>Mausrad-Schritte für den vollen Wertebereich.</summary>
    private const double WheelStepsForFullRange = 50.0;

    /// <summary>Gesamtzahl der Rillen, über die das Rad vom Minimum bis zum Maximum dreht.</summary>
    private const double RidgesForFullRange = 24.0;

    /// <summary>Radkörper: oben und unten abgedunkelt, damit es rund wirkt.</summary>
    private static readonly Brush BodyBrush = freeze(new LinearGradientBrush(new GradientStopCollection
    {
        new(Color.FromRgb(0x0C, 0x0C, 0x0E), 0.0),
        new(Color.FromRgb(0x26, 0x26, 0x2B), 0.35),
        new(Color.FromRgb(0x26, 0x26, 0x2B), 0.65),
        new(Color.FromRgb(0x0C, 0x0C, 0x0E), 1.0)
    }, 90));

    /// <summary>Lichtkante einer Rille.</summary>
    private static readonly Pen RidgeLightPen = freeze(new Pen(new SolidColorBrush(Color.FromRgb(0x5E, 0x5E, 0x66)), 1.6));

    /// <summary>Schattenkante einer Rille.</summary>
    private static readonly Pen RidgeShadowPen = freeze(new Pen(new SolidColorBrush(Color.FromRgb(0x08, 0x08, 0x0A)), 1.0));

    /// <summary>Rand des Gehäuseschlitzes.</summary>
    private static readonly Pen SlotPen = freeze(new Pen(new SolidColorBrush(Color.FromRgb(0x3A, 0x3A, 0x40)), 1.0));

    /// <summary>Mausposition zu Beginn des Ziehens.</summary>
    private Point dragStart;

    /// <summary>Wert zu Beginn des Ziehens.</summary>
    private double dragStartValue;

    /// <summary>
    /// Das Rad soll keinen Tastaturfokus-Rahmen zeigen; Standardbereich 0..1.
    /// </summary>
    static ThumbWheel()
    {
        FocusableProperty.OverrideMetadata(typeof(ThumbWheel), new FrameworkPropertyMetadata(false));
        MaximumProperty.OverrideMetadata(typeof(ThumbWheel), new FrameworkPropertyMetadata(1.0));
        CursorProperty.OverrideMetadata(typeof(ThumbWheel), new FrameworkPropertyMetadata(Cursors.SizeNS));
    }

    /// <inheritdoc/>
    protected override void OnValueChanged(double oldValue, double newValue)
    {
        base.OnValueChanged(oldValue, newValue);
        InvalidateVisual();
    }

    /// <summary>
    /// Zeichnet Schlitz, Radkörper und die mitlaufende Riffelung.
    /// </summary>
    /// <param name="drawingContext">Zeichenfläche.</param>
    protected override void OnRender(DrawingContext drawingContext)
    {
        double width = ActualWidth;
        double height = ActualHeight;
        if (width <= 2 || height <= 2)
        {
            return;
        }

        var bounds = new Rect(0.5, 0.5, width - 1, height - 1);
        double cornerRadius = Math.Min(6, width / 3);
        drawingContext.DrawRoundedRectangle(BodyBrush, SlotPen, bounds, cornerRadius, cornerRadius);

        // Riffelung: verschiebt sich mit dem Wert (Drehung); zum Rand hin enger, wie auf einer Walze
        double range = Maximum - Minimum;
        double fraction = range > 0 ? (Value - Minimum) / range : 0;
        double phase = fraction * RidgesForFullRange * RidgeSpacing % RidgeSpacing;
        double centre = height / 2;
        double radius = height / 2;

        drawingContext.PushClip(new RectangleGeometry(bounds, cornerRadius, cornerRadius));
        for (double offset = -radius - RidgeSpacing + phase; offset < radius; offset += RidgeSpacing)
        {
            // Lage auf dem Umfang: gleichmäßige Winkel ergeben zum Rand hin dichtere Rillen
            double angle = Math.Clamp(offset / radius, -1, 1) * Math.PI / 2;
            double ridgeY = centre + Math.Sin(angle) * radius;
            double inset = 2 + (1 - Math.Cos(angle)) * width * 0.12;
            drawingContext.DrawLine(RidgeLightPen, new Point(inset, ridgeY), new Point(width - inset, ridgeY));
            drawingContext.DrawLine(RidgeShadowPen, new Point(inset, ridgeY + 1.3), new Point(width - inset, ridgeY + 1.3));
        }

        drawingContext.Pop();
    }

    /// <summary>
    /// Beginnt das Ziehen und fängt die Maus ein.
    /// </summary>
    /// <param name="e">Ereignisdaten.</param>
    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        dragStart = e.GetPosition(this);
        dragStartValue = Value;
        CaptureMouse();
        e.Handled = true;
    }

    /// <summary>
    /// Ändert den Wert proportional zum senkrechten Mausweg (nach oben = lauter).
    /// </summary>
    /// <param name="e">Ereignisdaten.</param>
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (IsMouseCaptured)
        {
            double delta = dragStart.Y - e.GetPosition(this).Y;
            Value = dragStartValue + delta / DragPixelsForFullRange * (Maximum - Minimum);
        }
    }

    /// <summary>
    /// Beendet das Ziehen.
    /// </summary>
    /// <param name="e">Ereignisdaten.</param>
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        ReleaseMouseCapture();
    }

    /// <summary>
    /// Feineinstellung per Mausrad; das Ereignis wird verbraucht.
    /// </summary>
    /// <param name="e">Ereignisdaten.</param>
    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        base.OnMouseWheel(e);
        Value += Math.Sign(e.Delta) * (Maximum - Minimum) / WheelStepsForFullRange;
        e.Handled = true;
    }

    /// <summary>
    /// Friert ein Zeichenobjekt ein (threadsicher, schneller beim Zeichnen).
    /// </summary>
    /// <typeparam name="T">Typ des Zeichenobjekts.</typeparam>
    /// <param name="freezable">Zeichenobjekt.</param>
    /// <returns>Dasselbe, eingefrorene Objekt.</returns>
    private static T freeze<T>(T freezable) where T : Freezable
    {
        freezable.Freeze();
        return freezable;
    }
}
