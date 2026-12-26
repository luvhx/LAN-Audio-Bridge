param([switch]$Disable)
$ErrorActionPreference = 'Stop'
$startup = [Environment]::GetFolderPath('Startup')
$lnkPath = Join-Path $startup 'LAN Audio Bridge Sender.lnk'
$oldLnk = Join-Path $startup 'Link3 LAN Audio Sender.lnk'
if (Test-Path -LiteralPath $oldLnk) { Remove-Item -LiteralPath $oldLnk -Force }
if ($Disable) {
    if (Test-Path -LiteralPath $lnkPath) { Remove-Item -LiteralPath $lnkPath -Force }
    Write-Output 'STARTUP_DISABLED=1'
    exit 0
}
$ws = New-Object -ComObject WScript.Shell
$shortcut = $ws.CreateShortcut($lnkPath)
$app = Join-Path (Split-Path -Parent $PSScriptRoot) 'app\LanAudioBridge.exe'
$shortcut.TargetPath = $app
$shortcut.Arguments = '--autostart'
$shortcut.WorkingDirectory = Split-Path -Parent $app
$shortcut.WindowStyle = 1
$shortcut.IconLocation = "$app,0"
$shortcut.Description = 'LAN Audio Bridge'
$shortcut.Save()
Write-Output ('STARTUP_ENABLED=1 PATH=' + $lnkPath)
