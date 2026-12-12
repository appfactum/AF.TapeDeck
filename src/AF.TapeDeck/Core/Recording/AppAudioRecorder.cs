using System.Buffers;
using System.Threading.Channels;
using AF.TapeDeck.Core.Radio;

namespace AF.TapeDeck.Core.Recording;

/// <summary>
/// Recorder für den Ton anderer Anwendungen – wie früher das Mitschneiden
/// vom Radio. Verbindet Mitschnitt (<see cref="AudioCaptureSession"/>),
/// Pegelauswertung (<see cref="SignalMonitor"/>), Titeltrennung
/// (<see cref="TrackSplitter"/>) und das Speichern im Hintergrund
/// (<see cref="RecordedTrackSaver"/>).
/// <list type="bullet">
/// <item>Nach <see cref="SelectSourceAsync"/> läuft die Pegelanzeige (Monitor),
/// aufgenommen wird erst nach <see cref="StartRecording"/>.</item>
/// <item>Ohne Windows 11 (Process Loopback) nimmt der Recorder den gesamten
/// Systemton auf; die Titel werden trotzdem aus der gewählten Anwendung gelesen.</item>
/// <item>Beim eigenen Tuner lässt der Recorder Werbung und Senderkennungen aus
/// (<see cref="RadioOutput.IsAdvertisement"/>, je Datenblock zum Zeitpunkt des Hörens)
/// und speichert nur Titel ab <see cref="TunerMinimumTrackDuration"/>.</item>
/// </list>
/// Der Aufnahme-Thread kopiert die Pakete nur in eine Warteschlange; Auswertung,
/// Titeltrennung und Schreiben erledigt ein eigener Verarbeitungs-Thread. So
/// führen langsame Datenträger nicht zu Aussetzern. Datenblöcke und Befehle der
/// Oberfläche sind über eine Sperre serialisiert; Ereignisse kommen aus
/// Hintergrund-Threads.
/// </summary>
/// <example>
/// <code>
/// await using var recorder = new AppAudioRecorder();
/// recorder.TrackSaved += saved => playlist.AppendWithoutPlaying([saved.FilePath]);
/// await recorder.SelectSourceAsync(spotify);
/// recorder.StartRecording(new RecordingTarget(@"D:\Mitschnitte", AudioExportFormat.Mp3, "Spotify"));
/// recorder.TogglePause();      // Titel beenden …
/// recorder.TogglePause();      // … und neuen beginnen
/// recorder.StopRecording();
/// </code>
/// </example>
public sealed class AppAudioRecorder : IAsyncDisposable
{
    /// <summary>Kürzeste Länge eines gespeicherten Titels bei Aufnahmen vom Tuner (kürzere sind meist Einblendungen).</summary>
    public static readonly TimeSpan TunerMinimumTrackDuration = TimeSpan.FromSeconds(60);

    /// <summary>Serialisiert Datenblöcke und Befehle.</summary>
    private readonly Lock sync = new();

    /// <summary>Titeltrennung.</summary>
    private readonly TrackSplitter splitter;

    /// <summary>Speichern im Hintergrund.</summary>
    private readonly RecordedTrackSaver saver = new();

    /// <summary>Serialisiert das Umschalten der Quelle (schnelles Umschalten darf keinen Mitschnitt verwaisen lassen).</summary>
    private readonly SemaphoreSlim sourceSwitch = new(1, 1);

    /// <summary>Warteschlange vom Aufnahme- zum Verarbeitungs-Thread.</summary>
    private readonly Channel<PcmBlock> blocks = Channel.CreateUnbounded<PcmBlock>(new UnboundedChannelOptions { SingleReader = true });

    /// <summary>Verarbeitungs-Thread.</summary>
    private readonly Task processing;

    /// <summary>Laufender Mitschnitt (oder <c>null</c>).</summary>
    private IAudioCapture? capture;

    /// <summary>Ausgang des eigenen Radio-Tuners (Quelle <see cref="AudioSource.Tuner"/>) oder <c>null</c>.</summary>
    private readonly RadioOutput? tunerOutput;

    /// <summary>Ziel der laufenden Aufnahme.</summary>
    private RecordingTarget? target;

    /// <summary>Zuletzt erkannter Titel der Quelle (wird von der Oberfläche gesetzt).</summary>
    private volatile TrackTitle? currentTitle;

    /// <summary>True, solange der Tuner die Quelle ist (wird im Aufnahme-Thread gelesen).</summary>
    private volatile bool isTunerSource;

    /// <summary>Wert von <see cref="IsSuppressing"/> (vom Verarbeitungs-Thread gesetzt).</summary>
    private volatile bool isSuppressing;

    /// <summary>True nach <see cref="DisposeAsync"/>: kein neuer Mitschnitt mehr.</summary>
    private volatile bool isDisposed;

    /// <summary>
    /// Erstellt den Recorder (noch ohne Quelle).
    /// </summary>
    /// <param name="options">Einstellungen der Titeltrennung (optional).</param>
    /// <param name="tunerOutput">Ausgang des Radio-Tuners für die Quelle <see cref="AudioSource.Tuner"/> (optional).</param>
    public AppAudioRecorder(TrackSplitterOptions? options = null, RadioOutput? tunerOutput = null)
    {
        this.tunerOutput = tunerOutput;
        Monitor = new SignalMonitor(AudioCaptureSession.Format.SampleRate);
        splitter = new TrackSplitter(
            new WaveTrackStorage(AudioCaptureSession.Format, onTrackCompleted),
            options ?? new TrackSplitterOptions(),
            AudioCaptureSession.Format.SampleRate);
        splitter.TrackBoundary += Monitor.MarkTrackBoundary;
        splitter.TrackSkipped += duration => TrackSkipped?.Invoke(duration);
        saver.Saved += saved => TrackSaved?.Invoke(saved);
        saver.Failed += message => SaveFailed?.Invoke(message);
        processing = Task.Run(processBlocksAsync);
    }

    /// <summary>True, wenn einzelne Anwendungen aufgenommen werden können (Windows 11).</summary>
    public static bool CanRecordSingleApplication => ProcessLoopbackActivator.IsSupported;

    /// <summary>Pegel und Hüllkurve für die Anzeige.</summary>
    public SignalMonitor Monitor { get; }

    /// <summary>Gewählte Quelle (oder <c>null</c>, solange kein Mitschnitt läuft).</summary>
    public AudioSource? Source { get; private set; }

    /// <summary>True, wenn trotz gewählter Anwendung der gesamte Systemton aufgenommen wird (Windows 10).</summary>
    public bool IsCapturingSystemMix { get; private set; }

    /// <summary>Zustand der Aufnahme.</summary>
    public RecorderState State
    {
        get
        {
            lock (sync)
            {
                return splitter.State;
            }
        }
    }

    /// <summary>Nummer des laufenden bzw. letzten Titels der Sitzung.</summary>
    public int TrackNumber
    {
        get
        {
            lock (sync)
            {
                return splitter.TrackNumber;
            }
        }
    }

    /// <summary>Länge des laufenden Titels.</summary>
    public TimeSpan TrackDuration
    {
        get
        {
            lock (sync)
            {
                return splitter.CurrentTrackDuration;
            }
        }
    }

    /// <summary>Pausenerkennung ein/aus (auch während der Aufnahme).</summary>
    public bool AutoSplit
    {
        get
        {
            lock (sync)
            {
                return splitter.AutoSplit;
            }
        }
        set
        {
            lock (sync)
            {
                splitter.AutoSplit = value;
            }
        }
    }

    /// <summary>Anzahl der Titel, die noch gespeichert werden.</summary>
    public int PendingSaves => saver.PendingCount;

    /// <summary>True, solange ein Abschnitt ausgelassen wird (Werbung beim Tuner).</summary>
    public bool IsSuppressing => isSuppressing;

    /// <summary>
    /// Ein Titel wurde nicht gespeichert, weil er zu kurz war (Länge; Hintergrund-Thread).
    /// </summary>
    public event Action<TimeSpan>? TrackSkipped;

    /// <summary>Ein Titel wurde gespeichert (Hintergrund-Thread).</summary>
    public event Action<SavedRecording>? TrackSaved;

    /// <summary>Ein Titel konnte nicht wie gewünscht gespeichert werden (Hintergrund-Thread).</summary>
    public event Action<string>? SaveFailed;

    /// <summary>Der Mitschnitt ist ausgefallen; eine laufende Aufnahme wurde beendet (Aufnahme-Thread).</summary>
    public event Action<Exception>? CaptureFailed;

    /// <summary>Die Aufnahme musste abgebrochen werden (z. B. Datenträger voll); Hintergrund- oder UI-Thread.</summary>
    public event Action<Exception>? RecordingFailed;

    /// <summary>
    /// Setzt den gerade angezeigten Titel der Quelle (für Dateiname und Tags).
    /// </summary>
    /// <param name="title">Titel oder <c>null</c>.</param>
    public void SetCurrentTitle(TrackTitle? title) => currentTitle = title;

    /// <summary>
    /// Wählt die Quelle und startet den Mitschnitt für die Pegelanzeige. Während
    /// einer Aufnahme ist kein Wechsel möglich; Aufrufe nacheinander werden der
    /// Reihe nach ausgeführt.
    /// </summary>
    /// <param name="source">Anwendung oder <see cref="AudioSource.SystemMix"/>.</param>
    /// <returns>Task des Umschaltens.</returns>
    /// <exception cref="InvalidOperationException">Es wird gerade aufgenommen.</exception>
    public async Task SelectSourceAsync(AudioSource source)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (State != RecorderState.Stopped)
        {
            throw new InvalidOperationException("Stop the recording before choosing another source.");
        }

        await sourceSwitch.WaitAsync().ConfigureAwait(false);
        try
        {
            if (isDisposed)
            {
                return;
            }

            stopCapture();
            Monitor.Clear();
            Source = null;
            currentTitle = null;
            isTunerSource = false;

            // Radio: Einblendungen unter einer Minute nicht speichern; andere Quellen wie bisher
            lock (sync)
            {
                splitter.MinimumSavedDuration = source.IsTuner ? TunerMinimumTrackDuration : TimeSpan.Zero;
                splitter.IsSuppressed = false;
            }

            // Tuner: direkt am Ausgang des eigenen Tuners anschließen (kein Windows-Mitschnitt)
            bool useSystemMix = !source.IsTuner && (source.IsSystemMix || !CanRecordSingleApplication);
            IAudioCapture session;
            if (source.IsTuner)
            {
                session = (tunerOutput ?? throw new InvalidOperationException("The tuner is not available.")).Connect(onCaptured);
            }
            else
            {
                session = useSystemMix
                    ? await Task.Run(() => AudioCaptureSession.StartSystemMix(onCaptured, onCaptureFailed)).ConfigureAwait(false)
                    : await AudioCaptureSession.StartProcessAsync(source.ProcessId, onCaptured, onCaptureFailed).ConfigureAwait(false);
            }

            // Während des Startens beendet: den neuen Mitschnitt gleich wieder schließen
            if (isDisposed)
            {
                session.Failed -= onCaptureFailed;
                session.Dispose();
                return;
            }

            IsCapturingSystemMix = useSystemMix;
            capture = session;
            Source = source;
            isTunerSource = source.IsTuner;
        }
        finally
        {
            sourceSwitch.Release();
        }
    }

    /// <summary>
    /// Beginnt die Aufnahme: Der erste Titel startet mit dem nächsten Signal.
    /// </summary>
    /// <param name="recordingTarget">Ordner, Format und Name der Quelle.</param>
    /// <exception cref="InvalidOperationException">Es ist keine Quelle gewählt.</exception>
    public void StartRecording(RecordingTarget recordingTarget)
    {
        ArgumentNullException.ThrowIfNull(recordingTarget);
        if (capture is null)
        {
            throw new InvalidOperationException("Choose a source first.");
        }

        Directory.CreateDirectory(recordingTarget.Folder);
        lock (sync)
        {
            target = recordingTarget;
            splitter.Start();
        }
    }

    /// <summary>
    /// Pausentaste: beendet den laufenden Titel bzw. beginnt einen neuen.
    /// </summary>
    public void TogglePause() => runCommand(static trackSplitter => trackSplitter.TogglePause());

    /// <summary>
    /// Beendet den laufenden Titel sofort (Titelwechsel der Anwendung).
    /// </summary>
    /// <returns>True, wenn getrennt wurde.</returns>
    public bool SplitTrack()
    {
        bool split = false;
        runCommand(trackSplitter => split = trackSplitter.SplitTrack());
        return split;
    }

    /// <summary>
    /// Beendet die Aufnahme; der laufende Titel wird gespeichert.
    /// </summary>
    public void StopRecording() => runCommand(static trackSplitter => trackSplitter.Stop());

    /// <summary>
    /// Wartet, bis alle Titel gespeichert sind.
    /// </summary>
    /// <returns>Task, der im Leerlauf endet.</returns>
    public Task WhenSavedAsync() => saver.WhenIdleAsync();

    /// <summary>
    /// Beendet Mitschnitt und Aufnahme und speichert die restlichen Titel.
    /// </summary>
    /// <returns>Task des Beendens.</returns>
    public async ValueTask DisposeAsync()
    {
        if (isDisposed)
        {
            return;
        }

        isDisposed = true;

        // Mitschnitt außerhalb des UI-Threads beenden (wartet auf den Aufnahme-Thread)
        await Task.Run(stopCapture).ConfigureAwait(false);

        // Erst alle bereits eingegangenen Blöcke verarbeiten, dann den letzten Titel abschließen
        blocks.Writer.TryComplete();
        await processing.ConfigureAwait(false);
        StopRecording();
        await saver.DisposeAsync().ConfigureAwait(false);
    }

    /// <summary>
    /// Aufnahme-Thread: Paket in die Warteschlange kopieren (sonst nichts – der Thread muss schnell bleiben).
    /// </summary>
    /// <param name="pcm">Audiodaten.</param>
    private void onCaptured(ReadOnlySpan<byte> pcm)
    {
        if (pcm.IsEmpty)
        {
            return;
        }

        // Werbung wird zum Zeitpunkt des Hörens markiert – nicht erst, wenn der Block verarbeitet wird
        bool isAdvertisement = isTunerSource && tunerOutput is { IsAdvertisement: true };
        byte[] buffer = ArrayPool<byte>.Shared.Rent(pcm.Length);
        pcm.CopyTo(buffer);
        if (!blocks.Writer.TryWrite(new PcmBlock(buffer, pcm.Length, isAdvertisement)))
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    /// <summary>
    /// Verarbeitungs-Thread: Pegel auswerten, Titeltrennung füttern, Puffer zurückgeben.
    /// </summary>
    /// <returns>Task des Verarbeitungs-Threads.</returns>
    private async Task processBlocksAsync()
    {
        await foreach (PcmBlock block in blocks.Reader.ReadAllAsync().ConfigureAwait(false))
        {
            try
            {
                processBlock(block);
            }
            catch (Exception ex)
            {
                // Letzte Absicherung (z. B. Datenträger voll): Aufnahme beenden statt das Programm
                abortRecording(ex);
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(block.Buffer);
            }
        }
    }

    /// <summary>
    /// Wertet einen Block aus und gibt ihn an die Titeltrennung weiter.
    /// </summary>
    /// <param name="block">Datenblock.</param>
    private void processBlock(PcmBlock block)
    {
        ReadOnlySpan<byte> pcm = block.Buffer.AsSpan(0, block.Length);
        Monitor.Process(pcm);
        lock (sync)
        {
            splitter.IsSuppressed = block.IsAdvertisement;
            splitter.Process(pcm, currentTitle);
        }

        isSuppressing = block.IsAdvertisement;
    }

    /// <summary>
    /// Führt einen Befehl der Oberfläche an der Titeltrennung aus; Dateifehler
    /// beenden die Aufnahme und werden gemeldet.
    /// </summary>
    /// <param name="command">Befehl.</param>
    private void runCommand(Action<TrackSplitter> command)
    {
        try
        {
            lock (sync)
            {
                command(splitter);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            abortRecording(ex);
        }
    }

    /// <summary>
    /// Beendet die Aufnahme nach einem Fehler und meldet ihn.
    /// </summary>
    /// <param name="error">Ursache.</param>
    private void abortRecording(Exception error)
    {
        try
        {
            lock (sync)
            {
                splitter.Stop();
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            // Der Titel ließ sich nicht abschließen; der Zustand ist trotzdem "gestoppt"
        }

        RecordingFailed?.Invoke(error);
    }

    /// <summary>
    /// Ein Titel ist abgeschlossen (unter der Sperre): an das Speichern übergeben.
    /// </summary>
    /// <param name="waveFilePath">Temporäre WAV-Datei.</param>
    /// <param name="info">Angaben zum Titel.</param>
    private void onTrackCompleted(string waveFilePath, RecordedTrackInfo info)
    {
        if (target is { } recordingTarget)
        {
            saver.Enqueue(waveFilePath, info, recordingTarget);
        }
    }

    /// <summary>
    /// Der Mitschnitt ist ausgefallen (Aufnahme-Thread): Aufnahme beenden,
    /// toten Mitschnitt abmelden und melden.
    /// </summary>
    /// <param name="sender">Mitschnitt.</param>
    /// <param name="error">Ursache.</param>
    private void onCaptureFailed(object? sender, Exception error)
    {
        StopRecording();

        // Nur den eigenen, aktuellen Mitschnitt abmelden; Dispose im eigenen Thread wartet nicht auf sich selbst
        if (sender is AudioCaptureSession failedSession
            && ReferenceEquals(Interlocked.CompareExchange(ref capture, null, failedSession), failedSession))
        {
            failedSession.Failed -= onCaptureFailed;
            failedSession.Dispose();
            Source = null;
        }

        CaptureFailed?.Invoke(error);
    }

    /// <summary>
    /// Beendet den laufenden Mitschnitt.
    /// </summary>
    private void stopCapture()
    {
        IAudioCapture? session = Interlocked.Exchange(ref capture, null);
        if (session is not null)
        {
            session.Failed -= onCaptureFailed;
            session.Dispose();
        }
    }

    /// <summary>
    /// Ein Datenblock in der Warteschlange (geliehener Puffer und belegte Länge).
    /// </summary>
    /// <param name="Buffer">Puffer aus dem ArrayPool.</param>
    /// <param name="Length">Belegte Bytes.</param>
    /// <param name="IsAdvertisement">True, wenn der Block während Werbung beim Tuner gehört wurde.</param>
    private readonly record struct PcmBlock(byte[] Buffer, int Length, bool IsAdvertisement);
}
