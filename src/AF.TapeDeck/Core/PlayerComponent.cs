namespace AF.TapeDeck.Core;

/// <summary>
/// Basisklasse für Logik-Komponenten, deren Ereignisse aus Hintergrund-Threads
/// (Audio-Thread, Timer) stammen. Beim Erzeugen wird der aktuelle
/// SynchronizationContext übernommen: In einer GUI-Anwendung ist das der
/// UI-Thread – alle Ereignisse kommen dort an, und Steuerelemente können ohne
/// Invoke direkt aktualisiert werden. Ohne GUI (Konsole, Dienst) existiert
/// kein Kontext; die Ereignisse werden dann im Thread-Pool ausgelöst, und der
/// Aufrufer ist selbst für die Synchronisierung zuständig.
/// </summary>
public abstract class PlayerComponent
{
    /// <summary>Beim Erzeugen übernommener Kontext (<c>null</c> ohne GUI).</summary>
    private readonly SynchronizationContext? eventContext = SynchronizationContext.Current;

    /// <summary>
    /// Führt die Aktion im Ereignis-Kontext aus: sofort, wenn sich der Aufrufer
    /// bereits darin befindet (oder kein Kontext existiert), sonst asynchron.
    /// </summary>
    /// <param name="raise">Aktion, die das Ereignis auslöst.</param>
    protected void RaiseEvent(Action raise)
    {
        if (eventContext is null || SynchronizationContext.Current == eventContext)
        {
            raise();
        }
        else
        {
            eventContext.Post(static state => ((Action)state!)(), raise);
        }
    }

    /// <summary>
    /// Führt die Aktion immer asynchron aus – im Ereignis-Kontext oder, ohne
    /// Kontext, im Thread-Pool. Nötig z. B. für Rückrufe aus dem Audio-Thread,
    /// in denen das auslösende Gerät noch nicht entsorgt werden darf.
    /// </summary>
    /// <param name="action">Auszuführende Aktion.</param>
    protected void PostEvent(Action action)
    {
        if (eventContext is not null)
        {
            eventContext.Post(static state => ((Action)state!)(), action);
        }
        else
        {
            ThreadPool.QueueUserWorkItem(static queued => queued(), action, preferLocal: false);
        }
    }
}
