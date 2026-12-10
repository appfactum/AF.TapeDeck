namespace AF.TapeDeck.Core.AudioCd;

/// <summary>
/// Eine eingelegte Audio-CD.
/// </summary>
/// <param name="DriveRoot">Stammverzeichnis des Laufwerks, z. B. "D:\".</param>
/// <param name="Name">Anzeigename, z. B. "Audio CD (D:)".</param>
/// <param name="TrackPaths">Pfade der Titel ("D:\Track01.cda" …) in CD-Reihenfolge.</param>
/// <param name="Toc">Inhaltsverzeichnis (für Disc-ID und Internet-Suche) oder <c>null</c>, wenn es nicht lesbar war.</param>
/// <param name="Metadata">Interpret, Album und Titel aus dem Internet oder <c>null</c>.</param>
public sealed record AudioCdInfo(string DriveRoot, string Name, IReadOnlyList<string> TrackPaths, DiscToc? Toc, AudioCdMetadata? Metadata = null)
{
    /// <summary>
    /// Prüft, ob es sich um dieselbe eingelegte CD handelt (gleiches Laufwerk
    /// und gleiche Disc-ID bzw. Titelzahl) – unabhängig von den Internet-Angaben.
    /// </summary>
    /// <param name="other">Vergleichs-CD.</param>
    /// <returns>True bei derselben CD.</returns>
    public bool IsSameDisc(AudioCdInfo other) =>
        string.Equals(DriveRoot, other.DriveRoot, StringComparison.OrdinalIgnoreCase)
        && (Toc is not null && other.Toc is not null
            ? Toc.MusicBrainzDiscId == other.Toc.MusicBrainzDiscId
            : TrackPaths.Count == other.TrackPaths.Count);

    /// <summary>
    /// Prüft, ob ein Pfad auf dieser CD liegt.
    /// </summary>
    /// <param name="path">Zu prüfender Pfad.</param>
    /// <returns>True, wenn der Pfad im Laufwerk der CD liegt.</returns>
    public bool Contains(string path) => path.StartsWith(DriveRoot, StringComparison.OrdinalIgnoreCase);
}

/// <summary>
/// Sucht eingelegte Audio-CDs in allen CD/DVD/Blu-ray-Laufwerken. Eine
/// Audio-CD erkennt Windows am Dateisystem CDFS mit den Titeldateien
/// "TrackNN.cda"; Daten- und Video-Discs haben keine und werden übergangen.
/// </summary>
public static class AudioCdDrives
{
    /// <summary>Bezeichnung einer CD ohne eigenen Namen.</summary>
    private const string DefaultLabel = "Audio CD";

    /// <summary>
    /// Ermittelt alle eingelegten Audio-CDs. Kann einige Sekunden blockieren,
    /// solange ein Laufwerk anläuft – daher im Hintergrund aufrufen.
    /// </summary>
    /// <returns>Die gefundenen Audio-CDs (nach Laufwerksbuchstaben sortiert).</returns>
    /// <example><c>IReadOnlyList&lt;AudioCdInfo&gt; cds = await Task.Run(AudioCdDrives.Scan);</c></example>
    public static IReadOnlyList<AudioCdInfo> Scan()
    {
        var result = new List<AudioCdInfo>();
        foreach (DriveInfo drive in DriveInfo.GetDrives())
        {
            if (drive.DriveType != DriveType.CDRom)
            {
                continue;
            }

            try
            {
                if (!drive.IsReady)
                {
                    continue;
                }

                string root = drive.RootDirectory.FullName;
                string[] tracks = Directory.GetFiles(root, "*.cda");
                if (tracks.Length == 0)
                {
                    continue;
                }

                // "Track01.cda" … "Track99.cda": zweistellig, daher genügt die Namenssortierung
                Array.Sort(tracks, StringComparer.OrdinalIgnoreCase);
                string label = string.IsNullOrWhiteSpace(drive.VolumeLabel) ? DefaultLabel : drive.VolumeLabel.Trim();
                result.Add(new AudioCdInfo(root, $"{label} ({root.TrimEnd('\\')})", tracks, tryReadToc(tracks)));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Laufwerk wurde während der Prüfung geöffnet oder ist nicht lesbar
            }
        }

        return result;
    }

    /// <summary>
    /// Liest das Inhaltsverzeichnis aus den *.cda-Dateien.
    /// </summary>
    /// <param name="tracks">Titeldateien.</param>
    /// <returns>Das TOC oder <c>null</c> bei Lesefehlern.</returns>
    private static DiscToc? tryReadToc(IReadOnlyList<string> tracks)
    {
        try
        {
            return DiscToc.FromCdaFiles(tracks);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            return null;
        }
    }
}
