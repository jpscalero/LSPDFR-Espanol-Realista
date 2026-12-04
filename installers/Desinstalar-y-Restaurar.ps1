param(
    [string]$GtaDir = $(if ($env:GTAV_DIR) { $env:GTAV_DIR } else { '' }),
    [switch]$NonInteractive
)

$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8

function Write-Info([string]$Msg) { Write-Host "[INFO] $Msg" -ForegroundColor Cyan }
function Write-Ok([string]$Msg)   { Write-Host "[OK]   $Msg" -ForegroundColor Green }
function Write-Warn([string]$Msg) { Write-Host "[AVISO] $Msg" -ForegroundColor Yellow }
function Write-Err([string]$Msg)  { Write-Host "[ERROR] $Msg" -ForegroundColor Red }

function Is-TacticaOwnedRelPath([string]$RelPath) {
    $norm = ($RelPath -replace '/', '\').TrimStart('\')
    if ($norm -ieq 'plugins\LSPDFR\ComunicacionTacticaES.dll') { return $true }
    if ($norm -ieq 'plugins\LSPDFR\ComunicacionTacticaES.ini') { return $true }
    if ($norm -ieq 'plugins\LSPDFR\_lspdfr_es_manifest.json') { return $true }
    if ($norm -like 'plugins\LSPDFR\ComunicacionTacticaES\*') { return $true }
    if ($norm -like 'plugins\LSPDFR\_Plantillas_INI_ES\*') { return $true }
    return $false
}

if (-not $GtaDir) {
    foreach ($c in @(
        'C:\Program Files (x86)\Steam\steamapps\common\Grand Theft Auto V',
        'C:\Program Files\Epic Games\GTAV',
        'C:\Program Files\Rockstar Games\Grand Theft Auto V'
    )) {
        if (Test-Path -LiteralPath (Join-Path $c 'plugins\LSPD First Response.dll')) { $GtaDir = $c; break }
    }
}
if (-not $GtaDir -and -not $NonInteractive) {
    $GtaDir = Read-Host 'Introduce la ruta de tu carpeta raiz de GTA V'
}
if (-not $GtaDir -or -not (Test-Path -LiteralPath $GtaDir)) {
    Write-Err 'Ruta de GTA V no valida.'
    exit 1
}

$running = @(Get-Process -Name 'GTA5' -ErrorAction SilentlyContinue)
if ($running.Count -gt 0) {
    $target = ($GtaDir -replace '/', '\').TrimEnd('\')
    foreach ($p in $running) {
        $exePath = ''
        try { $exePath = $p.MainModule.FileName } catch { $exePath = '' }
        if (-not $exePath) {
            Write-Err 'GTA5.exe esta abierto y no se pudo determinar su carpeta. Cierra GTA V y RAGE Plugin Hook antes de desinstalar.'
            exit 1
        }
        $runningDir = (Split-Path -Parent $exePath).TrimEnd('\')
        if ($runningDir -ieq $target) {
            Write-Err 'GTA5.exe esta abierto desde esa carpeta. Cierra GTA V y RAGE Plugin Hook antes de desinstalar.'
            exit 1
        }
    }
}

if (-not $NonInteractive) {
    $confirm = Read-Host "Se retirara ComunicacionTacticaES y se restaurara el respaldo original en '$GtaDir'. Continuar? (S/N)"
    if ($confirm -notin @('S', 's', 'Y', 'y')) {
        Write-Info 'Operacion cancelada.'
        exit 0
    }
}

# 0. Leer manifiesto de archivos creados y baseline antes de retirarlo
$manifestPath = Join-Path $GtaDir 'plugins\LSPDFR\_lspdfr_es_manifest.json'
$createdFiles = @()
$manifestBaseline = ''
if (Test-Path -LiteralPath $manifestPath) {
    try {
        $man = Get-Content -LiteralPath $manifestPath -Raw -Encoding UTF8 | ConvertFrom-Json
        if ($man.CreatedFiles) { $createdFiles = @($man.CreatedFiles) }
        if ($man.BaselineBackupDir) { $manifestBaseline = [string]$man.BaselineBackupDir }
    } catch {}
}

# 1. Retirar archivos propios de ComunicacionTacticaES y manifiesto
foreach ($rel in @(
    'plugins\LSPDFR\ComunicacionTacticaES.dll',
    'plugins\LSPDFR\ComunicacionTacticaES.ini',
    'plugins\LSPDFR\ComunicacionTacticaES',
    'plugins\LSPDFR\_Plantillas_INI_ES',
    'plugins\LSPDFR\_lspdfr_es_manifest.json'
)) {
    $target = Join-Path $GtaDir $rel
    if (Test-Path -LiteralPath $target) {
        Remove-Item -LiteralPath $target -Recurse -Force
        Write-Ok "Retirado: $rel"
    }
}

# 2. Eliminar archivos nuevos que no existian antes de la primera instalacion
$lspdfrRoot = [IO.Path]::GetFullPath((Join-Path $GtaDir 'plugins\LSPDFR'))
foreach ($cf in $createdFiles) {
    if (-not $cf) { continue }
    $relWin = ($cf -replace '/', '\').TrimStart('\')
    $full = Join-Path $GtaDir $relWin
    if (Test-Path -LiteralPath $full) {
        Remove-Item -LiteralPath $full -Force
        Write-Ok "Retirado archivo nuevo: $relWin"
        $dir = Split-Path -Parent $full
        while ($dir -and ([IO.Path]::GetFullPath($dir).Length -gt $lspdfrRoot.Length)) {
            if ((Test-Path -LiteralPath $dir) -and @(Get-ChildItem -LiteralPath $dir -Force).Count -eq 0) {
                Remove-Item -LiteralPath $dir -Force
                $dir = Split-Path -Parent $dir
            } else {
                break
            }
        }
    }
}

# 3. Restaurar el respaldo original pre-mod (_backup_pre_lspdfr_es_* no vacio mas antiguo o indicado en manifiesto)
$selectedBackup = $null
if ($manifestBaseline) {
    $cand = Join-Path $GtaDir $manifestBaseline
    if (Test-Path -LiteralPath $cand) {
        $candFiles = @(Get-ChildItem -LiteralPath $cand -Recurse -File -ErrorAction SilentlyContinue)
        if ($candFiles.Count -gt 0) {
            $selectedBackup = Get-Item -LiteralPath $cand
        }
    }
}
if (-not $selectedBackup) {
    $selectedBackup = Get-ChildItem -LiteralPath $GtaDir -Directory -Filter '_backup_pre_lspdfr_es_*' -ErrorAction SilentlyContinue |
        Sort-Object Name |
        Where-Object { @(Get-ChildItem -LiteralPath $_.FullName -Recurse -File -ErrorAction SilentlyContinue).Count -gt 0 } |
        Select-Object -First 1
}

if ($selectedBackup) {
    Write-Info "Restaurando respaldo original desde: $($selectedBackup.Name)"
    $files = Get-ChildItem -LiteralPath $selectedBackup.FullName -Recurse -File
    $restored = 0
    foreach ($f in $files) {
        $rel = $f.FullName.Substring($selectedBackup.FullName.Length).TrimStart('\')
        if (Is-TacticaOwnedRelPath $rel) {
            continue
        }
        $dst = Join-Path $GtaDir $rel
        New-Item -ItemType Directory -Force -Path (Split-Path -Parent $dst) | Out-Null
        Copy-Item -LiteralPath $f.FullName -Destination $dst -Force
        $restored++
    }
    Write-Ok "Restaurados $restored archivos originales desde $($selectedBackup.Name)."
} else {
    $lspdfrDir = Join-Path $GtaDir 'plugins\LSPDFR'
    $gran = if (Test-Path -LiteralPath $lspdfrDir) { @(Get-ChildItem -LiteralPath $lspdfrDir -Recurse -File -Filter '*.before-es' -ErrorAction SilentlyContinue) } else { @() }
    if ($gran.Count -gt 0) {
        foreach ($g in $gran) {
            $orig = $g.FullName.Substring(0, $g.FullName.Length - '.before-es'.Length)
            Copy-Item -LiteralPath $g.FullName -Destination $orig -Force
        }
        Write-Ok "Restaurados $($gran.Count) archivos .before-es."
    } else {
        Write-Warn 'No se encontraron respaldos previos de XML; ComunicacionTacticaES fue desinstalado.'
    }
}

Write-Ok 'Desinstalacion y restauracion completadas.'
