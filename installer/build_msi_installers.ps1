param()
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$wix = Join-Path $PSScriptRoot 'wix314'
$candle = Join-Path $wix 'candle.exe'
$light = Join-Path $wix 'light.exe'
$uiExtension = Join-Path $wix 'WixUIExtension.dll'
$driverScript = Join-Path $root 'installer\driver-launcher.ps1'
$projectDir = Join-Path $root 'installer\wix'
$obj = Join-Path $projectDir 'obj'
$variants = @(
    @{
        Arch = 'x64'; Platform = 'x64'; Suffix = 'x64'
        MainProduct = 'LAN Audio Bridge (x64)'
        MainUpgrade = '{95C0F811-5A6A-5560-BAD2-E28FA763D13B}'
        DriverProduct = 'LAN Audio Bridge - VB-Cable Driver Launcher (x64)'
        DriverUpgrade = '{1DE5D890-72CC-5D2F-AC6C-4E9C935D78F1}'
    },
    @{
        Arch = 'arm64'; Platform = 'arm64'; Suffix = 'arm64'
        MainProduct = 'LAN Audio Bridge (ARM64)'
        MainUpgrade = '{FEA32EDA-3866-5D9D-B7C7-6F1EC1FC501C}'
        DriverProduct = 'LAN Audio Bridge - VB-Cable Driver Launcher (ARM64)'
        DriverUpgrade = '{F5199C1E-1422-5FDC-B9DB-BCCC3E46BCFA}'
    }
)

foreach ($required in @($candle, $light, $uiExtension, $driverScript)) {
    if (-not (Test-Path -LiteralPath $required)) { throw "MSI build input missing: $required" }
}
if (Test-Path -LiteralPath $obj) { Remove-Item -LiteralPath $obj -Recurse -Force }
New-Item -ItemType Directory -Force -Path $obj | Out-Null

foreach ($v in $variants) {
    $source = Join-Path $root "dist\LAN-Audio-Bridge-Web-v1.0.0-$($v.Suffix)"
    $driverZip = Join-Path $source 'drivers\VBCABLE_Driver_Pack46.zip'
    $mainMsi = Join-Path $root "dist\LAN-Audio-Bridge-Setup-v1.0.0-$($v.Suffix).msi"
    $driverMsi = Join-Path $root "dist\LAN-Audio-VBCable-Driver-v1.0.0-$($v.Suffix).msi"
    foreach ($required in @($source, $driverZip)) {
        if (-not (Test-Path -LiteralPath $required)) { throw "MSI build input missing: $required" }
    }

    # Main product: true native MSI lifecycle. Payload files get an explicit version
    # so same-version rebuilds overwrite unversioned legacy-installed files.
    & $candle -nologo "-arch" $v.Arch "-dSourceDir=$source" "-dProductName=$($v.MainProduct)" `
        "-dUpgradeCode=$($v.MainUpgrade)" "-dPlatform=$($v.Platform)" `
        -out "$obj\Product-$($v.Suffix).wixobj" "$projectDir\Product.wxs"
    if ($LASTEXITCODE -ne 0) { throw "candle failed for Product.wxs ($($v.Arch))" }
    & $light -nologo -cultures:zh-cn -sice:ICE61 -sice:ICE91 `
        -ext $uiExtension -out $mainMsi "$obj\Product-$($v.Suffix).wixobj"
    if ($LASTEXITCODE -ne 0) { throw "light failed for main MSI ($($v.Arch))" }

    # Driver product: native MSI UI/lifecycle, but only launches the unmodified
    # original VB-Cable vendor setup. It does not repackage driver binaries.
    & $candle -nologo "-arch" $v.Arch "-dSourceDir=$source" "-dDriverZip=$driverZip" `
        "-dDriverScript=$driverScript" "-dProductName=$($v.DriverProduct)" `
        "-dUpgradeCode=$($v.DriverUpgrade)" "-dPlatform=$($v.Platform)" `
        -out "$obj\DriverLauncher-$($v.Suffix).wixobj" "$projectDir\DriverLauncher.wxs"
    if ($LASTEXITCODE -ne 0) { throw "candle failed for DriverLauncher.wxs ($($v.Arch))" }
    & $light -nologo -cultures:zh-cn -sice:ICE61 -sice:ICE91 `
        -ext $uiExtension -out $driverMsi "$obj\DriverLauncher-$($v.Suffix).wixobj"
    if ($LASTEXITCODE -ne 0) { throw "light failed for driver MSI ($($v.Arch))" }
}

Get-ChildItem -LiteralPath (Join-Path $root 'dist') -Filter '*.wixpdb' -ErrorAction SilentlyContinue |
    Remove-Item -Force
Get-ChildItem -LiteralPath (Join-Path $root 'dist') -Filter '*-v1.0.0-*.msi' |
    Sort-Object Name | Select-Object FullName, Length
