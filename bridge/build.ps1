# Compila a ponte com o compilador do .NET Framework que acompanha o Windows.

$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$source = Join-Path $PSScriptRoot 'MeetTouchBridge.cs'
$output = Join-Path $PSScriptRoot 'MeetTouchBridge.exe'
$icon = Join-Path $PSScriptRoot 'MeetTouch.ico'

$arguments = @('/nologo', '/platform:x64', '/target:winexe', '/codepage:65001',
    '/r:System.ServiceProcess.dll', '/r:System.Web.Extensions.dll', '/r:System.Core.dll',
    '/r:System.Windows.Forms.dll', '/r:System.Drawing.dll',
    "/out:$output")
# O icone e gerado pela propria ponte com --export-icon=<arquivo>.
if (Test-Path $icon) {
    $arguments += "/win32icon:$icon"
}

& $csc @arguments $source

if ($LASTEXITCODE -ne 0) {
    throw 'A compilacao falhou.'
}
Write-Host "Compilado: $output"
