namespace AF.TapeDeck.Core.Dsp;

/// <summary>
/// Zentrale Definition der logarithmischen Frequenzband-Aufteilung.
/// Spectrum-Analyzer und Equalizer beziehen ihre Bandgrenzen aus dieser einen
/// Quelle – damit regelt jeder Equalizer-Schieber garantiert exakt das Band,
/// dessen Pegel der zugehörige Analyzer-Balken anzeigt.
/// </summary>
public static class FrequencyBands
{
    /// <summary>Untere Grenzfrequenz des tiefsten Bandes in Hz.</summary>
    public const float MinFrequency = 30f;

    /// <summary>Obere Grenzfrequenz des höchsten Bandes in Hz (sofern die Nyquist-Frequenz es zulässt).</summary>
    public const float MaxFrequency = 16000f;

    /// <summary>
    /// Berechnet die Bandgrenzen als geometrische Reihe (logarithmische
    /// Verteilung, passend zum menschlichen Gehör). Das Ergebnis enthält
    /// bandCount + 1 Werte: Element i ist die Untergrenze von Band i,
    /// Element i + 1 dessen Obergrenze.
    /// </summary>
    /// <param name="bandCount">Anzahl der Frequenzbänder.</param>
    /// <param name="nyquist">Nyquist-Frequenz der Quelle (halbe Abtastrate); begrenzt die Obergrenze.</param>
    /// <returns>Array der Bandgrenzen in Hz (Länge: bandCount + 1).</returns>
    public static float[] ComputeEdges(int bandCount, float nyquist)
    {
        float upperLimit = MathF.Min(MaxFrequency, nyquist);

        var edges = new float[bandCount + 1];
        for (int i = 0; i <= bandCount; i++)
        {
            edges[i] = MinFrequency * MathF.Pow(upperLimit / MinFrequency, i / (float)bandCount);
        }

        return edges;
    }

    /// <summary>
    /// Liefert die Mittenfrequenz eines Bandes als geometrisches Mittel seiner
    /// Grenzen (bei logarithmischer Aufteilung die "gefühlte" Bandmitte).
    /// </summary>
    /// <param name="lowerEdge">Untergrenze des Bandes in Hz.</param>
    /// <param name="upperEdge">Obergrenze des Bandes in Hz.</param>
    /// <returns>Mittenfrequenz in Hz.</returns>
    public static float CenterFrequency(float lowerEdge, float upperEdge) =>
        MathF.Sqrt(lowerEdge * upperEdge);
}
