using System.Windows;
using System.Windows.Input;
using AF.TapeDeck.Core.AudioCd;
using AF.TapeDeck.Infrastructure;
using AF.TapeDeck.ViewModels;

namespace AF.TapeDeck;

/// <summary>
/// Hauptfenster von AF.TAPEDECK: ein HiFi-Rack aus dem Player und – darunter,
/// per Taste RECORDER eingeschaltet – dem Kassettenrecorder. Rahmenlos, per
/// Ziehen verschiebbar, über die Netztaste beendbar und mit einblendbarem
/// Mixtape-Regal. Der Code-Behind enthält nur Ansichtsaufgaben: Fenster
/// verschieben, Kassettenfenster öffnen, Recorder ein-/ausschalten,
/// Drag-and-drop und Fehlermeldungen. Alle Bedienung läuft über Bindungen.
/// </summary>
public partial class MainWindow : Window
{
    private readonly MainViewModel viewModel;

    /// <summary>Geöffnetes Kassettenfenster (oder <c>null</c>).</summary>
    private CassetteWindow? cassetteWindow;

    /// <summary>Walkman-Modus (Mini-Player) oder <c>null</c>, solange das Deck angezeigt wird.</summary>
    private WalkmanWindow? walkmanWindow;

    /// <summary>Meldet eingelegte und entnommene Datenträger (Audio-CDs).</summary>
    private MediaChangeWatcher? mediaWatcher;

    /// <summary>
    /// Erstellt das Fenster für das angegebene ViewModel.
    /// </summary>
    /// <param name="viewModel">Wurzel-ViewModel.</param>
    public MainWindow(MainViewModel viewModel)
    {
        this.viewModel = viewModel;
        InitializeComponent();
        DataContext = viewModel;
        viewModel.ErrorOccurred += onErrorOccurred;
        viewModel.PlaybackBlocked += onPlaybackBlocked;
        viewModel.RecordingFinished += onRecordingFinished;
        viewModel.Playlist.AudioCdInserted += onAudioCdInserted;
    }

    /// <summary>
    /// Sobald das Fenster ein Handle hat: auf eingelegte/entnommene
    /// Datenträger achten, damit Audio-CDs im Regal erscheinen und verschwinden.
    /// </summary>
    /// <param name="e">Ereignisdaten.</param>
    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        mediaWatcher = new MediaChangeWatcher(this);
        mediaWatcher.VolumesChanged += (_, _) => _ = viewModel.Playlist.RefreshAudioCdsAsync();
    }

    /// <summary>
    /// Neue Audio-CD: Regal einblenden, damit die CD-Kassette sofort zu sehen ist.
    /// </summary>
    private void onAudioCdInserted(object? sender, AudioCdInfo audioCd) =>
        shelfToggle.IsChecked = true;

    /// <summary>
    /// Holt das Fenster nach vorn, z. B. wenn AF.TAPEDECK ein zweites Mal
    /// gestartet wurde (minimiert → wiederherstellen, dann aktivieren).
    /// </summary>
    public void BringToFront()
    {
        // Im Walkman-Modus kommt der Walkman nach vorn, nicht das versteckte Rack
        if (walkmanWindow is not null)
        {
            walkmanWindow.Activate();
            return;
        }

        if (WindowState == WindowState.Minimized)
        {
            WindowState = WindowState.Normal;
        }

        Show();
        Activate();

        // Kurzes Topmost erzwingt die Anzeige über anderen Fenstern, ohne dauerhaft oben zu bleiben
        Topmost = true;
        Topmost = false;
        Focus();
    }

    /// <summary>
    /// Schaltet den Recorder im Rack ein (falls er aus ist) und holt den Player
    /// nach vorn – z. B. über „● Recorder …“ im Kassettenfenster.
    /// </summary>
    public async void ShowRecorder()
    {
        // Der Recorder steht im Rack: aus dem Walkman-Modus zurück zum Deck
        showDeck();
        BringToFront();
        await recorderUnit.SwitchOnAsync(viewModel);
    }

    /// <summary>
    /// Vor dem Schließen: einen eingeschalteten Recorder geordnet ausschalten
    /// (Aufnahme stoppen, letzte Titel speichern); danach schließt der Player erneut.
    /// </summary>
    /// <param name="e">Ereignisdaten.</param>
    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        // Walkman schließen (merkt sich Form und Position)
        walkmanWindow?.CloseForShutdown();
        walkmanWindow = null;

        // Tuner aus: Radio stoppen, damit die Kassette an ihrer Stelle gespeichert wird
        tunerUnit.SwitchOff();

        // Läuft der Recorder noch: zuerst Aufnahme beenden und die letzten Titel speichern lassen
        if (recorderUnit.IsOn)
        {
            e.Cancel = true;
            _ = closeAfterRecorderAsync();
            return;
        }

        base.OnClosing(e);
    }

    /// <summary>
    /// Schaltet den Recorder geordnet aus und schließt danach den Player.
    /// </summary>
    /// <returns>Task des Schließens.</returns>
    private async Task closeAfterRecorderAsync()
    {
        // Erst OnClosing verlassen: Close() während des laufenden Schließens wäre unzulässig
        await Task.Yield();
        await recorderUnit.SwitchOffAsync();
        Close();
    }

    /// <summary>
    /// Meldet sich beim Schließen vom ViewModel ab.
    /// </summary>
    /// <param name="e">Ereignisdaten.</param>
    protected override void OnClosed(EventArgs e)
    {
        viewModel.ErrorOccurred -= onErrorOccurred;
        viewModel.PlaybackBlocked -= onPlaybackBlocked;
        viewModel.RecordingFinished -= onRecordingFinished;
        viewModel.Playlist.AudioCdInserted -= onAudioCdInserted;
        mediaWatcher?.Dispose();
        base.OnClosed(e);
    }

    /// <summary>
    /// Rahmenloses Fenster: Ziehen an freien Flächen verschiebt den Player.
    /// Tasten, Drehregler und Kassettenklappe verbrauchen ihre Klicks selbst
    /// und lösen daher kein Verschieben aus.
    /// </summary>
    private void onWindowMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed)
        {
            DragMove();
        }
    }

    /// <summary>
    /// Netztaste: beendet das Programm (das Hauptfenster schließen beendet
    /// die Anwendung; der Player wird in App.OnExit freigegeben).
    /// </summary>
    private void onPowerClicked(object sender, RoutedEventArgs e) => Close();

    private void onEjectClicked(object sender, RoutedEventArgs e) => openCassette();

    /// <summary>
    /// Taste WALKMAN: das Rack weicht dem Mini-Player.
    /// </summary>
    private void onWalkmanClicked(object sender, RoutedEventArgs e) => showWalkman();

    /// <summary>
    /// Strg+M: in den Walkman-Modus wechseln.
    /// </summary>
    private void onWindowKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.M && Keyboard.Modifiers == ModifierKeys.Control)
        {
            e.Handled = true;
            showWalkman();
        }
    }

    /// <summary>
    /// Walkman-Modus: Mini-Player zeigen und das Rack ausblenden. Wiedergabe,
    /// Tuner und Recorder laufen unverändert weiter; ein offenes
    /// Kassettenfenster bleibt offen.
    /// </summary>
    private void showWalkman()
    {
        if (walkmanWindow is null)
        {
            walkmanWindow = new WalkmanWindow(viewModel);
            walkmanWindow.DeckRequested += (_, _) => showDeck();
            walkmanWindow.CassetteRequested += (_, _) => openCassette();
        }

        walkmanWindow.Show();

        // Ein offenes Kassettenfenster wandert zum Walkman (bleibt so über ihm, auch mit ON TOP)
        if (cassetteWindow is not null)
        {
            cassetteWindow.Owner = walkmanWindow;
        }

        walkmanWindow.Activate();
        Hide();
    }

    /// <summary>
    /// Zurück zum Deck: Walkman schließen (Form und Position werden gespeichert)
    /// und das Rack wieder zeigen.
    /// </summary>
    private void showDeck()
    {
        if (walkmanWindow is null)
        {
            return;
        }

        WalkmanWindow closingWalkman = walkmanWindow;
        walkmanWindow = null;
        Show();

        // Kassettenfenster zurück ans Rack hängen – sonst schlösse es mit dem Walkman
        if (cassetteWindow is not null)
        {
            cassetteWindow.Owner = this;
        }

        Activate();
        closingWalkman.CloseForShutdown();
    }

    /// <summary>
    /// Taste RECORDER: schaltet den Recorder im Rack ein bzw. aus. Die LED der
    /// Taste folgt dem tatsächlichen Zustand (siehe <see cref="onRecorderPowerChanged"/>),
    /// nicht dem Klick – beim Ausschalten leuchtet sie, bis alles gespeichert ist.
    /// </summary>
    private async void onRecorderToggleClicked(object sender, RoutedEventArgs e)
    {
        recorderToggle.IsChecked = recorderUnit.IsOn;
        if (recorderUnit.IsOn)
        {
            await recorderUnit.SwitchOffAsync();
        }
        else
        {
            await recorderUnit.SwitchOnAsync(viewModel);
        }
    }

    /// <summary>
    /// Taste TUNER: schaltet den Radio-Tuner im Rack ein bzw. aus. Die LED folgt dem Tuner.
    /// </summary>
    private void onTunerToggleClicked(object sender, RoutedEventArgs e)
    {
        tunerToggle.IsChecked = tunerUnit.IsOn;
        if (tunerUnit.IsOn)
        {
            tunerUnit.SwitchOff();
        }
        else
        {
            tunerUnit.SwitchOn(viewModel.Player, viewModel.TunerOutput);
        }
    }

    /// <summary>
    /// REC am Tuner: Recorder einschalten und das Radio aufnehmen – bzw. eine
    /// laufende Aufnahme vom Tuner beenden.
    /// </summary>
    private async void onTunerRecordRequested(object? sender, EventArgs e)
    {
        if (recorderUnit.IsTunerRecording)
        {
            recorderUnit.StopTunerRecording();
            return;
        }

        await recorderUnit.SwitchOnAsync(viewModel);
        await recorderUnit.RecordTunerAsync();
    }

    /// <summary>
    /// Tuner ein- oder ausgeschaltet (auch über seine eigene Netztaste): LED der Taste TUNER nachführen.
    /// </summary>
    private void onTunerPowerChanged(object? sender, EventArgs e) =>
        tunerToggle.IsChecked = tunerUnit.IsOn;

    /// <summary>
    /// Recorder ein- oder ausgeschaltet (auch über seine eigene Netztaste): LED der Taste RECORDER nachführen.
    /// </summary>
    private void onRecorderPowerChanged(object? sender, EventArgs e) =>
        recorderToggle.IsChecked = recorderUnit.IsOn;

    /// <summary>
    /// REC-Taste: Aufnahme starten (mit Dateidialog) bzw. laufende Aufnahme beenden.
    /// </summary>
    private async void onRecordClicked(object sender, RoutedEventArgs e) =>
        await TapeRecordingDialog.ToggleAsync(this, viewModel.Playlist);

    /// <summary>
    /// Beim Einblenden des Regals: mit der Festplatte abgleichen, damit keine
    /// inzwischen gelöschten Mixtapes erscheinen (wie beim Öffnen des
    /// Playlist-Fensters). Das Ein-/Ausblenden selbst erledigt die Bindung.
    /// </summary>
    private void onShelfToggleChecked(object sender, RoutedEventArgs e) => viewModel.Playlist.RefreshShelf();

    /// <summary>
    /// Klick auf die Kassettenklappe. Reagiert bereits beim Drücken und
    /// markiert das Ereignis als behandelt – sonst würde das Fenster-Ziehen
    /// die Maus übernehmen und der Klick ginge verloren.
    /// </summary>
    private void onCassetteDoorClicked(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        openCassette();
    }

    /// <summary>
    /// Öffnet die Kassette (Playlist) oder holt sie in den Vordergrund.
    /// </summary>
    private void openCassette()
    {
        if (cassetteWindow is not null)
        {
            cassetteWindow.Activate();
            return;
        }

        // Im Walkman-Modus gehört das Kassettenfenster zum Walkman (das Rack ist versteckt)
        cassetteWindow = new CassetteWindow(viewModel) { Owner = walkmanWindow is null ? this : walkmanWindow };
        cassetteWindow.Closed += (_, _) => cassetteWindow = null;
        cassetteWindow.Show();
    }

    /// <summary>
    /// Zeigt beim Ziehen über den Player an, ob ein Drop möglich ist.
    /// </summary>
    private void onDragOver(object sender, DragEventArgs e)
    {
        e.Effects = DropHelper.ContainsAudio(e.Data) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    /// <summary>
    /// Auf den Player gezogene Dateien/Ordner kommen auf die Kassette; ein
    /// einzelnes Mixtape wird geladen.
    /// </summary>
    private async void onDrop(object sender, DragEventArgs e)
    {
        if (DropHelper.TryGetPaths(e.Data, out string[]? paths))
        {
            await viewModel.Playlist.OpenPathsAsync(paths);
        }
    }

    /// <summary>
    /// Zeigt Lese- und Wiedergabefehler an.
    /// </summary>
    private void onErrorOccurred(object? sender, string message) =>
        DeckMessage.Show(null, "Error", message, DeckMessageKind.Error);

    /// <summary>
    /// Meldet das Ende einer Tape-Aufnahme (fertig oder abgebrochen) – über
    /// dem gerade aktiven Fenster, also auch über dem Kassettenfenster.
    /// </summary>
    private void onRecordingFinished(object? sender, TapeRecordingResult result)
    {
        if (result.Cancelled)
        {
            DeckMessage.Show(null, "Recording cancelled",
                $"The recording of \"{result.Name}\" was cancelled. Nothing was saved.");
            return;
        }

        string tracks = result.TrackCount == 1 ? "1 track" : $"{result.TrackCount} tracks";
        if (result.IsFolderExport)
        {
            string format = result.CdFormatName is null ? string.Empty : $" (CD tracks as {result.CdFormatName})";
            DeckMessage.Show(null, "Files saved",
                $"\"{result.Name}\" is ready: {tracks}{format}, {result.SizeText}, plus a mixtape list.\n\nSaved in {result.Folder}\n\nThe mixtape is now on the shelf.");
            return;
        }

        DeckMessage.Show(null, "Tape recorded",
            $"\"{result.Name}\" is ready: {tracks}, {result.SizeText}.\n\nSaved in {result.Folder}\n\nThe tape is now on the shelf and can be passed on as a single file.");
    }

    /// <summary>
    /// Meldet eine verhinderte Wiedergabe (z. B. CD-Titel, während die CD
    /// aufgenommen wird) – über dem gerade aktiven Fenster.
    /// </summary>
    private void onPlaybackBlocked(object? sender, string message) =>
        DeckMessage.Show(null, "CD is being recorded", message, DeckMessageKind.Warning);
}
