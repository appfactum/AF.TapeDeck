using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace AF.TapeDeck.Controls;

/// <summary>
/// Analoges VU-Meter wie an Kassettenrecordern der 80er: beleuchtetes,
/// cremefarbenes Skalenfeld mit Skala von -20 bis +3 VU (roter Bereich ab
/// 0 VU), schwarzer Zeiger und Übersteuerungs-LED (PEAK). Der Zeiger
/// schlägt wie beim Original proportional zur Spannung aus (nicht zum
/// Pegel in dB): -20 VU liegt nahe am linken Anschlag.
/// <para>
/// <see cref="Level"/> ist der Effektivpegel in dBFS; 0 VU entspricht
/// <see cref="ReferenceLevelDecibels"/>. Die Zeigerträgheit berechnet der
/// Aufrufer. Skalenfeld und Beschriftung werden je Größe einmal gezeichnet
/// und zwischengespeichert; je Bild kommen nur Zeiger und LED hinzu.
/// </para>
/// </summary>
/// <example>
/// <code>
/// &lt;controls:AnalogVuMeter Width="150" Height="92" Channel="L" Level="{Binding LeftLevel}" IsPeak="{Binding LeftPeak}"/&gt;
/// </code>
/// </example>
public sealed class AnalogVuMeter : FrameworkElement
{
    /// <summary>Pegel in dBFS, der 0 VU entspricht (digitale Aussteuerung mit Reserve für Spitzen).</summary>
    public const double ReferenceLevelDecibels = -12.0;

    /// <summary>Halber Ausschlagwinkel des Zeigers in Grad.</summary>
    private const double HalfSweepDegrees = 50.0;

    /// <summary>Höchster Skalenwert in VU (rechter Anschlag).</summary>
    private const double MaximumVu = 3.0;

    /// <summary>Beschriftete Skalenwerte in VU.</summary>
    private static readonly double[] ScaleMarks = [-20, -10, -7, -5, -3, -2, -1, 0, 1, 2, 3];

    /// <summary>Kleine Zwischenstriche in VU.</summary>
    private static readonly double[] MinorMarks = [-15, -8, -6, -4, -2.5, -1.5, -0.5, 0.5, 1.5, 2.5];

    /// <summary>Druckfarbe der Skala.</summary>
    private static readonly Brush InkBrush = freeze(new SolidColorBrush(Color.FromRgb(0x1C, 0x1A, 0x16)));

    /// <summary>Rot der Übersteuerungszone.</summary>
    private static readonly Brush RedZoneBrush = freeze(new SolidColorBrush(Color.FromRgb(0xC4, 0x1E, 0x1A)));

    /// <summary>Gehäuserahmen.</summary>
    private static readonly Brush BezelBrush = freeze(new SolidColorBrush(Color.FromRgb(0x14, 0x14, 0x16)));

    /// <summary>Abdeckung über der Zeigerachse.</summary>
    private static readonly Brush ShroudBrush = freeze(new LinearGradientBrush(Color.FromRgb(0x2A, 0x2A, 0x2E), Color.FromRgb(0x0C, 0x0C, 0x0E), 90));

    /// <summary>Zeiger.</summary>
    private static readonly Pen NeedlePen = freeze(new Pen(new SolidColorBrush(Color.FromRgb(0x10, 0x10, 0x10)), 1.4)
    {
        StartLineCap = PenLineCap.Round,
        EndLineCap = PenLineCap.Round
    });

    /// <summary>Schatten des Zeigers auf dem Skalenfeld.</summary>
    private static readonly Pen NeedleShadowPen = freeze(new Pen(new SolidColorBrush(Color.FromArgb(0x40, 0, 0, 0)), 1.6));

    /// <summary>Übersteuerungs-LED an.</summary>
    private static readonly Brush PeakOnBrush = freeze(new RadialGradientBrush(Color.FromRgb(0xFF, 0x7A, 0x6A), Color.FromRgb(0xE0, 0x12, 0x0C)));

    /// <summary>Übersteuerungs-LED aus.</summary>
    private static readonly Brush PeakOffBrush = freeze(new SolidColorBrush(Color.FromRgb(0x3A, 0x10, 0x0E)));

    /// <summary>Schrift der Skala.</summary>
    private static readonly Typeface ScaleTypeface = new(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Condensed);

    /// <summary>Schrift der Aufdrucke "VU", "PEAK".</summary>
    private static readonly Typeface LabelTypeface = new(new FontFamily("Segoe UI"), FontStyles.Italic, FontWeights.Black, FontStretches.Normal);

    /// <summary>Bezeichnet die Eigenschaft <see cref="Level"/>.</summary>
    public static readonly DependencyProperty LevelProperty =
        DependencyProperty.Register(nameof(Level), typeof(double), typeof(AnalogVuMeter),
            new FrameworkPropertyMetadata(-90.0, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>Bezeichnet die Eigenschaft <see cref="IsPeak"/>.</summary>
    public static readonly DependencyProperty IsPeakProperty =
        DependencyProperty.Register(nameof(IsPeak), typeof(bool), typeof(AnalogVuMeter),
            new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>Bezeichnet die Eigenschaft <see cref="Channel"/>.</summary>
    public static readonly DependencyProperty ChannelProperty =
        DependencyProperty.Register(nameof(Channel), typeof(string), typeof(AnalogVuMeter),
            new FrameworkPropertyMetadata(string.Empty, FrameworkPropertyMetadataOptions.AffectsRender, static (dependencyObject, _) => ((AnalogVuMeter)dependencyObject).faceCache = null));

    /// <summary>Bezeichnet die Eigenschaft <see cref="IsLit"/>.</summary>
    public static readonly DependencyProperty IsLitProperty =
        DependencyProperty.Register(nameof(IsLit), typeof(bool), typeof(AnalogVuMeter),
            new FrameworkPropertyMetadata(true, FrameworkPropertyMetadataOptions.AffectsRender, static (dependencyObject, _) => ((AnalogVuMeter)dependencyObject).faceCache = null));

    /// <summary>Zwischengespeichertes Skalenfeld (oder <c>null</c>).</summary>
    private DrawingGroup? faceCache;

    /// <summary>Größe, für die <see cref="faceCache"/> gezeichnet wurde.</summary>
    private Size faceCacheSize;

    /// <summary>Effektivpegel in dBFS.</summary>
    public double Level
    {
        get => (double)GetValue(LevelProperty);
        set => SetValue(LevelProperty, value);
    }

    /// <summary>True, solange die Übersteuerungs-LED leuchtet.</summary>
    public bool IsPeak
    {
        get => (bool)GetValue(IsPeakProperty);
        set => SetValue(IsPeakProperty, value);
    }

    /// <summary>Kanalbezeichnung ("L" oder "R").</summary>
    public string Channel
    {
        get => (string)GetValue(ChannelProperty);
        set => SetValue(ChannelProperty, value);
    }

    /// <summary>Skalenbeleuchtung ein (Standard) oder aus.</summary>
    public bool IsLit
    {
        get => (bool)GetValue(IsLitProperty);
        set => SetValue(IsLitProperty, value);
    }

    /// <summary>
    /// Zeichnet Skalenfeld (zwischengespeichert), Zeiger und LED.
    /// </summary>
    /// <param name="drawingContext">Zeichenfläche.</param>
    protected override void OnRender(DrawingContext drawingContext)
    {
        Size size = RenderSize;
        if (size.Width < 20 || size.Height < 20)
        {
            return;
        }

        if (faceCache is null || faceCacheSize != size)
        {
            faceCache = createFace(size, VisualTreeHelper.GetDpi(this).PixelsPerDip);
            faceCacheSize = size;
        }

        Rect face = getFaceRect(size);
        drawingContext.DrawDrawing(faceCache);

        // Zeiger: unten an der (verdeckten) Achse, oben bis knapp über die Skala
        drawingContext.PushClip(new RectangleGeometry(face, 3, 3));
        Point pivot = getPivot(face);
        double radius = getScaleRadius(face);
        double angle = toAngle(Level - ReferenceLevelDecibels);
        Point tip = pointOnArc(pivot, radius * 1.04, angle);
        Point shadowTip = new(tip.X + 1.2, tip.Y + 1.5);
        drawingContext.DrawLine(NeedleShadowPen, new Point(pivot.X + 1.2, pivot.Y), shadowTip);
        drawingContext.DrawLine(NeedlePen, pivot, tip);
        drawingContext.Pop();

        // Abdeckung über der Achse mit Übersteuerungs-LED
        Rect shroud = getShroudRect(face);
        drawingContext.DrawRoundedRectangle(ShroudBrush, null, shroud, 2, 2);
        double ledRadius = Math.Max(2.2, shroud.Height * 0.22);
        drawingContext.DrawEllipse(IsPeak ? PeakOnBrush : PeakOffBrush, null,
            new Point(shroud.Right - shroud.Height * 0.62, shroud.Top + shroud.Height / 2), ledRadius, ledRadius);
    }

    /// <summary>
    /// Zeichnet Rahmen, beleuchtetes Skalenfeld, Skala und Aufdrucke.
    /// </summary>
    /// <param name="size">Größe des Elements.</param>
    /// <param name="pixelsPerDip">Skalierung für die Schrift.</param>
    /// <returns>Zeichnung des Skalenfelds.</returns>
    private DrawingGroup createFace(Size size, double pixelsPerDip)
    {
        var group = new DrawingGroup();
        using (DrawingContext context = group.Open())
        {
            // Rahmen und Skalenfeld (Hintergrundbeleuchtung: warmes Licht, zur Mitte heller)
            context.DrawRoundedRectangle(BezelBrush, null, new Rect(size), 5, 5);
            Rect face = getFaceRect(size);
            Brush faceBrush = IsLit
                ? new RadialGradientBrush(Color.FromRgb(0xFF, 0xF4, 0xD2), Color.FromRgb(0xE4, 0xC9, 0x8C))
                {
                    Center = new Point(0.5, 0.7),
                    GradientOrigin = new Point(0.5, 0.75),
                    RadiusX = 0.75,
                    RadiusY = 0.9
                }
                : new SolidColorBrush(Color.FromRgb(0x8E, 0x84, 0x6C));
            faceBrush.Freeze();
            context.DrawRoundedRectangle(faceBrush, null, face, 3, 3);

            Point pivot = getPivot(face);
            double radius = getScaleRadius(face);
            double fontSize = Math.Max(6.0, face.Height * 0.095);

            // Skalenbogen: schwarz bis 0 VU, darüber ein kräftiger roter Bogen
            context.DrawGeometry(null, new Pen(InkBrush, 1.0), createArc(pivot, radius, toAngle(-20.5), toAngle(0)));
            context.DrawGeometry(null, new Pen(RedZoneBrush, Math.Max(2.5, face.Height * 0.05)),
                createArc(pivot, radius + face.Height * 0.02, toAngle(0), toAngle(MaximumVu)));

            // Zwischenstriche
            var minorPen = new Pen(InkBrush, 0.8);
            foreach (double mark in MinorMarks)
            {
                double angle = toAngle(mark);
                context.DrawLine(mark > 0 ? new Pen(RedZoneBrush, 0.8) : minorPen,
                    pointOnArc(pivot, radius, angle), pointOnArc(pivot, radius * 1.045, angle));
            }

            // Beschriftete Striche
            foreach (double mark in ScaleMarks)
            {
                double angle = toAngle(mark);
                Brush brush = mark > 0 ? RedZoneBrush : InkBrush;
                context.DrawLine(new Pen(brush, 1.2), pointOnArc(pivot, radius, angle), pointOnArc(pivot, radius * 1.08, angle));

                var text = new FormattedText(Math.Abs(mark).ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture,
                    FlowDirection.LeftToRight, ScaleTypeface, fontSize, brush, pixelsPerDip);
                Point labelCenter = pointOnArc(pivot, radius * 1.14, angle);
                context.DrawText(text, new Point(labelCenter.X - text.Width / 2, labelCenter.Y - text.Height / 2));
            }

            // Vorzeichen an den Enden, "VU" in der Mitte, Kanal oben links
            drawLabel(context, "−", fontSize * 1.3, InkBrush, pointOnArc(pivot, radius * 0.86, toAngle(-20)), pixelsPerDip, LabelTypeface);
            drawLabel(context, "+", fontSize * 1.3, RedZoneBrush, pointOnArc(pivot, radius * 0.86, toAngle(MaximumVu)), pixelsPerDip, LabelTypeface);
            drawLabel(context, "VU", fontSize * 1.9, InkBrush, new Point(face.Left + face.Width / 2, face.Top + face.Height * 0.62), pixelsPerDip, LabelTypeface);
            if (!string.IsNullOrEmpty(Channel))
            {
                drawLabel(context, Channel, fontSize * 1.15, InkBrush, new Point(face.Left + face.Width * 0.09, face.Top + face.Height * 0.14), pixelsPerDip, LabelTypeface);
            }

            Rect shroud = getShroudRect(face);
            drawLabel(context, "PEAK", fontSize * 0.75, new SolidColorBrush(Color.FromRgb(0x9A, 0x9E, 0xA6)),
                new Point(shroud.Right - shroud.Height * 1.9, shroud.Top + shroud.Height / 2), pixelsPerDip, LabelTypeface);
        }

        group.Freeze();
        return group;
    }

    /// <summary>
    /// Zeichnet einen um den Mittelpunkt zentrierten Aufdruck.
    /// </summary>
    private static void drawLabel(DrawingContext context, string text, double fontSize, Brush brush, Point center,
        double pixelsPerDip, Typeface typeface)
    {
        var formatted = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, typeface, fontSize, brush, pixelsPerDip);
        context.DrawText(formatted, new Point(center.X - formatted.Width / 2, center.Y - formatted.Height / 2));
    }

    /// <summary>
    /// Rechnet einen VU-Wert in den Zeigerwinkel um (proportional zur Spannung).
    /// </summary>
    /// <param name="vu">Wert in VU.</param>
    /// <returns>Winkel in Grad (0 = senkrecht).</returns>
    private static double toAngle(double vu)
    {
        double position = Math.Pow(10, (vu - MaximumVu) / 20);
        position = Math.Clamp(position, 0, 1.04);
        return -HalfSweepDegrees + 2 * HalfSweepDegrees * position;
    }

    /// <summary>
    /// Punkt auf dem Kreis um die Zeigerachse.
    /// </summary>
    private static Point pointOnArc(Point pivot, double radius, double angleDegrees)
    {
        double radians = angleDegrees * Math.PI / 180;
        return new Point(pivot.X + radius * Math.Sin(radians), pivot.Y - radius * Math.Cos(radians));
    }

    /// <summary>
    /// Kreisbogen zwischen zwei Winkeln.
    /// </summary>
    private static Geometry createArc(Point pivot, double radius, double startDegrees, double endDegrees)
    {
        var geometry = new StreamGeometry();
        using (StreamGeometryContext context = geometry.Open())
        {
            context.BeginFigure(pointOnArc(pivot, radius, startDegrees), isFilled: false, isClosed: false);
            context.ArcTo(pointOnArc(pivot, radius, endDegrees), new Size(radius, radius), 0,
                isLargeArc: false, SweepDirection.Clockwise, isStroked: true, isSmoothJoin: false);
        }

        geometry.Freeze();
        return geometry;
    }

    /// <summary>Skalenfeld innerhalb des Rahmens.</summary>
    private static Rect getFaceRect(Size size) => new(4, 4, Math.Max(1, size.Width - 8), Math.Max(1, size.Height - 8));

    /// <summary>Zeigerachse (unterhalb des Skalenfelds verborgen).</summary>
    private static Point getPivot(Rect face) => new(face.Left + face.Width / 2, face.Bottom + face.Height * 0.08);

    /// <summary>Radius der Skala.</summary>
    private static double getScaleRadius(Rect face) => Math.Min(face.Height * 0.8, face.Width * 0.5);

    /// <summary>Abdeckung über der Achse am unteren Rand.</summary>
    private static Rect getShroudRect(Rect face) => new(face.Left, face.Bottom - face.Height * 0.2, face.Width, face.Height * 0.2);

    /// <summary>
    /// Friert einen Pinsel oder Stift ein (schneller, threadsicher).
    /// </summary>
    private static T freeze<T>(T freezable) where T : Freezable
    {
        freezable.Freeze();
        return freezable;
    }
}
