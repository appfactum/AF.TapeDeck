using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace AF.TapeDeck.Core.AudioCd;

/// <summary>
/// Inhaltsverzeichnis (TOC) einer Audio-CD: erste und letzte Titelnummer,
/// Beginn der Auslaufrille (Lead-out) und Beginn jedes Titels – jeweils in
/// Sektoren inklusive der 150 Sektoren (2 s) Vorlauf. Daraus berechnet sich
/// die MusicBrainz-Disc-ID, über die sich Interpret, Album und Titelnamen
/// im Internet nachschlagen lassen.
/// </summary>
/// <param name="FirstTrack">Erste Titelnummer.</param>
/// <param name="LastTrack">Letzte Titelnummer.</param>
/// <param name="LeadOut">Beginn der Auslaufrille in Sektoren.</param>
/// <param name="Offsets">Beginn der Titel in Sektoren (Titel <paramref name="FirstTrack"/> zuerst).</param>
public sealed record DiscToc(int FirstTrack, int LastTrack, int LeadOut, IReadOnlyList<int> Offsets)
{
    /// <summary>Vorlauf vor dem ersten Titel (Red Book: 2 s × 75 Sektoren).</summary>
    private const int PregapSectors = 150;

    /// <summary>
    /// MusicBrainz-Disc-ID (28 Zeichen, z. B. "I5l9cCSFccLKFEKS.7wqSZAorPU-"):
    /// SHA-1 über TOC-Werte in Hex-Schreibweise, Base64 mit URL-tauglichen Zeichen.
    /// </summary>
    public string MusicBrainzDiscId { get; } = computeDiscId(FirstTrack, LastTrack, LeadOut, Offsets);

    /// <summary>TOC als Abfrageparameter, z. B. "1+12+267257+150+22767+…" (für die unscharfe Suche).</summary>
    public string QueryParameter =>
        string.Join('+', new[] { FirstTrack, LastTrack, LeadOut }.Concat(Offsets).Select(static value => value.ToString(CultureInfo.InvariantCulture)));

    /// <summary>
    /// Ermittelt das TOC aus den *.cda-Dateien einer eingelegten CD.
    /// </summary>
    /// <param name="trackPaths">Pfade der *.cda-Dateien.</param>
    /// <returns>Das Inhaltsverzeichnis.</returns>
    /// <exception cref="InvalidDataException">Keine oder ungültige Titel.</exception>
    /// <example><c>DiscToc toc = DiscToc.FromCdaFiles(cd.TrackPaths); string id = toc.MusicBrainzDiscId;</c></example>
    public static DiscToc FromCdaFiles(IReadOnlyList<string> trackPaths)
    {
        if (trackPaths.Count == 0)
        {
            throw new InvalidDataException("The disc has no audio tracks.");
        }

        var tracks = new CdaFile[trackPaths.Count];
        for (int index = 0; index < tracks.Length; index++)
        {
            tracks[index] = CdaFile.Read(trackPaths[index]);
        }

        Array.Sort(tracks, static (left, right) => left.TrackNumber.CompareTo(right.TrackNumber));
        CdaFile last = tracks[^1];

        var offsets = new int[tracks.Length];
        for (int index = 0; index < tracks.Length; index++)
        {
            offsets[index] = (int)tracks[index].StartSector + PregapSectors;
        }

        return new DiscToc(tracks[0].TrackNumber, last.TrackNumber, (int)(last.StartSector + last.SectorCount) + PregapSectors, offsets);
    }

    /// <summary>
    /// Prüft, ob ein Titel zu dieser CD gehört (gleiche Startposition).
    /// </summary>
    /// <param name="track">Titel aus einer *.cda-Datei.</param>
    /// <returns>True, wenn der Titel an dieser Stelle der CD beginnt.</returns>
    public bool Matches(CdaFile track)
    {
        int index = track.TrackNumber - FirstTrack;
        return index >= 0 && index < Offsets.Count && Offsets[index] == track.StartSector + PregapSectors;
    }

    /// <summary>
    /// Berechnet die Disc-ID nach dem MusicBrainz-Verfahren.
    /// </summary>
    private static string computeDiscId(int firstTrack, int lastTrack, int leadOut, IReadOnlyList<int> offsets)
    {
        // "FF" "LL" und 100 Werte à 8 Hexziffern: [0] = Lead-out, [1..99] = Titelanfänge (fehlende = 0)
        var text = new StringBuilder(4 + 100 * 8);
        text.Append(firstTrack.ToString("X2", CultureInfo.InvariantCulture));
        text.Append(lastTrack.ToString("X2", CultureInfo.InvariantCulture));
        text.Append(leadOut.ToString("X8", CultureInfo.InvariantCulture));
        for (int index = 0; index < 99; index++)
        {
            int value = index < offsets.Count ? offsets[index] : 0;
            text.Append(value.ToString("X8", CultureInfo.InvariantCulture));
        }

        byte[] hash = SHA1.HashData(Encoding.ASCII.GetBytes(text.ToString()));
        return Convert.ToBase64String(hash).Replace('+', '.').Replace('/', '_').Replace('=', '-');
    }
}
