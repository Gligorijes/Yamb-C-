param(
    [string]$Dotnet = '',
    [string]$Version = '1.2.0',
    [string]$Runtime = 'win-x64',
    [string]$SigningPfx = $env:YAMB_SIGNING_PFX,
    [string]$SigningPassword = $env:YAMB_SIGNING_PASSWORD,
    [string]$TimestampUrl = $(if ($env:YAMB_TIMESTAMP_URL) { $env:YAMB_TIMESTAMP_URL } else { 'http://timestamp.digicert.com' }),
    [switch]$SkipTests
)

$ErrorActionPreference = 'Stop'

if ([string]::IsNullOrWhiteSpace($Dotnet)) {
    if ($env:DOTNET_ROOT) {
        $candidate = Join-Path $env:DOTNET_ROOT 'dotnet.exe'
        $Dotnet = if (Test-Path -LiteralPath $candidate) { $candidate } else { 'dotnet' }
    }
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
    '-p:IncludeSourceRevisionInInformationalVersion=false',
    "-p:Version=$Version",
    "-p:AssemblyVersion=$Version.0",
    "-p:FileVersion=$fileVersion",
    "-p:InformationalVersion=$Version"
)

function Resolve-SignTool {
    if ($env:SIGNTOOL_PATH -and (Test-Path $env:SIGNTOOL_PATH)) { return $env:SIGNTOOL_PATH }

    $command = Get-Command signtool.exe -ErrorAction SilentlyContinue
    if ($command) { return $command.Source }

    $kits = @(
        "${env:ProgramFiles(x86)}\Windows Kits\10\bin",
        "$env:ProgramFiles\Windows Kits\10\bin"
    ) | Where-Object { $_ -and (Test-Path $_) }

    foreach ($root in $kits) {
        $candidate = Get-ChildItem -Path $root -Recurse -Filter signtool.exe -ErrorAction SilentlyContinue |
            Sort-Object FullName -Descending |
            Select-Object -First 1
        if ($candidate) { return $candidate.FullName }
    }

    return $null
}

function Invoke-CodeSign([string]$Path) {
    if ([string]::IsNullOrWhiteSpace($SigningPfx)) {
        Write-Host "Code signing skipped (no certificate configured): $Path" -ForegroundColor Yellow
        return
    }
    if (-not (Test-Path -LiteralPath $SigningPfx)) {
        throw "Signing certificate not found: $SigningPfx"
    }

    $signTool = Resolve-SignTool
    if (-not $signTool) {
        throw 'signtool.exe was not found. Install the Windows SDK or set SIGNTOOL_PATH.'
    }

    $signArgs = @(
        'sign', '/fd', 'SHA256',
        '/f', (Resolve-Path -LiteralPath $SigningPfx).Path,
        '/tr', $TimestampUrl, '/td', 'SHA256'
    )
    if (-not [string]::IsNullOrWhiteSpace($SigningPassword)) {
        $signArgs += @('/p', $SigningPassword)
    }
    $signArgs += $Path

    & $signTool @signArgs
    if ($LASTEXITCODE -ne 0) { throw "Code signing failed for $Path" }
    Write-Host "Signed: $Path" -ForegroundColor Green
}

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
Invoke-CodeSign $standaloneGame

Write-Host '== Publish installer exe ==' -ForegroundColor Cyan
if (Test-Path $artifactDir) { Remove-Item -Recurse -Force $artifactDir }
$null = New-Item -ItemType Directory -Path $artifactDir -Force
& $Dotnet publish $setupProject @common -o $artifactDir
if ($LASTEXITCODE -ne 0) { throw 'Installer publish failed.' }

Copy-Item -LiteralPath $standaloneGame -Destination (Join-Path $artifactDir 'Yamb.exe') -Force
Invoke-CodeSign (Join-Path $artifactDir 'YambSetup.exe')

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
