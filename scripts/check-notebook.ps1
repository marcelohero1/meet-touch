# Confere se este notebook tem o que a ponte precisa. Apenas consulta, nao altera nada.
# Requer PowerShell de 64 bits, porque carrega a DLL da Dell para perguntar pelo touchpad.

$agent = 'C:\Program Files\Dell\DellOptimizer\Plugins\Bootstrap\CollaborationTouchpadPlugin.CTPAgent.dll'
$requiredExports = 'Init', 'UnInit', 'EnableFeature', 'EnableSingleButton', 'Activate', 'UpdateCTPState',
    'SetButtonVisible', 'SetButtonLight', 'SetCTPBrightness', 'GetCTPBrightness',
    'SetCTPButtonPressCallback', 'SetCTPStatusChangeCallback', 'IsCTPPresent'
$failures = 0

function Report($name, $ok, $detail) {
    $status = if ($ok) { 'OK    ' } else { 'FALHOU' }
    Write-Host "[$status] $name $detail"
    if (-not $ok) { $script:failures += 1 }
}

$model = (Get-CimInstance Win32_ComputerSystem).Model
Write-Host "Modelo: $model (projeto validado no Dell Pro 14 Premium PA14250)"

$uninstallKeys = 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\*',
    'HKLM:\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\*'
$optimizer = Get-ItemProperty $uninstallKeys -ErrorAction SilentlyContinue |
    Where-Object { $_.DisplayName -eq 'Dell Optimizer' } | Select-Object -First 1
Report 'Dell Optimizer' ([bool]$optimizer) "versao $($optimizer.DisplayVersion) (validado nas versoes 6.3.3.0 e 6.3.7.0)"

$service = Get-Service DellTechHub -ErrorAction SilentlyContinue
Report 'Servico DellTechHub' ([bool]$service) "$($service.Status)"

$agentExists = Test-Path $agent
Report 'DLL do touchpad' $agentExists ''

$chrome = Join-Path $env:ProgramFiles 'Google\Chrome\Application\chrome.exe'
Report 'Google Chrome' (Test-Path $chrome) ''

$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
Report '.NET Framework 4' (Test-Path $csc) ''

Report 'PowerShell 64 bits' ([Environment]::Is64BitProcess) ''

if ($agentExists -and [Environment]::Is64BitProcess) {
    Report 'Assinatura da DLL' ((Get-AuthenticodeSignature $agent).Status -eq 'Valid') ''

    Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
public static class CtpCheck {
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    public static extern IntPtr LoadLibraryEx(string path, IntPtr file, uint flags);
    [DllImport("kernel32.dll", CharSet = CharSet.Ansi)]
    public static extern IntPtr GetProcAddress(IntPtr module, string name);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    delegate bool BoolQuery();
    public static bool Query(IntPtr address) {
        return ((BoolQuery)Marshal.GetDelegateForFunctionPointer(address, typeof(BoolQuery)))();
    }
}
'@
    $module = [CtpCheck]::LoadLibraryEx($agent, [IntPtr]::Zero, 8)
    if ($module -eq [IntPtr]::Zero) {
        Report 'Carregar a DLL' $false ''
    } else {
        $missing = @($requiredExports | Where-Object { [CtpCheck]::GetProcAddress($module, $_) -eq [IntPtr]::Zero })
        Report 'Funcoes da DLL' ($missing.Count -eq 0) ($missing -join ', ')
        if ($missing -notcontains 'IsCTPPresent') {
            $present = [CtpCheck]::Query([CtpCheck]::GetProcAddress($module, 'IsCTPPresent'))
            Report 'Touchpad de colaboracao' $present ''
        }
    }
}

if ($failures -eq 0) {
    Write-Host 'Notebook compativel.'
} else {
    Write-Host "Foram encontradas $failures pendencias."
}
