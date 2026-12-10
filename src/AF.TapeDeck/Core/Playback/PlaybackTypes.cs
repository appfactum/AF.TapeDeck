using AF.TapeDeck.Core.Songs;

namespace AF.TapeDeck.Core.Playback;

/// <summary>
/// Wiedergabezustand der <see cref="PlaybackEngine"/>.
/// </summary>
public enum PlayerState
{
    /// <summary>Keine Wiedergabe (am Anfang oder am Ende des Titels).</summary>
    Stopped,

    /// <summary>Der Titel wird abgespielt.</summary>
    Playing,

    /// <summary>Angehalten; die Wiedergabe kann fortgesetzt werden.</summary>
    Paused
}

/// <summary>
/// Ereignisdaten mit Bezug auf einen Titel.
/// </summary>
/// <param name="song">Betroffener Titel oder <c>null</c>, wenn keiner mehr geladen ist.</param>
public sealed class SongEventArgs(Song? song) : EventArgs
{
    /// <summary>Betroffener Titel oder <c>null</c>.</summary>
    public Song? Song { get; } = song;
}

/// <summary>
/// Ereignisdaten für einen Fehler beim Laden oder Abspielen.
/// </summary>
/// <param name="song">Betroffener Titel.</param>
/// <param name="error">Aufgetretener Fehler.</param>
public sealed class PlaybackFailedEventArgs(Song song, Exception error) : EventArgs
{
    /// <summary>Betroffener Titel.</summary>
    public Song Song { get; } = song;

    /// <summary>Aufgetretener Fehler.</summary>
    public Exception Error { get; } = error;
}
