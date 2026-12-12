namespace AF.TapeDeck.Core.Radio;

/// <summary>
/// Zählt die Spieldauer eines komprimierten Radiostroms direkt in den Daten:
/// MP3- und AAC-Frames (ADTS) tragen in ihrem Kopf Länge, Abtastrate und Anzahl
/// der Samples. So ist für jede Stelle im Strom bekannt, wann sie zu hören ist –
/// unabhängig davon, wie viel Download, Pipe und Decoder gerade puffern.
/// Daten dürfen in beliebigen Stücken kommen; nach Störungen (z. B. einer
/// Neuverbindung mitten im Frame) wird der nächste gültige Frame gesucht.
/// </summary>
/// <example>
/// <code>
/// var clock = new CompressedAudioClock();
/// clock.Process(audioBytes);
/// TimeSpan heardAt = clock.Duration;   // Spieldauer aller vollständigen Frames bis hier
/// </code>
/// </example>
public sealed class CompressedAudioClock
{
    /// <summary>Länge des größten benötigten Frame-Kopfes (ADTS: 7 Bytes).</summary>
    private const int HeaderLength = 7;

    /// <summary>Bitraten in kbit/s für MPEG-1 Layer I, II, III.</summary>
    private static readonly int[][] Mpeg1Bitrates =
    [
        [0, 32, 64, 96, 128, 160, 192, 224, 256, 288, 320, 352, 384, 416, 448],
        [0, 32, 48, 56, 64, 80, 96, 112, 128, 160, 192, 224, 256, 320, 384],
        [0, 32, 40, 48, 56, 64, 80, 96, 112, 128, 160, 192, 224, 256, 320]
    ];

    /// <summary>Bitraten in kbit/s für MPEG-2/2.5 Layer I und Layer II/III.</summary>
    private static readonly int[][] Mpeg2Bitrates =
    [
        [0, 32, 48, 56, 64, 80, 96, 112, 128, 144, 160, 176, 192, 224, 256],
        [0, 8, 16, 24, 32, 40, 48, 56, 64, 80, 96, 112, 128, 144, 160]
    ];

    /// <summary>Abtastraten der AAC-Frames (ADTS) nach Index.</summary>
    private static readonly int[] AdtsSampleRates = [96000, 88200, 64000, 48000, 44100, 32000, 24000, 22050, 16000, 12000, 11025, 8000, 7350];

    /// <summary>Angefangener Frame-Kopf aus dem vorigen Stück.</summary>
    private readonly byte[] header = new byte[HeaderLength];

    /// <summary>Belegte Bytes in <see cref="header"/>.</summary>
    private int headerFilled;

    /// <summary>Noch zu überspringende Bytes des laufenden Frames.</summary>
    private int frameRemaining;

    /// <summary>Spieldauer aller vollständig gelesenen Frames, in Sekunden.</summary>
    private double seconds;

    /// <summary>Anzahl erkannter Frames.</summary>
    public long FrameCount { get; private set; }

    /// <summary>Spieldauer aller bisher erkannten Frames.</summary>
    public TimeSpan Duration => TimeSpan.FromSeconds(seconds);

    /// <summary>True, sobald der Strom als MP3 oder AAC erkannt wurde (sonst ist <see cref="Duration"/> ohne Bedeutung).</summary>
    public bool IsReliable => FrameCount >= 4;

    /// <summary>
    /// Verarbeitet weitere Audiodaten (ohne ICY-Metadaten).
    /// </summary>
    /// <param name="data">Daten.</param>
    public void Process(ReadOnlySpan<byte> data)
    {
        while (!data.IsEmpty)
        {
            // Rest des laufenden Frames überspringen
            if (frameRemaining > 0)
            {
                int skip = Math.Min(frameRemaining, data.Length);
                frameRemaining -= skip;
                data = data[skip..];
                continue;
            }

            // Kopf sammeln
            int take = Math.Min(HeaderLength - headerFilled, data.Length);
            data[..take].CopyTo(header.AsSpan(headerFilled));
            headerFilled += take;
            data = data[take..];
            if (headerFilled < HeaderLength)
            {
                return;
            }

            if (TryReadFrame(header, out int frameLength, out double frameSeconds))
            {
                seconds += frameSeconds;
                FrameCount++;
                headerFilled = 0;
                frameRemaining = frameLength - HeaderLength;
                if (frameRemaining < 0)
                {
                    // Frame kürzer als der gelesene Kopf: die zu viel gelesenen Bytes gehören zum nächsten Frame
                    int surplus = -frameRemaining;
                    frameRemaining = 0;
                    header.AsSpan(HeaderLength - surplus, surplus).CopyTo(header);
                    headerFilled = surplus;
                }
            }
            else
            {
                // Kein gültiger Kopf: ein Byte weiter suchen
                header.AsSpan(1, HeaderLength - 1).CopyTo(header);
                headerFilled = HeaderLength - 1;
            }
        }
    }

    /// <summary>
    /// Liest einen MP3- oder ADTS-Kopf.
    /// </summary>
    /// <param name="bytes">Mindestens 7 Bytes ab dem möglichen Frame-Beginn.</param>
    /// <param name="frameLength">Länge des Frames in Bytes (mit Kopf).</param>
    /// <param name="frameSeconds">Spieldauer des Frames.</param>
    /// <returns>True bei einem gültigen Kopf.</returns>
    internal static bool TryReadFrame(ReadOnlySpan<byte> bytes, out int frameLength, out double frameSeconds)
    {
        frameLength = 0;
        frameSeconds = 0;
        if (bytes.Length < HeaderLength || bytes[0] != 0xFF || (bytes[1] & 0xE0) != 0xE0)
        {
            return false;
        }

        // ADTS (AAC): Synchronwort 0xFFF und Layer 00
        if ((bytes[1] & 0xF0) == 0xF0 && (bytes[1] & 0x06) == 0)
        {
            int sampleRateIndex = (bytes[2] >> 2) & 0x0F;
            if (sampleRateIndex >= AdtsSampleRates.Length)
            {
                return false;
            }

            frameLength = ((bytes[3] & 0x03) << 11) | (bytes[4] << 3) | (bytes[5] >> 5);
            int rawBlocks = (bytes[6] & 0x03) + 1;
            if (frameLength < HeaderLength)
            {
                return false;
            }

            frameSeconds = 1024.0 * rawBlocks / AdtsSampleRates[sampleRateIndex];
            return true;
        }

        // MPEG Audio (MP3, MP2, MP1)
        int version = (bytes[1] >> 3) & 0x03;          // 3 = MPEG-1, 2 = MPEG-2, 0 = MPEG-2.5
        int layer = (bytes[1] >> 1) & 0x03;            // 3 = Layer I, 2 = Layer II, 1 = Layer III
        int bitrateIndex = bytes[2] >> 4;
        int sampleRateIndexMpeg = (bytes[2] >> 2) & 0x03;
        int padding = (bytes[2] >> 1) & 0x01;
        if (version == 1 || layer == 0 || bitrateIndex is 0 or 15 || sampleRateIndexMpeg == 3)
        {
            return false;
        }

        bool isMpeg1 = version == 3;
        int sampleRate = (isMpeg1 ? 44100 : version == 2 ? 22050 : 11025) switch
        {
            44100 => new[] { 44100, 48000, 32000 }[sampleRateIndexMpeg],
            22050 => new[] { 22050, 24000, 16000 }[sampleRateIndexMpeg],
            _ => new[] { 11025, 12000, 8000 }[sampleRateIndexMpeg]
        };

        int bitrate = 1000 * (isMpeg1 ? Mpeg1Bitrates[3 - layer][bitrateIndex] : Mpeg2Bitrates[layer == 3 ? 0 : 1][bitrateIndex]);
        int samples;
        if (layer == 3)
        {
            samples = 384;
            frameLength = (12 * bitrate / sampleRate + padding) * 4;
        }
        else
        {
            samples = layer == 1 && !isMpeg1 ? 576 : 1152;
            frameLength = samples / 8 * bitrate / sampleRate + padding;
        }

        if (frameLength < 4)
        {
            return false;
        }

        frameSeconds = (double)samples / sampleRate;
        return true;
    }
}
