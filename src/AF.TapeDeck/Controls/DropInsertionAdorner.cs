using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;

namespace AF.TapeDeck.Controls;

/// <summary>
/// Einfügeindikator für Drag-and-drop in Listen: eine waagerechte Linie in
/// roter "Korrekturstift"-Farbe mit Pfeilspitzen an beiden Enden, gezeichnet
/// über dem Listenelement (Adorner-Ebene) – das Layout der Liste bleibt
/// dabei unverändert. Der Adorner ist für Mausereignisse unsichtbar, damit
/// die Drag-Ereignisse weiterhin die Liste erreichen.
/// </summary>
public sealed class DropInsertionAdorner : Adorner
{
    /// <summary>Seitlicher Abstand der Linie zum Listenrand.</summary>
    private const double Inset = 6.0;

    /// <summary>Größe der Pfeilspitzen.</summary>
    private const double ArrowSize = 5.0;

    private static readonly Brush MarkerBrush = createMarkerBrush();
    private static readonly Pen LinePen = createLinePen();

    /// <summary>
    /// Erstellt den Indikator für ein Element.
    /// </summary>
    /// <param name="adornedElement">Liste, über der die Linie gezeichnet wird.</param>
    public DropInsertionAdorner(UIElement adornedElement) : base(adornedElement)
    {
        IsHitTestVisible = false;
    }

    /// <summary>
    /// Senkrechte Position der Linie in Koordinaten des Listenelements
    /// (<c>double.NaN</c> = nicht anzeigen).
    /// </summary>
    public double LineY
    {
        get;
        set
        {
            if (field.Equals(value))
            {
                return;
            }

            field = value;
            InvalidateVisual();
        }
    } = double.NaN;

    /// <summary>
    /// Zeichnet Linie und Pfeilspitzen.
    /// </summary>
    /// <param name="drawingContext">Zeichenkontext.</param>
    protected override void OnRender(DrawingContext drawingContext)
    {
        double y = LineY;
        if (double.IsNaN(y))
        {
            return;
        }

        double width = AdornedElement.RenderSize.Width;
        drawingContext.DrawLine(LinePen, new Point(Inset, y), new Point(width - Inset, y));
        drawingContext.DrawGeometry(MarkerBrush, null, createArrow(Inset, y, pointsRight: true));
        drawingContext.DrawGeometry(MarkerBrush, null, createArrow(width - Inset, y, pointsRight: false));
    }

    /// <summary>
    /// Erzeugt eine dreieckige Pfeilspitze, deren Spitze auf (x, y) liegt.
    /// </summary>
    /// <param name="x">X-Position der Spitze.</param>
    /// <param name="y">Y-Position der Spitze.</param>
    /// <param name="pointsRight">True: zeigt nach rechts (linkes Linienende).</param>
    /// <returns>Eingefrorene Geometrie.</returns>
    private static StreamGeometry createArrow(double x, double y, bool pointsRight)
    {
        double baseX = pointsRight ? x - ArrowSize : x + ArrowSize;

        var geometry = new StreamGeometry();
        using (StreamGeometryContext context = geometry.Open())
        {
            context.BeginFigure(new Point(baseX, y - ArrowSize), isFilled: true, isClosed: true);
            context.LineTo(new Point(x, y), isStroked: true, isSmoothJoin: false);
            context.LineTo(new Point(baseX, y + ArrowSize), isStroked: true, isSmoothJoin: false);
        }

        geometry.Freeze();
        return geometry;
    }

    /// <summary>
    /// Erzeugt den eingefrorenen Pinsel der Markierung.
    /// </summary>
    /// <returns>Pinsel.</returns>
    private static Brush createMarkerBrush()
    {
        var brush = new SolidColorBrush(Color.FromRgb(0xC0, 0x39, 0x2B));
        brush.Freeze();
        return brush;
    }

    /// <summary>
    /// Erzeugt den eingefrorenen Stift der Linie.
    /// </summary>
    /// <returns>Stift.</returns>
    private static Pen createLinePen()
    {
        var pen = new Pen(MarkerBrush, 2.0);
        pen.Freeze();
        return pen;
    }
}
