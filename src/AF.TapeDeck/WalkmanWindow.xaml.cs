using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using AF.TapeDeck.Infrastructure;
using AF.TapeDeck.ViewModels;

namespace AF.TapeDeck;

/// <summary>
/// Walkman-Modus: kleiner Mini-Player statt des ganzen Racks. Zwei Formen –
/// das Gerät (Kassettenfenster, Tasten oben, Lautstärkerad) und eine schmale
/// Leiste –, wahlweise immer im Vordergrund. Er bedient denselben Player wie das
/// Deck; Zurück zum Deck geht über ⤢ DECK, Strg+M oder Alt+F4. Form, ON TOP und
/// Position bleiben über Programmstarts hinweg erhalten.
/// </summary>
/// <example>
/// <code>
/// var walkman = new WalkmanWindow(viewModel);
/// walkman.DeckRequested += (_, _) => showDeck();
/// walkman.Show();
/// </code>
/// </example>
public partial class WalkmanWindow : Window
{
    /// <summary>Abstand zum Rand des Arbeitsbereichs bei der Standardposition.</summary>
    private const double ScreenMargin = 12.0;

    /// <summary>MonitorFromWindow: nächstgelegenen Bildschirm liefern.</summary>
    private const uint MonitorDefaultToNearest = 2;

    private readonly MainViewModel viewModel;

    /// <summary>True, sobald das Programm endet: Schließen wird dann nicht mehr abgefangen.</summary>
    private bool isClosingForShutdown;

    /// <summary>
    /// Erstellt den Walkman für das angegebene ViewModel und stellt Form,
    /// ON TOP und Position der letzten Sitzung wieder her.
    /// </summary>
    /// <param name="viewModel">Wurzel-ViewModel (dasselbe wie beim Deck).</param>
    public WalkmanWindow(MainViewModel viewModel)
    {
        this.viewModel = viewModel;
        InitializeComponent();
        DataContext = viewModel;

        DisplaySettings settings = DisplaySettingsStore.Load();
        onTopToggle.IsChecked = settings.WalkmanOnTop;
        Topmost = settings.WalkmanOnTop;
        applyForm(settings.WalkmanStrip);

        // Gespeicherte Position nur übernehmen, wenn sie noch auf einem Bildschirm liegt
        if (settings.WalkmanLeft is double left && settings.WalkmanTop is double top && isOnVirtualScreen(left, top))
        {
            WindowStartupLocation = WindowStartupLocation.Manual;
            Left = left;
            Top = top;
        }
        else
        {
            // Unbekannt: erst nach dem Messen unten rechts über der Taskleiste platzieren
            Loaded += (_, _) => placeAtDefaultPosition();
        }

        // Wechsel der Form ändert die Größe: dabei vollständig auf dem Bildschirm bleiben
        SizeChanged += (_, _) => keepOnScreen();
    }

    /// <summary>Zurück zum großen Deck (⤢ DECK, Strg+M oder Alt+F4).</summary>
    public event EventHandler? DeckRequested;

    /// <summary>Das Kassettenfenster (Playlist) soll geöffnet werden (⏏ oder Klick auf die Kassette).</summary>
    public event EventHandler? CassetteRequested;

    /// <summary>True, wenn der Walkman als schmale Leiste angezeigt wird.</summary>
    public bool IsStrip => stripPanel.Visibility == Visibility.Visible;

    /// <summary>
    /// Schließt den Walkman endgültig, z. B. beim Beenden des Programms
    /// (sonst führt Schließen zurück zum Deck).
    /// </summary>
    public void CloseForShutdown()
    {
        isClosingForShutdown = true;
        Close();
    }

    /// <summary>
    /// Speichert Form, ON TOP und Position für den nächsten Walkman-Modus.
    /// </summary>
    public void SaveSettings()
    {
        bool isStrip = IsStrip;
        bool isOnTop = onTopToggle.IsChecked == true;
        double left = Left;
        double top = Top;
        DisplaySettingsStore.Update(settings =>
        {
            settings.WalkmanStrip = isStrip;
            settings.WalkmanOnTop = isOnTop;
            settings.WalkmanLeft = left;
            settings.WalkmanTop = top;
        });
    }

    /// <summary>
    /// Schließen (z. B. Alt+F4) bedeutet im Walkman-Modus „zurück zum Deck“ –
    /// außer das Programm endet gerade.
    /// </summary>
    /// <param name="e">Ereignisdaten.</param>
    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        if (!isClosingForShutdown)
        {
            e.Cancel = true;
            DeckRequested?.Invoke(this, EventArgs.Empty);
            return;
        }

        SaveSettings();
        base.OnClosing(e);
    }

    /// <summary>
    /// Ziehen an freien Flächen verschiebt den Walkman; ein Doppelklick
    /// wechselt zwischen Gerät und Leiste.
    /// </summary>
    private void onWindowMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2)
        {
            applyForm(!IsStrip);
            return;
        }

        if (e.ButtonState == MouseButtonState.Pressed)
        {
            DragMove();
        }
    }

    /// <summary>
    /// Strg+M: zurück zum Deck.
    /// </summary>
    private void onWindowKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.M && Keyboard.Modifiers == ModifierKeys.Control)
        {
            e.Handled = true;
            DeckRequested?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>
    /// Taste ON TOP: immer im Vordergrund ein/aus.
    /// </summary>
    private void onOnTopClicked(object sender, RoutedEventArgs e) =>
        Topmost = onTopToggle.IsChecked == true;

    /// <summary>
    /// Taste STRIP bzw. ▣: wechselt zwischen Gerät und Leiste.
    /// </summary>
    private void onStripClicked(object sender, RoutedEventArgs e) => applyForm(!IsStrip);

    /// <summary>
    /// Taste ⤢ DECK: zurück zum großen Deck.
    /// </summary>
    private void onDeckClicked(object sender, RoutedEventArgs e) =>
        DeckRequested?.Invoke(this, EventArgs.Empty);

    /// <summary>
    /// Taste ▶/⏸: startet die Wiedergabe bzw. hält sie an. Läuft das Radio
    /// (Pause dort nicht möglich), schaltet sie zurück zur Kassette.
    /// </summary>
    private void onPlayPauseClicked(object sender, RoutedEventArgs e)
    {
        DeckViewModel deck = viewModel.Deck;
        ICommand command = !deck.IsPlaying
            ? deck.PlayCommand
            : deck.PauseCommand.CanExecute(null) ? deck.PauseCommand : deck.PlayCommand;

        if (command.CanExecute(null))
        {
            command.Execute(null);
        }
    }

    /// <summary>
    /// Taste ⏏: Kassettenfenster öffnen.
    /// </summary>
    private void onEjectClicked(object sender, RoutedEventArgs e) =>
        CassetteRequested?.Invoke(this, EventArgs.Empty);

    /// <summary>
    /// Klick auf die Kassette: Kassettenfenster öffnen. Reagiert schon beim
    /// Drücken und verbraucht das Ereignis, damit kein Fenster-Ziehen beginnt.
    /// </summary>
    private void onCassetteDoorClicked(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        CassetteRequested?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Zeigt beim Ziehen über den Walkman an, ob ein Drop möglich ist.
    /// </summary>
    private void onDragOver(object sender, DragEventArgs e)
    {
        e.Effects = DropHelper.ContainsAudio(e.Data) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    /// <summary>
    /// Auf den Walkman gezogene Dateien/Ordner kommen auf die Kassette (wie beim Deck).
    /// </summary>
    private async void onDrop(object sender, DragEventArgs e)
    {
        if (DropHelper.TryGetPaths(e.Data, out string[]? paths))
        {
            await viewModel.Playlist.OpenPathsAsync(paths);
        }
    }

    /// <summary>
    /// Zeigt den Walkman als Gerät oder als Leiste.
    /// </summary>
    /// <param name="asStrip">True = Leiste.</param>
    private void applyForm(bool asStrip)
    {
        walkmanPanel.Visibility = asStrip ? Visibility.Collapsed : Visibility.Visible;
        stripPanel.Visibility = asStrip ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>
    /// Erste Platzierung ohne gespeicherte Position: unten rechts im
    /// Arbeitsbereich des Hauptbildschirms (über der Taskleiste).
    /// </summary>
    private void placeAtDefaultPosition()
    {
        Rect workArea = SystemParameters.WorkArea;
        Left = workArea.Right - ActualWidth - ScreenMargin;
        Top = workArea.Bottom - ActualHeight - ScreenMargin;
    }

    /// <summary>
    /// Schiebt das Fenster vollständig in den Arbeitsbereich des Bildschirms,
    /// auf dem es liegt (z. B. wenn die Leiste unten am Rand zum Gerät aufklappt).
    /// </summary>
    private void keepOnScreen()
    {
        if (!IsLoaded || getMonitorWorkArea() is not Rect workArea)
        {
            return;
        }

        double maximumLeft = Math.Max(workArea.Left, workArea.Right - ActualWidth);
        double maximumTop = Math.Max(workArea.Top, workArea.Bottom - ActualHeight);
        Left = Math.Clamp(Left, workArea.Left, maximumLeft);
        Top = Math.Clamp(Top, workArea.Top, maximumTop);
    }

    /// <summary>
    /// Prüft, ob die linke obere Ecke (mit etwas Fläche) auf einem der Bildschirme liegt.
    /// </summary>
    /// <param name="left">Linke Kante in geräteunabhängigen Pixeln.</param>
    /// <param name="top">Obere Kante in geräteunabhängigen Pixeln.</param>
    /// <returns>True, wenn der Walkman dort sichtbar wäre.</returns>
    private static bool isOnVirtualScreen(double left, double top)
    {
        var virtualScreen = new Rect(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop,
            SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight);
        return virtualScreen.Contains(new Point(left + 40, top + 40));
    }

    /// <summary>
    /// Ermittelt den Arbeitsbereich (ohne Taskleiste) des Bildschirms, auf dem
    /// das Fenster liegt, in geräteunabhängigen Pixeln.
    /// </summary>
    /// <returns>Arbeitsbereich oder <c>null</c>, wenn er nicht ermittelt werden kann.</returns>
    private Rect? getMonitorWorkArea()
    {
        IntPtr windowHandle = new WindowInteropHelper(this).Handle;
        if (windowHandle == IntPtr.Zero || PresentationSource.FromVisual(this)?.CompositionTarget is not { } target)
        {
            return null;
        }

        IntPtr monitor = monitorFromWindow(windowHandle, MonitorDefaultToNearest);
        var monitorInfo = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        if (monitor == IntPtr.Zero || !getMonitorInfo(monitor, ref monitorInfo))
        {
            return null;
        }

        // Gerätepixel → geräteunabhängige Pixel (berücksichtigt die Skalierung des Bildschirms)
        Matrix fromDevice = target.TransformFromDevice;
        Point topLeft = fromDevice.Transform(new Point(monitorInfo.WorkArea.Left, monitorInfo.WorkArea.Top));
        Point bottomRight = fromDevice.Transform(new Point(monitorInfo.WorkArea.Right, monitorInfo.WorkArea.Bottom));
        return new Rect(topLeft, bottomRight);
    }

    /// <summary>
    /// Rechteck in Gerätepixeln (RECT).
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    /// <summary>
    /// Bildschirmdaten (MONITORINFO).
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
        public int Size;
        public NativeRect Monitor;
        public NativeRect WorkArea;
        public uint Flags;
    }

    /// <summary>
    /// Ermittelt den Bildschirm, auf dem ein Fenster liegt (MonitorFromWindow).
    /// </summary>
    [DllImport("user32.dll", EntryPoint = "MonitorFromWindow")]
    private static extern IntPtr monitorFromWindow(IntPtr windowHandle, uint flags);

    /// <summary>
    /// Liest Fläche und Arbeitsbereich eines Bildschirms (GetMonitorInfoW).
    /// </summary>
    [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool getMonitorInfo(IntPtr monitor, ref MonitorInfo monitorInfo);
}
