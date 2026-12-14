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
    if ($dllMatches.Count -eq 0) {
        throw "No HIDMaestro.Core.dll was found in the release archive."
    }

    # The release archive contains multiple copies. Accept them only when their
    # contents are byte-for-byte identical; otherwise require manual inspection.
    $hashedMatches = @(
        foreach ($dll in $dllMatches) {
            [pscustomobject]@{
                File = $dll
                Hash = (Get-FileHash -LiteralPath $dll.FullName -Algorithm SHA256).Hash
            }
        }
    )
    $distinctHashes = @($hashedMatches.Hash | Sort-Object -Unique)
    if ($distinctHashes.Count -ne 1) {
        $details = ($hashedMatches | ForEach-Object {
            "  $($_.File.FullName) [$($_.Hash)]"
        }) -join [Environment]::NewLine
        throw ("The archive contains {0} different HIDMaestro.Core.dll candidates. No file was selected: {1}{2}" -f $dllMatches.Count, [Environment]::NewLine, $details)
    }

    $destination = Join-Path $vendorDirectory "HIDMaestro.Core.dll"
    Copy-Item -LiteralPath $hashedMatches[0].File.FullName -Destination $destination -Force

    Write-Host "Found $($dllMatches.Count) identical copies; SHA-256: $($distinctHashes[0])"
    Write-Host "SDK copied to: $destination"
    Write-Host "This script only downloads and extracts the SDK assembly."
    Write-Host "It does not install drivers, create virtual devices, or change device configuration."
}
finally {
    if (Test-Path -LiteralPath $tempDirectory) {
        Remove-Item -LiteralPath $tempDirectory -Recurse -Force
    }
}
