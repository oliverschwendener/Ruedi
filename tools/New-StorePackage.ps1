# Builds the Microsoft Store upload: one unsigned .msixbundle with x64, ARM64 and x86, Release, in artifacts/store.
# Partner Center signs it with the reserved identity (1915OliverSchwendener.Ruedi), so no certificate is needed.
#   pwsh tools/New-StorePackage.ps1                    # uses the version in src/Ruedi/Package.appxmanifest
#   pwsh tools/New-StorePackage.ps1 -Version 1.2.0     # stamps 1.2.0.0 into the manifest first (CI does this)
# Every submission needs a higher version than the last, and its fourth part must be 0 (the Store reserves it).
param(
    [string]$Version,
    [string]$RepoRoot = (Join-Path $PSScriptRoot '..'))

$ErrorActionPreference = 'Stop'
$project = Join-Path $RepoRoot 'src\Ruedi\Ruedi.csproj'
$manifestPath = Join-Path $RepoRoot 'src\Ruedi\Package.appxmanifest'

if ($Version) {
    # "1.2.0", "v1.2.0" or "1.2.0.0" → "1.2.0.0".
    if ($Version -notmatch '^v?(\d+)\.(\d+)\.(\d+)(\.0)?$') {
        throw "Version '$Version' must look like 1.2.0 (or v1.2.0)."
    }

    $stamped = "$($Matches[1]).$($Matches[2]).$($Matches[3]).0"
    $text = [IO.File]::ReadAllText($manifestPath)
    $text = [regex]::Replace($text, '(<Identity\b[^>]*\bVersion=")[^"]*(")', "`${1}$stamped`${2}")
    [IO.File]::WriteAllText($manifestPath, $text)
}

$identity = ([xml](Get-Content $manifestPath)).Package.Identity
if ($identity.Version -notmatch '^\d+\.\d+\.\d+\.0$') {
    throw "Version $($identity.Version) must end in .0: the Store reserves the last part."
}

if (-not (Get-Command winapp -ErrorAction SilentlyContinue)) {
    throw 'The winapp CLI is required (https://github.com/microsoft/WinAppCli).'
}

$outputDir = Join-Path $RepoRoot 'artifacts\store'
New-Item -ItemType Directory -Force $outputDir | Out-Null
$output = Join-Path $outputDir "Ruedi_$($identity.Version)_x64_arm64_x86.msixbundle"

# Self-contained: the Store installs the Windows App SDK runtime (a package dependency), but not .NET. Without the
# runtime in the package, Ruedi wouldn't start on a PC without the .NET 10 Desktop Runtime.
& winapp package $project -c Release --arch x64 --arch arm64 --arch x86 --no-sign -p SelfContained=true --output $output
if ($LASTEXITCODE -ne 0) { throw 'winapp package failed.' }

Write-Host "Store upload for $($identity.Name) $($identity.Version): $output"
