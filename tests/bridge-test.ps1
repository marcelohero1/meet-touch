# Testa a ponte em modo simulado: origem, reuniao, luzes, toque, fim e watchdog.
param([string]$Exe)

$origin = 'chrome-extension://iobggbmjielhamfjeinlclpdieekgpfd'
$uri = [Uri]'ws://127.0.0.1:51889/'
$outFile = Join-Path $env:TEMP 'bridge-sim.out'
$proc = Start-Process -FilePath $Exe -ArgumentList '--simulate','--extension-id=iobggbmjielhamfjeinlclpdieekgpfd' -PassThru -WindowStyle Hidden -RedirectStandardOutput $outFile
Start-Sleep -Seconds 2

function Open-Socket($originValue) {
    $ws = New-Object System.Net.WebSockets.ClientWebSocket
    if ($originValue) { $ws.Options.SetRequestHeader('Origin', $originValue) }
    $ws.ConnectAsync($uri, [Threading.CancellationToken]::None).Wait(5000) | Out-Null
    return $ws
}

function Send-Text($ws, $text) {
    $bytes = [Text.Encoding]::UTF8.GetBytes($text)
    $segment = New-Object 'ArraySegment[byte]' (,$bytes)
    $ws.SendAsync($segment, 'Text', $true, [Threading.CancellationToken]::None).Wait(5000) | Out-Null
}

function Receive-Text($ws, $timeoutMs) {
    $buffer = New-Object byte[] 1024
    $segment = New-Object 'ArraySegment[byte]' (,$buffer)
    $task = $ws.ReceiveAsync($segment, [Threading.CancellationToken]::None)
    if (-not $task.Wait($timeoutMs)) { return '(timeout)' }
    return [Text.Encoding]::UTF8.GetString($buffer, 0, $task.Result.Count)
}

try {
    try { $bad = Open-Socket 'https://evil.example'; "origem errada: $($bad.State)" } catch { 'origem errada: recusada' }
    try { $none = Open-Socket $null; "sem origem: $($none.State)" } catch { 'sem origem: recusada' }

    $ws = Open-Socket $origin
    "origem certa: $($ws.State)"
    Send-Text $ws '{"type":"state","inCall":false,"mic":null,"camera":null}'
    Start-Sleep -Milliseconds 300
    Send-Text $ws '{"type":"state","inCall":true,"mic":true,"camera":false}'
    "press recebido: $(Receive-Text $ws 3000)"
    Send-Text $ws '{"type":"state","inCall":true,"mic":false,"camera":false}'
    Send-Text $ws 'nao e json'
    Send-Text $ws '{"type":"state","inCall":true,"mic":false,"camera":false}'
    Start-Sleep -Milliseconds 300
    Send-Text $ws '{"type":"state","inCall":false,"mic":null,"camera":null}'
    Start-Sleep -Milliseconds 500

    # Segunda reuniao seguida de silencio: o watchdog deve devolver o touchpad.
    Send-Text $ws '{"type":"state","inCall":true,"mic":true,"camera":true}'
    "press 2: $(Receive-Text $ws 3000)"
    Start-Sleep -Seconds 43
}
finally {
    Stop-Process -Id $proc.Id -Force -ErrorAction SilentlyContinue
}
'--- log ---'
Get-Content $outFile | ForEach-Object { $_ -replace '^\S+ \S+ ', '' }
Remove-Item $outFile -ErrorAction SilentlyContinue

