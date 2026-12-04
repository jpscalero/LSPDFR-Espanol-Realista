param(
    [string]$GtaDir = $(if ($env:GTAV_DIR) { $env:GTAV_DIR } else { '' })
)

$ErrorActionPreference = 'Continue'
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8

if (-not $GtaDir) {
    foreach ($cand in @(
        'C:\Program Files (x86)\Steam\steamapps\common\Grand Theft Auto V',
        'C:\Program Files\Epic Games\GTAV',
        'C:\Program Files\Rockstar Games\Grand Theft Auto V'
    )) {
        if (Test-Path -LiteralPath (Join-Path $cand 'plugins\LSPD First Response.dll')) { $GtaDir = $cand; break }
    }
    if (-not $GtaDir) { $GtaDir = 'C:\Program Files (x86)\Steam\steamapps\common\Grand Theft Auto V' }
}

$issues = 0
$warnings = 0

function Check-Pass([string]$Msg) { Write-Host "[PASS] $Msg" -ForegroundColor Green }
function Check-Warn([string]$Msg) { Write-Host "[WARN] $Msg" -ForegroundColor Yellow; $script:warnings++ }
function Check-Fail([string]$Msg) { Write-Host "[FAIL] $Msg" -ForegroundColor Red; $script:issues++ }

Write-Host '======================================================================' -ForegroundColor White
Write-Host '   DOCTOR DE DIAGNOSTICO - LSPDFR ESPANOL REALISTA' -ForegroundColor Cyan
Write-Host '======================================================================' -ForegroundColor White
Write-Host "Carpeta objetivo: $GtaDir`n"

if (-not (Test-Path -LiteralPath $GtaDir)) {
    Check-Fail "No existe la carpeta GTA V: $GtaDir (define `$env:GTAV_DIR o pasa -GtaDir)"
    exit 1
}

# 1. Requisitos nucleo
if (Test-Path -LiteralPath (Join-Path $GtaDir 'plugins\LSPD First Response.dll')) {
    Check-Pass 'LSPD First Response.dll detectado.'
} else {
    Check-Fail 'Falta plugins\LSPD First Response.dll.'
}

if (Test-Path -LiteralPath (Join-Path $GtaDir 'RAGEPluginHook.exe')) {
    Check-Pass 'RAGEPluginHook.exe detectado.'
} else {
    Check-Warn 'No se detecto RAGEPluginHook.exe en la raiz.'
}

foreach ($na in @('NAudio.dll', 'NAudio.Core.dll', 'NAudio.WinMM.dll')) {
    if (Test-Path -LiteralPath (Join-Path $GtaDir $na)) { Check-Pass "$na presente." }
    else { Check-Fail "Falta $na en raiz de GTA V (requerido por ComunicacionTacticaES)." }
}

# 2. ComunicacionTacticaES
$dll = Join-Path $GtaDir 'plugins\LSPDFR\ComunicacionTacticaES.dll'
if (Test-Path -LiteralPath $dll) {
    $sz = (Get-Item -LiteralPath $dll).Length
    Check-Pass "ComunicacionTacticaES.dll instalado ($sz B)."
} else {
    Check-Fail 'Falta plugins\LSPDFR\ComunicacionTacticaES.dll.'
}

$ini = Join-Path $GtaDir 'plugins\LSPDFR\ComunicacionTacticaES.ini'
if (Test-Path -LiteralPath $ini) { Check-Pass 'ComunicacionTacticaES.ini presente.' } else { Check-Warn 'Falta ComunicacionTacticaES.ini (usara valores por defecto).' }

$audioDir = Join-Path $GtaDir 'plugins\LSPDFR\ComunicacionTacticaES\Audio'
if (Test-Path -LiteralPath $audioDir) {
    $nWav = (Get-ChildItem -LiteralPath $audioDir -Filter '*.wav' -File).Count
    if ($nWav -ge 147) { Check-Pass "Banco tactico completo: $nWav / 147 WAVs." }
    else { Check-Fail "Banco tactico incompleto: $nWav / 147 WAVs." }
} else {
    Check-Fail 'Falta carpeta plugins\LSPDFR\ComunicacionTacticaES\Audio.'
}

# 3. Scanner base
$scannerStreets = Join-Path $GtaDir 'lspdfr\audio\scanner\STREETS'
$scannerAreas = Join-Path $GtaDir 'lspdfr\audio\scanner\AREAS'
if (Test-Path -LiteralPath $scannerStreets) {
    $stCount = (Get-ChildItem -LiteralPath $scannerStreets -Filter '*.wav' -File).Count
    $arCount = if (Test-Path -LiteralPath $scannerAreas) { (Get-ChildItem -LiteralPath $scannerAreas -Filter '*.wav' -File).Count } else { 0 }
    Check-Pass "Scanner base detectado ($stCount WAVs en STREETS, $arCount WAVs en AREAS)."
} else {
    Check-Fail 'Falta carpeta lspdfr\audio\scanner\STREETS.'
}

# 4. Voces de Windows (System.Speech es-ES)
try {
    Add-Type -AssemblyName System.Speech
    $s = New-Object System.Speech.Synthesis.SpeechSynthesizer
    $esVoices = @($s.GetInstalledVoices() | Where-Object { $_.VoiceInfo.Culture.Name -like 'es-*' } | ForEach-Object { "$($_.VoiceInfo.Name) ($($_.VoiceInfo.Culture.Name))" })
    $s.Dispose()
    if ($esVoices.Count -gt 0) {
        Check-Pass ("Voces SAPI en espanol instaladas: " + ($esVoices -join ', '))
    } else {
        Check-Warn 'No se detectaron voces SAPI es-* instaladas (solo necesario si usas fallback local de GrammarPolice/Partners).'
    }
} catch {
    Check-Warn 'No se pudo consultar System.Speech.'
}

# 5. Ultimo RagePluginHook.log (sin exponer secretos)
$rphLog = Join-Path $GtaDir 'RagePluginHook.log'
if (Test-Path -LiteralPath $rphLog) {
    $tHits = @(Select-String -LiteralPath $rphLog -Pattern '\[ComunicacionTacticaES\]' -ErrorAction SilentlyContinue)
    $dupHits = @(Select-String -LiteralPath $rphLog -Pattern 'Radio XML duplicate phrase' -ErrorAction SilentlyContinue)
    Write-Host "[INFO] RagePluginHook.log: $($tHits.Count) entradas de ComunicacionTacticaES | $($dupHits.Count) avisos de duplicados XML." -ForegroundColor Cyan
}

Write-Host ''
Write-Host "Resumen Doctor: errores=$issues | advertencias=$warnings" -ForegroundColor $(if ($issues -eq 0) { 'Green' } else { 'Red' })
exit $(if ($issues -eq 0) { 0 } else { 1 })
