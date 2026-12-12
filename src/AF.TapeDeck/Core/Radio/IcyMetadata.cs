using System.Buffers;
using System.Text;

namespace AF.TapeDeck.Core.Radio;

/// <summary>
/// Hilfsfunktionen für ICY-Metadaten (Shoutcast/Icecast): Internetradios
/// streuen alle <c>icy-metaint</c> Bytes einen kleinen Block wie
/// <c>StreamTitle='a-ha - Take On Me';</c> in den Audiostrom ein.
/// </summary>
public static class IcyMetadata
{
    /// <summary>
    /// Titel, den <see cref="ParseStreamTitle"/> für einen vom Sender als Werbung
    /// gekennzeichneten Block liefert (z. B. <c>adw_ad='true'</c> von Werbe-Servern).
    /// </summary>
    public const string AdvertisementTitle = "Advertisement";

    /// <summary>
    /// Kennzeichen von Werbe-Servern in Metadatenblöcken (z. B. AdsWizz/Triton:
    /// <c>adw_ad='true'</c>, <c>insertionType='midroll'</c>).
    /// </summary>
    private static readonly string[] AdvertisementMarkers = ["adw_ad='true'", "adw_ad=\"true\"", "insertionType='", "insertionType=\""];

    /// <summary>Strikte UTF-8-Dekodierung (wirft bei ungültigen Bytes, dann gilt Latin-1).</summary>
    private static readonly Encoding StrictUtf8 = new UTF8Encoding(false, throwOnInvalidBytes: true);

    /// <summary>
    /// Liest "StreamTitle" aus einem Metadatenblock. Titel dürfen Apostrophe
    /// enthalten; das Ende ist "';" bzw. das Blockende.
    /// </summary>
    /// <param name="block">Metadatenblock (mit Nullbytes aufgefüllt).</param>
    /// <returns>
    /// Titel ohne umgebende Leerzeichen; <see cref="AdvertisementTitle"/>, wenn der Block als
    /// Werbung gekennzeichnet ist; <c>null</c>, wenn kein (oder ein leerer) Titel enthalten ist.
    /// </returns>
    /// <example>
    /// <code>
    /// string? title = IcyMetadata.ParseStreamTitle("StreamTitle='a-ha - Take On Me';"u8);   // "a-ha - Take On Me"
    /// </code>
    /// </example>
    public static string? ParseStreamTitle(ReadOnlySpan<byte> block)
    {
        int end = block.IndexOf((byte)0);
        if (end >= 0)
        {
            block = block[..end];
        }

        string text = decode(block);

        // Vom Sender als Werbung gekennzeichnet: gilt unabhängig vom (oft leeren) Titel
        foreach (string advertisementMarker in AdvertisementMarkers)
        {
            if (text.Contains(advertisementMarker, StringComparison.OrdinalIgnoreCase))
            {
                return AdvertisementTitle;
            }
        }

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
}

/// <summary>
/// Trennt einen Internetradio-Strom mit eingestreuten ICY-Metadaten in reine
/// Audiodaten und Titelwechsel. Daten dürfen in beliebigen Stücken kommen
/// (ein Metadatenblock kann über mehrere Stücke verteilt sein). Zu jedem
/// Titelwechsel wird die Stelle im Audiostrom gemeldet, ab der er gilt –
/// damit lässt sich der Wechsel später genau dem gehörten Ton zuordnen.
/// </summary>
/// <example>
/// <code>
/// var demultiplexer = new IcyDemultiplexer(metaInterval: 16000);
/// var audio = new ArrayBufferWriter&lt;byte&gt;();
/// var titles = new List&lt;(long AudioOffset, string? Title)&gt;();
/// demultiplexer.Process(received, audio, titles);
/// </code>
/// </example>
public sealed class IcyDemultiplexer
{
    /// <summary>Abstand der Metadatenblöcke in Audiobytes (0 = keine Metadaten, alles ist Ton).</summary>
    private readonly int metaInterval;

    /// <summary>Puffer für einen Metadatenblock (höchstens 255 × 16 Bytes).</summary>
    private readonly byte[] metadataBlock = new byte[255 * 16];

    /// <summary>Audiobytes bis zum nächsten Metadatenblock.</summary>
    private int audioUntilMetadata;

    /// <summary>Länge des gerade gelesenen Metadatenblocks (-1 = Längenbyte steht noch aus).</summary>
    private int metadataLength = -1;

    /// <summary>Bereits gelesene Bytes des Metadatenblocks.</summary>
    private int metadataFilled;

    /// <summary>Zuletzt gemeldeter Titel (Wiederholungen werden nicht erneut gemeldet).</summary>
    private string? lastTitle;

    /// <summary>True, sobald ein Titel gemeldet wurde (auch "kein Titel").</summary>
    private bool hasReportedTitle;

    /// <summary>
    /// Erstellt den Zerleger.
    /// </summary>
    /// <param name="metaInterval">Wert des Kopfes "icy-metaint" (0 oder fehlend = keine Metadaten).</param>
    public IcyDemultiplexer(int metaInterval)
    {
        this.metaInterval = Math.Max(metaInterval, 0);
        audioUntilMetadata = this.metaInterval;
    }

    /// <summary>Bisher ausgegebene Audiobytes (ohne Metadaten).</summary>
    public long AudioBytes { get; private set; }

    /// <summary>
    /// Zerlegt empfangene Daten.
    /// </summary>
    /// <param name="input">Empfangene Bytes.</param>
    /// <param name="audio">Ziel der Audiodaten.</param>
    /// <param name="titleChanges">Ziel der Titelwechsel: Audio-Position (in Bytes seit Beginn), ab der der Titel gilt, und Titel (<c>null</c> = kein Titel).</param>
    public void Process(ReadOnlySpan<byte> input, IBufferWriter<byte> audio, List<(long AudioOffset, string? Title)> titleChanges)
    {
        while (!input.IsEmpty)
        {
            // Ohne Metadaten oder mitten im Ton: Audiodaten übernehmen
            if (metaInterval == 0 || audioUntilMetadata > 0)
            {
                int length = metaInterval == 0 ? input.Length : Math.Min(input.Length, audioUntilMetadata);
                audio.Write(input[..length]);
                AudioBytes += length;
                input = input[length..];
                if (metaInterval > 0)
                {
                    audioUntilMetadata -= length;
                }

                continue;
            }

            // Längenbyte (× 16)
            if (metadataLength < 0)
            {
                metadataLength = input[0] * 16;
                metadataFilled = 0;
                input = input[1..];
            }

            int missing = metadataLength - metadataFilled;
            int take = Math.Min(missing, input.Length);
            input[..take].CopyTo(metadataBlock.AsSpan(metadataFilled));
            metadataFilled += take;
            input = input[take..];

            if (metadataFilled == metadataLength)
            {
                // Länge 0 = unverändert; sonst Titel auswerten und nur Wechsel melden
                if (metadataLength > 0)
                {
                    string? title = IcyMetadata.ParseStreamTitle(metadataBlock.AsSpan(0, metadataLength));
                    if (!hasReportedTitle || !string.Equals(title, lastTitle, StringComparison.Ordinal))
                    {
                        titleChanges.Add((AudioBytes, title));
                        lastTitle = title;
                        hasReportedTitle = true;
                    }
                }

                metadataLength = -1;
                audioUntilMetadata = metaInterval;
            }
        }
    }
}
