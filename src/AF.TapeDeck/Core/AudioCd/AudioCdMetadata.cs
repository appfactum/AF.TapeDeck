namespace AF.TapeDeck.Core.AudioCd;

/// <summary>
/// Angaben zu einem Titel der CD.
/// </summary>
/// <param name="Number">Titelnummer auf der CD.</param>
/// <param name="Title">Titelname.</param>
/// <param name="Artist">Interpret des Titels, falls abweichend vom Album (z. B. Sampler), sonst <c>null</c>.</param>
public sealed record CdTrackMetadata(int Number, string Title, string? Artist);

/// <summary>
/// Angaben zu einer Audio-CD: Interpret, Albumtitel, Jahr und Titelnamen –
/// aus dem CD-Text, aus dem Internet (MusicBrainz, GnuDB) oder von Hand eingegeben.
/// </summary>
/// <param name="Artist">Interpret des Albums (bei Samplern z. B. "Various Artists").</param>
/// <param name="Album">Albumtitel.</param>
/// <param name="Year">Erscheinungsjahr oder <c>null</c>.</param>
/// <param name="Tracks">Titel der CD.</param>
/// <param name="Source">Herkunft der Angaben, z. B. "CD-Text", "MusicBrainz", "GnuDB" oder "Manual".</param>
public sealed record AudioCdMetadata(string? Artist, string Album, string? Year, IReadOnlyList<CdTrackMetadata> Tracks, string? Source = null)
{
    /// <summary>Herkunft: von Hand eingegeben (hat immer Vorrang).</summary>
    public const string ManualSource = "Manual";

    /// <summary>True, wenn die Angaben von Hand eingegeben wurden.</summary>
    public bool IsManual => Source == ManualSource;

    /// <summary>True, wenn Titelnamen vorliegen (sonst nur Album/Interpret).</summary>
    public bool HasTrackTitles => Tracks.Count > 0;

    /// <summary>Anzeigename für Regal und Kassettenetikett, z. B. "Interpret – Album".</summary>
    public string DisplayName => string.IsNullOrWhiteSpace(Artist) ? Album : $"{Artist} – {Album}";

    /// <summary>
    /// Sucht die Angaben zu einem Titel.
    /// </summary>
    /// <param name="number">Titelnummer auf der CD.</param>
    /// <returns>Angaben oder <c>null</c>.</returns>
    public CdTrackMetadata? FindTrack(int number)
    {
        foreach (CdTrackMetadata track in Tracks)
        {
            if (track.Number == number)
            {
                return track;
            }
        }

        return null;
    }
}
