namespace AF.TapeDeck.Core.Playlists;

/// <summary>
/// Gemeinsamer Zugang zu allen Titellisten-Formaten: Mixtape (*.mixtape) und
/// M3U (*.m3u, *.m3u8). Das Format ergibt sich aus der Dateierweiterung.
/// Tapes (*.tape) enthalten die Titel selbst und gehören nicht dazu
/// (<see cref="MixtapePackage"/>).
/// </summary>
/// <example>
/// <code>
/// if (PlaylistListFiles.IsListFile(path))
/// {
///     MixtapeContent content = await PlaylistListFiles.LoadAsync(path);
/// }
/// await PlaylistListFiles.SaveAsync(player.Playlist, @"D:\Musik\Party.m3u8");
/// </code>
/// </example>
public static class PlaylistListFiles
{
    /// <summary>
    /// Prüft, ob der Pfad eine Titelliste in einem unterstützten Format ist.
    /// </summary>
    /// <param name="filePath">Zu prüfender Pfad.</param>
    /// <returns>True bei *.mixtape, *.m3u und *.m3u8.</returns>
    public static bool IsListFile(string filePath) =>
        MixtapeFile.IsMixtape(filePath) || M3uPlaylistFile.IsM3u(filePath);

    /// <summary>
    /// Prüft, ob der Pfad eine Titelliste oder ein Tape ist (also eine ganze
    /// Kassette, die die bisherige ersetzt und ins Regal kommt).
    /// </summary>
    /// <param name="filePath">Zu prüfender Pfad.</param>
    /// <returns>True bei Titellisten und *.tape.</returns>
    public static bool IsCassetteFile(string filePath) =>
        IsListFile(filePath) || MixtapePackage.IsPackage(filePath);

    /// <summary>
    /// Lädt eine Titelliste im passenden Format.
    /// </summary>
    /// <param name="filePath">Mixtape- oder M3U-Datei.</param>
    /// <param name="cancellationToken">Abbruch.</param>
    /// <returns>Name, gefundene Titelpfade und Anzahl fehlender Titel.</returns>
    public static Task<MixtapeContent> LoadAsync(string filePath, CancellationToken cancellationToken = default) =>
        M3uPlaylistFile.IsM3u(filePath)
            ? M3uPlaylistFile.LoadAsync(filePath, cancellationToken)
            : MixtapeFile.LoadAsync(filePath, cancellationToken);

    /// <summary>
    /// Speichert die Playlist im Format der Dateierweiterung (*.m3u/*.m3u8 als
    /// M3U, alles andere als Mixtape).
    /// </summary>
    /// <param name="playlist">Zu speichernde Playlist.</param>
    /// <param name="filePath">Zieldatei.</param>
    /// <param name="cancellationToken">Abbruch.</param>
    /// <returns>Task des Speichervorgangs.</returns>
    public static Task SaveAsync(Playlist playlist, string filePath, CancellationToken cancellationToken = default) =>
        M3uPlaylistFile.IsM3u(filePath)
            ? M3uPlaylistFile.SaveAsync(playlist, filePath, cancellationToken)
            : MixtapeFile.SaveAsync(playlist, filePath, cancellationToken);
}
