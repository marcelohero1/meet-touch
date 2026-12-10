# Compila a ponte e gera dist\MeetTouch-<versao>.zip para instalar em outro notebook.
# A versao vem de extension\manifest.json.

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$manifest = Get-Content (Join-Path $root 'extension\manifest.json') -Raw -Encoding UTF8 | ConvertFrom-Json
$version = $manifest.version
$name = "MeetTouch-$version"
$dist = Join-Path $root 'dist'
$stage = Join-Path $dist $name
$zip = Join-Path $dist "$name.zip"

& (Join-Path $root 'bridge\build.ps1')

$exe = Join-Path $root 'bridge\MeetTouchBridge.exe'
$exeVersion = (Get-Item $exe).VersionInfo.FileVersion
if (-not $exeVersion.StartsWith($version)) {
    throw "Versao do executavel ($exeVersion) diferente da extensao ($version). Ajuste MeetTouchBridge.cs."
}
if (-not $manifest.key) {
    throw 'O manifest.json precisa do campo key, que fixa o ID da extensao.'
}

if (Test-Path $stage) { Remove-Item -LiteralPath $stage -Recurse -Force }
if (Test-Path $zip) { Remove-Item -LiteralPath $zip -Force }
New-Item -ItemType Directory -Force -Path "$stage\bridge", "$stage\scripts" | Out-Null

Copy-Item (Join-Path $root 'extension') "$stage\extension" -Recurse
Copy-Item $exe, (Join-Path $root 'bridge\install.ps1'), (Join-Path $root 'bridge\uninstall.ps1'),
    (Join-Path $root 'bridge\common.ps1') "$stage\bridge"
Copy-Item (Join-Path $root 'scripts\check-notebook.ps1') "$stage\scripts"

# O cmd exige quebras de linha CRLF. O LEIA-ME vai em UTF-8 com BOM para abrir certo no Bloco de Notas.
foreach ($file in 'Instalar.cmd', 'Desinstalar.cmd') {
    $text = [IO.File]::ReadAllText((Join-Path $root "package\$file")) -replace "`r?`n", "`r`n"
    [IO.File]::WriteAllText((Join-Path $stage $file), $text, [Text.Encoding]::ASCII)
}
$readme = [IO.File]::ReadAllText((Join-Path $root 'package\LEIA-ME.txt')).Replace('{{VERSION}}', $version) -replace "`r?`n", "`r`n"
[IO.File]::WriteAllText((Join-Path $stage 'LEIA-ME.txt'), $readme, (New-Object Text.UTF8Encoding $true))

# Monta o ZIP entrada por entrada: no PowerShell 5.1, CreateFromDirectory grava os caminhos com
# barra invertida, fora do padrao ZIP.
Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
$archive = [IO.Compression.ZipFile]::Open($zip, [IO.Compression.ZipArchiveMode]::Create)
try {
    foreach ($file in Get-ChildItem $stage -Recurse -File) {
        $entry = $name + '/' + $file.FullName.Substring($stage.Length + 1).Replace('\', '/')
        [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, $file.FullName, $entry,
            [IO.Compression.CompressionLevel]::Optimal) | Out-Null
    }
}
finally {
    $archive.Dispose()
}

Write-Host "Pacote: $zip"
Write-Host "SHA-256: $((Get-FileHash $zip -Algorithm SHA256).Hash)"
