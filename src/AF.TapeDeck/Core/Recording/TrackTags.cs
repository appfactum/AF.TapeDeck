namespace AF.TapeDeck.Core.Recording;

/// <summary>
/// Zusätzliche Tags eines aufgenommenen Titels: Album, Jahr, Titelnummer
/// und Cover. Quellen sind die Medienschnittstelle von Windows (was die
/// Anwendung selbst meldet, z. B. Album und Cover bei Spotify) und die
/// Musikdatenbank MusicBrainz mit dem Cover Art Archive.
/// </summary>
/// <example>
/// <code>
/// TrackTags tags = fromMediaSession.FillFrom(fromMusicBrainz);   // Lücken auffüllen
/// Console.WriteLine(tags.Summary);                              // "Hunting High and Low · 1985 · cover"
/// </code>
/// </example>
public sealed record TrackTags
{
    /// <summary>Album.</summary>
    public string? Album { get; init; }

    /// <summary>Interpret des Albums (z. B. "Various Artists" bei Samplern).</summary>
    public string? AlbumArtist { get; init; }

    /// <summary>Erscheinungsjahr.</summary>
    public uint? Year { get; init; }

    /// <summary>Nummer des Titels auf dem Album.</summary>
    public uint? TrackNumber { get; init; }

    /// <summary>Anzahl der Titel des Albums.</summary>
    public uint? TrackCount { get; init; }

    /// <summary>Genre.</summary>
    public string? Genre { get; init; }

    /// <summary>Cover (Bilddaten, JPEG oder PNG).</summary>
    public byte[]? Cover { get; init; }

    /// <summary>MIME-Typ des Covers, z. B. "image/jpeg".</summary>
    public string? CoverMimeType { get; init; }

    /// <summary>True, wenn keine Angabe vorhanden ist.</summary>
    public bool IsEmpty => Album is null && AlbumArtist is null && Year is null && TrackNumber is null && Genre is null && Cover is null;

    /// <summary>Kurzfassung für die Statuszeile, z. B. "Album · 1985 · cover".</summary>
    public string Summary
    {
        get
        {
            var parts = new List<string>(3);
            if (Album is not null)
            {
                parts.Add(Album);
            }

            if (Year is { } year)
            {
                parts.Add(year.ToString(System.Globalization.CultureInfo.InvariantCulture));
            }

            if (Cover is not null)
            {
                parts.Add("cover");
            }

            return string.Join(" · ", parts);
        }
    }

    /// <summary>
    /// Ergänzt fehlende Angaben aus einer zweiten Quelle (vorhandene bleiben).
    /// </summary>
    /// <param name="other">Weitere Quelle oder <c>null</c>.</param>
    /// <returns>Die zusammengeführten Tags.</returns>
    public TrackTags FillFrom(TrackTags? other)
    {
        if (other is null)
        {
            return this;
        }

        bool hasCover = Cover is not null;
        return this with
        {
            Album = Album ?? other.Album,
            AlbumArtist = AlbumArtist ?? other.AlbumArtist,
            Year = Year ?? other.Year,
            TrackNumber = TrackNumber ?? other.TrackNumber,
            TrackCount = TrackCount ?? other.TrackCount,
            Genre = Genre ?? other.Genre,
            Cover = hasCover ? Cover : other.Cover,
            CoverMimeType = hasCover ? CoverMimeType : other.CoverMimeType
        };
    }

    /// <summary>
    /// Ermittelt den MIME-Typ von Bilddaten anhand der Signatur.
    /// </summary>
    /// <param name="image">Bilddaten.</param>
    /// <returns>"image/png", "image/jpeg" oder <c>null</c> bei unbekanntem Format.</returns>
    public static string? DetectImageMimeType(ReadOnlySpan<byte> image) => image switch
    {
        [0x89, 0x50, 0x4E, 0x47, ..] => "image/png",
        [0xFF, 0xD8, 0xFF, ..] => "image/jpeg",
        _ => null
    };
}
