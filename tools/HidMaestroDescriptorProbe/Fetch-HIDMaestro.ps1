$ErrorActionPreference = "Stop"

$version = "2.4.2"
$assetName = "HIDMaestro-v$version.zip"
$downloadUrl = "https://github.com/hifihedgehog/HIDMaestro/releases/download/v$version/$assetName"
$scriptRoot = Split-Path -Parent $MyInvocation.MyCommand.Path
$vendorDirectory = Join-Path $scriptRoot "vendor"
$tempDirectory = Join-Path ([System.IO.Path]::GetTempPath()) ("Spider-HIDMaestro-" + [guid]::NewGuid())
$archivePath = Join-Path $tempDirectory $assetName

try {
    New-Item -ItemType Directory -Path $tempDirectory -Force | Out-Null
    New-Item -ItemType Directory -Path $vendorDirectory -Force | Out-Null

    Write-Host "Downloading official HIDMaestro $version release..."
    Invoke-WebRequest -Uri $downloadUrl -OutFile $archivePath

    Expand-Archive -LiteralPath $archivePath -DestinationPath $tempDirectory -Force

    $dllMatches = @(Get-ChildItem -LiteralPath $tempDirectory -Filter "HIDMaestro.Core.dll" -File -Recurse)
    if ($dllMatches.Count -ne 1) {
        throw "Expected exactly one HIDMaestro.Core.dll in the release archive; found $($dllMatches.Count)."
    }

    $destination = Join-Path $vendorDirectory "HIDMaestro.Core.dll"
    Copy-Item -LiteralPath $dllMatches[0].FullName -Destination $destination -Force

    Write-Host "SDK copied to: $destination"
    Write-Host "This script only downloads and extracts the SDK assembly."
    Write-Host "It does not install drivers, create virtual devices, or change device configuration."
}
finally {
    if (Test-Path -LiteralPath $tempDirectory) {
        Remove-Item -LiteralPath $tempDirectory -Recurse -Force
    }
}
