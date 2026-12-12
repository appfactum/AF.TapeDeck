using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;
using AF.TapeDeck.Controls;
using AF.TapeDeck.Core.Playlists;
using AF.TapeDeck.Infrastructure;
using AF.TapeDeck.ViewModels;

namespace AF.TapeDeck;

/// <summary>
/// Kassettenfenster (Playlist) als geöffnete Kassettenhülle mit Titelleiste
/// und Einlegekarte. Die Reihenfolge der Titel lässt sich per
/// Drag-and-drop ändern (mit Einfügelinie als Indikator); auf den Papierkorb
/// gezogene Titel werden von der Kassette entfernt.
/// Der Code-Behind behandelt nur Ansichtsaufgaben: Fenster verschieben,
/// Dateidialoge (inkl. Mixtape laden/speichern), Drag-and-drop und
/// Doppelklick. Laden, Speichern und Fehlerbehandlung liegen im ViewModel
/// bzw. in der Core-API.
/// </summary>
public partial class CassetteWindow : Window
{
    /// <summary>Datenformat für das Verschieben von Titeln innerhalb der Liste.</summary>
    private const string TrackDragFormat = "AF.TapeDeck.TrackViewModel";

    /// <summary>Abstand zum Listenrand, ab dem beim Ziehen automatisch gescrollt wird.</summary>
    private const double AutoScrollEdge = 24.0;

    private readonly ICassetteHost viewModel;

    /// <summary>Mausposition beim Drücken (Startpunkt eines möglichen Ziehvorgangs).</summary>
    private Point dragStartPoint;

    /// <summary>Titel unter der Maus beim Drücken; wird zum Ziehvorgang, sobald die Maus weit genug bewegt wird.</summary>
    private TrackViewModel? dragCandidate;

    /// <summary>Einfügelinie während des Ziehens (oder <c>null</c>).</summary>
    private DropInsertionAdorner? insertionAdorner;

    /// <summary>ScrollViewer der Titelliste (für automatisches Scrollen beim Ziehen).</summary>
    private ScrollViewer? trackListScrollViewer;

    /// <summary>
    /// Erstellt die Kassette für das angegebene ViewModel.
    /// </summary>
    /// <param name="viewModel">Player mit Playlist und Deck.</param>
    public CassetteWindow(ICassetteHost viewModel)
    {
        this.viewModel = viewModel;
        InitializeComponent();
        DataContext = viewModel;
    }

    /// <summary>
    /// Rahmenloses Fenster: Ziehen an freien Flächen verschiebt die Kassette.
    /// </summary>
    private void onWindowMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed)
        {
            DragMove();
        }
    }

    /// <summary>
    /// Fügt Dateien hinzu; der erste neue Titel startet sofort.
    /// </summary>
    private void onAddFilesClicked(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "Add tracks to the cassette",
            Filter = viewModel.Playlist.FileDialogFilter,
            Multiselect = true
        };

        if (dialog.ShowDialog(this) == true)
        {
            viewModel.Playlist.AddPaths(dialog.FileNames, playImmediately: true);
        }
    }

    /// <summary>
    /// Fügt ganze Ordner hinzu (rekursiv).
    /// </summary>
    private void onAddFolderClicked(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog
        {
            Title = "Add folders to the cassette",
            Multiselect = true
        };

        if (dialog.ShowDialog(this) == true)
        {
            viewModel.Playlist.AddPaths(dialog.FolderNames);
        }
    }

    /// <summary>
    /// Lädt ein Mixtape (ersetzt die Titel der Kassette).
    /// </summary>
    private async void onLoadMixtapeClicked(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "Load mixtape, tape or playlist",
            Filter = viewModel.Playlist.MixtapeOpenFilter,
            DefaultExt = viewModel.Playlist.MixtapeExtension
        };

        if (dialog.ShowDialog(this) == true)
        {
            await viewModel.Playlist.LoadMixtapeAsync(dialog.FileName);
        }
    }

    /// <summary>
    /// Speichert die Kassette wahlweise als Mixtape-Liste (*.mixtape), als
    /// M3U-Playlist (*.m3u8, *.m3u) oder als
    /// Tape mit allen Titeln (*.tape). Enthält die Kassette Titel aus einem
    /// Tape, ist das Tape-Format vorausgewählt, da sich diese Titel nicht als
    /// Liste speichern lassen. Bei einer Audio-CD öffnet sich der Aufnahmedialog
    /// mit Format und Ziel (Tape oder Dateien); läuft eine Aufnahme, wird sie beendet.
    /// </summary>
    private async void onSaveMixtapeClicked(object sender, RoutedEventArgs e)
    {
        PlaylistViewModel playlist = viewModel.Playlist;
        // Läuft eine Aufnahme ("■ Stop recording") bzw. liegt eine Audio-CD ein (Format und
        // Ziel wählbar): der Aufnahmedialog übernimmt
        if (playlist.IsRecording || playlist.HasAudioCdTracks)
        {
            await TapeRecordingDialog.ToggleAsync(this, playlist);
            return;
        }

        bool preferTape = playlist.HasPackagedTracks;
        var dialog = new SaveFileDialog
        {
            Title = "Save mixtape or record tape",
            Filter = playlist.MixtapeSaveFilter,
            FilterIndex = preferTape ? 2 : 1,
            DefaultExt = preferTape ? playlist.TapeExtension : playlist.MixtapeExtension,
            AddExtension = true,
            OverwritePrompt = true,
            InitialDirectory = TapeNameViewModel.DefaultFolderPath,
            FileName = playlist.SuggestedFileName
        };

        if (dialog.ShowDialog(this) != true)
        {
            return;
        }

        // Endung fehlt nicht, da AddExtension die Erweiterung des gewählten Filters ergänzt
        string filePath = dialog.FileName;
        if (MixtapePackage.IsPackage(filePath))
        {
            // Tape aufnehmen: eine laufende CD muss zuerst gestoppt werden
            if (!TapeRecordingDialog.CheckAudioCdStopped(this, playlist))
            {
                return;
            }

            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(filePath)!);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                DeckMessage.Show(this, "Folder not available", $"The folder could not be created:\n{ex.Message}", DeckMessageKind.Error);
                return;
            }
        }

        await playlist.SaveAsync(filePath);
    }

    private void onCloseClicked(object sender, RoutedEventArgs e) => Close();

    /// <summary>
    /// Öffnet den Dialog "Find covers" für alle Musikdateien der Kassette.
    /// </summary>
    private void onFindCoversClicked(object sender, RoutedEventArgs e) =>
        CoverSearchWindow.ShowFor(this, viewModel.Playlist);

    /// <summary>
    /// Schaltet den Recorder (Mitschnitt anderer Anwendungen) im Rack unterhalb
    /// des Players ein. Er gehört zum Player und läuft daher weiter, wenn das
    /// Kassettenfenster schließt.
    /// </summary>
    private void onRecorderClicked(object sender, RoutedEventArgs e) =>
        (Application.Current.MainWindow as MainWindow)?.ShowRecorder();

    /// <summary>
    /// Öffnet den Dialog "CD info" für die eingelegte Audio-CD.
    /// </summary>
    private void onCdInfoClicked(object sender, RoutedEventArgs e)
    {
        if (viewModel.Playlist.CurrentAudioCd is { } audioCd)
        {
            new CdInfoWindow(new CdInfoEditViewModel(audioCd, viewModel.Playlist)) { Owner = this }.ShowDialog();
        }
    }

    /// <summary>
    /// Doppelklick auf eine Zeile spielt den Titel.
    /// </summary>
    private void onTrackDoubleClicked(object sender, MouseButtonEventArgs e)
    {
        if (trackList.SelectedItem is TrackViewModel track)
        {
            viewModel.Playlist.Play(track);
        }
    }

    /// <summary>
    /// Merkt sich den Titel unter der Maus als möglichen Ziehkandidaten.
    /// Das Ereignis wird nicht behandelt – Auswahl und Doppelklick
    /// funktionieren dadurch unverändert.
    /// </summary>
    private void onTrackListPreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        dragStartPoint = e.GetPosition(trackList);
        dragCandidate = findContainer(e.OriginalSource as DependencyObject)?.DataContext as TrackViewModel;
    }

    /// <summary>
    /// Startet das Ziehen, sobald die Maus über die System-Schwelle hinaus
    /// bewegt wurde. Der gezogene Eintrag wird währenddessen abgeblendet.
    /// </summary>
    private void onTrackListPreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (dragCandidate is null || e.LeftButton != MouseButtonState.Pressed)
        {
            return;
        }

        Vector delta = e.GetPosition(trackList) - dragStartPoint;
        if (Math.Abs(delta.X) < SystemParameters.MinimumHorizontalDragDistance
            && Math.Abs(delta.Y) < SystemParameters.MinimumVerticalDragDistance)
        {
            return;
        }

        TrackViewModel track = dragCandidate;
        dragCandidate = null;

        var container = trackList.ItemContainerGenerator.ContainerFromItem(track) as ListBoxItem;
        if (container is not null)
        {
            container.Opacity = 0.45;
        }

        try
        {
            // Blockiert bis zum Loslassen; DragOver/Drop werden währenddessen ausgelöst
            DragDrop.DoDragDrop(trackList, new DataObject(TrackDragFormat, track), DragDropEffects.Move);
        }
        finally
        {
            if (container is not null)
            {
                container.Opacity = 1.0;
            }

            removeInsertionLine();
            setTrackTrashHot(false);
        }
    }

    /// <summary>
    /// Während des Ziehens eines Titels: Einfügelinie anzeigen und am Rand
    /// automatisch scrollen. Dateien werden nicht behandelt und erreichen so
    /// den Drop-Handler des Fensters (Hinzufügen wie bisher).
    /// </summary>
    private void onTrackListDragOver(object sender, DragEventArgs e)
    {
        if (!e.Data.GetDataPresent(TrackDragFormat))
        {
            return;
        }

        e.Effects = DragDropEffects.Move;
        e.Handled = true;

        Point position = e.GetPosition(trackList);
        autoScroll(position);
        getInsertionIndex(position, out double lineY);
        showInsertionLine(lineY);
    }

    /// <summary>
    /// Entfernt die Einfügelinie, wenn die Maus die Liste verlässt. Wechsel
    /// zwischen Einträgen innerhalb der Liste werden ignoriert (kein Flackern).
    /// </summary>
    private void onTrackListDragLeave(object sender, DragEventArgs e)
    {
        if (!new Rect(trackList.RenderSize).Contains(e.GetPosition(trackList)))
        {
            removeInsertionLine();
        }
    }

    /// <summary>
    /// Legt den gezogenen Titel an der angezeigten Einfügeposition ab.
    /// </summary>
    private void onTrackListDrop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(TrackDragFormat) is not TrackViewModel track)
        {
            return;
        }

        e.Handled = true;
        int insertionIndex = getInsertionIndex(e.GetPosition(trackList), out _);
        removeInsertionLine();
        viewModel.Playlist.MoveTrack(track, insertionIndex);
    }

    /// <summary>
    /// Über dem Papierkorb: nur gezogene Titel werden angenommen; der Deckel öffnet sich.
    /// </summary>
    private void onTrackTrashDragOver(object sender, DragEventArgs e)
    {
        bool isTrack = e.Data.GetDataPresent(TrackDragFormat);
        e.Effects = isTrack ? DragDropEffects.Move : DragDropEffects.None;
        setTrackTrashHot(isTrack);
        e.Handled = true;
    }

    private void onTrackTrashDragLeave(object sender, DragEventArgs e) => setTrackTrashHot(false);

    /// <summary>
    /// Titel auf den Papierkorb gelegt: von der Kassette entfernen – die
    /// Musikdatei bleibt erhalten.
    /// </summary>
    private void onTrackTrashDrop(object sender, DragEventArgs e)
    {
        setTrackTrashHot(false);
        if (e.Data.GetData(TrackDragFormat) is TrackViewModel track)
        {
            viewModel.Playlist.RemoveTrack(track);
        }

        e.Handled = true;
    }

    /// <summary>
    /// Öffnet bzw. schließt den Deckel des Papierkorbs (Hervorhebung).
    /// </summary>
    /// <param name="isHot">True, solange ein Titel darüber schwebt.</param>
    private void setTrackTrashHot(bool isHot) => trackTrashBin.Tag = isHot ? "Hot" : null;

    /// <summary>
    /// Ermittelt die Einfügeposition unter der Maus: obere Hälfte eines
    /// Eintrags = davor, untere Hälfte = dahinter, freie Fläche = ans Ende.
    /// </summary>
    /// <param name="position">Mausposition in Listenkoordinaten.</param>
    /// <param name="lineY">Senkrechte Position der Einfügelinie.</param>
    /// <returns>Einfügeposition (0 … Anzahl).</returns>
    private int getInsertionIndex(Point position, out double lineY)
    {
        if (findContainer(trackList.InputHitTest(position) as DependencyObject) is ListBoxItem item)
        {
            int index = trackList.ItemContainerGenerator.IndexFromContainer(item);
            double top = item.TranslatePoint(new Point(), trackList).Y;
            bool insertAfter = position.Y > top + item.ActualHeight / 2;

            lineY = insertAfter ? top + item.ActualHeight : top;
            return insertAfter ? index + 1 : index;
        }

        // Freie Fläche unterhalb des letzten Eintrags → ans Ende
        int count = trackList.Items.Count;
        lineY = count > 0 && trackList.ItemContainerGenerator.ContainerFromIndex(count - 1) is ListBoxItem last
            ? last.TranslatePoint(new Point(0, last.ActualHeight), trackList).Y
            : double.NaN;
        return count;
    }

    /// <summary>
    /// Zeigt die Einfügelinie an der angegebenen Position (legt den Adorner bei Bedarf an).
    /// </summary>
    /// <param name="lineY">Senkrechte Position in Listenkoordinaten.</param>
    private void showInsertionLine(double lineY)
    {
        if (insertionAdorner is null)
        {
            AdornerLayer? layer = AdornerLayer.GetAdornerLayer(trackList);
            if (layer is null)
            {
                return;
            }

            insertionAdorner = new DropInsertionAdorner(trackList);
            layer.Add(insertionAdorner);
        }

        insertionAdorner.LineY = lineY;
    }

    /// <summary>
    /// Entfernt die Einfügelinie.
    /// </summary>
    private void removeInsertionLine()
    {
        if (insertionAdorner is null)
        {
            return;
        }

        AdornerLayer.GetAdornerLayer(trackList)?.Remove(insertionAdorner);
        insertionAdorner = null;
    }

    /// <summary>
    /// Scrollt die Liste, wenn beim Ziehen der obere oder untere Rand erreicht
    /// wird (DragOver wird auch ohne Mausbewegung regelmäßig ausgelöst).
    /// </summary>
    /// <param name="position">Mausposition in Listenkoordinaten.</param>
    private void autoScroll(Point position)
    {
        trackListScrollViewer ??= findDescendant<ScrollViewer>(trackList);
        if (trackListScrollViewer is null)
        {
            return;
        }

        if (position.Y < AutoScrollEdge)
        {
            trackListScrollViewer.LineUp();
        }
        else if (position.Y > trackList.ActualHeight - AutoScrollEdge)
        {
            trackListScrollViewer.LineDown();
        }
    }

    /// <summary>
    /// Sucht vom angeklickten Element aufwärts den zugehörigen Listeneintrag.
    /// </summary>
    /// <param name="element">Ausgangselement (z. B. ein TextBlock im Eintrag).</param>
    /// <returns>Der Listeneintrag oder <c>null</c>.</returns>
    private static ListBoxItem? findContainer(DependencyObject? element)
    {
        while (element is not null and not ListBoxItem)
        {
            element = element is Visual
                ? VisualTreeHelper.GetParent(element)
                : LogicalTreeHelper.GetParent(element);
        }

        return element as ListBoxItem;
    }

    /// <summary>
    /// Sucht das erste Nachfahrenelement eines Typs im visuellen Baum.
    /// </summary>
    /// <typeparam name="T">Gesuchter Typ.</typeparam>
    /// <param name="root">Startelement.</param>
    /// <returns>Gefundenes Element oder <c>null</c>.</returns>
    private static T? findDescendant<T>(DependencyObject root) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(root, i);
            if (child is T match)
            {
                return match;
            }

            if (findDescendant<T>(child) is T nested)
            {
                return nested;
            }
        }

        return null;
    }

    /// <summary>
    /// Zeigt beim Ziehen über die Kassette an, ob ein Drop möglich ist.
    /// </summary>
    private void onDragOver(object sender, DragEventArgs e)
    {
        e.Effects = DropHelper.ContainsAudio(e.Data) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    /// <summary>
    /// Fallengelassene Dateien/Ordner kommen auf die Kassette; ein einzelnes
    /// Mixtape wird geladen.
    /// </summary>
    private async void onDrop(object sender, DragEventArgs e)
    {
        if (DropHelper.TryGetPaths(e.Data, out string[]? paths))
        {
            await viewModel.Playlist.OpenPathsAsync(paths);
        }
    }
}
