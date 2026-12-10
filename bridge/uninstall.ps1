#Requires -RunAsAdministrator
# Remove a ponte e garante que o servico da Dell volte a funcionar.

. (Join-Path $PSScriptRoot 'common.ps1')

Stop-Bridge
Unregister-ScheduledTask -TaskName $taskName -Confirm:$false -ErrorAction SilentlyContinue
Start-Sleep -Seconds 2

if (Test-Path $target) {
    Remove-Item -LiteralPath $target -Recurse -Force
}
if (Test-Path $shortcut) {
    Remove-Item -LiteralPath $shortcut -Force
}

Start-Service -Name DellTechHub
Write-Host "Ponte removida. Servico da Dell: $((Get-Service DellTechHub).Status)"
