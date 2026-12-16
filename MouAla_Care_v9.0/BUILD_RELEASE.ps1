[CmdletBinding()]
param(
    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Release',
    [switch]$SelfContained = $true,
    [switch]$SingleFile = $true,
    [switch]$SkipRestore,
    [switch]$NoBackup
)

$ErrorActionPreference = 'Stop'
$ProjectDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$Project = Join-Path $ProjectDir 'MouAlaCare.csproj'
$PublishDir = Join-Path $ProjectDir 'artifacts\publish'
$BackupDir = Join-Path $ProjectDir 'artifacts\source-backups'

function Stop-Build([string]$Message) {
    Write-Host "[ERROR] $Message" -ForegroundColor Red
    exit 1
}

Write-Host 'MouAla Care 9.9.2 - Security Hardening (.NET 10 LTS)' -ForegroundColor Cyan
Write-Host "Project: $ProjectDir"

if (-not $IsWindows -and $env:OS -ne 'Windows_NT') {
    Stop-Build 'WPF publishing must run on Windows. Use a Windows 10/11 machine.'
}
if (-not (Test-Path -LiteralPath $Project)) {
    Stop-Build 'MouAlaCare.csproj was not found beside this script.'
}

$Dotnet = Get-Command dotnet -ErrorAction SilentlyContinue
if (-not $Dotnet) {
    Stop-Build '.NET SDK was not found. Install the .NET 10 LTS SDK, not only the runtime.'
}

$SdkList = & dotnet --list-sdks 2>&1
if ($LASTEXITCODE -ne 0) { Stop-Build 'Unable to query installed .NET SDKs.' }
$HasNet10 = $false
foreach ($Line in $SdkList) {
    if ($Line -match '^10\.0\.') { $HasNet10 = $true; break }
}
if (-not $HasNet10) {
    Stop-Build '.NET 10 LTS SDK is required. Install the latest servicing release of .NET 10 SDK.'
}

if (-not $SkipRestore) {
    Write-Host '[1/4] Restoring NuGet packages...' -ForegroundColor Yellow
    & dotnet restore $Project -r win-x64
    if ($LASTEXITCODE -ne 0) { Stop-Build 'NuGet restore failed.' }
}

Write-Host '[2/4] Building project...' -ForegroundColor Yellow
& dotnet build $Project -c $Configuration -r win-x64 --no-restore
if ($LASTEXITCODE -ne 0) { Stop-Build 'Build failed. Review the compiler output above.' }

Write-Host '[3/4] Publishing Windows x64 application...' -ForegroundColor Yellow
New-Item -ItemType Directory -Force -Path $PublishDir | Out-Null
$PublishArgs = @('publish', $Project, '-c', $Configuration, '-r', 'win-x64', '--no-restore', '-o', $PublishDir)
if ($SelfContained) { $PublishArgs += '--self-contained'; $PublishArgs += 'true' }
else { $PublishArgs += '--self-contained'; $PublishArgs += 'false' }
if ($SingleFile) {
    $PublishArgs += '-p:PublishSingleFile=true'
    $PublishArgs += '-p:IncludeAllContentForSelfExtract=true'
    $PublishArgs += '-p:IncludeNativeLibrariesForSelfExtract=true'
    $PublishArgs += '-p:EnableCompressionInSingleFile=true'
}
$PublishArgs += '-p:DebugType=none'
$PublishArgs += '-p:DebugSymbols=false'
& dotnet @PublishArgs
if ($LASTEXITCODE -ne 0) { Stop-Build 'Publish failed.' }

$Exe = Join-Path $PublishDir 'MouAla_Care.exe'
if (-not (Test-Path -LiteralPath $Exe)) { Stop-Build 'Expected EXE was not produced.' }

Write-Host '[4/4] Verifying artifact and creating source backup...' -ForegroundColor Yellow
$Info = Get-Item -LiteralPath $Exe
if ($Info.Length -lt 100KB) { Write-Warning 'The EXE is unusually small; inspect publish output before deployment.' }
Get-FileHash -LiteralPath $Exe -Algorithm SHA256 | Format-List | Out-Host

if (-not $NoBackup) {
    New-Item -ItemType Directory -Force -Path $BackupDir | Out-Null
    $Stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
    $Zip = Join-Path $BackupDir "MouAla_Care_9.9.2_Source_$Stamp.zip"
    $Files = Get-ChildItem -LiteralPath $ProjectDir -Recurse -File | Where-Object {
        $_.FullName -notmatch '[\\/](bin|obj|artifacts|\.vs)[\\/]'
    }
    Compress-Archive -LiteralPath $Files.FullName -DestinationPath $Zip -CompressionLevel Optimal
    Write-Host "Source backup: $Zip" -ForegroundColor Green
}

Write-Host "SUCCESS: $Exe" -ForegroundColor Green
Write-Host 'Note: a successful build does not replace runtime testing on the target Windows PC.' -ForegroundColor DarkYellow
