namespace AF.TapeDeck.Core.Songs;

/// <summary>
/// Ermöglicht TagLibSharp das Lesen von Tags aus einem Speicherstrom statt
/// aus einer Datei. Der Name (mit Erweiterung) dient TagLib zur
/// Formaterkennung; der Strom gehört dem Aufrufer und wird hier nicht geschlossen.
/// </summary>
/// <param name="name">Dateiname inklusive Erweiterung.</param>
/// <param name="stream">Lesbarer, durchsuchbarer Strom.</param>
internal sealed class StreamFileAbstraction(string name, Stream stream) : TagLib.File.IFileAbstraction
{
    /// <inheritdoc/>
    public string Name => name;

    /// <inheritdoc/>
    public Stream ReadStream => stream;

    /// <inheritdoc/>
    public Stream WriteStream => stream;

    /// <summary>
    /// Schließt den Strom bewusst nicht – er wird vom Aufrufer entsorgt.
    /// </summary>
    /// <param name="stream">Strom.</param>
    public void CloseStream(Stream stream)
    {
    }
}
