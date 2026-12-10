using System.Net;
using System.Net.Http;
using System.Text.Json;

namespace AF.TapeDeck.Core.AudioCd;

/// <summary>
/// Gemeinsamer Zugang zum Webdienst von MusicBrainz für CD-Erkennung und
/// Recorder: höchstens eine Anfrage je Sekunde über alle Aufrufer (Vorgabe von
/// MusicBrainz), gemeinsamer HTTP-Client mit User-Agent.
/// </summary>
/// <example>
/// <code>
/// using JsonDocument? document = await MusicBrainzWebService.GetAsync("recording?query=…&amp;fmt=json", token);
/// </code>
/// </example>
internal static class MusicBrainzWebService
{
    /// <summary>Basisadresse des MusicBrainz-Webdienstes.</summary>
    public const string ServiceUrl = "https://musicbrainz.org/ws/2/";

    /// <summary>Mindestabstand zwischen zwei Anfragen.</summary>
    private static readonly TimeSpan MinimumRequestInterval = TimeSpan.FromSeconds(1.1);

    /// <summary>Stellt sicher, dass immer nur eine Anfrage läuft.</summary>
    private static readonly SemaphoreSlim RequestGate = new(1, 1);

    /// <summary>Zeitpunkt der letzten Anfrage.</summary>
    private static DateTime lastRequestUtc = DateTime.MinValue;

    /// <summary>
    /// Fragt den Webdienst ab (mit Wartezeit zur vorigen Anfrage).
    /// </summary>
    /// <param name="relativeUrl">Pfad und Abfrage relativ zu <see cref="ServiceUrl"/>, z. B. "discid/…?fmt=json".</param>
    /// <param name="cancellationToken">Abbruch.</param>
    /// <returns>Die JSON-Antwort oder <c>null</c> bei "nicht gefunden".</returns>
    /// <exception cref="HttpRequestException">Der Dienst ist nicht erreichbar oder meldet einen Fehler.</exception>
    public static async Task<JsonDocument?> GetAsync(string relativeUrl, CancellationToken cancellationToken)
    {
        await RequestGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            TimeSpan wait = lastRequestUtc + MinimumRequestInterval - DateTime.UtcNow;
            if (wait > TimeSpan.Zero)
            {
                await Task.Delay(wait, cancellationToken).ConfigureAwait(false);
            }

            using HttpResponseMessage response = await CdInfoHttp.Client.GetAsync(ServiceUrl + relativeUrl,
                HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
            lastRequestUtc = DateTime.UtcNow;

            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                return null;
            }

            response.EnsureSuccessStatusCode();
            await using Stream stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
            return await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            RequestGate.Release();
        }
    }
}
