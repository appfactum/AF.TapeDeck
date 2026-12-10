using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace AF.TapeDeck.Controls;

/// <summary>
/// Drehregler im HiFi-Stil. Als RangeBase-Ableitung verhält er sich wie ein
/// Slider (Minimum, Maximum, Value – Value bindet standardmäßig TwoWay).
/// Bedienung: Maus gedrückt halten und vertikal ziehen oder Mausrad.
/// Der Zeigerwinkel (<see cref="Angle"/>) überstreicht 270° wie bei echten
/// Potentiometern; das Aussehen definiert der implizite Stil im Theme.
/// Mit <see cref="SnapInterval"/> wird der Regler zum Stufenschalter, der
/// auf festen Positionen einrastet (z. B. Preset-Wahlschalter).
/// </summary>
public sealed class RotaryKnob : RangeBase
{
    /// <summary>Gesamter Drehbereich in Grad.</summary>
    private const double SweepAngle = 270.0;

    /// <summary>Mausweg in Pixeln für den vollen Wertebereich.</summary>
    private const double DragPixelsForFullRange = 160.0;

    /// <summary>Mausrad-Schritte für den vollen Wertebereich.</summary>
    private const double WheelStepsForFullRange = 50.0;

    private static readonly DependencyPropertyKey AnglePropertyKey =
        DependencyProperty.RegisterReadOnly(nameof(Angle), typeof(double), typeof(RotaryKnob), new PropertyMetadata(-SweepAngle / 2));

    /// <summary>Bezeichnet die schreibgeschützte Eigenschaft <see cref="Angle"/>.</summary>
    public static readonly DependencyProperty AngleProperty = AnglePropertyKey.DependencyProperty;

    /// <summary>Bezeichnet die Eigenschaft <see cref="SnapInterval"/>.</summary>
    public static readonly DependencyProperty SnapIntervalProperty =
        DependencyProperty.Register(nameof(SnapInterval), typeof(double), typeof(RotaryKnob), new PropertyMetadata(0.0));

    /// <summary>Mausposition zu Beginn des Ziehens.</summary>
    private Point dragStart;

    /// <summary>Wert zu Beginn des Ziehens.</summary>
    private double dragStartValue;

    /// <summary>
    /// Der Regler soll keinen Tastaturfokus-Rahmen zeigen.
    /// </summary>
    static RotaryKnob()
    {
        FocusableProperty.OverrideMetadata(typeof(RotaryKnob), new FrameworkPropertyMetadata(false));
    }

    /// <summary>Aktueller Zeigerwinkel in Grad (-135 … +135).</summary>
    public double Angle => (double)GetValue(AngleProperty);

    /// <summary>
    /// Rasterabstand der Stufen (0 = stufenlos). Bei z. B. 1 rastet der Regler
    /// auf Minimum, Minimum + 1, … ein; das Mausrad springt genau eine Stufe.
    /// </summary>
    public double SnapInterval
    {
        get => (double)GetValue(SnapIntervalProperty);
        set => SetValue(SnapIntervalProperty, value);
    }

    /// <inheritdoc/>
    protected override void OnValueChanged(double oldValue, double newValue)
    {
        base.OnValueChanged(oldValue, newValue);
        updateAngle();
    }

    /// <inheritdoc/>
    protected override void OnMinimumChanged(double oldMinimum, double newMinimum)
    {
        base.OnMinimumChanged(oldMinimum, newMinimum);
        updateAngle();
    }

    /// <inheritdoc/>
    protected override void OnMaximumChanged(double oldMaximum, double newMaximum)
    {
        base.OnMaximumChanged(oldMaximum, newMaximum);
        updateAngle();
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
    /// Ändert den Wert proportional zum vertikalen Mausweg (nach oben = mehr).
    /// </summary>
    /// <param name="e">Ereignisdaten.</param>
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (!IsMouseCaptured)
        {
            return;
        }

        double delta = dragStart.Y - e.GetPosition(this).Y;
        Value = snap(dragStartValue + delta / DragPixelsForFullRange * (Maximum - Minimum));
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
    /// Feineinstellung per Mausrad; das Ereignis wird verbraucht, damit das
    /// umgebende Fenster nicht gleichzeitig scrollt.
    /// </summary>
    /// <param name="e">Ereignisdaten.</param>
    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        base.OnMouseWheel(e);
        double step = SnapInterval > 0 ? SnapInterval : (Maximum - Minimum) / WheelStepsForFullRange;
        Value = snap(Value + Math.Sign(e.Delta) * step);
        e.Handled = true;
    }

    /// <summary>
    /// Rastet einen Wert auf die nächste Stufe ein (ohne Raster unverändert).
    /// </summary>
    /// <param name="value">Ungerasterter Wert.</param>
    /// <returns>Gerasterter Wert.</returns>
    private double snap(double value)
    {
        double interval = SnapInterval;
        return interval > 0
            ? Minimum + Math.Round((value - Minimum) / interval) * interval
            : value;
    }

    /// <summary>
    /// Rechnet den Wert in den Zeigerwinkel um.
    /// </summary>
    private void updateAngle()
    {
        double range = Maximum - Minimum;
        double fraction = range > 0 ? (Value - Minimum) / range : 0;
        SetValue(AnglePropertyKey, -SweepAngle / 2 + fraction * SweepAngle);
    }
}
