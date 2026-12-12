using System.Buffers.Binary;

namespace AF.TapeDeck.Core.Recording;

/// <summary>
/// Zustand des Recorders.
/// </summary>
public enum RecorderState
{
    /// <summary>Keine Aufnahme (Pegelanzeige läuft weiter).</summary>
    Stopped,

    /// <summary>Aufnahmebereit: Der nächste Titel beginnt, sobald ein Signal anliegt.</summary>
    Waiting,

    /// <summary>Ein Titel wird aufgenommen.</summary>
    Recording,

    /// <summary>Angehalten: Der letzte Titel ist abgeschlossen, nichts wird aufgenommen.</summary>
    Paused
}

/// <summary>
/// Angaben zu einem abgeschlossenen Titel.
/// </summary>
/// <param name="TrackNumber">Nummer des Titels in dieser Aufnahmesitzung (ab 1).</param>
/// <param name="Duration">Länge.</param>
/// <param name="Title">Erkannter Titel (der am längsten angezeigte) oder <c>null</c>.</param>
public sealed record RecordedTrackInfo(int TrackNumber, TimeSpan Duration, TrackTitle? Title);

/// <summary>
/// Ablage für die Audiodaten eines Titels während der Aufnahme.
/// </summary>
public interface IRecordedTrackStorage
{
    /// <summary>
    /// Legt die Ablage für einen neuen Titel an.
    /// </summary>
    /// <param name="trackNumber">Nummer des Titels.</param>
    /// <returns>Die Ablage.</returns>
    IRecordedTrackFile Create(int trackNumber);
}

/// <summary>
/// Audiodaten eines einzelnen Titels.
/// </summary>
public interface IRecordedTrackFile
{
    /// <summary>
    /// Hängt PCM-Daten an.
    /// </summary>
    /// <param name="pcm">Daten im Aufnahmeformat.</param>
    void Write(ReadOnlySpan<byte> pcm);

    /// <summary>
    /// Schließt den Titel ab und gibt ihn zum Speichern weiter.
    /// </summary>
    /// <param name="info">Angaben zum Titel.</param>
    void Complete(RecordedTrackInfo info);

    /// <summary>
    /// Verwirft den Titel (zu kurz).
    /// </summary>
    void Discard();
}

/// <summary>
/// Teilt den Mitschnitt in einzelne Titel – wie beim Aufnehmen vom Radio:
/// <list type="bullet">
/// <item><b>Synchronstart:</b> Ein Titel beginnt erst mit dem Signal; eine kurze
/// Vorlaufzeit (Pre-Roll) bewahrt den Anfang, der unter der Schwelle einblendet.</item>
/// <item><b>Pausenerkennung</b> (abschaltbar): Bleibt das Signal länger als
/// <see cref="TrackSplitterOptions.SilenceDuration"/> unter der Schwelle, endet der Titel
/// (ohne die Stille am Ende), und der nächste beginnt mit dem nächsten Signal.
/// Kürzere Pausen bleiben im Titel erhalten.</item>
/// <item><b>Pausentaste:</b> <see cref="TogglePause"/> beendet den Titel; erneutes
/// Drücken beginnt einen neuen.</item>
/// <item><b>Titelwechsel:</b> <see cref="SplitTrack"/> beendet den Titel sofort, der
/// nächste beginnt ohne Lücke.</item>
/// </list>
/// Titel unter <see cref="MinimumSavedDuration"/> (Standard:
/// <see cref="TrackSplitterOptions.MinimumTrackDuration"/>) werden verworfen (z. B.
/// Klickgeräusche; beim Radio Einblendungen unter einer Minute). Mit
/// <see cref="IsSuppressed"/> lässt sich ein Abschnitt ganz auslassen (z. B. Werbung). Für den Titelnamen zählt, welcher erkannte Titel während
/// der Aufnahme am längsten angezeigt wurde.
/// <para>
/// Nicht threadsicher: Der Aufrufer serialisiert Datenblöcke und Befehle.
/// Puffer werden einmalig angelegt.
/// </para>
/// </summary>
/// <example>
/// <code>
/// var splitter = new TrackSplitter(storage, new TrackSplitterOptions(), sampleRate: 44100);
/// splitter.Start();
/// splitter.Process(pcmBlock, currentTitle);   // für jeden Block der Aufnahme
/// splitter.TogglePause();                     // Titel beenden
/// splitter.Stop();
/// </code>
/// </example>
public sealed class TrackSplitter
{
    /// <summary>Bytes je Frame (16 Bit, Stereo).</summary>
    public const int BytesPerFrame = 4;

    /// <summary>Länge der Analyseblöcke (10 ms) – Auflösung der Pausenerkennung.</summary>
    private const int AnalysisBlocksPerSecond = 100;

    /// <summary>Ablage der Titel.</summary>
    private readonly IRecordedTrackStorage storage;

    /// <summary>Einstellungen.</summary>
    private readonly TrackSplitterOptions options;

    /// <summary>Abtastrate.</summary>
    private readonly int sampleRate;

    /// <summary>Bytes je Analyseblock.</summary>
    private readonly int analysisBlockBytes;

    /// <summary>Schwelle als 16-Bit-Betrag.</summary>
    private readonly int silenceAmplitude;

    /// <summary>Höchstlänge eines Titels in Frames (danach beginnt nahtlos ein neuer).</summary>
    private readonly long maximumTrackFrames;

    /// <summary>Zurückgehaltene Stille während eines Titels (wird bei Fortsetzung nachgeschrieben).</summary>
    private readonly byte[] silenceBuffer;

    /// <summary>Ringpuffer des Vorlaufs vor dem Titelbeginn.</summary>
    private readonly byte[] preRollBuffer;

    /// <summary>Stimmen je erkanntem Titel (Frames, in denen er angezeigt wurde).</summary>
    private readonly Dictionary<TrackTitle, (long Frames, TrackTitle Latest)> titleFrames = [];

    /// <summary>Belegte Bytes im Stillepuffer.</summary>
    private int silenceLength;

    /// <summary>Startposition im Vorlaufpuffer.</summary>
    private int preRollStart;

    /// <summary>Belegte Bytes im Vorlaufpuffer.</summary>
    private int preRollLength;

    /// <summary>Ablage des laufenden Titels.</summary>
    private IRecordedTrackFile? currentFile;

    /// <summary>
    /// Erstellt die Titeltrennung.
    /// </summary>
    /// <param name="storage">Ablage der Titel.</param>
    /// <param name="options">Einstellungen (Schwelle, Pausendauer …).</param>
    /// <param name="sampleRate">Abtastrate des Signals (16 Bit, Stereo).</param>
    public TrackSplitter(IRecordedTrackStorage storage, TrackSplitterOptions options, int sampleRate)
    {
        ArgumentNullException.ThrowIfNull(storage);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentOutOfRangeException.ThrowIfLessThan(sampleRate, AnalysisBlocksPerSecond);

        this.storage = storage;
        this.options = options;
        this.sampleRate = sampleRate;
        analysisBlockBytes = sampleRate / AnalysisBlocksPerSecond * BytesPerFrame;
        silenceAmplitude = (int)Math.Round(32767 * Math.Pow(10, options.SilenceThresholdDecibels / 20));
        silenceBuffer = new byte[toBytes(options.SilenceDuration)];
        preRollBuffer = new byte[Math.Max(BytesPerFrame, toBytes(options.PreRoll))];
        maximumTrackFrames = (long)(options.MaximumTrackDuration.TotalSeconds * sampleRate);
        AutoSplit = options.AutoSplit;
        MinimumSavedDuration = options.MinimumTrackDuration;
    }

    /// <summary>Aktueller Zustand.</summary>
    public RecorderState State { get; private set; }

    /// <summary>Nummer des laufenden bzw. zuletzt begonnenen Titels (0 = noch keiner).</summary>
    public int TrackNumber { get; private set; }

    /// <summary>Länge des laufenden Titels in Frames.</summary>
    public long CurrentTrackFrames { get; private set; }

    /// <summary>Länge des laufenden Titels.</summary>
    public TimeSpan CurrentTrackDuration => TimeSpan.FromSeconds((double)CurrentTrackFrames / sampleRate);

    /// <summary>Pausenerkennung ein/aus (auch während der Aufnahme änderbar).</summary>
    public bool AutoSplit { get; set; }

    /// <summary>
    /// Kürzere Titel werden nicht gespeichert (z. B. 60 s beim Radio). Nie kürzer als
    /// <see cref="TrackSplitterOptions.MinimumTrackDuration"/>; die Trennung bei
    /// Titelwechseln (<see cref="SplitTrack"/>) bleibt davon unberührt.
    /// </summary>
    public TimeSpan MinimumSavedDuration
    {
        get;
        set => field = value > options.MinimumTrackDuration ? value : options.MinimumTrackDuration;
    }

    /// <summary>
    /// Auslassen ein/aus (z. B. während Werbung): Beim Einschalten wird der laufende
    /// Titel abgeschlossen; solange eingeschaltet, wird nichts aufgenommen. Danach
    /// beginnt der nächste Titel mit dem nächsten Signal. Die Pausentaste bleibt davon unberührt.
    /// </summary>
    public bool IsSuppressed
    {
        get;
        set
        {
            if (field == value)
            {
                return;
            }

            field = value;
            clearPreRoll();
            if (value && State == RecorderState.Recording)
            {
                finishTrack();
                State = RecorderState.Waiting;
            }
        }
    }

    /// <summary>
    /// Wird aufgerufen, wenn ein Titel beginnt oder endet (z. B. für die Markierung im Monitor).
    /// </summary>
    public event Action? TrackBoundary;

    /// <summary>
    /// Ein Titel wurde nicht gespeichert, weil er kürzer als <see cref="MinimumSavedDuration"/>
    /// war (aber länger als ein bloßes Störgeräusch); mit seiner Länge.
    /// </summary>
    public event Action<TimeSpan>? TrackSkipped;

    /// <summary>
    /// Schaltet auf Aufnahme: Der erste Titel beginnt mit dem nächsten Signal.
    /// </summary>
    public void Start()
    {
        if (State == RecorderState.Stopped)
        {
            TrackNumber = 0;
            State = RecorderState.Waiting;
        }
    }

    /// <summary>
    /// Pausentaste: Während der Aufnahme wird der Titel beendet und angehalten;
    /// im angehaltenen Zustand beginnt mit dem nächsten Signal ein neuer Titel.
    /// </summary>
    public void TogglePause()
    {
        switch (State)
        {
            case RecorderState.Recording:
            case RecorderState.Waiting:
                finishTrack();
                State = RecorderState.Paused;
                break;

            case RecorderState.Paused:
                clearPreRoll();
                State = RecorderState.Waiting;
                break;
        }
    }

    /// <summary>
    /// Beendet den laufenden Titel sofort (z. B. bei einem Titelwechsel der
    /// Anwendung); der nächste beginnt ohne Lücke mit dem nächsten Signal.
    /// Titel unter der doppelten Mindestlänge werden nicht getrennt (Schutz
    /// gegen flackernde Titelanzeigen).
    /// </summary>
    /// <returns>True, wenn getrennt wurde.</returns>
    public bool SplitTrack()
    {
        if (State != RecorderState.Recording || CurrentTrackDuration < options.MinimumTrackDuration * 2)
        {
            return false;
        }

        finishTrack();
        clearPreRoll();
        State = RecorderState.Waiting;
        return true;
    }

    /// <summary>
    /// Beendet die Aufnahme; der laufende Titel wird abgeschlossen.
    /// </summary>
    public void Stop()
    {
        try
        {
            finishTrack();
        }
        finally
        {
            // Auch wenn das Abschließen scheitert (z. B. Datenträger voll): Zustand sicher beenden
            clearPreRoll();
            State = RecorderState.Stopped;
        }
    }

    /// <summary>
    /// Verarbeitet einen Block des Mitschnitts.
    /// </summary>
    /// <param name="pcm">Audiodaten (16 Bit, Stereo, ganze Frames).</param>
    /// <param name="currentTitle">Gerade angezeigter Titel der Anwendung (oder <c>null</c>).</param>
    public void Process(ReadOnlySpan<byte> pcm, TrackTitle? currentTitle)
    {
        if (State == RecorderState.Stopped)
        {
            return;
        }

        // In Analyseblöcke zu 10 ms zerlegen: gleiche Auflösung unabhängig von der Paketgröße
        while (pcm.Length >= BytesPerFrame)
        {
            int length = Math.Min(analysisBlockBytes, pcm.Length - pcm.Length % BytesPerFrame);
            processBlock(pcm[..length], currentTitle);
            pcm = pcm[length..];
        }
    }

    /// <summary>
    /// Verarbeitet einen Analyseblock je nach Zustand.
    /// </summary>
    /// <param name="block">Audiodaten (höchstens 10 ms).</param>
    /// <param name="currentTitle">Angezeigter Titel.</param>
    private void processBlock(ReadOnlySpan<byte> block, TrackTitle? currentTitle)
    {
        // Ausgelassener Abschnitt (z. B. Werbung): weder aufnehmen noch als Vorlauf merken
        if (IsSuppressed && State != RecorderState.Paused)
        {
            return;
        }

        bool isSilent = isBelowThreshold(block);
        switch (State)
        {
            case RecorderState.Paused:
                addToPreRoll(block);
                break;

            case RecorderState.Waiting:
                if (isSilent)
                {
                    addToPreRoll(block);
                }
                else
                {
                    startTrack();
                    writeToTrack(block, currentTitle);
                }

                break;

            case RecorderState.Recording:
                if (CurrentTrackFrames >= maximumTrackFrames)
                {
                    // Sehr lange Aufnahme ohne Trennung: nahtlos in einer neuen Datei weiter (WAV-Grenze 4 GB)
                    finishTrack();
                    startTrack();
                }

                if (!isSilent || !AutoSplit)
                {
                    flushSilence(currentTitle);
                    writeToTrack(block, currentTitle);
                }
                else if (silenceLength + block.Length <= silenceBuffer.Length)
                {
                    // Stille zurückhalten: Endet sie bald, gehört sie zum Titel
                    block.CopyTo(silenceBuffer.AsSpan(silenceLength));
                    silenceLength += block.Length;
                }
                else
                {
                    // Pause lang genug: Titel ohne die Stille abschließen
                    finishTrack();
                    clearPreRoll();
                    addToPreRoll(block);
                    State = RecorderState.Waiting;
                }

                break;
        }
    }

    /// <summary>
    /// Beginnt einen neuen Titel mit dem Inhalt des Vorlaufpuffers.
    /// </summary>
    private void startTrack()
    {
        TrackNumber++;
        CurrentTrackFrames = 0;
        titleFrames.Clear();
        currentFile = storage.Create(TrackNumber);
        State = RecorderState.Recording;
        TrackBoundary?.Invoke();

        // Vorlauf in zeitlicher Reihenfolge schreiben (zwei Abschnitte im Ring)
        int firstPart = Math.Min(preRollLength, preRollBuffer.Length - preRollStart);
        writeRaw(preRollBuffer.AsSpan(preRollStart, firstPart));
        writeRaw(preRollBuffer.AsSpan(0, preRollLength - firstPart));
        clearPreRoll();
    }

    /// <summary>
    /// Schreibt zurückgehaltene Stille in den Titel (die Pause war kurz).
    /// </summary>
    /// <param name="currentTitle">Angezeigter Titel.</param>
    private void flushSilence(TrackTitle? currentTitle)
    {
        if (silenceLength > 0)
        {
            writeToTrack(silenceBuffer.AsSpan(0, silenceLength), currentTitle);
            silenceLength = 0;
        }
    }

    /// <summary>
    /// Schreibt Daten in den Titel und zählt die Frames für den angezeigten Titel.
    /// </summary>
    /// <param name="pcm">Daten.</param>
    /// <param name="currentTitle">Angezeigter Titel.</param>
    private void writeToTrack(ReadOnlySpan<byte> pcm, TrackTitle? currentTitle)
    {
        writeRaw(pcm);
        if (currentTitle is not null)
        {
            // Gleicher Titel kann mit nachgereichten Angaben (Cover, Album) kommen: die neuesten behalten
            long frames = titleFrames.TryGetValue(currentTitle, out (long Frames, TrackTitle Latest) entry) ? entry.Frames : 0;
            titleFrames[currentTitle] = (frames + pcm.Length / BytesPerFrame, currentTitle);
        }
    }

    /// <summary>
    /// Schreibt Daten in die Ablage des Titels.
    /// </summary>
    /// <param name="pcm">Daten.</param>
    private void writeRaw(ReadOnlySpan<byte> pcm)
    {
        if (pcm.IsEmpty || currentFile is null)
        {
            return;
        }

        currentFile.Write(pcm);
        CurrentTrackFrames += pcm.Length / BytesPerFrame;
    }

    /// <summary>
    /// Schließt den laufenden Titel ab (zu kurze Titel werden verworfen).
    /// Zurückgehaltene Stille am Ende entfällt.
    /// </summary>
    private void finishTrack()
    {
        silenceLength = 0;
        if (currentFile is not { } file)
        {
            return;
        }

        currentFile = null;
        TimeSpan duration = CurrentTrackDuration;
        if (duration < MinimumSavedDuration)
        {
            file.Discard();
            TrackNumber--;
            if (duration >= options.MinimumTrackDuration)
            {
                TrackSkipped?.Invoke(duration);
            }
        }
        else
        {
            file.Complete(new RecordedTrackInfo(TrackNumber, duration, mostShownTitle()));
            TrackBoundary?.Invoke();
        }

        CurrentTrackFrames = 0;
        titleFrames.Clear();
    }

    /// <summary>
    /// Ermittelt den Titel, der während der Aufnahme am längsten angezeigt wurde.
    /// </summary>
    /// <returns>Titel oder <c>null</c>.</returns>
    private TrackTitle? mostShownTitle()
    {
        TrackTitle? best = null;
        long bestFrames = 0;
        foreach ((long frames, TrackTitle latest) in titleFrames.Values)
        {
            if (frames > bestFrames)
            {
                best = latest;
                bestFrames = frames;
            }
        }

        return best;
    }

    /// <summary>
    /// Prüft, ob der Block unter der Stilleschwelle bleibt.
    /// </summary>
    /// <param name="block">Audiodaten.</param>
    /// <returns>True bei Stille.</returns>
    private bool isBelowThreshold(ReadOnlySpan<byte> block)
    {
        for (int offset = 0; offset + 1 < block.Length; offset += 2)
        {
            int sample = BinaryPrimitives.ReadInt16LittleEndian(block.Slice(offset, 2));
            if (sample > silenceAmplitude || sample < -silenceAmplitude)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Hängt Daten an den Vorlauf-Ringpuffer an (ältere Daten werden überschrieben).
    /// </summary>
    /// <param name="block">Audiodaten.</param>
    private void addToPreRoll(ReadOnlySpan<byte> block)
    {
        if (block.Length >= preRollBuffer.Length)
        {
            block[^preRollBuffer.Length..].CopyTo(preRollBuffer);
            preRollStart = 0;
            preRollLength = preRollBuffer.Length;
            return;
        }

        int writePosition = (preRollStart + preRollLength) % preRollBuffer.Length;
        int firstPart = Math.Min(block.Length, preRollBuffer.Length - writePosition);
        block[..firstPart].CopyTo(preRollBuffer.AsSpan(writePosition));
        block[firstPart..].CopyTo(preRollBuffer);

        int overflow = preRollLength + block.Length - preRollBuffer.Length;
        if (overflow > 0)
        {
            // Älteste Daten verdrängt: Anfang nachziehen
            preRollStart = (preRollStart + overflow) % preRollBuffer.Length;
            preRollLength = preRollBuffer.Length;
        }
        else
        {
            preRollLength += block.Length;
        }
    }

    /// <summary>
    /// Leert den Vorlaufpuffer.
    /// </summary>
    private void clearPreRoll()
    {
        preRollStart = 0;
        preRollLength = 0;
    }

    /// <summary>
    /// Rechnet eine Dauer in ganze Frames (Bytes) um.
    /// </summary>
    /// <param name="duration">Dauer.</param>
    /// <returns>Bytes.</returns>
    private int toBytes(TimeSpan duration) => (int)(duration.TotalSeconds * sampleRate) * BytesPerFrame;
}

/// <summary>
/// Einstellungen der Titeltrennung.
/// </summary>
/// <example>
/// <code>
/// var options = new TrackSplitterOptions { SilenceDuration = TimeSpan.FromSeconds(1.5) };
/// </code>
/// </example>
public sealed class TrackSplitterOptions
{
    /// <summary>Pausenerkennung beim Start ein (Standard) oder aus.</summary>
    public bool AutoSplit { get; init; } = true;

    /// <summary>Schwelle für Stille in dBFS (Standard -50 dB; leises Rauschen zählt als Stille).</summary>
    public double SilenceThresholdDecibels { get; init; } = -50;

    /// <summary>Mindestdauer einer Pause, die zwei Titel trennt (Standard 2 s).</summary>
    public TimeSpan SilenceDuration { get; init; } = TimeSpan.FromSeconds(2);

    /// <summary>Vorlauf vor dem Signalbeginn (Standard 250 ms).</summary>
    public TimeSpan PreRoll { get; init; } = TimeSpan.FromMilliseconds(250);

    /// <summary>Kürzere Titel werden verworfen (Standard 3 s).</summary>
    public TimeSpan MinimumTrackDuration { get; init; } = TimeSpan.FromSeconds(3);

    /// <summary>Längere Titel werden nahtlos geteilt (Standard 3 h; bleibt deutlich unter der WAV-Grenze von 4 GB).</summary>
    public TimeSpan MaximumTrackDuration { get; init; } = TimeSpan.FromHours(3);
}
