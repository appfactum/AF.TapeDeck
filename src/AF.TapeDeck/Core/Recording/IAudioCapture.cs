namespace AF.TapeDeck.Core.Recording;

/// <summary>
/// Laufender Mitschnitt einer Tonquelle (Anwendung, Systemton oder Tuner).
/// Die Quelle liefert PCM-Daten im Format <see cref="AudioCaptureSession.Format"/>
/// an den beim Start übergebenen <see cref="CaptureDataHandler"/>; Dispose beendet den Mitschnitt.
/// </summary>
public interface IAudioCapture : IDisposable
{
    /// <summary>Der Mitschnitt ist ausgefallen (z. B. Gerät entfernt).</summary>
    event EventHandler<Exception>? Failed;
}
