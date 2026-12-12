using System.Text.RegularExpressions;

namespace AF.TapeDeck.Core.Recording;

/// <summary>
/// Herkunft eines erkannten Titels.
/// </summary>
public enum TrackTitleSource
{
    /// <summary>Medienschnittstelle von Windows (zuverlässig: Interpret und Titel getrennt).</summary>
    MediaSession,

    /// <summary>Aus dem Fenstertitel abgeleitet (Schätzung).</summary>
    WindowTitle,

    /// <summary>Vom Radiosender gemeldet (ICY-Metadaten des eigenen Tuners).</summary>
    Radio
}

/// <summary>
/// Ein erkannter Titel der mitgeschnittenen Anwendung.
/// </summary>
/// <param name="Artist">Interpret (optional).</param>
/// <param name="Title">Titel.</param>
/// <param name="Source">Herkunft der Angabe.</param>
/// <example>
/// <code>
/// var title = new TrackTitle("a-ha", "Take On Me", TrackTitleSource.MediaSession);
/// Console.WriteLine(title.DisplayText);   // "a-ha - Take On Me"
/// </code>
/// </example>
public sealed record TrackTitle(string? Artist, string Title, TrackTitleSource Source)
{
    /// <summary>Anzeigetext "Interpret - Titel" (ohne Interpret nur der Titel).</summary>
    public string DisplayText => string.IsNullOrWhiteSpace(Artist) ? Title : $"{Artist} - {Title}";

    /// <summary>
    /// Weitere Angaben der Anwendung (Album, Cover …), sofern die Medienschnittstelle
    /// sie meldet. Zählt nicht zur Gleichheit: Derselbe Titel bleibt derselbe Titel.
    /// </summary>
    public TrackTags? Tags { get; init; }

    /// <summary>
    /// Vergleicht Interpret, Titel und Herkunft (ohne <see cref="Tags"/>).
    /// </summary>
    /// <param name="other">Anderer Titel.</param>
    /// <returns>True bei gleichem Titel.</returns>
    public bool Equals(TrackTitle? other) =>
        other is not null && Artist == other.Artist && Title == other.Title && Source == other.Source;

    /// <summary>
    /// Hashwert passend zu <see cref="Equals(TrackTitle?)"/>.
    /// </summary>
    /// <returns>Hashwert.</returns>
    public override int GetHashCode() => HashCode.Combine(Artist, Title, Source);
}

/// <summary>
/// Leitet aus einem Fenstertitel den gespielten Titel ab, z. B.
/// "(2) a-ha - Take On Me (Official Video) - YouTube - Google Chrome" →
/// Interpret "a-ha", Titel "Take On Me". Entfernt werden Browser- und
/// Player-Namen, Benachrichtigungszähler, Listennummern (Winamp) und typische
/// Zusätze wie "(Official Video)". Bleibt nur der Programmname übrig (z. B.
/// "Spotify Premium" bei angehaltener Wiedergabe), gibt es keinen Titel.
/// </summary>
/// <example>
/// <code>
/// TrackTitle? title = WindowTitleParser.Parse("1. Queen - Bohemian Rhapsody - Winamp", "winamp");
/// // title.Artist == "Queen", title.Title == "Bohemian Rhapsody"
/// </code>
/// </example>
public static partial class WindowTitleParser
{
    /// <summary>Namen von Browsern und Playern am Ende des Fenstertitels (werden entfernt).</summary>
    private static readonly string[] ApplicationSuffixes =
    [
        "Google Chrome", "Mozilla Firefox", "Microsoft Edge", "Brave", "Opera", "Vivaldi", "Chromium",
        "VLC media player", "VLC-Media-Player", "Winamp", "AIMP", "MusicBee", "foobar2000", "Windows Media Player",
        "Media Player", "Groove-Musik", "Groove Music", "iTunes", "Apple Music"
    ];

    /// <summary>Namen von Musikdiensten am Ende des Titels (werden entfernt).</summary>
    private static readonly string[] ServiceSuffixes =
    [
        "YouTube Music", "YouTube", "SoundCloud", "Deezer", "Spotify", "TIDAL", "Bandcamp", "Mixcloud", "Twitch",
        "Amazon Music", "Napster", "Qobuz", "radio.de", "TuneIn", "laut.fm"
    ];

    /// <summary>Fenstertitel, die nur einen Programm- oder Dienstnamen enthalten (kein Titel).</summary>
    private static readonly string[] IdleTitles =
    [
        "Spotify", "Spotify Free", "Spotify Premium", "YouTube", "YouTube Music", "Deezer", "TIDAL", "SoundCloud",
        "Amazon Music", "Apple Music", "iTunes", "Winamp", "AIMP", "MusicBee", "foobar2000", "VLC media player",
        "Media Player", "Windows Media Player", "Groove Music", "Groove-Musik", "New Tab", "Neuer Tab", "Startseite", "Home"
    ];

    /// <summary>Trennzeichen zwischen Teilen eines Fenstertitels (Bindestrich, Halbgeviert-, Geviertstrich, senkrechter Strich).</summary>
    private const string PartSeparatorPattern = @"\s+[-–—|]\s+";

    /// <summary>
    /// Leitet den Titel ab.
    /// </summary>
    /// <param name="windowTitle">Aktueller Fenstertitel.</param>
    /// <param name="processName">Prozessname ohne ".exe" (z. B. "spotify"), um den Programmnamen zu erkennen.</param>
    /// <returns>Der Titel oder <c>null</c>, wenn der Fenstertitel keinen erkennen lässt.</returns>
    public static TrackTitle? Parse(string? windowTitle, string? processName)
    {
        if (string.IsNullOrWhiteSpace(windowTitle))
        {
            return null;
        }

        // Unsichtbare Steuerzeichen (z. B. in "‎- Microsoft​ Edge") entfernen und Leerraum vereinheitlichen
        string text = invisibleCharacters().Replace(windowTitle, string.Empty);
        text = multipleSpaces().Replace(text, " ").Trim();

        // Benachrichtigungszähler "(3) ", Wiedergabesymbole und Listennummern "12. " am Anfang
        text = leadingNoise().Replace(text, string.Empty);

        // Programm- und Dienstnamen am Ende (mehrfach, z. B. "… - YouTube - Google Chrome")
        bool removed;
        do
        {
            removed = removeSuffix(ref text, ApplicationSuffixes) | removeSuffix(ref text, ServiceSuffixes);
        }
        while (removed);

        // Typische Zusätze von Videos: "(Official Video)", "[Lyrics]", "(HD)" …
        text = videoAnnotations().Replace(text, string.Empty).Trim();

        if (text.Length == 0 || isIdleTitle(text, processName))
        {
            return null;
        }

        // Spotify im Browser: "Titel • Interpret"
        int bulletIndex = text.IndexOf(" • ", StringComparison.Ordinal);
        if (bulletIndex > 0)
        {
            return create(text[(bulletIndex + 3)..], text[..bulletIndex]);
        }

        // Üblich: "Interpret - Titel"
        Match separator = Regex.Match(text, PartSeparatorPattern);
        return separator.Success && separator.Index > 0
            ? create(text[..separator.Index], text[(separator.Index + separator.Length)..])
            : create(null, text);
    }

    /// <summary>
    /// Bildet den Titel aus den Teilen (leere Teile werden verworfen).
    /// </summary>
    /// <param name="artist">Interpret oder <c>null</c>.</param>
    /// <param name="title">Titel.</param>
    /// <returns>Titel oder <c>null</c>, wenn kein Titeltext bleibt.</returns>
    private static TrackTitle? create(string? artist, string title)
    {
        string trimmedTitle = title.Trim();
        string? trimmedArtist = string.IsNullOrWhiteSpace(artist) ? null : artist.Trim();
        if (trimmedTitle.Length == 0)
        {
            return trimmedArtist is null ? null : new TrackTitle(null, trimmedArtist, TrackTitleSource.WindowTitle);
        }

        return new TrackTitle(trimmedArtist, trimmedTitle, TrackTitleSource.WindowTitle);
    }

    /// <summary>
    /// Entfernt einen der Namen, wenn der Text mit " - Name" (oder –, —, |) endet.
    /// </summary>
    /// <param name="text">Text (wird gekürzt).</param>
    /// <param name="suffixes">Mögliche Namen.</param>
    /// <returns>True, wenn etwas entfernt wurde.</returns>
    private static bool removeSuffix(ref string text, string[] suffixes)
    {
        foreach (string suffix in suffixes)
        {
            if (!text.EndsWith(suffix, StringComparison.OrdinalIgnoreCase) || text.Length == suffix.Length)
            {
                continue;
            }

            string head = text[..^suffix.Length].TrimEnd();
            if (head.Length > 0 && head[^1] is '-' or '–' or '—' or '|' or '·')
            {
                text = head[..^1].TrimEnd();
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Prüft, ob der Text nur den Programm- bzw. Dienstnamen enthält.
    /// </summary>
    /// <param name="text">Bereinigter Fenstertitel.</param>
    /// <param name="processName">Prozessname.</param>
    /// <returns>True, wenn kein Titel darin steckt.</returns>
    private static bool isIdleTitle(string text, string? processName)
    {
        if (!string.IsNullOrEmpty(processName) && text.Equals(processName, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        foreach (string idleTitle in IdleTitles)
        {
            if (text.Equals(idleTitle, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Unsichtbare Formatierungszeichen (Leserichtung, Nullbreite).</summary>
    [GeneratedRegex(@"[​-‏‪-‮⁠﻿]")]
    private static partial Regex invisibleCharacters();

    /// <summary>Mehrere Leerzeichen hintereinander.</summary>
    [GeneratedRegex(@"\s{2,}")]
    private static partial Regex multipleSpaces();

    /// <summary>Zähler "(3)", Wiedergabesymbole und Listennummern "12." am Anfang.</summary>
    [GeneratedRegex(@"^(?:\(\d+\)\s*|[▶►♪♫🔊🔈🔉]\s*|\d{1,4}\.\s+)+")]
    private static partial Regex leadingNoise();

    /// <summary>Klammerzusätze wie "(Official Music Video)", "[Lyrics]", "(HD)", "(Visualizer)".</summary>
    [GeneratedRegex(@"\s*[\(\[][^\)\]]*\b(?:official|offizielles|lyrics?|lyric video|audio|video|visuali[sz]er|hd|hq|4k|clip)\b[^\)\]]*[\)\]]",
        RegexOptions.IgnoreCase)]
    private static partial Regex videoAnnotations();
}
