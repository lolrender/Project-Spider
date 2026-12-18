$ErrorActionPreference = "Stop"

$repoRoot = Split-Path -Parent $PSScriptRoot
$project = Join-Path $repoRoot "src\ProjectSpider.Desktop\ProjectSpider.Desktop.csproj"
$publishDir = Join-Path $repoRoot "publish\win-x64"
$installerScript = Join-Path $PSScriptRoot "ProjectSpider.iss"
$artifactDir = Join-Path $repoRoot "artifacts"

Write-Host "Publishing Project Spider as a self-contained Windows x64 app..." -ForegroundColor Cyan
dotnet publish $project -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=None -p:DebugSymbols=false -o $publishDir
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed." }

$programFiles = [Environment]::GetFolderPath("ProgramFiles")
$programFilesX86 = [Environment]::GetFolderPath("ProgramFilesX86")
$isccCandidates = @(
    (Join-Path $programFiles "Inno Setup 6\ISCC.exe"),
    (Join-Path $programFilesX86 "Inno Setup 6\ISCC.exe"),
    (Join-Path $programFiles "Inno Setup 7\ISCC.exe"),
    (Join-Path $programFilesX86 "Inno Setup 7\ISCC.exe"),
    (Join-Path $env:LOCALAPPDATA "Programs\Inno Setup 6\ISCC.exe"),
    (Join-Path $env:LOCALAPPDATA "Programs\Inno Setup 7\ISCC.exe")
)
$iscc = $isccCandidates | Where-Object { $_ -and (Test-Path $_) } | Select-Object -First 1

if (-not $iscc) {
    Write-Host "The app was published successfully, but Inno Setup was not found." -ForegroundColor Yellow
    Write-Host "Install Inno Setup 6 or 7, then rerun: .\installer\build-installer.ps1"
    Write-Host "Standalone app location: $publishDir\ProjectSpider.Desktop.exe"
    exit 0
}

New-Item -ItemType Directory -Force -Path $artifactDir | Out-Null
Write-Host "Building the Windows installer..." -ForegroundColor Cyan
& $iscc $installerScript
if ($LASTEXITCODE -ne 0) { throw "Inno Setup compilation failed." }

Write-Host "Installer created: $artifactDir\ProjectSpiderSetup.exe" -ForegroundColor Green
