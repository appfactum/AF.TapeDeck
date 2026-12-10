using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using AF.TapeDeck.Infrastructure;

namespace AF.TapeDeck.Controls;

/// <summary>
/// Darstellung einer Compact Cassette in Originalproportionen mit
/// beschriftetem Etikett und laufenden Spulen. Rein visuell: Beschriftung,
/// Laufzustand und Bandverteilung werden per Bindung vorgegeben (typisch aus
/// dem DeckViewModel). Skaliert verlustfrei auf jede Größe.
/// </summary>
public partial class CassetteView : UserControl
{
    /// <summary>Bezeichnet die Eigenschaft <see cref="LabelText"/>.</summary>
    public static readonly DependencyProperty LabelTextProperty =
        DependencyProperty.Register(nameof(LabelText), typeof(string), typeof(CassetteView), new PropertyMetadata(string.Empty));

    /// <summary>Bezeichnet die Eigenschaft <see cref="IsSpinning"/>.</summary>
    public static readonly DependencyProperty IsSpinningProperty =
        DependencyProperty.Register(nameof(IsSpinning), typeof(bool), typeof(CassetteView), new PropertyMetadata(false));

    /// <summary>Bezeichnet die Eigenschaft <see cref="TapeLeft"/>.</summary>
    public static readonly DependencyProperty TapeLeftProperty =
        DependencyProperty.Register(nameof(TapeLeft), typeof(double), typeof(CassetteView), new PropertyMetadata(1.0));

    /// <summary>Bezeichnet die Eigenschaft <see cref="TapeRight"/>.</summary>
    public static readonly DependencyProperty TapeRightProperty =
        DependencyProperty.Register(nameof(TapeRight), typeof(double), typeof(CassetteView), new PropertyMetadata(0.0));

    /// <summary>Bezeichnet die Eigenschaft <see cref="CassetteColor"/>.</summary>
    public static readonly DependencyProperty CassetteColorProperty =
        DependencyProperty.Register(nameof(CassetteColor), typeof(Color), typeof(CassetteView),
            new PropertyMetadata(CassetteColors.Default, static (sender, _) => ((CassetteView)sender).applyCassetteColor()));

    /// <summary>Bezeichnet die Eigenschaft <see cref="LengthText"/>.</summary>
    public static readonly DependencyProperty LengthTextProperty =
        DependencyProperty.Register(nameof(LengthText), typeof(string), typeof(CassetteView), new PropertyMetadata("C-90"));

    /// <summary>Helligkeit des unteren Verlaufsendes im Farbband (0..1).</summary>
    private const float BandShadeFactor = 0.62f;

    /// <summary>
    /// Erstellt die Kassettendarstellung.
    /// </summary>
    public CassetteView()
    {
        InitializeComponent();
        applyCassetteColor();
    }

    /// <summary>
    /// Bandlängen-Aufdruck rechts auf dem Farbband, z. B. "C-60"
    /// (Standard "C-90" für eine leere Kassette).
    /// </summary>
    public string LengthText
    {
        get => (string)GetValue(LengthTextProperty);
        set => SetValue(LengthTextProperty, value);
    }

    /// <summary>
    /// Farbe der Kassette (Farbband des Etiketts), passend zum Rücken im
    /// Regal, z. B. <c>CassetteColor="{Binding Deck.CassetteColor}"</c>.
    /// </summary>
    public Color CassetteColor
    {
        get => (Color)GetValue(CassetteColorProperty);
        set => SetValue(CassetteColorProperty, value);
    }

    /// <summary>Handschriftliche Beschriftung des Etiketts (z. B. Albumname).</summary>
    public string LabelText
    {
        get => (string)GetValue(LabelTextProperty);
        set => SetValue(LabelTextProperty, value);
    }

    /// <summary>True, solange sich die Spulen drehen sollen.</summary>
    public bool IsSpinning
    {
        get => (bool)GetValue(IsSpinningProperty);
        set => SetValue(IsSpinningProperty, value);
    }

    /// <summary>Bandmenge auf der linken Spule (0..1).</summary>
    public double TapeLeft
    {
        get => (double)GetValue(TapeLeftProperty);
        set => SetValue(TapeLeftProperty, value);
    }

    /// <summary>Bandmenge auf der rechten Spule (0..1).</summary>
    public double TapeRight
    {
        get => (double)GetValue(TapeRightProperty);
        set => SetValue(TapeRightProperty, value);
    }

    /// <summary>
    /// Färbt das Farbband: Verlauf von der Kassettenfarbe zu einer dunkleren
    /// Variante (wie bedrucktes Glanzpapier). Der Pinsel wird eingefroren.
    /// </summary>
    private void applyCassetteColor()
    {
        Color top = CassetteColor;
        Color bottom = Color.FromArgb(top.A, shade(top.R), shade(top.G), shade(top.B));

        var brush = new LinearGradientBrush(top, bottom, 90.0);
        brush.Freeze();
        colorBand.Background = brush;
    }

    /// <summary>
    /// Dunkelt einen Farbkanal ab.
    /// </summary>
    /// <param name="channel">Kanalwert 0..255.</param>
    /// <returns>Abgedunkelter Kanalwert.</returns>
    private static byte shade(byte channel) => (byte)(channel * BandShadeFactor);
}
