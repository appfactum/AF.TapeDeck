using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using AF.TapeDeck.Infrastructure;
using AF.TapeDeck.ViewModels;

namespace AF.TapeDeck;

/// <summary>
/// Recorder (Mitschnitt anderer Anwendungen) als zweites Gerät im Rack
/// unterhalb des Players. Ausgeschaltet ist das Gerät nicht sichtbar und hat
/// kein ViewModel – es nimmt also nichts auf und belegt keine Audioquelle.
/// Eingeschaltet wird es über <see cref="SwitchOnAsync"/>, ausgeschaltet über
/// seine Netztaste oder <see cref="SwitchOffAsync"/>: Eine laufende Aufnahme wird
/// beendet, und das Gerät verschwindet erst, wenn die letzten Titel gespeichert sind.
/// Der Code-Behind übernimmt nur Ansichtsaufgaben (Ordnerdialog, Meldungen,
/// Auffrischen der Quellenliste); die Bedienung läuft über Bindungen.
/// </summary>
/// <example>
/// <code>
/// await recorderUnit.SwitchOnAsync(mainViewModel);
/// await recorderUnit.SwitchOffAsync();   // z. B. beim Beenden des Programms
/// </code>
/// </example>
public partial class RecorderDeck : UserControl
{
    /// <summary>Mindestabstand zwischen zwei automatischen Aktualisierungen der Quellenliste.</summary>
    private static readonly TimeSpan SourceRefreshInterval = TimeSpan.FromSeconds(3);

    /// <summary>Zeitmessung seit der letzten Aktualisierung der Quellenliste.</summary>
    private readonly Stopwatch sinceSourceRefresh = Stopwatch.StartNew();

    /// <summary>ViewModel des eingeschalteten Recorders (<c>null</c> = ausgeschaltet).</summary>
    private RecorderViewModel? viewModel;

    /// <summary>Laufendes Ausschalten (<c>null</c>, solange keins läuft).</summary>
    private Task? switchOffTask;

    /// <summary>Fenster, in dem das Gerät steht; seine Aktivierung frischt die Quellenliste auf.</summary>
    private Window? hostWindow;

    /// <summary>
    /// Erstellt das (ausgeschaltete) Gerät.
    /// </summary>
    public RecorderDeck()
    {
        InitializeComponent();
        Loaded += onLoaded;
        Unloaded += onUnloaded;
    }

    /// <summary>
    /// Meldet, dass der Recorder ein- oder ausgeschaltet wurde (<see cref="IsOn"/> hat sich geändert).
    /// </summary>
    public event EventHandler? PowerChanged;

    /// <summary>True, solange der Recorder eingeschaltet ist – auch während des Ausschaltens, bis alles gespeichert ist.</summary>
    public bool IsOn => viewModel is not null;

    /// <summary>True, solange vom Radio-Tuner aufgenommen wird.</summary>
    public bool IsTunerRecording => viewModel?.IsTunerRecording == true;

    /// <summary>
    /// Nimmt das Radio auf (Taste REC am Tuner). Der Recorder muss eingeschaltet sein.
    /// </summary>
    /// <returns>Task, der nach dem Start der Aufnahme endet.</returns>
    public Task RecordTunerAsync() => viewModel is { } recorder && switchOffTask is null ? recorder.RecordTunerAsync() : Task.CompletedTask;

    /// <summary>
    /// Beendet eine Aufnahme vom Tuner; der laufende Titel wird gespeichert.
    /// </summary>
    public void StopTunerRecording() => viewModel?.StopTunerRecording();

    /// <summary>
    /// Schaltet den Recorder ein: legt das ViewModel an, zeigt das Gerät und liest die Quellen.
    /// Ist er schon eingeschaltet, passiert nichts.
    /// </summary>
    /// <param name="host">Player mit Kassette und Deck; aufgenommene Titel kommen auf dessen Kassette.</param>
    /// <returns>Task, der endet, sobald die Quellenliste gelesen ist.</returns>
    public async Task SwitchOnAsync(ICassetteHost host)
    {
        if (viewModel is not null)
        {
            return;
        }

        // Ein bereits abgeschlossenes Ausschalten darf nicht für das neue Gerät gelten
        switchOffTask = null;
        var recorder = new RecorderViewModel(host);
        recorder.MessageRequested += onMessageRequested;
        viewModel = recorder;
        DataContext = recorder;
        IsHitTestVisible = true;
        Visibility = Visibility.Visible;
        PowerChanged?.Invoke(this, EventArgs.Empty);

        try
        {
            sinceSourceRefresh.Restart();
            await recorder.InitializeAsync();
        }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or Win32Exception or InvalidOperationException)
        {
            DeckMessage.Show(Window.GetWindow(this), "Recorder not ready", $"The list of applications could not be read: {ex.Message}", DeckMessageKind.Warning);
        }
    }

    /// <summary>
    /// Schaltet den Recorder aus: beendet eine laufende Aufnahme, wartet auf das
    /// Speichern der letzten Titel und nimmt das Gerät dann aus dem Rack.
    /// Mehrfache Aufrufe warten auf dasselbe Ausschalten.
    /// </summary>
    /// <returns>Task, der endet, wenn der Recorder aus ist (sofort, wenn er schon aus ist).</returns>
    public Task SwitchOffAsync()
    {
        if (viewModel is null)
        {
            return Task.CompletedTask;
        }

        return switchOffTask ??= switchOffCoreAsync(viewModel);
    }

    /// <summary>
    /// Ausschalten im Einzelnen: Bedienung sperren (Lampe SAVE und Zählwerk
    /// bleiben sichtbar), Aufnahme beenden, speichern, freigeben, ausblenden.
    /// </summary>
    /// <param name="recorder">ViewModel des eingeschalteten Recorders.</param>
    /// <returns>Task des Ausschaltens.</returns>
    private async Task switchOffCoreAsync(RecorderViewModel recorder)
    {
        IsHitTestVisible = false;
        try
        {
            await recorder.FinishAsync();
            await recorder.DisposeAsync();
        }
        catch (Exception ex)
        {
            // Ausschalten darf nie den Player mitreißen: protokollieren, melden, Gerät trotzdem ausschalten
            ErrorLog.Write("Recorder switch-off", ex);
            DeckMessage.Show(Window.GetWindow(this), "Recorder switched off",
                $"The recorder could not be shut down cleanly: {ex.Message}{Environment.NewLine}Details: {ErrorLog.FilePath}",
                DeckMessageKind.Warning);
        }
        finally
        {
            recorder.MessageRequested -= onMessageRequested;
            Visibility = Visibility.Collapsed;
            DataContext = null;
            viewModel = null;
            switchOffTask = null;
            PowerChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>
    /// Im Fenster angekommen: auf dessen Aktivierung achten (Quellenliste auffrischen).
    /// </summary>
    private void onLoaded(object sender, RoutedEventArgs e)
    {
        hostWindow = Window.GetWindow(this);
        if (hostWindow is not null)
        {
            hostWindow.Activated += onHostActivated;
        }
    }

    /// <summary>
    /// Aus dem Fenster entfernt: Abmelden von dessen Ereignissen.
    /// </summary>
    private void onUnloaded(object sender, RoutedEventArgs e)
    {
        if (hostWindow is not null)
        {
            hostWindow.Activated -= onHostActivated;
            hostWindow = null;
        }
    }

    /// <summary>
    /// Zurück im Player (z. B. nach dem Starten einer Wiedergabe in einer anderen
    /// Anwendung): Quellenliste auffrischen, damit ♪ aktuell ist.
    /// </summary>
    private async void onHostActivated(object? sender, EventArgs e) => await refreshSourcesThrottledAsync();

    /// <summary>
    /// Beim Aufklappen der Quellenliste kurz zuvor geöffnete Fenster ergänzen.
    /// </summary>
    private async void onSourceDropDownOpened(object? sender, EventArgs e) => await refreshSourcesThrottledAsync();

    /// <summary>
    /// Frischt die Quellenliste auf – höchstens alle <see cref="SourceRefreshInterval"/>
    /// und nur, solange der Recorder eingeschaltet ist und nicht gerade ausschaltet.
    /// </summary>
    /// <returns>Task der Aktualisierung.</returns>
    private async Task refreshSourcesThrottledAsync()
    {
        if (viewModel is not { } recorder || switchOffTask is not null || sinceSourceRefresh.Elapsed < SourceRefreshInterval)
        {
            return;
        }

        sinceSourceRefresh.Restart();
        await recorder.RefreshSourcesAsync();
    }

    /// <summary>
    /// Netztaste des Recorders: ausschalten.
    /// </summary>
    private async void onPowerClicked(object sender, RoutedEventArgs e) => await SwitchOffAsync();

    /// <summary>
    /// Wählt den Speicherort.
    /// </summary>
    private void onChangeFolderClicked(object sender, RoutedEventArgs e)
    {
        if (viewModel is not { } recorder)
        {
            return;
        }

        var dialog = new OpenFolderDialog
        {
            Title = "Folder for recorded tracks",
            InitialDirectory = Directory.Exists(recorder.Folder) ? recorder.Folder : string.Empty
        };

        if (dialog.ShowDialog(Window.GetWindow(this)) == true)
        {
            recorder.Folder = dialog.FolderName;
        }
    }

    /// <summary>
    /// Zeigt den Speicherort im Explorer (legt ihn bei Bedarf an).
    /// </summary>
    private void onOpenFolderClicked(object sender, RoutedEventArgs e)
    {
        if (viewModel is not { } recorder)
        {
            return;
        }

        try
        {
            Directory.CreateDirectory(recorder.Folder);
            Process.Start(new ProcessStartInfo { FileName = recorder.Folder, UseShellExecute = true })?.Dispose();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Win32Exception or ArgumentException)
        {
            DeckMessage.Show(Window.GetWindow(this), "Folder not available", ex.Message, DeckMessageKind.Warning);
        }
    }

    /// <summary>
    /// Zeigt eine Meldung des ViewModels im Stil des Players.
    /// </summary>
    private void onMessageRequested(string title, string message, DeckMessageKind kind) =>
        DeckMessage.Show(Window.GetWindow(this) is { IsVisible: true } window ? window : null, title, message, kind);
}
