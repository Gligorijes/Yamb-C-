param(
    [string]$Dotnet = '',
    [string]$Version = '1.0.0',
    [string]$Runtime = 'win-x64',
    [switch]$SkipTests
)

$ErrorActionPreference = 'Stop'

if ([string]::IsNullOrWhiteSpace($Dotnet)) {
    if ($env:DOTNET_ROOT) { $Dotnet = $env:DOTNET_ROOT }
    else { $Dotnet = 'dotnet' }
}

$root = Split-Path -Parent $PSScriptRoot
$gameProject = Join-Path $root 'src\Yamb.Presentation.Wpf\Yamb.Presentation.Wpf.csproj'
$setupProject = Join-Path $root 'tools\installer\YambSetup\YambSetup.csproj'
$payloadDir = Join-Path $root 'tools\installer\YambSetup\Payload'
$artifactDir = Join-Path $root 'artifacts\release'

if ($Version -match '^\d+\.\d+\.\d+$') { $fileVersion = "$Version.1" }
else { $fileVersion = $Version }

$common = @(
    '-c', 'Release',
    '-r', $Runtime,
    '--self-contained', 'true',
    '-p:PublishSingleFile=true',
    '-p:IncludeNativeLibrariesForSelfExtract=true',
    '-p:EnableCompressionInSingleFile=true',
    '-p:PublishTrimmed=false',
    '-p:DebugType=None',
    '-p:DebugSymbols=false',
    "-p:Version=$Version",
    "-p:AssemblyVersion=$Version.0",
    "-p:FileVersion=$fileVersion",
    "-p:InformationalVersion=$Version"
)

if (-not $SkipTests) {
    Write-Host '== Build + tests ==' -ForegroundColor Cyan
    & $Dotnet test (Join-Path $root 'YambGame.sln') -c Release --logger 'console;verbosity=minimal'
    if ($LASTEXITCODE -ne 0) { throw 'Tests failed; release aborted.' }
}

Write-Host '== Publish standalone game exe ==' -ForegroundColor Cyan
if (Test-Path $payloadDir) { Remove-Item -Recurse -Force $payloadDir }
$null = New-Item -ItemType Directory -Path $payloadDir -Force
& $Dotnet publish $gameProject @common -o $payloadDir
if ($LASTEXITCODE -ne 0) { throw 'Game publish failed.' }

$publishedGame = Join-Path $payloadDir 'Yamb.Presentation.Wpf.exe'
if (-not (Test-Path $publishedGame)) { throw 'Published game exe not found.' }
$standaloneGame = Join-Path $payloadDir 'Yamb.exe'
Move-Item -LiteralPath $publishedGame -Destination $standaloneGame -Force

Write-Host '== Publish installer exe ==' -ForegroundColor Cyan
if (Test-Path $artifactDir) { Remove-Item -Recurse -Force $artifactDir }
$null = New-Item -ItemType Directory -Path $artifactDir -Force
& $Dotnet publish $setupProject @common -o $artifactDir
if ($LASTEXITCODE -ne 0) { throw 'Installer publish failed.' }

Copy-Item -LiteralPath $standaloneGame -Destination (Join-Path $artifactDir 'Yamb.exe') -Force

Write-Host ''
Write-Host '== Release artifacts ==' -ForegroundColor Green
Get-ChildItem $artifactDir | ForEach-Object {
    $hash = (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash
    $size = [int64]$_.Length
    '{0,-20} {1,12:N0} bytes  SHA256={2}' -f $_.Name, $size, $hash
}
Write-Host ''
Write-Host ('Standalone: ' + (Join-Path $artifactDir 'Yamb.exe')) -ForegroundColor Green
Write-Host ('Installer:  ' + (Join-Path $artifactDir 'YambSetup.exe')) -ForegroundColor Green
