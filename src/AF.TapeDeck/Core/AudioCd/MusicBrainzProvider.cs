using System.Text;
using System.Text.Json;

namespace AF.TapeDeck.Core.AudioCd;

/// <summary>
/// CD-Informationen aus der freien Musikdatenbank MusicBrainz
/// (musicbrainz.org). Gesucht wird mit der Disc-ID; ist sie unbekannt, findet
/// die unscharfe Suche über das Inhaltsverzeichnis Alben mit passender
/// Titelaufteilung. Höchstens eine Anfrage pro Sekunde (über <see cref="MusicBrainzWebService"/>).
/// </summary>
public sealed class MusicBrainzProvider : ICdInfoProvider
{
    /// <inheritdoc/>
    public string Name => "MusicBrainz";

    /// <inheritdoc/>
    public bool IsAvailable => true;

    /// <inheritdoc/>
    public async Task<AudioCdMetadata?> LookupAsync(AudioCdInfo cd, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(cd);
        if (cd.Toc is not { } toc)
        {
            return null;
        }

        string discId = toc.MusicBrainzDiscId;

        // cdstubs=no: nur gepflegte Alben; ohne Treffer greift die unscharfe TOC-Suche
        using JsonDocument? document = await MusicBrainzWebService.GetAsync(
            $"discid/{Uri.EscapeDataString(discId)}?toc={toc.QueryParameter}&cdstubs=no&inc=artist-credits+recordings&fmt=json",
            cancellationToken).ConfigureAwait(false);
        return document is null ? null : parse(document.RootElement, discId, toc.Offsets.Count);
    }

    /// <summary>
    /// Wertet die Antwort aus: Bevorzugt wird das Release, dessen Medium genau
    /// diese Disc-ID trägt (bei Mehrfach-CDs die richtige CD); sonst das
    /// erste Medium mit passender Titelanzahl.
    /// </summary>
    /// <param name="root">JSON-Wurzel der Antwort.</param>
    /// <param name="discId">Gesuchte Disc-ID.</param>
    /// <param name="trackCount">Anzahl der Audiotitel auf der CD.</param>
    /// <returns>Die Angaben oder <c>null</c>.</returns>
    private static AudioCdMetadata? parse(JsonElement root, string discId, int trackCount)
    {
        if (!root.TryGetProperty("releases", out JsonElement releases) || releases.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        JsonElement? bestRelease = null;
        JsonElement? bestMedium = null;

        foreach (JsonElement release in releases.EnumerateArray())
        {
            if (!release.TryGetProperty("media", out JsonElement media) || media.ValueKind != JsonValueKind.Array)
            {
                continue;
            }

            foreach (JsonElement medium in media.EnumerateArray())
            {
                if (hasDiscId(medium, discId))
                {
                    return toMetadata(release, medium);
                }

                if (bestMedium is null && countTracks(medium) == trackCount)
                {
                    bestRelease = release;
                    bestMedium = medium;
                }
            }
        }

        return bestRelease is { } fallbackRelease && bestMedium is { } fallbackMedium
            ? toMetadata(fallbackRelease, fallbackMedium)
            : null;
    }

    /// <summary>
    /// Baut die Angaben aus Release und Medium.
    /// </summary>
    private static AudioCdMetadata? toMetadata(JsonElement release, JsonElement medium)
    {
        string? album = getString(release, "title");
        if (string.IsNullOrWhiteSpace(album))
        {
            return null;
        }

        string? albumArtist = joinArtistCredit(release);
        string? date = getString(release, "date");
        string? year = date is { Length: >= 4 } ? date[..4] : null;

        var tracks = new List<CdTrackMetadata>();
        if (medium.TryGetProperty("tracks", out JsonElement trackArray) && trackArray.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement track in trackArray.EnumerateArray())
            {
                string? title = getString(track, "title");
                if (title is null || !track.TryGetProperty("position", out JsonElement position) || !position.TryGetInt32(out int number))
                {
                    continue;
                }

                // Interpret je Titel nur, wenn er vom Album-Interpreten abweicht (Sampler, Gastauftritte)
                string? trackArtist = joinArtistCredit(track);
                tracks.Add(new CdTrackMetadata(number, title, trackArtist == albumArtist ? null : trackArtist));
            }
        }

        return new AudioCdMetadata(albumArtist, album, year, tracks);
    }

    /// <summary>
    /// Prüft, ob ein Medium die Disc-ID trägt.
    /// </summary>
    private static bool hasDiscId(JsonElement medium, string discId)
    {
        if (!medium.TryGetProperty("discs", out JsonElement discs) || discs.ValueKind != JsonValueKind.Array)
        {
            return false;
        }

        foreach (JsonElement disc in discs.EnumerateArray())
        {
            if (getString(disc, "id") == discId)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Anzahl der Titel eines Mediums.
    /// </summary>
    private static int countTracks(JsonElement medium) =>
        medium.TryGetProperty("track-count", out JsonElement count) && count.TryGetInt32(out int value) ? value
        : medium.TryGetProperty("tracks", out JsonElement tracks) && tracks.ValueKind == JsonValueKind.Array ? tracks.GetArrayLength()
        : -1;

    /// <summary>
    /// Setzt den Interpreten aus "artist-credit" zusammen (Name + Verbindungstext,
    /// z. B. "Artist A feat. Artist B").
    /// </summary>
    private static string? joinArtistCredit(JsonElement element)
    {
        if (!element.TryGetProperty("artist-credit", out JsonElement credits) || credits.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        var text = new StringBuilder();
        foreach (JsonElement credit in credits.EnumerateArray())
        {
            text.Append(getString(credit, "name")).Append(getString(credit, "joinphrase"));
        }

        return text.Length == 0 ? null : text.ToString().Trim();
    }

    /// <summary>
    /// Liest eine Zeichenketten-Eigenschaft oder <c>null</c>.
    /// </summary>
    private static string? getString(JsonElement element, string name) =>
        element.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}
