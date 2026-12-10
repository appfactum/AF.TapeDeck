using System.Net.Http;

namespace AF.TapeDeck.Core.AudioCd;

/// <summary>
/// Eine Quelle für CD-Informationen (Interpret, Album, Titelnamen). Der
/// <see cref="CdInfoService"/> fragt die Quellen der Reihe nach ab und nimmt
/// den ersten vollständigen Treffer.
/// </summary>
/// <example>
/// <code>
/// ICdInfoProvider provider = new CdTextProvider();
/// AudioCdMetadata? info = await provider.LookupAsync(cd, CancellationToken.None);
/// </code>
/// </example>
public interface ICdInfoProvider
{
    /// <summary>Name der Quelle (wird als <see cref="AudioCdMetadata.Source"/> gespeichert).</summary>
    string Name { get; }

    /// <summary>True, wenn die Quelle aktuell nutzbar ist (z. B. Kontaktadresse für GnuDB hinterlegt).</summary>
    bool IsAvailable { get; }

    /// <summary>
    /// Sucht die Angaben zu einer CD.
    /// </summary>
    /// <param name="cd">Eingelegte CD (Laufwerk und Inhaltsverzeichnis).</param>
    /// <param name="cancellationToken">Abbruch.</param>
    /// <returns>Die Angaben oder <c>null</c>, wenn die CD dort unbekannt ist.</returns>
    /// <exception cref="HttpRequestException">Online-Quelle nicht erreichbar.</exception>
    /// <exception cref="IOException">Laufwerk nicht lesbar.</exception>
    Task<AudioCdMetadata?> LookupAsync(AudioCdInfo cd, CancellationToken cancellationToken);
}
