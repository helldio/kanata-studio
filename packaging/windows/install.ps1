#Requires -Version 5.1
[CmdletBinding()]
param(
    [string] $Version = 'latest',
    [Alias('h', '?')]
    [switch] $Help
)

$ErrorActionPreference = 'Stop'

if ($Help) {
    Write-Output 'Usage: .\install.ps1 [-Version VERSION]'
    Write-Output 'Install the latest release, or a numeric version such as 0.2.1.'
    return
}

if ($Version -cne 'latest' -and $Version -cnotmatch '\Av?[0-9]+\.[0-9]+\.[0-9]+\z') {
    throw 'Use a numeric release version such as 0.2.1.'
}
if ([Environment]::OSVersion.Platform -ne [PlatformID]::Win32NT -or
    [System.Runtime.InteropServices.RuntimeInformation]::OSArchitecture -ne 'X64') {
    throw 'This installer requires x64 Windows.'
}

$repo = 'helldio/kanata-studio'
$releasePath = 'latest'
if ($Version -cne 'latest') {
    $releasePath = "tags/v$($Version.TrimStart('v'))"
}
$release = Invoke-RestMethod -UseBasicParsing -Uri "https://api.github.com/repos/$repo/releases/$releasePath"
if ($release.tag_name -cnotmatch '\Av([0-9]+\.[0-9]+\.[0-9]+)\z') {
    throw 'Could not resolve a numeric release tag.'
}
$releaseVersion = $Matches[1]
if ($Version -cne 'latest' -and $releaseVersion -cne $Version.TrimStart('v')) {
    throw "GitHub returned an unexpected release tag: $($release.tag_name)."
}

$assetName = "KanataStudio-$releaseVersion-win-x64-setup.exe"
$assets = @($release.assets | Where-Object Name -CEQ $assetName)
if ($assets.Count -ne 1) {
    throw "Release v$releaseVersion does not provide a unique $assetName. Choose a release with a Windows installer."
}
if ($assets[0].digest -cnotmatch '\Asha256:([0-9a-fA-F]{64})\z') {
    throw "GitHub did not publish a valid SHA-256 digest for $assetName."
}
$expectedHash = $Matches[1]

$work = Join-Path ([IO.Path]::GetTempPath()) "kanata-studio-$([Guid]::NewGuid().ToString('N'))"
$installer = Join-Path $work $assetName
[IO.Directory]::CreateDirectory($work) | Out-Null
try {
    Write-Host "Downloading Kanata Studio $releaseVersion (Windows x64)..."
    $download = "https://github.com/$repo/releases/download/v$releaseVersion/$assetName"
    Invoke-WebRequest -UseBasicParsing -Uri $download -OutFile $installer
    if ((Get-FileHash -LiteralPath $installer -Algorithm SHA256).Hash -ne $expectedHash) {
        throw 'Windows installer checksum verification failed.'
    }

    $setup = Start-Process -FilePath $installer -WorkingDirectory $work -NoNewWindow -Wait -PassThru -ArgumentList @(
        '/SP-', '/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART', '/NOCLOSEAPPLICATIONS'
    )
    if ($setup.ExitCode -ne 0) {
        throw "Kanata Studio setup failed with exit code $($setup.ExitCode)."
    }
}
finally {
    try {
        [IO.File]::Delete($installer)
        [IO.Directory]::Delete($work)
    }
    catch {
        Write-Warning "Could not clean up installer files in $work. $($_.Exception.Message)"
    }
}

Write-Host "Installed Kanata Studio $releaseVersion. Open Kanata Studio from the Start menu."
Write-Host 'Install the Kanata engine separately and select it in Studio Settings.'
