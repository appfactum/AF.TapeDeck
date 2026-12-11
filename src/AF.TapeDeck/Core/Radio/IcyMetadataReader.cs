using System.Net.Http;
using System.Text;

namespace AF.TapeDeck.Core.Radio;

/// <summary>
/// Angaben eines Senders aus den ICY-Metadaten (Shoutcast/Icecast).
/// </summary>
/// <param name="StreamTitle">Aktueller Titel, meist "Interpret - Titel"; <c>null</c>, wenn der Sender keinen meldet.</param>
/// <param name="StationName">Name aus dem Kopf "icy-name" oder <c>null</c>.</param>
/// <param name="HasMetadata">True, wenn der Sender überhaupt Titel-Metadaten sendet (sonst lohnt kein erneutes Abfragen).</param>
public sealed record IcyMetadata(string? StreamTitle, string? StationName, bool HasMetadata);

/// <summary>
/// Liest den aktuellen Titel eines Internetradios aus den ICY-Metadaten.
/// Dazu wird der Strom kurz geöffnet, bis zum ersten Metadatenblock gelesen
/// (je nach Sender 8–64 KB) und wieder geschlossen. Der Ton selbst kommt
/// getrennt über <see cref="RadioStream"/>; so bleibt die Wiedergabe von
/// Metadaten unabhängig und funktioniert mit allen Formaten.
/// </summary>
/// <example>
/// <code>
/// IcyMetadata? info = await IcyMetadataReader.ReadAsync(http, new Uri(station.StreamUrl), cancellationToken);
/// string? title = info?.StreamTitle;   // z. B. "a-ha - Take On Me"
/// </code>
/// </example>
public static class IcyMetadataReader
{
    /// <summary>Größter erlaubter Abstand zwischen Metadatenblöcken (Schutz vor unsinnigen Kopfwerten).</summary>
    private const int MaximumMetadataInterval = 512 * 1024;

    /// <summary>Wartezeit, bis der erste Metadatenblock da sein muss.</summary>
    private static readonly TimeSpan ReadTimeout = TimeSpan.FromSeconds(10);

    /// <summary>Strikte UTF-8-Dekodierung (wirft bei ungültigen Bytes, dann gilt Latin-1).</summary>
    private static readonly Encoding StrictUtf8 = new UTF8Encoding(false, throwOnInvalidBytes: true);

    /// <summary>
    /// Fragt die Metadaten eines Senders ab.
    /// </summary>
    /// <param name="http">HTTP-Client (mit User-Agent).</param>
    /// <param name="streamUrl">Adresse des Audiostroms.</param>
    /// <param name="cancellationToken">Abbruch.</param>
    /// <returns>Die Metadaten oder <c>null</c>, wenn der Sender nicht erreichbar war.</returns>
    public static async Task<IcyMetadata?> ReadAsync(HttpClient http, Uri streamUrl, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(http);
        ArgumentNullException.ThrowIfNull(streamUrl);

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(ReadTimeout);
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, streamUrl);
            request.Headers.TryAddWithoutValidation("Icy-MetaData", "1");
            using HttpResponseMessage response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                return null;
            }

            string? stationName = readHeader(response, "icy-name");
            if (!int.TryParse(readHeader(response, "icy-metaint"), out int interval) || interval <= 0 || interval > MaximumMetadataInterval)
            {
                return new IcyMetadata(null, stationName, HasMetadata: false);
            }

            await using Stream body = await response.Content.ReadAsStreamAsync(timeout.Token).ConfigureAwait(false);

            // Audiodaten bis zum ersten Metadatenblock überspringen
            byte[] skipBuffer = new byte[Math.Min(interval, 16 * 1024)];
            int remaining = interval;
            while (remaining > 0)
            {
                int read = await body.ReadAsync(skipBuffer.AsMemory(0, Math.Min(remaining, skipBuffer.Length)), timeout.Token).ConfigureAwait(false);
                if (read == 0)
                {
                    return new IcyMetadata(null, stationName, HasMetadata: true);
                }

                remaining -= read;
            }

            // Ein Längenbyte (× 16), dann der Block; Länge 0 = Titel unverändert/leer
            byte[] lengthByte = new byte[1];
            await body.ReadExactlyAsync(lengthByte, timeout.Token).ConfigureAwait(false);
            int length = lengthByte[0] * 16;
            if (length == 0)
            {
                return new IcyMetadata(null, stationName, HasMetadata: true);
            }

            byte[] block = new byte[length];
            await body.ReadExactlyAsync(block, timeout.Token).ConfigureAwait(false);
            return new IcyMetadata(ParseStreamTitle(block), stationName, HasMetadata: true);
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or OperationCanceledException or EndOfStreamException
                                   && !cancellationToken.IsCancellationRequested)
        {
            // Sender nicht erreichbar, zu langsam oder kein HTTP-konformer Kopf (alte Shoutcast-Server)
            return null;
        }
    }

    /// <summary>
    /// Liest "StreamTitle" aus einem Metadatenblock, z. B. <c>StreamTitle='a-ha - Take On Me';StreamUrl='';</c>.
    /// Titel dürfen Apostrophe enthalten; das Ende ist "';" bzw. das Blockende.
    /// </summary>
    /// <param name="block">Metadatenblock (mit Nullbytes aufgefüllt).</param>
    /// <returns>Titel ohne umgebende Leerzeichen oder <c>null</c>, wenn keiner (oder ein leerer) enthalten ist.</returns>
    public static string? ParseStreamTitle(ReadOnlySpan<byte> block)
    {
        int end = block.IndexOf((byte)0);
        if (end >= 0)
        {
            block = block[..end];
        }

        string text = decode(block);
        const string Marker = "StreamTitle='";
        int start = text.IndexOf(Marker, StringComparison.OrdinalIgnoreCase);
        if (start < 0)
        {
            return null;
        }

        start += Marker.Length;
        int stop = text.IndexOf("';", start, StringComparison.Ordinal);
        if (stop < 0)
        {
            stop = text.LastIndexOf('\'');
            if (stop < start)
            {
                stop = text.Length;
            }
        }

        string title = text[start..stop].Trim();
        return title.Length > 0 && title != "-" ? title : null;
    }

    /// <summary>
    /// Dekodiert Metadaten: UTF-8, wenn gültig, sonst Latin-1 (ältere Server).
    /// </summary>
    /// <param name="bytes">Rohdaten.</param>
    /// <returns>Text.</returns>
    private static string decode(ReadOnlySpan<byte> bytes)
    {
        try
        {
            return StrictUtf8.GetString(bytes);
        }
        catch (DecoderFallbackException)
        {
            return Encoding.Latin1.GetString(bytes);
        }
    }

    /// <summary>
    /// Liest einen Antwortkopf (auch aus den Inhaltsköpfen).
    /// </summary>
    /// <param name="response">Antwort.</param>
    /// <param name="name">Name des Kopfes.</param>
    /// <returns>Erster Wert oder <c>null</c>.</returns>
    private static string? readHeader(HttpResponseMessage response, string name) =>
        response.Headers.TryGetValues(name, out IEnumerable<string>? values) || response.Content.Headers.TryGetValues(name, out values)
            ? values.FirstOrDefault()?.Trim()
            : null;
}
