namespace AF.TapeDeck.Core.Dsp;

/// <summary>
/// Vordefinierte Equalizer-Profile für die 20-Band-Aufteilung aus
/// <see cref="FrequencyBands"/> (Index 0 = tiefstes Band ≈ 35 Hz,
/// Index 19 = höchstes Band ≈ 13,5 kHz), Verstärkung je Band in dB.
/// </summary>
internal static class EqualizerPresets
{
    /// <summary>Name des neutralen Profils.</summary>
    public const string NeutralName = "Neutral";

    /// <summary>Alle Profile in Anzeige-Reihenfolge (nur lesend verwenden).</summary>
    public static readonly IReadOnlyList<(string Name, float[] GainsDb)> All =
    [
        // Neutralstellung: keinerlei Eingriff
        (NeutralName, [0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0]),

        // Rock: "Badewanne" – kräftige Bässe und Höhen, zurückgenommene Mitten
        ("Rock", [5, 5, 4, 3, 2, 1, 0, -1, -2, -2, -2, -1, 0, 1, 2, 3, 4, 4, 3, 3]),

        // Pop: Bassfundament, Präsenzanhebung für Gesang (1–4 kHz), luftige Höhen
        ("Pop", [1, 2, 3, 3, 2, 1, 0, 0, 0, 1, 1, 2, 2, 3, 3, 2, 2, 1, 1, 1]),

        // Funk: druckvoller Bass, knackige Höhen für Gitarren/HiHats
        ("Funk", [4, 5, 5, 4, 2, 1, 0, 0, 0, 0, 1, 1, 1, 2, 2, 3, 3, 3, 2, 2]),

        // Klassik: weitgehend neutral, Wärme unten, Glanz oben, etwas Entschärfung bei 2–5 kHz
        ("Classical", [2, 2, 1, 1, 0, 0, 0, 0, 0, 0, 0, 0, -1, -1, -1, 0, 1, 1, 2, 2]),

        // Sprache: Trittschall absenken, Verständlichkeitsbereich anheben, Zischeln mildern
        ("Speech", [-8, -7, -5, -3, -1, 0, 1, 1, 2, 2, 3, 3, 4, 4, 3, 2, 1, 0, -1, -2]),

        // Schlager: rundes Bassfundament, präsente Stimme, freundliche Höhen
        ("Schlager", [3, 3, 3, 2, 1, 1, 0, 0, 0, 1, 1, 2, 2, 2, 3, 2, 2, 2, 1, 1]),

        // Jazz: warm und unaufdringlich, seidige Höhen
        ("Jazz", [3, 2, 2, 1, 1, 0, 0, 0, 0, 0, 1, 1, 1, 1, 2, 2, 2, 3, 2, 2]),

        // Dance: massiver Tiefbass, ausgedünnte Mitten, brillante Höhen
        ("Dance", [6, 6, 5, 4, 2, 0, 0, -1, -1, 0, 0, 0, 1, 2, 2, 3, 3, 4, 4, 3]),

        // Bass-Boost: reine Tieftonanhebung
        ("Bass-Boost", [8, 8, 7, 6, 4, 3, 2, 1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0])
    ];

    /// <summary>
    /// Sucht ein Profil anhand seines Namens.
    /// </summary>
    /// <param name="name">Profilname.</param>
    /// <param name="gainsDb">Bei Erfolg die Verstärkungen je Band.</param>
    /// <returns>True, wenn das Profil existiert.</returns>
    public static bool TryGet(string name, out float[] gainsDb)
    {
        foreach ((string presetName, float[] presetGains) in All)
        {
            if (presetName == name)
            {
                gainsDb = presetGains;
                return true;
            }
        }

        gainsDb = [];
        return false;
    }
}
