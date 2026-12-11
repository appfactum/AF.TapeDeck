using System.Text.Json.Serialization;

namespace AF.TapeDeck.Core.Radio;

/// <summary>
/// Genre-Bereich der Senderskala. Die Skala des Tuners ordnet Sender nicht nach
/// Frequenz, sondern nach Genre; jeder Bereich hat einen festen Abschnitt.
/// </summary>
public enum RadioGenre
{
    /// <summary>Pop, Charts, Oldies, Schlager.</summary>
    Pop,

    /// <summary>Rock, Metal, Classic Rock.</summary>
    Rock,

    /// <summary>Nachrichten, Wort, Kultur, Sport.</summary>
    NewsTalk,

    /// <summary>Jazz, Blues, Soul, Funk.</summary>
    Jazz,

    /// <summary>Klassik, Oper.</summary>
    Classical,

    /// <summary>Elektronische Musik, Dance, Techno.</summary>
    Electronic,

    /// <summary>Alternative, Indie, Hip-Hop und alles Übrige.</summary>
    Alternative
}

/// <summary>
/// Ein Internetradio-Sender (aus radio-browser.info oder gespeichert).
/// </summary>
/// <param name="StationId">Kennung bei radio-browser.info (leer bei fremder Herkunft).</param>
/// <param name="Name">Name des Senders.</param>
/// <param name="StreamUrl">Adresse des Audiostroms (aufgelöst, keine Playlist-Datei).</param>
/// <param name="Tags">Schlagwörter, kommagetrennt (z. B. "pop,charts,80s").</param>
/// <param name="CountryCode">Ländercode nach ISO 3166 (z. B. "DE") oder leer.</param>
/// <param name="Codec">Format des Stroms (z. B. "MP3", "AAC") oder leer.</param>
/// <param name="Bitrate">Bitrate in kbit/s oder 0, wenn unbekannt.</param>
/// <example>
/// <code>
/// var station = new RadioStation("", "Beispielradio", "https://example.org/live.mp3", "pop", "DE", "MP3", 128);
/// RadioGenre genre = station.Genre;          // Pop
/// string details = station.FormatText;       // "MP3 128 KBIT/S"
/// </code>
/// </example>
public sealed record RadioStation(string StationId, string Name, string StreamUrl, string Tags, string CountryCode, string Codec, int Bitrate)
{
    /// <summary>
    /// Schlagwörter je Genre-Bereich, in Prüfreihenfolge (das erste passende
    /// Schlagwort entscheidet; spezielle Genres vor allgemeinen wie "pop").
    /// </summary>
    private static readonly (RadioGenre Genre, string[] Keywords)[] GenreKeywords =
    [
        (RadioGenre.Classical, ["classical", "klassik", "classic music", "opera", "oper", "baroque", "symphon", "orchestra"]),
        (RadioGenre.Jazz, ["jazz", "blues", "soul", "funk", "swing", "bossa", "lounge", "smooth"]),
        (RadioGenre.NewsTalk, ["news", "nachrichten", "talk", "wort", "info", "culture", "kultur", "sport", "public radio", "politics"]),
        (RadioGenre.Electronic, ["electronic", "techno", "house", "trance", "dance", "edm", "electro", "ambient", "chillout", "drum and bass", "dnb", "club"]),
        (RadioGenre.Rock, ["rock", "metal", "punk", "hard", "grunge"]),
        (RadioGenre.Alternative, ["alternative", "indie", "hip hop", "hiphop", "rap", "reggae", "world", "folk", "independent"]),
        (RadioGenre.Pop, ["pop", "charts", "hits", "top 40", "oldies", "80s", "90s", "schlager", "adult contemporary", "variety"])
    ];

    /// <summary>Genre-Bereich auf der Senderskala, ermittelt aus den Schlagwörtern.</summary>
    [JsonIgnore]
    public RadioGenre Genre => Classify(Tags);

    /// <summary>Format für das Display, z. B. "MP3 128 KBIT/S" (leer, wenn nichts bekannt ist).</summary>
    [JsonIgnore]
    public string FormatText =>
        string.Join(' ', new[] { Codec.ToUpperInvariant(), Bitrate > 0 ? $"{Bitrate} KBIT/S" : string.Empty }.Where(part => part.Length > 0));

    /// <summary>Bis zu drei Schlagwörter in Großbuchstaben, z. B. "POP · CHARTS · 80S".</summary>
    [JsonIgnore]
    public string GenreText =>
        string.Join(" · ", Tags.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                               .Take(3).Select(tag => tag.ToUpperInvariant()));

    /// <summary>
    /// Ordnet Schlagwörter einem Genre-Bereich zu (ohne Treffer: Alternative, der Bereich für „alles Übrige“).
    /// </summary>
    /// <param name="tags">Schlagwörter, kommagetrennt.</param>
    /// <returns>Genre-Bereich.</returns>
    public static RadioGenre Classify(string? tags)
    {
        if (string.IsNullOrWhiteSpace(tags))
        {
            return RadioGenre.Alternative;
        }

        string normalized = tags.ToLowerInvariant();
        foreach ((RadioGenre genre, string[] keywords) in GenreKeywords)
        {
            foreach (string keyword in keywords)
            {
                if (normalized.Contains(keyword, StringComparison.Ordinal))
                {
                    return genre;
                }
            }
        }

        return RadioGenre.Alternative;
    }
}
