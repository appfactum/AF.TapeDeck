using NAudio.MediaFoundation;
using NAudio.Wave;

namespace AF.TapeDeck.Core.Encoders;

/// <summary>
/// Kodiert PCM-Audiodaten (16 Bit) in eine Audiodatei des gewählten Formats:
/// AAC und MP3 mit dem in Windows eingebauten Media-Foundation-Encoder,
/// FLAC (verlustfrei, eigener Encoder) und Ogg Vorbis. Gemeinsame Grundlage
/// für das Umwandeln von CD-Titeln und für Mitschnitte des Recorders.
/// </summary>
/// <example>
/// <code>
/// using var reader = new WaveFileReader(@"C:\Temp\take.wav");
/// AudioFileEncoder.Encode(reader, AudioExportFormat.Mp3, @"C:\Musik\Titel.mp3", progress: null, CancellationToken.None);
/// </code>
/// </example>
public static class AudioFileEncoder
{
    /// <summary>Bitrate für AAC (höchste Stufe des Windows-AAC-Encoders).</summary>
    private const int AacBitRate = 192000;

    /// <summary>Bitrate für MP3.</summary>
    private const int Mp3BitRate = 320000;

    /// <summary>Puffergröße der Ausgabedateien.</summary>
    private const int FileBufferSize = 81920;

    /// <summary>
    /// Liest die Quelle vollständig und schreibt sie im Zielformat nach
    /// <paramref name="path"/> (die Datei wird ersetzt). Tags schreibt der Aufrufer.
    /// </summary>
    /// <param name="source">PCM-Quelle (16 Bit, 1–2 Kanäle).</param>
    /// <param name="format">Zielformat.</param>
    /// <param name="path">Zieldatei.</param>
    /// <param name="progress">Fortschritt 0..1 (optional).</param>
    /// <param name="cancellationToken">Abbruch.</param>
    public static void Encode(WaveStream source, AudioExportFormat format, string path, Action<double>? progress,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        // Media Foundation sicher starten (mehrfacher Aufruf ist unschädlich)
        if (format is AudioExportFormat.Aac or AudioExportFormat.Mp3)
        {
            MediaFoundationApi.Startup();
        }

        var input = new ProgressWaveProvider(source, progress, cancellationToken);
        switch (format)
        {
            case AudioExportFormat.Mp3:
                MediaFoundationEncoder.EncodeToMp3(input, path, Mp3BitRate);
                break;

            case AudioExportFormat.Flac:
                using (var output = new FileStream(path, FileMode.Create, FileAccess.ReadWrite, FileShare.None, FileBufferSize))
                {
                    FlacEncoder.Encode(input, output, cancellationToken);
                }

                break;

            case AudioExportFormat.OggVorbis:
                using (var output = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None, FileBufferSize))
                {
                    OggVorbisFileEncoder.Encode(input, output, cancellationToken);
                }

                break;

            default:
                MediaFoundationEncoder.EncodeToAac(input, path, AacBitRate);
                break;
        }
    }

    /// <summary>
    /// Reicht die Audiodaten an den Encoder durch, meldet den Fortschritt und
    /// bricht bei Bedarf ab (der Encoder ruft <see cref="Read"/> fortlaufend auf).
    /// </summary>
    /// <param name="source">Datenquelle.</param>
    /// <param name="progress">Fortschritt 0..1.</param>
    /// <param name="cancellationToken">Abbruch.</param>
    private sealed class ProgressWaveProvider(WaveStream source, Action<double>? progress, CancellationToken cancellationToken) : IWaveProvider
    {
        /// <summary>Fortschrittsmeldung höchstens je Prozentpunkt.</summary>
        private const double ReportStep = 0.01;

        /// <summary>Zuletzt gemeldeter Fortschritt.</summary>
        private double lastReported;

        /// <inheritdoc/>
        public WaveFormat WaveFormat => source.WaveFormat;

        /// <summary>
        /// Liest Audiodaten von der Quelle.
        /// </summary>
        /// <param name="buffer">Zielpuffer.</param>
        /// <param name="offset">Startposition.</param>
        /// <param name="count">Anzahl Bytes.</param>
        /// <returns>Gelesene Bytes (0 am Ende).</returns>
        public int Read(byte[] buffer, int offset, int count)
        {
            cancellationToken.ThrowIfCancellationRequested();
            int read = source.Read(buffer, offset, count);

            if (progress is not null && source.Length > 0)
            {
                double fraction = (double)source.Position / source.Length;
                if (fraction - lastReported >= ReportStep || read == 0)
                {
                    lastReported = fraction;
                    progress(fraction);
                }
            }

            return read;
        }
    }
}
