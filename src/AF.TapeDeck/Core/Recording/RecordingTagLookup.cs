using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using AF.TapeDeck.Core.AudioCd;

namespace AF.TapeDeck.Core.Recording;

/// <summary>
/// Sucht zu Interpret und Titel eines Mitschnitts die passenden Tags in der
/// freien Musikdatenbank MusicBrainz (dieselbe Quelle wie bei Audio-CDs) und
/// das Cover im Cover Art Archive.
/// <list type="bullet">
/// <item>Gesucht wird nach Titel und Interpret; Zusätze wie "(feat. …)" oder
/// "- Remastered 2011" bleiben bei der Suche außen vor.</item>
/// <item>Treffer müssen sicher sein (Trefferwert ab 85) und – falls bekannt – in
/// der Länge auf 15 Sekunden passen.</item>
/// <item>Bevorzugt wird die Erstveröffentlichung als offizielles Album
/// (keine Sampler, Live- oder Soundtrack-Alben) – so stimmen Album, Jahr und
/// Titelnummer mit dem Original überein.</item>
/// </list>
/// Fehler (offline, Dienst nicht erreichbar) ergeben einfach keine Tags.
/// </summary>
/// <example>
/// <code>
/// TrackTags? tags = await RecordingTagLookup.LookupAsync("a-ha", "Take On Me", TimeSpan.FromSeconds(225), CancellationToken.None);
/// // tags.Album == "Hunting High and Low", tags.Year == 1985, tags.Cover = JPEG-Daten
/// </code>
/// </example>
public static partial class RecordingTagLookup
{
    /// <summary>Mindest-Trefferwert der MusicBrainz-Suche (0–100).</summary>
    private const int MinimumScore = 85;

    /// <summary>Erlaubte Abweichung der Länge.</summary>
    private static readonly TimeSpan LengthTolerance = TimeSpan.FromSeconds(15);

    /// <summary>Höchstgröße eines Covers (Schutz vor unerwartet großen Antworten).</summary>
    private const int MaximumCoverBytes = 4 * 1024 * 1024;

    /// <summary>Basisadresse des Cover Art Archive.</summary>
    private const string CoverArtUrl = "https://coverartarchive.org/";

    /// <summary>
    /// Sucht Tags und Cover.
    /// </summary>
    /// <param name="artist">Interpret.</param>
    /// <param name="title">Titel.</param>
    /// <param name="duration">Länge der Aufnahme (zum Abgleich; <c>null</c> = unbekannt, kein Abgleich).</param>
    /// <param name="cancellationToken">Abbruch.</param>
    /// <param name="preferredAlbum">Bekanntes Album (z. B. aus den Tags der Datei): Veröffentlichungen mit diesem Namen haben Vorrang.</param>
    /// <returns>Gefundene Tags oder <c>null</c>.</returns>
    public static async Task<TrackTags?> LookupAsync(string artist, string title, TimeSpan? duration, CancellationToken cancellationToken,
        string? preferredAlbum = null)
    {
        if (string.IsNullOrWhiteSpace(artist) || string.IsNullOrWhiteSpace(title))
        {
            return null;
        }

        try
        {
            string query = $"recording:\"{escapeQuery(SimplifyTitle(title))}\" AND artist:\"{escapeQuery(artist.Trim())}\"";
            using JsonDocument? document = await MusicBrainzWebService.GetAsync(
                $"recording?query={Uri.EscapeDataString(query)}&limit=15&fmt=json", cancellationToken).ConfigureAwait(false);
            if (document is null || ChooseRelease(document.RootElement, duration, preferredAlbum) is not { } match)
            {
                return null;
            }

            (byte[]? cover, string? mimeType) = await downloadCoverAsync(match.ReleaseId, match.ReleaseGroupId, cancellationToken).ConfigureAwait(false);
            return match.Tags with { Cover = cover, CoverMimeType = mimeType };
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or IOException)
        {
            // Offline oder Dienst gestört: ohne zusätzliche Tags weiter
            return null;
        }
    }

    /// <summary>
    /// Entfernt Zusätze, die die Suche verfälschen: "(feat. …)", "[Remastered]",
    /// "- Remastered 2011", "- Radio Edit", "- Live" usw.
    /// </summary>
    /// <param name="title">Titel, wie ihn die Anwendung anzeigt.</param>
    /// <returns>Titel für die Suche.</returns>
    /// <example><c>SimplifyTitle("Here Comes the Sun - Remastered 2009")</c> liefert "Here Comes the Sun".</example>
    public static string SimplifyTitle(string title)
    {
        string simplified = titleAnnotations().Replace(title, string.Empty);
        simplified = titleSuffix().Replace(simplified, string.Empty).Trim();
        return simplified.Length > 0 ? simplified : title.Trim();
    }

    /// <summary>
    /// Wählt aus einer Suchantwort die beste Aufnahme und deren beste Veröffentlichung.
    /// </summary>
    /// <param name="root">JSON-Antwort der Suche (recording?query=…).</param>
    /// <param name="duration">Länge der Aufnahme (<c>null</c> = kein Abgleich).</param>
    /// <param name="preferredAlbum">Bekanntes Album, das Vorrang hat (optional).</param>
    /// <returns>Treffer oder <c>null</c>.</returns>
    public static ReleaseMatch? ChooseRelease(JsonElement root, TimeSpan? duration, string? preferredAlbum = null)
    {
        if (!root.TryGetProperty("recordings", out JsonElement recordings) || recordings.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        ReleaseMatch? best = null;
        int bestRank = int.MaxValue;
        foreach (JsonElement recording in recordings.EnumerateArray())
        {
            int score = recording.TryGetProperty("score", out JsonElement scoreElement) && scoreElement.TryGetInt32(out int value) ? value : 0;
            if (score < MinimumScore || !recording.TryGetProperty("releases", out JsonElement releases))
            {
                continue;
            }

            // Länge prüfen, sofern MusicBrainz sie kennt
            int lengthPenalty = 0;
            if (duration is { } expectedLength && recording.TryGetProperty("length", out JsonElement lengthElement)
                && lengthElement.TryGetInt64(out long lengthMilliseconds))
            {
                TimeSpan difference = (TimeSpan.FromMilliseconds(lengthMilliseconds) - expectedLength).Duration();
                if (difference > LengthTolerance)
                {
                    continue;
                }

                lengthPenalty = (int)difference.TotalSeconds;
            }

            foreach (JsonElement release in releases.EnumerateArray())
            {
                // Rangfolge: offizielles Album ohne Zusatztyp, frühes Datum, hoher Trefferwert, passende Länge
                (int releaseRank, string? date) = rankRelease(release);
                int albumPenalty = preferredAlbum is null || isSameAlbum(getString(release, "title"), preferredAlbum) ? 0 : 1;
                int rank = albumPenalty * 10_000_000 + releaseRank * 100_000 + dateRank(date) * 10 + (100 - score) * 50 + lengthPenalty;
                if (rank < bestRank && toMatch(release, date) is { } match)
                {
                    bestRank = rank;
                    best = match;
                }
            }
        }

        return best;
    }

    /// <summary>
    /// Vergleicht Albumnamen ohne Groß-/Kleinschreibung, Satzzeichen und Zusätze
    /// wie "(Remastered)" oder "[Deluxe Edition]".
    /// </summary>
    /// <param name="releaseTitle">Name der Veröffentlichung.</param>
    /// <param name="album">Gesuchtes Album.</param>
    /// <returns>True bei gleichem Album.</returns>
    private static bool isSameAlbum(string? releaseTitle, string album) =>
        releaseTitle is not null && normalizeAlbum(releaseTitle) == normalizeAlbum(album);

    /// <summary>
    /// Vereinfacht einen Albumnamen für den Vergleich.
    /// </summary>
    /// <param name="album">Albumname.</param>
    /// <returns>Nur Buchstaben und Ziffern in Kleinschrift, ohne Klammerzusätze.</returns>
    private static string normalizeAlbum(string album)
    {
        string withoutAnnotations = albumAnnotations().Replace(album, string.Empty);
        var builder = new StringBuilder(withoutAnnotations.Length);
        foreach (char character in withoutAnnotations)
        {
            if (char.IsLetterOrDigit(character))
            {
                builder.Append(char.ToLowerInvariant(character));
            }
        }

        return builder.ToString();
    }

    /// <summary>
    /// Bewertet eine Veröffentlichung (kleiner = besser).
    /// </summary>
    /// <param name="release">Veröffentlichung.</param>
    /// <returns>Rang und Datum.</returns>
    private static (int Rank, string? Date) rankRelease(JsonElement release)
    {
        int rank = 0;
        if (getString(release, "status") is not "Official")
        {
            rank += 4;
        }

        if (release.TryGetProperty("release-group", out JsonElement group))
        {
            string? primaryType = getString(group, "primary-type");
            rank += primaryType switch
            {
                "Album" => 0,
                "EP" or "Single" => 1,
                _ => 2
            };

            if (group.TryGetProperty("secondary-types", out JsonElement secondaryTypes)
                && secondaryTypes.ValueKind == JsonValueKind.Array && secondaryTypes.GetArrayLength() > 0)
            {
                // Sampler, Live, Soundtrack …
                rank += 3;
            }
        }
        else
        {
            rank += 2;
        }

        return (rank, getString(release, "date"));
    }

    /// <summary>
    /// Rang eines Datums: frühere Veröffentlichungen zuerst, ohne Datum zuletzt.
    /// </summary>
    /// <param name="date">Datum "JJJJ", "JJJJ-MM" oder "JJJJ-MM-TT".</param>
    /// <returns>Rang (Jahr; 9999 ohne Datum).</returns>
    private static int dateRank(string? date) =>
        date is { Length: >= 4 } && int.TryParse(date.AsSpan(0, 4), NumberStyles.None, CultureInfo.InvariantCulture, out int year) ? year : 9999;

    /// <summary>
    /// Liest Album, Albuminterpret, Jahr, Titelnummer und Titelanzahl einer Veröffentlichung.
    /// </summary>
    /// <param name="release">Veröffentlichung aus der Suchantwort.</param>
    /// <param name="date">Datum.</param>
    /// <returns>Treffer oder <c>null</c> ohne Albumtitel.</returns>
    private static ReleaseMatch? toMatch(JsonElement release, string? date)
    {
        string? album = getString(release, "title");
        string? releaseId = getString(release, "id");
        if (album is null || releaseId is null)
        {
            return null;
        }

        uint? trackNumber = null;
        uint? trackCount = null;
        if (release.TryGetProperty("media", out JsonElement media) && media.ValueKind == JsonValueKind.Array && media.GetArrayLength() > 0)
        {
            JsonElement medium = media[0];
            if (medium.TryGetProperty("track-count", out JsonElement countElement) && countElement.TryGetUInt32(out uint count))
            {
                trackCount = count;
            }

            if (medium.TryGetProperty("track", out JsonElement tracks) && tracks.ValueKind == JsonValueKind.Array && tracks.GetArrayLength() > 0
                && uint.TryParse(getString(tracks[0], "number"), NumberStyles.None, CultureInfo.InvariantCulture, out uint number))
            {
                trackNumber = number;
            }
        }

        string? albumArtist = release.TryGetProperty("artist-credit", out JsonElement credit) ? joinArtistCredit(credit) : null;
        uint? year = dateRank(date) is var rank and < 9999 ? (uint)rank : null;
        string? groupId = release.TryGetProperty("release-group", out JsonElement group) ? getString(group, "id") : null;

        var tags = new TrackTags { Album = album, AlbumArtist = albumArtist, Year = year, TrackNumber = trackNumber, TrackCount = trackCount };
        return new ReleaseMatch(releaseId, groupId, tags);
    }

    /// <summary>
    /// Lädt das Frontcover (500 Pixel) der Veröffentlichung, ersatzweise der Release-Gruppe.
    /// </summary>
    /// <param name="releaseId">MBID der Veröffentlichung.</param>
    /// <param name="releaseGroupId">MBID der Release-Gruppe (optional).</param>
    /// <param name="cancellationToken">Abbruch.</param>
    /// <returns>Bilddaten und MIME-Typ, oder zweimal <c>null</c>.</returns>
    private static async Task<(byte[]? Cover, string? MimeType)> downloadCoverAsync(string releaseId, string? releaseGroupId,
        CancellationToken cancellationToken)
    {
        string[] candidates = releaseGroupId is null
            ? [$"{CoverArtUrl}release/{releaseId}/front-500"]
            : [$"{CoverArtUrl}release/{releaseId}/front-500", $"{CoverArtUrl}release-group/{releaseGroupId}/front-500"];

        foreach (string url in candidates)
        {
            using HttpResponseMessage response = await CdInfoHttp.Client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
                .ConfigureAwait(false);
            if (response.StatusCode == HttpStatusCode.NotFound || !response.IsSuccessStatusCode)
            {
                continue;
            }

            if (response.Content.Headers.ContentLength is > MaximumCoverBytes)
            {
                continue;
            }

            byte[] image = await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
            if (image.Length is > 0 and <= MaximumCoverBytes && TrackTags.DetectImageMimeType(image) is { } mimeType)
            {
                return (image, mimeType);
            }
        }

        return (null, null);
    }

    /// <summary>
    /// Setzt die Künstlerangabe zusammen ("A feat. B").
    /// </summary>
    /// <param name="credit">Array "artist-credit".</param>
    /// <returns>Name oder <c>null</c>.</returns>
    private static string? joinArtistCredit(JsonElement credit)
    {
        if (credit.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        var builder = new StringBuilder();
        foreach (JsonElement part in credit.EnumerateArray())
        {
            builder.Append(getString(part, "name")).Append(getString(part, "joinphrase"));
        }

        return builder.Length > 0 ? builder.ToString() : null;
    }

    /// <summary>
    /// Liest eine Zeichenketten-Eigenschaft.
    /// </summary>
    /// <param name="element">JSON-Objekt.</param>
    /// <param name="name">Name der Eigenschaft.</param>
    /// <returns>Wert oder <c>null</c>.</returns>
    private static string? getString(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    /// <summary>
    /// Maskiert Anführungszeichen und Backslashes für eine Phrase der Lucene-Suche.
    /// </summary>
    /// <param name="text">Suchtext.</param>
    /// <returns>Maskierter Text.</returns>
    private static string escapeQuery(string text) => text.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal);

    /// <summary>Klammerzusätze wie "(feat. X)", "[Remastered 2011]", "(Radio Edit)".</summary>
    [GeneratedRegex(@"\s*[\(\[][^\)\]]*\b(?:feat\.?|ft\.|featuring|with|remaster(?:ed)?|edit|version|mix|mono|stereo|live|bonus|deluxe)\b[^\)\]]*[\)\]]",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex titleAnnotations();

    /// <summary>Klammerzusätze von Alben wie "(Remastered)", "[Deluxe Edition]".</summary>
    [GeneratedRegex(@"\s*[\(\[][^\)\]]*[\)\]]", RegexOptions.CultureInvariant)]
    private static partial Regex albumAnnotations();

    /// <summary>Zusatz nach Bindestrich wie "- Remastered 2011", "- Radio Edit", "- Live at …".</summary>
    [GeneratedRegex(@"\s+-\s+(?:\d{4}\s+)?(?:remaster(?:ed)?|radio edit|single version|album version|edit|live|mono|stereo|bonus track)\b.*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex titleSuffix();
}

/// <summary>
/// Ergebnis der Suche: Veröffentlichung und daraus gelesene Tags.
/// </summary>
/// <param name="ReleaseId">MBID der Veröffentlichung (für das Cover).</param>
/// <param name="ReleaseGroupId">MBID der Release-Gruppe (Ersatz-Cover).</param>
/// <param name="Tags">Album, Jahr, Titelnummer …</param>
public sealed record ReleaseMatch(string ReleaseId, string? ReleaseGroupId, TrackTags Tags);
