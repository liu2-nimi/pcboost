$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$distExe = Join-Path $root 'dist\一键加速.exe'
$readme = Join-Path $root 'README.md'
$release = Join-Path $root 'release'
$stage = Join-Path ([IO.Path]::GetTempPath()) 'pcboost-setup-build'
$installerName = 'PCBoost-Installer-1.0.0.zip'
$portableName = 'PCBoost-Portable-1.0.0.zip'

if (-not (Test-Path -LiteralPath $distExe)) { throw "Missing built EXE: $distExe" }
if (Test-Path -LiteralPath $stage) { Remove-Item -LiteralPath $stage -Recurse -Force }
New-Item -ItemType Directory -Force -Path $release | Out-Null

function Copy-WithBom([string]$Source, [string]$Destination) {
    $text = [IO.File]::ReadAllText($Source, [Text.Encoding]::UTF8)
    [IO.File]::WriteAllText($Destination, $text, (New-Object Text.UTF8Encoding($true)))
}

Add-Type -AssemblyName System.IO.Compression.FileSystem

$portableDir = Join-Path $stage 'portable\PCBoost-Portable-1.0.0'
New-Item -ItemType Directory -Force -Path $portableDir | Out-Null
Copy-Item -LiteralPath $distExe -Destination (Join-Path $portableDir '一键加速.exe') -Force
Copy-Item -LiteralPath $readme -Destination (Join-Path $portableDir 'README.md') -Force
$portableZip = Join-Path $release $portableName
if (Test-Path -LiteralPath $portableZip) { Remove-Item -LiteralPath $portableZip -Force }
[System.IO.Compression.ZipFile]::CreateFromDirectory(
    $portableDir, $portableZip, [System.IO.Compression.CompressionLevel]::Optimal, $true)

$installerDir = Join-Path $stage 'installer\PCBoost-Installer-1.0.0'
New-Item -ItemType Directory -Force -Path $installerDir | Out-Null
Copy-Item -LiteralPath $distExe -Destination (Join-Path $installerDir 'PCBoost.exe') -Force
Copy-Item -LiteralPath $readme -Destination (Join-Path $installerDir 'README.md') -Force
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'install.cmd') -Destination (Join-Path $installerDir 'install.cmd') -Force
Copy-WithBom (Join-Path $PSScriptRoot 'install.ps1') (Join-Path $installerDir 'install.ps1')
Copy-WithBom (Join-Path $PSScriptRoot 'uninstall.ps1') (Join-Path $installerDir 'uninstall.ps1')
$installerZip = Join-Path $release $installerName
if (Test-Path -LiteralPath $installerZip) { Remove-Item -LiteralPath $installerZip -Force }
[System.IO.Compression.ZipFile]::CreateFromDirectory(
    $installerDir, $installerZip, [System.IO.Compression.CompressionLevel]::Optimal, $true)

$legacySetup = Join-Path $release 'PCBoost-Setup-1.0.0.exe'
if (Test-Path -LiteralPath $legacySetup) { Remove-Item -LiteralPath $legacySetup -Force }

$lines = @()
foreach ($name in @($installerName, $portableName)) {
    $hash = (Get-FileHash -LiteralPath (Join-Path $release $name) -Algorithm SHA256).Hash
    $lines += ($hash + '  ' + $name)
}
Set-Content -LiteralPath (Join-Path $release 'SHA256SUMS.txt') -Value $lines -Encoding ASCII

Get-ChildItem -LiteralPath $release -File | Sort-Object Name | ForEach-Object {
    Write-Output ("Built: {0} ({1} bytes)" -f $_.FullName, $_.Length)
}
if (Test-Path -LiteralPath $stage) { Remove-Item -LiteralPath $stage -Recurse -Force }
