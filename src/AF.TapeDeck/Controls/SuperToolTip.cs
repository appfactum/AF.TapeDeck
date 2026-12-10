using System.Windows;
using System.Windows.Controls;

namespace AF.TapeDeck.Controls;

/// <summary>
/// Erweiterter Tooltip ("SuperTooltip") im Stil des Kassettendecks: zeigt einen
/// Titel (in LED-Farbe), einen erklärenden Text und optional einen Tipp, der
/// durch eine Trennlinie abgesetzt ist. Leere Bereiche werden ausgeblendet.
/// Aussehen und Template liefert der implizite Stil in <c>Themes/DeckTheme.xaml</c>.
/// </summary>
/// <remarks>
/// Die Eigenschaften sind Dependency Properties, damit sie gebunden werden
/// können (z. B. <c>Title="{Binding Name}"</c>); deshalb ist hier kein
/// <c>field</c>-Schlüsselwort möglich. Für statische Texte gibt es die
/// kompakte Schreibweise <see cref="SuperTipExtension"/>.
/// </remarks>
public class SuperToolTip : ToolTip
{
    /// <summary>Dependency Property für <see cref="Title"/>.</summary>
    public static readonly DependencyProperty TitleProperty = registerText(nameof(Title));

    /// <summary>Dependency Property für <see cref="Text"/>.</summary>
    public static readonly DependencyProperty TextProperty = registerText(nameof(Text));

    /// <summary>Dependency Property für <see cref="Hint"/>.</summary>
    public static readonly DependencyProperty HintProperty = registerText(nameof(Hint));

    /// <summary>Überschrift des Tooltips (fett, in LED-Farbe).</summary>
    public string Title
    {
        get => (string)GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    /// <summary>Erklärender Text (wird umbrochen).</summary>
    public string Text
    {
        get => (string)GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    /// <summary>Optionaler Tipp unter einer Trennlinie; leer = ausgeblendet.</summary>
    public string Hint
    {
        get => (string)GetValue(HintProperty);
        set => SetValue(HintProperty, value);
    }

    /// <summary>
    /// Registriert eine Text-Eigenschaft. Null wird zu einem Leerstring
    /// gezwungen, damit das Template nur auf "" prüfen muss (z. B. bei einer
    /// Bindung, die noch keinen Wert liefert).
    /// </summary>
    /// <param name="name">Name der Eigenschaft.</param>
    /// <returns>Die registrierte Dependency Property.</returns>
    private static DependencyProperty registerText(string name) =>
        DependencyProperty.Register(name, typeof(string), typeof(SuperToolTip),
            new PropertyMetadata(string.Empty, null, static (_, value) => value ?? string.Empty));
}
