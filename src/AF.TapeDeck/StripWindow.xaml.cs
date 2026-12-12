using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using AF.TapeDeck.Infrastructure;
using AF.TapeDeck.ViewModels;

namespace AF.TapeDeck;

/// <summary>
/// Strip-Modus: schmale Leiste statt des ganzen Racks, immer im Vordergrund.
/// Sie bedient denselben Player wie das Deck; zurück zum Deck geht es über ⤢,
/// Strg+M oder Alt+F4. Die Position bleibt über Programmstarts hinweg erhalten.
/// </summary>
/// <example>
/// <code>
/// var strip = new StripWindow(viewModel);
/// strip.DeckRequested += (_, _) => showDeck();
/// strip.Show();
/// </code>
/// </example>
public partial class StripWindow : Window
{
    /// <summary>Abstand zum Rand des Arbeitsbereichs bei der Standardposition.</summary>
    private const double ScreenMargin = 12.0;

    /// <summary>MonitorFromWindow: nächstgelegenen Bildschirm liefern.</summary>
    private const uint MonitorDefaultToNearest = 2;

    private readonly MainViewModel viewModel;

    /// <summary>True, sobald die Leiste wirklich schließen soll (sonst führt Schließen zurück zum Deck).</summary>
    private bool isClosingForGood;

    /// <summary>
    /// Erstellt die Leiste für das angegebene ViewModel und stellt die Position
    /// der letzten Sitzung wieder her.
    /// </summary>
    /// <param name="viewModel">Wurzel-ViewModel (dasselbe wie beim Deck).</param>
    public StripWindow(MainViewModel viewModel)
    {
        this.viewModel = viewModel;
        InitializeComponent();
        DataContext = viewModel;

        // Gespeicherte Position nur übernehmen, wenn sie noch auf einem Bildschirm liegt
        DisplaySettings settings = DisplaySettingsStore.Load();
        if (settings.StripLeft is double left && settings.StripTop is double top && isOnVirtualScreen(left, top))
        {
            WindowStartupLocation = WindowStartupLocation.Manual;
            Left = left;
            Top = top;
            Loaded += (_, _) => keepOnScreen();
        }
        else
        {
            // Unbekannt: nach dem Messen unten rechts über der Taskleiste platzieren
            Loaded += (_, _) => placeAtDefaultPosition();
        }
    }

    /// <summary>Zurück zum großen Deck (⤢, Strg+M oder Alt+F4).</summary>
    public event EventHandler? DeckRequested;

    /// <summary>Das Kassettenfenster (Playlist) soll geöffnet werden (Klick auf die Kassette).</summary>
    public event EventHandler? CassetteRequested;

    /// <summary>
    /// Schließt die Leiste endgültig und merkt sich ihre Position
    /// (Rückkehr zum Deck oder Programmende).
    /// </summary>
    public void CloseForGood()
    {
        isClosingForGood = true;
        Close();
    }

    /// <summary>
    /// Schließen (z. B. Alt+F4) bedeutet im Strip-Modus „zurück zum Deck“;
    /// beim endgültigen Schließen wird die Position gespeichert.
    /// </summary>
    /// <param name="e">Ereignisdaten.</param>
    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        if (!isClosingForGood)
        {
            e.Cancel = true;
            DeckRequested?.Invoke(this, EventArgs.Empty);
            return;
        }

        double left = Left;
        double top = Top;
        DisplaySettingsStore.Update(settings =>
        {
            settings.StripLeft = left;
            settings.StripTop = top;
        });
        base.OnClosing(e);
    }

    /// <summary>
    /// Ziehen an freien Flächen verschiebt die Leiste.
    /// </summary>
    private void onWindowMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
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
    /// Taste ⤢: zurück zum großen Deck.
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
    /// Klick auf die Kassette: Kassettenfenster öffnen. Reagiert schon beim
    /// Drücken und verbraucht das Ereignis, damit kein Fenster-Ziehen beginnt.
    /// </summary>
    private void onCassetteClicked(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        CassetteRequested?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Zeigt beim Ziehen über die Leiste an, ob ein Drop möglich ist.
    /// </summary>
    private void onDragOver(object sender, DragEventArgs e)
    {
        e.Effects = DropHelper.ContainsAudio(e.Data) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    /// <summary>
    /// Auf die Leiste gezogene Dateien/Ordner kommen auf die Kassette (wie beim Deck).
    /// </summary>
    private async void onDrop(object sender, DragEventArgs e)
    {
        if (DropHelper.TryGetPaths(e.Data, out string[]? paths))
        {
            await viewModel.Playlist.OpenPathsAsync(paths);
        }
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
    /// Schiebt die Leiste vollständig in den Arbeitsbereich des Bildschirms,
    /// auf dem sie liegt (z. B. nach einer geänderten Taskleiste oder Auflösung).
    /// </summary>
    private void keepOnScreen()
    {
        if (getMonitorWorkArea() is not Rect workArea)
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
    /// <returns>True, wenn die Leiste dort sichtbar wäre.</returns>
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
