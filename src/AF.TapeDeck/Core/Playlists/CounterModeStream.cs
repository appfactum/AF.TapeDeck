using System.Buffers;
using System.Buffers.Binary;
using System.Numerics;
using System.Security.Cryptography;

namespace AF.TapeDeck.Core.Playlists;

/// <summary>
/// Verschlüsselnder bzw. entschlüsselnder Strom im AES-Counter-Modus (CTR).
/// CTR erzeugt aus Schlüssel, Nonce und Blocknummer einen Schlüsselstrom, der
/// per XOR mit den Daten verknüpft wird. Da jeder Block unabhängig berechnet
/// werden kann, bleibt der Strom frei durchsuchbar – Voraussetzung dafür,
/// dass ZipArchive einzelne Titel gezielt aus dem Paket lesen kann, ohne das
/// gesamte Paket zu entschlüsseln. Lesen und Schreiben sind dieselbe Operation.
/// Der Schlüsselstrom wird blockweise gebündelt per AES-ECB berechnet
/// (hardwarebeschleunigt) und vektorisiert verknüpft.
/// </summary>
internal sealed class CounterModeStream : Stream
{
    /// <summary>AES-Blockgröße in Bytes.</summary>
    private const int BlockSize = 16;

    /// <summary>Größe des Arbeitspuffers für Zählerblöcke bzw. Schlüsselstrom.</summary>
    private const int KeystreamBufferSize = 16 * 1024;

    private readonly Stream inner;
    private readonly long dataOffset;
    private readonly byte[] nonce;
    private readonly bool leaveOpen;
    private readonly Aes aes;
    private readonly byte[] counterBlocks = new byte[KeystreamBufferSize];
    private readonly byte[] keystream = new byte[KeystreamBufferSize];

    /// <summary>
    /// Erstellt den Strom.
    /// </summary>
    /// <param name="inner">Zugrunde liegender Strom (z. B. FileStream).</param>
    /// <param name="dataOffset">Beginn der verschlüsselten Daten im inneren Strom (nach dem Dateikopf).</param>
    /// <param name="key">AES-Schlüssel (32 Bytes).</param>
    /// <param name="nonce">Nonce (16 Bytes, je Datei zufällig).</param>
    /// <param name="leaveOpen">True: inneren Strom beim Entsorgen offen lassen.</param>
    public CounterModeStream(Stream inner, long dataOffset, byte[] key, byte[] nonce, bool leaveOpen = false)
    {
        this.inner = inner;
        this.dataOffset = dataOffset;
        this.nonce = nonce;
        this.leaveOpen = leaveOpen;
        aes = Aes.Create();
        aes.Key = key;
    }

    /// <inheritdoc/>
    public override bool CanRead => inner.CanRead;

    /// <inheritdoc/>
    public override bool CanSeek => inner.CanSeek;

    /// <inheritdoc/>
    public override bool CanWrite => inner.CanWrite;

    /// <inheritdoc/>
    public override long Length => inner.Length - dataOffset;

    /// <inheritdoc/>
    public override long Position
    {
        get => inner.Position - dataOffset;
        set => inner.Position = value + dataOffset;
    }

    /// <inheritdoc/>
    public override long Seek(long offset, SeekOrigin origin)
    {
        Position = origin switch
        {
            SeekOrigin.Begin => offset,
            SeekOrigin.Current => Position + offset,
            _ => Length + offset
        };
        return Position;
    }

    /// <inheritdoc/>
    public override void SetLength(long value) => inner.SetLength(value + dataOffset);

    /// <inheritdoc/>
    public override void Flush() => inner.Flush();

    /// <inheritdoc/>
    public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

    /// <inheritdoc/>
    public override int Read(Span<byte> buffer)
    {
        long position = Position;
        int read = inner.Read(buffer);
        applyKeystream(buffer[..read], position);
        return read;
    }

    /// <inheritdoc/>
    public override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, count));

    /// <inheritdoc/>
    public override void Write(ReadOnlySpan<byte> buffer)
    {
        long position = Position;
        byte[] chunk = ArrayPool<byte>.Shared.Rent(Math.Min(buffer.Length, 64 * 1024));
        try
        {
            while (buffer.Length > 0)
            {
                int length = Math.Min(buffer.Length, chunk.Length);
                Span<byte> data = chunk.AsSpan(0, length);
                buffer[..length].CopyTo(data);
                applyKeystream(data, position);
                inner.Write(data);

                buffer = buffer[length..];
                position += length;
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(chunk);
        }
    }

    /// <summary>
    /// Gibt AES-Objekt und (optional) den inneren Strom frei.
    /// </summary>
    /// <param name="disposing">True bei deterministischer Freigabe.</param>
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            aes.Dispose();
            if (!leaveOpen)
            {
                inner.Dispose();
            }
        }

        base.Dispose(disposing);
    }

    /// <summary>
    /// Verknüpft Daten an einer Stromposition mit dem passenden Schlüsselstrom.
    /// </summary>
    /// <param name="data">Zu ver- bzw. entschlüsselnde Daten (werden überschrieben).</param>
    /// <param name="position">Position der Daten im (unverschlüsselten) Datenstrom.</param>
    private void applyKeystream(Span<byte> data, long position)
    {
        while (data.Length > 0)
        {
            long blockIndex = position / BlockSize;
            int skip = (int)(position % BlockSize);
            int blocks = Math.Min((skip + data.Length + BlockSize - 1) / BlockSize, KeystreamBufferSize / BlockSize);

            for (int i = 0; i < blocks; i++)
            {
                writeCounterBlock(counterBlocks.AsSpan(i * BlockSize, BlockSize), blockIndex + i);
            }

            int keystreamLength = blocks * BlockSize;
            aes.EncryptEcb(counterBlocks.AsSpan(0, keystreamLength), keystream.AsSpan(0, keystreamLength), PaddingMode.None);

            int usable = Math.Min(data.Length, keystreamLength - skip);
            xorInPlace(data[..usable], keystream.AsSpan(skip, usable));

            data = data[usable..];
            position += usable;
        }
    }

    /// <summary>
    /// Bildet den Zählerblock: obere 8 Bytes der Nonce unverändert, untere
    /// 8 Bytes als Big-Endian-Zahl plus Blocknummer.
    /// </summary>
    /// <param name="block">Ziel (16 Bytes).</param>
    /// <param name="blockIndex">Blocknummer im Datenstrom.</param>
    private void writeCounterBlock(Span<byte> block, long blockIndex)
    {
        nonce.AsSpan(0, 8).CopyTo(block);
        ulong counter = BinaryPrimitives.ReadUInt64BigEndian(nonce.AsSpan(8)) + (ulong)blockIndex;
        BinaryPrimitives.WriteUInt64BigEndian(block[8..], counter);
    }

    /// <summary>
    /// XOR-Verknüpfung, vektorisiert (SIMD), wo verfügbar.
    /// </summary>
    /// <param name="data">Daten (werden überschrieben).</param>
    /// <param name="key">Schlüsselstrom gleicher Länge.</param>
    private static void xorInPlace(Span<byte> data, ReadOnlySpan<byte> key)
    {
        int i = 0;
        if (Vector.IsHardwareAccelerated)
        {
            int width = Vector<byte>.Count;
            for (; i <= data.Length - width; i += width)
            {
                (new Vector<byte>(data[i..]) ^ new Vector<byte>(key[i..])).CopyTo(data[i..]);
            }
        }

        for (; i < data.Length; i++)
        {
            data[i] ^= key[i];
        }
    }
}
