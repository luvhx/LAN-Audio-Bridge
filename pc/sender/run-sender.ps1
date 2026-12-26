$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$settingsPath = Join-Path $root 'config\lan-audio.ini'
$sender = Join-Path $PSScriptRoot 'LanAudioSender.exe'
$logDir = Join-Path $root 'logs'
$logFile = Join-Path $logDir 'windows-sender.log'
$supervisorLog = Join-Path $logDir 'windows-sender-supervisor.log'
$pidFile = Join-Path $logDir 'sender-supervisor.pid'

# The UI writes this INI. Keep the same defaults here so the sender also works
# if started directly before the UI has ever been opened.
$config = @{}
if (Test-Path -LiteralPath $settingsPath) {
    foreach ($line in Get-Content -LiteralPath $settingsPath -Encoding UTF8) {
        if ($line -match '^\s*[#;]' -or $line -notmatch '=') { continue }
        $key, $value = $line -split '=', 2
        $config[$key.Trim()] = $value.Trim()
    }
}
$destination = if ($config.ContainsKey('destination')) { $config['destination'] } else { '192.168.137.2' }
$port = 4010
[void][int]::TryParse([string]$config['port'], [ref]$port)
$bufferMs = 20
[void][int]::TryParse([string]$config['capture_buffer_ms'], [ref]$bufferMs)
$captureDevice = if ($config.ContainsKey('capture_device') -and $config['capture_device']) { $config['capture_device'] } else { 'CABLE Input' }
$wireFormat = if ($config.ContainsKey('wire_format') -and $config['wire_format']) { $config['wire_format'] } else { 'float32' }
if ($wireFormat -notin @('float16','float32','float64','s32','pcm8','pcm32','pcm24','pcm16','opus')) { $wireFormat = 'float32' }
$transportSampleRate = 0  # 0 = follow the selected endpoint's current WASAPI mix rate (non-Opus)
$opusBitrateKbps = 128
[void][int]::TryParse([string]$config['opus_bitrate_kbps'], [ref]$opusBitrateKbps)
if ($opusBitrateKbps -lt 16 -or $opusBitrateKbps -gt 256) { $opusBitrateKbps = 128 }
$opusComplexity = 6
[void][int]::TryParse([string]$config['opus_complexity'], [ref]$opusComplexity)
if ($opusComplexity -lt 0 -or $opusComplexity -gt 10) { $opusComplexity = 6 }
$opusVbr = if ([string]$config['opus_vbr'] -eq '1') { '1' } else { '0' }
$opusFec = if ([string]$config['opus_fec'] -eq '0') { '0' } else { '1' }
$opusLoss = 10
[void][int]::TryParse([string]$config['opus_loss_percent'], [ref]$opusLoss)
if ($opusLoss -lt 0 -or $opusLoss -gt 100) { $opusLoss = 10 }
$opusApplication = [string]$config['opus_application']; if ($opusApplication -notin @('audio','voip','lowdelay')) { $opusApplication = 'audio' }
$opusSignal = [string]$config['opus_signal']; if ($opusSignal -notin @('auto','voice','music')) { $opusSignal = 'auto' }
$opusBandwidth = [string]$config['opus_bandwidth']; if ($opusBandwidth -notin @('auto','narrowband','mediumband','wideband','superwideband','fullband')) { $opusBandwidth = 'fullband' }
$opusDtx = if ([string]$config['opus_dtx'] -eq '1') { '1' } else { '0' }
$opusCvbr = if ([string]$config['opus_constrained_vbr'] -eq '1') { '1' } else { '0' }
$rawGainTenths = 0
[void][int]::TryParse([string]$config['raw_gain_tenths'], [ref]$rawGainTenths)
if ($rawGainTenths -lt -240 -or $rawGainTenths -gt 240) { $rawGainTenths = 0 }
$pcm16Dither = if ([string]$config['pcm16_dither'] -eq '1') { '1' } else { '0' }
$float32Clipping = [string]$config['float32_clipping']; if ($float32Clipping -notin @('hard','soft','none')) { $float32Clipping = 'hard' }
$rawGainText = [string]::Format([Globalization.CultureInfo]::InvariantCulture, '{0:0.0}', $rawGainTenths / 10.0)
$rawArgs = @('--raw-gain-db', $rawGainText, '--pcm16-dither', $pcm16Dither, '--float-clipping', $float32Clipping, '--sample-rate', [string]$transportSampleRate)
if ($port -lt 1 -or $port -gt 65535) { $port = 4010 }
if ($bufferMs -lt 5 -or $bufferMs -gt 200) { $bufferMs = 20 }

New-Item -ItemType Directory -Force -Path $logDir | Out-Null
if (-not (Test-Path -LiteralPath $settingsPath)) {
    $configDir = Split-Path -Parent $settingsPath
    if (-not (Test-Path -LiteralPath $configDir)) { New-Item -ItemType Directory -Force -Path $configDir | Out-Null }
    @(
        '# Link3 Audio Bridge controller settings'
        "destination=$destination"
        "port=$port"
        "capture_device=$captureDevice"
        "capture_buffer_ms=$bufferMs"
        'receiver_latency_ms=500'
        'adb_endpoint=192.168.137.2:4011'
        'autostart=0'
        "wire_format=$wireFormat"
    ) | Set-Content -LiteralPath $settingsPath -Encoding UTF8
}

# Startup shortcut and a manual launch can race; keep one capture process.
$existing = Get-Process -Name 'Link3ScreamSender' -ErrorAction SilentlyContinue
if ($existing) { exit 0 }

function Write-SupervisorLog([string]$text) {
    Add-Content -LiteralPath $supervisorLog -Value ("{0} {1}" -f (Get-Date -Format 'yyyy-MM-dd HH:mm:ss.fff'), $text)
}

function Set-ConfigValue([string]$key, [string]$value) {
    $lines = @(Get-Content -LiteralPath $settingsPath -Encoding UTF8)
    $changed = $false
    for ($i = 0; $i -lt $lines.Count; $i++) {
        if ($lines[$i] -match ('^\s*' + [regex]::Escape($key) + '\s*=')) {
            $lines[$i] = "$key=$value"
            $changed = $true
            break
        }
    }
    if (-not $changed) { $lines += "$key=$value" }
    Set-Content -LiteralPath $settingsPath -Value $lines -Encoding UTF8
}

# Discover the phone module on the local network before starting the sender.
# The scanner uses UDP broadcast (no router/hotspot control), with a local LAN
# ARP/HTTP fallback. It updates destination/control endpoint in the config.
$scanner = Join-Path $root 'ui\Link3DeviceScanner.exe'
$adbPath = Join-Path $root '.tools\platform-tools\adb.exe'
if (Test-Path -LiteralPath $scanner) {
    $savedEndpoint = if ($config.ContainsKey('adb_endpoint')) { $config['adb_endpoint'] } else { '' }
    $savedAdbPort = 41867
    if ($savedEndpoint -match ':(\d+)$') { [void][int]::TryParse($Matches[1], [ref]$savedAdbPort) }
    $deadline = (Get-Date).AddSeconds(15)
    $foundIp = ''
    $foundEndpoint = ''
    do {
        try {
            $scanLines = @(& $scanner --fast --adb $adbPath --saved-endpoint $savedEndpoint --saved-port $savedAdbPort 2>&1)
            foreach ($scanLine in $scanLines) {
                if ("$scanLine" -match '^PHONE_IP=(.+)$') { $foundIp = $Matches[1].Trim() }
                if ("$scanLine" -match '^ADB_ENDPOINT=(.+)$') { $foundEndpoint = $Matches[1].Trim() }
            }
            if ($foundIp) { break }
        }
        catch { Write-SupervisorLog "fast discovery error: $_" }
        Start-Sleep -Milliseconds 1000
    } while ((Get-Date) -lt $deadline)
    if ($foundIp) {
        Write-SupervisorLog "fast discovery: phone IP is $foundIp, control endpoint $foundEndpoint"
        if ($destination -ne $foundIp) {
            Set-ConfigValue 'destination' $foundIp
            $destination = $foundIp
        }
        if ($foundEndpoint -and $savedEndpoint -ne $foundEndpoint) {
            Set-ConfigValue 'adb_endpoint' $foundEndpoint
        }
    } else {
        Write-SupervisorLog 'LAN discovery: no phone module found within 15s; keeping configured destination.'
    }
}

Set-Content -LiteralPath $pidFile -Value $PID -Encoding Ascii
try {
    while ($true) {
        $started = Get-Date -Format 'yyyy-MM-dd HH:mm:ss.fff'
        Add-Content -LiteralPath $supervisorLog -Value "$started starting LanAudioSender (destination ${destination}:${port}, capture='${captureDevice}', buffer=${bufferMs}ms)"
        try {
$reliableArgs = if ($wireFormat -in @('float16','float32','float64','pcm8','pcm32','pcm24','pcm16','opus')) { @('--tcp-port', [string]($port + 3)) } else { @() }
$codecArgs = if ($wireFormat -eq 'opus') { @('--opus-bitrate', [string]$opusBitrateKbps, '--opus-complexity', [string]$opusComplexity, '--opus-vbr', $opusVbr, '--opus-fec', $opusFec, '--opus-loss-percent', [string]$opusLoss, '--opus-application', $opusApplication, '--opus-signal', $opusSignal, '--opus-bandwidth', $opusBandwidth, '--opus-dtx', $opusDtx, '--opus-constrained-vbr', $opusCvbr) } else { @() }
            & $sender --dest $destination --port $port --buffer-ms $bufferMs --device $captureDevice --pcm-format $wireFormat --log $logFile @reliableArgs @codecArgs @rawArgs
            $code = $LASTEXITCODE
            Add-Content -LiteralPath $supervisorLog -Value "$(Get-Date -Format 'yyyy-MM-dd HH:mm:ss.fff') exited code=$code; restarting in 2s"
        }
        catch {
            Add-Content -LiteralPath $supervisorLog -Value "$(Get-Date -Format 'yyyy-MM-dd HH:mm:ss.fff') launcher error: $_"
        }
        Start-Sleep -Seconds 2
    }
}
finally {
    if (Test-Path -LiteralPath $pidFile) {
        $written = Get-Content -LiteralPath $pidFile -ErrorAction SilentlyContinue
        if ("$written" -eq "$PID") { Remove-Item -LiteralPath $pidFile -Force -ErrorAction SilentlyContinue }
    }
}
