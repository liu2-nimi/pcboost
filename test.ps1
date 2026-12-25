$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$build = Join-Path $root '.build'
New-Item -ItemType Directory -Force -Path $build | Out-Null
$testExe = Join-Path $build 'EngineTests.exe'
$testData = Join-Path $build ('run-' + [Guid]::NewGuid().ToString('N'))

$sources = @(
    (Join-Path $root 'src\Native.cs'),
    (Join-Path $root 'src\BoostEngine.cs'),
    (Join-Path $root 'src\AdminMode.cs'),
    (Join-Path $root 'src\AutoBoostPolicy.cs'),
    (Join-Path $root 'src\AppSettings.cs'),
    (Join-Path $root 'src\ProcessJanitor.cs'),
    (Join-Path $root 'tests\EngineTests.cs')
)
$compilerArgs = @(
    '/nologo',
    '/target:exe',
    '/optimize+',
    '/platform:anycpu',
    '/langversion:5',
    '/codepage:65001',
    '/utf8output',
    '/r:System.dll',
    '/r:System.Core.dll',
    ('/out:' + $testExe)
) + $sources

& $csc @compilerArgs
if ($LASTEXITCODE -ne 0) { throw "Test compile failed with exit code $LASTEXITCODE" }
& $testExe $testData
exit $LASTEXITCODE
