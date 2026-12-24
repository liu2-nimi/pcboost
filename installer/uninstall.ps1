$ErrorActionPreference = 'SilentlyContinue'
$appName = '一键加速'
$scriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$testMode = ($env:PCBOOST_UNINSTALL_TEST -eq '1')

if (-not $testMode) {
    Add-Type -AssemblyName System.Windows.Forms
    $answer = [System.Windows.Forms.MessageBox]::Show(
        "确定要卸载 [一键加速] 吗？`n`n程序文件和快捷方式会被删除；源码中的 dist 文件夹不受影响。",
        '卸载 一键加速',
        [System.Windows.Forms.MessageBoxButtons]::YesNo,
        [System.Windows.Forms.MessageBoxIcon]::Question,
        [System.Windows.Forms.MessageBoxDefaultButton]::Button2)
    if ($answer -ne [System.Windows.Forms.DialogResult]::Yes) { exit 0 }

    Get-Process -Name '一键加速' -ErrorAction SilentlyContinue | Stop-Process -Force
    $desktopLink = Join-Path ([Environment]::GetFolderPath('DesktopDirectory')) ($appName + '.lnk')
    Remove-Item -LiteralPath $desktopLink -Force
    $startFolder = Join-Path ([Environment]::GetFolderPath('Programs')) $appName
    Remove-Item -LiteralPath $startFolder -Recurse -Force
    Remove-Item -Path 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\PCBoost' -Recurse -Force
}

# Remove the installed folder after this PowerShell process exits.
$escapedDir = $scriptDir -replace "'", "''"
$cleanup = "Start-Sleep -Seconds 2; Remove-Item -LiteralPath '$escapedDir' -Recurse -Force"
$encoded = [Convert]::ToBase64String([Text.Encoding]::Unicode.GetBytes($cleanup))
Start-Process -FilePath 'powershell.exe' -ArgumentList @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-WindowStyle', 'Hidden', '-EncodedCommand', $encoded) -WindowStyle Hidden
exit 0
