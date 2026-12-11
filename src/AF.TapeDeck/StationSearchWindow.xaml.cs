using System.Globalization;
using System.Net.Http;
using System.Windows;
using System.Windows.Input;
using AF.TapeDeck.Core.Radio;
using AF.TapeDeck.ViewModels;

namespace AF.TapeDeck;

/// <summary>
/// Sendersuche des Tuners (radio-browser.info). Nicht modal, je Tuner höchstens
/// einmal geöffnet; ein Doppelklick, Enter auf einem Treffer oder TUNE IN
/// schaltet den Sender am Tuner ein.
/// </summary>
/// <example>
/// <code>
/// StationSearchWindow.ShowFor(mainWindow, tunerViewModel);
/// </code>
/// </example>
public partial class StationSearchWindow : Window
{
    /// <summary>Offenes Suchfenster je Tuner.</summary>
    private static readonly Dictionary<TunerViewModel, StationSearchWindow> OpenWindows = [];

    /// <summary>Tuner, an dem die Sender eingeschaltet werden.</summary>
    private readonly TunerViewModel tuner;

    /// <summary>Abbruch der laufenden Suche.</summary>
    private CancellationTokenSource? searchCancellation;

    /// <summary>
    /// Erstellt das Fenster.
    /// </summary>
    /// <param name="tuner">Tuner.</param>
    private StationSearchWindow(TunerViewModel tuner)
    {
        this.tuner = tuner;
        InitializeComponent();
        Loaded += (_, _) => searchBox.Focus();
    }

    /// <summary>
    /// Öffnet die Suche für einen Tuner (oder holt die offene nach vorn).
    /// </summary>
    /// <param name="owner">Besitzerfenster (der Player).</param>
    /// <param name="tuner">Tuner.</param>
    public static void ShowFor(Window owner, TunerViewModel tuner)
    {
        if (OpenWindows.TryGetValue(tuner, out StationSearchWindow? existing))
        {
            existing.Activate();
            return;
        }

        var window = new StationSearchWindow(tuner) { Owner = owner };
        OpenWindows[tuner] = window;
        window.Closed += (_, _) => OpenWindows.Remove(tuner);
        window.Show();
    }

    /// <summary>
    /// Schließt die Suche eines Tuners (z. B. beim Ausschalten).
    /// </summary>
    /// <param name="tuner">Tuner.</param>
    public static void CloseFor(TunerViewModel tuner)
    {
        if (OpenWindows.TryGetValue(tuner, out StationSearchWindow? window))
        {
            window.Close();
        }
    }

    /// <summary>
    /// Beim Schließen eine laufende Suche abbrechen.
    /// </summary>
    /// <param name="e">Ereignisdaten.</param>
    protected override void OnClosed(EventArgs e)
    {
        searchCancellation?.Cancel();
        searchCancellation?.Dispose();
        searchCancellation = null;
        base.OnClosed(e);
    }

    /// <summary>
    /// SEARCH (oder Enter im Suchfeld): Sender suchen und anzeigen.
    /// </summary>
    private async void onSearchClicked(object sender, RoutedEventArgs e)
    {
        string text = searchBox.Text.Trim();
        if (text.Length < 2)
        {
            statusText.Text = "Please enter at least two letters.";
            return;
        }

        searchCancellation?.Cancel();
        searchCancellation?.Dispose();
        var cancellation = new CancellationTokenSource();
        searchCancellation = cancellation;
        statusText.Text = "Searching …";

        try
        {
            IReadOnlyList<RadioStation> stations = await tuner.SearchAsync(text, cancellation.Token);
            if (cancellation.IsCancellationRequested)
            {
                return;
            }

            resultList.ItemsSource = stations;
            if (stations.Count > 0)
            {
                resultList.SelectedIndex = 0;
                resultList.ScrollIntoView(stations[0]);
            }

            statusText.Text = stations.Count == 0
                ? $"No station found for “{text}”."
                : string.Create(CultureInfo.CurrentCulture, $"{stations.Count} stations, the most popular first. Double-click to listen; to store: MEMORY on the tuner, then a preset key.");
        }
        catch (OperationCanceledException)
        {
            // Neue Suche oder Fenster geschlossen
        }
        catch (HttpRequestException ex)
        {
            statusText.Text = $"The station database is not reachable right now: {ex.Message}";
        }
    }

    /// <summary>
    /// TUNE IN: markierten Sender einschalten.
    /// </summary>
    private void onTuneInClicked(object sender, RoutedEventArgs e) => tuneInSelected();

    /// <summary>
    /// Doppelklick auf einen Treffer: einschalten.
    /// </summary>
    private void onResultDoubleClick(object sender, MouseButtonEventArgs e) => tuneInSelected();

    /// <summary>
    /// Enter in der Trefferliste: einschalten (statt erneut zu suchen).
    /// </summary>
    private void onResultKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            tuneInSelected();
        }
    }

    /// <summary>
    /// Schaltet den markierten Sender am Tuner ein.
    /// </summary>
    private void tuneInSelected()
    {
        if (resultList.SelectedItem is RadioStation station)
        {
            tuner.TuneTo(station);
            statusText.Text = $"Tuned in: {station.Name}. To store it: MEMORY on the tuner, then a preset key.";
        }
    }

    /// <summary>
    /// CLOSE.
    /// </summary>
    private void onCloseClicked(object sender, RoutedEventArgs e) => Close();

    /// <summary>
    /// Rahmenloses Fenster: Ziehen an freien Flächen verschiebt den Dialog.
    /// </summary>
    private void onWindowMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed)
        {
            DragMove();
        }
    }
}
