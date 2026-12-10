using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace AF.TapeDeck.Core.AudioCd;

/// <summary>
/// Windows-Funktionen für den direkten Zugriff auf ein CD-Laufwerk
/// (Rohsektoren lesen, CD-Text lesen). Lesezugriff genügt – keine
/// Administratorrechte nötig.
/// </summary>
internal static class CdRomNative
{
    /// <summary>Lesezugriff.</summary>
    public const uint GenericRead = 0x80000000;

    /// <summary>Gemeinsames Lesen erlauben.</summary>
    public const uint FileShareRead = 0x1;

    /// <summary>Gemeinsames Schreiben erlauben.</summary>
    public const uint FileShareWrite = 0x2;

    /// <summary>Nur vorhandenes Gerät öffnen.</summary>
    public const uint OpenExisting = 3;

    /// <summary>IOCTL_CDROM_RAW_READ: Audiosektoren roh lesen.</summary>
    public const uint IoctlCdromRawRead = 0x0002403E;

    /// <summary>IOCTL_CDROM_READ_TOC_EX: erweitertes Inhaltsverzeichnis (u. a. CD-Text).</summary>
    public const uint IoctlCdromReadTocEx = 0x00024054;

    /// <summary>TRACK_MODE_TYPE.CDDA (Audio).</summary>
    public const int TrackModeCdda = 2;

    /// <summary>CDROM_READ_TOC_EX_FORMAT_CDTEXT.</summary>
    public const byte TocFormatCdText = 0x05;

    /// <summary>RAW_READ_INFO: Startposition (in 2048-Byte-Einheiten), Sektorzahl, Spurtyp.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct RawReadInfo
    {
        /// <summary>Startposition in Bytes (LBA × 2048).</summary>
        public long DiskOffset;

        /// <summary>Anzahl zu lesender Sektoren.</summary>
        public uint SectorCount;

        /// <summary>Spurtyp (CDDA).</summary>
        public int TrackMode;
    }

    /// <summary>
    /// Öffnet ein CD-Laufwerk zum Lesen.
    /// </summary>
    /// <param name="driveRoot">Stammverzeichnis, z. B. "D:\".</param>
    /// <returns>Geöffnetes Gerät (vom Aufrufer zu entsorgen).</returns>
    /// <exception cref="IOException">Das Laufwerk lässt sich nicht öffnen.</exception>
    public static SafeFileHandle OpenDrive(string driveRoot)
    {
        // Gerätepfad "\\.\D:"
        string devicePath = @"\\.\" + driveRoot.TrimEnd('\\');
        SafeFileHandle device = CreateFileW(devicePath, GenericRead, FileShareRead | FileShareWrite,
            IntPtr.Zero, OpenExisting, 0, IntPtr.Zero);
        if (device.IsInvalid)
        {
            int error = Marshal.GetLastWin32Error();
            device.Dispose();
            throw new IOException($"The CD drive {driveRoot} could not be opened: {new Win32Exception(error).Message}");
        }

        return device;
    }

    /// <summary>Öffnet ein Gerät.</summary>
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    public static extern SafeFileHandle CreateFileW(string fileName, uint desiredAccess, uint shareMode,
        IntPtr securityAttributes, uint creationDisposition, uint flagsAndAttributes, IntPtr templateFile);

    /// <summary>Steuerbefehl mit RAW_READ_INFO als Eingabe.</summary>
    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool DeviceIoControl(SafeFileHandle device, uint ioControlCode, ref RawReadInfo inBuffer, int inBufferSize,
        [Out] byte[] outBuffer, int outBufferSize, out int bytesReturned, IntPtr overlapped);

    /// <summary>Steuerbefehl mit Byte-Puffer als Eingabe.</summary>
    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool DeviceIoControl(SafeFileHandle device, uint ioControlCode, byte[] inBuffer, int inBufferSize,
        [Out] byte[] outBuffer, int outBufferSize, out int bytesReturned, IntPtr overlapped);
}
