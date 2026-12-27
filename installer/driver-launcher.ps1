param([switch]$Auto, [switch]$CheckOnly)

$ErrorActionPreference = 'Stop'
$title = 'VB-Cable 驱动安装 - LAN Audio Bridge'

function Test-VBCableInstalled {
    try {
        $render = 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\MMDevices\Audio\Render'
        if (-not (Test-Path -LiteralPath $render)) { return $false }
        foreach ($device in Get-ChildItem -LiteralPath $render -ErrorAction SilentlyContinue) {
            $properties = Join-Path $device.PSPath 'Properties'
            $props = Get-ItemProperty -LiteralPath $properties -ErrorAction SilentlyContinue
            if ($null -eq $props) { continue }
            $name = $props.'{a45c254e-df1c-4efd-8020-67d146a850e0},2'
            if ($name -and ($name.IndexOf('CABLE Input', [StringComparison]::OrdinalIgnoreCase) -ge 0 -or
                            $name.IndexOf('VB-Audio Virtual Cable', [StringComparison]::OrdinalIgnoreCase) -ge 0)) {
                return $true
            }
        }
    } catch { }
    return $false
}

function Show-Note([string]$text, [int]$icon, [int]$seconds = 0) {
    if ($Auto) { return }
    $shell = New-Object -ComObject WScript.Shell
    [void]$shell.Popup($text, $seconds, $title, $icon)
}

$installed = Test-VBCableInstalled
if ($CheckOnly) {
    Write-Output "VBCableInstalled=$installed"
    exit 0
}

if ($installed) {
    Show-Note "已检测到 VB-Audio Virtual Cable，无需重复安装。`r`n`r`nWindows 播放：CABLE Input`r`nWindows 录音：CABLE Output" 64 8
    exit 0
}

$zipPath = Join-Path $PSScriptRoot 'drivers\VBCABLE_Driver_Pack43.zip'
$expectedHash = '66FD0A4D9F4896FF41632B7E3D53892C085C4561F53E8AE8D0F0BC10EEDD1CDD'

try {
    if (-not (Test-Path -LiteralPath $zipPath -PathType Leaf)) {
        throw "未找到随附的 VB-Cable 原版安装包：$zipPath"
    }
    $actualHash = (Get-FileHash -LiteralPath $zipPath -Algorithm SHA256).Hash
    if ($actualHash -ne $expectedHash) {
        throw "VB-Cable 原版安装包校验失败，文件可能已损坏或被修改。"
    }

    $work = Join-Path $env:TEMP 'LAN Audio Bridge\VBCable'
    if (Test-Path -LiteralPath $work) { Remove-Item -LiteralPath $work -Recurse -Force }
    New-Item -ItemType Directory -Force -Path $work | Out-Null
    Expand-Archive -LiteralPath $zipPath -DestinationPath $work -Force
    $setupName = if ([Environment]::Is64BitOperatingSystem) { 'VBCABLE_Setup_x64.exe' } else { 'VBCABLE_Setup.exe' }
    $setup = Join-Path $work $setupName
    if (-not (Test-Path -LiteralPath $setup -PathType Leaf)) {
        throw "原版安装包中缺少 $setupName。"
    }
    Start-Process -FilePath $setup -WorkingDirectory $work -Verb RunAs
} catch [System.ComponentModel.Win32Exception] {
    if ($_.Exception.NativeErrorCode -ne 1223) {
        Show-Note ("无法启动 VB-Cable 原版安装程序：`r`n" + $_.Exception.Message) 16
        exit 1
    }
} catch {
    Show-Note ("无法准备 VB-Cable 原版安装程序：`r`n" + $_.Exception.Message) 16
    exit 1
}
exit 0
