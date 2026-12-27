param([switch]$KeepTemporary)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$app = Join-Path $root 'android-app'
$build = Join-Path $app 'build'
$java = 'C:\Program Files\FileBot\jre\bin\java.exe'
$androidJar = Join-Path $root '.tools\android-java\platform\android-34-ext12\android.jar'
$r8 = Join-Path $root '.tools\android-java\r8.jar'
$opusJar = Join-Path $root '.tools\opus\concentus-java.jar'
$bt = Join-Path $root '.tools\android-bt\android-14'
$keyStore = Join-Path $root '.tools\android-signing\lan-audio-dev.jks'
if (-not (Test-Path $keyStore)) {
    New-Item -ItemType Directory -Force -Path (Split-Path -Parent $keyStore) | Out-Null
    & 'C:\Program Files (x86)\AudioRelay\runtime\bin\keytool.exe' -genkeypair -keystore $keyStore -storetype JKS -storepass 'lanaudio-local' -keypass 'lanaudio-local' -alias lanaudio -keyalg RSA -keysize 2048 -validity 10000 -dname 'CN=LAN Audio Bridge Receiver, O=Local Development, C=CN'
    if ($LASTEXITCODE -ne 0) { throw 'keytool failed' }
}
if (Test-Path $build) { Remove-Item -LiteralPath $build -Recurse -Force }
New-Item -ItemType Directory -Force -Path "$build\classes","$build\dex","$build\dist" | Out-Null
# Bundle the optional root ALSA helper as APK assets. It is extracted only
# when the user explicitly enables root compatibility mode.
$assets = Join-Path $app 'assets\helper'
if (Test-Path $assets) { Remove-Item -LiteralPath $assets -Recurse -Force }
New-Item -ItemType Directory -Force -Path "$assets\bin","$assets\lib" | Out-Null
$module = Join-Path $root 'phone-module\module'
Copy-Item "$module\bin\link3-receiver" "$assets\bin\" -Force
Copy-Item "$module\lib\ld-musl-aarch64.so.1","$module\lib\libasound.so.2" "$assets\lib\" -Force
New-Item -ItemType Directory -Force -Path "$assets\share" | Out-Null
& 'C:\Users\Ym\.dsh\dsh-runtimes\dsh-primary-runtime\dependencies\python\python.exe' (Join-Path $root '.tools\copy_helper_assets.py') "$module\share\alsa" "$assets\share\alsa"
if ($LASTEXITCODE -ne 0) { throw 'copying ALSA assets failed' }
$sha = [System.Security.Cryptography.SHA256]::Create()
function Get-Sha256Hex([string]$path) {
    return ([BitConverter]::ToString($sha.ComputeHash([IO.File]::ReadAllBytes($path)))).Replace('-','').ToLowerInvariant()
}
$helperVersion = 'v1 receiver=' + (Get-Sha256Hex "$assets\bin\link3-receiver") + ' loader=' + (Get-Sha256Hex "$assets\lib\ld-musl-aarch64.so.1") + ' asound=' + (Get-Sha256Hex "$assets\lib\libasound.so.2")
[IO.File]::WriteAllText("$assets\helper-version.txt", $helperVersion, [Text.Encoding]::ASCII)
$sources = Get-ChildItem "$app\src\com\lanaudio\receiver\*.java" | ForEach-Object { $_.FullName }
& $java '-Dfile.encoding=UTF-8' -m jdk.compiler/com.sun.tools.javac.Main -encoding UTF-8 -source 8 -target 8 -Xlint:-options -bootclasspath $androidJar -classpath "$androidJar;$opusJar" -d "$build\classes" @sources
if ($LASTEXITCODE -ne 0) { throw 'javac failed' }
$classes = Get-ChildItem "$build\classes\com\lanaudio\receiver\*.class" | ForEach-Object { $_.FullName }
& $java -cp $r8 com.android.tools.r8.D8 --release --min-api 26 --lib $androidJar --output "$build\dex" @classes $opusJar
if ($LASTEXITCODE -ne 0) { throw 'd8 failed' }
# aapt2 on Windows does not handle this workspace's non-ASCII path. Stage
# manifest/dex/android.jar in an ASCII-only temporary directory for packaging.
$stage = Join-Path $env:TEMP 'lanaudio-apk-sign'
if (Test-Path $stage) { Remove-Item -LiteralPath $stage -Recurse -Force }
New-Item -ItemType Directory -Force -Path $stage | Out-Null
Copy-Item "$app\AndroidManifest.xml" "$stage\AndroidManifest.xml" -Force
Copy-Item $androidJar "$stage\android.jar" -Force
Copy-Item "$build\dex\classes.dex" "$stage\classes.dex" -Force
Copy-Item $assets "$stage\assets" -Recurse -Force
Copy-Item "$app\res" "$stage\res" -Recurse -Force
& "$bt\aapt2.exe" compile --dir "$stage\res" -o "$stage\compiled-res.zip"
if ($LASTEXITCODE -ne 0) { throw 'aapt2 compile failed' }
& "$bt\aapt2.exe" link -o "$stage\base.apk" --manifest "$stage\AndroidManifest.xml" -I "$stage\android.jar" -A "$stage\assets" -R "$stage\compiled-res.zip" --min-sdk-version 26 --target-sdk-version 34
if ($LASTEXITCODE -ne 0) { throw 'aapt2 link failed' }
& 'C:\Users\Ym\.dsh\dsh-runtimes\dsh-primary-runtime\dependencies\python\python.exe' -c "import zipfile,sys; a=zipfile.ZipFile(sys.argv[1],'a',compression=zipfile.ZIP_DEFLATED); a.write(sys.argv[2],'classes.dex'); a.close()" "$stage\base.apk" "$stage\classes.dex"
if ($LASTEXITCODE -ne 0) { throw 'adding classes.dex failed' }
& "$bt\zipalign.exe" -f 4 "$stage\base.apk" "$stage\aligned.apk"
if ($LASTEXITCODE -ne 0) { throw 'zipalign failed' }
$out = Join-Path $root 'dist\LAN-Audio-Receiver-APK-v1.0.0.apk'
& $java -jar "$bt\lib\apksigner.jar" sign --ks $keyStore --ks-type JKS --ks-pass 'pass:lanaudio-local' --key-pass 'pass:lanaudio-local' --ks-key-alias lanaudio --out "$stage\signed.apk" "$stage\aligned.apk"
if ($LASTEXITCODE -ne 0) { throw 'apksigner failed' }
Copy-Item "$stage\signed.apk" $out -Force
& $java -jar "$bt\lib\apksigner.jar" verify --verbose --print-certs "$stage\signed.apk" | Select-Object -First 12
Get-Item $out | Select-Object FullName,Length
