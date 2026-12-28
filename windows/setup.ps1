[CmdletBinding()]
param([switch]$Yes, [switch]$NoShortcut)

$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot -Parent
$ziel = Join-Path $repo 'dist\TFT-Planer-win-x64'
$exe = Join-Path $ziel 'TFT-Planer.exe'
$eigen = Join-Path $env:LOCALAPPDATA 'Microsoft\dotnet'

function Test-Sdk([string]$dotnet) {
    if (-not $dotnet -or -not (Test-Path $dotnet)) { return $false }
    return [bool](& $dotnet --list-sdks | Where-Object { $_ -match '^8\.' })
}

function Invoke-Dotnet {
    & $script:dotnet @args
    if ($LASTEXITCODE -ne 0) { throw "dotnet $($args[0]) failed with exit code $LASTEXITCODE" }
}

$laeuft = Get-Process -Name 'TFT-Planer' -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $exe }
if ($laeuft) { throw 'TFT-Planer is running. Close it and start the setup again.' }

$aufPfad = Get-Command dotnet -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1 -ExpandProperty Source
$dotnet = @($aufPfad, (Join-Path $eigen 'dotnet.exe')) | Where-Object { Test-Sdk $_ } | Select-Object -First 1

if (-not $dotnet) {
    Write-Host 'No .NET 8 SDK found. A .NET runtime alone is not enough to build the app.'
    if (-not $Yes -and (Read-Host "Install it for your user into $eigen, without admin rights? (y/n)") -notmatch '^[yYjJ]') {
        throw 'Install the .NET 8 SDK from https://dotnet.microsoft.com/download/dotnet/8.0 and start the setup again.'
    }
    [Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12
    $installer = Join-Path ([IO.Path]::GetTempPath()) "dotnet-install-$([guid]::NewGuid().ToString('N')).ps1"
    try {
        Invoke-WebRequest 'https://dot.net/v1/dotnet-install.ps1' -OutFile $installer -UseBasicParsing
        & powershell.exe -NoProfile -ExecutionPolicy Bypass -File $installer -Channel 8.0 -InstallDir $eigen -NoPath
        if ($LASTEXITCODE -ne 0) { throw "The .NET installer failed with exit code $LASTEXITCODE" }
    }
    finally { Remove-Item $installer -ErrorAction SilentlyContinue }
    $dotnet = Join-Path $eigen 'dotnet.exe'
    if (-not (Test-Sdk $dotnet)) { throw "The .NET 8 SDK is still missing in $eigen" }
}

$vorher = $env:DOTNET_ROOT
$env:DOTNET_ROOT = Split-Path $dotnet -Parent
Write-Host "Using $dotnet"
Push-Location $repo
try {
    Invoke-Dotnet test windows/TFTPlaner.Tests/TFTPlaner.Tests.csproj -c Release --verbosity minimal
    Invoke-Dotnet publish windows/TFTPlaner/TFTPlaner.csproj -c Release -r win-x64 --self-contained true '-p:PublishSingleFile=true' '-p:IncludeNativeLibrariesForSelfExtract=true' -o $ziel
}
finally {
    Pop-Location
    $env:DOTNET_ROOT = $vorher
}

if (-not $NoShortcut) {
    $link = (New-Object -ComObject WScript.Shell).CreateShortcut((Join-Path ([Environment]::GetFolderPath('Programs')) 'TFT-Planer.lnk'))
    $link.TargetPath = $exe
    $link.WorkingDirectory = $ziel
    $link.Save()
    Write-Host 'Start menu shortcut created.'
}
Write-Host "Ready: $exe"
