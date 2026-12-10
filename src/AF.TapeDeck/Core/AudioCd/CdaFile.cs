using System.Buffers.Binary;

namespace AF.TapeDeck.Core.AudioCd;

/// <summary>
/// Inhalt einer *.cda-Datei. Windows stellt jeden Titel einer Audio-CD als
/// kleine Datei "TrackNN.cda" (44 Bytes, RIFF/CDDA) im Stammverzeichnis des
/// Laufwerks dar; sie enthält keine Audiodaten, sondern nur die Lage des
/// Titels auf der CD (erster Sektor und Länge in Sektoren, 75 Sektoren = 1 s).
/// </summary>
/// <param name="DriveRoot">Stammverzeichnis des Laufwerks, z. B. "D:\".</param>
/// <param name="TrackNumber">Titelnummer auf der CD.</param>
/// <param name="StartSector">Erster Sektor des Titels (LBA).</param>
/// <param name="SectorCount">Länge des Titels in Sektoren.</param>
public sealed record CdaFile(string DriveRoot, int TrackNumber, uint StartSector, uint SectorCount)
{
    /// <summary>Sektoren je Sekunde Audio (Red Book).</summary>
    public const int SectorsPerSecond = 75;

    /// <summary>Größe einer *.cda-Datei in Bytes.</summary>
    private const int FileSize = 44;

    /// <summary>Laufzeit des Titels.</summary>
    public TimeSpan Duration => TimeSpan.FromSeconds((double)SectorCount / SectorsPerSecond);

    /// <summary>
    /// Liest eine *.cda-Datei.
    /// </summary>
    /// <param name="filePath">Pfad, z. B. "D:\Track03.cda".</param>
    /// <returns>Lage des Titels auf der CD.</returns>
    /// <exception cref="InvalidDataException">Die Datei ist keine gültige *.cda-Datei.</exception>
    /// <example><c>CdaFile track = CdaFile.Read(@"D:\Track01.cda");</c></example>
    public static CdaFile Read(string filePath)
    {
        Span<byte> data = stackalloc byte[FileSize];
        using (var stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read, 1))
        {
            stream.ReadExactly(data);
        }

        // Aufbau: "RIFF" <Größe> "CDDA" "fmt " <24> <Version> <Titel> <Seriennr.> <Start-LBA> <Länge> …
        if (!data[..4].SequenceEqual("RIFF"u8) || !data[8..12].SequenceEqual("CDDA"u8))
        {
            throw new InvalidDataException($"\"{Path.GetFileName(filePath)}\" is not an audio CD track.");
        }

        return new CdaFile(
            Path.GetPathRoot(Path.GetFullPath(filePath)) ?? filePath,
            BinaryPrimitives.ReadUInt16LittleEndian(data[22..]),
            BinaryPrimitives.ReadUInt32LittleEndian(data[28..]),
            BinaryPrimitives.ReadUInt32LittleEndian(data[32..]));
    }
}
