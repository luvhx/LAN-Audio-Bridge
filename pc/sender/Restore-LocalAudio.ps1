# Stop the LAN Audio Bridge sender and restore Windows playback to Realtek audio.
# The phone receiver may keep running; it simply receives no packets.
$ErrorActionPreference = 'Continue'

Get-CimInstance Win32_Process -Filter "Name = 'powershell.exe'" |
    Where-Object { $_.CommandLine -like '*run-sender.ps1*' } |
    ForEach-Object { Stop-Process -Id $_.ProcessId -Force -ErrorAction SilentlyContinue }

Get-Process -Name 'LanAudioSender' -ErrorAction SilentlyContinue |
    Stop-Process -Force -ErrorAction SilentlyContinue

& (Join-Path $PSScriptRoot 'SetDefaultAudio.exe') set 'Realtek'

Write-Host ''
Write-Host 'Local audio restored.'
Write-Host 'To disable sender autostart:'
Write-Host ('powershell -File "' + (Join-Path $PSScriptRoot 'Ensure-StartupShortcut.ps1') + '" -Disable')
