using System.Runtime.InteropServices;
using NAudio.CoreAudioApi.Interfaces;

namespace AF.TapeDeck.Core.Recording;

/// <summary>
/// Öffnet einen WASAPI-Audioclient, der nur den Ton eines Prozesses
/// (einschließlich seiner Unterprozesse) aufnimmt – "Process Loopback",
/// verfügbar ab Windows 10 Build 20348 bzw. Windows 11. Andere Anwendungen,
/// Systemklänge und AF.TAPEDECK selbst bleiben außen vor.
/// <para>
/// Ablauf: ActivateAudioInterfaceAsync mit dem virtuellen Gerät
/// "VAD\Process_Loopback" und AUDIOCLIENT_ACTIVATION_PARAMS als
/// PROPVARIANT (VT_BLOB). Das Ergebnis kommt über einen agilen
/// COM-Rückruf und wird hier als Task bereitgestellt.
/// </para>
/// </summary>
/// <example>
/// <code>
/// if (ProcessLoopbackActivator.IsSupported)
/// {
///     IAudioClient client = await ProcessLoopbackActivator.ActivateAsync(processId: 4711);
/// }
/// </code>
/// </example>
internal static class ProcessLoopbackActivator
{
    /// <summary>Erste Windows-Version mit Process Loopback (Build 20348).</summary>
    private const int MinimumBuild = 20348;

    /// <summary>Virtuelles Gerät für Process Loopback.</summary>
    private const string VirtualLoopbackDevice = @"VAD\Process_Loopback";

    /// <summary>VT_BLOB.</summary>
    private const ushort VariantTypeBlob = 65;

    /// <summary>AUDIOCLIENT_ACTIVATION_TYPE_PROCESS_LOOPBACK.</summary>
    private const int ActivationTypeProcessLoopback = 1;

    /// <summary>PROCESS_LOOPBACK_MODE_INCLUDE_TARGET_PROCESS_TREE.</summary>
    private const int IncludeTargetProcessTree = 0;

    /// <summary>IID von IAudioClient.</summary>
    private static readonly Guid AudioClientInterfaceId = new("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2");

    /// <summary>True, wenn das Betriebssystem den Mitschnitt einzelner Anwendungen unterstützt.</summary>
    public static bool IsSupported { get; } = OperatingSystem.IsWindowsVersionAtLeast(10, 0, MinimumBuild);

    /// <summary>
    /// Aktiviert den Audioclient für den Prozess (noch nicht initialisiert).
    /// </summary>
    /// <param name="processId">Prozess, dessen Ton aufgenommen wird (samt Unterprozessen, z. B. Browser).</param>
    /// <returns>Der Audioclient.</returns>
    /// <exception cref="PlatformNotSupportedException">Windows ist zu alt.</exception>
    /// <exception cref="COMException">Die Aktivierung ist fehlgeschlagen.</exception>
    public static async Task<IAudioClient> ActivateAsync(int processId)
    {
        if (!IsSupported)
        {
            throw new PlatformNotSupportedException("Recording a single application needs Windows 11 (or Windows 10 build 20348).");
        }

        // Parameter und PROPVARIANT im nicht verwalteten Speicher: Sie müssen bis zum Rückruf gültig bleiben
        int parametersSize = Marshal.SizeOf<ActivationParameters>();
        IntPtr parameters = Marshal.AllocHGlobal(parametersSize);
        IntPtr variant = Marshal.AllocHGlobal(Marshal.SizeOf<BlobVariant>());
        try
        {
            Marshal.StructureToPtr(new ActivationParameters
            {
                ActivationType = ActivationTypeProcessLoopback,
                TargetProcessId = (uint)processId,
                ProcessLoopbackMode = IncludeTargetProcessTree
            }, parameters, fDeleteOld: false);

            Marshal.StructureToPtr(new BlobVariant
            {
                ValueType = VariantTypeBlob,
                BlobSize = (uint)parametersSize,
                BlobData = parameters
            }, variant, fDeleteOld: false);

            var completion = new ActivationCompletionHandler();
            activateAudioInterfaceAsync(VirtualLoopbackDevice, AudioClientInterfaceId, variant, completion, out _);
            return await completion.Task.ConfigureAwait(false);
        }
        finally
        {
            Marshal.FreeHGlobal(variant);
            Marshal.FreeHGlobal(parameters);
        }
    }

    /// <summary>
    /// Startet die asynchrone Aktivierung einer WASAPI-Schnittstelle.
    /// </summary>
    [DllImport("Mmdevapi.dll", EntryPoint = "ActivateAudioInterfaceAsync", ExactSpelling = true, PreserveSig = false)]
    private static extern void activateAudioInterfaceAsync(
        [MarshalAs(UnmanagedType.LPWStr)] string deviceInterfacePath,
        [MarshalAs(UnmanagedType.LPStruct)] Guid interfaceId,
        IntPtr activationParameters,
        IActivateAudioInterfaceCompletionHandler completionHandler,
        out IActivateAudioInterfaceAsyncOperation activationOperation);

    /// <summary>
    /// AUDIOCLIENT_ACTIVATION_PARAMS mit AUDIOCLIENT_PROCESS_LOOPBACK_PARAMS.
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct ActivationParameters
    {
        /// <summary>AUDIOCLIENT_ACTIVATION_TYPE.</summary>
        public int ActivationType;

        /// <summary>Zielprozess.</summary>
        public uint TargetProcessId;

        /// <summary>PROCESS_LOOPBACK_MODE.</summary>
        public int ProcessLoopbackMode;
    }

    /// <summary>
    /// PROPVARIANT mit einem BLOB (Typ, drei reservierte Felder, Größe, Zeiger).
    /// Die sequentielle Anordnung ergibt die Ausrichtung von PROPVARIANT
    /// (24 Bytes unter 64 Bit, 16 Bytes unter 32 Bit).
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct BlobVariant
    {
        /// <summary>VARTYPE.</summary>
        public ushort ValueType;

        /// <summary>Reserviert.</summary>
        public ushort FirstReserved;

        /// <summary>Reserviert.</summary>
        public ushort SecondReserved;

        /// <summary>Reserviert.</summary>
        public ushort ThirdReserved;

        /// <summary>BLOB.cbSize.</summary>
        public uint BlobSize;

        /// <summary>BLOB.pBlobData.</summary>
        public IntPtr BlobData;
    }

    /// <summary>
    /// IActivateAudioInterfaceAsyncOperation: liefert das Ergebnis der Aktivierung.
    /// </summary>
    [ComImport, Guid("72A22D78-CDE4-431D-B8CC-843A71199B6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IActivateAudioInterfaceAsyncOperation
    {
        /// <summary>
        /// Liefert Ergebnis und aktivierte Schnittstelle.
        /// </summary>
        /// <param name="activateResult">HRESULT der Aktivierung.</param>
        /// <param name="activatedInterface">Die Schnittstelle.</param>
        void GetActivateResult(out int activateResult, [MarshalAs(UnmanagedType.IUnknown)] out object activatedInterface);
    }

    /// <summary>
    /// IActivateAudioInterfaceCompletionHandler: Rückruf nach der Aktivierung.
    /// </summary>
    [ComImport, Guid("41D949AB-9862-444A-80F6-C261334DA5EB"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IActivateAudioInterfaceCompletionHandler
    {
        /// <summary>
        /// Wird aufgerufen, wenn die Aktivierung abgeschlossen ist.
        /// </summary>
        /// <param name="activateOperation">Vorgang mit dem Ergebnis.</param>
        void ActivateCompleted(IActivateAudioInterfaceAsyncOperation activateOperation);
    }

    /// <summary>
    /// IAgileObject: kennzeichnet den Rückruf als threadunabhängig (Pflicht für ActivateAudioInterfaceAsync).
    /// </summary>
    [ComImport, Guid("94EA2B94-E9CC-49E0-C0FF-EE64CA8F5B90"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAgileObject
    {
    }

    /// <summary>
    /// Rückruf der Aktivierung; stellt das Ergebnis als Task bereit.
    /// </summary>
    [ComVisible(true)]
    private sealed class ActivationCompletionHandler : IActivateAudioInterfaceCompletionHandler, IAgileObject
    {
        /// <summary>Ergebnis der Aktivierung.</summary>
        private readonly TaskCompletionSource<IAudioClient> completion = new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <summary>Task, der mit dem Audioclient endet.</summary>
        public Task<IAudioClient> Task => completion.Task;

        /// <summary>
        /// Übernimmt das Ergebnis der Aktivierung.
        /// </summary>
        /// <param name="activateOperation">Vorgang mit dem Ergebnis.</param>
        public void ActivateCompleted(IActivateAudioInterfaceAsyncOperation activateOperation)
        {
            try
            {
                activateOperation.GetActivateResult(out int result, out object activatedInterface);
                if (result < 0)
                {
                    completion.TrySetException(Marshal.GetExceptionForHR(result) ?? new COMException("Activation failed.", result));
                    return;
                }

                completion.TrySetResult((IAudioClient)activatedInterface);
            }
            catch (Exception ex)
            {
                // Ausnahmen dürfen nicht in den COM-Rückruf zurücklaufen
                completion.TrySetException(ex);
            }
        }
    }
}
