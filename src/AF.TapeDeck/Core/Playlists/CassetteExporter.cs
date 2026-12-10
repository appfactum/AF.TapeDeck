using AF.TapeDeck.Core.AudioCd;
using AF.TapeDeck.Core.Encoders;
using AF.TapeDeck.Core.Songs;

namespace AF.TapeDeck.Core.Playlists;

/// <summary>
/// Ergebnis eines Exports.
/// </summary>
/// <param name="MixtapePath">Pfad der Mixtape-Liste.</param>
/// <param name="Files">Geschriebene Titeldateien (in Kassetten-Reihenfolge).</param>
public sealed record CassetteExportResult(string MixtapePath, IReadOnlyList<string> Files);

/// <summary>
/// Speichert eine Kassette als einzelne Dateien plus Mixtape-Liste in einem
/// Ordner, z. B. "Music\Interpret – Album\01 - Titel.flac" und
/// "Interpret – Album.mixtape". Titel einer Audio-CD werden von der CD
/// gelesen und ins gewählte Format umgewandelt (mit Tags); alle anderen Titel
/// (Dateien, Titel aus Tapes) werden unverändert kopiert. Bricht der Vorgang
/// ab oder schlägt fehl, werden die dabei neu angelegten Dateien entfernt –
/// vorher vorhandene Dateien bleiben unangetastet.
/// </summary>
/// <example>
/// <code>
/// CassetteExportResult result = CassetteExporter.Export(songs, @"C:\Musik\Album", "Album", AudioExportFormat.Flac, progress, token);
/// </code>
/// </example>
public static class CassetteExporter
{
    /// <summary>
    /// Exportiert die Titel. Blockierend – aus einer GUI per Task.Run aufrufen.
    /// </summary>
    /// <param name="songs">Titel der Kassette.</param>
    /// <param name="folder">Zielordner (wird bei Bedarf angelegt).</param>
    /// <param name="name">Name des Mixtapes (Dateiname der Mixtape-Liste).</param>
    /// <param name="cdFormat">Format für Titel einer Audio-CD.</param>
    /// <param name="progress">Fortschritt (optional).</param>
    /// <param name="cancellationToken">Abbruch.</param>
    /// <returns>Mixtape-Liste und geschriebene Dateien.</returns>
    public static CassetteExportResult Export(IReadOnlyList<Song> songs, string folder, string name, AudioExportFormat cdFormat,
        IProgress<TapeRecordingProgress>? progress, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(songs);
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);

        Directory.CreateDirectory(folder);
        var written = new List<string>(songs.Count);
        var created = new List<string>(songs.Count + 1);

        try
        {
            for (int index = 0; index < songs.Count; index++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                Song song = songs[index];
                int trackIndex = index;
                progress?.Report(new TapeRecordingProgress(index + 1, songs.Count, song.Title, (double)index / songs.Count));

                if (song is SongCdTrack)
                {
                    string target = Path.Combine(folder, TrackFileNames.Create(index, song.Title, cdFormat.GetExtension()));
                    rememberIfNew(target, created);
                    Action<double>? report = progress is null
                        ? null
                        : fraction => progress.Report(new TapeRecordingProgress(trackIndex + 1, songs.Count, song.Title, (trackIndex + fraction) / songs.Count));
                    CdTrackEncoder.EncodeToFile(song, cdFormat, target, index + 1, songs.Count, report, cancellationToken);
                    written.Add(target);
                }
                else
                {
                    string originalName = Path.GetFileNameWithoutExtension(song.FileName);
                    string target = Path.Combine(folder, TrackFileNames.Create(index, originalName, Path.GetExtension(song.FileName)));
                    rememberIfNew(target, created);
                    copySong(song, target, cancellationToken);
                    written.Add(target);
                }
            }

            // Mixtape-Liste mit relativen Pfaden im selben Ordner
            string mixtapePath = Path.Combine(folder, TrackFileNames.Sanitize(name) + MixtapeFile.Extension);
            rememberIfNew(mixtapePath, created);
            var playlist = new Playlist();
            playlist.Add(written);
            MixtapeFile.SaveAsync(playlist, mixtapePath, cancellationToken).GetAwaiter().GetResult();

            progress?.Report(new TapeRecordingProgress(songs.Count, songs.Count, string.Empty, 1.0));
            return new CassetteExportResult(mixtapePath, written);
        }
        catch
        {
            // Nur selbst angelegte Dateien entfernen
            foreach (string path in created)
            {
                tryDelete(path);
            }

            throw;
        }
    }

    /// <summary>
    /// Merkt sich eine Zieldatei, wenn sie vorher noch nicht existierte.
    /// </summary>
    /// <param name="path">Zieldatei.</param>
    /// <param name="created">Liste neu angelegter Dateien.</param>
    private static void rememberIfNew(string path, List<string> created)
    {
        if (!File.Exists(path))
        {
            created.Add(path);
        }
    }

    /// <summary>
    /// Kopiert einen Titel unverändert (auch Titel aus Tapes, die nur im Speicher vorliegen).
    /// </summary>
    private static void copySong(Song song, string target, CancellationToken cancellationToken)
    {
        string temporaryPath = target + ".tmp";
        try
        {
            using (Stream source = song.OpenContentStream())
            using (var output = new FileStream(temporaryPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920))
            {
                source.CopyToAsync(output, 81920, cancellationToken).GetAwaiter().GetResult();
            }

            File.Move(temporaryPath, target, overwrite: true);
        }
        finally
        {
            tryDelete(temporaryPath);
        }
    }

    /// <summary>
    /// Löscht eine Datei, falls vorhanden (Fehler werden ignoriert).
    /// </summary>
    private static void tryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Datei bleibt liegen
        }
    }
}
