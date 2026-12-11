using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace AF.TapeDeck.Core.Radio;

/// <summary>
/// Windows-Jobobjekt, das Kindprozesse (ffmpeg) an die Lebensdauer dieser
/// Anwendung bindet: Endet AF.TapeDeck – auch unerwartet –, beendet Windows
/// alle zugeordneten Prozesse. So läuft nie ein verwaistes ffmpeg im
/// Hintergrund weiter und lädt einen Radiostrom.
/// </summary>
[SupportedOSPlatform("windows")]
internal sealed class ChildProcessJob : IDisposable
{
    /// <summary>Beendet alle Prozesse des Jobs, wenn das letzte Handle geschlossen wird.</summary>
    private const uint JobObjectLimitKillOnJobClose = 0x2000;

    /// <summary>Informationsklasse "erweiterte Grenzen" für SetInformationJobObject.</summary>
    private const int JobObjectExtendedLimitInformationClass = 9;

    /// <summary>Handle des Jobobjekts.</summary>
    private readonly IntPtr handle;

    /// <summary>
    /// Übernimmt ein eingerichtetes Jobobjekt.
    /// </summary>
    /// <param name="handle">Handle.</param>
    private ChildProcessJob(IntPtr handle) => this.handle = handle;

    /// <summary>
    /// Erstellt ein Jobobjekt mit "beim Schließen alle Prozesse beenden".
    /// </summary>
    /// <returns>Das Jobobjekt oder <c>null</c>, wenn Windows es ablehnt (dann läuft ffmpeg ohne diese Absicherung).</returns>
    public static ChildProcessJob? TryCreate()
    {
        IntPtr handle = CreateJobObject(IntPtr.Zero, null);
        if (handle == IntPtr.Zero)
        {
            return null;
        }

        var limits = new JobObjectExtendedLimitInformation
        {
            BasicLimitInformation = new JobObjectBasicLimitInformation { LimitFlags = JobObjectLimitKillOnJobClose }
        };

        if (!SetInformationJobObject(handle, JobObjectExtendedLimitInformationClass, ref limits, (uint)Marshal.SizeOf<JobObjectExtendedLimitInformation>()))
        {
            CloseHandle(handle);
            return null;
        }

        return new ChildProcessJob(handle);
    }

    /// <summary>
    /// Ordnet einen Prozess dem Job zu (Fehler werden ignoriert – der Prozess läuft dann ungebunden).
    /// </summary>
    /// <param name="process">Gestarteter Prozess.</param>
    public void Assign(Process process)
    {
        try
        {
            AssignProcessToJobObject(handle, process.Handle);
        }
        catch (InvalidOperationException)
        {
            // Prozess bereits beendet
        }
    }

    /// <summary>
    /// Schließt das Jobobjekt (beendet damit noch laufende zugeordnete Prozesse).
    /// </summary>
    public void Dispose() => CloseHandle(handle);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateJobObject(IntPtr jobAttributes, string? name);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetInformationJobObject(IntPtr job, int infoClass, ref JobObjectExtendedLimitInformation info, uint length);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AssignProcessToJobObject(IntPtr job, IntPtr process);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseHandle(IntPtr handle);

    /// <summary>JOBOBJECT_BASIC_LIMIT_INFORMATION (64-Bit-Layout über IntPtr/UIntPtr).</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct JobObjectBasicLimitInformation
    {
        public long PerProcessUserTimeLimit;
        public long PerJobUserTimeLimit;
        public uint LimitFlags;
        public UIntPtr MinimumWorkingSetSize;
        public UIntPtr MaximumWorkingSetSize;
        public uint ActiveProcessLimit;
        public UIntPtr Affinity;
        public uint PriorityClass;
        public uint SchedulingClass;
    }

    /// <summary>IO_COUNTERS.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct IoCounters
    {
        public ulong ReadOperationCount;
        public ulong WriteOperationCount;
        public ulong OtherOperationCount;
        public ulong ReadTransferCount;
        public ulong WriteTransferCount;
        public ulong OtherTransferCount;
    }

    /// <summary>JOBOBJECT_EXTENDED_LIMIT_INFORMATION.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct JobObjectExtendedLimitInformation
    {
        public JobObjectBasicLimitInformation BasicLimitInformation;
        public IoCounters IoInfo;
        public UIntPtr ProcessMemoryLimit;
        public UIntPtr JobMemoryLimit;
        public UIntPtr PeakProcessMemoryUsed;
        public UIntPtr PeakJobMemoryUsed;
    }
}
