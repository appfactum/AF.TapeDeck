using System.Runtime.InteropServices;
using Windows.Media.Control;

namespace AF.TapeDeck.Core.Recording;

/// <summary>
/// Liest den gespielten Titel über die Medienschnittstelle von Windows
/// (System Media Transport Controls – dieselben Angaben wie in der
/// Lautstärke-Einblendung von Windows). Spotify, Browser (YouTube,
/// Webplayer), Apple Music, Amazon Music, TIDAL und viele weitere Player
/// melden dort Interpret und Titel getrennt.
/// <para>
/// Zuordnung zur gewählten Anwendung, beste zuerst: gleiche App-ID wie das
/// Fenster (System.AppUserModel.ID), App-ID enthält den Prozessnamen
/// (z. B. "Spotify.exe"), Medientitel steht im Fenstertitel. Beim Systemton
/// gilt die aktuelle Wiedergabesitzung von Windows.
/// </para>
/// </summary>
/// <example>
/// <code>
/// var reader = new MediaSessionTitleReader();
/// TrackTitle? title = await reader.ReadAsync(source, AudioSourceCatalog.GetWindowTitle(source.WindowHandle));
/// </code>
/// </example>
public sealed class MediaSessionTitleReader
{
    /// <summary>Mindestlänge eines Medientitels für den Vergleich mit dem Fenstertitel.</summary>
    private const int MinimumTitleLengthForMatch = 3;

    /// <summary>Verwalter der Wiedergabesitzungen (einmalig angefordert).</summary>
    private GlobalSystemMediaTransportControlsSessionManager? manager;

    /// <summary>True, wenn die Schnittstelle nicht verfügbar ist (dann wird nicht erneut gefragt).</summary>
    private bool isUnavailable;

    /// <summary>Höchstgröße eines Covers aus der Medienschnittstelle.</summary>
    private const int MaximumCoverBytes = 4 * 1024 * 1024;

    /// <summary>
    /// Zeit nach einem Titelwechsel, in der Album und Cover bei jeder Abfrage neu
    /// gelesen werden: Viele Anwendungen (z. B. Spotify) melden zuerst den neuen
    /// Titel und erst einen Moment später das neue Cover.
    /// </summary>
    private static readonly TimeSpan TagSettleTime = TimeSpan.FromSeconds(8);

    /// <summary>Titel, zu dem <see cref="cachedTags"/> gelesen wurden.</summary>
    private TrackTitle? cachedTitle;

    /// <summary>Zuletzt gelesene Zusatzangaben des aktuellen Titels.</summary>
    private TrackTags? cachedTags;

    /// <summary>Zusatzangaben des vorigen Titels (zum Erkennen eines noch nicht aktualisierten Covers).</summary>
    private TrackTags? previousTags;

    /// <summary>Zeit seit dem letzten Titelwechsel.</summary>
    private readonly System.Diagnostics.Stopwatch sinceTitleChange = new();

    /// <summary>
    /// Ermittelt den aktuellen Titel der Quelle.
    /// </summary>
    /// <param name="source">Gewählte Quelle.</param>
    /// <param name="windowTitle">Aktueller Fenstertitel der Quelle (leer beim Systemton).</param>
    /// <returns>Titel oder <c>null</c>, wenn keine passende Sitzung einen Titel meldet.</returns>
    public async Task<TrackTitle?> ReadAsync(AudioSource source, string windowTitle)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (isUnavailable)
        {
            return null;
        }

        try
        {
            manager ??= await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
        }
        catch (Exception ex) when (ex is COMException or UnauthorizedAccessException or InvalidOperationException)
        {
            // Medienschnittstelle nicht verfügbar (z. B. Windows N ohne Media Feature Pack): nicht erneut fragen
            isUnavailable = true;
            return null;
        }

        try
        {
            if (source.IsSystemMix)
            {
                (TrackTitle? currentTitle, GlobalSystemMediaTransportControlsSessionMediaProperties? currentProperties) =
                    await readTitleAsync(manager.GetCurrentSession());
                return await attachTagsAsync(currentTitle, currentProperties);
            }

            string? windowAppId = AppUserModelIds.GetForWindow(source.WindowHandle);
            GlobalSystemMediaTransportControlsSession? bestSession = null;
            GlobalSystemMediaTransportControlsSessionMediaProperties? bestProperties = null;
            TrackTitle? bestTitle = null;
            int bestScore = 0;

            foreach (GlobalSystemMediaTransportControlsSession session in manager.GetSessions())
            {
                int score = scoreByAppId(session.SourceAppUserModelId, windowAppId, source.ProcessName);
                (TrackTitle? title, GlobalSystemMediaTransportControlsSessionMediaProperties? properties) = await readTitleAsync(session);
                if (title is null)
                {
                    continue;
                }

                // Ohne passende App-ID: nur, wenn der Medientitel im Fenstertitel steht
                if (score == 0 && title.Title.Length >= MinimumTitleLengthForMatch
                               && windowTitle.Contains(title.Title, StringComparison.CurrentCultureIgnoreCase))
                {
                    score = 1;
                }

                // Laufende Wiedergabe schlägt angehaltene gleicher Güte
                if (score > 0 && isPlaying(session))
                {
                    score = score * 2 + 1;
                }
                else
                {
                    score *= 2;
                }

                if (score > bestScore)
                {
                    bestScore = score;
                    bestSession = session;
                    bestTitle = title;
                    bestProperties = properties;
                }
            }

            return bestSession is null ? null : await attachTagsAsync(bestTitle, bestProperties);
        }
        catch (Exception ex) when (ex is COMException or UnauthorizedAccessException or InvalidOperationException)
        {
            // Sitzung während der Abfrage beendet o. Ä.: beim nächsten Mal erneut versuchen
            return null;
        }
    }

    /// <summary>
    /// Bewertet, wie gut die App-ID der Sitzung zur Anwendung passt.
    /// </summary>
    /// <param name="sessionAppId">App-ID der Sitzung.</param>
    /// <param name="windowAppId">App-ID des Fensters (oder <c>null</c>).</param>
    /// <param name="processName">Prozessname ohne ".exe".</param>
    /// <returns>3 = gleiche App-ID, 2 = Prozessname passt, 0 = keine Übereinstimmung.</returns>
    private static int scoreByAppId(string? sessionAppId, string? windowAppId, string processName)
    {
        if (string.IsNullOrEmpty(sessionAppId))
        {
            return 0;
        }

        if (windowAppId is not null && sessionAppId.Equals(windowAppId, StringComparison.OrdinalIgnoreCase))
        {
            return 3;
        }

        // Klassische Programme melden die EXE ("Spotify.exe"), Pakete eine App-ID mit dem Namen darin
        string sessionName = sessionAppId.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? sessionAppId[..^4] : sessionAppId;
        return processName.Length > 0
               && (sessionName.Contains(processName, StringComparison.OrdinalIgnoreCase)
                   || processName.Contains(sessionName, StringComparison.OrdinalIgnoreCase))
            ? 2
            : 0;
    }

    /// <summary>
    /// Prüft, ob die Sitzung gerade abspielt.
    /// </summary>
    /// <param name="session">Sitzung.</param>
    /// <returns>True bei laufender Wiedergabe.</returns>
    private static bool isPlaying(GlobalSystemMediaTransportControlsSession session) =>
        session.GetPlaybackInfo()?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;

    /// <summary>
    /// Liest Interpret und Titel einer Sitzung.
    /// </summary>
    /// <param name="session">Sitzung (oder <c>null</c>).</param>
    /// <returns>Titel (oder <c>null</c>, wenn keiner gemeldet wird) und die Medienangaben.</returns>
    private static async Task<(TrackTitle? Title, GlobalSystemMediaTransportControlsSessionMediaProperties? Properties)> readTitleAsync(
        GlobalSystemMediaTransportControlsSession? session)
    {
        if (session is null)
        {
            return (null, null);
        }

        GlobalSystemMediaTransportControlsSessionMediaProperties? properties = await session.TryGetMediaPropertiesAsync();
        string? title = properties?.Title?.Trim();
        if (string.IsNullOrEmpty(title))
        {
            return (null, properties);
        }

        string? artist = properties!.Artist?.Trim();
        return (new TrackTitle(string.IsNullOrEmpty(artist) ? null : artist, title, TrackTitleSource.MediaSession), properties);
    }

    /// <summary>
    /// Ergänzt den Titel um Album, Titelnummer, Genre und Cover der Anwendung.
    /// Gelesen wird nur bei einem neuen Titel; sonst gelten die gemerkten Angaben.
    /// </summary>
    /// <param name="title">Erkannter Titel.</param>
    /// <param name="properties">Medienangaben der Sitzung.</param>
    /// <returns>Titel mit Tags (bzw. unverändert ohne Angaben).</returns>
    private async Task<TrackTitle?> attachTagsAsync(TrackTitle? title,
        GlobalSystemMediaTransportControlsSessionMediaProperties? properties)
    {
        if (title is null || properties is null)
        {
            return title;
        }

        if (title != cachedTitle)
        {
            // Neuer Titel: Angaben des bisherigen merken, neu zu lesen beginnen
            previousTags = cachedTags;
            cachedTitle = title;
            cachedTags = null;
            sinceTitleChange.Restart();
        }

        // Kurz nach dem Wechsel bei jeder Abfrage neu lesen, bis das Cover der Anwendung nachgezogen hat
        if (sinceTitleChange.IsRunning)
        {
            cachedTags = removeStaleCover(await readTagsAsync(properties), previousTags);
            if (sinceTitleChange.Elapsed >= TagSettleTime)
            {
                sinceTitleChange.Stop();
            }
        }

        return cachedTags is null ? title : title with { Tags = cachedTags };
    }

    /// <summary>
    /// Verwirft ein Cover, das noch vom vorigen Titel stammt: gleiches Bild,
    /// aber ein anderes Album (gleiches Album mit gleichem Cover ist dagegen richtig).
    /// </summary>
    /// <param name="tags">Gerade gelesene Angaben.</param>
    /// <param name="previous">Angaben des vorigen Titels.</param>
    /// <returns>Angaben, gegebenenfalls ohne Cover.</returns>
    private static TrackTags? removeStaleCover(TrackTags? tags, TrackTags? previous)
    {
        if (tags?.Cover is not { } cover || previous?.Cover is not { } previousCover
            || !cover.AsSpan().SequenceEqual(previousCover)
            || string.Equals(tags.Album, previous.Album, StringComparison.CurrentCultureIgnoreCase) && tags.Album is not null)
        {
            return tags;
        }

        TrackTags withoutCover = tags with { Cover = null, CoverMimeType = null };
        return withoutCover.IsEmpty ? null : withoutCover;
    }

    /// <summary>
    /// Liest Album, Albuminterpret, Titelnummer, Genre und das Vorschaubild (Cover).
    /// </summary>
    /// <param name="properties">Medienangaben.</param>
    /// <returns>Tags oder <c>null</c>, wenn die Anwendung nichts davon meldet.</returns>
    private static async Task<TrackTags?> readTagsAsync(GlobalSystemMediaTransportControlsSessionMediaProperties properties)
    {
        (byte[]? cover, string? mimeType) = await readCoverAsync(properties);
        var tags = new TrackTags
        {
            Album = emptyToNull(properties.AlbumTitle),
            AlbumArtist = emptyToNull(properties.AlbumArtist),
            TrackNumber = properties.TrackNumber > 0 ? (uint)properties.TrackNumber : null,
            TrackCount = properties.AlbumTrackCount > 0 ? (uint)properties.AlbumTrackCount : null,
            Genre = properties.Genres is { Count: > 0 } genres ? emptyToNull(genres[0]) : null,
            Cover = cover,
            CoverMimeType = mimeType
        };
        return tags.IsEmpty ? null : tags;
    }

    /// <summary>
    /// Liest das Vorschaubild der Wiedergabe (bei Musikdiensten das Albumcover).
    /// </summary>
    /// <param name="properties">Medienangaben.</param>
    /// <returns>Bilddaten und MIME-Typ, oder zweimal <c>null</c>.</returns>
    private static async Task<(byte[]? Cover, string? MimeType)> readCoverAsync(GlobalSystemMediaTransportControlsSessionMediaProperties properties)
    {
        if (properties.Thumbnail is not { } thumbnail)
        {
            return (null, null);
        }

        try
        {
            using Windows.Storage.Streams.IRandomAccessStreamWithContentType stream = await thumbnail.OpenReadAsync();
            if (stream.Size is 0 or > MaximumCoverBytes)
            {
                return (null, null);
            }

            using Stream input = stream.AsStreamForRead();
            using var buffer = new MemoryStream((int)stream.Size);
            await input.CopyToAsync(buffer);
            byte[] image = buffer.ToArray();
            string? mimeType = TrackTags.DetectImageMimeType(image);
            return mimeType is null ? (null, null) : (image, mimeType);
        }
        catch (Exception ex) when (ex is COMException or IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            // Kein Cover verfügbar – Titel und Album genügen
            return (null, null);
        }
    }

    /// <summary>
    /// Wandelt leere Texte in <c>null</c> um.
    /// </summary>
    /// <param name="text">Text.</param>
    /// <returns>Getrimmter Text oder <c>null</c>.</returns>
    private static string? emptyToNull(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
}

/// <summary>
/// Liest die App-ID (System.AppUserModel.ID) eines Fensters. Browser wie
/// Firefox und Chrome setzen sie je Fenster; Windows ordnet darüber
/// Taskleistensymbol und Wiedergabesitzung zu.
/// </summary>
/// <example>
/// <code>
/// string? appId = AppUserModelIds.GetForWindow(windowHandle);   // z. B. "308046B0AF4A39CB" (Firefox)
/// </code>
/// </example>
internal static class AppUserModelIds
{
    /// <summary>VT_LPWSTR.</summary>
    private const ushort VariantTypeWideString = 31;

    /// <summary>IID von IPropertyStore.</summary>
    private static readonly Guid PropertyStoreInterfaceId = new("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99");

    /// <summary>PKEY_AppUserModel_ID.</summary>
    private static readonly PropertyKey AppUserModelIdKey = new(new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"), 5);

    /// <summary>
    /// Liest die App-ID des Fensters.
    /// </summary>
    /// <param name="windowHandle">Fenster.</param>
    /// <returns>App-ID oder <c>null</c>, wenn das Fenster keine eigene setzt.</returns>
    public static string? GetForWindow(IntPtr windowHandle)
    {
        if (windowHandle == IntPtr.Zero)
        {
            return null;
        }

        Guid interfaceId = PropertyStoreInterfaceId;
        if (shGetPropertyStoreForWindow(windowHandle, ref interfaceId, out IPropertyStore? store) < 0 || store is null)
        {
            return null;
        }

        try
        {
            PropertyKey key = AppUserModelIdKey;
            if (store.GetValue(ref key, out PropertyValue value) < 0)
            {
                return null;
            }

            try
            {
                return value.ValueType == VariantTypeWideString && value.Pointer != IntPtr.Zero
                    ? Marshal.PtrToStringUni(value.Pointer)
                    : null;
            }
            finally
            {
                propVariantClear(ref value);
            }
        }
        finally
        {
            Marshal.ReleaseComObject(store);
        }
    }

    /// <summary>Liefert den Eigenschaftsspeicher eines Fensters.</summary>
    [DllImport("shell32.dll", EntryPoint = "SHGetPropertyStoreForWindow")]
    private static extern int shGetPropertyStoreForWindow(IntPtr windowHandle, ref Guid interfaceId,
        [MarshalAs(UnmanagedType.Interface)] out IPropertyStore? store);

    /// <summary>Gibt den Inhalt eines PROPVARIANT frei.</summary>
    [DllImport("ole32.dll", EntryPoint = "PropVariantClear")]
    private static extern int propVariantClear(ref PropertyValue value);

    /// <summary>
    /// PROPERTYKEY.
    /// </summary>
    /// <param name="FormatId">fmtid.</param>
    /// <param name="PropertyId">pid.</param>
    [StructLayout(LayoutKind.Sequential)]
    private readonly record struct PropertyKey(Guid FormatId, int PropertyId);

    /// <summary>
    /// PROPVARIANT (hier nur Typ und Zeiger ausgewertet; Größe wie das Original).
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct PropertyValue
    {
        /// <summary>VARTYPE.</summary>
        public ushort ValueType;

        /// <summary>Reserviert.</summary>
        public ushort FirstReserved;

        /// <summary>Reserviert.</summary>
        public ushort SecondReserved;

        /// <summary>Reserviert.</summary>
        public ushort ThirdReserved;

        /// <summary>Wert bzw. Zeiger (z. B. LPWSTR).</summary>
        public IntPtr Pointer;

        /// <summary>Zweiter Teil der Union (Größe wie PROPVARIANT).</summary>
        public IntPtr Extra;
    }

    /// <summary>
    /// IPropertyStore (nur die benötigten Methoden in Originalreihenfolge).
    /// </summary>
    [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPropertyStore
    {
        /// <summary>Anzahl der Eigenschaften.</summary>
        [PreserveSig]
        int GetCount(out uint count);

        /// <summary>Schlüssel an einer Position.</summary>
        [PreserveSig]
        int GetAt(uint index, out PropertyKey key);

        /// <summary>Wert einer Eigenschaft.</summary>
        [PreserveSig]
        int GetValue(ref PropertyKey key, out PropertyValue value);
    }
}
