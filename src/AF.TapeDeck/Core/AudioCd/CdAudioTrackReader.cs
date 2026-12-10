using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using NAudio.Wave;

namespace AF.TapeDeck.Core.AudioCd;

/// <summary>
/// Liest einen Titel einer Audio-CD direkt vom Laufwerk ("Digital Audio
/// Extraction") und liefert ihn als PCM-Datenstrom (44,1 kHz, 16 Bit,
/// Stereo – das Format der Audio-CD). Gelesen werden Rohsektoren zu je
/// 2352 Bytes über IOCTL_CDROM_RAW_READ; dafür sind keine
/// Administratorrechte nötig. Es werden immer mehrere Sektoren am Stück
/// gelesen und gepuffert, damit das Laufwerk gleichmäßig liest.
/// </summary>
/// <example>
/// <code>
/// CdaFile track = CdaFile.Read(@"D:\Track01.cda");
/// using var reader = new CdAudioTrackReader(track);
/// using var output = new WaveOutEvent();
/// output.Init(reader);
/// output.Play();
/// </code>
/// </example>
public sealed class CdAudioTrackReader : WaveStream
{
    /// <summary>Bytes je Audiosektor.</summary>
    public const int SectorSize = 2352;

    /// <summary>Sektoren je Lesezugriff (≈ 0,27 s Audio; unter der üblichen Übertragungsgrenze der Laufwerke).</summary>
    private const int SectorsPerRead = 20;

    /// <summary>Logische Sektorgröße, in der IOCTL_CDROM_RAW_READ die Startposition erwartet.</summary>
    private const long LogicalSectorSize = 2048;

    /// <summary>Wiederholungen bei Lesefehlern (Kratzer, Laufwerk läuft an).</summary>
    private const int ReadRetries = 3;

    /// <summary>Format der Audio-CD.</summary>
    private static readonly WaveFormat CdFormat = new(44100, 16, 2);

    /// <summary>Geöffnetes Laufwerk.</summary>
    private readonly SafeFileHandle device;

    /// <summary>Erster Sektor des Titels auf der CD.</summary>
    private readonly long startSector;

    /// <summary>Länge des Titels in Sektoren.</summary>
    private readonly long sectorCount;

    /// <summary>Lesepuffer für <see cref="SectorsPerRead"/> Sektoren.</summary>
    private readonly byte[] sectorBuffer = new byte[SectorSize * SectorsPerRead];

    /// <summary>Erster gepufferter Sektor (relativ zum Titel) oder -1.</summary>
    private long bufferedFirstSector = -1;

    /// <summary>Anzahl gepufferter Sektoren.</summary>
    private int bufferedSectorCount;

    /// <summary>
    /// Öffnet einen Titel einer Audio-CD.
    /// </summary>
    /// <param name="track">Lage des Titels (aus der *.cda-Datei).</param>
    /// <exception cref="IOException">Das Laufwerk lässt sich nicht öffnen.</exception>
    public CdAudioTrackReader(CdaFile track)
    {
        ArgumentNullException.ThrowIfNull(track);
        startSector = track.StartSector;
        sectorCount = track.SectorCount;

        device = CdRomNative.OpenDrive(track.DriveRoot);
    }

    /// <inheritdoc/>
    public override WaveFormat WaveFormat => CdFormat;

    /// <inheritdoc/>
    public override long Length => sectorCount * SectorSize;

    /// <summary>Leseposition in Bytes (wird auf ganze Abtastwerte ausgerichtet).</summary>
    public override long Position
    {
        get;
        set => field = Math.Clamp(value - value % CdFormat.BlockAlign, 0, Length);
    }

    /// <summary>
    /// Liefert PCM-Daten ab der aktuellen Position.
    /// </summary>
    /// <param name="buffer">Zielpuffer.</param>
    /// <param name="offset">Startposition im Zielpuffer.</param>
    /// <param name="count">Gewünschte Anzahl Bytes.</param>
    /// <returns>Gelieferte Bytes (0 am Titelende).</returns>
    public override int Read(byte[] buffer, int offset, int count)
    {
        int total = 0;
        while (total < count && Position < Length)
        {
            long sector = Position / SectorSize;
            ensureBuffered(sector);

            int bufferOffset = (int)((sector - bufferedFirstSector) * SectorSize + Position % SectorSize);
            int available = bufferedSectorCount * SectorSize - bufferOffset;
            int chunk = (int)Math.Min(Math.Min(count - total, available), Length - Position);

            Buffer.BlockCopy(sectorBuffer, bufferOffset, buffer, offset + total, chunk);
            total += chunk;
            Position += chunk;
        }

        return total;
    }

    /// <summary>
    /// Gibt das Laufwerk frei.
    /// </summary>
    /// <param name="disposing">True beim expliziten Freigeben.</param>
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            device.Dispose();
        }

        base.Dispose(disposing);
    }

    /// <summary>
    /// Sorgt dafür, dass der Sektor im Puffer liegt (liest sonst den nächsten Block).
    /// </summary>
    /// <param name="sector">Sektor relativ zum Titelanfang.</param>
    private void ensureBuffered(long sector)
    {
        if (bufferedFirstSector >= 0 && sector >= bufferedFirstSector && sector < bufferedFirstSector + bufferedSectorCount)
        {
            return;
        }

        int count = (int)Math.Min(SectorsPerRead, sectorCount - sector);
        readSectors(startSector + sector, count);
        bufferedFirstSector = sector;
        bufferedSectorCount = count;
    }

    /// <summary>
    /// Liest Rohsektoren vom Laufwerk, bei Fehlern mit Wiederholung.
    /// </summary>
    /// <param name="absoluteSector">Erster Sektor auf der CD (LBA).</param>
    /// <param name="count">Anzahl Sektoren.</param>
    /// <exception cref="IOException">Der Sektor ist auch nach Wiederholungen nicht lesbar (z. B. CD entnommen).</exception>
    private void readSectors(long absoluteSector, int count)
    {
        var request = new CdRomNative.RawReadInfo
        {
            DiskOffset = absoluteSector * LogicalSectorSize,
            SectorCount = (uint)count,
            TrackMode = CdRomNative.TrackModeCdda
        };

        int error = 0;
        for (int attempt = 0; attempt < ReadRetries; attempt++)
        {
            if (CdRomNative.DeviceIoControl(device, CdRomNative.IoctlCdromRawRead, ref request, Marshal.SizeOf<CdRomNative.RawReadInfo>(),
                    sectorBuffer, count * SectorSize, out _, IntPtr.Zero))
            {
                return;
            }

            error = Marshal.GetLastWin32Error();
        }

        throw new IOException($"The audio CD could not be read: {new Win32Exception(error).Message}");
    }
}
