<#
.SYNOPSIS
    Erstellt das MSIX-Installationspaket von AF.TAPEDECK.

.DESCRIPTION
    Ablauf:
      1. dotnet publish (Release, self-contained – das Paket braucht keine
         installierte .NET-Laufzeit; ReadyToRun für schnellen Start)
      2. Paketlayout aufbauen: veröffentlichte Dateien + AppxManifest.xml
         (Platzhalter ersetzt) + Assets
      3. resources.pri erzeugen (MakePri) – damit Windows je nach Skalierung
         und Symbolgröße die passenden Logo-Varianten wählt
      4. Paket packen (MakeAppx)
      5. Paket signieren (SignTool) – ohne Signatur lässt sich ein MSIX nicht
         installieren

    Benötigt das Windows SDK (MakeAppx, MakePri, SignTool) und das .NET 10 SDK.

.PARAMETER Version
    Paketversion, vierteilig (z. B. 1.2.0.0). Die letzte Stelle muss für den
    Microsoft Store 0 sein. Die ersten drei Stellen werden zur Assembly-Version.

.PARAMETER Architecture
    x64 (Standard) oder arm64.

.PARAMETER Publisher
    Herausgeber, muss exakt dem Antragsteller des Zertifikats entsprechen
    (z. B. "CN=AppFactum"). Für den Store den Wert aus Partner Center verwenden.

.PARAMETER PublisherName
    Anzeigename des Herausgebers.

.PARAMETER PackageName
    Paketname (Identity Name). Für den Store den Wert aus Partner Center verwenden.

.PARAMETER CertificatePath
    PFX-Datei zum Signieren. Standard: packaging\certificates\AF.TapeDeck.Dev.pfx
    (wird mit New-DevCertificate.ps1 erzeugt).

.PARAMETER CertificatePassword
    Kennwort der PFX-Datei (SecureString). Ohne Angabe wird nachgefragt.

.PARAMETER TimestampUrl
    Zeitstempeldienst für die Signatur (hält die Signatur über das Ablaufdatum
    des Zertifikats hinaus gültig). Leer = ohne Zeitstempel (offline).

.PARAMETER NonInteractive
    Keine Rückfragen (z. B. als Postbuild-Schritt in Visual Studio). Das
    Zertifikatskennwort kommt dann aus der Umgebungsvariablen
    AFTAPEDECK_CERT_PASSWORD; fehlen Zertifikat oder Kennwort, wird das Paket
    unsigniert erstellt (mit Warnung).

.PARAMETER NoSign
    Paket nicht signieren (z. B. für die Store-Einreichung, die Microsoft signiert).

.EXAMPLE
    .\Build-Msix.ps1 -Version 1.0.0.0

.EXAMPLE
    .\Build-Msix.ps1 -Version 1.1.0.0 -Architecture arm64 -CertificatePath C:\Keys\AppFactum.pfx
#>
[CmdletBinding()]
param(
    [ValidatePattern('^\d+\.\d+\.\d+\.\d+$')]
    [string] $Version = '1.0.0.0',

    [ValidateSet('x64', 'arm64')]
    [string] $Architecture = 'x64',

    [string] $Publisher = 'CN=AppFactum',

    [string] $PublisherName = 'AppFactum',

    [string] $PackageName = 'AppFactum.AFTapeDeck',

    # Leer = certificates\AF.TapeDeck.Dev.pfx neben diesem Skript (wird unten gesetzt, weil
    # Windows PowerShell 5.1 $PSScriptRoot in Parametervorgaben bei -File nicht kennt)
    [string] $CertificatePath,

    [SecureString] $CertificatePassword,

    [string] $TimestampUrl = 'http://timestamp.digicert.com',

    [switch] $NoSign,

    [switch] $NonInteractive
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

# Fehler als MSBuild-Fehler ausgeben (erscheinen dann mit Ursache in der Fehlerliste von Visual Studio)
trap {
    if ($NonInteractive) {
        [Console]::Out.WriteLine("Build-Msix.ps1 : error MSIX0001: $($_.Exception.Message)")
        exit 1
    }
    break
}

# Ordner dieses Skripts (Fallback für Windows PowerShell 5.1)
$scriptRoot = if ($PSScriptRoot) { $PSScriptRoot } else { Split-Path -Parent $MyInvocation.MyCommand.Definition }
if (-not $CertificatePath) {
    $CertificatePath = Join-Path $scriptRoot 'certificates\AF.TapeDeck.Dev.pfx'
}

# Warnung, die im Postbuild als MSBuild-Warnung in der Fehlerliste erscheint
function Write-BuildWarning([string] $message) {
    if ($NonInteractive) { [Console]::Out.WriteLine("Build-Msix.ps1 : warning MSIX0002: $message") }
    else { Write-Warning $message }
}

# Kennwort ohne Rückfrage aus der Umgebung (z. B. für den Postbuild-Schritt)
if (-not $CertificatePassword -and $env:AFTAPEDECK_CERT_PASSWORD) {
    $CertificatePassword = ConvertTo-SecureString $env:AFTAPEDECK_CERT_PASSWORD -AsPlainText -Force
}

# Ohne Rückfragen: fehlen Zertifikat oder Kennwort, wird unsigniert gepackt
if ($NonInteractive -and -not $NoSign -and (-not (Test-Path $CertificatePath) -or -not $CertificatePassword)) {
    Write-BuildWarning 'Kein Zertifikat oder Kennwort (AFTAPEDECK_CERT_PASSWORD) – das MSIX-Paket wird unsigniert erstellt und lässt sich so nicht installieren.'
    $NoSign = $true
}

# ---------------------------------------------------------------------------
# Pfade
# ---------------------------------------------------------------------------
$repositoryRoot = Split-Path $scriptRoot -Parent
$projectPath    = Join-Path $repositoryRoot 'src\AF.TapeDeck\AF.TapeDeck.csproj'
$msixSource     = Join-Path $scriptRoot 'msix'
$workRoot       = Join-Path $repositoryRoot "artifacts\msix\$Architecture"
$publishDir     = Join-Path $workRoot 'publish'
$layoutDir      = Join-Path $workRoot 'layout'
$outputDir      = Join-Path $repositoryRoot 'artifacts'
$packagePath    = Join-Path $outputDir "AF.TapeDeck_${Version}_$Architecture.msix"

# ---------------------------------------------------------------------------
# Werkzeuge des Windows SDK suchen (neueste installierte Version, passende Hostarchitektur)
# ---------------------------------------------------------------------------
function Get-SdkBinRoots {
    # Installationsort laut Registry (auch bei SDK auf einem anderen Laufwerk), danach die Standardorte
    $roots = New-Object System.Collections.Generic.List[string]
    foreach ($key in 'HKLM:\SOFTWARE\Microsoft\Windows Kits\Installed Roots',
                     'HKLM:\SOFTWARE\WOW6432Node\Microsoft\Windows Kits\Installed Roots') {
        # StrictMode: Eigenschaft nur abfragen, wenn der Schlüssel existiert
        $item = Get-ItemProperty $key -Name KitsRoot10 -ErrorAction SilentlyContinue
        if ($item -and $item.KitsRoot10) { $roots.Add((Join-Path $item.KitsRoot10 'bin')) }
    }
    foreach ($programFiles in ${env:ProgramFiles(x86)}, $env:ProgramFiles) {
        # Variablen können fehlen (z. B. 32-Bit-Prozess oder Nicht-Windows) – dann überspringen
        if ($programFiles) { $roots.Add((Join-Path $programFiles 'Windows Kits\10\bin')) }
    }
    return $roots | Select-Object -Unique | Where-Object { Test-Path $_ }
}

function Find-SdkTool([string] $toolName) {
    $command = Get-Command $toolName -ErrorAction SilentlyContinue
    if ($command) { return $command.Source }

    # Bevorzugt die Hostarchitektur, x86-Werkzeuge laufen überall
    # Umgebungsvariablen statt RuntimeInformation (in Windows PowerShell 5.1 nicht immer geladen)
    $hostArch = if ($env:PROCESSOR_ARCHITEW6432 -eq 'ARM64' -or $env:PROCESSOR_ARCHITECTURE -eq 'ARM64') { 'arm64' } else { 'x64' }
    $candidate = foreach ($kitsRoot in Get-SdkBinRoots) {
        Get-ChildItem $kitsRoot -Directory -ErrorAction SilentlyContinue |
            Where-Object { $_.Name -match '^\d+\.\d+\.\d+\.\d+$' } |
            Sort-Object { [version] $_.Name } -Descending |
            ForEach-Object {
                foreach ($arch in $hostArch, 'x86') { Join-Path $_.FullName "$arch\$toolName" }
            } |
            Where-Object { Test-Path $_ }
    }
    $candidate = $candidate | Select-Object -First 1

    if (-not $candidate) {
        throw "$toolName wurde nicht gefunden. Bitte das Windows SDK installieren (Visual Studio Installer: Einzelne Komponenten > Windows 11 SDK, oder: winget install Microsoft.WindowsSDK.10.0.26100)."
    }
    return $candidate
}

$makeAppx = Find-SdkTool 'makeappx.exe'
$makePri  = Find-SdkTool 'makepri.exe'
$signTool = if ($NoSign) { $null } else { Find-SdkTool 'signtool.exe' }

# ---------------------------------------------------------------------------
# 1. Veröffentlichen
# ---------------------------------------------------------------------------
Write-Host "==> dotnet publish ($Architecture, Version $Version)" -ForegroundColor Cyan
Remove-Item $workRoot -Recurse -Force -ErrorAction SilentlyContinue

# Wird das Skript aus einem laufenden Build (Visual Studio/MSBuild) gestartet, erbt es
# dessen MSBuild-Umgebungsvariablen. Sie zeigen auf die MSBuild-Version von Visual
# Studio und bringen das .NET-SDK des inneren "dotnet publish" durcheinander – daher entfernen.
foreach ($name in 'MSBuildExtensionsPath', 'MSBuildSDKsPath', 'MSBUILD_EXE_PATH', 'MSBuildLoadMicrosoftTargetsReadOnly',
                  'MSBUILDNOINPROCNODE', 'MSBuildCacheEnabled', 'DOTNET_HOST_PATH', 'VSAPPIDDIR', 'VSAPPIDNAME') {
    Remove-Item "Env:$name" -ErrorAction SilentlyContinue
}
$assemblyVersion = ($Version -split '\.')[0..2] -join '.'

# Eigene bin-/obj-Ordner für das innere Publish: Es kollidiert so nicht mit den Dateien
# (project.assets.json, obj\Release\…), die Visual Studio im laufenden Build gerade benutzt.
$buildArtifacts = Join-Path $workRoot 'build'

dotnet publish $projectPath `
    --nologo `
    --artifacts-path $buildArtifacts `
    --configuration Release `
    --runtime "win-$Architecture" `
    --self-contained true `
    --output $publishDir `
    -p:PublishReadyToRun=true `
    -p:Version=$assemblyVersion `
    -p:FileVersion=$Version `
    -p:SkipSetup=true
if ($LASTEXITCODE -ne 0) { throw 'dotnet publish ist fehlgeschlagen.' }

# ---------------------------------------------------------------------------
# 2. Paketlayout
# ---------------------------------------------------------------------------
Write-Host '==> Paketlayout aufbauen' -ForegroundColor Cyan
New-Item $layoutDir -ItemType Directory -Force | Out-Null
Copy-Item (Join-Path $publishDir '*') $layoutDir -Recurse -Force

# Debug-Symbole und XML-Dokumentation gehören nicht ins Paket
Get-ChildItem $layoutDir -Recurse -Include '*.pdb', 'AF.TapeDeck.xml' | Remove-Item -Force

# Logos (ohne SVG-Quellen)
$assetsTarget = Join-Path $layoutDir 'Assets'
New-Item $assetsTarget -ItemType Directory -Force | Out-Null
Copy-Item (Join-Path $msixSource 'Assets\*.png') $assetsTarget -Force

# Manifest mit ersetzten Platzhaltern (XML-sicher maskiert)
$escape = { param($text) [System.Security.SecurityElement]::Escape($text) }
$manifest = Get-Content (Join-Path $msixSource 'AppxManifest.xml') -Raw -Encoding UTF8
$replacements = [ordered]@{
    '$(PackageName)'   = & $escape $PackageName
    '$(PublisherName)' = & $escape $PublisherName
    '$(Publisher)'     = & $escape $Publisher
    '$(Version)'       = $Version
    '$(Arch)'          = $Architecture
}
foreach ($token in $replacements.Keys) {
    $manifest = $manifest.Replace($token, $replacements[$token])
}
$manifestPath = Join-Path $layoutDir 'AppxManifest.xml'
[System.IO.File]::WriteAllText($manifestPath, $manifest, [System.Text.UTF8Encoding]::new($false))

# ---------------------------------------------------------------------------
# 3. Ressourcenindex (Logo-Varianten scale-100/200, targetsize-16…256, unplated)
# ---------------------------------------------------------------------------
Write-Host '==> resources.pri erzeugen' -ForegroundColor Cyan
$priConfig = Join-Path $workRoot 'priconfig.xml'
& $makePri createconfig /cf $priConfig /dq en-US /pv 10.0.0 /o | Out-Null
if ($LASTEXITCODE -ne 0) { throw 'MakePri createconfig ist fehlgeschlagen.' }
& $makePri new /pr $layoutDir /cf $priConfig /mn $manifestPath /of (Join-Path $layoutDir 'resources.pri') /o
if ($LASTEXITCODE -ne 0) { throw 'MakePri new ist fehlgeschlagen.' }

# ---------------------------------------------------------------------------
# 4. Packen
# ---------------------------------------------------------------------------
Write-Host '==> MSIX packen' -ForegroundColor Cyan
New-Item $outputDir -ItemType Directory -Force | Out-Null
& $makeAppx pack /d $layoutDir /p $packagePath /o
if ($LASTEXITCODE -ne 0) { throw 'MakeAppx ist fehlgeschlagen.' }

# ---------------------------------------------------------------------------
# 5. Signieren
# ---------------------------------------------------------------------------
if ($NoSign) {
    Write-Host '==> Signatur übersprungen (-NoSign)' -ForegroundColor Yellow
}
else {
    if (-not (Test-Path $CertificatePath)) {
        throw "Zertifikat '$CertificatePath' nicht gefunden. Mit .\New-DevCertificate.ps1 ein Entwicklerzertifikat erzeugen oder -CertificatePath angeben."
    }
    if (-not $CertificatePassword) {
        $CertificatePassword = Read-Host 'Kennwort des Zertifikats' -AsSecureString
    }

    # Herausgeber im Manifest und Zertifikat müssen übereinstimmen – sonst verweigert Windows die Installation
    $certificate = [System.Security.Cryptography.X509Certificates.X509Certificate2]::new(
        $CertificatePath, $CertificatePassword)
    if ($certificate.Subject -ne $Publisher) {
        throw "Zertifikat-Antragsteller '$($certificate.Subject)' passt nicht zu -Publisher '$Publisher'."
    }

    Write-Host '==> MSIX signieren' -ForegroundColor Cyan
    $plainPassword = [System.Net.NetworkCredential]::new('', $CertificatePassword).Password
    $signArguments = @('sign', '/fd', 'SHA256', '/f', $CertificatePath, '/p', $plainPassword)
    if ($TimestampUrl) {
        & $signTool @signArguments /tr $TimestampUrl /td SHA256 $packagePath
        if ($LASTEXITCODE -ne 0 -and $NonInteractive) {
            # Zeitstempeldienst nicht erreichbar (offline/Proxy): im Postbuild ohne Zeitstempel signieren
            Write-BuildWarning "Zeitstempeldienst '$TimestampUrl' nicht erreichbar – Paket wird ohne Zeitstempel signiert."
            & $signTool @signArguments $packagePath
        }
    }
    else {
        & $signTool @signArguments $packagePath
    }
    if ($LASTEXITCODE -ne 0) { throw 'SignTool ist fehlgeschlagen (Kennwort und Zertifikat prüfen).' }
}

Write-Host ''
Write-Host "Fertig: $packagePath" -ForegroundColor Green
