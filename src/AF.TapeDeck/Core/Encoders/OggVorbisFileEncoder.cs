using NAudio.Wave;
using OggVorbisEncoder;

namespace AF.TapeDeck.Core.Encoders;

/// <summary>
/// Kodiert 16-Bit-PCM als Ogg Vorbis (*.ogg) mit dem verwalteten Encoder
/// "OggVorbisEncoder" (MIT-Lizenz, Portierung von libvorbis). Variable
/// Bitrate; Qualität 0,6 entspricht etwa 190 kbit/s bei CD-Audio.
/// </summary>
/// <example>
/// <code>
/// using var output = File.Create("track.ogg");
/// OggVorbisFileEncoder.Encode(waveProvider, output, CancellationToken.None);
/// </code>
/// </example>
public static class OggVorbisFileEncoder
{
    /// <summary>Qualität der variablen Bitrate (−0,1 … 1,0).</summary>
    private const float Quality = 0.6f;

    /// <summary>Abtastwerte je Kanal, die pro Durchgang an den Encoder gehen.</summary>
    private const int ChunkSamples = 1024;

    /// <summary>
    /// Kodiert den gesamten Datenstrom.
    /// </summary>
    /// <param name="source">PCM-Quelle (16 Bit).</param>
    /// <param name="output">Ziel.</param>
    /// <param name="cancellationToken">Abbruch.</param>
    /// <exception cref="NotSupportedException">Kein 16-Bit-PCM.</exception>
    public static void Encode(IWaveProvider source, Stream output, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(output);

        WaveFormat format = source.WaveFormat;
        if (format.Encoding != WaveFormatEncoding.Pcm || format.BitsPerSample != 16)
        {
            throw new NotSupportedException("The Ogg Vorbis encoder expects 16-bit PCM.");
        }

        int channels = format.Channels;
        VorbisInfo info = VorbisInfo.InitVariableBitRate(channels, format.SampleRate, Quality);
        var stream = new OggStream(Random.Shared.Next());

        // Drei Kopfpakete: Kodierparameter, Kommentare (Tags folgen später per TagLib), Codebücher
        stream.PacketIn(HeaderPacketBuilder.BuildInfoPacket(info));
        stream.PacketIn(HeaderPacketBuilder.BuildCommentsPacket(new Comments()));
        stream.PacketIn(HeaderPacketBuilder.BuildBooksPacket(info));
        flushPages(stream, output, force: true);

        ProcessingState state = ProcessingState.Create(info);
        byte[] pcm = new byte[ChunkSamples * channels * 2];
        var samples = new float[channels][];
        for (int channel = 0; channel < channels; channel++)
        {
            samples[channel] = new float[ChunkSamples];
        }

        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            int read = readFully(source, pcm);
            int count = read / (channels * 2);
            if (count == 0)
            {
                break;
            }

            // 16-Bit-Ganzzahlen → Gleitkomma −1 … 1, nach Kanälen getrennt
            for (int index = 0; index < count; index++)
            {
                for (int channel = 0; channel < channels; channel++)
                {
                    int offset = (index * channels + channel) * 2;
                    samples[channel][index] = (short)(pcm[offset] | pcm[offset + 1] << 8) / 32768f;
                }
            }

            state.WriteData(samples, count);
            writePackets(state, stream, output);

            if (count < ChunkSamples)
            {
                break;
            }
        }

        state.WriteEndOfStream();
        writePackets(state, stream, output);
        flushPages(stream, output, force: true);
    }

    /// <summary>
    /// Übernimmt fertige Pakete in den Ogg-Datenstrom und schreibt volle Seiten.
    /// </summary>
    private static void writePackets(ProcessingState state, OggStream stream, Stream output)
    {
        while (!stream.Finished && state.PacketOut(out OggPacket packet))
        {
            stream.PacketIn(packet);
            flushPages(stream, output, force: false);
        }
    }

    /// <summary>
    /// Schreibt Ogg-Seiten in die Ausgabe.
    /// </summary>
    private static void flushPages(OggStream stream, Stream output, bool force)
    {
        while (stream.PageOut(out OggPage page, force))
        {
            output.Write(page.Header, 0, page.Header.Length);
            output.Write(page.Body, 0, page.Body.Length);
        }
    }

    /// <summary>
    /// Liest den Puffer so weit wie möglich voll.
    /// </summary>
    private static int readFully(IWaveProvider source, byte[] buffer)
    {
        int total = 0;
        while (total < buffer.Length)
        {
            int read = source.Read(buffer, total, buffer.Length - total);
            if (read <= 0)
            {
                break;
            }

            total += read;
        }

        return total;
    }
}
