using System.Windows.Input;
using AF.TapeDeck.Core;
using AF.TapeDeck.Core.Playlists;
using AF.TapeDeck.Infrastructure;

namespace AF.TapeDeck.ViewModels;

/// <summary>
/// Zustand einer Position im Musikkalender.
/// </summary>
public enum MusicCalendarCellState
{
    /// <summary>Kein Titel an dieser Position (gedimmt).</summary>
    Unavailable,

    /// <summary>Titel vorhanden (leuchtet).</summary>
    Available,

    /// <summary>Aktueller Titel (blinkt).</summary>
    Current
}

/// <summary>
/// Eine Position (Titelnummer) im Musikkalender.
/// </summary>
public sealed class MusicCalendarCellViewModel : ObservableObject
{
    /// <summary>
    /// Erstellt die Position.
    /// </summary>
    /// <param name="play">Aktion beim Anklicken.</param>
    internal MusicCalendarCellViewModel(Action<MusicCalendarCellViewModel> play) =>
        PlayCommand = new RelayCommand(() => play(this));

    /// <summary>Index des Titels in der Playlist, den diese Position anzeigt.</summary>
    public int TrackIndex { get; private set; }

    /// <summary>Angezeigte Titelnummer (1-basiert).</summary>
    public string NumberText { get; private set => SetProperty(ref field, value); } = string.Empty;

    /// <summary>Gedimmt, leuchtend oder blinkend.</summary>
    public MusicCalendarCellState State { get; private set => SetProperty(ref field, value); }

    /// <summary>Klick: Titel abspielen (ohne Wirkung bei gedimmter Position).</summary>
    public ICommand PlayCommand { get; }

    /// <summary>
    /// Ordnet der Position einen Titel zu.
    /// </summary>
    /// <param name="trackIndex">Index in der Playlist.</param>
    /// <param name="state">Neuer Zustand.</param>
    internal void Update(int trackIndex, MusicCalendarCellState state)
    {
        if (TrackIndex != trackIndex || NumberText.Length == 0)
        {
            TrackIndex = trackIndex;
            NumberText = (trackIndex + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        State = state;
    }
}

/// <summary>
/// Musikkalender im LED-Display wie bei CD-Playern der 80er/90er: eine
/// 5×5-Matrix mit Titelnummern. Vorhandene Titel leuchten, freie Positionen
/// sind gedimmt, der aktuelle Titel blinkt; ein Klick spielt den Titel.
/// Bei mehr als 25 Titeln leuchtet OVER, und die Anzeige zeigt den Block
/// mit dem aktuellen Titel (per Mausrad blätterbar).
/// Die 25 Positionen werden einmal erzeugt und nur aktualisiert.
/// </summary>
/// <example>
/// <code>
/// var calendar = new MusicCalendarViewModel(player);
/// calendar.ScrollPages(1);   // Titel 26–50 anzeigen
/// </code>
/// </example>
public sealed class MusicCalendarViewModel : ObservableObject
{
    /// <summary>Anzahl der Positionen (5 Zeilen × 5 Spalten).</summary>
    public const int PageSize = 25;

    /// <summary>Player-API.</summary>
    private readonly AudioPlayer player;

    /// <summary>Angezeigter Block (0 = Titel 1–25).</summary>
    private int page;

    /// <summary>
    /// Erstellt den Kalender und folgt den Änderungen der Kassette.
    /// </summary>
    /// <param name="player">Player-API.</param>
    public MusicCalendarViewModel(AudioPlayer player)
    {
        this.player = player;

        var cells = new MusicCalendarCellViewModel[PageSize];
        for (int position = 0; position < PageSize; position++)
        {
            cells[position] = new MusicCalendarCellViewModel(play);
        }

        Cells = cells;

        player.Playlist.CurrentIndexChanged += (_, _) => followCurrent();
        player.Playlist.Changed += (_, _) => followCurrent();
        followCurrent();
    }

    /// <summary>Die 25 Positionen in Lesereihenfolge (zeilenweise).</summary>
    public IReadOnlyList<MusicCalendarCellViewModel> Cells { get; }

    /// <summary>Lampe OVER: Die Kassette hat mehr Titel, als der Kalender gleichzeitig zeigt.</summary>
    public bool IsOver { get; private set => SetProperty(ref field, value); }

    /// <summary>Angezeigter Bereich bei mehr als 25 Titeln, z. B. "26-50" (sonst leer).</summary>
    public string PageText { get; private set => SetProperty(ref field, value); } = string.Empty;

    /// <summary>
    /// Blättert um ganze Blöcke (z. B. per Mausrad).
    /// </summary>
    /// <param name="delta">+1 = nächster Block, -1 = vorheriger.</param>
    public void ScrollPages(int delta)
    {
        int newPage = Math.Clamp(page + delta, 0, lastPage());
        if (newPage != page)
        {
            page = newPage;
            refresh();
        }
    }

    /// <summary>
    /// Zeigt den Block mit dem aktuellen Titel und aktualisiert alle Positionen.
    /// </summary>
    private void followCurrent()
    {
        int current = player.Playlist.CurrentIndex;
        page = current >= 0 ? current / PageSize : Math.Min(page, lastPage());
        refresh();
    }

    /// <summary>
    /// Aktualisiert Nummern und Zustände des angezeigten Blocks.
    /// </summary>
    private void refresh()
    {
        Playlist playlist = player.Playlist;
        int count = playlist.Count;
        int current = playlist.CurrentIndex;
        int first = page * PageSize;

        for (int position = 0; position < PageSize; position++)
        {
            int trackIndex = first + position;
            MusicCalendarCellState state = trackIndex >= count ? MusicCalendarCellState.Unavailable
                : trackIndex == current ? MusicCalendarCellState.Current
                : MusicCalendarCellState.Available;
            Cells[position].Update(trackIndex, state);
        }

        IsOver = count > PageSize;
        PageText = IsOver ? $"{first + 1}-{first + PageSize}" : string.Empty;
    }

    /// <summary>
    /// Letzter Block mit Titeln.
    /// </summary>
    /// <returns>Index des letzten Blocks (mindestens 0).</returns>
    private int lastPage() => Math.Max(0, (player.Playlist.Count - 1) / PageSize);

    /// <summary>
    /// Klick auf eine Position: vorhandenen Titel abspielen.
    /// </summary>
    /// <param name="cell">Angeklickte Position.</param>
    private void play(MusicCalendarCellViewModel cell)
    {
        if (cell.State != MusicCalendarCellState.Unavailable)
        {
            player.PlayAt(cell.TrackIndex);
        }
    }
}
