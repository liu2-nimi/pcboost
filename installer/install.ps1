# PCBoost per-user installer (runs from the IExpress payload folder).
$ErrorActionPreference = 'Stop'
$scriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$testMode = [bool]$env:PCBOOST_INSTALL_DIR
if ($testMode) { $installDir = $env:PCBOOST_INSTALL_DIR } else { $installDir = Join-Path $env:LOCALAPPDATA 'Programs\PCBoost' }
$appName = '一键加速'
$version = '1.0.0'
$exeName = '一键加速.exe'
$noLeftovers = $testMode -or ($env:PCBOOST_NO_SHORTCUTS -eq '1')
$noLaunch = $testMode -or ($env:PCBOOST_NO_LAUNCH -eq '1')
$noDialog = $testMode -or ($env:PCBOOST_NO_DIALOG -eq '1')

function Show-Result {
    param([string]$Message, [string]$Kind = 'Info')
    if ($noDialog) { Write-Output $Message; return }
    Add-Type -AssemblyName System.Windows.Forms
    $icon = [System.Windows.Forms.MessageBoxIcon]::Information
    if ($Kind -eq 'Error') { $icon = [System.Windows.Forms.MessageBoxIcon]::Error }
    [void][System.Windows.Forms.MessageBox]::Show($Message, $appName, [System.Windows.Forms.MessageBoxButtons]::OK, $icon)
}

try {
    if (-not $testMode) {
        Get-Process -Name '一键加速' -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
        Start-Sleep -Milliseconds 300
    }

    New-Item -ItemType Directory -Force -Path $installDir | Out-Null
    $targetExe = Join-Path $installDir $exeName
    Copy-Item -LiteralPath (Join-Path $scriptDir 'PCBoost.exe') -Destination $targetExe -Force
    Copy-Item -LiteralPath (Join-Path $scriptDir 'README.md') -Destination (Join-Path $installDir 'README.md') -Force
    Copy-Item -LiteralPath (Join-Path $scriptDir 'uninstall.ps1') -Destination (Join-Path $installDir 'uninstall.ps1') -Force
    try { Get-ChildItem -LiteralPath $installDir -File -ErrorAction SilentlyContinue | Unblock-File -ErrorAction SilentlyContinue } catch { }

    if (-not $noLeftovers) {
        $shell = New-Object -ComObject WScript.Shell
        $desktopLink = Join-Path ([Environment]::GetFolderPath('DesktopDirectory')) ($appName + '.lnk')
        $shortcut = $shell.CreateShortcut($desktopLink)
        $shortcut.TargetPath = $targetExe
        $shortcut.WorkingDirectory = $installDir
        $shortcut.IconLocation = $targetExe + ',0'
        $shortcut.Description = $appName + ' - 一键加速'
        $shortcut.Save()

        $startFolder = Join-Path ([Environment]::GetFolderPath('Programs')) $appName
        New-Item -ItemType Directory -Force -Path $startFolder | Out-Null
        $startShortcut = $shell.CreateShortcut((Join-Path $startFolder ($appName + '.lnk')))
        $startShortcut.TargetPath = $targetExe
        $startShortcut.WorkingDirectory = $installDir
        $startShortcut.IconLocation = $targetExe + ',0'
        $startShortcut.Description = $appName + ' - 一键加速'
        $startShortcut.Save()

        $uninstallScript = Join-Path $installDir 'uninstall.ps1'
        $uninstallShortcut = $shell.CreateShortcut((Join-Path $startFolder ('卸载 ' + $appName + '.lnk')))
        $uninstallShortcut.TargetPath = Join-Path $env:SystemRoot 'System32\WindowsPowerShell\v1.0\powershell.exe'
        $uninstallShortcut.Arguments = '-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File "' + $uninstallScript + '"'
        $uninstallShortcut.WorkingDirectory = $installDir
        $uninstallShortcut.IconLocation = $targetExe + ',0'
        $uninstallShortcut.Description = '卸载 ' + $appName
        $uninstallShortcut.Save()

        $uninstallKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\PCBoost'
        New-Item -Path $uninstallKey -Force | Out-Null
        $uninstallCommand = 'powershell.exe -NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File "' + $uninstallScript + '"'
        $sizeKb = [int][Math]::Ceiling((Get-Item -LiteralPath $targetExe).Length / 1024)
        Set-ItemProperty -Path $uninstallKey -Name DisplayName -Value $appName
        Set-ItemProperty -Path $uninstallKey -Name DisplayVersion -Value $version
        Set-ItemProperty -Path $uninstallKey -Name Publisher -Value 'liu2-nimi'
        Set-ItemProperty -Path $uninstallKey -Name DisplayIcon -Value ($targetExe + ',0')
        Set-ItemProperty -Path $uninstallKey -Name InstallLocation -Value $installDir
        Set-ItemProperty -Path $uninstallKey -Name UninstallString -Value $uninstallCommand
        Set-ItemProperty -Path $uninstallKey -Name QuietUninstallString -Value $uninstallCommand
        New-ItemProperty -Path $uninstallKey -Name NoModify -Value 1 -PropertyType DWord -Force | Out-Null
        New-ItemProperty -Path $uninstallKey -Name NoRepair -Value 1 -PropertyType DWord -Force | Out-Null
        New-ItemProperty -Path $uninstallKey -Name EstimatedSize -Value $sizeKb -PropertyType DWord -Force | Out-Null
        Set-ItemProperty -Path $uninstallKey -Name InstallDate -Value (Get-Date -Format 'yyyyMMdd')
    }

    if (-not $noLaunch) { Start-Process -FilePath $targetExe }
    Show-Result ("一键加速 {0} 安装完成。`n`n安装位置：{1}`n桌面和开始菜单快捷方式已创建。" -f $version, $installDir)
    exit 0
}
catch {
    Show-Result ("一键加速安装失败：`n" + $_.Exception.Message) 'Error'
    exit 1
}
