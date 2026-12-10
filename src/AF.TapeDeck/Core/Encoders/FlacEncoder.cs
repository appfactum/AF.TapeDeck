using System.Buffers.Binary;
using System.Security.Cryptography;
using NAudio.Wave;

namespace AF.TapeDeck.Core.Encoders;

/// <summary>
/// Schlanker, verlustfreier FLAC-Encoder (ohne Fremdbibliothek) für PCM mit
/// 16 Bit und 1–2 Kanälen, z. B. Audio-CDs (44,1 kHz, Stereo).
/// <para>
/// Verfahren: Blöcke zu 4096 Abtastwerten; je Block die günstigste
/// Kanalkodierung (links/rechts, links/Seite, rechts/Seite, Mitte/Seite), je
/// Kanal das günstigste Teilframe (konstant, unverändert oder feste
/// Vorhersage der Ordnung 0–4) und für den Rest eine Rice-Kodierung mit
/// optimaler Aufteilung (Partitionsordnung 0–8). Die Kostenschätzung läuft in
/// linearer Zeit; das Ergebnis ist bitgenau dekodierbar (geprüft gegen libFLAC).
/// STREAMINFO enthält Länge, Framegrößen und die MD5-Prüfsumme der Audiodaten.
/// </para>
/// </summary>
/// <example>
/// <code>
/// using var output = File.Create("track.flac");
/// FlacEncoder.Encode(waveProvider, output, CancellationToken.None);
/// </code>
/// </example>
public static class FlacEncoder
{
    /// <summary>Abtastwerte je Block.</summary>
    private const int BlockSize = 4096;

    /// <summary>Höchste Partitionsordnung der Rice-Kodierung (4096 >> 8 = 16 Werte je Partition).</summary>
    private const int MaxPartitionOrder = 8;

    /// <summary>Höchster Rice-Parameter (15 wäre die Escape-Kennung).</summary>
    private const int MaxRiceParameter = 14;

    /// <summary>Höchste Ordnung der festen Vorhersage.</summary>
    private const int MaxFixedOrder = 4;

    /// <summary>Länge des STREAMINFO-Blocks.</summary>
    private const int StreamInfoLength = 34;

    /// <summary>CRC-8-Tabelle (Polynom 0x07) für Frame-Köpfe.</summary>
    private static readonly byte[] Crc8Table = createCrc8Table();

    /// <summary>CRC-16-Tabelle (Polynom 0x8005) für ganze Frames.</summary>
    private static readonly ushort[] Crc16Table = createCrc16Table();

    /// <summary>
    /// Kodiert den gesamten Datenstrom als FLAC-Datei.
    /// </summary>
    /// <param name="source">PCM-Quelle (16 Bit, 1 oder 2 Kanäle).</param>
    /// <param name="output">Ziel; muss beschreib- und positionierbar sein (STREAMINFO wird am Ende ergänzt).</param>
    /// <param name="cancellationToken">Abbruch.</param>
    /// <exception cref="NotSupportedException">Format wird nicht unterstützt.</exception>
    public static void Encode(IWaveProvider source, Stream output, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(output);

        WaveFormat format = source.WaveFormat;
        if (format.Encoding != WaveFormatEncoding.Pcm || format.BitsPerSample != 16 || format.Channels is < 1 or > 2)
        {
            throw new NotSupportedException("The FLAC encoder supports 16-bit PCM with one or two channels.");
        }

        if (!output.CanSeek)
        {
            throw new NotSupportedException("The FLAC output stream must be seekable.");
        }

        int channels = format.Channels;
        int bytesPerFrame = 2 * channels;

        // Kennung und STREAMINFO-Platzhalter (letzter Metadatenblock, Typ 0, Länge 34)
        output.Write("fLaC"u8);
        output.Write([0x80, 0x00, 0x00, StreamInfoLength]);
        long streamInfoPosition = output.Position;
        output.Write(new byte[StreamInfoLength]);

        byte[] pcm = new byte[BlockSize * bytesPerFrame];
        var samples = new int[channels][];
        for (int channel = 0; channel < channels; channel++)
        {
            samples[channel] = new int[BlockSize];
        }

        var work = new Workspace();
        using var md5 = IncrementalHash.CreateHash(HashAlgorithmName.MD5);
        long totalSamples = 0;
        int frameNumber = 0;
        int minFrameSize = int.MaxValue;
        int maxFrameSize = 0;

        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            int byteCount = readBlock(source, pcm);
            int count = byteCount / bytesPerFrame;
            if (count == 0)
            {
                break;
            }

            md5.AppendData(pcm, 0, count * bytesPerFrame);
            for (int index = 0; index < count; index++)
            {
                for (int channel = 0; channel < channels; channel++)
                {
                    samples[channel][index] = BinaryPrimitives.ReadInt16LittleEndian(pcm.AsSpan((index * channels + channel) * 2));
                }
            }

            int frameSize = writeFrame(output, samples, count, frameNumber, format.SampleRate, work);
            minFrameSize = Math.Min(minFrameSize, frameSize);
            maxFrameSize = Math.Max(maxFrameSize, frameSize);
            totalSamples += count;
            frameNumber++;

            if (count < BlockSize)
            {
                break;
            }
        }

        // STREAMINFO ergänzen
        var info = new BitWriter(StreamInfoLength);
        info.Write(BlockSize, 16);
        info.Write(BlockSize, 16);
        info.Write(frameNumber == 0 ? 0u : (uint)minFrameSize, 24);
        info.Write((uint)maxFrameSize, 24);
        info.Write((uint)format.SampleRate, 20);
        info.Write((uint)(channels - 1), 3);
        info.Write(15, 5);
        info.Write((uint)(totalSamples >> 32), 4);
        info.Write((uint)totalSamples, 32);
        byte[] streamInfo = new byte[StreamInfoLength];
        info.CopyTo(streamInfo);
        md5.GetHashAndReset().CopyTo(streamInfo, StreamInfoLength - 16);

        long endPosition = output.Position;
        output.Position = streamInfoPosition;
        output.Write(streamInfo);
        output.Position = endPosition;
    }

    /// <summary>
    /// Liest einen vollen Block (oder den Rest) aus der Quelle.
    /// </summary>
    private static int readBlock(IWaveProvider source, byte[] buffer)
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

    /// <summary>
    /// Kodiert und schreibt einen Frame.
    /// </summary>
    /// <returns>Größe des Frames in Bytes.</returns>
    private static int writeFrame(Stream output, int[][] samples, int count, int frameNumber, int sampleRate, Workspace work)
    {
        BitWriter writer = work.Writer;
        writer.Reset();

        // Kanalkodierung wählen
        int channelAssignment;
        SubframePlan first;
        SubframePlan second = default;
        int[] firstSamples;
        int[] secondSamples = [];
        int firstBits = 16;
        int secondBits = 16;

        if (samples.Length == 1)
        {
            channelAssignment = 0;
            firstSamples = samples[0];
            first = planSubframe(firstSamples, count, 16, work.Plans[0]);
        }
        else
        {
            int[] left = samples[0];
            int[] right = samples[1];
            int[] side = work.Side;
            int[] mid = work.Mid;
            for (int index = 0; index < count; index++)
            {
                side[index] = left[index] - right[index];
                mid[index] = (left[index] + right[index]) >> 1;
            }

            SubframePlan leftPlan = planSubframe(left, count, 16, work.Plans[0]);
            SubframePlan rightPlan = planSubframe(right, count, 16, work.Plans[1]);
            SubframePlan sidePlan = planSubframe(side, count, 17, work.Plans[2]);
            SubframePlan midPlan = planSubframe(mid, count, 16, work.Plans[3]);

            long independent = leftPlan.Bits + rightPlan.Bits;
            long leftSide = leftPlan.Bits + sidePlan.Bits;
            long rightSide = sidePlan.Bits + rightPlan.Bits;
            long midSide = midPlan.Bits + sidePlan.Bits;
            long best = Math.Min(Math.Min(independent, leftSide), Math.Min(rightSide, midSide));

            if (best == independent)
            {
                (channelAssignment, first, firstSamples, firstBits, second, secondSamples, secondBits) = (1, leftPlan, left, 16, rightPlan, right, 16);
            }
            else if (best == leftSide)
            {
                (channelAssignment, first, firstSamples, firstBits, second, secondSamples, secondBits) = (8, leftPlan, left, 16, sidePlan, side, 17);
            }
            else if (best == rightSide)
            {
                (channelAssignment, first, firstSamples, firstBits, second, secondSamples, secondBits) = (9, sidePlan, side, 17, rightPlan, right, 16);
            }
            else
            {
                (channelAssignment, first, firstSamples, firstBits, second, secondSamples, secondBits) = (10, midPlan, mid, 16, sidePlan, side, 17);
            }
        }

        // Frame-Kopf: Sync 0xFFF8 (feste Blockgröße), Blockgröße, Abtastrate, Kanäle, 16 Bit, Framenummer, CRC-8
        int blockSizeCode = count == BlockSize ? 12 : 7;
        writer.Write(0xFFF8, 16);
        writer.Write((uint)blockSizeCode, 4);
        writer.Write((uint)sampleRateCode(sampleRate), 4);
        writer.Write((uint)channelAssignment, 4);
        writer.Write(4, 3);
        writer.Write(0, 1);
        writeUtf8Number(writer, (uint)frameNumber);
        if (blockSizeCode == 7)
        {
            writer.Write((uint)(count - 1), 16);
        }

        // Abtastrate am Kopfende, falls sie keinen eigenen Code hat
        switch (sampleRateCode(sampleRate))
        {
            case 12:
                writer.Write((uint)(sampleRate / 1000), 8);
                break;
            case 13:
                writer.Write((uint)sampleRate, 16);
                break;
            case 14:
                writer.Write((uint)(sampleRate / 10), 16);
                break;
        }

        writer.Write(crc8(writer.Buffer, writer.ByteLength), 8);

        // Teilframes
        writeSubframe(writer, firstSamples, count, firstBits, first);
        if (samples.Length == 2)
        {
            writeSubframe(writer, secondSamples, count, secondBits, second);
        }

        // Abschluss: auf Byte auffüllen, CRC-16 über den ganzen Frame
        writer.AlignToByte();
        writer.Write(crc16(writer.Buffer, writer.ByteLength), 16);

        output.Write(writer.Buffer, 0, writer.ByteLength);
        return writer.ByteLength;
    }

    /// <summary>
    /// Bestimmt das günstigste Teilframe für einen Kanal.
    /// </summary>
    private static SubframePlan planSubframe(int[] samples, int count, int bitsPerSample, PlanBuffers buffers)
    {
        // Konstanter Kanal (z. B. Stille)
        bool constant = true;
        for (int index = 1; index < count && constant; index++)
        {
            constant = samples[index] == samples[0];
        }

        if (constant)
        {
            return new SubframePlan(SubframeType.Constant, 0, 0, 8 + bitsPerSample, buffers);
        }

        var best = new SubframePlan(SubframeType.Verbatim, 0, 0, 8 + (long)count * bitsPerSample, buffers);
        for (int order = 0; order <= MaxFixedOrder && order < count; order++)
        {
            int[] residual = buffers.Residuals[order];
            computeResidual(samples, count, order, residual);
            (long residualBits, int partitionOrder) = planResidual(residual, count, order, buffers.Parameters[order]);
            long bits = 8 + (long)order * bitsPerSample + residualBits;
            if (bits < best.Bits)
            {
                best = new SubframePlan(SubframeType.Fixed, order, partitionOrder, bits, buffers);
            }
        }

        return best;
    }

    /// <summary>
    /// Berechnet den Vorhersagefehler der festen Vorhersage (Index ab <paramref name="order"/>).
    /// </summary>
    private static void computeResidual(int[] x, int count, int order, int[] residual)
    {
        switch (order)
        {
            case 0:
                Array.Copy(x, residual, count);
                break;
            case 1:
                for (int i = 1; i < count; i++)
                {
                    residual[i] = x[i] - x[i - 1];
                }

                break;
            case 2:
                for (int i = 2; i < count; i++)
                {
                    residual[i] = x[i] - 2 * x[i - 1] + x[i - 2];
                }

                break;
            case 3:
                for (int i = 3; i < count; i++)
                {
                    residual[i] = x[i] - 3 * x[i - 1] + 3 * x[i - 2] - x[i - 3];
                }

                break;
            default:
                for (int i = 4; i < count; i++)
                {
                    residual[i] = x[i] - 4 * x[i - 1] + 6 * x[i - 2] - 4 * x[i - 3] + x[i - 4];
                }

                break;
        }
    }

    /// <summary>
    /// Wählt Partitionsordnung und Rice-Parameter je Partition (lineare
    /// Kostenschätzung über Summen der Beträge).
    /// </summary>
    /// <returns>Geschätzte Bits und gewählte Partitionsordnung; die Parameter stehen in <paramref name="parameters"/>.</returns>
    private static (long Bits, int PartitionOrder) planResidual(int[] residual, int count, int order, int[] parameters)
    {
        // Summen der gefalteten Werte je feinster Partition
        int maxOrder = 0;
        while (maxOrder < MaxPartitionOrder && count % (1 << (maxOrder + 1)) == 0 && (count >> (maxOrder + 1)) > order)
        {
            maxOrder++;
        }

        Span<ulong> sums = stackalloc ulong[1 << MaxPartitionOrder];
        int finestCount = 1 << maxOrder;
        int finestSize = count >> maxOrder;
        for (int partition = 0; partition < finestCount; partition++)
        {
            int start = partition == 0 ? order : partition * finestSize;
            int end = (partition + 1) * finestSize;
            ulong sum = 0;
            for (int i = start; i < end; i++)
            {
                sum += zigzag(residual[i]);
            }

            sums[partition] = sum;
        }

        long bestBits = long.MaxValue;
        int bestOrder = 0;
        Span<int> candidate = stackalloc int[1 << MaxPartitionOrder];

        for (int partitionOrder = maxOrder; partitionOrder >= 0; partitionOrder--)
        {
            int partitions = 1 << partitionOrder;
            int size = count >> partitionOrder;
            long bits = 6;
            for (int partition = 0; partition < partitions; partition++)
            {
                int n = size - (partition == 0 ? order : 0);
                (long partitionBits, int parameter) = bestRiceParameter(sums[partition], n);
                bits += 4 + partitionBits;
                candidate[partition] = parameter;
            }

            if (bits < bestBits)
            {
                bestBits = bits;
                bestOrder = partitionOrder;
                candidate[..partitions].CopyTo(parameters);
            }

            // Summen für die nächstgröbere Ordnung zusammenfassen
            for (int partition = 0; partition < partitions / 2; partition++)
            {
                sums[partition] = sums[2 * partition] + sums[2 * partition + 1];
            }
        }

        return (bestBits, bestOrder);
    }

    /// <summary>
    /// Schätzt die Kosten aller Rice-Parameter und liefert den günstigsten.
    /// </summary>
    private static (long Bits, int Parameter) bestRiceParameter(ulong sum, int count)
    {
        long bestBits = long.MaxValue;
        int bestParameter = 0;
        for (int parameter = 0; parameter <= MaxRiceParameter; parameter++)
        {
            long bits = (long)count * (parameter + 1) + (long)(sum >> parameter);
            if (bits < bestBits)
            {
                bestBits = bits;
                bestParameter = parameter;
            }
        }

        return (bestBits, bestParameter);
    }

    /// <summary>
    /// Schreibt ein Teilframe gemäß Plan.
    /// </summary>
    private static void writeSubframe(BitWriter writer, int[] samples, int count, int bitsPerSample, SubframePlan plan)
    {
        switch (plan.Type)
        {
            case SubframeType.Constant:
                writer.Write(0, 8); // Füllbit, Typ 000000, keine "wasted bits"
                writer.WriteSigned(samples[0], bitsPerSample);
                return;

            case SubframeType.Verbatim:
                writer.Write(0b0000_0010, 8); // Typ 000001
                for (int index = 0; index < count; index++)
                {
                    writer.WriteSigned(samples[index], bitsPerSample);
                }

                return;
        }

        int order = plan.Order;
        writer.Write((uint)((0b001000 | order) << 1), 8); // Typ 001xxx
        for (int index = 0; index < order; index++)
        {
            writer.WriteSigned(samples[index], bitsPerSample);
        }

        // Rest: Rice-Kodierung mit 4-Bit-Parametern
        int[] residual = plan.Buffers.Residuals[order];
        int[] parameters = plan.Buffers.Parameters[order];


        int partitionOrder = plan.PartitionOrder;
        int partitions = 1 << partitionOrder;
        int size = count >> partitionOrder;
        writer.Write(0, 2);
        writer.Write((uint)partitionOrder, 4);

        // Rest und Parameter stammen aus der Planung (je Ordnung eigene Puffer)
        for (int partition = 0; partition < partitions; partition++)
        {
            int start = partition == 0 ? order : partition * size;
            int end = (partition + 1) * size;
            int parameter = parameters[partition];
            writer.Write((uint)parameter, 4);
            for (int i = start; i < end; i++)
            {
                uint value = zigzag(residual[i]);
                writer.WriteUnary(value >> parameter);
                if (parameter > 0)
                {
                    writer.Write(value & ((1u << parameter) - 1), parameter);
                }
            }
        }
    }

    /// <summary>
    /// Faltet einen vorzeichenbehafteten Wert auf nicht negative Zahlen (0, -1, 1, -2 … → 0, 1, 2, 3 …).
    /// </summary>
    private static uint zigzag(int value) => (uint)((value << 1) ^ (value >> 31));

    /// <summary>
    /// Kennung der Abtastrate im Frame-Kopf (häufige Raten direkt, sonst kHz in 8 Bit).
    /// </summary>
    private static int sampleRateCode(int sampleRate) => sampleRate switch
    {
        88200 => 1,
        176400 => 2,
        192000 => 3,
        8000 => 4,
        16000 => 5,
        22050 => 6,
        24000 => 7,
        32000 => 8,
        44100 => 9,
        48000 => 10,
        96000 => 11,
        _ when sampleRate % 1000 == 0 && sampleRate <= 255000 => 12,  // 8 Bit, kHz
        _ when sampleRate <= 65535 => 13,                             // 16 Bit, Hz
        _ when sampleRate % 10 == 0 && sampleRate <= 655350 => 14,    // 16 Bit, Zehner-Hz
        _ => 0                                                        // aus STREAMINFO
    };

    /// <summary>
    /// Schreibt die Framenummer in UTF-8-ähnlicher Kodierung.
    /// </summary>
    private static void writeUtf8Number(BitWriter writer, uint value)
    {
        if (value < 0x80)
        {
            writer.Write(value, 8);
            return;
        }

        int bytes = value < 0x800 ? 2 : value < 0x10000 ? 3 : value < 0x200000 ? 4 : value < 0x4000000 ? 5 : 6;
        uint first = (0xFFu << (8 - bytes)) & 0xFF;
        writer.Write(first | (value >> (6 * (bytes - 1))), 8);
        for (int index = bytes - 2; index >= 0; index--)
        {
            writer.Write(0x80 | ((value >> (6 * index)) & 0x3F), 8);
        }
    }

    /// <summary>
    /// CRC-8 (Polynom 0x07) über die ersten Bytes.
    /// </summary>
    private static uint crc8(byte[] data, int length)
    {
        byte crc = 0;
        for (int index = 0; index < length; index++)
        {
            crc = Crc8Table[crc ^ data[index]];
        }

        return crc;
    }

    /// <summary>
    /// CRC-16 (Polynom 0x8005) über die ersten Bytes.
    /// </summary>
    private static uint crc16(byte[] data, int length)
    {
        ushort crc = 0;
        for (int index = 0; index < length; index++)
        {
            crc = (ushort)((crc << 8) ^ Crc16Table[(crc >> 8) ^ data[index]]);
        }

        return crc;
    }

    /// <summary>
    /// Erzeugt die CRC-8-Tabelle.
    /// </summary>
    private static byte[] createCrc8Table()
    {
        var table = new byte[256];
        for (int index = 0; index < 256; index++)
        {
            int crc = index;
            for (int bit = 0; bit < 8; bit++)
            {
                crc = (crc & 0x80) != 0 ? ((crc << 1) ^ 0x07) & 0xFF : (crc << 1) & 0xFF;
            }

            table[index] = (byte)crc;
        }

        return table;
    }

    /// <summary>
    /// Erzeugt die CRC-16-Tabelle.
    /// </summary>
    private static ushort[] createCrc16Table()
    {
        var table = new ushort[256];
        for (int index = 0; index < 256; index++)
        {
            int crc = index << 8;
            for (int bit = 0; bit < 8; bit++)
            {
                crc = (crc & 0x8000) != 0 ? ((crc << 1) ^ 0x8005) & 0xFFFF : (crc << 1) & 0xFFFF;
            }

            table[index] = (ushort)crc;
        }

        return table;
    }

    /// <summary>Art eines Teilframes.</summary>
    private enum SubframeType
    {
        /// <summary>Alle Werte gleich.</summary>
        Constant,

        /// <summary>Werte unverändert.</summary>
        Verbatim,

        /// <summary>Feste Vorhersage mit Rice-kodiertem Rest.</summary>
        Fixed
    }

    /// <summary>
    /// Plan für ein Teilframe: Typ, Vorhersageordnung, Partitionsordnung und geschätzte Bits.
    /// </summary>
    private readonly record struct SubframePlan(SubframeType Type, int Order, int PartitionOrder, long Bits, PlanBuffers Buffers);

    /// <summary>
    /// Wiederverwendete Puffer je Kanal (keine Allokation pro Frame).
    /// </summary>
    private sealed class PlanBuffers
    {
        /// <summary>Vorhersagefehler je Ordnung.</summary>
        public int[][] Residuals { get; } = createArrays(MaxFixedOrder + 1, BlockSize);

        /// <summary>Rice-Parameter je Ordnung.</summary>
        public int[][] Parameters { get; } = createArrays(MaxFixedOrder + 1, 1 << MaxPartitionOrder);

        /// <summary>
        /// Legt ein Feld von Feldern an.
        /// </summary>
        private static int[][] createArrays(int count, int length)
        {
            var arrays = new int[count][];
            for (int index = 0; index < count; index++)
            {
                arrays[index] = new int[length];
            }

            return arrays;
        }
    }

    /// <summary>
    /// Arbeitsspeicher des Encoders (Seiten-/Mittenkanal, Pläne, Bitpuffer).
    /// </summary>
    private sealed class Workspace
    {
        /// <summary>Seitenkanal (links − rechts).</summary>
        public int[] Side { get; } = new int[BlockSize];

        /// <summary>Mittenkanal ((links + rechts) / 2).</summary>
        public int[] Mid { get; } = new int[BlockSize];

        /// <summary>Puffer für links, rechts, Seite, Mitte.</summary>
        public PlanBuffers[] Plans { get; } = [new(), new(), new(), new()];

        /// <summary>Bitpuffer eines Frames.</summary>
        public BitWriter Writer { get; } = new(BlockSize * 2 * 3);
    }

    /// <summary>
    /// Schreibt Bits (höchstwertiges zuerst) in einen wachsenden Puffer.
    /// </summary>
    /// <param name="capacity">Anfangsgröße in Bytes.</param>
    private sealed class BitWriter(int capacity)
    {
        /// <summary>Bisher geschriebene ganze Bytes.</summary>
        public byte[] Buffer { get; private set; } = new byte[capacity];

        /// <summary>Anzahl vollständiger Bytes.</summary>
        public int ByteLength { get; private set; }

        /// <summary>Noch nicht ausgegebene Bits (rechtsbündig).</summary>
        private ulong accumulator;

        /// <summary>Anzahl Bits im Akkumulator.</summary>
        private int pendingBits;

        /// <summary>
        /// Setzt den Puffer zurück.
        /// </summary>
        public void Reset()
        {
            ByteLength = 0;
            accumulator = 0;
            pendingBits = 0;
        }

        /// <summary>
        /// Schreibt die unteren <paramref name="count"/> Bits (höchstens 32).
        /// </summary>
        public void Write(uint value, int count)
        {
            if (count == 0)
            {
                return;
            }

            accumulator = (accumulator << count) | (value & (count == 32 ? 0xFFFFFFFFu : (1u << count) - 1));
            pendingBits += count;
            flush();
        }

        /// <summary>
        /// Schreibt einen vorzeichenbehafteten Wert im Zweierkomplement mit <paramref name="count"/> Bits.
        /// </summary>
        public void WriteSigned(int value, int count) => Write((uint)value, count);

        /// <summary>
        /// Schreibt <paramref name="value"/> Nullen und eine abschließende Eins.
        /// </summary>
        public void WriteUnary(uint value)
        {
            while (value >= 32)
            {
                Write(0, 32);
                value -= 32;
            }

            Write(1, (int)value + 1);
        }

        /// <summary>
        /// Füllt mit Nullbits bis zur nächsten Bytegrenze auf.
        /// </summary>
        public void AlignToByte()
        {
            if (pendingBits % 8 != 0)
            {
                Write(0, 8 - pendingBits % 8);
            }
        }

        /// <summary>
        /// Kopiert die vollständigen Bytes in ein Ziel.
        /// </summary>
        public void CopyTo(byte[] target) => Array.Copy(Buffer, target, Math.Min(ByteLength, target.Length));

        /// <summary>
        /// Gibt alle vollständigen Bytes aus dem Akkumulator in den Puffer aus.
        /// </summary>
        private void flush()
        {
            while (pendingBits >= 8)
            {
                if (ByteLength == Buffer.Length)
                {
                    byte[] larger = new byte[Buffer.Length * 2];
                    Array.Copy(Buffer, larger, ByteLength);
                    Buffer = larger;
                }

                pendingBits -= 8;
                Buffer[ByteLength++] = (byte)(accumulator >> pendingBits);
            }

            // Ausgegebene Bits entfernen, damit der Akkumulator nie überläuft
            accumulator &= pendingBits == 0 ? 0 : (1UL << pendingBits) - 1;
        }
    }
}
