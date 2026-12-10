using System.Diagnostics.CodeAnalysis;
using System.Windows;
using AF.TapeDeck.Core.Playlists;
using AF.TapeDeck.Core.Songs;

namespace AF.TapeDeck.Infrastructure;

/// <summary>
/// Gemeinsame Auswertung von Drag-and-drop-Daten für Hauptfenster und Kassette.
/// </summary>
public static class DropHelper
{
    /// <summary>
    /// Prüft, ob die Daten Ordner, unterstützte Audiodateien oder ein Mixtape
    /// enthalten (Ordnerinhalte werden erst beim Fallenlassen durchsucht).
    /// </summary>
    /// <param name="data">Drag-Daten.</param>
    /// <returns>True, wenn ein Drop sinnvoll ist.</returns>
    public static bool ContainsAudio(IDataObject data) =>
        data.GetData(DataFormats.FileDrop) is string[] paths
        && paths.Any(static path => Directory.Exists(path) || Song.IsSupported(path)
                                    || PlaylistListFiles.IsCassetteFile(path));

    /// <summary>
    /// Prüft, ob die Daten Mixtapes, M3U-Playlisten oder Tapes enthalten (für das Regal).
    /// </summary>
    /// <param name="data">Drag-Daten.</param>
    /// <returns>True, wenn mindestens eine *.mixtape-, *.m3u(8)- oder *.tape-Datei dabei ist.</returns>
    public static bool ContainsMixtapes(IDataObject data) =>
        data.GetData(DataFormats.FileDrop) is string[] paths
        && paths.Any(static path => PlaylistListFiles.IsCassetteFile(path));

    /// <summary>
    /// Liefert die fallengelassenen Datei- und Ordnerpfade.
    /// </summary>
    /// <param name="data">Drop-Daten.</param>
    /// <param name="paths">Bei Erfolg die Pfade.</param>
    /// <returns>True, wenn Pfade vorhanden sind.</returns>
    public static bool TryGetPaths(IDataObject data, [NotNullWhen(true)] out string[]? paths)
    {
        paths = data.GetData(DataFormats.FileDrop) as string[];
        return paths is { Length: > 0 };
    }
}
