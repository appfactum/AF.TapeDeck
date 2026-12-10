using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;

namespace AF.TapeDeck.Controls;

/// <summary>
/// Zeichnet während eines Drag-Vorgangs ein Abbild des gezogenen Elements
/// (z. B. eines Kassettenrückens) unter dem Mauszeiger – leicht schräg und mit
/// Schatten, als würde es in der Hand getragen. Das Abbild ist eine Live-Kopie
/// per VisualBrush; das Original bleibt an seinem Platz. Der Adorner liegt über
/// dem gesamten Fensterinhalt und ist für Mausereignisse unsichtbar, damit die
/// Drag-Ereignisse weiterhin die Ziele darunter erreichen.
/// </summary>
public sealed class DragGhostAdorner : Adorner
{
    /// <summary>Neigung des getragenen Abbilds in Grad.</summary>
    private const double TiltAngle = -6.0;

    /// <summary>Versatz des Schattens.</summary>
    private static readonly Vector ShadowOffset = new(4, 6);

    /// <summary>Halbtransparenter Schatten unter dem Abbild.</summary>
    private static readonly Brush ShadowBrush = createShadowBrush();

    /// <summary>Live-Abbild des gezogenen Elements.</summary>
    private readonly VisualBrush ghostBrush;

    /// <summary>Größe des gezogenen Elements.</summary>
    private readonly Size ghostSize;

    /// <summary>Greifpunkt innerhalb des Elements (dort "hält" die Maus das Abbild).</summary>
    private readonly Point hotspot;

    /// <summary>Aktuelle Mausposition in Koordinaten des Fensterinhalts.</summary>
    private Point position;

    /// <summary>
    /// Erstellt das Abbild.
    /// </summary>
    /// <param name="adornedElement">Fensterinhalt, über dem gezeichnet wird.</param>
    /// <param name="source">Gezogenes Element (z. B. der Container einer Kassette).</param>
    /// <param name="hotspot">Greifpunkt relativ zum gezogenen Element.</param>
    public DragGhostAdorner(UIElement adornedElement, FrameworkElement source, Point hotspot) : base(adornedElement)
    {
        ghostBrush = new VisualBrush(source) { Opacity = 0.9, Stretch = Stretch.Fill };
        ghostSize = new Size(source.ActualWidth, source.ActualHeight);
        this.hotspot = hotspot;
        IsHitTestVisible = false;
    }

    /// <summary>
    /// Bewegt das Abbild zur angegebenen Mausposition.
    /// </summary>
    /// <param name="mousePosition">Mausposition in Koordinaten des Fensterinhalts.</param>
    public void MoveTo(Point mousePosition)
    {
        position = mousePosition;
        InvalidateVisual();
    }

    /// <summary>
    /// Zeichnet Schatten und Abbild, um den Greifpunkt geneigt.
    /// </summary>
    /// <param name="drawingContext">Zeichenkontext.</param>
    protected override void OnRender(DrawingContext drawingContext)
    {
        var bounds = new Rect(position - (Vector)hotspot, ghostSize);

        drawingContext.PushTransform(new RotateTransform(TiltAngle, position.X, position.Y));
        drawingContext.DrawRoundedRectangle(ShadowBrush, null, Rect.Offset(bounds, ShadowOffset), 3, 3);
        drawingContext.DrawRectangle(ghostBrush, null, bounds);
        drawingContext.Pop();
    }

    /// <summary>
    /// Erzeugt den eingefrorenen Schattenpinsel.
    /// </summary>
    /// <returns>Pinsel.</returns>
    private static Brush createShadowBrush()
    {
        var brush = new SolidColorBrush(Color.FromArgb(0x70, 0x00, 0x00, 0x00));
        brush.Freeze();
        return brush;
    }
}
