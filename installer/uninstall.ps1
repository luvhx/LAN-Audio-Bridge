$ErrorActionPreference = 'SilentlyContinue'
$dest = Split-Path -Parent $MyInvocation.MyCommand.Path
Get-Process -Name 'LanAudioBridge','LanAudioSender' | Stop-Process -Force
Start-Sleep -Milliseconds 400
$shell = New-Object -ComObject WScript.Shell
$shortcuts = @(
    (Join-Path ([Environment]::GetFolderPath('DesktopDirectory')) 'LAN Audio Bridge.lnk'),
    (Join-Path ([Environment]::GetFolderPath('Programs')) 'LAN Audio Bridge.lnk'),
    (Join-Path ([Environment]::GetFolderPath('Programs')) '虚拟声卡驱动向导.lnk'),
    (Join-Path ([Environment]::GetFolderPath('Startup')) 'LAN Audio Bridge Sender.lnk')
)
foreach ($s in $shortcuts) { if (Test-Path -LiteralPath $s) { Remove-Item -LiteralPath $s -Force } }
Remove-Item -LiteralPath 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\LANAudioBridge' -Recurse -Force
Remove-Item -LiteralPath (Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'LAN Audio Bridge') -Recurse -Force
$cmd = 'ping 127.0.0.1 -n 3 >nul & rmdir /s /q "' + $dest + '"'
Start-Process -FilePath 'cmd.exe' -ArgumentList '/c', $cmd -WindowStyle Hidden
