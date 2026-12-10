using System.Windows;
using System.Windows.Input;
using AF.TapeDeck.ViewModels;

namespace AF.TapeDeck;

/// <summary>
/// Dialog "CD info" (Interpret, Album, Jahr, Titelnamen einer Audio-CD,
/// Kontakt-E-Mail für GnuDB). Der Code-Behind enthält nur Ansichtsaufgaben:
/// Fokus, Fenster verschieben und die Tasten.
/// </summary>
/// <example>
/// <code>
/// var dialog = new CdInfoWindow(new CdInfoEditViewModel(cd, playlist)) { Owner = this };
/// dialog.ShowDialog();
/// </code>
/// </example>
public partial class CdInfoWindow : Window
{
    private readonly CdInfoEditViewModel viewModel;

    /// <summary>
    /// Erstellt den Dialog.
    /// </summary>
    /// <param name="viewModel">ViewModel mit den Angaben der CD.</param>
    public CdInfoWindow(CdInfoEditViewModel viewModel)
    {
        this.viewModel = viewModel;
        InitializeComponent();
        DataContext = viewModel;
        Loaded += (_, _) => artistBox.Focus();
    }

    /// <summary>
    /// Rahmenloses Fenster: Ziehen an freien Flächen verschiebt den Dialog.
    /// </summary>
    private void onWindowMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed)
        {
            DragMove();
        }
    }

    /// <summary>
    /// Sucht in allen Quellen erneut; der Dialog bleibt offen und zeigt das Ergebnis.
    /// </summary>
    private async void onSearchAgainClicked(object sender, RoutedEventArgs e) => await viewModel.SearchAgainAsync();

    /// <summary>
    /// Speichert und schließt den Dialog (bleibt bei ungültiger Eingabe offen).
    /// </summary>
    private void onSaveClicked(object sender, RoutedEventArgs e)
    {
        if (viewModel.Save())
        {
            DialogResult = true;
        }
    }
}
