$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $csc)) {
    throw "C# compiler not found: $csc"
}

$icon = Join-Path $root 'src\app.ico'
if (-not (Test-Path -LiteralPath $icon)) {
    & (Join-Path $root 'make-icon.ps1')
    if ($LASTEXITCODE -ne 0) { throw 'Icon generation failed.' }
}

$dist = Join-Path $root 'dist'
New-Item -ItemType Directory -Force -Path $dist | Out-Null
$outFile = Join-Path $dist (-join ([char[]]@(0x4E00, 0x952E, 0x52A0, 0x901F)) + '.exe')
$sources = @(
    'src\Program.cs',
    'src\Native.cs',
    'src\BoostEngine.cs',
    'src\AdminMode.cs',
    'src\AutoBoostPolicy.cs',
    'src\AppSettings.cs',
    'src\ProcessJanitor.cs',
    'src\AutoGuard.cs',
    'src\Theme.cs',
    'src\Controls.cs',
    'src\SettingsForm.cs',
    'src\MainForm.cs'
) | ForEach-Object { Join-Path $root $_ }

$compilerArgs = @(
    '/nologo',
    '/target:winexe',
    '/optimize+',
    '/platform:anycpu',
    '/langversion:5',
    '/codepage:65001',
    '/utf8output',
    '/r:System.dll',
    '/r:System.Drawing.dll',
    '/r:System.Windows.Forms.dll',
    ('/win32manifest:' + (Join-Path $root 'src\app.manifest')),
    ('/win32icon:' + $icon),
    ('/out:' + $outFile)
) + $sources

& $csc @compilerArgs
if ($LASTEXITCODE -ne 0) {
    throw "Build failed with exit code $LASTEXITCODE"
}
$size = [Math]::Round((Get-Item -LiteralPath $outFile).Length / 1KB, 1)
Write-Host "Built: $outFile ($size KB)"
