#Requires -RunAsAdministrator
# Identifica o processo que usa a DLL do touchpad. Se for da Dell, para esse
# processo e o servico, roda o teste de um icone e religa tudo no final.

$service = 'DellTechHub'
$agent = 'CollaborationTouchpadPlugin.CTPAgent.dll'
$log = Join-Path $PSScriptRoot 'light-test-result.txt'
$test = Join-Path $PSScriptRoot 'ctp-light-test.exe'

function Write-Result($message) {
    $message | Tee-Object -FilePath $log -Append
}

function Get-AgentHolders {
    tasklist /m $agent /fo csv /nh |
        Where-Object { $_ -like '"*' } |
        ConvertFrom-Csv -Header Name, ProcessId, Modules
}

Set-Content -Path $log -Value "Teste em $(Get-Date)" -Encoding UTF8

$holders = @(Get-AgentHolders)
Write-Result "Processos com a DLL: $(($holders | ForEach-Object { "$($_.Name) ($($_.ProcessId))" }) -join ', ')"

if ($holders.Count -eq 0) {
    Write-Result 'Nenhum processo usa a DLL. Nada foi parado.'
    return
}

$others = @($holders | Where-Object { $_.Name -notlike 'Dell*' })
if ($others.Count -gt 0) {
    Write-Result 'Ha processo que nao e da Dell usando a DLL. Nada foi parado.'
    return
}

try {
    Write-Host "Parando $service..."
    Stop-Service -Name $service -Force -ErrorAction Stop
    foreach ($holder in $holders) {
        Stop-Process -Id ([int]$holder.ProcessId) -Force -ErrorAction Stop
    }
    Start-Sleep -Seconds 3

    Write-Result "Processos com a DLL depois de parar: $(@(Get-AgentHolders).Count)"
    & $test | ForEach-Object { Write-Result $_ }
    Write-Result "Codigo de saida do teste: $LASTEXITCODE"
}
catch {
    Write-Result "Erro: $($_.Exception.Message)"
}
finally {
    Write-Host "Religando $service..."
    Restart-Service -Name $service -Force
    Start-Sleep -Seconds 10
    Write-Result "Servico depois do teste: $((Get-Service $service).Status)"
    Write-Result "Processos com a DLL depois de religar: $(@(Get-AgentHolders).Count)"
}
