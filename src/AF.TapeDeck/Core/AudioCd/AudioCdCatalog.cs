using System.Collections.Concurrent;

namespace AF.TapeDeck.Core.AudioCd;

/// <summary>
/// Merkt sich für jedes Laufwerk die Internet-Angaben der eingelegten CD,
/// damit CD-Titel, die erst danach entstehen (Kassette einlegen, Fortsetzen),
/// gleich mit Titelnamen erscheinen. Threadsicher, da Metadaten auch im
/// Hintergrund gelesen werden.
/// </summary>
public static class AudioCdCatalog
{
    /// <summary>Laufwerk → Inhaltsverzeichnis und Angaben der CD.</summary>
    private static readonly ConcurrentDictionary<string, (DiscToc Toc, AudioCdMetadata Metadata)> Entries =
        new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Hinterlegt die Angaben einer CD.
    /// </summary>
    /// <param name="driveRoot">Laufwerk, z. B. "D:\".</param>
    /// <param name="toc">Inhaltsverzeichnis der CD (zur Prüfung, ob ein Titel dazugehört).</param>
    /// <param name="metadata">Angaben aus dem Internet.</param>
    public static void Set(string driveRoot, DiscToc toc, AudioCdMetadata metadata) => Entries[driveRoot] = (toc, metadata);

    /// <summary>
    /// Vergisst die Angaben eines Laufwerks (CD entnommen).
    /// </summary>
    /// <param name="driveRoot">Laufwerk.</param>
    public static void Remove(string driveRoot) => Entries.TryRemove(driveRoot, out _);

    /// <summary>
    /// Liefert die Angaben zu einem Titel, sofern seine CD bekannt ist.
    /// </summary>
    /// <param name="track">Titel aus der *.cda-Datei.</param>
    /// <param name="disc">Angaben zur CD.</param>
    /// <param name="trackMetadata">Angaben zum Titel.</param>
    /// <returns>True, wenn Angaben vorliegen.</returns>
    public static bool TryGet(CdaFile track, out AudioCdMetadata disc, out CdTrackMetadata trackMetadata)
    {
        if (Entries.TryGetValue(track.DriveRoot, out var entry) && entry.Toc.Matches(track)
            && entry.Metadata.FindTrack(track.TrackNumber) is { } found)
        {
            disc = entry.Metadata;
            trackMetadata = found;
            return true;
        }

        disc = null!;
        trackMetadata = null!;
        return false;
    }
}
