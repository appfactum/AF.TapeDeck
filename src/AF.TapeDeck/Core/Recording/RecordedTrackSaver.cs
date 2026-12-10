using System.Globalization;
using System.Text.RegularExpressions;
using System.Threading.Channels;
using AF.TapeDeck.Core.Encoders;
using AF.TapeDeck.Core.Playlists;
using NAudio.Wave;

namespace AF.TapeDeck.Core.Recording;

/// <summary>
/// Ziel der Aufnahme: Ordner, Format, Name der Quelle (für die Tags) und ob
/// fehlende Tags online gesucht werden.
/// </summary>
/// <param name="Folder">Speicherort der Titel.</param>
/// <param name="Format">Dateiformat.</param>
/// <param name="SourceName">Anwendung, von der aufgenommen wird (z. B. "Spotify").</param>
/// <param name="LookUpTags">True: Album, Jahr, Titelnummer und Cover bei MusicBrainz suchen.</param>
public sealed record RecordingTarget(string Folder, AudioExportFormat Format, string SourceName, bool LookUpTags = false);

/// <summary>
/// Ein gespeicherter Titel.
/// </summary>
/// <param name="FilePath">Fertige Datei.</param>
/// <param name="Info">Angaben zum Titel.</param>
/// <param name="HasDetectedTitle">True, wenn der Name aus dem erkannten Titel stammt.</param>
/// <param name="Tags">Geschriebene Zusatz-Tags (Album, Jahr, Cover …) oder <c>null</c>.</param>
public sealed record SavedRecording(string FilePath, RecordedTrackInfo Info, bool HasDetectedTitle, TrackTags? Tags = null);

/// <summary>
/// Dateinamen der Mitschnitte: erkannter Titel ("Interpret - Titel.mp3")
/// oder – ohne erkennbaren Titel – "Titel001_03_45.mp3" (laufende Nummer
/// je Ordner, Minuten, Sekunden).
/// </summary>
/// <example>
/// <code>
/// RecordingFileNames.CreateFallbackName(7, TimeSpan.FromSeconds(225));   // "Titel007_03_45"
/// RecordingFileNames.FindNextFallbackNumber(@"D:\Mitschnitte");          // z. B. 8
/// </code>
/// </example>
public static partial class RecordingFileNames
{
    /// <summary>Vorsilbe der Ersatznamen.</summary>
    public const string FallbackPrefix = "Titel";

    /// <summary>
    /// Bildet den Ersatznamen "Titel999_MM_SS".
    /// </summary>
    /// <param name="number">Laufende Nummer (ab 1, dreistellig mit führenden Nullen).</param>
    /// <param name="duration">Laufzeit des Titels.</param>
    /// <returns>Name ohne Erweiterung.</returns>
    public static string CreateFallbackName(int number, TimeSpan duration) =>
        string.Create(CultureInfo.InvariantCulture,
            $"{FallbackPrefix}{number:000}_{(int)duration.TotalMinutes:00}_{duration.Seconds:00}");

    /// <summary>
    /// Ermittelt die nächste freie Nummer für Ersatznamen im Ordner (höchste vorhandene + 1).
    /// </summary>
    /// <param name="folder">Speicherort.</param>
    /// <returns>Nächste Nummer (ab 1).</returns>
    public static int FindNextFallbackNumber(string folder)
    {
        int highest = 0;
        try
        {
            if (Directory.Exists(folder))
            {
                foreach (string path in Directory.EnumerateFiles(folder, FallbackPrefix + "*"))
                {
                    Match match = fallbackName().Match(Path.GetFileNameWithoutExtension(path));
                    if (match.Success && int.TryParse(match.Groups[1].ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture, out int number))
                    {
                        highest = Math.Max(highest, number);
                    }
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Ordner nicht lesbar: bei 1 beginnen (doppelte Namen verhindert MakeUnique)
        }

        return highest + 1;
    }

    /// <summary>
    /// Hängt bei Bedarf " (2)", " (3)" … an, damit keine Datei überschrieben wird.
    /// </summary>
    /// <param name="folder">Ordner.</param>
    /// <param name="name">Gewünschter Name ohne Erweiterung.</param>
    /// <param name="extension">Erweiterung mit Punkt.</param>
    /// <returns>Freier vollständiger Pfad.</returns>
    public static string MakeUnique(string folder, string name, string extension)
    {
        string path = Path.Combine(folder, name + extension);
        for (int copy = 2; File.Exists(path); copy++)
        {
            path = Path.Combine(folder, $"{name} ({copy}){extension}");
        }

        return path;
    }

    /// <summary>Ersatzname "Titel123_04_56".</summary>
    [GeneratedRegex(@"^Titel(\d{3,})_\d{2,}_\d{2}$", RegexOptions.CultureInvariant)]
    private static partial Regex fallbackName();
}

/// <summary>
/// Speichert abgeschlossene Titel im Hintergrund: Die Aufnahme liegt als
/// WAV-Datei im Temp-Ordner; ein einzelner Arbeitsthread kodiert sie der
/// Reihe nach ins Zielformat, schreibt die Tags, vergibt den Namen und
/// meldet die fertige Datei. Die Aufnahme läuft währenddessen ungestört
/// weiter. Schlägt das Kodieren fehl, bleibt der Titel als WAV im Zielordner
/// erhalten.
/// <para>
/// Ein aus dem Fenstertitel geschätzter Titel, der genau dem des vorigen
/// Titels entspricht, gilt als nicht erkannt (z. B. ein Radiosender, der nur
/// seinen Namen anzeigt) – dann gilt der Ersatzname.
/// </para>
/// </summary>
/// <example>
/// <code>
/// await using var saver = new RecordedTrackSaver();
/// saver.Saved += saved => Console.WriteLine(saved.FilePath);
/// saver.Enqueue(@"C:\Temp\take-01.wav", info, new RecordingTarget(@"D:\Mitschnitte", AudioExportFormat.Flac, "Spotify"));
/// await saver.WhenIdleAsync();
/// </code>
/// </example>
public sealed class RecordedTrackSaver : IAsyncDisposable
{
    /// <summary>Warteschlange der zu speichernden Titel.</summary>
    private readonly Channel<PendingTrack> queue = Channel.CreateUnbounded<PendingTrack>(new UnboundedChannelOptions { SingleReader = true });

    /// <summary>Synchronisierung für Zähler und Leerlaufsignal.</summary>
    private readonly Lock sync = new();

    /// <summary>Nächste Ersatznummer je Ordner.</summary>
    private readonly Dictionary<string, int> nextFallbackNumbers = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Arbeitsthread.</summary>
    private readonly Task worker;

    /// <summary>Leerlaufsignal (abgeschlossen, solange nichts wartet).</summary>
    private TaskCompletionSource idle = createCompletedSignal();

    /// <summary>Anzahl wartender bzw. laufender Speichervorgänge.</summary>
    private int pendingCount;

    /// <summary>Titel des zuletzt gespeicherten Titels (für die Plausibilitätsprüfung).</summary>
    private TrackTitle? previousTitle;

    /// <summary>
    /// Startet den Arbeitsthread.
    /// </summary>
    public RecordedTrackSaver() => worker = Task.Run(processQueueAsync);

    /// <summary>Ein Titel wurde gespeichert (Arbeitsthread).</summary>
    public event Action<SavedRecording>? Saved;

    /// <summary>Ein Titel konnte nicht wie gewünscht gespeichert werden; Text für den Benutzer (Arbeitsthread).</summary>
    public event Action<string>? Failed;

    /// <summary>Anzahl der Titel, die noch gespeichert werden.</summary>
    public int PendingCount
    {
        get
        {
            lock (sync)
            {
                return pendingCount;
            }
        }
    }

    /// <summary>
    /// Stellt einen abgeschlossenen Titel in die Warteschlange.
    /// </summary>
    /// <param name="waveFilePath">Temporäre WAV-Datei (wird nach dem Speichern gelöscht).</param>
    /// <param name="info">Angaben zum Titel.</param>
    /// <param name="target">Ziel.</param>
    public void Enqueue(string waveFilePath, RecordedTrackInfo info, RecordingTarget target)
    {
        lock (sync)
        {
            if (pendingCount++ == 0)
            {
                idle = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            }
        }

        if (!queue.Writer.TryWrite(new PendingTrack(waveFilePath, info, target)))
        {
            // Bereits geschlossen (Programmende): WAV sichern statt verwerfen
            keepAsWave(new PendingTrack(waveFilePath, info, target), "The recorder was closed.");
            markDone();
        }
    }

    /// <summary>
    /// Wartet, bis alle Titel gespeichert sind.
    /// </summary>
    /// <returns>Task, der im Leerlauf endet.</returns>
    public Task WhenIdleAsync()
    {
        lock (sync)
        {
            return idle.Task;
        }
    }

    /// <summary>
    /// Speichert die restlichen Titel und beendet den Arbeitsthread.
    /// </summary>
    /// <returns>Task des Beendens.</returns>
    public async ValueTask DisposeAsync()
    {
        queue.Writer.TryComplete();
        await worker.ConfigureAwait(false);
    }

    /// <summary>
    /// Arbeitsthread: speichert die Titel der Reihe nach.
    /// </summary>
    /// <returns>Task des Arbeitsthreads.</returns>
    private async Task processQueueAsync()
    {
        await foreach (PendingTrack track in queue.Reader.ReadAllAsync().ConfigureAwait(false))
        {
            try
            {
                await saveAsync(track).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                // Letzte Absicherung: Ein unerwarteter Fehler darf die Warteschlange nicht beenden
                keepAsWave(track, ex.Message);
            }
            finally
            {
                markDone();
            }
        }
    }

    /// <summary>Höchstdauer der Online-Suche je Titel.</summary>
    private static readonly TimeSpan LookupTimeout = TimeSpan.FromSeconds(20);

    /// <summary>
    /// Kodiert, benennt, versieht mit Tags und meldet einen Titel. Die Online-Suche
    /// nach Album und Cover läuft parallel zum Kodieren.
    /// </summary>
    /// <param name="track">Wartender Titel.</param>
    /// <returns>Task des Speicherns.</returns>
    private async Task saveAsync(PendingTrack track)
    {
        RecordingTarget target = track.Target;
        TrackTitle? title = plausibleTitle(track.Info.Title);
        string extension = target.Format.GetExtension();
        string? temporaryPath = null;

        using var lookupTimeout = new CancellationTokenSource(LookupTimeout);
        Task<TrackTags?> onlineLookup = target.LookUpTags && title is { Artist: { } artist }
            ? RecordingTagLookup.LookupAsync(artist, title.Title, track.Info.Duration, lookupTimeout.Token)
            : Task.FromResult<TrackTags?>(null);

        try
        {
            Directory.CreateDirectory(target.Folder);
            string name = title is null
                ? RecordingFileNames.CreateFallbackName(takeFallbackNumber(target.Folder), track.Info.Duration)
                : TrackFileNames.Sanitize(title.DisplayText);

            temporaryPath = Path.Combine(target.Folder, $"~AF.TapeDeck-{Guid.NewGuid():N}{extension}");
            using (var reader = new WaveFileReader(track.WaveFilePath))
            {
                AudioFileEncoder.Encode(reader, target.Format, temporaryPath, progress: null, CancellationToken.None);
            }

            // Angaben der Anwendung haben Vorrang; MusicBrainz füllt Lücken
            TrackTags? onlineTags = await onlineLookup.ConfigureAwait(false);
            TrackTags? tags = title?.Tags is { } ownTags ? ownTags.FillFrom(onlineTags) : onlineTags;

            writeTags(temporaryPath, title, tags, target);
            string finalPath = RecordingFileNames.MakeUnique(target.Folder, name, extension);
            File.Move(temporaryPath, finalPath);
            temporaryPath = null;
            tryDelete(track.WaveFilePath);

            previousTitle = track.Info.Title;
            Saved?.Invoke(new SavedRecording(finalPath, track.Info, title is not null, tags));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or InvalidDataException
                                       or NotSupportedException or System.Runtime.InteropServices.COMException or ArgumentException)
        {
            keepAsWave(track, ex.Message);
        }
        finally
        {
            if (temporaryPath is not null)
            {
                tryDelete(temporaryPath);
            }
        }
    }

    /// <summary>
    /// Verwirft Fenstertitel, die sich seit dem vorigen Titel nicht geändert haben.
    /// </summary>
    /// <param name="title">Erkannter Titel.</param>
    /// <returns>Der Titel oder <c>null</c>, wenn er nicht glaubwürdig ist.</returns>
    private TrackTitle? plausibleTitle(TrackTitle? title) =>
        title is { Source: TrackTitleSource.WindowTitle } && title == previousTitle ? null : title;

    /// <summary>
    /// Vergibt die nächste Ersatznummer des Ordners.
    /// </summary>
    /// <param name="folder">Ordner.</param>
    /// <returns>Nummer.</returns>
    private int takeFallbackNumber(string folder)
    {
        string key = Path.GetFullPath(folder);
        lock (sync)
        {
            if (!nextFallbackNumbers.TryGetValue(key, out int number))
            {
                number = RecordingFileNames.FindNextFallbackNumber(key);
            }

            nextFallbackNumbers[key] = number + 1;
            return number;
        }
    }

    /// <summary>
    /// Sichert einen Titel, der nicht kodiert werden konnte, als WAV im Zielordner.
    /// </summary>
    /// <param name="track">Titel.</param>
    /// <param name="reason">Ursache für die Meldung.</param>
    private void keepAsWave(PendingTrack track, string reason)
    {
        try
        {
            string folder = Directory.Exists(track.Target.Folder) ? track.Target.Folder : Path.GetDirectoryName(track.WaveFilePath)!;
            string name = track.Info.Title is { } title
                ? TrackFileNames.Sanitize(title.DisplayText)
                : RecordingFileNames.CreateFallbackName(takeFallbackNumber(folder), track.Info.Duration);
            string path = RecordingFileNames.MakeUnique(folder, name, ".wav");
            File.Move(track.WaveFilePath, path);
            Failed?.Invoke($"Track {track.Info.TrackNumber} could not be saved as {track.Target.Format.GetDisplayName()} ({reason}). It was kept as {path}.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            Failed?.Invoke($"Track {track.Info.TrackNumber} could not be saved: {reason}");
        }
    }

    /// <summary>
    /// Schreibt Titel, Interpret, Album, Jahr, Titelnummer, Genre, Cover und einen
    /// Vermerk zur Herkunft. Fehler sind unkritisch.
    /// </summary>
    /// <param name="path">Datei.</param>
    /// <param name="title">Erkannter Titel oder <c>null</c>.</param>
    /// <param name="tags">Zusatz-Tags oder <c>null</c>.</param>
    /// <param name="target">Ziel (Name der Quelle).</param>
    private static void writeTags(string path, TrackTitle? title, TrackTags? tags, RecordingTarget target)
    {
        try
        {
            using TagLib.File file = TagLib.File.Create(path);
            TagLib.Tag tag = file.Tag;
            if (title is not null)
            {
                tag.Title = title.Title;
                if (title.Artist is { } artist)
                {
                    tag.Performers = [artist];
                }
            }

            if (tags is not null)
            {
                writeAlbumTags(tag, tags);
            }

            tag.Comment = string.Create(CultureInfo.InvariantCulture,
                $"Recorded with AF.TAPEDECK from {target.SourceName} on {DateTime.Now:yyyy-MM-dd HH:mm}");
            file.Save();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or TagLib.CorruptFileException
                                       or TagLib.UnsupportedFormatException or NotImplementedException)
        {
            // Ohne Tags weiter – der Dateiname trägt den Titel
        }
    }

    /// <summary>
    /// Überträgt Album, Albuminterpret, Jahr, Titelnummer, Genre und Cover.
    /// </summary>
    /// <param name="tag">Tag der Datei.</param>
    /// <param name="tags">Zusatz-Tags.</param>
    private static void writeAlbumTags(TagLib.Tag tag, TrackTags tags)
    {
        if (tags.Album is { } album)
        {
            tag.Album = album;
        }

        if (tags.AlbumArtist is { } albumArtist)
        {
            tag.AlbumArtists = [albumArtist];
        }

        if (tags.Year is { } year)
        {
            tag.Year = year;
        }

        if (tags.TrackNumber is { } trackNumber)
        {
            tag.Track = trackNumber;
        }

        if (tags.TrackCount is { } trackCount)
        {
            tag.TrackCount = trackCount;
        }

        if (tags.Genre is { } genre)
        {
            tag.Genres = [genre];
        }

        if (tags.Cover is { } cover)
        {
            tag.Pictures =
            [
                new TagLib.Picture(new TagLib.ByteVector(cover))
                {
                    Type = TagLib.PictureType.FrontCover,
                    MimeType = tags.CoverMimeType ?? "image/jpeg",
                    Description = "Cover"
                }
            ];
        }
    }

    /// <summary>
    /// Zählt einen erledigten Titel; beim letzten wird das Leerlaufsignal gesetzt.
    /// </summary>
    private void markDone()
    {
        TaskCompletionSource? completed = null;
        lock (sync)
        {
            if (--pendingCount == 0)
            {
                completed = idle;
            }
        }

        completed?.TrySetResult();
    }

    /// <summary>
    /// Löscht eine Datei, falls vorhanden (Fehler werden ignoriert).
    /// </summary>
    /// <param name="path">Datei.</param>
    private static void tryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Temporäre Datei bleibt liegen
        }
    }

    /// <summary>
    /// Erzeugt ein bereits gesetztes Leerlaufsignal.
    /// </summary>
    /// <returns>Abgeschlossenes Signal.</returns>
    private static TaskCompletionSource createCompletedSignal()
    {
        var signal = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        signal.SetResult();
        return signal;
    }

    /// <summary>
    /// Ein wartender Titel.
    /// </summary>
    /// <param name="WaveFilePath">Temporäre WAV-Datei.</param>
    /// <param name="Info">Angaben zum Titel.</param>
    /// <param name="Target">Ziel.</param>
    private sealed record PendingTrack(string WaveFilePath, RecordedTrackInfo Info, RecordingTarget Target);
}

/// <summary>
/// Ablage der laufenden Titel als WAV-Dateien im Temp-Ordner; abgeschlossene
/// Titel gehen an den <see cref="RecordedTrackSaver"/>.
/// </summary>
/// <example>
/// <code>
/// var storage = new WaveTrackStorage(AudioCaptureSession.Format, (path, info) => saver.Enqueue(path, info, target));
/// </code>
/// </example>
public sealed class WaveTrackStorage : IRecordedTrackStorage
{
    /// <summary>Puffergröße der WAV-Dateien.</summary>
    private const int FileBufferSize = 64 * 1024;

    /// <summary>Format der Aufnahme.</summary>
    private readonly WaveFormat format;

    /// <summary>Wird mit Pfad und Angaben eines abgeschlossenen Titels aufgerufen.</summary>
    private readonly Action<string, RecordedTrackInfo> completed;

    /// <summary>Ordner der temporären WAV-Dateien.</summary>
    private readonly string temporaryFolder = Path.Combine(Path.GetTempPath(), "AF.TapeDeck", "Recorder");

    /// <summary>
    /// Erstellt die Ablage.
    /// </summary>
    /// <param name="format">Format der Aufnahme.</param>
    /// <param name="completed">Empfänger abgeschlossener Titel (Pfad der WAV-Datei, Angaben).</param>
    public WaveTrackStorage(WaveFormat format, Action<string, RecordedTrackInfo> completed)
    {
        ArgumentNullException.ThrowIfNull(format);
        ArgumentNullException.ThrowIfNull(completed);
        this.format = format;
        this.completed = completed;
    }

    /// <summary>
    /// Rettet WAV-Dateien, die nach einem Absturz im Temp-Ordner liegen geblieben
    /// sind: Der WAV-Kopf wird um die tatsächliche Länge ergänzt und die Datei als
    /// "Recovered recording ….wav" in den Zielordner verschoben.
    /// </summary>
    /// <param name="targetFolder">Speicherort des Recorders.</param>
    /// <returns>Pfade der geretteten Dateien.</returns>
    public static IReadOnlyList<string> RecoverOrphanedTakes(string targetFolder)
    {
        string folder = Path.Combine(Path.GetTempPath(), "AF.TapeDeck", "Recorder");
        var recovered = new List<string>();
        if (!Directory.Exists(folder))
        {
            return recovered;
        }

        foreach (string path in Directory.EnumerateFiles(folder, "take-*.wav"))
        {
            try
            {
                if (!repairWaveHeader(path))
                {
                    File.Delete(path);
                    continue;
                }

                Directory.CreateDirectory(targetFolder);
                string name = string.Create(CultureInfo.InvariantCulture, $"Recovered recording {File.GetLastWriteTime(path):yyyy-MM-dd HH.mm.ss}");
                string targetPath = RecordingFileNames.MakeUnique(targetFolder, name, ".wav");
                File.Move(path, targetPath);
                recovered.Add(targetPath);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Gesperrt oder nicht zugreifbar: beim nächsten Start erneut versuchen
            }
        }

        return recovered;
    }

    /// <inheritdoc/>
    public IRecordedTrackFile Create(int trackNumber)
    {
        Directory.CreateDirectory(temporaryFolder);
        string path = Path.Combine(temporaryFolder, string.Create(CultureInfo.InvariantCulture, $"take-{trackNumber:000}-{Guid.NewGuid():N}.wav"));
        var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, FileBufferSize);
        return new WaveTrackFile(path, new WaveFileWriter(stream, format), completed);
    }

    /// <summary>
    /// Trägt die tatsächlichen Längen in RIFF- und data-Abschnitt einer WAV-Datei
    /// ein, deren Kopf nach einem Absturz noch die Länge 0 enthält. Die Abschnitte
    /// vor den Audiodaten werden der Reihe nach durchlaufen (der Kopf von
    /// <see cref="WaveFileWriter"/> ist je nach Format unterschiedlich lang).
    /// </summary>
    /// <param name="path">WAV-Datei.</param>
    /// <returns>False, wenn die Datei keine Audiodaten enthält oder kein WAV-Kopf vorliegt.</returns>
    private static bool repairWaveHeader(string path)
    {
        const int maximumHeaderSize = 256;
        using var stream = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        Span<byte> header = stackalloc byte[maximumHeaderSize];
        int headerLength = stream.ReadAtLeast(header, 12, throwOnEndOfStream: false);
        if (headerLength < 12 || !header[..4].SequenceEqual("RIFF"u8) || !header.Slice(8, 4).SequenceEqual("WAVE"u8))
        {
            return false;
        }

        // Abschnitte durchlaufen, bis "data" gefunden ist
        int position = 12;
        while (position + 8 <= headerLength)
        {
            ReadOnlySpan<byte> chunkId = header.Slice(position, 4);
            uint chunkSize = System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(header.Slice(position + 4, 4));
            if (chunkId.SequenceEqual("data"u8))
            {
                long dataStart = position + 8;
                long dataLength = (stream.Length - dataStart) / TrackSplitter.BytesPerFrame * TrackSplitter.BytesPerFrame;
                if (dataLength <= 0 || dataStart + dataLength > uint.MaxValue)
                {
                    return false;
                }

                System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(header.Slice(4, 4), (uint)(dataStart + dataLength - 8));
                System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(header.Slice(position + 4, 4), (uint)dataLength);
                stream.Position = 0;
                stream.Write(header[..(position + 8)]);
                stream.SetLength(dataStart + dataLength);
                return true;
            }

            // Nächster Abschnitt (Größen sind auf gerade Bytezahlen aufgefüllt)
            position += 8 + (int)Math.Min(chunkSize + (chunkSize & 1), maximumHeaderSize);
        }

        return false;
    }

    /// <summary>
    /// Eine WAV-Datei im Entstehen.
    /// </summary>
    /// <param name="path">Pfad.</param>
    /// <param name="writer">Schreiber.</param>
    /// <param name="completed">Empfänger nach dem Abschluss.</param>
    private sealed class WaveTrackFile(string path, WaveFileWriter writer, Action<string, RecordedTrackInfo> completed) : IRecordedTrackFile
    {
        /// <inheritdoc/>
        public void Write(ReadOnlySpan<byte> pcm) => writer.Write(pcm);

        /// <inheritdoc/>
        public void Complete(RecordedTrackInfo info)
        {
            writer.Dispose();
            completed(path, info);
        }

        /// <inheritdoc/>
        public void Discard()
        {
            writer.Dispose();
            try
            {
                File.Delete(path);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Bleibt im Temp-Ordner liegen
            }
        }
    }
}
