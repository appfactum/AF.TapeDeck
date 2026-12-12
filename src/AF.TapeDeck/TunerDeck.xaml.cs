using System.Windows;
using System.Windows.Controls;
using AF.TapeDeck.Core;
using AF.TapeDeck.Core.Radio;
using AF.TapeDeck.ViewModels;

namespace AF.TapeDeck;

/// <summary>
/// Radio-Tuner als Gerät im Rack zwischen Player und Recorder. Ausgeschaltet
/// ist er nicht sichtbar und hat kein ViewModel. Eingeschaltet wird er über
/// <see cref="SwitchOn"/> (Taste TUNER am Player), ausgeschaltet über seine
/// Netztaste oder <see cref="SwitchOff"/>: Läuft gerade das Radio, kehrt der
/// Player zur Kassette zurück.
/// </summary>
/// <example>
/// <code>
/// tunerUnit.SwitchOn(player, tunerOutput);
/// tunerUnit.SwitchOff();
/// </code>
/// </example>
public partial class TunerDeck : UserControl
{
    /// <summary>ViewModel des eingeschalteten Tuners (<c>null</c> = aus).</summary>
    private TunerViewModel? viewModel;

    /// <summary>
    /// Erstellt den (ausgeschalteten) Tuner.
    /// </summary>
    public TunerDeck()
    {
        InitializeComponent();
    }

    /// <summary>Der Tuner wurde ein- oder ausgeschaltet (<see cref="IsOn"/> hat sich geändert).</summary>
    public event EventHandler? PowerChanged;

    /// <summary>Taste REC: das Radio soll aufgenommen bzw. die Aufnahme beendet werden.</summary>
    public event EventHandler? RecordRequested;

    /// <summary>True, solange der Tuner eingeschaltet ist.</summary>
    public bool IsOn => viewModel is not null;

    /// <summary>
    /// Schaltet den Tuner ein und spielt gleich den zuletzt gehörten Sender.
    /// </summary>
    /// <param name="player">Player, über dessen Signalkette das Radio läuft.</param>
    /// <param name="output">Ausgang des Tuners für den Recorder.</param>
    public void SwitchOn(AudioPlayer player, RadioOutput output)
    {
        ArgumentNullException.ThrowIfNull(player);
        ArgumentNullException.ThrowIfNull(output);
        if (viewModel is not null)
        {
            return;
        }

        var tuner = new TunerViewModel(player, output);
        tuner.MessageRequested += onMessageRequested;
        viewModel = tuner;
        DataContext = tuner;
        Visibility = Visibility.Visible;
        PowerChanged?.Invoke(this, EventArgs.Empty);

        // Wie beim echten Tuner: Einschalten bringt den zuletzt gehörten Sender zurück
        tuner.TuneToLastStation();
    }

    /// <summary>
    /// Schaltet den Tuner aus: Radio abschalten (der Player kehrt zur Kassette
    /// zurück), Suchfenster schließen, Gerät aus dem Rack nehmen.
    /// </summary>
    public void SwitchOff()
    {
        if (viewModel is not { } tuner)
        {
            return;
        }

        StationSearchWindow.CloseFor(tuner);
        PresetListWindow.CloseFor(tuner);
        tuner.MessageRequested -= onMessageRequested;
        tuner.Dispose();
        viewModel = null;
        DataContext = null;
        Visibility = Visibility.Collapsed;
        PowerChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Netztaste des Tuners: ausschalten.
    /// </summary>
    private void onPowerClicked(object sender, RoutedEventArgs e) => SwitchOff();

    /// <summary>
    /// REC: Aufnahme des Radios anfordern (das Hauptfenster schaltet den Recorder dazu).
    /// </summary>
    private void onRecordClicked(object sender, RoutedEventArgs e) => RecordRequested?.Invoke(this, EventArgs.Empty);

    /// <summary>
    /// SEARCH …: Sendersuche öffnen.
    /// </summary>
    private void onSearchClicked(object sender, RoutedEventArgs e)
    {
        if (viewModel is { } tuner && Window.GetWindow(this) is { } owner)
        {
            StationSearchWindow.ShowFor(owner, tuner);
        }
    }

    /// <summary>
    /// LIST … unter PRESET: Preset-Liste öffnen (Reihenfolge per Drag-and-drop).
    /// </summary>
    private void onPresetListClicked(object sender, RoutedEventArgs e)
    {
        if (viewModel is { } tuner && Window.GetWindow(this) is { } owner)
        {
            PresetListWindow.ShowFor(owner, tuner);
        }
    }

    /// <summary>
    /// Zeigt eine Meldung des Tuners im Stil des Players.
    /// </summary>
    private void onMessageRequested(string title, string message, DeckMessageKind kind) =>
        DeckMessage.Show(Window.GetWindow(this) is { IsVisible: true } window ? window : null, title, message, kind);
}
