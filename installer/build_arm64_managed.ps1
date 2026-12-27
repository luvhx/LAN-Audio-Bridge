param([string]$VariantRoot = '')
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
if (-not $VariantRoot) { $VariantRoot = Join-Path $root 'dist\LAN-Audio-Bridge-Web-v1.0.0-arm64' }
$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$runtimeFacade = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\System.Runtime.dll'
$app = Join-Path $VariantRoot 'app'
$sender = Join-Path $VariantRoot 'sender'
if (-not (Test-Path -LiteralPath $csc)) { throw 'Framework C# compiler not found' }
if (-not (Test-Path -LiteralPath "$app\NAudio.dll")) { throw 'ARM64 staging folder is missing NAudio.dll' }

# AnyCPU IL runs 64-bit on x64 and ARM64 under the .NET Framework runtime.
# These programs contain only managed code and OS P/Invoke/COM calls.
& $csc /nologo /target:winexe /platform:anycpu /optimize+ /debug- `
    "/out:$app\LanAudioBridge.exe" "/win32icon:$root\app\app.ico" `
    /r:System.dll /r:System.Core.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll `
    /r:System.Web.Extensions.dll "/r:$app\NAudio.dll" `
    "$root\app\LanAudioBridge.cs" "$root\app\DesktopTray.cs" "$root\app\MicReceiver.cs" "$root\ui\DeviceDiscovery.cs"
if ($LASTEXITCODE -ne 0) { throw 'AnyCPU app compile failed' }

& $csc /nologo /target:exe /platform:anycpu /optimize+ /debug- /unsafe `
    "/out:$sender\LanAudioSender.exe" /r:System.dll /r:System.Core.dll "/r:$runtimeFacade" `
    "/r:$sender\NAudio.dll" "/r:$sender\Concentus.dll" "$root\sender\LanAudioSender.cs"
if ($LASTEXITCODE -ne 0) { throw 'AnyCPU sender compile failed' }

& $csc /nologo /target:exe /platform:anycpu /optimize+ /debug- `
    "/out:$sender\LanAudioEndpoint.exe" /r:System.dll "/r:$runtimeFacade" `
    "/r:$sender\NAudio.dll" "$root\sender\LanAudioEndpoint.cs"
if ($LASTEXITCODE -ne 0) { throw 'AnyCPU endpoint helper compile failed' }

& $csc /nologo /target:exe /platform:anycpu /optimize+ /debug- `
    "/out:$sender\SetDefaultAudio.exe" /r:System.dll "/r:$runtimeFacade" `
    "/r:$sender\NAudio.dll" "$root\sender\SetDefaultAudio.cs"
if ($LASTEXITCODE -ne 0) { throw 'AnyCPU audio-default helper compile failed' }

Get-Item -LiteralPath "$app\LanAudioBridge.exe", "$sender\LanAudioSender.exe", `
    "$sender\LanAudioEndpoint.exe", "$sender\SetDefaultAudio.exe" | Select-Object FullName, Length
