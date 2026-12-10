using System.Windows;
using System.Windows.Threading;
using AF.TapeDeck.Core;
using AF.TapeDeck.Core.Sessions;
using AF.TapeDeck.Infrastructure;
using AF.TapeDeck.ViewModels;

namespace AF.TapeDeck;

/// <summary>
/// Anwendungsklasse von AF.TAPEDECK: erzeugt Player, ViewModel und Fenster.
/// </summary>
public partial class App : Application
{
    /// <summary>Wartezeit, in der Aufrufe weiterer Instanzen gesammelt werden (Mehrfachauswahl im Explorer).</summary>
    private static readonly TimeSpan ForwardBatchDelay = TimeSpan.FromMilliseconds(300);

    /// <summary>
    /// Innerhalb dieser Zeit nach dem letzten Öffnen werden weitere Dateien nur
    /// angehängt, statt den laufenden Titel zu wechseln.
    /// </summary>
    private static readonly TimeSpan AppendWindow = TimeSpan.FromSeconds(2);

    /// <summary>Die Player-API (lebt so lange wie die Anwendung).</summary>
    private AudioPlayer? player;

    /// <summary>Wurzel-ViewModel (für Aufrufe weiterer Instanzen).</summary>
    private MainViewModel? viewModel;

    /// <summary>Hauptfenster (wird beim Start einer weiteren Instanz nach vorn geholt).</summary>
    private MainWindow? mainWindow;

    /// <summary>Einzelinstanz-Steuerung dieser (Primär-)Instanz.</summary>
    private SingleInstance? singleInstance;

    /// <summary>Von weiteren Instanzen übergebene, noch nicht geöffnete Pfade.</summary>
    private readonly List<string> forwardedPaths = [];

    /// <summary>Sammelt die Aufrufe kurz, bevor sie gemeinsam geöffnet werden.</summary>
    private DispatcherTimer? forwardTimer;

    /// <summary>Zeitpunkt des letzten Öffnens von Dateien.</summary>
    private DateTime lastOpenUtc;

    /// <summary>True, solange eine Fehlermeldung angezeigt wird (keine zweite darüber öffnen).</summary>
    private bool isShowingError;

    /// <summary>
    /// Baut die Anwendung auf. Ohne Kommandozeile liegt die zuletzt gespielte
    /// Kassette an der alten Bandposition wieder im Deck ("Fortsetzen");
    /// Dateien/Ordner aus der Kommandozeile werden dagegen direkt auf die
    /// Kassette gespielt, ein einzelnes Mixtape wird geladen. Lautstärke,
    /// AUTO LEVEL und Equalizer werden in beiden Fällen übernommen.
    /// </summary>
    /// <param name="e">Startargumente.</param>
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // Unerwartete Fehler protokollieren; Fehler im UI-Thread beenden das Programm nicht mehr
        DispatcherUnhandledException += onDispatcherUnhandledException;
        TaskScheduler.UnobservedTaskException += onUnobservedTaskException;
        AppDomain.CurrentDomain.UnhandledException += onDomainUnhandledException;

        // Ereignisse des Players im UI-Thread zustellen lassen
        if (SynchronizationContext.Current is not DispatcherSynchronizationContext)
        {
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher));
        }

        // Einzelinstanz: Läuft AF.TAPEDECK schon, übernimmt die laufende Instanz
        // die Kommandozeile (und holt ihr Fenster nach vorn) – diese beendet sich.
        singleInstance = SingleInstance.TryAcquire();
        if (singleInstance is null)
        {
            if (SingleInstance.TrySendToPrimary(e.Args))
            {
                Shutdown();
                return;
            }

            // Laufende Instanz antwortet nicht (beendet sich gerade): erneut versuchen, sonst eigenständig starten
            singleInstance = SingleInstance.TryAcquire();
        }

        // Regal und Einstellungen einmalig aus dem Vorgänger "Simple Audio Player" übernehmen
        AppDataFolder.MigrateLegacyData();

        // Zuletzt gewählte LED-Farbe und Pegelanzeige wiederherstellen, bevor das erste Fenster erscheint
        LedColorScheme.Restore();
        AnalyzerView.Restore();

        player = new AudioPlayer();

        // Kontakt-E-Mail für GnuDB-Abfragen (Eingabe im Dialog "CD info")
        player.CdInfo.GnuDb.ContactEmail = DisplaySettingsStore.Load().CdLookupContactEmail;
        viewModel = new MainViewModel(player);
        var window = new MainWindow(viewModel);
        mainWindow = window;
        MainWindow = window;
        window.Show();

        // Letzten Zustand wiederherstellen; der synchrone Teil (Klangeinstellungen)
        // ist abgeschlossen, bevor Kommandozeilen-Dateien geladen werden
        bool hasArguments = e.Args.Length > 0;
        if (PlayerSessionStore.Load() is { } session)
        {
            _ = player.RestoreSessionAsync(session, restoreCassette: !hasArguments);
        }

        // Dateien, Ordner oder ein Mixtape von der Kommandozeile (z. B. Doppelklick auf *.mixtape)
        if (hasArguments)
        {
            lastOpenUtc = DateTime.UtcNow;
            _ = viewModel.Playlist.OpenPathsAsync(e.Args);
        }

        // Ab jetzt Aufrufe weiterer Instanzen annehmen
        if (singleInstance is not null)
        {
            singleInstance.ArgumentsReceived += onArgumentsReceived;
            singleInstance.StartListening();
        }
    }

    /// <summary>
    /// Unerwarteter Fehler im UI-Thread: protokollieren, melden und weiterlaufen,
    /// statt das Programm (samt laufender Wiedergabe) zu beenden.
    /// </summary>
    /// <param name="sender">Dispatcher.</param>
    /// <param name="e">Fehler; wird als behandelt markiert.</param>
    private void onDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        e.Handled = true;
        ErrorLog.Write("UI", e.Exception);

        // Folgefehler (z. B. beim Zeichnen) nicht als Meldungsflut anzeigen
        if (isShowingError)
        {
            return;
        }

        isShowingError = true;
        try
        {
            DeckMessage.Show(mainWindow is { IsVisible: true } ? mainWindow : null, "Unexpected error",
                $"{e.Exception.Message}{Environment.NewLine}{Environment.NewLine}AF.TAPEDECK keeps running. Details: {ErrorLog.FilePath}",
                DeckMessageKind.Warning);
        }
        finally
        {
            isShowingError = false;
        }
    }

    /// <summary>
    /// Fehler einer nicht abgewarteten Aufgabe: nur protokollieren.
    /// </summary>
    /// <param name="sender">Aufgabe.</param>
    /// <param name="e">Fehler; wird als beobachtet markiert.</param>
    private static void onUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
    {
        ErrorLog.Write("Background task", e.Exception);
        e.SetObserved();
    }

    /// <summary>
    /// Fehler in einem anderen Thread: Das Programm endet danach zwangsläufig –
    /// wenigstens die Ursache festhalten.
    /// </summary>
    /// <param name="sender">Anwendungsdomäne.</param>
    /// <param name="e">Fehler.</param>
    private static void onDomainUnhandledException(object sender, UnhandledExceptionEventArgs e) =>
        ErrorLog.Write(e.IsTerminating ? "Thread (terminating)" : "Thread", e.ExceptionObject as Exception);

    /// <summary>
    /// Eine weitere Instanz wurde gestartet: Fenster nach vorn holen und ihre
    /// Pfade kurz sammeln – bei Mehrfachauswahl im Explorer startet Windows je
    /// Datei eine eigene Instanz, die so gemeinsam auf die Kassette kommen.
    /// </summary>
    private void onArgumentsReceived(object? sender, string[] paths)
    {
        mainWindow?.BringToFront();
        if (paths.Length == 0)
        {
            return;
        }

        forwardedPaths.AddRange(paths);
        if (forwardTimer is null)
        {
            forwardTimer = new DispatcherTimer { Interval = ForwardBatchDelay };
            forwardTimer.Tick += (_, _) => openForwardedPaths();
        }

        // Neustart: gewartet wird bis 300 ms nach dem letzten Aufruf
        forwardTimer.Stop();
        forwardTimer.Start();
    }

    /// <summary>
    /// Öffnet die gesammelten Pfade. Liegt das letzte Öffnen schon etwas
    /// zurück, startet der erste neue Titel sofort (wie ein Doppelklick es
    /// erwarten lässt); kurz danach eintreffende Dateien werden nur angehängt.
    /// </summary>
    private void openForwardedPaths()
    {
        forwardTimer?.Stop();
        if (viewModel is null || forwardedPaths.Count == 0)
        {
            return;
        }

        string[] paths = [.. forwardedPaths];
        forwardedPaths.Clear();

        DateTime now = DateTime.UtcNow;
        bool playImmediately = now - lastOpenUtc > AppendWindow;
        lastOpenUtc = now;

        _ = viewModel.Playlist.OpenPathsAsync(paths, playImmediately);
    }

    /// <summary>
    /// Merkt sich beim Beenden (auch beim Abmelden/Herunterfahren von
    /// Windows) Kassette, Bandposition und Klangeinstellungen für
    /// "Fortsetzen" und gibt den Player frei.
    /// </summary>
    /// <param name="e">Ereignisdaten.</param>
    protected override void OnExit(ExitEventArgs e)
    {
        if (player is not null)
        {
            PlayerSessionStore.Save(player.CaptureSession());
        }

        player?.Dispose();
        singleInstance?.Dispose();
        base.OnExit(e);
    }
}
