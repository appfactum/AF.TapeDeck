using AF.TapeDeck.Core.Encoders;
using AF.TapeDeck.Core.Songs;
using NAudio.Wave;

namespace AF.TapeDeck.Core.AudioCd;

/// <summary>
/// Wandelt einen Titel einer Audio-CD in eine Audiodatei um – wahlweise AAC,
/// MP3, FLAC oder Ogg Vorbis (Kodierung über <see cref="AudioFileEncoder"/>).
/// Gelesen wird direkt von der CD (<see cref="CdAudioTrackReader"/>). Die fertige Datei erhält Tags
/// (Titel, Interpret, Album, Titelnummer, Jahr), damit sie auch in anderen
/// Programmen richtig erscheint.
/// </summary>
/// <example>
/// <code>
/// CdTrackEncoder.EncodeToFile(cdSong, AudioExportFormat.Flac, @"C:\Musik\01 - Titel.flac",
///     trackNumber: 1, trackCount: 12, fraction => Console.WriteLine($"{fraction:P0}"), CancellationToken.None);
/// </code>
/// </example>
public static class CdTrackEncoder
{
    /// <summary>
    /// Wandelt den Titel um und legt die Datei unter <paramref name="targetPath"/> ab
    /// (zunächst als temporäre Datei im selben Ordner, die erst nach Erfolg umbenannt wird).
    /// </summary>
    /// <param name="song">Titel der Audio-CD.</param>
    /// <param name="format">Zielformat.</param>
    /// <param name="targetPath">Zieldatei (wird ersetzt).</param>
    /// <param name="trackNumber">Titelnummer für das Tag.</param>
    /// <param name="trackCount">Anzahl der Titel für das Tag.</param>
    /// <param name="progress">Fortschritt des Titels 0..1 (optional).</param>
    /// <param name="cancellationToken">Abbruch.</param>
    public static void EncodeToFile(Song song, AudioExportFormat format, string targetPath, int trackNumber, int trackCount,
        Action<double>? progress, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(song);
        string directory = Path.GetDirectoryName(Path.GetFullPath(targetPath)) ?? ".";
        string temporaryPath = Path.Combine(directory, $"~AF.TapeDeck-{Guid.NewGuid():N}{format.GetExtension()}");

        try
        {
            encodeAndTag(song, format, temporaryPath, trackNumber, trackCount, progress, cancellationToken);
            File.Move(temporaryPath, targetPath, overwrite: true);
        }
        finally
        {
            tryDelete(temporaryPath);
        }
    }

    /// <summary>
    /// Wandelt den Titel um und schreibt das Ergebnis in einen Datenstrom
    /// (z. B. einen Archiveintrag des Tapes). Dazwischen liegt eine temporäre
    /// Datei, weil die Windows-Encoder in Dateien schreiben.
    /// </summary>
    /// <param name="song">Titel der Audio-CD.</param>
    /// <param name="format">Zielformat.</param>
    /// <param name="target">Zielstrom.</param>
    /// <param name="trackNumber">Titelnummer für das Tag.</param>
    /// <param name="trackCount">Anzahl der Titel für das Tag.</param>
    /// <param name="progress">Fortschritt des Titels 0..1 (optional).</param>
    /// <param name="cancellationToken">Abbruch.</param>
    public static void EncodeToStream(Song song, AudioExportFormat format, Stream target, int trackNumber, int trackCount,
        Action<double>? progress, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(song);
        ArgumentNullException.ThrowIfNull(target);

        string temporaryPath = Path.Combine(Path.GetTempPath(), $"AF.TapeDeck-{Guid.NewGuid():N}{format.GetExtension()}");
        try
        {
            encodeAndTag(song, format, temporaryPath, trackNumber, trackCount, progress, cancellationToken);
            using var encoded = new FileStream(temporaryPath, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, FileOptions.SequentialScan);
            encoded.CopyTo(target);
        }
        finally
        {
            tryDelete(temporaryPath);
        }
    }

    /// <summary>
    /// Liest den Titel von der CD, kodiert ihn ins Zielformat und schreibt die Tags.
    /// </summary>
    private static void encodeAndTag(Song song, AudioExportFormat format, string path, int trackNumber, int trackCount,
        Action<double>? progress, CancellationToken cancellationToken)
    {
        using (WaveStream reader = song.CreateReader())
        {
            AudioFileEncoder.Encode(reader, format, path, progress, cancellationToken);
        }

        writeTags(path, song, trackNumber, trackCount);
    }

    /// <summary>
    /// Schreibt Titel, Interpret, Album, Titelnummer und Jahr in die Datei.
    /// Fehler sind unkritisch – die Datei bleibt abspielbar.
    /// </summary>
    private static void writeTags(string path, Song song, int trackNumber, int trackCount)
    {
        try
        {
            SongMetadata metadata = song.Metadata;
            AudioCdMetadata? disc = (song as SongCdTrack)?.DiscMetadata;

            using TagLib.File file = TagLib.File.Create(path);
            TagLib.Tag tag = file.Tag;
            tag.Title = metadata.Title;
            tag.Album = metadata.Album;
            if (metadata.Artist is { } artist)
            {
                tag.Performers = [artist];
            }

            if (disc?.Artist is { } albumArtist)
            {
                tag.AlbumArtists = [albumArtist];
            }

            if (uint.TryParse(disc?.Year, out uint year))
            {
                tag.Year = year;
            }

            tag.Track = (uint)trackNumber;
            tag.TrackCount = (uint)trackCount;
            file.Save();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or TagLib.CorruptFileException
                                       or TagLib.UnsupportedFormatException or NotImplementedException)
        {
            // Ohne Tags weiter – Titelangaben stehen ohnehin in Mixtape bzw. Tape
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
            // Temporäre Datei bleibt liegen
        }
    }
}
