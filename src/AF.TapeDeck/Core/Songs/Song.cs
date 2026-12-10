using System.Diagnostics.CodeAnalysis;
using NAudio.Wave;

namespace AF.TapeDeck.Core.Songs;

/// <summary>
/// Abstrakte Basis für einen abspielbaren Titel. Jedes Dateiformat liefert
/// eine eigene Ableitung, die den passenden Decoder erzeugt
/// (<see cref="CreateReader"/>). Instanzen entstehen über die Fabrikmethoden
/// <see cref="Create"/> bzw. <see cref="TryCreate(string, out Song?)"/>.
/// <para>
/// Der Inhalt stammt entweder aus der Datei unter <see cref="FilePath"/> oder
/// – bei Titeln aus einem Tape-Paket – aus einer <see cref="SongContent"/>-Quelle
/// im Speicher. In diesem Fall ist <see cref="FilePath"/> ein virtueller Pfad
/// (Paket + Originaldateiname), der nur der Anzeige und Formaterkennung dient.
/// </para>
/// <para>
/// Metadaten werden lazy beim ersten Zugriff gelesen, threadsicher genau
/// einmal, und danach im Speicher gehalten. Für große Playlists lassen sie sich
/// mit <see cref="PreloadMetadata"/> parallel im Hintergrund vorladen.
/// </para>
/// </summary>
public abstract class Song
{
    /// <summary>Zuordnung Dateierweiterung → Fabrik der passenden Ableitung.</summary>
    private static readonly Dictionary<string, Func<string, SongContent?, Song>> Factories = new(StringComparer.OrdinalIgnoreCase)
    {
        [".mp3"] = static (path, content) => new SongMP3(path, content),
        [".flac"] = static (path, content) => new SongFlac(path, content),
        [".aac"] = static (path, content) => new SongAac(path, content),
        [".m4a"] = static (path, content) => new SongAac(path, content),
        [".ogg"] = static (path, content) => new SongOgg(path, content),
        // Titel einer Audio-CD (Windows zeigt sie als "TrackNN.cda" im Laufwerk an)
        [".cda"] = static (path, content) => new SongCdTrack(path, content)
    };

    /// <summary>Höchstzahl paralleler Lesevorgänge beim Vorladen (I/O-gebunden; schont Festplatten).</summary>
    private static readonly int MaxPreloadParallelism = Math.Clamp(Environment.ProcessorCount, 1, 4);

    /// <summary>
    /// Lazy gelesene Metadaten. ExecutionAndPublication garantiert, dass die
    /// Quelle auch bei gleichzeitigem Zugriff mehrerer Threads nur einmal
    /// gelesen wird.
    /// </summary>
    private readonly Lazy<SongMetadata> metadata;

    /// <summary>
    /// Nachträglich ersetzte Metadaten (z. B. Titelnamen einer Audio-CD aus dem
    /// Internet) oder <c>null</c>. Hat Vorrang vor den gelesenen Metadaten.
    /// </summary>
    private SongMetadata? replacedMetadata;

    /// <summary>
    /// Initialisiert den Titel.
    /// </summary>
    /// <param name="filePath">Pfad zur Audiodatei (bei Paket-Titeln virtuell).</param>
    /// <param name="content">Inhaltsquelle im Speicher oder <c>null</c> für eine echte Datei.</param>
    protected Song(string filePath, SongContent? content = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        FilePath = Path.GetFullPath(filePath);
        Content = content;
        metadata = new Lazy<SongMetadata>(ReadMetadata, LazyThreadSafetyMode.ExecutionAndPublication);
    }

    /// <summary>Vollständiger Pfad zur Audiodatei (bei Paket-Titeln virtuell).</summary>
    public string FilePath { get; }

    /// <summary>Dateiname inklusive Erweiterung.</summary>
    public string FileName => Path.GetFileName(FilePath);

    /// <summary>True, wenn der Titel aus einem Paket stammt und nur im Speicher vorliegt.</summary>
    public bool IsPackaged => Content is not null;

    /// <summary>Bezeichnung des Dateiformats, z. B. "MP3".</summary>
    public abstract string FormatName { get; }

    /// <summary>
    /// Alle Metadaten des Titels. Der erste Zugriff liest die Tags
    /// (blockierend, typischerweise wenige Millisekunden). Paket-Titel
    /// liefern die gespeicherten Angaben ohne Entpacken.
    /// </summary>
    public SongMetadata Metadata => Volatile.Read(ref replacedMetadata) ?? metadata.Value;

    /// <summary>
    /// Titel des Songs laut Tag; fehlt dieser, der Dateiname ohne Erweiterung.
    /// </summary>
    public string Title => Metadata.Title ?? Path.GetFileNameWithoutExtension(FilePath);

    /// <summary>Albumname laut Tag oder <c>null</c>.</summary>
    public string? Album => Metadata.Album;

    /// <summary>Name des Interpreten laut Tag oder <c>null</c>.</summary>
    public string? Artist => Metadata.Artist;

    /// <summary>True, sobald die Metadaten gelesen wurden.</summary>
    public bool IsMetadataLoaded => Volatile.Read(ref replacedMetadata) is not null || metadata.IsValueCreated;

    /// <summary>
    /// Anzeigetext "Interpret – Titel". Blockiert nie: Solange die Metadaten
    /// noch nicht geladen sind, wird der Dateiname geliefert.
    /// </summary>
    public string DisplayName
    {
        get
        {
            if (!IsMetadataLoaded)
            {
                return Path.GetFileNameWithoutExtension(FilePath);
            }

            return Artist is null ? Title : $"{Artist} – {Title}";
        }
    }

    /// <summary>Alle unterstützten Dateierweiterungen (mit Punkt, z. B. ".mp3").</summary>
    public static IReadOnlyCollection<string> SupportedExtensions => Factories.Keys;

    /// <summary>Inhaltsquelle im Speicher oder <c>null</c> für eine echte Datei.</summary>
    protected SongContent? Content { get; }

    /// <summary>
    /// Prüft anhand der Erweiterung, ob eine Datei unterstützt wird.
    /// </summary>
    /// <param name="filePath">Zu prüfender Pfad.</param>
    /// <returns>True, wenn ein passender Song-Typ existiert.</returns>
    public static bool IsSupported(string filePath) => Factories.ContainsKey(Path.GetExtension(filePath));

    /// <summary>
    /// Erzeugt den passenden Song-Typ für die Datei.
    /// </summary>
    /// <param name="filePath">Pfad zur Audiodatei.</param>
    /// <returns>Der erzeugte Titel.</returns>
    /// <exception cref="NotSupportedException">Das Format wird nicht unterstützt.</exception>
    public static Song Create(string filePath) =>
        TryCreate(filePath, out Song? song)
            ? song
            : throw new NotSupportedException($"The file format '{Path.GetExtension(filePath)}' is not supported.");

    /// <summary>
    /// Versucht, den passenden Song-Typ für eine Datei zu erzeugen.
    /// </summary>
    /// <param name="filePath">Pfad zur Audiodatei.</param>
    /// <param name="song">Bei Erfolg der erzeugte Titel.</param>
    /// <returns>True, wenn das Format unterstützt wird.</returns>
    public static bool TryCreate(string filePath, [NotNullWhen(true)] out Song? song) =>
        TryCreate(filePath, null, out song);

    /// <summary>
    /// Versucht, den passenden Song-Typ zu erzeugen – wahlweise mit einer
    /// Inhaltsquelle im Speicher (Format wird an der Erweiterung des Pfads erkannt).
    /// </summary>
    /// <param name="filePath">(Virtueller) Pfad mit Originaldateinamen.</param>
    /// <param name="content">Inhaltsquelle oder <c>null</c> für eine echte Datei.</param>
    /// <param name="song">Bei Erfolg der erzeugte Titel.</param>
    /// <returns>True, wenn das Format unterstützt wird.</returns>
    public static bool TryCreate(string filePath, SongContent? content, [NotNullWhen(true)] out Song? song)
    {
        if (Factories.TryGetValue(Path.GetExtension(filePath), out Func<string, SongContent?, Song>? factory))
        {
            song = factory(filePath, content);
            return true;
        }

        song = null;
        return false;
    }

    /// <summary>
    /// Lädt die Metadaten mehrerer Titel parallel vor (blockierend; aus
    /// einer GUI daher per Task.Run aufrufen). Bereits geladene Titel werden
    /// übersprungen.
    /// </summary>
    /// <param name="songs">Vorzuladende Titel.</param>
    /// <param name="cancellationToken">Ermöglicht den Abbruch.</param>
    public static void PreloadMetadata(IEnumerable<Song> songs, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(songs);

        var options = new ParallelOptions
        {
            MaxDegreeOfParallelism = MaxPreloadParallelism,
            CancellationToken = cancellationToken
        };

        Parallel.ForEach(songs.Where(static song => !song.IsMetadataLoaded), options, static song => _ = song.Metadata);
    }

    /// <summary>
    /// Öffnet den Inhalt des Titels zum Lesen: die Datei bzw. – bei
    /// Paket-Titeln – einen Speicherstrom. Der Aufrufer muss ihn entsorgen.
    /// </summary>
    /// <returns>Lesbarer Strom mit dem vollständigen Dateiinhalt.</returns>
    public Stream OpenContentStream() =>
        Content?.OpenRead()
        ?? new FileStream(FilePath, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, FileOptions.SequentialScan);

    /// <summary>
    /// Öffnet einen Decoder für den Titel (Datei-Streaming bzw. aus dem
    /// Speicher). Der Aufrufer muss ihn entsorgen.
    /// </summary>
    /// <returns>Der geöffnete Decoder.</returns>
    public abstract WaveStream CreateReader();

    /// <summary>
    /// Liest das eingebettete Album-Cover als Rohdaten (JPEG/PNG); bevorzugt
    /// wird das "FrontCover". Bewusst nicht zwischengespeichert. Fehler führen
    /// zu <c>null</c> statt zu einer Exception.
    /// </summary>
    /// <returns>Bilddaten oder <c>null</c>, wenn kein Cover vorhanden ist.</returns>
    public virtual byte[]? LoadAlbumArt()
    {
        try
        {
            using TagLib.File tagFile = openTagFile(out Stream? contentStream);
            using Stream? ownedStream = contentStream;

            TagLib.IPicture[] pictures = tagFile.Tag.Pictures;
            if (pictures.Length == 0)
            {
                return null;
            }

            TagLib.IPicture picture = Array.Find(pictures, static p => p.Type == TagLib.PictureType.FrontCover)
                                      ?? pictures[0];
            return picture.Data.Data;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// Ersetzt die Metadaten nachträglich (threadsicher), z. B. wenn die
    /// Titelnamen einer Audio-CD aus dem Internet eintreffen.
    /// </summary>
    /// <param name="newMetadata">Neue Metadaten.</param>
    protected void ReplaceMetadata(SongMetadata newMetadata) =>
        Volatile.Write(ref replacedMetadata, newMetadata ?? throw new ArgumentNullException(nameof(newMetadata)));

    /// <summary>
    /// Liefert den Anzeigetext (nicht blockierend).
    /// </summary>
    /// <returns>Siehe <see cref="DisplayName"/>.</returns>
    public override string ToString() => DisplayName;

    /// <summary>
    /// Liest die Metadaten samt Laufzeit: bei Paket-Titeln aus der
    /// gespeicherten Titelliste (ohne Entpacken), sonst per TagLibSharp aus
    /// Tags und Audio-Kopf. Enthält die Titelliste eines älteren Tapes noch
    /// keine Laufzeit, wird nur diese einmalig aus dem Inhalt ermittelt.
    /// Fehler führen zu <see cref="SongMetadata.Empty"/> bzw. den gespeicherten Angaben.
    /// </summary>
    /// <returns>Die gelesenen Metadaten.</returns>
    protected virtual SongMetadata ReadMetadata()
    {
        SongMetadata? storedMetadata = Content?.Metadata;
        if (storedMetadata is { Duration: not null })
        {
            return storedMetadata;
        }

        try
        {
            using TagLib.File tagFile = openTagFile(out Stream? contentStream);
            using Stream? ownedStream = contentStream;

            // Laufzeit aus dem Audio-Kopf (TimeSpan.Zero = unbekannt)
            TimeSpan? duration = tagFile.Properties?.Duration is { } length && length > TimeSpan.Zero ? length : null;
            if (storedMetadata is not null)
            {
                return storedMetadata with { Duration = duration };
            }

            TagLib.Tag tag = tagFile.Tag;
            return new SongMetadata(
                Title: normalize(tag.Title),
                Album: normalize(tag.Album),
                Artist: normalize(tag.JoinedPerformers) ?? normalize(tag.JoinedAlbumArtists),
                Duration: duration);
        }
        catch
        {
            return storedMetadata ?? SongMetadata.Empty;
        }
    }

    /// <summary>
    /// Öffnet den Titel zum Lesen der Tags und der Laufzeit (ReadStyle.Average
    /// liest nur den Audio-Kopf, z. B. Xing/VBRI-Header bzw. FLAC-STREAMINFO,
    /// und dekodiert nichts). Bei Paket-Titeln liest TagLib aus
    /// einem Speicherstrom, der über <paramref name="contentStream"/> an den
    /// Aufrufer zurückgegeben wird und von ihm zu entsorgen ist.
    /// </summary>
    /// <param name="contentStream">Geöffneter Speicherstrom oder <c>null</c>.</param>
    /// <returns>Die geöffnete Tag-Datei.</returns>
    private TagLib.File openTagFile(out Stream? contentStream)
    {
        if (Content is null)
        {
            contentStream = null;
            return TagLib.File.Create(FilePath, TagLib.ReadStyle.Average);
        }

        contentStream = Content.OpenRead();
        return TagLib.File.Create(new StreamFileAbstraction(FileName, contentStream), TagLib.ReadStyle.Average);
    }

    /// <summary>
    /// Wandelt leere Angaben in <c>null</c> um und entfernt Leerraum.
    /// </summary>
    /// <param name="value">Rohwert aus dem Tag.</param>
    /// <returns>Bereinigter Wert oder <c>null</c>.</returns>
    private static string? normalize(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
