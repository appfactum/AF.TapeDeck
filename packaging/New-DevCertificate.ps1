<#
.SYNOPSIS
    Erzeugt ein selbstsigniertes Zertifikat zum Signieren des MSIX-Pakets
    (für Tests und interne Verteilung).

.DESCRIPTION
    - Legt das Zertifikat im Speicher "Eigene Zertifikate" des Benutzers an
      (Codesignatur, SHA-256, 5 Jahre gültig).
    - Exportiert es als PFX (mit privatem Schlüssel, zum Signieren) und als CER
      (nur öffentlicher Teil, zum Verteilen an Test-PCs) nach packaging\certificates.
    - Mit -Trust wird das CER zusätzlich in "Vertrauenswürdige Personen" des
      Computers importiert, damit Windows das Paket installiert (erfordert
      Administratorrechte).

    Für die Verteilung an Kunden ein Zertifikat einer vertrauenswürdigen
    Zertifizierungsstelle oder den Microsoft Store verwenden.

.PARAMETER Publisher
    Antragsteller, muss exakt dem -Publisher von Build-Msix.ps1 entsprechen.

.PARAMETER Password
    Kennwort für die PFX-Datei (SecureString). Ohne Angabe wird nachgefragt.

.PARAMETER Trust
    CER-Datei in LocalMachine\TrustedPeople importieren (als Administrator ausführen).

.EXAMPLE
    .\New-DevCertificate.ps1 -Trust
#>
[CmdletBinding()]
param(
    [string] $Publisher = 'CN=AppFactum',

    [SecureString] $Password,

    [switch] $Trust
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$certificateDir = Join-Path $PSScriptRoot 'certificates'
$pfxPath = Join-Path $certificateDir 'AF.TapeDeck.Dev.pfx'
$cerPath = Join-Path $certificateDir 'AF.TapeDeck.Dev.cer'

if (-not $Password) {
    $Password = Read-Host 'Kennwort für die PFX-Datei' -AsSecureString
}

New-Item $certificateDir -ItemType Directory -Force | Out-Null

# Codesignatur-Zertifikat: Erweiterte Schlüsselverwendung 1.3.6.1.5.5.7.3.3,
# keine Zertifizierungsstelle (Basic Constraints leer) – Vorgaben für MSIX
$certificate = New-SelfSignedCertificate `
    -Type Custom `
    -Subject $Publisher `
    -KeyUsage DigitalSignature `
    -KeyAlgorithm RSA `
    -KeyLength 3072 `
    -HashAlgorithm SHA256 `
    -FriendlyName 'AF.TAPEDECK MSIX Signing (Development)' `
    -CertStoreLocation 'Cert:\CurrentUser\My' `
    -NotAfter (Get-Date).AddYears(5) `
    -TextExtension @('2.5.29.37={text}1.3.6.1.5.5.7.3.3', '2.5.29.19={text}')

Export-PfxCertificate -Cert $certificate -FilePath $pfxPath -Password $Password | Out-Null
Export-Certificate -Cert $certificate -FilePath $cerPath | Out-Null

Write-Host "PFX (zum Signieren):     $pfxPath" -ForegroundColor Green
Write-Host "CER (für Test-PCs):      $cerPath" -ForegroundColor Green
Write-Host "Fingerabdruck:           $($certificate.Thumbprint)"

if ($Trust) {
    # Ohne Vertrauensstellung lehnt Windows die Installation des Pakets ab
    $principal = [Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()
    if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
        throw 'Für -Trust bitte PowerShell als Administrator starten.'
    }

    Import-Certificate -FilePath $cerPath -CertStoreLocation 'Cert:\LocalMachine\TrustedPeople' | Out-Null
    Write-Host 'Zertifikat unter "Vertrauenswürdige Personen" (Computer) importiert.' -ForegroundColor Green
}
else {
    Write-Host ''
    Write-Host 'Hinweis: Auf jedem Test-PC das CER einmalig als Administrator importieren:' -ForegroundColor Yellow
    Write-Host "  Import-Certificate -FilePath `"$cerPath`" -CertStoreLocation Cert:\LocalMachine\TrustedPeople"
}
