param(
    [string]$GtaDir = 'C:\Program Files (x86)\Steam\steamapps\common\Grand Theft Auto V',
    [switch]$Apply,
    [switch]$DryRun
)
$ErrorActionPreference = 'Stop'
if ($Apply -and $DryRun) { throw 'Elige una sola operación.' }
if ($Apply -and (Get-Process GTA5 -ErrorAction SilentlyContinue)) { throw 'GTA5.exe activo.' }
$root = Split-Path -Parent $PSScriptRoot
$source = Join-Path $root 'audio\voices_es_es_v4_extra'
$target = Join-Path $GtaDir 'plugins\LSPDFR\EcoSystem\audio\voices_es_es_v4_extra'
$counts = @{ ambient = 96; stitch = 424; patch = 912 }
$copies = New-Object 'System.Collections.Generic.List[object]'
foreach ($group in @('ambient','stitch','patch')) {
    $manifestName = if ($group -eq 'patch') { 'dialogues_es_es_v4_patch.json' } else { 'voices_manifest.json' }
    $manifest = Join-Path (Join-Path $source $group) $manifestName
    $data = Get-Content -LiteralPath $manifest -Raw -Encoding UTF8 | ConvertFrom-Json
    if ($data.entries.Count -ne $counts[$group]) { throw "Banco incompleto $group." }
    foreach ($entry in $data.entries) {
        if ($entry.file -notmatch '^[A-Za-z0-9_]+\.wav$') { throw 'Nombre de audio inválido.' }
        $file = Join-Path (Join-Path $source $group) $entry.file
        if ((Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash -ne $entry.sha256) { throw "Hash incorrecto $file" }
        $destination = Join-Path (Join-Path $target $group) $entry.file
        if ((Test-Path -LiteralPath $destination) -and (Get-FileHash -LiteralPath $destination -Algorithm SHA256).Hash -ne $entry.sha256) {
            throw "Audio existente diferente: $destination"
        }
        $copies.Add(@($file,$destination))
    }
    $manifestTarget = Join-Path (Join-Path $target $group) $manifestName
    if ((Test-Path -LiteralPath $manifestTarget) -and (Get-FileHash -LiteralPath $manifestTarget).Hash -ne (Get-FileHash -LiteralPath $manifest).Hash) {
        throw "Manifiesto existente diferente: $manifestTarget"
    }
    $copies.Add(@($manifest,$manifestTarget))
    Write-Host "$group verificado $($data.entries.Count)"
}
if ($Apply) {
    foreach ($pair in $copies) {
        if (Get-Process GTA5 -ErrorAction SilentlyContinue) { throw 'GTA5.exe iniciado. Se detiene la copia.' }
        if (-not (Test-Path -LiteralPath $pair[1])) {
            New-Item -ItemType Directory -Force -Path (Split-Path -Parent $pair[1]) | Out-Null
            Copy-Item -LiteralPath $pair[0] -Destination $pair[1]
        }
    }
    Write-Host "Banco v4 instalado en $target"
} else { Write-Host 'Simulación terminada. No se modificó el juego.' }
