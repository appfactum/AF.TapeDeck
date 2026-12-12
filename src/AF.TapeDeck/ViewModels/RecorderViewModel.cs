using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using System.Windows.Input;
using System.Windows.Threading;
using AF.TapeDeck.Core.Encoders;
using AF.TapeDeck.Core.Radio;
using AF.TapeDeck.Core.Recording;
using AF.TapeDeck.Infrastructure;

namespace AF.TapeDeck.ViewModels;

/// <summary>
/// ViewModel des Recorders (Mitschnitt anderer Anwendungen): Quelle,
/// Format und Speicherort, Tasten REC/PAUSE/STOP, Statuslampen, Zählwerk,
/// erkannter Titel sowie VU-Meter (mit Zeigerträgheit) und
/// Wellenform-Monitor. Gespeicherte Titel kommen automatisch in die
/// aktuelle Playlist.
/// <para>
/// Zwei Zeitgeber im UI-Thread: die Anzeige (30 Bilder je Sekunde) und die
/// Titelerkennung (alle 400 ms – Medienschnittstelle, sonst Fenstertitel).
/// Bei einem Titelwechsel der Anwendung wird – falls eingeschaltet – der
/// Titel getrennt.
/// </para>
/// </summary>
/// <example>
/// <code>
/// var recorder = new RecorderViewModel(mainViewModel);
/// await recorder.InitializeAsync();
/// recorder.RecordCommand.Execute(null);
/// </code>
/// </example>
public sealed class RecorderViewModel : ObservableObject, IAsyncDisposable
{
    /// <summary>Abstand der Anzeige-Aktualisierungen.</summary>
    private static readonly TimeSpan DisplayInterval = TimeSpan.FromMilliseconds(33);

    /// <summary>Abstand der Titelabfragen.</summary>
    private static readonly TimeSpan TitleInterval = TimeSpan.FromMilliseconds(400);

    /// <summary>Haltezeit der Übersteuerungs-LED.</summary>
    private static readonly TimeSpan PeakHoldTime = TimeSpan.FromMilliseconds(500);

    /// <summary>Zeitkonstante der VU-Zeiger (99 % in etwa 300 ms wie beim Original).</summary>
    private const double NeedleTimeConstantSeconds = 0.065;

    /// <summary>Spitzenwert, ab dem die Übersteuerungs-LED leuchtet (≈ -0,3 dBFS).</summary>
    private const float PeakThreshold = 0.966f;

    /// <summary>Untere Grenze der Pegelanzeige in dBFS.</summary>
    private const double MinimumLevelDecibels = -90;

    /// <summary>Spieldauer einer Seite der Anzeigekassette (C-90) für die Wickelanzeige.</summary>
    private static readonly TimeSpan CassetteSideLength = TimeSpan.FromMinutes(45);

    /// <summary>Standard-Speicherort: Musikordner\AF.TapeDeck Recorder.</summary>
    public static string DefaultFolder { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyMusic), "AF.TapeDeck Recorder");

    /// <summary>Playlist, in die gespeicherte Titel kommen.</summary>
    private readonly PlaylistViewModel playlist;

    /// <summary>Deck des Players (für den Hinweis, dass der Player beim Systemton mit aufgenommen wird).</summary>
    private readonly DeckViewModel deck;

    /// <summary>Recorder-Kern.</summary>
    private readonly AppAudioRecorder recorder;

    /// <summary>Titelerkennung über die Medienschnittstelle.</summary>
    private readonly MediaSessionTitleReader mediaTitleReader = new();

    /// <summary>Zeitgeber der Anzeige.</summary>
    private readonly DispatcherTimer displayTimer;

    /// <summary>Zeitgeber der Titelerkennung.</summary>
    private readonly DispatcherTimer titleTimer;

    /// <summary>Zeitmessung für die Zeigerträgheit.</summary>
    private readonly Stopwatch displayClock = Stopwatch.StartNew();

    /// <summary>Dispatcher des UI-Threads (für Ereignisse aus Hintergrund-Threads).</summary>
    private readonly Dispatcher dispatcher;

    /// <summary>Zeitpunkt der letzten Anzeige-Aktualisierung.</summary>
    private TimeSpan lastDisplayTime;

    /// <summary>Angezeigter Effektivwert links (linear, mit Trägheit).</summary>
    private double needleLeft;

    /// <summary>Angezeigter Effektivwert rechts (linear, mit Trägheit).</summary>
    private double needleRight;

    /// <summary>Übersteuerungs-LED links leuchtet bis zu diesem Zeitpunkt.</summary>
    private TimeSpan peakLeftUntil;

    /// <summary>Übersteuerungs-LED rechts leuchtet bis zu diesem Zeitpunkt.</summary>
    private TimeSpan peakRightUntil;

    /// <summary>Zuletzt erkannter Titel.</summary>
    private TrackTitle? lastTitle;

    /// <summary>True, solange eine Titelabfrage läuft (keine Überschneidung).</summary>
    private bool isReadingTitle;

    /// <summary>True, solange die Quelle umgeschaltet wird.</summary>
    private bool isSwitchingSource;

    /// <summary>Aufgenommene Zeit dieser Sitzung (abgeschlossene Titel).</summary>
    private TimeSpan completedRecordingTime;

    /// <summary>Zuletzt angezeigter Zustand (zur Erkennung von Wechseln).</summary>
    private RecorderState lastState = RecorderState.Stopped;

    /// <summary>Prozessname der zuletzt gewählten Quelle (Vorauswahl beim Öffnen).</summary>
    private string? preferredProcessName;

    /// <summary>True, solange die gespeicherten Einstellungen übernommen werden (dann nichts zurückschreiben).</summary>
    private bool isLoadingSettings = true;

    /// <summary>True nach <see cref="DisposeAsync"/>.</summary>
    private bool isDisposed;

    /// <summary>Ausgang des Radio-Tuners (Quelle "AF.TAPEDECK Tuner").</summary>
    private readonly RadioOutput tunerOutput;

    /// <summary>
    /// Erstellt das ViewModel und lädt die gespeicherten Einstellungen.
    /// </summary>
    /// <param name="host">Player mit Playlist (Ziel der gespeicherten Titel) und Deck.</param>
    public RecorderViewModel(ICassetteHost host)
    {
        ArgumentNullException.ThrowIfNull(host);
        playlist = host.Playlist;
        deck = host.Deck;
        tunerOutput = host.TunerOutput;
        dispatcher = Dispatcher.CurrentDispatcher;

        DisplaySettings settings = DisplaySettingsStore.Load();
        Folder = string.IsNullOrWhiteSpace(settings.RecorderFolder) ? DefaultFolder : settings.RecorderFolder;
        Format = settings.RecorderFormat;
        SplitOnTitleChange = settings.RecorderSplitOnTitleChange;
        LookUpTags = settings.RecorderLookUpTags;
        preferredProcessName = settings.RecorderSourceProcessName;

        recorder = new AppAudioRecorder(new TrackSplitterOptions { AutoSplit = settings.RecorderAutoSplit }, tunerOutput);
        AutoSplit = settings.RecorderAutoSplit;
        recorder.TrackSaved += saved => dispatcher.InvokeAsync(() => onTrackSaved(saved));
        recorder.SaveFailed += message => dispatcher.InvokeAsync(() => showMessage("Track not saved as planned", message, DeckMessageKind.Warning));
        recorder.CaptureFailed += error => dispatcher.InvokeAsync(() => onCaptureFailed(error));
        recorder.RecordingFailed += error => dispatcher.InvokeAsync(() => onRecordingFailed(error));
        recorder.TrackSkipped += duration => dispatcher.InvokeAsync(() => onTrackSkipped(duration));

        RecordCommand = new RelayCommand(startRecording, () => CanRecord);
        PauseCommand = new RelayCommand(recorder.TogglePause, () => IsRecordingActive);
        StopCommand = new RelayCommand(stopRecording, () => IsRecordingActive);
        RefreshSourcesCommand = new RelayCommand(() => _ = RefreshSourcesAsync(), () => !IsRecordingActive);

        displayTimer = new DispatcherTimer(DispatcherPriority.Render) { Interval = DisplayInterval };
        displayTimer.Tick += (_, _) => updateDisplay();
        titleTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TitleInterval };
        titleTimer.Tick += async (_, _) => await updateTitleAsync();
        isLoadingSettings = false;
    }

    /// <summary>Eine Meldung soll angezeigt werden (Titel, Text, Art).</summary>
    public event Action<string, string, DeckMessageKind>? MessageRequested;

    /// <summary>Wählbare Quellen: gesamter Systemton und Anwendungsfenster.</summary>
    public ObservableCollection<AudioSource> Sources { get; } = [];

    /// <summary>Gewählte Quelle; ein Wechsel startet den Mitschnitt für die Pegelanzeige.</summary>
    public AudioSource? SelectedSource
    {
        get;
        set
        {
            if (value is null || ReferenceEquals(field, value) || IsRecordingActive)
            {
                OnPropertyChanged();
                return;
            }

            field = value;
            OnPropertyChanged();
            _ = switchSourceAsync(value);
        }
    }

    /// <summary>Pegel- und Hüllkurvenquelle für den Wellenform-Monitor.</summary>
    public SignalMonitor Monitor => recorder.Monitor;

    /// <summary>Änderungszähler des Wellenform-Monitors.</summary>
    public int WaveformRevision { get; private set => SetProperty(ref field, value); }

    /// <summary>Effektivpegel links in dBFS (mit Zeigerträgheit).</summary>
    public double LeftLevel { get; private set => SetProperty(ref field, value); } = MinimumLevelDecibels;

    /// <summary>Effektivpegel rechts in dBFS (mit Zeigerträgheit).</summary>
    public double RightLevel { get; private set => SetProperty(ref field, value); } = MinimumLevelDecibels;

    /// <summary>Übersteuerungs-LED links.</summary>
    public bool LeftPeak { get; private set => SetProperty(ref field, value); }

    /// <summary>Übersteuerungs-LED rechts.</summary>
    public bool RightPeak { get; private set => SetProperty(ref field, value); }

    /// <summary>Speicherort der Titel.</summary>
    public string Folder
    {
        get;
        set
        {
            if (SetProperty(ref field, value))
            {
                OnPropertyChanged(nameof(FolderText));
                saveSetting(settings => settings.RecorderFolder = value);
            }
        }
    } = string.Empty;

    /// <summary>Speicherort für die Anzeige (lange Pfade gekürzt).</summary>
    public string FolderText => shortenPath(Folder);

    /// <summary>Dateiformat der Titel.</summary>
    public AudioExportFormat Format
    {
        get;
        set
        {
            if (SetProperty(ref field, value))
            {
                OnPropertyChanged(nameof(IsMp3));
                OnPropertyChanged(nameof(IsFlac));
                OnPropertyChanged(nameof(IsAac));
                OnPropertyChanged(nameof(IsOggVorbis));
                OnPropertyChanged(nameof(FormatDescription));
                OnPropertyChanged(nameof(FormatDisplayText));
                saveSetting(settings => settings.RecorderFormat = value);
            }
        }
    }

    /// <summary>Auswahl MP3.</summary>
    public bool IsMp3 { get => Format == AudioExportFormat.Mp3; set => selectFormat(value, AudioExportFormat.Mp3); }

    /// <summary>Auswahl FLAC.</summary>
    public bool IsFlac { get => Format == AudioExportFormat.Flac; set => selectFormat(value, AudioExportFormat.Flac); }

    /// <summary>Auswahl AAC.</summary>
    public bool IsAac { get => Format == AudioExportFormat.Aac; set => selectFormat(value, AudioExportFormat.Aac); }

    /// <summary>Auswahl Ogg Vorbis.</summary>
    public bool IsOggVorbis { get => Format == AudioExportFormat.OggVorbis; set => selectFormat(value, AudioExportFormat.OggVorbis); }

    /// <summary>Beschreibung des gewählten Formats.</summary>
    public string FormatDescription => Format.GetDescription();

    /// <summary>Kurzangabe des gewählten Formats für das LED-Display, z. B. „MP3 320 KBIT/S“.</summary>
    public string FormatDisplayText => Format switch
    {
        AudioExportFormat.Mp3 => "MP3 320 KBIT/S",
        AudioExportFormat.Flac => "FLAC LOSSLESS",
        AudioExportFormat.OggVorbis => "OGG VORBIS",
        _ => "AAC 192 KBIT/S"
    };

    /// <summary>Titel an Pausen trennen (auch während der Aufnahme umschaltbar).</summary>
    public bool AutoSplit
    {
        get;
        set
        {
            if (SetProperty(ref field, value))
            {
                recorder.AutoSplit = value;
                saveSetting(settings => settings.RecorderAutoSplit = value);
            }
        }
    }

    /// <summary>Titel trennen, sobald die Anwendung einen neuen Titel anzeigt.</summary>
    public bool SplitOnTitleChange
    {
        get;
        set
        {
            if (SetProperty(ref field, value))
            {
                saveSetting(settings => settings.RecorderSplitOnTitleChange = value);
            }
        }
    }

    /// <summary>
    /// Album, Jahr, Titelnummer und Cover ergänzen: Angaben der Anwendung, Lücken
    /// online aus MusicBrainz und dem Cover Art Archive (gilt ab dem nächsten REC).
    /// </summary>
    public bool LookUpTags
    {
        get;
        set
        {
            if (SetProperty(ref field, value))
            {
                saveSetting(settings => settings.RecorderLookUpTags = value);
            }
        }
    }

    /// <summary>Zustand der Aufnahme.</summary>
    public RecorderState State { get; private set => SetProperty(ref field, value); }

    /// <summary>True während Aufnahme, Aufnahmebereitschaft und Pause.</summary>
    public bool IsRecordingActive { get; private set => SetProperty(ref field, value); }

    /// <summary>True, solange ein Titel aufgenommen wird (Spulen drehen sich).</summary>
    public bool IsTapeRunning { get; private set => SetProperty(ref field, value); }

    /// <summary>Lampe REC: leuchtet während der Aufnahmebereitschaft und Aufnahme.</summary>
    public bool IsRecLampOn { get; private set => SetProperty(ref field, value); }

    /// <summary>Lampe PAUSE.</summary>
    public bool IsPauseLampOn { get; private set => SetProperty(ref field, value); }

    /// <summary>Lampe SYNC: wartet auf das Signal für den nächsten Titel.</summary>
    public bool IsSyncLampOn { get; private set => SetProperty(ref field, value); }

    /// <summary>Lampe AD SKIP: Werbung beim Tuner wird gerade ausgelassen.</summary>
    public bool IsAdSkipLampOn { get; private set => SetProperty(ref field, value); }

    /// <summary>Lampe SAVE: Titel werden gerade gespeichert.</summary>
    public bool IsSaveLampOn { get; private set => SetProperty(ref field, value); }

    /// <summary>True, wenn REC möglich ist (Quelle gewählt, keine Aufnahme).</summary>
    public bool CanRecord => !IsRecordingActive && !isSwitchingSource && recorder.Source is not null;

    /// <summary>True, wenn Quelle, Format und Ordner geändert werden dürfen (keine Aufnahme, kein laufender Quellenwechsel).</summary>
    public bool CanChangeSettings => !IsRecordingActive && !isSwitchingSource;

    /// <summary>Zählwerk: Titelnummer, z. B. "03".</summary>
    public string TrackText { get; private set => SetProperty(ref field, value); } = "--";

    /// <summary>Zählwerk: Länge des laufenden Titels, z. B. "02:14".</summary>
    public string TimeText { get; private set => SetProperty(ref field, value); } = "00:00";

    /// <summary>Erkannter Titel der Quelle (oder Hinweis).</summary>
    public string TitleText { get; private set => SetProperty(ref field, value); } = NoTitleText;

    /// <summary>Hinweistext ohne erkannten Titel.</summary>
    private const string NoTitleText = "NO TITLE INFO – NAMES: TITEL001_MM_SS";

    /// <summary>Anzeige, solange beim Tuner Werbung ausgelassen wird.</summary>
    private const string AdvertisementTitleText = "ADVERTISING – NOT RECORDED";

    /// <summary>Statuszeile (letzte Meldung, z. B. gespeicherter Titel).</summary>
    public string StatusText { get; private set => SetProperty(ref field, value); } = string.Empty;

    /// <summary>Hinweis zur Quelle (z. B. Windows 10: gesamter Systemton).</summary>
    public string SourceHint
    {
        get;
        private set
        {
            if (SetProperty(ref field, value))
            {
                OnPropertyChanged(nameof(HasSourceHint));
            }
        }
    } = string.Empty;

    /// <summary>True, wenn ein Hinweis zur Quelle angezeigt wird.</summary>
    public bool HasSourceHint => SourceHint.Length > 0;

    /// <summary>Anzahl der in dieser Sitzung gespeicherten Titel.</summary>
    public int SavedCount { get; private set => SetProperty(ref field, value); }

    /// <summary>Wickel links der Anzeigekassette (1 = voll).</summary>
    public double TapeLeft { get; private set => SetProperty(ref field, value); } = 1;

    /// <summary>Wickel rechts der Anzeigekassette.</summary>
    public double TapeRight { get; private set => SetProperty(ref field, value); }

    /// <summary>Etikett der Anzeigekassette.</summary>
    public string CassetteLabel { get; } = string.Create(CultureInfo.InvariantCulture, $"LIVE REC  {DateTime.Now:dd.MM.yyyy}");

    /// <summary>Taste REC.</summary>
    public ICommand RecordCommand { get; }

    /// <summary>Taste PAUSE (Titel beenden bzw. neuen beginnen).</summary>
    public ICommand PauseCommand { get; }

    /// <summary>Taste STOP.</summary>
    public ICommand StopCommand { get; }

    /// <summary>Quellen neu einlesen.</summary>
    public ICommand RefreshSourcesCommand { get; }

    /// <summary>True, solange noch aufgenommen oder gespeichert wird (Fenster nicht einfach schließen).</summary>
    public bool IsBusy => IsRecordingActive || recorder.PendingSaves > 0;

    /// <summary>True, solange vom eigenen Radio-Tuner aufgenommen wird.</summary>
    public bool IsTunerRecording => IsRecordingActive && recorder.Source is { IsTuner: true };

    /// <summary>
    /// Nimmt das Radio auf (Taste REC am Tuner): Quelle auf den Tuner umschalten
    /// und die Aufnahme starten. Läuft schon eine Aufnahme, passiert nichts.
    /// </summary>
    /// <returns>Task, der nach dem Start der Aufnahme endet.</returns>
    public async Task RecordTunerAsync()
    {
        if (IsRecordingActive || isDisposed)
        {
            return;
        }

        if (recorder.Source is not { IsTuner: true })
        {
            AudioSource tuner = Sources.FirstOrDefault(static source => source.IsTuner) ?? AudioSource.Tuner;
            selectSourceWithoutSwitch(tuner);
            await switchSourceAsync(tuner);
        }

        if (CanRecord)
        {
            startRecording();
        }
    }

    /// <summary>
    /// Beendet eine Aufnahme vom Tuner (zweiter Druck auf REC am Tuner).
    /// </summary>
    public void StopTunerRecording()
    {
        if (IsTunerRecording)
        {
            stopRecording();
        }
    }

    /// <summary>
    /// Liest die Quellen ein, wählt die zuletzt benutzte (sonst die erste mit Ton) und startet die Anzeige.
    /// </summary>
    /// <returns>Task der Initialisierung.</returns>
    public async Task InitializeAsync()
    {
        SourceHint = AppAudioRecorder.CanRecordSingleApplication
            ? string.Empty
            : "Windows 10: records all system sound – titles are read from the chosen window. The AF.TAPEDECK Tuner is always recorded on its own.";
        displayTimer.Start();
        titleTimer.Start();

        // Nach einem Absturz liegen gebliebene Aufnahmen retten und auf die Kassette legen
        string folder = Folder;
        IReadOnlyList<string> recovered = await Task.Run(() => WaveTrackStorage.RecoverOrphanedTakes(folder));
        if (recovered.Count > 0)
        {
            playlist.AppendWithoutPlaying(recovered);
            StatusText = $"{recovered.Count} unfinished recording(s) from last time recovered as WAV.";
        }

        await RefreshSourcesAsync();
    }

    /// <summary>
    /// Liest die Fenster neu ein; die gewählte Quelle bleibt erhalten, sofern sie noch existiert.
    /// </summary>
    /// <param name="restartCapture">True: Mitschnitt auch für dieselbe Quelle neu starten (z. B. nach einem Ausfall).</param>
    /// <returns>Task des Einlesens.</returns>
    public async Task RefreshSourcesAsync(bool restartCapture = false)
    {
        if (IsRecordingActive)
        {
            return;
        }

        IReadOnlyList<AudioSource> windows = await Task.Run(AudioSourceCatalog.GetSources);
        if (isDisposed || IsRecordingActive)
        {
            // Inzwischen geschlossen bzw. Aufnahme gestartet: Quelle nicht mehr umschalten
            return;
        }

        AudioSource? current = SelectedSource;

        Sources.Clear();
        Sources.Add(AudioSource.SystemMix);
        Sources.Add(AudioSource.Tuner);
        foreach (AudioSource source in windows)
        {
            Sources.Add(source);
        }

        // Bisherige Quelle wiederfinden (gleiches Fenster), sonst die zuletzt benutzte Anwendung, sonst die erste mit Ton
        AudioSource? match = current is null ? null
            : Sources.FirstOrDefault(source => source.ProcessId == current.ProcessId && source.WindowHandle == current.WindowHandle);
        match ??= preferredProcessName is { Length: > 0 } preferred
            ? Sources.FirstOrDefault(source => source.ProcessName.Equals(preferred, StringComparison.OrdinalIgnoreCase))
            : null;
        // Läuft das Radio, liegt der Tuner als Quelle am nächsten
        match ??= tunerOutput.IsOnAir ? AudioSource.Tuner : null;
        match ??= Sources.FirstOrDefault(static source => source.IsPlayingAudio) ?? AudioSource.SystemMix;

        if (!restartCapture && current is not null && match.ProcessId == current.ProcessId && match.WindowHandle == current.WindowHandle)
        {
            // Gleiche Quelle: nur den Eintrag austauschen, ohne den Mitschnitt neu zu starten
            selectSourceWithoutSwitch(match);
        }
        else if (ReferenceEquals(match, current))
        {
            // Derselbe Eintrag (Systemton): Mitschnitt direkt neu starten
            await switchSourceAsync(match);
        }
        else
        {
            SelectedSource = match;
        }
    }

    /// <summary>
    /// Speichert den letzten Titel, beendet den Mitschnitt und wartet auf das Speichern.
    /// </summary>
    /// <returns>Task des Beendens.</returns>
    public async ValueTask DisposeAsync()
    {
        isDisposed = true;
        tunerOutput.SetRecording(false);
        displayTimer.Stop();
        titleTimer.Stop();
        await recorder.DisposeAsync();
    }

    /// <summary>
    /// Beendet eine laufende Aufnahme und wartet, bis alle Titel gespeichert sind.
    /// </summary>
    /// <returns>Task, der nach dem Speichern endet.</returns>
    public async Task FinishAsync()
    {
        stopRecording();
        updateDisplay();
        await recorder.WhenSavedAsync();
        updateDisplay();
    }

    /// <summary>
    /// Ersetzt die gewählte Quelle durch einen gleichwertigen Eintrag, ohne den Mitschnitt neu zu starten.
    /// </summary>
    /// <param name="source">Neuer Eintrag derselben Quelle.</param>
    private void selectSourceWithoutSwitch(AudioSource source)
    {
        // Gleiche Quelle, nur aktualisierte Angaben (z. B. Fenstertitel): Mitschnitt läuft weiter
        suppressSwitch = true;
        try
        {
            SelectedSource = source;
        }
        finally
        {
            suppressSwitch = false;
        }
    }

    /// <summary>Unterdrückt beim Austauschen des Eintrags das Umschalten des Mitschnitts.</summary>
    private bool suppressSwitch;

    /// <summary>
    /// Schaltet den Mitschnitt auf die Quelle um.
    /// </summary>
    /// <param name="source">Neue Quelle.</param>
    /// <returns>Task des Umschaltens.</returns>
    private async Task switchSourceAsync(AudioSource source)
    {
        if (suppressSwitch || isDisposed)
        {
            return;
        }

        isSwitchingSource = true;
        OnPropertyChanged(nameof(CanChangeSettings));
        CommandManager.InvalidateRequerySuggested();
        lastTitle = null;
        TitleText = NoTitleText;
        try
        {
            await recorder.SelectSourceAsync(source);
            preferredProcessName = source.ProcessName;
            DisplaySettingsStore.Update(settings => settings.RecorderSourceProcessName = source.ProcessName);
            StatusText = source.IsSystemMix ? "Monitoring all system sound."
                : source.IsTuner ? "Monitoring the tuner – the radio is recorded directly, independent of volume and equalizer."
                : $"Monitoring {source.ApplicationName}.";
        }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or PlatformNotSupportedException
                                       or InvalidOperationException or UnauthorizedAccessException or ArgumentException)
        {
            StatusText = $"{source.ApplicationName} cannot be recorded: {ex.Message}";
        }
        finally
        {
            isSwitchingSource = false;
            CommandManager.InvalidateRequerySuggested();
            OnPropertyChanged(nameof(CanRecord));
            OnPropertyChanged(nameof(CanChangeSettings));
        }
    }

    /// <summary>
    /// REC: Aufnahme beginnen (der erste Titel startet mit dem Signal).
    /// </summary>
    private void startRecording()
    {
        if (recorder.Source is not { } source)
        {
            return;
        }

        try
        {
            completedRecordingTime = TimeSpan.Zero;
            string sourceName = source.IsSystemMix ? "system sound"
                : source.IsTuner ? (tunerOutput.StationName.Length > 0 ? tunerOutput.StationName : "radio")
                : source.ApplicationName;
            recorder.StartRecording(new RecordingTarget(Folder, Format, sourceName, LookUpTags));
            if (recorder.IsCapturingSystemMix && deck.IsPlaying)
            {
                StatusText = "Note: the whole system sound is recorded – including AF.TAPEDECK itself.";
            }
            else
            {
                StatusText = "Ready – recording starts with the signal.";
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException)
        {
            showMessage("Recording not possible", ex.Message, DeckMessageKind.Error);
        }

        updateDisplay();
    }

    /// <summary>
    /// STOP: Aufnahme beenden; der laufende Titel wird gespeichert.
    /// </summary>
    private void stopRecording()
    {
        if (recorder.State != RecorderState.Stopped)
        {
            recorder.StopRecording();
            StatusText = recorder.PendingSaves > 0 ? "Stopped – saving the last track …" : "Stopped.";
        }

        updateDisplay();
    }

    /// <summary>
    /// Ein Titel ist gespeichert: in die Playlist aufnehmen und melden.
    /// </summary>
    /// <param name="saved">Gespeicherter Titel.</param>
    private void onTrackSaved(SavedRecording saved)
    {
        SavedCount++;
        completedRecordingTime += saved.Info.Duration;
        // Nur anhängen: Ein automatischer Wiedergabestart würde in die laufende Aufnahme hineinspielen
        playlist.AppendWithoutPlaying([saved.FilePath]);
        string tagSummary = saved.Tags?.Summary ?? string.Empty;
        StatusText = tagSummary.Length > 0
            ? $"Saved: {Path.GetFileName(saved.FilePath)}  ({tagSummary})"
            : $"Saved: {Path.GetFileName(saved.FilePath)}";
    }

    /// <summary>
    /// Der Mitschnitt ist ausgefallen (z. B. Anwendung beendet).
    /// </summary>
    /// <param name="error">Ursache.</param>
    private void onCaptureFailed(Exception error)
    {
        updateDisplay();
        StatusText = "Source lost – reconnecting …";
        showMessage("Recording stopped", $"The audio source is no longer available ({error.Message}). The last track was saved.",
            DeckMessageKind.Warning);

        // Pegelanzeige wieder verbinden: dieselbe Quelle, falls sie noch existiert, sonst die nächstbeste
        _ = RefreshSourcesAsync(restartCapture: true);
    }

    /// <summary>
    /// Die Aufnahme musste abgebrochen werden (z. B. Datenträger voll).
    /// </summary>
    /// <param name="error">Ursache.</param>
    private void onRecordingFailed(Exception error)
    {
        updateDisplay();
        StatusText = "Recording stopped because of an error.";
        showMessage("Recording stopped", $"The recording could not be continued: {error.Message}", DeckMessageKind.Error);
    }

    /// <summary>
    /// Aktualisiert Pegel, Wellenform, Lampen und Zählwerk (30× je Sekunde).
    /// </summary>
    private void updateDisplay()
    {
        TimeSpan now = displayClock.Elapsed;
        double elapsedSeconds = Math.Clamp((now - lastDisplayTime).TotalSeconds, 0.001, 0.25);
        lastDisplayTime = now;

        // VU-Zeiger: Effektivwert mit der Trägheit eines echten Instruments
        SignalLevels levels = recorder.Monitor.TakeLevels();
        double response = 1 - Math.Exp(-elapsedSeconds / NeedleTimeConstantSeconds);
        needleLeft += (levels.RmsLeft - needleLeft) * response;
        needleRight += (levels.RmsRight - needleRight) * response;
        LeftLevel = toDecibels(needleLeft);
        RightLevel = toDecibels(needleRight);

        if (levels.PeakLeft >= PeakThreshold)
        {
            peakLeftUntil = now + PeakHoldTime;
        }

        if (levels.PeakRight >= PeakThreshold)
        {
            peakRightUntil = now + PeakHoldTime;
        }

        LeftPeak = now < peakLeftUntil;
        RightPeak = now < peakRightUntil;
        WaveformRevision = recorder.Monitor.Revision;

        // Zustand und Lampen
        RecorderState state = recorder.State;
        State = state;
        IsRecordingActive = state != RecorderState.Stopped;
        tunerOutput.SetRecording(IsTunerRecording);
        IsTapeRunning = state == RecorderState.Recording;
        IsRecLampOn = state is RecorderState.Recording or RecorderState.Waiting;
        IsPauseLampOn = state == RecorderState.Paused;
        bool isSkippingAd = state != RecorderState.Stopped && recorder.IsSuppressing;
        IsAdSkipLampOn = isSkippingAd;
        IsSyncLampOn = state == RecorderState.Waiting && !isSkippingAd && (now.TotalMilliseconds % 1000) < 600;
        IsSaveLampOn = recorder.PendingSaves > 0;
        if (state != lastState)
        {
            lastState = state;
            OnPropertyChanged(nameof(CanRecord));
            OnPropertyChanged(nameof(CanChangeSettings));
            CommandManager.InvalidateRequerySuggested();
        }

        // Zählwerk
        int trackNumber = recorder.TrackNumber;
        TimeSpan trackDuration = recorder.TrackDuration;
        TrackText = trackNumber > 0 ? trackNumber.ToString("00", CultureInfo.InvariantCulture) : "--";
        TimeText = string.Create(CultureInfo.InvariantCulture, $"{(int)trackDuration.TotalMinutes:00}:{trackDuration.Seconds:00}");

        // Wickel der Anzeigekassette nach aufgenommener Zeit (eine C-90-Seite)
        double progress = Math.Clamp((completedRecordingTime + trackDuration) / CassetteSideLength, 0, 1);
        TapeLeft = 1 - progress;
        TapeRight = progress;
    }

    /// <summary>
    /// Fragt den gespielten Titel ab und trennt bei einem Wechsel (falls eingeschaltet).
    /// </summary>
    /// <returns>Task der Abfrage.</returns>
    private async Task updateTitleAsync()
    {
        if (isReadingTitle || recorder.Source is not { } source)
        {
            return;
        }

        isReadingTitle = true;
        try
        {
            await readTitleAsync(source);
        }
        catch (Exception ex)
        {
            // Zeitgeber-Ereignis (async void): Kein Fehler der Titelerkennung darf das Programm beenden
            Debug.WriteLine($"Title detection failed: {ex.Message}");
        }
        finally
        {
            isReadingTitle = false;
        }
    }

    /// <summary>
    /// Liest den Titel der Quelle und trennt bei einem Wechsel (falls eingeschaltet).
    /// </summary>
    /// <param name="source">Gewählte Quelle.</param>
    /// <returns>Task der Abfrage.</returns>
    private async Task readTitleAsync(AudioSource source)
    {
        TrackTitle? title;
        if (source.IsTuner)
        {
            // Werbung: wird ausgelassen (je Datenblock im Recorder) – kein Titel, keine Trennung
            if (tunerOutput.IsAdvertisement)
            {
                lastTitle = null;
                recorder.SetCurrentTitle(null);
                TitleText = AdvertisementTitleText;
                return;
            }

            // Tuner: Titel vom Sender, zeitgleich mit dem aufgenommenen Ton
            title = toRadioTitle(tunerOutput.CurrentTitle);
        }
        else
        {
            string windowTitle = AudioSourceCatalog.GetWindowTitle(source.WindowHandle);
            title = await mediaTitleReader.ReadAsync(source, windowTitle)
                    ?? WindowTitleParser.Parse(windowTitle, source.ProcessName);
        }

        if (title == lastTitle)
        {
            // Gleicher Titel, aber nachgereichte Angaben (z. B. das Cover kam später): weitergeben, nicht trennen
            if (title is not null && !ReferenceEquals(title.Tags, lastTitle?.Tags))
            {
                lastTitle = title;
                recorder.SetCurrentTitle(title);
            }

            return;
        }

        // Wechsel zwischen zwei bekannten Titeln: neuer Song (Aussetzer ohne Titel zählen nicht)
        if (SplitOnTitleChange && lastTitle is not null && title is not null
            && !string.Equals(lastTitle.DisplayText, title.DisplayText, StringComparison.CurrentCultureIgnoreCase)
            && recorder.SplitTrack())
        {
            StatusText = $"New title – track split: {title.DisplayText}";
        }

        lastTitle = title;
        recorder.SetCurrentTitle(title);
        TitleText = title?.DisplayText ?? NoTitleText;
    }

    /// <summary>
    /// Ein Titel vom Tuner war kürzer als eine Minute und wurde nicht gespeichert: in der Statuszeile melden.
    /// </summary>
    /// <param name="duration">Länge des verworfenen Stücks.</param>
    private void onTrackSkipped(TimeSpan duration) =>
        StatusText = string.Create(CultureInfo.InvariantCulture,
            $"Not saved: {(int)duration.TotalMinutes}:{duration.Seconds:00} – tracks from the tuner are saved from {(int)AppAudioRecorder.TunerMinimumTrackDuration.TotalSeconds} seconds.");

    /// <summary>
    /// Macht aus dem Titel eines Radiosenders ("Interpret - Titel") einen Titel des Recorders.
    /// </summary>
    /// <param name="streamTitle">Titel vom Sender oder <c>null</c>.</param>
    /// <returns>Titel oder <c>null</c>, wenn keiner erkennbar ist.</returns>
    private static TrackTitle? toRadioTitle(string? streamTitle)
    {
        TrackTitle? parsed = WindowTitleParser.Parse(streamTitle, null);
        return parsed is null ? null : new TrackTitle(parsed.Artist, parsed.Title, TrackTitleSource.Radio);
    }

    /// <summary>
    /// Wählt ein Format, wenn der Auswahlknopf eingeschaltet wurde.
    /// </summary>
    /// <param name="selected">Zustand des Auswahlknopfs.</param>
    /// <param name="format">Zugehöriges Format.</param>
    private void selectFormat(bool selected, AudioExportFormat format)
    {
        if (selected)
        {
            Format = format;
        }
    }

    /// <summary>
    /// Speichert eine Einstellung (nicht während des Ladens).
    /// </summary>
    /// <param name="change">Änderung der Einstellungen.</param>
    private void saveSetting(Action<DisplaySettings> change)
    {
        if (!isLoadingSettings)
        {
            DisplaySettingsStore.Update(change);
        }
    }

    /// <summary>
    /// Meldet eine Nachricht an das Fenster.
    /// </summary>
    /// <param name="title">Überschrift.</param>
    /// <param name="message">Text.</param>
    /// <param name="kind">Art der Meldung.</param>
    private void showMessage(string title, string message, DeckMessageKind kind) => MessageRequested?.Invoke(title, message, kind);

    /// <summary>
    /// Rechnet einen linearen Pegel in dBFS um.
    /// </summary>
    /// <param name="linear">Pegel 0..1.</param>
    /// <returns>Pegel in dBFS (mindestens <see cref="MinimumLevelDecibels"/>).</returns>
    private static double toDecibels(double linear) =>
        linear <= 1e-5 ? MinimumLevelDecibels : Math.Max(MinimumLevelDecibels, 20 * Math.Log10(linear));

    /// <summary>
    /// Kürzt lange Pfade für die Anzeige ("D:\…\Mitschnitte").
    /// </summary>
    /// <param name="path">Pfad.</param>
    /// <returns>Gekürzter Pfad.</returns>
    private static string shortenPath(string path)
    {
        const int maxLength = 48;
        if (path.Length <= maxLength)
        {
            return path;
        }

        string root = Path.GetPathRoot(path) ?? string.Empty;
        string tail = path[^(maxLength - root.Length - 2)..];
        int separator = tail.IndexOf(Path.DirectorySeparatorChar);
        return root + "…" + (separator >= 0 ? tail[separator..] : Path.DirectorySeparatorChar + tail);
    }
}
