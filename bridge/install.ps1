#Requires -RunAsAdministrator
# Instala a ponte em uma pasta protegida e a inicia automaticamente no logon, com icone na bandeja.
# Ela roda com privilegio elevado, entao o executavel nao deve ficar em pasta gravavel.
# Tambem copia a extensao para essa pasta, para o Chrome carregar dela.
param(
    # O ID padrao vem da chave em extension/manifest.json e nao muda com a pasta da extensao.
    # Informe outro ID so se a extensao foi carregada de uma copia sem essa chave.
    [ValidatePattern('^[a-p]{32}$')]
    [string]$ExtensionId = 'idfmmjpjaplbmjljdpehapnnlhiiphpd'
)

. (Join-Path $PSScriptRoot 'common.ps1')

$exe = Join-Path $target 'MeetTouchBridge.exe'
$extensionSource = Join-Path (Split-Path $PSScriptRoot) 'extension'
$extensionTarget = Join-Path $target 'extension'
$user = (Get-CimInstance Win32_ComputerSystem).UserName

if (-not $user) {
    throw 'Nenhum usuario conectado foi encontrado.'
}
if (-not (Test-Path (Join-Path $extensionSource 'manifest.json'))) {
    throw "Pasta da extensao nao encontrada: $extensionSource"
}

Stop-Bridge
Start-Sleep -Seconds 1

New-Item -ItemType Directory -Force -Path $target | Out-Null
Copy-Item (Join-Path $PSScriptRoot 'MeetTouchBridge.exe') $exe -Force
if (Test-Path $extensionTarget) {
    Remove-Item -LiteralPath $extensionTarget -Recurse -Force
}
Copy-Item $extensionSource $extensionTarget -Recurse -Force
# Arquivos vindos de um ZIP baixado ficam marcados como da internet.
Get-ChildItem $target -Recurse -File | Unblock-File

$action = New-ScheduledTaskAction -Execute $exe -Argument "--extension-id=$ExtensionId"
$trigger = New-ScheduledTaskTrigger -AtLogOn -User $user
$principal = New-ScheduledTaskPrincipal -UserId $user -LogonType Interactive -RunLevel Highest
$settings = New-ScheduledTaskSettingsSet -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries `
    -ExecutionTimeLimit ([TimeSpan]::Zero) -RestartCount 3 -RestartInterval (New-TimeSpan -Minutes 1)

Register-ScheduledTask -TaskName $taskName -Action $action -Trigger $trigger `
    -Principal $principal -Settings $settings -Force | Out-Null

# Atalho no Menu Iniciar para abrir a ponte de novo depois de usar "Sair" no icone.
# Ele inicia a tarefa, que ja roda elevada, entao nao pede confirmacao do UAC.
$shell = New-Object -ComObject WScript.Shell
$link = $shell.CreateShortcut($shortcut)
$link.TargetPath = Join-Path $env:WINDIR 'System32\schtasks.exe'
$link.Arguments = "/run /tn $taskName"
$link.IconLocation = "$exe,0"
$link.WindowStyle = 7
$link.Description = 'Liga os icones do touchpad de colaboracao da Dell no Google Meet'
$link.Save()

Start-ScheduledTask -TaskName $taskName
Start-Sleep -Seconds 3

# O Windows 11 esconde icones novos na seta da bandeja. Deixa este visivel, a menos que o
# usuario ja tenha escolhido esconder. Vale quando o instalador roda na conta do proprio usuario.
Get-ChildItem 'HKCU:\Control Panel\NotifyIconSettings' -ErrorAction SilentlyContinue | ForEach-Object {
    $entry = Get-ItemProperty $_.PSPath
    if ($entry.ExecutablePath -like '*\MeetTouchBridge\MeetTouchBridge.exe' -and $null -eq $entry.IsPromoted) {
        Set-ItemProperty $_.PSPath -Name IsPromoted -Value 1 -Type DWord
    }
}

$process = Get-Process MeetTouchBridge -ErrorAction SilentlyContinue
if ($process) {
    Write-Host "Ponte instalada e em execucao na bandeja para $user."
} else {
    Write-Host 'A tarefa foi criada, mas a ponte nao iniciou.'
}

Set-Clipboard -Value $extensionTarget -ErrorAction SilentlyContinue
Write-Host ''
Write-Host 'Falta carregar a extensao no Chrome (so na primeira instalacao):'
Write-Host '  1. Abra chrome://extensions no perfil em que voce usa o Meet.'
Write-Host '  2. Ative o Modo do desenvolvedor.'
Write-Host '  3. Clique em Carregar sem compactacao e escolha a pasta:'
Write-Host "     $extensionTarget"
Write-Host '     (o caminho ja foi copiado, e so colar com Ctrl+V)'
Write-Host "  4. Confira se o ID mostrado e $ExtensionId."
Write-Host '  5. Abra chrome://extensions/shortcuts e deixe os atalhos como Global.'
Write-Host 'Em uma atualizacao, basta clicar em recarregar na extensao e apertar F5 na aba do Meet.'
