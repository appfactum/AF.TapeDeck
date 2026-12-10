using System.Text.Json;
using System.Text.Json.Serialization;
using AF.TapeDeck.Core.Songs;

namespace AF.TapeDeck.Core.Playlists;

/// <summary>
/// Inhalt einer geladenen Mixtape-Datei.
/// </summary>
/// <param name="Name">Name des Mixtapes.</param>
/// <param name="FilePaths">Vollständige Pfade aller gefundenen Titel in Mixtape-Reihenfolge.</param>
/// <param name="MissingCount">Anzahl der Titel, deren Datei nicht (mehr) existiert.</param>
public sealed record MixtapeContent(string Name, IReadOnlyList<string> FilePaths, int MissingCount);

/// <summary>
/// Ergebnis des Ladens eines Mixtapes in den Player.
/// </summary>
/// <param name="LoadedCount">Anzahl der geladenen Titel.</param>
/// <param name="MissingCount">Anzahl der übersprungenen, nicht gefundenen Titel.</param>
public sealed record MixtapeLoadResult(int LoadedCount, int MissingCount);

/// <summary>
/// Liest und schreibt Playlists im Mixtape-Format (*.mixtape). Das Format ist
/// lesbares JSON mit Formatkennung und Version. Titelpfade werden relativ zum
/// Speicherort der Mixtape-Datei abgelegt, damit Mixtape und Musikordner
/// gemeinsam verschoben werden können (liegen sie auf verschiedenen
/// Laufwerken, wird automatisch der absolute Pfad gespeichert). Interpret und
/// Titel werden zur besseren Lesbarkeit mitgespeichert, beim Laden aber
/// nicht benötigt. Die Serialisierung nutzt den System.Text.Json-Quellgenerator
/// (keine Reflection, schnell und speichersparend).
/// </summary>
public static class MixtapeFile
{
    /// <summary>Dateierweiterung von Mixtapes.</summary>
    public const string Extension = ".mixtape";

    /// <summary>Formatkennung in der Datei.</summary>
    // Bewusst unverändert seit dem Vorgänger "Simple Audio Player": eine Änderung
    // würde alle bereits gespeicherten Mixtapes unlesbar machen.
    private const string FormatId = "SimpleAudioPlayer.Mixtape";

    /// <summary>Aktuelle Formatversion.</summary>
    private const int CurrentVersion = 1;

    /// <summary>
    /// Prüft anhand der Erweiterung, ob es sich um eine Mixtape-Datei handelt.
    /// </summary>
    /// <param name="filePath">Zu prüfender Pfad.</param>
    /// <returns>True bei *.mixtape.</returns>
    public static bool IsMixtape(string filePath) =>
        Path.GetExtension(filePath).Equals(Extension, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Speichert die Playlist als Mixtape. Der Name des Mixtapes ist der
    /// Dateiname ohne Erweiterung. Geschrieben wird zunächst in eine
    /// temporäre Datei, die erst nach Erfolg die Zieldatei ersetzt – ein
    /// Fehler hinterlässt so nie ein halb geschriebenes Mixtape.
    /// </summary>
    /// <param name="playlist">Zu speichernde Playlist.</param>
    /// <param name="filePath">Zieldatei.</param>
    /// <param name="cancellationToken">Abbruch.</param>
    /// <returns>Task des Speichervorgangs.</returns>
    public static async Task SaveAsync(Playlist playlist, string filePath, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(playlist);
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);

        // Titel aus einem Tape liegen nicht als Datei vor – eine Liste könnte sie nicht referenzieren
        if (playlist.Songs.Any(static song => song.IsPackaged))
        {
            throw new InvalidOperationException(
                "The cassette contains tracks from a tape. They cannot be saved as a mixtape list – please record a tape instead.");
        }

        string fullPath = Path.GetFullPath(filePath);
        string baseDirectory = Path.GetDirectoryName(fullPath) ?? string.Empty;

        // Momentaufnahme vor dem ersten await (die Playlist ist nicht threadsicher)
        var tracks = new List<MixtapeTrack>(playlist.Count);
        foreach (Song song in playlist.Songs)
        {
            // Nur bereits geladene Metadaten mitschreiben – kein Tag-Lesen beim Speichern
            SongMetadata? metadata = song.IsMetadataLoaded ? song.Metadata : null;
            tracks.Add(new MixtapeTrack(Path.GetRelativePath(baseDirectory, song.FilePath), metadata?.Artist, metadata?.Title));
        }

        var document = new MixtapeDocument(FormatId, CurrentVersion, Path.GetFileNameWithoutExtension(fullPath), tracks);

        string temporaryPath = fullPath + ".tmp";
        await using (var stream = new FileStream(temporaryPath, FileMode.Create, FileAccess.Write, FileShare.None, 4096, useAsync: true))
        {
            await JsonSerializer.SerializeAsync(stream, document, MixtapeJsonContext.Default.MixtapeDocument, cancellationToken)
                .ConfigureAwait(false);
        }

        File.Move(temporaryPath, fullPath, overwrite: true);
    }

    /// <summary>
    /// Lädt ein Mixtape und löst die Titelpfade auf. Nicht mehr vorhandene
    /// Dateien werden übersprungen und gezählt.
    /// </summary>
    /// <param name="filePath">Mixtape-Datei.</param>
    /// <param name="cancellationToken">Abbruch.</param>
    /// <returns>Name, gefundene Titelpfade und Anzahl fehlender Titel.</returns>
    /// <exception cref="InvalidDataException">Die Datei ist kein gültiges Mixtape.</exception>
    /// <exception cref="NotSupportedException">Die Datei stammt aus einer neueren Programmversion.</exception>
    public static async Task<MixtapeContent> LoadAsync(string filePath, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);

        string fullPath = Path.GetFullPath(filePath);
        string fileName = Path.GetFileName(fullPath);
        MixtapeDocument? document;

        await using (var stream = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, useAsync: true))
        {
            try
            {
                document = await JsonSerializer.DeserializeAsync(stream, MixtapeJsonContext.Default.MixtapeDocument, cancellationToken)
                    .ConfigureAwait(false);
            }
            catch (JsonException ex)
            {
                throw new InvalidDataException($"\"{fileName}\" is not a valid mixtape.", ex);
            }
        }

        if (document is null || document.Format != FormatId)
        {
            throw new InvalidDataException($"\"{fileName}\" is not a valid mixtape.");
        }

        if (document.Version > CurrentVersion)
        {
            throw new NotSupportedException($"\"{fileName}\" was created by a newer version of the player (format {document.Version}).");
        }

        string baseDirectory = Path.GetDirectoryName(fullPath) ?? string.Empty;
        IReadOnlyList<MixtapeTrack> tracks = document.Tracks ?? Array.Empty<MixtapeTrack>();
        var filePaths = new List<string>(tracks.Count);
        int missingCount = 0;

        foreach (MixtapeTrack track in tracks)
        {
            if (string.IsNullOrWhiteSpace(track.Path))
            {
                missingCount++;
                continue;
            }

            // Relative Pfade beziehen sich auf den Mixtape-Ordner; absolute bleiben unverändert
            string resolvedPath = Path.GetFullPath(Path.Combine(baseDirectory, track.Path));
            if (File.Exists(resolvedPath))
            {
                filePaths.Add(resolvedPath);
            }
            else
            {
                missingCount++;
            }
        }

        string name = string.IsNullOrWhiteSpace(document.Name) ? Path.GetFileNameWithoutExtension(fullPath) : document.Name;
        return new MixtapeContent(name, filePaths, missingCount);
    }
}

/// <summary>
/// Dateistruktur eines Mixtapes (JSON-Wurzel).
/// </summary>
/// <param name="Format">Formatkennung.</param>
/// <param name="Version">Formatversion.</param>
/// <param name="Name">Name des Mixtapes.</param>
/// <param name="Tracks">Titel in Wiedergabe-Reihenfolge.</param>
internal sealed record MixtapeDocument(string Format, int Version, string? Name, IReadOnlyList<MixtapeTrack>? Tracks);

/// <summary>
/// Ein Titel im Mixtape.
/// </summary>
/// <param name="Path">Pfad relativ zur Mixtape-Datei (oder absolut).</param>
/// <param name="Artist">Interpret (nur zur Information).</param>
/// <param name="Title">Titel (nur zur Information).</param>
internal sealed record MixtapeTrack(string Path, string? Artist, string? Title);

/// <summary>
/// Quellgenerierter JSON-Kontext für Mixtape-Dateien und das Mixtape-Verzeichnis
/// (lesbar eingerückt, camelCase).
/// </summary>
[JsonSourceGenerationOptions(WriteIndented = true, PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(MixtapeDocument))]
[JsonSerializable(typeof(MixtapeLibraryDocument))]
[JsonSerializable(typeof(TapeManifest))]
internal sealed partial class MixtapeJsonContext : JsonSerializerContext
{
}
