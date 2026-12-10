using System.Globalization;
using System.Net.Http;
using System.Net.Mail;
using System.Text;

namespace AF.TapeDeck.Core.AudioCd;

/// <summary>
/// CD-Informationen aus GnuDB (gnudb.org), dem Nachfolger von freedb/CDDB.
/// Gesprochen wird das CDDB-Protokoll über HTTP (Protokollstufe 6, UTF-8):
/// zuerst "cddb query" mit der freedb-Disc-ID und den Titelanfängen, dann
/// "cddb read" mit Kategorie und ID aus der Antwort.
/// <para>
/// GnuDB verlangt in jeder Anfrage eine gültige Kontakt-E-Mail-Adresse
/// ("hello"). Ohne Adresse ist die Quelle abgeschaltet
/// (<see cref="IsAvailable"/> = false). Die Adresse gibt der Benutzer im
/// Dialog "CD info" ein; alternativ kann der Hersteller
/// <see cref="ProductContactEmail"/> setzen (und die Anwendung bei
/// info@gnudb.org anmelden).
/// </para>
/// </summary>
/// <example>
/// <code>
/// var gnuDb = new GnuDbProvider { ContactEmail = "name@example.com" };
/// AudioCdMetadata? info = await gnuDb.LookupAsync(cd, CancellationToken.None);
/// </code>
/// </example>
public sealed class GnuDbProvider : ICdInfoProvider
{
    /// <summary>
    /// Kontaktadresse des Herstellers als Rückfall, wenn der Benutzer keine eigene
    /// angibt (leer = keine). Laut GnuDB-Regeln eine echte Firmen- oder Entwickleradresse.
    /// </summary>
    public const string ProductContactEmail = "";

    /// <summary>Adresse des CDDB-Dienstes.</summary>
    private const string ServiceUrl = "https://gnudb.gnudb.org/~cddb/cddb.cgi";

    /// <summary>Anwendungsname in der Anmeldung (eindeutig, nicht generisch – Vorgabe von GnuDB).</summary>
    private const string ApplicationName = "AF.TAPEDECK-CassetteDeckPlayer";

    /// <summary>Kontakt-E-Mail des Benutzers (oder <c>null</c>).</summary>
    public string? ContactEmail { get; set; }

    /// <inheritdoc/>
    public string Name => "GnuDB";

    /// <inheritdoc/>
    public bool IsAvailable => effectiveEmail() is not null;

    /// <inheritdoc/>
    public async Task<AudioCdMetadata?> LookupAsync(AudioCdInfo cd, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(cd);
        if (cd.Toc is not { } toc || effectiveEmail() is not { } email)
        {
            return null;
        }

        string hello = createHello(email);

        // 1. Abfrage: freedb-ID, Titelzahl, Titelanfänge (Frames), Gesamtlänge (Sekunden)
        string query = $"cddb query {ComputeFreedbId(toc)} {toc.Offsets.Count} {string.Join(' ', toc.Offsets)} {toc.LeadOut / 75}";
        string[] queryLines = await sendAsync(query, hello, cancellationToken).ConfigureAwait(false);
        if (queryLines.Length == 0 || !tryParseMatch(queryLines, out string? category, out string? discId))
        {
            return null;
        }

        // 2. Eintrag lesen (mit der ID aus der Antwort, nicht der selbst berechneten)
        string[] entry = await sendAsync($"cddb read {category} {discId}", hello, cancellationToken).ConfigureAwait(false);
        return entry.Length > 0 && entry[0].StartsWith("210", StringComparison.Ordinal) ? parseEntry(entry) : null;
    }

    /// <summary>
    /// Berechnet die freedb-Disc-ID: Quersummen der Startsekunden, Spieldauer
    /// in Sekunden und Titelzahl, als 8-stellige Hexzahl.
    /// </summary>
    /// <param name="toc">Inhaltsverzeichnis.</param>
    /// <returns>Z. B. "860a8c86".</returns>
    internal static string ComputeFreedbId(DiscToc toc)
    {
        int digitSum = 0;
        foreach (int offset in toc.Offsets)
        {
            for (int seconds = offset / 75; seconds > 0; seconds /= 10)
            {
                digitSum += seconds % 10;
            }
        }

        int totalSeconds = toc.LeadOut / 75 - toc.Offsets[0] / 75;
        uint id = (uint)(digitSum % 0xFF) << 24 | (uint)totalSeconds << 8 | (uint)toc.Offsets.Count;
        return id.ToString("x8", CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Wertet die Antwort auf "cddb query" aus: 200 = genau ein Treffer,
    /// 210/211 = Liste (exakte bzw. ähnliche Treffer, der erste wird genommen).
    /// </summary>
    private static bool tryParseMatch(string[] lines, out string? category, out string? discId)
    {
        category = null;
        discId = null;

        string status = lines[0];
        string? match = status.StartsWith("200", StringComparison.Ordinal) ? status[4..]
            : (status.StartsWith("210", StringComparison.Ordinal) || status.StartsWith("211", StringComparison.Ordinal)) && lines.Length > 1 && lines[1] != "."
                ? lines[1]
                : null;

        string[]? parts = match?.Split(' ', 3, StringSplitOptions.RemoveEmptyEntries);
        if (parts is not { Length: >= 2 })
        {
            return false;
        }

        category = parts[0];
        discId = parts[1];
        return true;
    }

    /// <summary>
    /// Wertet einen xmcd-Eintrag aus (DTITLE = "Interpret / Album", DYEAR,
    /// TTITLEn = Titel bzw. "Interpret / Titel" bei Samplern). Lange Werte
    /// stehen auf mehreren Zeilen mit demselben Schlüssel.
    /// </summary>
    private static AudioCdMetadata? parseEntry(string[] lines)
    {
        var values = new Dictionary<string, StringBuilder>(StringComparer.Ordinal);
        foreach (string line in lines.Skip(1))
        {
            if (line == ".")
            {
                break;
            }

            int separator = line.IndexOf('=');
            if (line.StartsWith('#') || separator <= 0)
            {
                continue;
            }

            string key = line[..separator];
            if (!values.TryGetValue(key, out StringBuilder? value))
            {
                values[key] = value = new StringBuilder();
            }

            value.Append(unescape(line[(separator + 1)..]));
        }

        (string? artist, string album) = splitArtist(values.GetValueOrDefault("DTITLE")?.ToString());
        if (string.IsNullOrWhiteSpace(album))
        {
            return null;
        }

        string? year = values.GetValueOrDefault("DYEAR")?.ToString().Trim();
        var tracks = new List<CdTrackMetadata>();
        for (int index = 0; values.TryGetValue($"TTITLE{index}", out StringBuilder? title); index++)
        {
            (string? trackArtist, string trackTitle) = splitArtist(title.ToString());
            if (!string.IsNullOrWhiteSpace(trackTitle))
            {
                // freedb nummeriert ab 0; die CD ab 1
                tracks.Add(new CdTrackMetadata(index + 1, trackTitle, trackArtist == artist ? null : trackArtist));
            }
        }

        return new AudioCdMetadata(artist, album, string.IsNullOrEmpty(year) ? null : year, tracks);
    }

    /// <summary>
    /// Trennt "Interpret / Titel" (ohne Schrägstrich: nur Titel).
    /// </summary>
    private static (string? Artist, string Title) splitArtist(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return (null, string.Empty);
        }

        int separator = value.IndexOf(" / ", StringComparison.Ordinal);
        return separator < 0
            ? (null, value.Trim())
            : (value[..separator].Trim(), value[(separator + 3)..].Trim());
    }

    /// <summary>
    /// Löst die Escape-Folgen des xmcd-Formats auf (\n, \t, \\).
    /// </summary>
    private static string unescape(string value) =>
        value.Contains('\\') ? value.Replace("\\n", " ").Replace("\\t", " ").Replace("\\\\", "\\") : value;

    /// <summary>
    /// Sendet einen CDDB-Befehl und liefert die Antwortzeilen.
    /// </summary>
    private static async Task<string[]> sendAsync(string command, string hello, CancellationToken cancellationToken)
    {
        // Leerzeichen werden als "+" übertragen, alles andere URL-kodiert
        string url = $"{ServiceUrl}?cmd={encode(command)}&hello={hello}&proto=6";
        using HttpResponseMessage response = await CdInfoHttp.Client.GetAsync(url, cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();

        byte[] body = await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
        return Encoding.UTF8.GetString(body).Split('\n', StringSplitOptions.TrimEntries);
    }

    /// <summary>
    /// Bildet die Anmeldung "Name+Host+Anwendung+Version" aus der E-Mail-Adresse.
    /// </summary>
    private static string createHello(string email)
    {
        int at = email.IndexOf('@');
        return string.Join('+', encode(email[..at]), encode(email[(at + 1)..]), encode(ApplicationName), encode(CdInfoHttp.Version));
    }

    /// <summary>
    /// URL-Kodierung mit "+" für Leerzeichen.
    /// </summary>
    private static string encode(string value) => Uri.EscapeDataString(value).Replace("%20", "+");

    /// <summary>
    /// Liefert die zu verwendende Kontaktadresse (Benutzer, sonst Hersteller) oder <c>null</c>.
    /// </summary>
    private string? effectiveEmail()
    {
        string? email = string.IsNullOrWhiteSpace(ContactEmail) ? ProductContactEmail : ContactEmail.Trim();
        return IsValidEmail(email) ? email : null;
    }

    /// <summary>
    /// Prüft eine E-Mail-Adresse auf gültige Form.
    /// </summary>
    /// <param name="email">Adresse.</param>
    /// <returns>True bei gültiger Form.</returns>
    public static bool IsValidEmail(string? email) =>
        !string.IsNullOrWhiteSpace(email) && MailAddress.TryCreate(email, out MailAddress? address) && address.Address == email;
}
