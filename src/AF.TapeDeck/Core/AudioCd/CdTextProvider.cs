using System.Buffers.Binary;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace AF.TapeDeck.Core.AudioCd;

/// <summary>
/// Liest den CD-Text direkt von der Disc (offline): Interpret und Titel des
/// Albums sowie der einzelnen Titel, sofern die CD sie enthält.
/// <para>
/// Aufbau: Das Laufwerk liefert über IOCTL_CDROM_READ_TOC_EX Pakete zu je
/// 18 Bytes (Typ, Titelnummer, Folgenummer, Zeichenposition, 12 Zeichen
/// Text, Prüfsumme). Texte eines Typs (0x80 = Titel, 0x81 = Interpret) laufen
/// über die Pakete hinweg und sind mit 0 getrennt; Titel 0 steht für das
/// Album. Ein Tabulator bedeutet "wie beim vorigen Titel". Gelesen wird der
/// erste Sprachblock in ISO-8859-1.
/// </para>
/// </summary>
public sealed class CdTextProvider : ICdInfoProvider
{
    /// <summary>Pakettyp Titel.</summary>
    private const byte PackTitle = 0x80;

    /// <summary>Pakettyp Interpret.</summary>
    private const byte PackPerformer = 0x81;

    /// <summary>Größe eines CD-Text-Pakets.</summary>
    private const int PackSize = 18;

    /// <summary>Kopf der Antwort (Länge + 2 reservierte Bytes).</summary>
    private const int HeaderSize = 4;

    /// <summary>Puffergröße: 8 Sprachblöcke × 256 Pakete reichen für jede CD.</summary>
    private const int BufferSize = HeaderSize + 8 * 256 * PackSize;

    /// <summary>Zeichensatz von CD-Text (Block 0).</summary>
    private static readonly Encoding Latin1 = Encoding.Latin1;

    /// <inheritdoc/>
    public string Name => "CD-Text";

    /// <inheritdoc/>
    public bool IsAvailable => true;

    /// <inheritdoc/>
    public Task<AudioCdMetadata?> LookupAsync(AudioCdInfo cd, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(cd);

        // Gerätezugriff ist blockierend und dauert bei anlaufendem Laufwerk etwas
        return Task.Run(() => read(cd.DriveRoot), cancellationToken);
    }

    /// <summary>
    /// Liest und entschlüsselt den CD-Text.
    /// </summary>
    /// <param name="driveRoot">Laufwerk.</param>
    /// <returns>Die Angaben oder <c>null</c>, wenn die CD keinen CD-Text hat.</returns>
    private static AudioCdMetadata? read(string driveRoot)
    {
        byte[] buffer = new byte[BufferSize];
        int length;

        using (SafeFileHandle device = CdRomNative.OpenDrive(driveRoot))
        {
            // CDROM_READ_TOC_EX: Format (Bits 0–3) = CD-Text, übrige Felder 0
            byte[] request = [CdRomNative.TocFormatCdText, 0, 0, 0];
            if (!CdRomNative.DeviceIoControl(device, CdRomNative.IoctlCdromReadTocEx, request, request.Length,
                    buffer, buffer.Length, out length, IntPtr.Zero))
            {
                return null; // Laufwerk oder CD ohne CD-Text
            }
        }

        if (length < HeaderSize + PackSize)
        {
            return null;
        }

        // Längenangabe (Big Endian) zählt ohne die 2 Längenbytes
        int dataLength = Math.Min(BinaryPrimitives.ReadUInt16BigEndian(buffer) + 2, length);
        Dictionary<int, string> titles = decode(buffer, dataLength, PackTitle);
        Dictionary<int, string> performers = decode(buffer, dataLength, PackPerformer);

        string? album = titles.GetValueOrDefault(0);
        if (string.IsNullOrWhiteSpace(album) && titles.Count == 0)
        {
            return null;
        }

        string? albumArtist = performers.GetValueOrDefault(0);
        var tracks = new List<CdTrackMetadata>();
        foreach ((int number, string title) in titles.OrderBy(static pair => pair.Key))
        {
            if (number == 0 || string.IsNullOrWhiteSpace(title))
            {
                continue;
            }

            string? performer = performers.GetValueOrDefault(number);
            tracks.Add(new CdTrackMetadata(number, title, performer == albumArtist ? null : performer));
        }

        return new AudioCdMetadata(albumArtist, string.IsNullOrWhiteSpace(album) ? "Audio CD" : album, null, tracks);
    }

    /// <summary>
    /// Setzt die Texte eines Pakettyps (nur Sprachblock 0, Einzelbyte-Zeichen) zusammen.
    /// </summary>
    /// <param name="buffer">Antwort des Laufwerks.</param>
    /// <param name="length">Gültige Länge.</param>
    /// <param name="packType">Gesuchter Pakettyp.</param>
    /// <returns>Titelnummer (0 = Album) → Text.</returns>
    private static Dictionary<int, string> decode(byte[] buffer, int length, byte packType)
    {
        var result = new Dictionary<int, string>();
        var text = new List<byte>(64);
        int track = 0;

        for (int offset = HeaderSize; offset + PackSize <= length; offset += PackSize)
        {
            byte type = buffer[offset];
            int blockAndFlags = buffer[offset + 3];
            bool isDoubleByte = (blockAndFlags & 0x80) != 0;
            int block = (blockAndFlags >> 4) & 0x07;
            if (type != packType || block != 0 || isDoubleByte)
            {
                continue;
            }

            // An einer Textgrenze gibt das Paket die Titelnummer des nächsten Textes vor
            if (text.Count == 0)
            {
                track = buffer[offset + 1] & 0x7F;
            }

            for (int index = 0; index < 12; index++)
            {
                byte character = buffer[offset + 4 + index];
                if (character != 0)
                {
                    text.Add(character);
                    continue;
                }

                // Ende eines Textes: speichern, nächster Titel
                if (text.Count > 0 || !result.ContainsKey(track))
                {
                    // Ein einzelner Tabulator bedeutet "wie beim vorigen Titel"
                    string raw = Latin1.GetString(text.ToArray());
                    result[track] = raw == "\t" && result.TryGetValue(track - 1, out string? previous) ? previous : raw.Trim();
                }

                text.Clear();
                track++;

                // Restliche Nullbytes am Paketende sind Füllzeichen
                if (index + 1 < 12 && buffer[offset + 4 + index + 1] == 0)
                {
                    break;
                }
            }
        }

        return result;
    }
}
