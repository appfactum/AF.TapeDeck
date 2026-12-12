using System.Globalization;
using System.Text.RegularExpressions;

namespace AF.TapeDeck.Core.Radio;

/// <summary>
/// Erkennt Werbung und Senderkennungen an den Titelangaben eines Internetradios –
/// so gut es die Angaben erlauben (am Ton selbst ist Werbung nicht zuverlässig
/// erkennbar). Als Werbung gilt ein Abschnitt, wenn
/// <list type="bullet">
/// <item>der Sender ihn in seinen Metadaten als Werbung kennzeichnet (z. B.
/// <c>adw_ad='true'</c> von Werbe-Servern; siehe <see cref="IcyMetadata.AdvertisementTitle"/>),</item>
/// <item>der Titel Werbung ankündigt („Werbung“, „Advertisement“, „Commercial break“, „Publicité“ …)
/// oder nur aus einem Kurzwort wie „Promo“, „Jingle“ oder „Spot“ besteht. Hat der Titel die
/// Form „Interpret – Titel“, muss eine Seite ganz aus einem solchen Wort bestehen – sonst
/// bliebe z. B. der Song „Advertising Space“ nicht erhalten,</item>
/// <item>der Titel nur der Sendername ist bzw. eine Seite von „Interpret – Titel“ den
/// Sendernamen enthält (Senderkennung, Werbeblock, Moderation).</item>
/// </list>
/// Musiktitel, deren Interpret zufällig ein Teil des Sendernamens ist (z. B. „Queen“
/// bei „Queen FM“), gelten nicht als Werbung.
/// </summary>
/// <example>
/// <code>
/// bool isAd = RadioAdDetector.IsAdvertisement("Werbung", "Radio Hamburg");          // true
/// bool isSong = RadioAdDetector.IsAdvertisement("a-ha - Take On Me", "Radio Hamburg"); // false
/// </code>
/// </example>
public static partial class RadioAdDetector
{
    /// <summary>Kürzeste Länge eines Sendernamens, der als Senderkennung verglichen wird.</summary>
    private const int MinimumStationNameLength = 3;

    /// <summary>Titel, die als Ganzes eine Werbe- oder Sendereinblendung bezeichnen.</summary>
    private static readonly HashSet<string> ExactAdvertisementTitles = new(StringComparer.Ordinal)
    {
        "ad", "ads", "advert", "adverts", "commercial", "promo", "promotion", "jingle", "spot", "spots",
        "station id", "stationid", "sponsor", "sponsoring", "trailer", "werbespot", "werbespots"
    };

    /// <summary>Trennzeichen zwischen Interpret und Titel.</summary>
    private static readonly string[] ArtistSeparators = [" - ", " – ", " — ", " | ", " ~ "];

    /// <summary>
    /// Prüft, ob der Titel eines Senders Werbung bzw. eine Senderkennung ist.
    /// </summary>
    /// <param name="streamTitle">Titel vom Sender (ICY) oder <c>null</c>.</param>
    /// <param name="stationName">Name des Senders (leer = unbekannt).</param>
    /// <returns>True, wenn der Abschnitt nicht aufgenommen werden soll.</returns>
    public static bool IsAdvertisement(string? streamTitle, string? stationName)
    {
        if (string.IsNullOrWhiteSpace(streamTitle))
        {
            return false;
        }

        if (string.Equals(streamTitle.Trim(), IcyMetadata.AdvertisementTitle, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        string[] parts = streamTitle.Split(ArtistSeparators, 2, StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 2)
        {
            // Freier Text (kein "Interpret – Titel"): ein Werbewort irgendwo genügt
            string title = normalize(streamTitle);
            if (ExactAdvertisementTitles.Contains(title) || advertisementPhrase().IsMatch(title))
            {
                return true;
            }
        }
        else
        {
            // "Interpret – Titel": nur, wenn eine Seite ganz aus einem Werbewort besteht
            foreach (string part in parts)
            {
                string side = normalize(part);
                if (ExactAdvertisementTitles.Contains(side)
                    || advertisementPhrase().Match(side) is { Success: true } match && match.Length == side.Length)
                {
                    return true;
                }
            }
        }

        return isStationIdentification(streamTitle, stationName);
    }

    /// <summary>
    /// Senderkennung: Der Titel ist der Sendername, oder eine Seite von
    /// „Interpret – Titel“ enthält den vollständigen Sendernamen (z. B. „1LIVE – Mehr Musik“).
    /// </summary>
    /// <param name="streamTitle">Titel vom Sender.</param>
    /// <param name="stationName">Name des Senders.</param>
    /// <returns>True bei einer Senderkennung.</returns>
    private static bool isStationIdentification(string streamTitle, string? stationName)
    {
        if (string.IsNullOrWhiteSpace(stationName))
        {
            return false;
        }

        string station = normalize(stationName);
        if (station.Length < MinimumStationNameLength)
        {
            return false;
        }

        if (normalize(streamTitle) == station)
        {
            return true;
        }

        foreach (string part in streamTitle.Split(ArtistSeparators, 2, StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            // Nur "Teil enthält Sendernamen": Ein Interpret, der zufällig im Sendernamen vorkommt, bleibt Musik
            if (normalize(part).Contains(station, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Vereinheitlicht einen Text für den Vergleich: Kleinbuchstaben, Satzzeichen
    /// als Leerzeichen, einfache Leerzeichen.
    /// </summary>
    /// <param name="text">Text.</param>
    /// <returns>Vereinheitlichter Text.</returns>
    private static string normalize(string text)
    {
        Span<char> buffer = text.Length <= 256 ? stackalloc char[text.Length] : new char[text.Length];
        int length = 0;
        bool lastWasSpace = true;
        foreach (char character in text)
        {
            if (char.IsLetterOrDigit(character))
            {
                buffer[length++] = char.ToLower(character, CultureInfo.InvariantCulture);
                lastWasSpace = false;
            }
            else if (!lastWasSpace)
            {
                buffer[length++] = ' ';
                lastWasSpace = true;
            }
        }

        return new string(buffer[..length]).TrimEnd();
    }

    /// <summary>
    /// Wörter und Wendungen, die in einem Titel Werbung ankündigen (auf den
    /// vereinheitlichten Text angewandt, nur ganze Wörter).
    /// </summary>
    /// <returns>Der Ausdruck.</returns>
    [GeneratedRegex(@"\b(werbung|werbepause|werbeblock|werbeunterbrechung|reklame|advertisement|advertisements|advertising|commercial break|commercials|ad break|adbreak|sponsored by|publicité|publicite|publicidad|pubblicità|pubblicita|reclame|advertentie)\b",
        RegexOptions.CultureInvariant)]
    private static partial Regex advertisementPhrase();
}
