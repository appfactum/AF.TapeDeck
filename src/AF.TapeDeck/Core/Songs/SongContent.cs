namespace AF.TapeDeck.Core.Songs;

/// <summary>
/// Inhaltsquelle für Titel, die nicht als eigene Datei auf dem Datenträger
/// liegen – z. B. Titel in einem Tape-Paket. Der Inhalt wird bei Bedarf
/// vollständig im Speicher bereitgestellt; es wird nie etwas auf den
/// Datenträger extrahiert.
/// </summary>
public abstract class SongContent
{
    /// <summary>
    /// Öffnet den Inhalt als neuen, lesbaren und durchsuchbaren Strom
    /// (typisch ein MemoryStream). Der Aufrufer muss ihn entsorgen.
    /// </summary>
    /// <returns>Strom mit dem vollständigen Dateiinhalt.</returns>
    public abstract Stream OpenRead();

    /// <summary>
    /// Bereits bekannte Metadaten (z. B. aus der Titelliste eines Pakets).
    /// Sind sie vorhanden, muss für die Beschriftung nichts entpackt werden.
    /// </summary>
    public virtual SongMetadata? Metadata => null;
}
