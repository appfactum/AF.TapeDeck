using System.Buffers;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AF.TapeDeck.Core.AudioCd;
using AF.TapeDeck.Core.Encoders;
using AF.TapeDeck.Core.Songs;

namespace AF.TapeDeck.Core.Playlists;

/// <summary>
/// Fortschritt einer Aufnahme.
/// </summary>
/// <param name="TrackNumber">Nummer des aktuellen Titels (ab 1).</param>
/// <param name="TrackCount">Anzahl aller Titel.</param>
/// <param name="Title">Titel des aktuellen Songs.</param>
/// <param name="Fraction">Gesamtfortschritt 0..1.</param>
public sealed record TapeRecordingProgress(int TrackNumber, int TrackCount, string Title, double Fraction);

/// <summary>
/// Tape-Paket (*.tape): ein komplettes Mixtape in einer Datei – Titelliste
/// und alle Musikdateien – zum Weitergeben an andere Benutzer.
/// <para>
/// Aufbau: 32 Byte Dateikopf (Kennung, Version, zufällige Nonce), dahinter ein
/// ZIP-Archiv mit "mixtape.json" und den Titeln (unkomprimiert gespeichert,
/// da Audiodaten bereits komprimiert sind). Das ZIP ist mit AES im
/// Counter-Modus verschlüsselt, daher lässt es sich nicht mit ZIP-Programmen
/// öffnen, aber vom Player gezielt titelweise lesen.
/// </para>
/// <para>
/// Wiedergabe: Es wird nie etwas auf den Datenträger extrahiert. Der jeweils
/// benötigte Titel wird vollständig in einen MemoryStream entpackt; die
/// Beschriftung kommt aus der Titelliste, ohne Titel zu entpacken.
/// </para>
/// <para>
/// Hinweis zum Schutz: Der Schlüssel ist im Player hinterlegt, damit jeder
/// Empfänger das Tape abspielen kann. Das verhindert das Öffnen mit
/// Standardwerkzeugen, ist aber kein Kopierschutz gegen gezielte Analyse.
/// </para>
/// </summary>
public sealed class MixtapePackage : IDisposable
{
    /// <summary>Dateierweiterung von Tape-Paketen.</summary>
    public const string Extension = ".tape";

    /// <summary>Kennung am Dateianfang.</summary>
    // Bewusst unverändert seit dem Vorgänger "Simple Audio Player" (Kompatibilität bestehender Tapes)
    private static readonly byte[] Magic = "SAP-TAPE"u8.ToArray();

    /// <summary>Aktuelle Version des Dateiformats.</summary>
    private const ushort CurrentFileVersion = 1;

    /// <summary>Länge der Nonce in Bytes.</summary>
    private const int NonceLength = 16;

    /// <summary>Länge des Dateikopfs: Kennung (8) + Version (2) + reserviert (6) + Nonce (16).</summary>
    private const int HeaderLength = 32;

    /// <summary>Name der Titelliste im Paket.</summary>
    private const string ManifestEntryName = "mixtape.json";

    /// <summary>Formatkennung der Titelliste.</summary>
    // Bewusst unverändert seit dem Vorgänger "Simple Audio Player" (Kompatibilität bestehender Tapes)
    private const string ManifestFormatId = "SimpleAudioPlayer.Tape";

    /// <summary>Größe des Kopierpuffers bei der Aufnahme.</summary>
    private const int CopyBufferSize = 81920;

    /// <summary>Abstand der Fortschrittsmeldungen innerhalb eines Titels.</summary>
    private const long ProgressInterval = 1024 * 1024;

    /// <summary>
    /// Im Player hinterlegter Schlüssel (256 Bit). Jedes Tape nutzt zusätzlich
    /// eine eigene zufällige Nonce, sodass sich nie zwei Schlüsselströme gleichen.
    /// </summary>
    private static readonly byte[] MasterKey =
    [
        0x5A, 0x7C, 0x13, 0xE4, 0x9B, 0x22, 0x6F, 0xD1, 0x48, 0xA3, 0x0E, 0x77, 0xC5, 0x3B, 0x91, 0x2D,
        0xF0, 0x64, 0xB8, 0x1A, 0x8D, 0x55, 0xEC, 0x07, 0x3E, 0xC9, 0x72, 0xA6, 0x19, 0xDB, 0x40, 0x8F
    ];

    /// <summary>Synchronisiert das Entpacken (ZipArchive und Dateiposition sind nicht threadsicher).</summary>
    private readonly Lock sync = new();

    private readonly ZipArchive archive;
    private bool disposed;

    /// <summary>
    /// Erstellt das Paketobjekt für ein geöffnetes Archiv.
    /// </summary>
    /// <param name="filePath">Pfad der Paketdatei.</param>
    /// <param name="archive">Geöffnetes (entschlüsselndes) Archiv.</param>
    /// <param name="manifest">Titelliste.</param>
    private MixtapePackage(string filePath, ZipArchive archive, TapeManifest manifest)
    {
        FilePath = filePath;
        this.archive = archive;
        Name = string.IsNullOrWhiteSpace(manifest.Name) ? Path.GetFileNameWithoutExtension(filePath) : manifest.Name;

        var songs = new List<Song>(manifest.Tracks?.Count ?? 0);
        foreach (TapeTrack track in manifest.Tracks ?? Array.Empty<TapeTrack>())
        {
            // Virtueller Pfad: Paket + Originaldateiname (bestimmt Format und Anzeige)
            string virtualPath = Path.Combine(filePath, Path.GetFileName(track.FileName));
            TimeSpan? duration = track.DurationSeconds is double seconds and > 0 ? TimeSpan.FromSeconds(seconds) : null;
            var content = new PackagedSongContent(this, track.Entry, new SongMetadata(track.Title, track.Album, track.Artist, duration));

            if (Song.TryCreate(virtualPath, content, out Song? song))
            {
                songs.Add(song);
            }
            else
            {
                SkippedCount++;
            }
        }

        Songs = songs;
    }

    /// <summary>Pfad der Paketdatei.</summary>
    public string FilePath { get; }

    /// <summary>Name des Mixtapes.</summary>
    public string Name { get; }

    /// <summary>Alle Titel des Pakets in Mixtape-Reihenfolge (Inhalt nur im Speicher).</summary>
    public IReadOnlyList<Song> Songs { get; }

    /// <summary>Anzahl der Titel in einem nicht unterstützten Format.</summary>
    public int SkippedCount { get; }

    /// <summary>
    /// Prüft anhand der Erweiterung, ob es sich um ein Tape-Paket handelt.
    /// </summary>
    /// <param name="filePath">Zu prüfender Pfad.</param>
    /// <returns>True bei *.tape.</returns>
    public static bool IsPackage(string filePath) =>
        Path.GetExtension(filePath).Equals(Extension, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Öffnet ein Tape-Paket zum Abspielen. Die Datei bleibt geöffnet, bis das
    /// Paket entsorgt wird (Löschen und Überschreiben bleiben dabei möglich).
    /// </summary>
    /// <param name="filePath">Pfad der Paketdatei.</param>
    /// <returns>Das geöffnete Paket.</returns>
    /// <exception cref="InvalidDataException">Die Datei ist kein (intaktes) Tape.</exception>
    /// <exception cref="NotSupportedException">Die Datei stammt aus einer neueren Programmversion.</exception>
    public static MixtapePackage Open(string filePath)
    {
        string fullPath = Path.GetFullPath(filePath);
        string fileName = Path.GetFileName(fullPath);

        var file = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, 81920, FileOptions.RandomAccess);
        ZipArchive? archive = null;
        try
        {
            byte[] nonce = readHeader(file, fileName);
            var cipher = new CounterModeStream(file, HeaderLength, MasterKey, nonce);

            try
            {
                archive = new ZipArchive(cipher, ZipArchiveMode.Read, leaveOpen: false);
            }
            catch (InvalidDataException ex)
            {
                cipher.Dispose();
                throw new InvalidDataException($"\"{fileName}\" is damaged.", ex);
            }

            TapeManifest manifest = readManifest(archive, fileName);
            return new MixtapePackage(fullPath, archive, manifest);
        }
        catch
        {
            archive?.Dispose();
            file.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Nimmt die Titel als Tape-Paket auf: kopiert jede Musikdatei unverändert
    /// (verlustfrei, inklusive Tags und Cover) in das verschlüsselte Archiv;
    /// Titel einer Audio-CD werden von der CD gelesen und im gewählten Format
    /// (AAC, MP3, FLAC oder Ogg Vorbis) gespeichert (<see cref="CdTrackEncoder"/>). Dazu kommt die Titelliste. Geschrieben wird in eine temporäre Datei, die
    /// erst nach Erfolg das Ziel ersetzt. Blockierend – aus einer GUI per
    /// Task.Run aufrufen.
    /// </summary>
    /// <param name="songs">Aufzunehmende Titel (Dateien, Titel anderer Tapes oder einer Audio-CD).</param>
    /// <param name="name">Name des Mixtapes.</param>
    /// <param name="cdFormat">Format, in das Titel einer Audio-CD umgewandelt werden.</param>
    /// <param name="filePath">Zieldatei.</param>
    /// <param name="progress">Optionaler Fortschrittsempfänger.</param>
    /// <param name="cancellationToken">Abbruch.</param>
    public static void Record(IReadOnlyList<Song> songs, string name, string filePath,
        IProgress<TapeRecordingProgress>? progress = null, CancellationToken cancellationToken = default,
        AudioExportFormat cdFormat = AudioExportFormat.Aac)
    {
        ArgumentNullException.ThrowIfNull(songs);
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);

        string fullPath = Path.GetFullPath(filePath);
        string temporaryPath = fullPath + ".tmp";
        byte[] nonce = RandomNumberGenerator.GetBytes(NonceLength);

        try
        {
            using (var file = new FileStream(temporaryPath, FileMode.Create, FileAccess.ReadWrite, FileShare.None, 81920))
            {
                writeHeader(file, nonce);
                using var cipher = new CounterModeStream(file, HeaderLength, MasterKey, nonce, leaveOpen: true);
                using var archive = new ZipArchive(cipher, ZipArchiveMode.Create, leaveOpen: true);

                var tracks = new List<TapeTrack>(songs.Count);
                byte[] buffer = ArrayPool<byte>.Shared.Rent(CopyBufferSize);
                try
                {
                    for (int index = 0; index < songs.Count; index++)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        Song song = songs[index];
                        SongMetadata metadata = song.Metadata;
                        progress?.Report(new TapeRecordingProgress(index + 1, songs.Count, song.Title, (double)index / songs.Count));

                        // CD-Titel liegen nicht als Datei vor: sie werden von der CD gelesen und nach AAC umgewandelt
                        bool fromAudioCd = song is SongCdTrack;
                        string fileName = fromAudioCd ? TrackFileNames.Create(index, song.Title, cdFormat.GetExtension()) : song.FileName;
                        string entryName = $"tracks/{index + 1:000}{Path.GetExtension(fileName).ToLowerInvariant()}";
                        ZipArchiveEntry entry = archive.CreateEntry(entryName, CompressionLevel.NoCompression);

                        if (fromAudioCd)
                        {
                            encodeCdTrack(song, cdFormat, entry, index, songs.Count, progress, cancellationToken);
                        }
                        else
                        {
                            copyTrack(song, entry, buffer, index, songs.Count, progress, cancellationToken);
                        }

                        tracks.Add(new TapeTrack(entryName, fileName, metadata.Artist, metadata.Title, metadata.Album, metadata.Duration?.TotalSeconds));
                    }
                }
                finally
                {
                    ArrayPool<byte>.Shared.Return(buffer);
                }

                ZipArchiveEntry manifestEntry = archive.CreateEntry(ManifestEntryName, CompressionLevel.Optimal);
                using (Stream manifestStream = manifestEntry.Open())
                {
                    JsonSerializer.Serialize(manifestStream,
                        new TapeManifest(ManifestFormatId, 1, name, tracks), MixtapeJsonContext.Default.TapeManifest);
                }
            }

            File.Move(temporaryPath, fullPath, overwrite: true);
            progress?.Report(new TapeRecordingProgress(songs.Count, songs.Count, string.Empty, 1.0));
        }
        catch
        {
            tryDelete(temporaryPath);
            throw;
        }
    }

    /// <summary>
    /// Schließt das Paket (laufende Titel im Speicher spielen weiter).
    /// </summary>
    public void Dispose()
    {
        lock (sync)
        {
            if (disposed)
            {
                return;
            }

            disposed = true;
            archive.Dispose();
        }
    }

    /// <summary>
    /// Entpackt einen Titel vollständig in den Speicher.
    /// </summary>
    /// <param name="entryName">Name des Eintrags im Archiv.</param>
    /// <returns>Speicherstrom am Anfang.</returns>
    internal MemoryStream ExtractToMemory(string entryName)
    {
        lock (sync)
        {
            ObjectDisposedException.ThrowIf(disposed, this);

            ZipArchiveEntry entry = archive.GetEntry(entryName)
                                    ?? throw new InvalidDataException($"Track \"{entryName}\" is missing from the tape.");
            var memory = new MemoryStream(checked((int)entry.Length));
            using (Stream source = entry.Open())
            {
                source.CopyTo(memory);
            }

            memory.Position = 0;
            return memory;
        }
    }

    /// <summary>
    /// Liest einen CD-Titel von der Audio-CD, wandelt ihn in AAC um und
    /// schreibt ihn in den Archiveintrag; meldet den Fortschritt.
    /// </summary>
    private static void encodeCdTrack(Song song, AudioExportFormat format, ZipArchiveEntry entry, int index, int count,
        IProgress<TapeRecordingProgress>? progress, CancellationToken cancellationToken)
    {
        using Stream target = entry.Open();
        Action<double>? report = progress is null
            ? null
            : fraction => progress.Report(new TapeRecordingProgress(index + 1, count, song.Title, (index + fraction) / count));
        CdTrackEncoder.EncodeToStream(song, format, target, index + 1, count, report, cancellationToken);
    }

    /// <summary>
    /// Kopiert einen Titel in einen Archiveintrag und meldet den Fortschritt.
    /// </summary>
    private static void copyTrack(Song song, ZipArchiveEntry entry, byte[] buffer, int index, int count,
        IProgress<TapeRecordingProgress>? progress, CancellationToken cancellationToken)
    {
        using Stream source = song.OpenContentStream();
        using Stream target = entry.Open();

        long total = source.CanSeek ? source.Length : 0;
        long copied = 0;
        long nextReport = ProgressInterval;
        int read;

        while ((read = source.Read(buffer, 0, buffer.Length)) > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            target.Write(buffer, 0, read);
            copied += read;

            if (progress is not null && total > 0 && copied >= nextReport)
            {
                nextReport += ProgressInterval;
                progress.Report(new TapeRecordingProgress(index + 1, count, song.Title, (index + (double)copied / total) / count));
            }
        }
    }

    /// <summary>
    /// Schreibt den Dateikopf.
    /// </summary>
    private static void writeHeader(Stream stream, byte[] nonce)
    {
        Span<byte> header = stackalloc byte[HeaderLength];
        header.Clear();
        Magic.CopyTo(header);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(header[8..], CurrentFileVersion);
        nonce.CopyTo(header[16..]);
        stream.Write(header);
    }

    /// <summary>
    /// Liest und prüft den Dateikopf.
    /// </summary>
    /// <returns>Die Nonce der Datei.</returns>
    private static byte[] readHeader(Stream stream, string fileName)
    {
        Span<byte> header = stackalloc byte[HeaderLength];
        if (stream.ReadAtLeast(header, HeaderLength, throwOnEndOfStream: false) < HeaderLength
            || !header[..Magic.Length].SequenceEqual(Magic))
        {
            throw new InvalidDataException($"\"{fileName}\" is not an AF.TAPEDECK tape.");
        }

        ushort version = System.Buffers.Binary.BinaryPrimitives.ReadUInt16LittleEndian(header[8..]);
        if (version > CurrentFileVersion)
        {
            throw new NotSupportedException($"\"{fileName}\" was created by a newer version of the player (format {version}).");
        }

        return header[16..].ToArray();
    }

    /// <summary>
    /// Liest und prüft die Titelliste.
    /// </summary>
    private static TapeManifest readManifest(ZipArchive archive, string fileName)
    {
        ZipArchiveEntry entry = archive.GetEntry(ManifestEntryName)
                                ?? throw new InvalidDataException($"\"{fileName}\" contains no track list.");
        try
        {
            using Stream stream = entry.Open();
            TapeManifest? manifest = JsonSerializer.Deserialize(stream, MixtapeJsonContext.Default.TapeManifest);
            return manifest is not null && manifest.Format == ManifestFormatId
                ? manifest
                : throw new InvalidDataException($"\"{fileName}\" contains an invalid track list.");
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException($"\"{fileName}\" contains an invalid track list.", ex);
        }
    }

    /// <summary>
    /// Löscht eine Datei, ohne bei Fehlern abzubrechen.
    /// </summary>
    private static void tryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Aufräumen ist "best effort"
        }
    }

    /// <summary>
    /// Inhaltsquelle eines Paket-Titels: entpackt bei Bedarf in den Speicher
    /// und liefert die gespeicherten Metadaten ohne Entpacken.
    /// </summary>
    /// <param name="package">Zugehöriges Paket.</param>
    /// <param name="entryName">Name des Eintrags im Archiv.</param>
    /// <param name="metadata">Gespeicherte Metadaten.</param>
    private sealed class PackagedSongContent(MixtapePackage package, string entryName, SongMetadata metadata) : SongContent
    {
        /// <inheritdoc/>
        public override Stream OpenRead() => package.ExtractToMemory(entryName);

        /// <inheritdoc/>
        public override SongMetadata? Metadata => metadata;
    }
}

/// <summary>
/// Titelliste eines Tape-Pakets (mixtape.json im Archiv).
/// </summary>
/// <param name="Format">Formatkennung.</param>
/// <param name="Version">Formatversion.</param>
/// <param name="Name">Name des Mixtapes.</param>
/// <param name="Tracks">Titel in Wiedergabe-Reihenfolge.</param>
internal sealed record TapeManifest(string Format, int Version, string? Name, IReadOnlyList<TapeTrack>? Tracks);

/// <summary>
/// Ein Titel im Tape-Paket.
/// </summary>
/// <param name="Entry">Name des Eintrags im Archiv.</param>
/// <param name="FileName">Originaldateiname (bestimmt das Format).</param>
/// <param name="Artist">Interpret.</param>
/// <param name="Title">Titel.</param>
/// <param name="Album">Album.</param>
/// <param name="DurationSeconds">Laufzeit in Sekunden (fehlt bei älteren Tapes).</param>
internal sealed record TapeTrack(string Entry, string FileName, string? Artist, string? Title, string? Album, double? DurationSeconds = null);
