#Requires -Version 7.0
[CmdletBinding()]
param(
    [string] $IsccPath = (Join-Path ${env:ProgramFiles(x86)} 'Inno Setup 6\ISCC.exe')
)

$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$compiler = (Get-Command -Name $IsccPath -CommandType Application).Source
$project = Join-Path $repo 'src\KanataStudio\KanataStudio.csproj'

$version = dotnet msbuild $project -nologo -verbosity:quiet -target:ResolveKanataVersion -getProperty:Version
if ($LASTEXITCODE -ne 0 -or $version -isnot [string] -or $version -cnotmatch '^\d+\.\d+\.\d+$') {
    throw 'Could not resolve a numeric package version. Build from a full Git checkout.'
}

$outputRoot = Join-Path $repo 'artifacts\windows-release'
$output = Join-Path $outputRoot $version
if (Test-Path -LiteralPath $output) {
    throw "Release output already exists at $output. Move it aside before building another candidate."
}

$work = Join-Path $outputRoot ([Guid]::NewGuid().ToString('N'))
$publish = Join-Path $work 'publish'
$release = Join-Path $work 'release'
New-Item -ItemType Directory -Path $release -Force | Out-Null
try {
    dotnet publish $project -c Release -r win-x64 --self-contained -o $publish "-p:Version=$version"
    if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed with exit code $LASTEXITCODE." }
    Copy-Item -LiteralPath (Join-Path $repo 'LICENSE') -Destination $publish

    $notices = Join-Path $publish 'Third-party notices'
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'notices') -Destination $notices -Recurse
    $deps = Get-Content -LiteralPath (Join-Path $publish 'KanataStudio.deps.json') -Raw | ConvertFrom-Json -AsHashtable
    $assets = Get-Content -LiteralPath (Join-Path (Split-Path $project) 'obj\project.assets.json') -Raw | ConvertFrom-Json -AsHashtable
    foreach ($library in $deps.libraries.GetEnumerator()) {
        if ($library.Value.type -notin 'package', 'runtimepack') { continue }

        $packagePath = $library.Key.ToLowerInvariant() -replace '^runtimepack\.', ''
        $packageDir = $assets.packageFolders.Keys | ForEach-Object { Join-Path $_ $packagePath } |
            Where-Object { Test-Path -LiteralPath $_ -PathType Container } | Select-Object -First 1
        if (!$packageDir) { throw "Could not locate restored package $($library.Key)." }
        $licenseFiles = @(Get-ChildItem -LiteralPath $packageDir -File |
            Where-Object Name -Match '^(licen[cs]e|third-party-notices)(\.[^.]+)?$')
        if ($licenseFiles.Count -gt 0) {
            $libraryName = ($library.Key -split '/', 2)[0] -replace '^runtimepack\.', ''
            $destination = New-Item -ItemType Directory -Path (Join-Path $notices $libraryName)
            Copy-Item -LiteralPath $licenseFiles.FullName -Destination $destination.FullName
        }
    }

    $definition = Join-Path $PSScriptRoot 'KanataStudio.iss'
    & $compiler /Qp "/DAppVersion=$version" "/DPublishDir=$publish" "/O$release" $definition
    if ($LASTEXITCODE -ne 0) { throw "Inno Setup failed with exit code $LASTEXITCODE." }

    $installer = Join-Path $release "KanataStudio-$version-win-x64-setup.exe"
    $sha256 = (Get-FileHash -LiteralPath $installer -Algorithm SHA256).Hash
    $manifests = Join-Path $release "manifests\h\helldio\KanataStudio\$version"
    New-Item -ItemType Directory -Path $manifests | Out-Null
    foreach ($template in Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot 'winget') -Filter '*.yaml.in') {
        $yaml = (Get-Content -LiteralPath $template.FullName -Raw).Replace('@VERSION@', $version).Replace('@SHA256@', $sha256)
        Set-Content -LiteralPath (Join-Path $manifests $template.BaseName) -Value $yaml -Encoding utf8NoBOM -NoNewline
    }

    [IO.Directory]::Move($release, $output)
    Write-Host "Release candidate created at $output"
}
finally {
    [IO.Directory]::Delete($work, $true)
}
