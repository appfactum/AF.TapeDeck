using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AF.TapeDeck.Core.AudioCd;

/// <summary>
/// Ermittelt Interpret, Album, Jahr und Titelnamen einer Audio-CD aus
/// mehreren Quellen – in dieser Reihenfolge:
/// <list type="number">
/// <item>Zwischenspeicher %AppData%\AF.TapeDeck\cdinfo.json (inklusive von Hand eingegebener Angaben)</item>
/// <item>CD-Text direkt von der Disc (offline)</item>
/// <item>MusicBrainz (musicbrainz.org)</item>
/// <item>GnuDB (gnudb.org) – nur mit hinterlegter Kontakt-E-Mail</item>
/// </list>
/// Genommen wird die erste Quelle mit Titelnamen; liefert keine welche, aber
/// eine wenigstens Interpret/Album, gilt dieser Teiltreffer. Fällt eine
/// Quelle aus (offline, Server gestört), geht es mit der nächsten weiter.
/// Gefundene Angaben werden gespeichert – eine CD wird nur einmal gesucht.
/// </summary>
/// <example>
/// <code>
/// var service = new CdInfoService();
/// service.GnuDb.ContactEmail = "name@example.com";       // optional
/// AudioCdMetadata? info = await service.LookupAsync(cd);
/// Console.WriteLine($"{info?.DisplayName} ({info?.Source})");
/// </code>
/// </example>
public sealed class CdInfoService
{
    /// <summary>Datei des Zwischenspeichers.</summary>
    private readonly string cachePath;

    /// <summary>Schützt den Zwischenspeicher.</summary>
    private readonly Lock cacheLock = new();

    /// <summary>Abfragereihenfolge der Quellen.</summary>
    private readonly IReadOnlyList<ICdInfoProvider> providers;

    /// <summary>Zwischenspeicher Disc-ID → Angaben (lazy geladen).</summary>
    private Dictionary<string, AudioCdMetadata>? cache;

    /// <summary>
    /// Erstellt den Dienst mit den Standardquellen.
    /// </summary>
    /// <param name="cachePath">Datei des Zwischenspeichers; <c>null</c> = %AppData%\AF.TapeDeck\cdinfo.json.</param>
    public CdInfoService(string? cachePath = null)
    {
        this.cachePath = cachePath ?? AppDataFolder.GetFilePath("cdinfo.json");
        GnuDb = new GnuDbProvider();
        providers = [new CdTextProvider(), new MusicBrainzProvider(), GnuDb];
    }

    /// <summary>GnuDB-Quelle (für die Kontakt-E-Mail-Adresse).</summary>
    public GnuDbProvider GnuDb { get; }

    /// <summary>Namen der Quellen in Abfragereihenfolge (z. B. für Hinweise in der Oberfläche).</summary>
    public IEnumerable<string> ProviderNames => providers.Select(static provider => provider.Name);

    /// <summary>
    /// Sucht die Angaben zu einer CD.
    /// </summary>
    /// <param name="cd">Eingelegte CD.</param>
    /// <param name="ignoreCache">True: Zwischenspeicher übergehen ("erneut suchen"); von Hand
    /// eingegebene Angaben werden dabei durch einen Treffer ersetzt.</param>
    /// <param name="cancellationToken">Abbruch.</param>
    /// <returns>Die Angaben (mit <see cref="AudioCdMetadata.Source"/>) oder <c>null</c>, wenn keine Quelle die CD kennt.</returns>
    public async Task<AudioCdMetadata?> LookupAsync(AudioCdInfo cd, bool ignoreCache = false, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(cd);
        string? discId = cd.Toc?.MusicBrainzDiscId;

        if (!ignoreCache && discId is not null && tryGetCached(discId, out AudioCdMetadata? cached))
        {
            return cached;
        }

        AudioCdMetadata? partial = null;
        foreach (ICdInfoProvider provider in providers)
        {
            if (!provider.IsAvailable)
            {
                continue;
            }

            AudioCdMetadata? found;
            try
            {
                found = await provider.LookupAsync(cd, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is HttpRequestException or IOException or JsonException or InvalidDataException
                                           or UnauthorizedAccessException
                                           || (ex is TaskCanceledException && !cancellationToken.IsCancellationRequested))
            {
                continue; // Quelle nicht erreichbar oder Antwort unbrauchbar: nächste Quelle
            }

            if (found is null)
            {
                continue;
            }

            found = found with { Source = provider.Name };
            if (found.HasTrackTitles)
            {
                store(discId, found);
                return found;
            }

            partial ??= found;
        }

        if (partial is not null)
        {
            store(discId, partial);
        }

        return partial;
    }

    /// <summary>
    /// Speichert von Hand eingegebene Angaben (haben künftig Vorrang vor allen Quellen).
    /// </summary>
    /// <param name="toc">Inhaltsverzeichnis der CD.</param>
    /// <param name="metadata">Eingegebene Angaben.</param>
    /// <returns>Die gespeicherten Angaben (mit Herkunft "Manual").</returns>
    public AudioCdMetadata SaveManual(DiscToc toc, AudioCdMetadata metadata)
    {
        ArgumentNullException.ThrowIfNull(toc);
        ArgumentNullException.ThrowIfNull(metadata);

        AudioCdMetadata manual = metadata with { Source = AudioCdMetadata.ManualSource };
        store(toc.MusicBrainzDiscId, manual);
        return manual;
    }

    /// <summary>
    /// Sucht im Zwischenspeicher.
    /// </summary>
    private bool tryGetCached(string discId, out AudioCdMetadata? metadata)
    {
        lock (cacheLock)
        {
            cache ??= loadCache();
            return cache.TryGetValue(discId, out metadata);
        }
    }

    /// <summary>
    /// Legt ein Ergebnis im Zwischenspeicher ab und schreibt die Datei
    /// (über eine temporäre Datei; Schreibfehler sind unkritisch).
    /// </summary>
    private void store(string? discId, AudioCdMetadata metadata)
    {
        if (discId is null)
        {
            return;
        }

        lock (cacheLock)
        {
            cache ??= loadCache();
            cache[discId] = metadata;

            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(cachePath)!);
                string temporaryPath = cachePath + ".tmp";
                File.WriteAllBytes(temporaryPath, JsonSerializer.SerializeToUtf8Bytes(cache, CdInfoJsonContext.Default.DictionaryStringAudioCdMetadata));
                File.Move(temporaryPath, cachePath, overwrite: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Nicht kritisch – die CD wird dann beim nächsten Mal erneut gesucht
            }
        }
    }

    /// <summary>
    /// Liest den Zwischenspeicher (leer bei fehlender oder defekter Datei).
    /// </summary>
    private Dictionary<string, AudioCdMetadata> loadCache()
    {
        try
        {
            if (File.Exists(cachePath)
                && JsonSerializer.Deserialize(File.ReadAllBytes(cachePath), CdInfoJsonContext.Default.DictionaryStringAudioCdMetadata) is { } loaded)
            {
                return new Dictionary<string, AudioCdMetadata>(loaded, StringComparer.Ordinal);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            // Unlesbar: neu beginnen
        }

        return new Dictionary<string, AudioCdMetadata>(StringComparer.Ordinal);
    }
}

/// <summary>
/// Quellgenerierter JSON-Kontext des CD-Zwischenspeichers.
/// </summary>
[JsonSourceGenerationOptions(WriteIndented = true, PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(Dictionary<string, AudioCdMetadata>))]
internal sealed partial class CdInfoJsonContext : JsonSerializerContext
{
}
