using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;

namespace AF.TapeDeck.Controls;

/// <summary>
/// Markup-Erweiterung für die kompakte Schreibweise eines
/// <see cref="SuperToolTip"/> mit festen Texten direkt im Attribut:
/// <c>ToolTip="{controls:SuperTip Play, Text='Starts playback.', Hint='…'}"</c>.
/// Jeder Aufruf erzeugt eine eigene Instanz (ein ToolTip darf nur einem
/// Element gehören). Zusätzlich wird der Tooltip auch auf deaktivierten
/// Elementen angezeigt – gerade dort erklärt er, wofür die Taste da ist.
/// </summary>
/// <remarks>
/// Nicht in Style-Settern verwenden: Dort würde nur eine Instanz für alle
/// Elemente erzeugt. Für gebundene Texte das Element <see cref="SuperToolTip"/>
/// direkt verwenden.
/// </remarks>
[MarkupExtensionReturnType(typeof(SuperToolTip))]
public sealed class SuperTipExtension : MarkupExtension
{
    /// <summary>
    /// Erzeugt eine leere Erweiterung (alle Texte über benannte Parameter).
    /// </summary>
    public SuperTipExtension()
    {
    }

    /// <summary>
    /// Erzeugt die Erweiterung mit dem Titel als Positionsparameter.
    /// </summary>
    /// <param name="title">Überschrift des Tooltips.</param>
    public SuperTipExtension(string title) => Title = title;

    /// <summary>Überschrift des Tooltips.</summary>
    [ConstructorArgument("title")]
    public string Title { get; set; } = string.Empty;

    /// <summary>Erklärender Text.</summary>
    public string Text { get; set; } = string.Empty;

    /// <summary>Optionaler Tipp.</summary>
    public string Hint { get; set; } = string.Empty;

    /// <summary>
    /// Liefert einen neuen <see cref="SuperToolTip"/> und schaltet am
    /// Zielelement die Anzeige auch im deaktivierten Zustand ein.
    /// </summary>
    /// <param name="serviceProvider">Dienste des XAML-Parsers.</param>
    /// <returns>Der erzeugte Tooltip.</returns>
    public override object ProvideValue(IServiceProvider serviceProvider)
    {
        if (serviceProvider.GetService(typeof(IProvideValueTarget)) is IProvideValueTarget { TargetObject: DependencyObject target })
        {
            ToolTipService.SetShowOnDisabled(target, true);
        }

        return new SuperToolTip { Title = Title, Text = Text, Hint = Hint };
    }
}
