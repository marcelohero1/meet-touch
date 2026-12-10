# Funcoes usadas pelo instalador e pelo removedor.

$taskName = 'MeetTouchBridge'
$target = Join-Path $env:ProgramFiles 'MeetTouchBridge'
$shortcut = Join-Path ([Environment]::GetFolderPath('CommonPrograms')) 'Meet Touch.lnk'

# Pede para a ponte sair sozinha, para ela devolver o touchpad e tirar o icone da bandeja.
# Se ela nao responder (ou for uma versao antiga, sem o evento), encerra o processo.
function Stop-Bridge {
    $signal = $null
    if ([Threading.EventWaitHandle]::TryOpenExisting('Global\MeetTouchBridgeQuit', [ref]$signal)) {
        $signal.Set() | Out-Null
        $signal.Dispose()
        $deadline = (Get-Date).AddSeconds(45)
        while ((Get-Process MeetTouchBridge -ErrorAction SilentlyContinue) -and (Get-Date) -lt $deadline) {
            Start-Sleep -Milliseconds 500
        }
    }
    Stop-ScheduledTask -TaskName $taskName -ErrorAction SilentlyContinue
    Get-Process MeetTouchBridge -ErrorAction SilentlyContinue | Stop-Process -Force
}
