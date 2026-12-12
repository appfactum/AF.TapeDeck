using AF.TapeDeck.Core;
using AF.TapeDeck.Core.Analysis;
using AF.TapeDeck.Core.Radio;

namespace AF.TapeDeck.ViewModels;

/// <summary>
/// Wurzel-ViewModel von AF.TAPEDECK: Deck, Kassette, Spektrum und der
/// Equalizer-Wahlschalter (nur Profile, keine Einzelbänder). Die übrigen
/// Effekte bleiben in der Core-Kette ausgeschaltet und kosten im Bypass
/// keine Rechenzeit.
/// </summary>
public sealed class MainViewModel : ICassetteHost
{
    /// <summary>
    /// Erstellt die ViewModels für einen Player.
    /// </summary>
    /// <param name="player">Player-API.</param>
    public MainViewModel(AudioPlayer player)
    {
        Player = player;
        Deck = new DeckViewModel(player);
        Playlist = new PlaylistViewModel(player);
        Spectrum = player.Spectrum;
        Equalizer = new EqualizerSelectorViewModel(player.Equalizer);
        Calendar = new MusicCalendarViewModel(player);

        Playlist.ErrorOccurred += (_, message) => ErrorOccurred?.Invoke(this, message);
        player.PlaybackBlocked += (_, message) => PlaybackBlocked?.Invoke(this, message);
        Playlist.RecordingFinished += (_, result) => RecordingFinished?.Invoke(this, result);
        player.Engine.PlaybackFailed += (_, e) =>
            ErrorOccurred?.Invoke(this, $"\"{e.Song.FileName}\" could not be played:\n{e.Error.Message}");
    }

    /// <summary>Kassettendeck (Anzeige, Tasten, Lautstärke).</summary>
    public DeckViewModel Deck { get; }

    /// <summary>Player-API (z. B. für den Radio-Tuner, der den Live-Eingang nutzt).</summary>
    public AudioPlayer Player { get; }

    /// <summary>Ausgang des Radio-Tuners für den Recorder (lebt so lange wie der Player).</summary>
    public RadioOutput TunerOutput { get; } = new();

    /// <summary>Kassette (Playlist).</summary>
    public PlaylistViewModel Playlist { get; }

    /// <summary>Quelle des LED-Spektrums im Display.</summary>
    public SpectrumAnalyzer Spectrum { get; }

    /// <summary>Equalizer-Wahlschalter (AUS + Profile).</summary>
    public EqualizerSelectorViewModel Equalizer { get; }

    /// <summary>Musikkalender im LED-Display (5×5 Titelnummern).</summary>
    public MusicCalendarViewModel Calendar { get; }

    /// <summary>Eine Tape-Aufnahme ist fertig oder wurde abgebrochen (aus allen Aufnahmewegen).</summary>
    public event EventHandler<TapeRecordingResult>? RecordingFinished;

    /// <summary>Eine Wiedergabe wurde verhindert, z. B. während eine CD aufgenommen wird (Meldungstext).</summary>
    public event EventHandler<string>? PlaybackBlocked;

    /// <summary>Ein Titel konnte nicht abgespielt werden (Meldungstext).</summary>
    public event EventHandler<string>? ErrorOccurred;
}
