using System.Buffers.Binary;

namespace AF.TapeDeck.Core.Recording;

/// <summary>
/// Momentaufnahme der Pegel seit der letzten Abfrage (lineare Werte 0..1).
/// </summary>
/// <param name="RmsLeft">Effektivwert links.</param>
/// <param name="RmsRight">Effektivwert rechts.</param>
/// <param name="PeakLeft">Spitzenwert links.</param>
/// <param name="PeakRight">Spitzenwert rechts.</param>
/// <param name="HasSamples">False, wenn seit der letzten Abfrage keine Daten kamen.</param>
public readonly record struct SignalLevels(float RmsLeft, float RmsRight, float PeakLeft, float PeakRight, bool HasSamples);

/// <summary>
/// Wertet das mitgeschnittene Signal für die Anzeige aus: Pegel je Kanal
/// (Effektiv- und Spitzenwert für VU-Meter und Übersteuerungsanzeige) und
/// eine laufende Hüllkurve für den Wellenform-Monitor (je Spalte Minimum und
/// Maximum des Mono-Signals, Ringpuffer der letzten Sekunden). Titelgrenzen
/// lassen sich markieren und erscheinen im Monitor als Linie.
/// <para>
/// Schreiber ist der Aufnahme-Thread, Leser die Oberfläche; beide Seiten
/// halten die Sperre nur kurz. Es gibt keine Speicheranforderungen im
/// laufenden Betrieb.
/// </para>
/// </summary>
/// <example>
/// <code>
/// var monitor = new SignalMonitor(sampleRate: 44100);
/// monitor.Process(pcmBlock);                 // Aufnahme-Thread: 16 Bit Stereo
/// SignalLevels levels = monitor.TakeLevels(); // Oberfläche, z. B. 30× je Sekunde
/// </code>
/// </example>
public sealed class SignalMonitor
{
    /// <summary>Anzahl der Spalten im Ringpuffer (bei 40 Spalten je Sekunde rund 8 Sekunden).</summary>
    public const int ColumnCount = 320;

    /// <summary>Spalten je Sekunde.</summary>
    private const int ColumnsPerSecond = 40;

    /// <summary>Kehrwert des größten 16-Bit-Werts (Normierung auf -1..1).</summary>
    private const float SampleScale = 1f / 32768f;

    /// <summary>Synchronisierung zwischen Aufnahme-Thread und Oberfläche.</summary>
    private readonly Lock sync = new();

    /// <summary>Minimum je Spalte (Ringpuffer).</summary>
    private readonly float[] columnMinimums = new float[ColumnCount];

    /// <summary>Maximum je Spalte (Ringpuffer).</summary>
    private readonly float[] columnMaximums = new float[ColumnCount];

    /// <summary>Titelgrenze in der Spalte (Ringpuffer).</summary>
    private readonly bool[] columnMarkers = new bool[ColumnCount];

    /// <summary>Abtastwerte (Frames) je Spalte.</summary>
    private readonly int framesPerColumn;

    /// <summary>Index der nächsten zu füllenden Spalte.</summary>
    private int nextColumn;

    /// <summary>Bisher gefüllte Spalten (höchstens <see cref="ColumnCount"/>).</summary>
    private int filledColumns;

    /// <summary>Frames in der gerade entstehenden Spalte.</summary>
    private int pendingFrames;

    /// <summary>Minimum der entstehenden Spalte.</summary>
    private float pendingMinimum;

    /// <summary>Maximum der entstehenden Spalte.</summary>
    private float pendingMaximum;

    /// <summary>Die entstehende Spalte erhält eine Titelgrenze.</summary>
    private bool pendingMarker;

    /// <summary>Quadratsumme links seit der letzten Pegelabfrage.</summary>
    private double sumSquaresLeft;

    /// <summary>Quadratsumme rechts seit der letzten Pegelabfrage.</summary>
    private double sumSquaresRight;

    /// <summary>Spitzenwert links seit der letzten Pegelabfrage.</summary>
    private float peakLeft;

    /// <summary>Spitzenwert rechts seit der letzten Pegelabfrage.</summary>
    private float peakRight;

    /// <summary>Frames seit der letzten Pegelabfrage.</summary>
    private long levelFrames;

    /// <summary>
    /// Erstellt den Monitor.
    /// </summary>
    /// <param name="sampleRate">Abtastrate des Signals.</param>
    public SignalMonitor(int sampleRate)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(sampleRate, ColumnsPerSecond);
        framesPerColumn = sampleRate / ColumnsPerSecond;
    }

    /// <summary>Zähler der Änderungen der Hüllkurve.</summary>
    private int revision;

    /// <summary>Zählt jede fertige Spalte hoch; die Oberfläche zeichnet nur bei Änderung neu.</summary>
    public int Revision => Volatile.Read(ref revision);

    /// <summary>
    /// Wertet einen Block aus (16 Bit, Stereo, Little Endian).
    /// </summary>
    /// <param name="pcm">Audiodaten; eine unvollständige letzte Frame wird ignoriert.</param>
    public void Process(ReadOnlySpan<byte> pcm)
    {
        int frameCount = pcm.Length / 4;
        lock (sync)
        {
            for (int frameIndex = 0; frameIndex < frameCount; frameIndex++)
            {
                float left = BinaryPrimitives.ReadInt16LittleEndian(pcm.Slice(frameIndex * 4, 2)) * SampleScale;
                float right = BinaryPrimitives.ReadInt16LittleEndian(pcm.Slice(frameIndex * 4 + 2, 2)) * SampleScale;

                sumSquaresLeft += left * left;
                sumSquaresRight += right * right;
                float absoluteLeft = Math.Abs(left);
                float absoluteRight = Math.Abs(right);
                if (absoluteLeft > peakLeft)
                {
                    peakLeft = absoluteLeft;
                }

                if (absoluteRight > peakRight)
                {
                    peakRight = absoluteRight;
                }

                addToColumn((left + right) * 0.5f);
            }

            levelFrames += frameCount;
        }
    }

    /// <summary>
    /// Markiert in der aktuellen Spalte eine Titelgrenze.
    /// </summary>
    public void MarkTrackBoundary()
    {
        lock (sync)
        {
            pendingMarker = true;
        }
    }

    /// <summary>
    /// Liefert die Pegel seit der letzten Abfrage und setzt die Zähler zurück.
    /// </summary>
    /// <returns>Effektiv- und Spitzenwerte je Kanal.</returns>
    public SignalLevels TakeLevels()
    {
        lock (sync)
        {
            if (levelFrames == 0)
            {
                return default;
            }

            var levels = new SignalLevels(
                (float)Math.Sqrt(sumSquaresLeft / levelFrames),
                (float)Math.Sqrt(sumSquaresRight / levelFrames),
                peakLeft,
                peakRight,
                HasSamples: true);

            sumSquaresLeft = 0;
            sumSquaresRight = 0;
            peakLeft = 0;
            peakRight = 0;
            levelFrames = 0;
            return levels;
        }
    }

    /// <summary>
    /// Kopiert die Hüllkurve in zeitlicher Reihenfolge (älteste Spalte zuerst).
    /// </summary>
    /// <param name="minimums">Ziel der Minima (Länge mindestens <see cref="ColumnCount"/>).</param>
    /// <param name="maximums">Ziel der Maxima.</param>
    /// <param name="markers">Ziel der Titelgrenzen.</param>
    /// <returns>Anzahl gültiger Spalten.</returns>
    public int CopyEnvelope(Span<float> minimums, Span<float> maximums, Span<bool> markers)
    {
        lock (sync)
        {
            int count = Math.Min(filledColumns, Math.Min(minimums.Length, Math.Min(maximums.Length, markers.Length)));
            int start = (nextColumn - count + ColumnCount) % ColumnCount;
            for (int position = 0; position < count; position++)
            {
                int column = (start + position) % ColumnCount;
                minimums[position] = columnMinimums[column];
                maximums[position] = columnMaximums[column];
                markers[position] = columnMarkers[column];
            }

            return count;
        }
    }

    /// <summary>
    /// Leert die Hüllkurve (z. B. beim Wechsel der Quelle).
    /// </summary>
    public void Clear()
    {
        lock (sync)
        {
            filledColumns = 0;
            nextColumn = 0;
            pendingFrames = 0;
            pendingMarker = false;
            revision++;
        }
    }

    /// <summary>
    /// Ergänzt die entstehende Spalte um einen Abtastwert und schließt sie bei Bedarf ab.
    /// </summary>
    /// <param name="sample">Mono-Abtastwert (-1..1).</param>
    private void addToColumn(float sample)
    {
        if (pendingFrames == 0)
        {
            pendingMinimum = sample;
            pendingMaximum = sample;
        }
        else if (sample < pendingMinimum)
        {
            pendingMinimum = sample;
        }
        else if (sample > pendingMaximum)
        {
            pendingMaximum = sample;
        }

        if (++pendingFrames < framesPerColumn)
        {
            return;
        }

        columnMinimums[nextColumn] = pendingMinimum;
        columnMaximums[nextColumn] = pendingMaximum;
        columnMarkers[nextColumn] = pendingMarker;
        nextColumn = (nextColumn + 1) % ColumnCount;
        if (filledColumns < ColumnCount)
        {
            filledColumns++;
        }

        pendingFrames = 0;
        pendingMarker = false;
        revision++;
    }
}
