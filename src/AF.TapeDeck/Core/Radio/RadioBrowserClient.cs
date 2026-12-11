using System.Net.Http;
using System.Text.Json;

namespace AF.TapeDeck.Core.Radio;

/// <summary>
/// Sendersuche über die freie Internetradio-Datenbank radio-browser.info.
/// Übermittelt werden nur der Suchbegriff und die Kennung der Anwendung
/// (User-Agent); es werden keine Klicks oder Bewertungen gemeldet.
/// Gesucht wird gleichzeitig nach Sendernamen und Schlagwörtern; das Ergebnis
/// ist nach Beliebtheit sortiert und enthält nur erreichbare Sender.
/// </summary>
/// <example>
/// <code>
/// using var client = new RadioBrowserClient();
/// IReadOnlyList&lt;RadioStation&gt; stations = await client.SearchAsync("jazz", cancellationToken);
/// </code>
/// </example>
public sealed class RadioBrowserClient : IDisposable
{
    /// <summary>Höchstzahl der Treffer je Suche.</summary>
    public const int MaximumResults = 80;

    /// <summary>
    /// Server der Datenbank. "all.api" verteilt per DNS auf alle Spiegel; die
    /// einzelnen Spiegel dienen als Ausweichmöglichkeit.
    /// </summary>
    private static readonly string[] ServerAddresses =
    [
        "https://all.api.radio-browser.info",
        "https://de1.api.radio-browser.info",
        "https://fi1.api.radio-browser.info"
    ];

    /// <summary>HTTP-Client für alle Anfragen.</summary>
    private readonly HttpClient http;

    /// <summary>
    /// Erstellt den Client.
    /// </summary>
    public RadioBrowserClient()
    {
        http = new HttpClient { Timeout = TimeSpan.FromSeconds(12) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd(RadioUserAgent.Value);
    }

    /// <summary>
    /// Sucht Sender, deren Name oder Schlagwort den Begriff enthält.
    /// </summary>
    /// <param name="searchText">Suchbegriff (z. B. Sendername, Stadt oder Genre).</param>
    /// <param name="cancellationToken">Abbruch.</param>
    /// <returns>Gefundene Sender, die beliebtesten zuerst (ohne Doppelte).</returns>
    /// <exception cref="HttpRequestException">Kein Server der Datenbank erreichbar.</exception>
    public async Task<IReadOnlyList<RadioStation>> SearchAsync(string searchText, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(searchText);
        string term = Uri.EscapeDataString(searchText.Trim());
        string common = $"hidebroken=true&order=clickcount&reverse=true&limit={MaximumResults}";

        // Name und Schlagwort parallel abfragen und zusammenführen
        Task<List<(RadioStation Station, int Clicks)>> byName = queryAsync($"/json/stations/search?name={term}&{common}", cancellationToken);
        Task<List<(RadioStation Station, int Clicks)>> byTag = queryAsync($"/json/stations/search?tag={term}&{common}", cancellationToken);
        await Task.WhenAll(byName, byTag).ConfigureAwait(false);

        var seenStations = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        return byName.Result.Concat(byTag.Result)
            .OrderByDescending(entry => entry.Clicks)
            .Where(entry => seenStations.Add(entry.Station.StationId.Length > 0 ? entry.Station.StationId : entry.Station.StreamUrl))
            .Take(MaximumResults)
            .Select(entry => entry.Station)
            .ToList();
    }

    /// <summary>
    /// Gibt den HTTP-Client frei.
    /// </summary>
    public void Dispose() => http.Dispose();

    /// <summary>
    /// Wertet die JSON-Antwort der Sendersuche aus. Sender ohne Stream-Adresse
    /// werden übersprungen; fehlende Felder ergeben leere Werte.
    /// </summary>
    /// <param name="json">Antwort der Datenbank (Feld von Sender-Objekten).</param>
    /// <returns>Sender mit Anzahl der Klicks (für die Sortierung).</returns>
    internal static List<(RadioStation Station, int Clicks)> ParseStations(byte[] json)
    {
        var result = new List<(RadioStation, int)>();
        using JsonDocument document = JsonDocument.Parse(json);
        if (document.RootElement.ValueKind != JsonValueKind.Array)
        {
            return result;
        }

        foreach (JsonElement entry in document.RootElement.EnumerateArray())
        {
            string streamUrl = readString(entry, "url_resolved");
            if (streamUrl.Length == 0)
            {
                streamUrl = readString(entry, "url");
            }

            string name = readString(entry, "name").Trim();
            if (streamUrl.Length == 0 || name.Length == 0
                || !Uri.TryCreate(streamUrl, UriKind.Absolute, out Uri? streamUri)
                || (streamUri.Scheme != Uri.UriSchemeHttp && streamUri.Scheme != Uri.UriSchemeHttps))
            {
                continue;
            }

            var station = new RadioStation(
                readString(entry, "stationuuid"), name, streamUrl, readString(entry, "tags"),
                readString(entry, "countrycode").ToUpperInvariant(), readString(entry, "codec"), readInt(entry, "bitrate"));
            result.Add((station, readInt(entry, "clickcount")));
        }

        return result;
    }

    /// <summary>
    /// Fragt die Datenbank ab – nacheinander bei den Servern, bis einer antwortet.
    /// </summary>
    /// <param name="pathAndQuery">Pfad mit Abfrage, z. B. "/json/stations/search?name=jazz".</param>
    /// <param name="cancellationToken">Abbruch.</param>
    /// <returns>Sender mit Anzahl der Klicks.</returns>
    private async Task<List<(RadioStation Station, int Clicks)>> queryAsync(string pathAndQuery, CancellationToken cancellationToken)
    {
        HttpRequestException? lastError = null;
        foreach (string server in ServerAddresses)
        {
            try
            {
                byte[] json = await http.GetByteArrayAsync(server + pathAndQuery, cancellationToken).ConfigureAwait(false);
                return ParseStations(json);
            }
            catch (HttpRequestException ex)
            {
                lastError = ex;
            }
            catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                // Zeitüberschreitung: nächsten Server versuchen
                lastError = new HttpRequestException("The station database did not answer in time.");
            }
            catch (JsonException)
            {
                lastError = new HttpRequestException("The station database sent an unreadable answer.");
            }
        }

        throw lastError ?? new HttpRequestException("The station database is not reachable.");
    }

    /// <summary>
    /// Liest ein Textfeld (fehlend oder kein Text: leer).
    /// </summary>
    /// <param name="entry">JSON-Objekt.</param>
    /// <param name="name">Feldname.</param>
    /// <returns>Inhalt oder leer.</returns>
    private static string readString(JsonElement entry, string name) =>
        entry.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String ? value.GetString() ?? string.Empty : string.Empty;

    /// <summary>
    /// Liest ein Zahlenfeld (fehlend oder keine Zahl: 0).
    /// </summary>
    /// <param name="entry">JSON-Objekt.</param>
    /// <param name="name">Feldname.</param>
    /// <returns>Zahl oder 0.</returns>
    private static int readInt(JsonElement entry, string name) =>
        entry.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out int number) ? number : 0;
}

/// <summary>
/// Kennung der Anwendung gegenüber Radioservern und der Senderdatenbank.
/// </summary>
internal static class RadioUserAgent
{
    /// <summary>User-Agent, z. B. "AF.TapeDeck/1.0.0 (+https://www.appfactum.de)".</summary>
    public static string Value { get; } =
        $"AF.TapeDeck/{typeof(RadioUserAgent).Assembly.GetName().Version?.ToString(3) ?? "1.0.0"} (+https://www.appfactum.de)";
}
