using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using AF.TapeDeck.Core.Radio;

namespace AF.TapeDeck.Controls;

/// <summary>
/// Senderskala des Tuners: Rauchglasstreifen mit Teilstrichen, den
/// Genre-Bereichen (<see cref="RadioDial.Zones"/>), Marken der gespeicherten
/// Sender und einem roten Zeiger, der beim Senderwechsel sanft zur neuen
/// Stelle fährt.
/// </summary>
/// <example>
/// <code>
/// &lt;controls:TunerDial Height="44" Position="{Binding DialPosition}" Marks="{Binding DialMarks}"
///                     ScaleBrush="{DynamicResource LedOnBrush}"/&gt;
/// </code>
/// </example>
public sealed class TunerDial : FrameworkElement
{
    /// <summary>Seitlicher Rand der Skala.</summary>
    private const double SideMargin = 12;

    /// <summary>Hintergrund (wie das LED-Display).</summary>
    private static readonly Brush GlassBrush = freeze(new LinearGradientBrush(Color.FromRgb(0x0B, 0x14, 0x1B), Color.FromRgb(0x03, 0x07, 0x0A), 90));

    /// <summary>Rand.</summary>
    private static readonly Pen BorderPen = freeze(new Pen(new SolidColorBrush(Color.FromRgb(0x2E, 0x2E, 0x33)), 1));

    /// <summary>Spiegelung im oberen Drittel.</summary>
    private static readonly Brush GlossBrush = freeze(new LinearGradientBrush(Color.FromArgb(0x10, 0xFF, 0xFF, 0xFF), Color.FromArgb(0x00, 0xFF, 0xFF, 0xFF), 90));

    /// <summary>Beschriftung der Genre-Bereiche.</summary>
    private static readonly Brush LabelBrush = freeze(new SolidColorBrush(Color.FromRgb(0x7E, 0x83, 0x8C)));

    /// <summary>Zeiger.</summary>
    private static readonly Pen NeedlePen = freeze(new Pen(new SolidColorBrush(Color.FromRgb(0xFF, 0x3B, 0x30)), 2));

    /// <summary>Leuchthof des Zeigers.</summary>
    private static readonly Pen NeedleGlowPen = freeze(new Pen(new SolidColorBrush(Color.FromArgb(0x50, 0xFF, 0x3B, 0x30)), 7));

    /// <summary>Schrift der Beschriftung.</summary>
    private static readonly Typeface LabelTypeface = new(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);

    /// <summary>Bezeichnet die Eigenschaft <see cref="Position"/>.</summary>
    public static readonly DependencyProperty PositionProperty =
        DependencyProperty.Register(nameof(Position), typeof(double), typeof(TunerDial),
            new FrameworkPropertyMetadata(0.5, onPositionChanged));

    /// <summary>Bezeichnet die Eigenschaft <see cref="Marks"/>.</summary>
    public static readonly DependencyProperty MarksProperty =
        DependencyProperty.Register(nameof(Marks), typeof(IReadOnlyList<double>), typeof(TunerDial),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>Bezeichnet die Eigenschaft <see cref="ScaleBrush"/>.</summary>
    public static readonly DependencyProperty ScaleBrushProperty =
        DependencyProperty.Register(nameof(ScaleBrush), typeof(Brush), typeof(TunerDial),
            new FrameworkPropertyMetadata(Brushes.SteelBlue, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>Angezeigte (animierte) Zeigerstellung.</summary>
    private static readonly DependencyProperty NeedlePositionProperty =
        DependencyProperty.Register("NeedlePosition", typeof(double), typeof(TunerDial),
            new FrameworkPropertyMetadata(0.5, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>Stellung des Senders auf der Skala, 0..1.</summary>
    public double Position
    {
        get => (double)GetValue(PositionProperty);
        set => SetValue(PositionProperty, value);
    }

    /// <summary>Stellen der gespeicherten Sender (kleine Marken).</summary>
    public IReadOnlyList<double>? Marks
    {
        get => (IReadOnlyList<double>?)GetValue(MarksProperty);
        set => SetValue(MarksProperty, value);
    }

    /// <summary>Farbe von Teilstrichen und Marken (in der Regel die LED-Farbe).</summary>
    public Brush ScaleBrush
    {
        get => (Brush)GetValue(ScaleBrushProperty);
        set => SetValue(ScaleBrushProperty, value);
    }

    /// <summary>
    /// Zeichnet Skala, Beschriftung, Marken und Zeiger.
    /// </summary>
    /// <param name="drawingContext">Zeichenfläche.</param>
    protected override void OnRender(DrawingContext drawingContext)
    {
        double width = ActualWidth;
        double height = ActualHeight;
        if (width < 2 * SideMargin + 10 || height < 20)
        {
            return;
        }

        var bounds = new Rect(0.5, 0.5, width - 1, height - 1);
        drawingContext.DrawRoundedRectangle(GlassBrush, BorderPen, bounds, 3, 3);

        double scaleWidth = width - 2 * SideMargin;
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;

        // Teilstriche: fein alle 1/100, kräftiger alle 1/20
        var minorPen = new Pen(ScaleBrush, 1);
        drawingContext.PushOpacity(0.45);
        for (int tick = 0; tick <= 100; tick++)
        {
            double x = Math.Round(SideMargin + scaleWidth * tick / 100) + 0.5;
            double length = tick % 5 == 0 ? 11 : 6;
            drawingContext.DrawLine(minorPen, new Point(x, 5), new Point(x, 5 + length));
        }

        drawingContext.Pop();

        // Genre-Bereiche
        foreach ((string label, double center) in RadioDial.Zones)
        {
            var text = new FormattedText(label, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, LabelTypeface, 8.5, LabelBrush, dpi);
            drawingContext.DrawText(text, new Point(SideMargin + scaleWidth * center - text.Width / 2, height - text.Height - 4));
        }

        // Marken der gespeicherten Sender
        if (Marks is { } marks)
        {
            foreach (double mark in marks)
            {
                drawingContext.DrawEllipse(ScaleBrush, null, new Point(SideMargin + scaleWidth * Math.Clamp(mark, 0, 1), 21), 2.2, 2.2);
            }
        }

        // Zeiger mit Leuchthof
        double needleX = SideMargin + scaleWidth * Math.Clamp((double)GetValue(NeedlePositionProperty), 0, 1);
        drawingContext.DrawLine(NeedleGlowPen, new Point(needleX, 3), new Point(needleX, height - 3));
        drawingContext.DrawLine(NeedlePen, new Point(needleX, 3), new Point(needleX, height - 3));

        drawingContext.DrawRoundedRectangle(GlossBrush, null, new Rect(1, 1, width - 2, height / 3), 3, 3);
    }

    /// <summary>
    /// Neue Senderstellung: Zeiger in 0,6 s dorthin fahren lassen.
    /// </summary>
    private static void onPositionChanged(DependencyObject owner, DependencyPropertyChangedEventArgs e)
    {
        var dial = (TunerDial)owner;
        var animation = new DoubleAnimation((double)e.NewValue, TimeSpan.FromMilliseconds(600))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        };
        dial.BeginAnimation(NeedlePositionProperty, animation, HandoffBehavior.SnapshotAndReplace);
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
