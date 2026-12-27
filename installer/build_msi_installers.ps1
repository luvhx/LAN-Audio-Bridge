param()
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$wix = Join-Path $PSScriptRoot 'wix314'
$candle = Join-Path $wix 'candle.exe'
$light = Join-Path $wix 'light.exe'
$uiExtension = Join-Path $wix 'WixUIExtension.dll'
$source = Join-Path $root 'dist\LAN-Audio-Bridge-Web-v1.0.0'
$driverZip = Join-Path $source 'drivers\VBCABLE_Driver_Pack43.zip'
$driverScript = Join-Path $root 'installer\driver-launcher.ps1'
$projectDir = Join-Path $root 'installer\wix'
$obj = Join-Path $projectDir 'obj'
$mainMsi = Join-Path $root 'dist\LAN-Audio-Bridge-Setup-v1.0.0.msi'
$driverMsi = Join-Path $root 'dist\LAN-Audio-VBCable-Driver-v1.0.0.msi'

foreach ($required in @($candle, $light, $uiExtension, $driverZip, $driverScript)) {
    if (-not (Test-Path -LiteralPath $required)) { throw "MSI build input missing: $required" }
}
if (Test-Path -LiteralPath $obj) { Remove-Item -LiteralPath $obj -Recurse -Force }
New-Item -ItemType Directory -Force -Path $obj | Out-Null

# Main product: true native MSI lifecycle. Payload files get an explicit version
# so same-version rebuilds overwrite unversioned legacy-installed files.
& $candle -nologo -arch x64 "-dSourceDir=$source" `
    -out "$obj\Product.wixobj" "$projectDir\Product.wxs"
if ($LASTEXITCODE -ne 0) { throw 'candle failed for Product.wxs' }
& $light -nologo -cultures:zh-cn -sice:ICE61 -sice:ICE91 `
    -ext $uiExtension -out $mainMsi "$obj\Product.wixobj"
if ($LASTEXITCODE -ne 0) { throw 'light failed for main MSI' }

# Driver product: native MSI UI/lifecycle, but only launches the unmodified
# original VB-Cable vendor setup. It does not repackage driver binaries.
& $candle -nologo -arch x64 "-dSourceDir=$source" "-dDriverZip=$driverZip" `
    "-dDriverScript=$driverScript" -out "$obj\DriverLauncher.wixobj" "$projectDir\DriverLauncher.wxs"
if ($LASTEXITCODE -ne 0) { throw 'candle failed for DriverLauncher.wxs' }
& $light -nologo -cultures:zh-cn -sice:ICE61 -sice:ICE91 `
    -ext $uiExtension -out $driverMsi "$obj\DriverLauncher.wixobj"
if ($LASTEXITCODE -ne 0) { throw 'light failed for driver MSI' }

Remove-Item -LiteralPath "$root\dist\LAN-Audio-Bridge-Setup-v1.0.0.wixpdb" -ErrorAction SilentlyContinue
Remove-Item -LiteralPath "$root\dist\LAN-Audio-VBCable-Driver-v1.0.0.wixpdb" -ErrorAction SilentlyContinue

Get-Item -LiteralPath $mainMsi, $driverMsi | Select-Object FullName, Length
