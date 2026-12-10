using System.Text;

namespace AF.TapeDeck.Core.Playlists;

/// <summary>
/// Bildet Dateinamen für aufgenommene bzw. exportierte Titel, z. B.
/// "03 - Titelname.flac": Die Nummer hält die Reihenfolge im Explorer und
/// macht den Namen eindeutig; für Windows ungültige Zeichen werden ersetzt.
/// </summary>
public static class TrackFileNames
{
    /// <summary>Unter Windows reservierte Gerätenamen.</summary>
    private static readonly string[] ReservedNames =
    [
        "CON", "PRN", "AUX", "NUL",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9"
    ];

    /// <summary>Höchstlänge des Titelanteils (Windows-Pfadgrenzen schonen).</summary>
    private const int MaxTitleLength = 80;

    /// <summary>
    /// Bildet den Dateinamen eines Titels.
    /// </summary>
    /// <param name="index">Position auf der Kassette (ab 0).</param>
    /// <param name="title">Titelname.</param>
    /// <param name="extension">Erweiterung mit Punkt.</param>
    /// <returns>Dateiname.</returns>
    /// <example><c>TrackFileNames.Create(2, "Hello: World?", ".mp3")</c> liefert "03 - Hello_ World_.mp3".</example>
    public static string Create(int index, string title, string extension) =>
        $"{index + 1:00} - {Sanitize(title, MaxTitleLength, $"Track {index + 1:00}")}{extension}";

    /// <summary>
    /// Ersetzt ungültige Zeichen und kürzt einen Namen.
    /// </summary>
    /// <param name="name">Name.</param>
    /// <param name="maxLength">Höchstlänge.</param>
    /// <param name="fallback">Ersatz für leere Namen.</param>
    /// <returns>Gültiger Datei- bzw. Ordnername.</returns>
    public static string Sanitize(string name, int maxLength = MaxTitleLength, string fallback = "Untitled")
    {
        char[] invalid = Path.GetInvalidFileNameChars();
        var builder = new StringBuilder(name.Length);
        foreach (char character in name)
        {
            builder.Append(Array.IndexOf(invalid, character) >= 0 ? '_' : character);
        }

        // Windows mag keine Namen, die auf Punkt oder Leerzeichen enden
        string result = builder.ToString().Trim().TrimEnd(' ', '.');
        if (result.Length > maxLength)
        {
            result = result[..maxLength].TrimEnd(' ', '.');
        }

        if (result.Length == 0)
        {
            return fallback;
        }

        // Reservierte Gerätenamen (CON, NUL, COM1 …) sind als Datei- oder Ordnername verboten
        string stem = result.Split('.')[0].ToUpperInvariant();
        return Array.IndexOf(ReservedNames, stem) >= 0 ? result + "_" : result;
    }
}
