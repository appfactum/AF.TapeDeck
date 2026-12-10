using System.Windows;
using System.Windows.Input;
using Microsoft.Win32;
using AF.TapeDeck.ViewModels;

namespace AF.TapeDeck;

/// <summary>
/// Aufnahmedialog im Kassetten-Layout (Name und Zielordner des Tapes).
/// Der Code-Behind enthält nur Ansichtsaufgaben: Fokus, Fenster verschieben,
/// Ordnerauswahl und das Schließen mit Ergebnis.
/// </summary>
public partial class TapeNameWindow : Window
{
    private readonly TapeNameViewModel viewModel;

    /// <summary>
    /// Erstellt den Dialog.
    /// </summary>
    /// <param name="viewModel">ViewModel mit Namensvorschlag und Ordner.</param>
    public TapeNameWindow(TapeNameViewModel viewModel)
    {
        this.viewModel = viewModel;
        InitializeComponent();
        DataContext = viewModel;

        // Namensfeld sofort bereit zum Überschreiben
        Loaded += (_, _) =>
        {
            nameBox.Focus();
            nameBox.SelectAll();
        };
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
    /// Wählt den Zielordner. Existiert der aktuelle Ordner noch nicht (z. B.
    /// der Standardordner vor der ersten Aufnahme), startet die Auswahl im
    /// nächsten vorhandenen übergeordneten Ordner.
    /// </summary>
    private void onChooseFolderClicked(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog
        {
            Title = "Choose the folder for the tape",
            InitialDirectory = findExistingFolder(viewModel.FolderPath)
        };

        if (dialog.ShowDialog(this) == true)
        {
            viewModel.FolderPath = dialog.FolderName;
        }
    }

    /// <summary>
    /// Bestätigt die Eingaben und schließt den Dialog mit Erfolg.
    /// </summary>
    private void onRecordClicked(object sender, RoutedEventArgs e)
    {
        if (!viewModel.CanRecord)
        {
            return;
        }

        viewModel.Confirm();
        DialogResult = true;
    }

    /// <summary>
    /// Liefert den Ordner selbst oder den nächsten vorhandenen übergeordneten Ordner.
    /// </summary>
    /// <param name="folderPath">Gewünschter Ordner.</param>
    /// <returns>Vorhandener Ordner oder leer.</returns>
    private static string findExistingFolder(string folderPath)
    {
        string? current = folderPath;
        while (!string.IsNullOrEmpty(current) && !Directory.Exists(current))
        {
            current = Path.GetDirectoryName(current);
        }

        return current ?? string.Empty;
    }
}
