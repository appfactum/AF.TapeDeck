using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace AF.TapeDeck.Controls;

/// <summary>
/// Kassettenspule mit Bandwickel. <see cref="TapeAmount"/> bestimmt den
/// Durchmesser des Wickels (links schrumpft er, rechts wächst er mit dem
/// Fortschritt des Titels). Während <see cref="IsSpinning"/> dreht sich die
/// Spule per Render-Transformation – das Element wird dabei nicht neu
/// gezeichnet, die Drehung erledigt die GPU.
/// </summary>
public sealed class ReelControl : FrameworkElement
{
    /// <summary>Dauer einer Umdrehung.</summary>
    private static readonly TimeSpan RevolutionTime = TimeSpan.FromSeconds(2);

    private static readonly Brush TapeBrush = freeze(new SolidColorBrush(Color.FromRgb(0x3B, 0x27, 0x1B)));
    private static readonly Brush HubBrush = freeze(new SolidColorBrush(Color.FromRgb(0xD6, 0xD6, 0xD6)));
    private static readonly Brush HoleBrush = freeze(new SolidColorBrush(Color.FromRgb(0x10, 0x10, 0x12)));

    /// <summary>Hellere Außenkante des Bandwickels – macht den Durchmesser deutlich ablesbar.</summary>
    private static readonly Pen TapeEdgePen = freeze(new Pen(new SolidColorBrush(Color.FromRgb(0x7A, 0x56, 0x3C)), 1.5));

    /// <summary>
    /// Nabenradius relativ zum Maximalradius. Je kleiner die Nabe, desto größer
    /// der Bereich, in dem der Bandwickel wachsen und schrumpfen kann – der
    /// Ablauf-Effekt wird dadurch deutlicher.
    /// </summary>
    private const double HubRatio = 0.28;

    /// <summary>Bezeichnet die Eigenschaft <see cref="IsSpinning"/>.</summary>
    public static readonly DependencyProperty IsSpinningProperty =
        DependencyProperty.Register(nameof(IsSpinning), typeof(bool), typeof(ReelControl),
            new PropertyMetadata(false, static (d, e) => ((ReelControl)d).updateSpinning((bool)e.NewValue)));

    /// <summary>Bezeichnet die Eigenschaft <see cref="TapeAmount"/>.</summary>
    public static readonly DependencyProperty TapeAmountProperty =
        DependencyProperty.Register(nameof(TapeAmount), typeof(double), typeof(ReelControl),
            new FrameworkPropertyMetadata(0.5, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>Drehung der Spule (Animationsziel).</summary>
    private readonly RotateTransform rotation = new();

    /// <summary>
    /// Erstellt die Spule und richtet die Drehung um die Mitte ein.
    /// </summary>
    public ReelControl()
    {
        RenderTransform = rotation;
        RenderTransformOrigin = new Point(0.5, 0.5);
    }

    /// <summary>True, solange sich die Spule drehen soll.</summary>
    public bool IsSpinning
    {
        get => (bool)GetValue(IsSpinningProperty);
        set => SetValue(IsSpinningProperty, value);
    }

    /// <summary>Bandmenge auf der Spule (0 = leer, 1 = voll).</summary>
    public double TapeAmount
    {
        get => (double)GetValue(TapeAmountProperty);
        set => SetValue(TapeAmountProperty, value);
    }

    /// <summary>
    /// Zeichnet Bandwickel, Nabe, Mittelloch und sechs Mitnehmerzähne.
    /// </summary>
    /// <param name="drawingContext">Zeichenkontext.</param>
    protected override void OnRender(DrawingContext drawingContext)
    {
        double size = Math.Min(ActualWidth, ActualHeight);
        if (size <= 0)
        {
            return;
        }

        var center = new Point(ActualWidth / 2, ActualHeight / 2);
        double maxRadius = size / 2;
        double hubRadius = maxRadius * HubRatio;
        double tapeRadius = hubRadius + (maxRadius - hubRadius) * Math.Clamp(TapeAmount, 0, 1);
        double holeRadius = hubRadius * 0.62;

        // Bandwickel mit hellerer Kante (nur sichtbar, wenn Band auf der Spule ist)
        if (tapeRadius > hubRadius + 0.5)
        {
            drawingContext.DrawEllipse(TapeBrush, TapeEdgePen, center, tapeRadius, tapeRadius);
        }

        drawingContext.DrawEllipse(HubBrush, null, center, hubRadius, hubRadius);
        drawingContext.DrawEllipse(HoleBrush, null, center, holeRadius, holeRadius);

        // Mitnehmerzähne ragen von der Nabe ins Mittelloch
        var toothPen = new Pen(HubBrush, holeRadius * 0.32);
        for (int tooth = 0; tooth < 6; tooth++)
        {
            double angle = tooth * Math.PI / 3;
            var direction = new Vector(Math.Cos(angle), Math.Sin(angle));
            drawingContext.DrawLine(toothPen, center + direction * holeRadius * 0.6, center + direction * holeRadius);
        }
    }

    /// <summary>
    /// Startet oder stoppt die Drehung. Beim Stoppen bleibt die Spule in ihrer
    /// aktuellen Lage stehen (kein Zurückspringen).
    /// </summary>
    /// <param name="spinning">True zum Starten.</param>
    private void updateSpinning(bool spinning)
    {
        double current = rotation.Angle % 360;
        rotation.BeginAnimation(RotateTransform.AngleProperty, null);
        rotation.Angle = current;

        if (spinning)
        {
            var animation = new DoubleAnimation(current, current + 360, new Duration(RevolutionTime))
            {
                RepeatBehavior = RepeatBehavior.Forever
            };
            rotation.BeginAnimation(RotateTransform.AngleProperty, animation);
        }
    }

    /// <summary>
    /// Friert ein Zeichenobjekt ein (threadsicher und schneller beim Rendern).
    /// </summary>
    /// <typeparam name="T">Pinsel oder Stift.</typeparam>
    /// <param name="freezable">Einzufrierendes Objekt.</param>
    /// <returns>Das eingefrorene Objekt.</returns>
    private static T freeze<T>(T freezable) where T : Freezable
    {
        freezable.Freeze();
        return freezable;
    }
}
