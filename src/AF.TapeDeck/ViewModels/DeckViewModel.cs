using System.Windows.Input;
using System.Windows.Media;
using AF.TapeDeck.Core;
using AF.TapeDeck.Core.Playback;
using AF.TapeDeck.Core.Songs;
using AF.TapeDeck.Infrastructure;

namespace AF.TapeDeck.ViewModels;

/// <summary>
/// ViewModel des Kassettendecks: Laufwerkstasten, LED-Anzeige (Titel,
/// Zählwerk, Statuslampen), Bandwickel der Spulen sowie Lautstärke und
/// "Auto Level" (Normalisierung).
/// </summary>
public sealed class DeckViewModel : ObservableObject
{
    /// <summary>Spulschritt der Tasten ◀◀ / ▶▶.</summary>
    private static readonly TimeSpan SeekStep = TimeSpan.FromSeconds(10);

    private readonly AudioPlayer player;

    /// <summary>
    /// Erstellt das ViewModel und abonniert die Ereignisse der Engine.
    /// </summary>
    /// <param name="player">Player-API.</param>
    public DeckViewModel(AudioPlayer player)
    {
        this.player = player;
        PlaybackEngine engine = player.Engine;

        // Läuft das Radio (Live-Eingang): ▶ kehrt zur Kassette zurück, ■ schaltet das Radio ab
        PlayCommand = new RelayCommand(() => player.Play(), () => engine.IsLoaded || engine.IsLive);
        PauseCommand = new RelayCommand(engine.Pause, () => engine.State == PlayerState.Playing && !engine.IsLive);
        StopCommand = new RelayCommand(stop, () => engine.IsLoaded || engine.IsLive);
        RewindCommand = new RelayCommand(() => engine.SeekBy(-SeekStep), () => engine.IsLoaded);
        FastForwardCommand = new RelayCommand(() => engine.SeekBy(SeekStep), () => engine.IsLoaded);
        PreviousCommand = new RelayCommand(() => player.Previous(), () => player.Playlist.Count > 0);
        NextCommand = new RelayCommand(() => player.Next(), () => player.Playlist.Count > 0);

        engine.CurrentSongChanged += (_, _) => refreshSong();
        engine.StateChanged += (_, _) => refreshState();
        engine.PositionChanged += (_, _) => refreshPosition();
        engine.VolumeChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(Volume));
            OnPropertyChanged(nameof(VolumeText));
            OnPropertyChanged(nameof(VolumeLevelText));
        };
        player.Normalizer.EnabledChanged += (_, _) => OnPropertyChanged(nameof(AutoLevel));
        player.Order.Changed += (_, _) =>
        {
            OnPropertyChanged(nameof(Random));
            OnPropertyChanged(nameof(Repeat));
            OnPropertyChanged(nameof(AutoReverse));
            refreshTrackHints();
        };
        player.Playlist.CurrentIndexChanged += (_, _) => refreshSong();
        player.Playlist.NameChanged += (_, _) => refreshSong();
        player.AudioCdMetadataApplied += (_, _) => refreshSong();
        player.LiveInputChanged += (_, _) =>
        {
            refreshSong();
            refreshState();
            refreshPosition();
        };
        player.Playlist.Changed += (_, _) =>
        {
            refreshSong();
            CommandManager.InvalidateRequerySuggested();
        };

        refreshSong();
        refreshState();
        refreshPosition();
    }

    /// <summary>Taste ▶.</summary>
    public ICommand PlayCommand { get; }

    /// <summary>Taste ❚❚.</summary>
    public ICommand PauseCommand { get; }

    /// <summary>Taste ■.</summary>
    public ICommand StopCommand { get; }

    /// <summary>Taste ◀◀ (zurückspulen).</summary>
    public ICommand RewindCommand { get; }

    /// <summary>Taste ▶▶ (vorspulen).</summary>
    public ICommand FastForwardCommand { get; }

    /// <summary>Taste |◀◀ (vorheriger Titel, "AMS").</summary>
    public ICommand PreviousCommand { get; }

    /// <summary>Taste ▶▶| (nächster Titel, "AMS").</summary>
    public ICommand NextCommand { get; }

    /// <summary>
    /// Titel, der mit |◀◀ gespielt würde, z. B. "03. Interpret – Titel"
    /// (Tipp im Tooltip; leer ohne Kassette).
    /// </summary>
    public string PreviousTrackHint { get; private set => SetProperty(ref field, value); } = string.Empty;

    /// <summary>
    /// Titel, der mit ▶▶| gespielt würde, z. B. "05. Interpret – Titel"
    /// (Tipp im Tooltip; leer ohne Kassette).
    /// </summary>
    public string NextTrackHint { get; private set => SetProperty(ref field, value); } = string.Empty;

    /// <summary>Titelnummer, z. B. "TRACK 03/12".</summary>
    public string TrackText { get; private set => SetProperty(ref field, value); } = string.Empty;

    /// <summary>"INTERPRET – TITEL" in Großbuchstaben (LED-typisch).</summary>
    public string TitleText { get; private set => SetProperty(ref field, value); } = string.Empty;

    /// <summary>Albumname in Großbuchstaben.</summary>
    public string AlbumText { get; private set => SetProperty(ref field, value); } = string.Empty;

    /// <summary>Beschriftung des Kassettenetiketts (Mixtape-Name, sonst Album bzw. Titel).</summary>
    public string CassetteLabel { get; private set => SetProperty(ref field, value); } = string.Empty;

    /// <summary>
    /// Farbe der eingelegten Kassette – dieselbe wie auf dem Rücken im Regal
    /// (abgeleitet vom Namen der Mixtape-/Tape-Datei).
    /// </summary>
    public Color CassetteColor { get; private set => SetProperty(ref field, value); } = CassetteColors.Default;

    /// <summary>Zählwerk: abgelaufene Zeit "mm:ss".</summary>
    public string TimeText { get; private set => SetProperty(ref field, value); } = "00:00";

    /// <summary>Gesamtdauer, z. B. "TOTAL 05:31".</summary>
    public string TotalText { get; private set => SetProperty(ref field, value); } = string.Empty;

    /// <summary>Bandmenge der linken Spule (1 = Titelanfang).</summary>
    public double TapeLeft { get; private set => SetProperty(ref field, value); } = 1.0;

    /// <summary>Bandmenge der rechten Spule (1 = Titelende).</summary>
    public double TapeRight { get; private set => SetProperty(ref field, value); }

    /// <summary>Statuslampe PLAY.</summary>
    public bool IsPlaying { get; private set => SetProperty(ref field, value); }

    /// <summary>Statuslampe PAUSE.</summary>
    public bool IsPaused { get; private set => SetProperty(ref field, value); }

    /// <summary>Statuslampe STOP.</summary>
    public bool IsStopped { get; private set => SetProperty(ref field, value); }

    /// <summary>True, wenn eine Kassette (Titel) eingelegt ist.</summary>
    public bool IsLoaded { get; private set => SetProperty(ref field, value); }

    /// <summary>Lautstärke 0..1 für den Drehregler.</summary>
    public double Volume
    {
        get => player.Engine.Volume;
        set => player.Engine.Volume = (float)value;
    }

    /// <summary>Lautstärke als LED-Text, z. B. "VOL 80".</summary>
    public string VolumeText => $"VOL {MathF.Round(player.Engine.Volume * 100f):00}";

    /// <summary>Lautstärke als Stufe 0–10 wie auf dem Rad eines Walkmans, z. B. "7".</summary>
    public string VolumeLevelText => MathF.Round(player.Engine.Volume * 10f).ToString("0", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>Schalter "AUTO LEVEL" (Lautstärke-Normalisierung).</summary>
    public bool AutoLevel
    {
        get => player.Normalizer.Enabled;
        set => player.Normalizer.Enabled = value;
    }

    /// <summary>Taste RANDOM: nächster Titel per Zufall.</summary>
    public bool Random
    {
        get => player.Order.IsRandom;
        set => player.Order.IsRandom = value;
    }

    /// <summary>Taste REPEAT: aktuellen Titel wiederholen.</summary>
    public bool Repeat
    {
        get => player.Order.IsRepeat;
        set => player.Order.IsRepeat = value;
    }

    /// <summary>Taste AUTO REVERSE: nach dem letzten Titel von vorn beginnen.</summary>
    public bool AutoReverse
    {
        get => player.Order.IsAutoReverse;
        set => player.Order.IsAutoReverse = value;
    }

    /// <summary>
    /// Aktualisiert die Tipps von |◀◀ und ▶▶| – mit derselben Logik wie
    /// AudioPlayer.Previous/Next (Umlauf am Kassettenende; mit RANDOM der
    /// bereits ausgewürfelte bzw. zuvor gehörte Titel).
    /// </summary>
    private void refreshTrackHints()
    {
        PreviousTrackHint = describeTrack(player.Order.PeekPreviousIndex());
        NextTrackHint = describeTrack(player.Order.GetNextIndex());
    }

    /// <summary>
    /// Beschreibt einen Titel der Kassette als "Plays Nr. Interpret – Titel".
    /// Blockiert nie: Sind die Tags noch nicht gelesen, erscheint zunächst der
    /// Dateiname, und die Tags werden im Hintergrund nachgeladen.
    /// </summary>
    /// <param name="index">Index in der Playlist oder -1.</param>
    /// <returns>Beschreibung oder Leerstring (blendet den Tipp aus).</returns>
    private string describeTrack(int index)
    {
        if (index < 0)
        {
            return string.Empty;
        }

        Song song = player.Playlist.Songs[index];
        if (!song.IsMetadataLoaded)
        {
            preloadHintMetadata(song);
        }

        return $"Plays {index + 1:00}. {song.DisplayName}";
    }

    /// <summary>
    /// Liest die Tags eines Titels im Hintergrund und baut danach die Tipps
    /// neu auf (die Fortsetzung läuft im UI-Thread). Das Lesen wirft nicht –
    /// Fehler liefern leere Metadaten.
    /// </summary>
    /// <param name="song">Titel ohne geladene Metadaten.</param>
    private async void preloadHintMetadata(Song song)
    {
        await Task.Run(() => song.Metadata);
        refreshTrackHints();
    }

    /// <summary>
    /// Taste ■: stoppt die Kassette bzw. schaltet das Radio ab (die Kassette liegt danach wieder an ihrer Stelle).
    /// </summary>
    private void stop()
    {
        if (player.IsLiveInput)
        {
            player.StopLive();
        }
        else
        {
            player.Engine.Stop();
        }
    }

    /// <summary>
    /// Aktualisiert Titel-, Album- und Tracknummernanzeige.
    /// </summary>
    private void refreshSong()
    {
        Song? song = player.Engine.CurrentSong;
        int index = player.Playlist.CurrentIndex;
        int count = player.Playlist.Count;

        // Radio läuft: das Deck zeigt den Sender und seinen aktuellen Titel
        if (player.IsLiveInput)
        {
            TrackText = "TUNER";
            TitleText = (player.LiveInputTitle.Length > 0 ? player.LiveInputTitle : player.LiveInputName).ToUpperInvariant();
            AlbumText = player.LiveInputName.ToUpperInvariant();
            IsLoaded = false;
            return;
        }

        TrackText = count == 0 ? "NO TAPE" : index < 0 ? $"TRACK --/{count:00}" : $"TRACK {index + 1:00}/{count:00}";
        refreshTrackHints();
        CassetteColor = CassetteColors.ForName(player.CassetteName);
        IsLoaded = song is not null;

        // Etikett: Name des Mixtapes; ohne Namen das Album bzw. der Titel
        string mixtapeName = player.Playlist.Name;

        if (song is null)
        {
            TitleText = count == 0 ? "INSERT CASSETTE" : "READY";
            AlbumText = string.Empty;
            CassetteLabel = mixtapeName.Length > 0 ? mixtapeName : "AF  C-90";
            return;
        }

        string title = song.Artist is null ? song.Title : $"{song.Artist} – {song.Title}";
        TitleText = title.ToUpperInvariant();
        AlbumText = song.Album?.ToUpperInvariant() ?? string.Empty;
        CassetteLabel = mixtapeName.Length > 0 ? mixtapeName : song.Album ?? song.Title;
    }

    /// <summary>
    /// Aktualisiert Statuslampen und Tastenfreigaben.
    /// </summary>
    private void refreshState()
    {
        // Beim Radio steht die Kassette (STOP leuchtet, die Spulen drehen sich nicht)
        PlayerState state = player.Engine.State;
        bool isLive = player.Engine.IsLive;
        IsPlaying = state == PlayerState.Playing && !isLive;
        IsPaused = state == PlayerState.Paused && !isLive;
        IsStopped = isLive || (state == PlayerState.Stopped && player.Engine.IsLoaded);
        CommandManager.InvalidateRequerySuggested();
    }

    /// <summary>
    /// Aktualisiert Zählwerk und Bandwickel.
    /// </summary>
    private void refreshPosition()
    {
        if (player.Engine.IsLive)
        {
            TimeText = "LIVE";
            TotalText = string.Empty;
            return;
        }

        TimeSpan position = player.Engine.Position;
        TimeSpan duration = player.Engine.Duration;

        TimeText = formatTime(position);
        TotalText = duration > TimeSpan.Zero ? $"TOTAL {formatTime(duration)}" : string.Empty;

        double progress = duration > TimeSpan.Zero ? Math.Clamp(position / duration, 0, 1) : 0;
        TapeLeft = 1 - progress;
        TapeRight = progress;
    }

    /// <summary>
    /// Formatiert eine Zeitspanne als "mm:ss" bzw. "h:mm:ss".
    /// </summary>
    /// <param name="time">Zeitspanne.</param>
    /// <returns>Formatierte Zeit.</returns>
    private static string formatTime(TimeSpan time) =>
        time.TotalHours >= 1 ? time.ToString(@"h\:mm\:ss") : time.ToString(@"mm\:ss");
}
