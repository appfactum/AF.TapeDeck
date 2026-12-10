namespace AF.TapeDeck.Core.Songs;

/// <summary>
/// Unveränderliche Metadaten eines Titels, wie sie in der Datei hinterlegt
/// sind (ID3v2 bei MP3, Vorbis-Comment bei FLAC/OGG, MP4-Atome bei M4A).
/// Nicht vorhandene oder leere Angaben sind <c>null</c>.
/// </summary>
/// <param name="Title">Titel des Songs laut Tag.</param>
/// <param name="Album">Albumname laut Tag.</param>
/// <param name="Artist">Interpret(en) laut Tag.</param>
/// <param name="Duration">Laufzeit des Titels oder <c>null</c>, wenn unbekannt.</param>
public sealed record SongMetadata(string? Title, string? Album, string? Artist, TimeSpan? Duration = null)
{
    /// <summary>Metadaten ohne jede Angabe (Datei ohne oder mit defekten Tags).</summary>
    public static SongMetadata Empty { get; } = new(null, null, null);
}
