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

if (Get-Process -Name 'GTA5' -ErrorAction SilentlyContinue) {
    Write-Err 'GTA5.exe esta abierto. Cierra GTA V y RAGE Plugin Hook antes de desinstalar.'
    exit 1
}

if (-not $GtaDir) {
    foreach ($c in @(
        'C:\Program Files (x86)\Steam\steamapps\common\Grand Theft Auto V',
        'C:\Program Files\Epic Games\GTAV',
        'C:\Program Files\Rockstar Games\Grand Theft Auto V'
    )) {
        if (Test-Path (Join-Path $c 'plugins\LSPD First Response.dll')) { $GtaDir = $c; break }
    }
}
if (-not $GtaDir -and -not $NonInteractive) {
    $GtaDir = Read-Host 'Introduce la ruta de tu carpeta raiz de GTA V'
}
if (-not $GtaDir -or -not (Test-Path $GtaDir)) {
    Write-Err 'Ruta de GTA V no valida.'
    exit 1
}

if (-not $NonInteractive) {
    $confirm = Read-Host "Se retirara ComunicacionTacticaES y se restaurara el ultimo respaldo en '$GtaDir'. Continuar? (S/N)"
    if ($confirm -notin @('S', 's', 'Y', 'y')) {
        Write-Info 'Operacion cancelada.'
        exit 0
    }
}

# 1. Retirar archivos propios de ComunicacionTacticaES
foreach ($rel in @(
    'plugins\LSPDFR\ComunicacionTacticaES.dll',
    'plugins\LSPDFR\ComunicacionTacticaES.ini',
    'plugins\LSPDFR\ComunicacionTacticaES',
    'plugins\LSPDFR\_Plantillas_INI_ES'
)) {
    $target = Join-Path $GtaDir $rel
    if (Test-Path $target) {
        Remove-Item -Path $target -Recurse -Force
        Write-Ok "Retirado: $rel"
    }
}

# 2. Restaurar el respaldo mas reciente _backup_pre_lspdfr_es_* si existe
$latestBackup = Get-ChildItem -Path $GtaDir -Directory -Filter '_backup_pre_lspdfr_es_*' | Sort-Object Name -Descending | Select-Object -First 1
if ($latestBackup) {
    Write-Info "Restaurando respaldo previo desde: $($latestBackup.Name)"
    $files = Get-ChildItem -Path $latestBackup.FullName -Recurse -File
    foreach ($f in $files) {
        $rel = $f.FullName.Substring($latestBackup.FullName.Length).TrimStart('\')
        $dst = Join-Path $GtaDir $rel
        New-Item -ItemType Directory -Force -Path (Split-Path -Parent $dst) | Out-Null
        Copy-Item $f.FullName $dst -Force
    }
    Write-Ok "Restaurados $($files.Count) archivos desde $($latestBackup.Name)."
} else {
    # Respaldo granular .before-es si existiera por scripts manuales
    $lspdfrDir = Join-Path $GtaDir 'plugins\LSPDFR'
    $gran = Get-ChildItem -Path $lspdfrDir -Recurse -File -Filter '*.before-es' -ErrorAction SilentlyContinue
    if ($gran.Count -gt 0) {
        foreach ($g in $gran) {
            $orig = $g.FullName.Substring(0, $g.FullName.Length - '.before-es'.Length)
            Copy-Item $g.FullName $orig -Force
        }
        Write-Ok "Restaurados $($gran.Count) archivos .before-es."
    } else {
        Write-Warn 'No se encontraron respaldos previos de XML; ComunicacionTacticaES fue desinstalado.'
    }
}

Write-Ok 'Desinstalacion y restauracion completadas.'
