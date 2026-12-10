using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace AF.TapeDeck.Infrastructure;

/// <summary>
/// Meldet, wenn Windows das Einlegen oder Entnehmen eines Datenträgers
/// signalisiert (WM_DEVICECHANGE mit DBT_DEVICEARRIVAL bzw.
/// DBT_DEVICEREMOVECOMPLETE für ein Laufwerk). Windows schickt diese
/// Meldungen an alle Hauptfenster – es ist kein Abfragen (Polling) nötig.
/// </summary>
/// <example>
/// <code>
/// var watcher = new MediaChangeWatcher(this);           // im OnSourceInitialized des Fensters
/// watcher.VolumesChanged += (_, _) => rescanDrives();
/// </code>
/// </example>
public sealed class MediaChangeWatcher : IDisposable
{
    /// <summary>WM_DEVICECHANGE.</summary>
    private const int WmDeviceChange = 0x0219;

    /// <summary>DBT_DEVICEARRIVAL: Datenträger eingelegt bzw. Gerät angeschlossen.</summary>
    private const int DbtDeviceArrival = 0x8000;

    /// <summary>DBT_DEVICEREMOVECOMPLETE: Datenträger entnommen bzw. Gerät entfernt.</summary>
    private const int DbtDeviceRemoveComplete = 0x8004;

    /// <summary>DBT_DEVTYP_VOLUME: Die Meldung betrifft ein Laufwerk.</summary>
    private const int DbtDevTypVolume = 0x0002;

    /// <summary>Fensterquelle mit dem Nachrichten-Hook.</summary>
    private readonly HwndSource source;

    /// <summary>
    /// Hängt sich an die Fensternachrichten. Das Fenster muss bereits ein
    /// Handle haben (frühestens in <see cref="Window.OnSourceInitialized"/>).
    /// </summary>
    /// <param name="window">Hauptfenster.</param>
    /// <exception cref="InvalidOperationException">Das Fenster hat noch kein Handle.</exception>
    public MediaChangeWatcher(Window window)
    {
        ArgumentNullException.ThrowIfNull(window);
        source = HwndSource.FromHwnd(new WindowInteropHelper(window).Handle)
                 ?? throw new InvalidOperationException("The window has no handle yet.");
        source.AddHook(wndProc);
    }

    /// <summary>Ein Laufwerk hat einen Datenträger erhalten oder verloren (im UI-Thread).</summary>
    public event EventHandler? VolumesChanged;

    /// <summary>
    /// Entfernt den Nachrichten-Hook.
    /// </summary>
    public void Dispose() => source.RemoveHook(wndProc);

    /// <summary>
    /// Wertet WM_DEVICECHANGE aus; andere Nachrichten bleiben unberührt.
    /// </summary>
    private IntPtr wndProc(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (message == WmDeviceChange && lParam != IntPtr.Zero)
        {
            int eventType = wParam.ToInt32();
            if (eventType is DbtDeviceArrival or DbtDeviceRemoveComplete)
            {
                // DEV_BROADCAST_HDR: dbch_size (4 Bytes), dbch_devicetype (4 Bytes), …
                int deviceType = Marshal.ReadInt32(lParam, 4);
                if (deviceType == DbtDevTypVolume)
                {
                    VolumesChanged?.Invoke(this, EventArgs.Empty);
                }
            }
        }

        return IntPtr.Zero;
    }
}
