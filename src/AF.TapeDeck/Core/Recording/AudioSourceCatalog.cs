using System.Diagnostics;
using System.Runtime.InteropServices;
using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;

namespace AF.TapeDeck.Core.Recording;

/// <summary>
/// Eine Quelle für den Mitschnitt: ein Anwendungsfenster (aufgenommen wird
/// der Ton seines Prozesses samt Unterprozessen) oder der gesamte Systemton.
/// </summary>
/// <param name="ProcessId">Prozess des Fensters (0 beim Systemton).</param>
/// <param name="ProcessName">Prozessname ohne ".exe" (z. B. "spotify").</param>
/// <param name="ApplicationName">Anzeigename der Anwendung (z. B. "Spotify").</param>
/// <param name="WindowHandle">Fenster, aus dessen Titel der Titel gelesen wird (0 beim Systemton).</param>
/// <param name="WindowTitle">Fenstertitel beim Erfassen der Liste.</param>
/// <param name="IsPlayingAudio">True, wenn die Anwendung gerade Ton ausgibt.</param>
/// <example>
/// <code>
/// AudioSource spotify = AudioSourceCatalog.GetSources().First(source => source.ProcessName == "spotify");
/// </code>
/// </example>
public sealed record AudioSource(int ProcessId, string ProcessName, string ApplicationName, IntPtr WindowHandle,
    string WindowTitle, bool IsPlayingAudio)
{
    /// <summary>Quelle "gesamter Systemton".</summary>
    public static AudioSource SystemMix { get; } = new(0, string.Empty, "All system sound", IntPtr.Zero, string.Empty, false);

    /// <summary>
    /// Quelle "Radio-Tuner von AF.TAPEDECK": Der Ton kommt direkt vom Tuner
    /// (unabhängig von Lautstärke und Equalizer, auch unter Windows 10 nur das Radio).
    /// </summary>
    public static AudioSource Tuner { get; } = new(-1, "af.tapedeck.tuner", "AF.TAPEDECK Tuner", IntPtr.Zero, string.Empty, false);

    /// <summary>True beim gesamten Systemton.</summary>
    public bool IsSystemMix => ProcessId == 0;

    /// <summary>True beim eigenen Radio-Tuner.</summary>
    public bool IsTuner => ProcessId == -1;
}

/// <summary>
/// Ermittelt die Fenster, deren Ton sich mitschneiden lässt: sichtbare
/// Hauptfenster mit Titel (ohne AF.TAPEDECK selbst). Anwendungen, die gerade
/// Ton ausgeben, stehen vorn – auch wenn der Ton aus einem Unterprozess
/// kommt (Browser geben Ton in einem eigenen Audioprozess aus).
/// </summary>
/// <example>
/// <code>
/// foreach (AudioSource source in AudioSourceCatalog.GetSources())
/// {
///     Console.WriteLine($"{(source.IsPlayingAudio ? "♪" : " ")} {source.ApplicationName} – {source.WindowTitle}");
/// }
/// </code>
/// </example>
public static class AudioSourceCatalog
{
    /// <summary>WS_EX_TOOLWINDOW: Werkzeugfenster erscheinen nicht in der Taskleiste.</summary>
    private const long ExtendedStyleToolWindow = 0x00000080;

    /// <summary>GWL_EXSTYLE.</summary>
    private const int ExtendedStyleIndex = -20;

    /// <summary>GW_OWNER.</summary>
    private const uint OwnerWindow = 4;

    /// <summary>DWMWA_CLOAKED: verborgene Fenster (z. B. auf anderen virtuellen Desktops oder UWP-Hüllen).</summary>
    private const int CloakedAttribute = 14;

    /// <summary>TH32CS_SNAPPROCESS.</summary>
    private const uint SnapshotProcesses = 0x00000002;

    /// <summary>Höchstlänge eines gelesenen Fenstertitels.</summary>
    private const int MaxTitleLength = 512;

    /// <summary>Prozess, der die Rahmenfenster von Store-Apps (UWP) bereitstellt.</summary>
    private const string FrameHostProcessName = "ApplicationFrameHost";

    /// <summary>Fensterklasse des Inhaltsfensters einer Store-App (gehört dem eigentlichen App-Prozess).</summary>
    private const string CoreWindowClassName = "Windows.UI.Core.CoreWindow";

    /// <summary>
    /// Liefert alle Quellen; Anwendungen mit Ton zuerst, dann alphabetisch.
    /// </summary>
    /// <returns>Liste der Fensterquellen (ohne Systemton).</returns>
    public static IReadOnlyList<AudioSource> GetSources()
    {
        int ownProcessId = Environment.ProcessId;
        HashSet<int> audibleProcesses = getAudibleProcessTrees();
        var sources = new List<AudioSource>();
        var applicationNames = new Dictionary<int, (string ProcessName, string ApplicationName)>();

        enumWindows((windowHandle, _) =>
        {
            if (!isTaskbarWindow(windowHandle))
            {
                return true;
            }

            string title = GetWindowTitle(windowHandle);
            getWindowThreadProcessId(windowHandle, out uint processId);
            if (title.Length == 0 || processId == 0 || processId == ownProcessId)
            {
                return true;
            }

            int id = (int)processId;
            if (!applicationNames.TryGetValue(id, out (string ProcessName, string ApplicationName) names))
            {
                names = describeProcess(id);
                applicationNames[id] = names;
            }

            // Store-Apps: Der Rahmen gehört ApplicationFrameHost, der Ton dem App-Prozess im Inhaltsfenster
            if (names.ProcessName.Equals(FrameHostProcessName, StringComparison.OrdinalIgnoreCase))
            {
                id = findStoreAppProcess(windowHandle);
                if (id == 0 || id == ownProcessId)
                {
                    return true;
                }

                if (!applicationNames.TryGetValue(id, out names))
                {
                    names = describeProcess(id);
                    applicationNames[id] = names;
                }
            }

            if (names.ProcessName.Length > 0)
            {
                sources.Add(new AudioSource(id, names.ProcessName, names.ApplicationName, windowHandle, title, audibleProcesses.Contains(id)));
            }

            return true;
        }, IntPtr.Zero);

        sources.Sort(static (first, second) =>
        {
            int byAudio = second.IsPlayingAudio.CompareTo(first.IsPlayingAudio);
            if (byAudio != 0)
            {
                return byAudio;
            }

            int byName = string.Compare(first.ApplicationName, second.ApplicationName, StringComparison.CurrentCultureIgnoreCase);
            return byName != 0 ? byName : string.Compare(first.WindowTitle, second.WindowTitle, StringComparison.CurrentCultureIgnoreCase);
        });
        return sources;
    }

    /// <summary>
    /// Liest den aktuellen Titel eines Fensters.
    /// </summary>
    /// <param name="windowHandle">Fenster.</param>
    /// <returns>Titel oder leer (auch wenn das Fenster nicht mehr existiert).</returns>
    public static string GetWindowTitle(IntPtr windowHandle)
    {
        if (windowHandle == IntPtr.Zero)
        {
            return string.Empty;
        }

        char[] buffer = new char[MaxTitleLength];
        int length = getWindowText(windowHandle, buffer, buffer.Length);
        return length > 0 ? new string(buffer, 0, length) : string.Empty;
    }

    /// <summary>
    /// Prüft, ob das Fenster noch existiert.
    /// </summary>
    /// <param name="windowHandle">Fenster.</param>
    /// <returns>True, wenn es noch existiert.</returns>
    public static bool WindowExists(IntPtr windowHandle) => windowHandle != IntPtr.Zero && isWindow(windowHandle);

    /// <summary>
    /// Prüft, ob ein Fenster in der Taskleiste erscheinen würde (sichtbar,
    /// ohne Besitzer, kein Werkzeugfenster, nicht verborgen).
    /// </summary>
    /// <param name="windowHandle">Fenster.</param>
    /// <returns>True bei einem Hauptfenster.</returns>
    private static bool isTaskbarWindow(IntPtr windowHandle)
    {
        if (!isWindowVisible(windowHandle) || getWindow(windowHandle, OwnerWindow) != IntPtr.Zero)
        {
            return false;
        }

        if ((getWindowLongPtr(windowHandle, ExtendedStyleIndex).ToInt64() & ExtendedStyleToolWindow) != 0)
        {
            return false;
        }

        return dwmGetWindowAttribute(windowHandle, CloakedAttribute, out int cloaked, sizeof(int)) != 0 || cloaked == 0;
    }

    /// <summary>
    /// Ermittelt den Prozess einer Store-App über ihr Inhaltsfenster (Kindfenster
    /// der Klasse "Windows.UI.Core.CoreWindow" mit eigenem Prozess).
    /// </summary>
    /// <param name="frameWindow">Rahmenfenster von ApplicationFrameHost.</param>
    /// <returns>Prozess-ID der App oder 0 (z. B. bei minimierter, angehaltener App).</returns>
    private static int findStoreAppProcess(IntPtr frameWindow)
    {
        getWindowThreadProcessId(frameWindow, out uint frameProcessId);
        int appProcessId = 0;
        char[] className = new char[64];
        enumChildWindows(frameWindow, (childWindow, _) =>
        {
            int length = getClassName(childWindow, className, className.Length);
            if (length > 0 && new string(className, 0, length) == CoreWindowClassName)
            {
                getWindowThreadProcessId(childWindow, out uint childProcessId);
                if (childProcessId != frameProcessId)
                {
                    appProcessId = (int)childProcessId;
                    return false;
                }
            }

            return true;
        }, IntPtr.Zero);

        return appProcessId;
    }

    /// <summary>
    /// Ermittelt Prozess- und Anzeigenamen (Dateibeschreibung der EXE, sonst Prozessname).
    /// </summary>
    /// <param name="processId">Prozess.</param>
    /// <returns>Namen; leer, wenn der Prozess nicht mehr läuft.</returns>
    private static (string ProcessName, string ApplicationName) describeProcess(int processId)
    {
        try
        {
            using Process process = Process.GetProcessById(processId);
            string processName = process.ProcessName;
            string applicationName = processName;
            try
            {
                string? description = process.MainModule?.FileVersionInfo.FileDescription;
                if (!string.IsNullOrWhiteSpace(description))
                {
                    applicationName = description.Trim();
                }
            }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or NotSupportedException)
            {
                // Kein Zugriff auf das Modul (z. B. erhöhter Prozess): Prozessname genügt
            }

            return (processName, applicationName);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            return (string.Empty, string.Empty);
        }
    }

    /// <summary>
    /// Ermittelt die Prozesse, die gerade Ton ausgeben, samt allen Vorfahren
    /// (der Ton eines Browser-Unterprozesses zählt für das Browserfenster).
    /// </summary>
    /// <returns>Prozess-IDs mit aktivem Ton (einschließlich Elternprozessen).</returns>
    private static HashSet<int> getAudibleProcessTrees()
    {
        var audible = new HashSet<int>();
        try
        {
            using var enumerator = new MMDeviceEnumerator();
            using MMDevice device = enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
            AudioSessionManager sessionManager = device.AudioSessionManager;
            sessionManager.RefreshSessions();
            SessionCollection sessions = sessionManager.Sessions;
            for (int index = 0; index < sessions.Count; index++)
            {
                using AudioSessionControl session = sessions[index];
                if (session.State == AudioSessionState.AudioSessionStateActive && !session.IsSystemSoundsSession)
                {
                    audible.Add((int)session.GetProcessID);
                }
            }
        }
        catch (COMException)
        {
            // Kein Wiedergabegerät: niemand gibt Ton aus
            return audible;
        }

        if (audible.Count == 0)
        {
            return audible;
        }

        // Elternprozesse ergänzen (Schutz gegen Zyklen durch wiederverwendete IDs)
        Dictionary<int, int> parents = getParentProcesses();
        foreach (int processId in audible.ToArray())
        {
            int current = processId;
            for (int depth = 0; depth < 16 && parents.TryGetValue(current, out int parent) && parent != 0 && parent != current; depth++)
            {
                audible.Add(parent);
                current = parent;
            }
        }

        return audible;
    }

    /// <summary>
    /// Liest die Elternprozesse aller laufenden Prozesse (Toolhelp-Schnappschuss).
    /// </summary>
    /// <returns>Prozess-ID → Elternprozess-ID.</returns>
    private static Dictionary<int, int> getParentProcesses()
    {
        var parents = new Dictionary<int, int>();
        IntPtr snapshot = createToolhelp32Snapshot(SnapshotProcesses, 0);
        if (snapshot == IntPtr.Zero || snapshot == new IntPtr(-1))
        {
            return parents;
        }

        try
        {
            var entry = new ProcessEntry { Size = (uint)Marshal.SizeOf<ProcessEntry>() };
            for (bool hasEntry = process32First(snapshot, ref entry); hasEntry; hasEntry = process32Next(snapshot, ref entry))
            {
                parents[(int)entry.ProcessId] = (int)entry.ParentProcessId;
            }
        }
        finally
        {
            closeHandle(snapshot);
        }

        return parents;
    }

    /// <summary>Rückruf von EnumWindows.</summary>
    private delegate bool EnumWindowsCallback(IntPtr windowHandle, IntPtr parameter);

    /// <summary>Zählt alle Fenster der obersten Ebene auf.</summary>
    [DllImport("user32.dll", EntryPoint = "EnumWindows")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool enumWindows(EnumWindowsCallback callback, IntPtr parameter);

    /// <summary>Zählt die Kindfenster eines Fensters auf.</summary>
    [DllImport("user32.dll", EntryPoint = "EnumChildWindows")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool enumChildWindows(IntPtr parentWindow, EnumWindowsCallback callback, IntPtr parameter);

    /// <summary>Liest den Klassennamen eines Fensters.</summary>
    [DllImport("user32.dll", EntryPoint = "GetClassNameW", CharSet = CharSet.Unicode)]
    private static extern int getClassName(IntPtr windowHandle, [Out] char[] className, int maxCount);

    /// <summary>Liest den Fenstertitel.</summary>
    [DllImport("user32.dll", EntryPoint = "GetWindowTextW", CharSet = CharSet.Unicode)]
    private static extern int getWindowText(IntPtr windowHandle, [Out] char[] text, int maxCount);

    /// <summary>Ermittelt den Prozess eines Fensters.</summary>
    [DllImport("user32.dll", EntryPoint = "GetWindowThreadProcessId")]
    private static extern uint getWindowThreadProcessId(IntPtr windowHandle, out uint processId);

    /// <summary>Prüft die Sichtbarkeit.</summary>
    [DllImport("user32.dll", EntryPoint = "IsWindowVisible")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool isWindowVisible(IntPtr windowHandle);

    /// <summary>Prüft, ob das Fenster existiert.</summary>
    [DllImport("user32.dll", EntryPoint = "IsWindow")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool isWindow(IntPtr windowHandle);

    /// <summary>Liefert ein verwandtes Fenster (hier: den Besitzer).</summary>
    [DllImport("user32.dll", EntryPoint = "GetWindow")]
    private static extern IntPtr getWindow(IntPtr windowHandle, uint relation);

    /// <summary>Liest einen Fensterwert (hier: erweiterte Stile).</summary>
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static extern IntPtr getWindowLongPtr(IntPtr windowHandle, int index);

    /// <summary>Liest ein DWM-Fensterattribut.</summary>
    [DllImport("dwmapi.dll", EntryPoint = "DwmGetWindowAttribute")]
    private static extern int dwmGetWindowAttribute(IntPtr windowHandle, int attribute, out int value, int size);

    /// <summary>Erstellt einen Toolhelp-Schnappschuss.</summary>
    [DllImport("kernel32.dll", EntryPoint = "CreateToolhelp32Snapshot", SetLastError = true)]
    private static extern IntPtr createToolhelp32Snapshot(uint flags, uint processId);

    /// <summary>Erster Prozess im Schnappschuss.</summary>
    [DllImport("kernel32.dll", EntryPoint = "Process32FirstW", CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool process32First(IntPtr snapshot, ref ProcessEntry entry);

    /// <summary>Nächster Prozess im Schnappschuss.</summary>
    [DllImport("kernel32.dll", EntryPoint = "Process32NextW", CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool process32Next(IntPtr snapshot, ref ProcessEntry entry);

    /// <summary>Schließt ein Handle.</summary>
    [DllImport("kernel32.dll", EntryPoint = "CloseHandle")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool closeHandle(IntPtr handle);

    /// <summary>
    /// PROCESSENTRY32W.
    /// </summary>
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ProcessEntry
    {
        /// <summary>Strukturgröße.</summary>
        public uint Size;

        /// <summary>Unbenutzt.</summary>
        public uint Usage;

        /// <summary>Prozess-ID.</summary>
        public uint ProcessId;

        /// <summary>Unbenutzt.</summary>
        public IntPtr DefaultHeapId;

        /// <summary>Unbenutzt.</summary>
        public uint ModuleId;

        /// <summary>Anzahl Threads.</summary>
        public uint ThreadCount;

        /// <summary>Elternprozess.</summary>
        public uint ParentProcessId;

        /// <summary>Basispriorität.</summary>
        public int BasePriority;

        /// <summary>Unbenutzt.</summary>
        public uint Flags;

        /// <summary>Name der EXE.</summary>
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        public string ExeFile;
    }
}
