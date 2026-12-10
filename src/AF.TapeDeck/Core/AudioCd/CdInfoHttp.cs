using System.Net.Http;
using System.Net.Http.Headers;
using System.Reflection;

namespace AF.TapeDeck.Core.AudioCd;

/// <summary>
/// Gemeinsamer HTTP-Client der Online-Quellen (eine Instanz je Anwendung,
/// wie empfohlen) mit aussagekräftigem User-Agent "AF.TAPEDECK/Version ( Kontakt )".
/// </summary>
internal static class CdInfoHttp
{
    /// <summary>
    /// Kontaktangabe im User-Agent (von MusicBrainz verlangt). Bei Bedarf auf die
    /// eigene Website oder Support-Adresse ändern.
    /// </summary>
    public const string ContactInfo = "https://www.appfactum.de";

    /// <summary>Programmversion (für User-Agent und GnuDB-Anmeldung).</summary>
    public static string Version { get; } = Assembly.GetEntryAssembly()?.GetName().Version?.ToString(3) ?? "1.0.0";

    /// <summary>Der gemeinsame Client.</summary>
    public static HttpClient Client { get; } = create();

    /// <summary>
    /// Erzeugt den Client.
    /// </summary>
    /// <returns>Konfigurierter Client.</returns>
    private static HttpClient create()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
        client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", $"AF.TAPEDECK/{Version} ( {ContactInfo} )");
        client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("text/plain"));
        return client;
    }
}
