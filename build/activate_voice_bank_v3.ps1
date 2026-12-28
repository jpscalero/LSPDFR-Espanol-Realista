param(
    [string]$GtaDir = "C:\Program Files (x86)\Steam\steamapps\common\Grand Theft Auto V",
    [switch]$Apply,
    [switch]$DryRun
)
$ErrorActionPreference = 'Stop'
if ($Apply -and $DryRun) { throw 'Elige -Apply o -DryRun.' }
$root = Split-Path -Parent $PSScriptRoot
$python = Join-Path $root 'tools\voice_gen\.venv_chatterbox\Scripts\python.exe'
$generator = Join-Path $root 'tools\voice_gen\generate_bank_v3.py'
$source = Join-Path $root 'audio\voices_es_es_v3'
$manifest = Join-Path $source 'voices_manifest.json'
if (-not (Test-Path -LiteralPath $manifest)) { throw 'No hay manifiesto v3.' }
$bank = Get-Content -LiteralPath $manifest -Raw -Encoding UTF8 | ConvertFrom-Json
if ($bank.version -ne 3 -or $bank.failed -ne 0 -or $bank.generated -ne $bank.expected_turns -or $bank.speaker_count -ne 48) {
    throw 'El banco v3 todavía está incompleto.'
}
& $python $generator --check-out --out $source
if ($LASTEXITCODE -ne 0) { throw 'La comprobación de audio falló.' }
$eco = Join-Path $GtaDir 'plugins\LSPDFR\EcoSystem'
$configPath = Join-Path $eco 'Resources\EcoComms\config.json'
$dialogueSource = Join-Path $root 'src\EcoComms\data\dialogues_es_es_v3.json'
$dialogueTarget = Join-Path $eco 'Resources\EcoComms\data\dialogues_es_es_v3.json'
$target = Join-Path $eco 'audio\voices_es_es_v3'
$config = Get-Content -LiteralPath $configPath -Raw -Encoding UTF8 | ConvertFrom-Json
if ($config.voiceBankPath -notin @('audio/voices_es_es_v2', 'audio/voices_es_es_v3')) {
    throw 'La configuración usa un banco personalizado. Revísala antes de activar v3.'
}
if (Test-Path -LiteralPath $target) { throw 'Ya existe un banco v3 live. Revísalo antes de reemplazarlo.' }
if (Test-Path -LiteralPath $dialogueTarget) {
    if ((Get-FileHash -LiteralPath $dialogueSource).Hash -ne (Get-FileHash -LiteralPath $dialogueTarget).Hash) {
        throw 'El diálogo v3 live difiere del repositorio. Revisa la diferencia.'
    }
}
Write-Output "Banco verificado. Destino: $target"
if (-not $Apply) { Write-Output 'Simulación sin cambios. Usa -Apply para activar.'; exit 0 }
if (Get-Process GTA5 -ErrorAction SilentlyContinue) { throw 'GTA5.exe está activo.' }
$stamp = Get-Date -Format 'yyyyMMdd_HHmmss_fff'
$backup = $configPath + '.bak_es_' + $stamp
Copy-Item -LiteralPath $configPath -Destination $backup
$staging = $target + '.staging_' + $stamp
Copy-Item -LiteralPath $source -Destination $staging -Recurse
& $python $generator --check-out --out $staging
if ($LASTEXITCODE -ne 0) { throw "Copia sin activar. Revisa $staging" }
if (Get-Process GTA5 -ErrorAction SilentlyContinue) { throw "GTA5.exe está activo. Copia sin activar en $staging" }
Move-Item -LiteralPath $staging -Destination $target
if (-not (Test-Path -LiteralPath $dialogueTarget)) { Copy-Item -LiteralPath $dialogueSource -Destination $dialogueTarget }
$config.voiceBankPath = 'audio/voices_es_es_v3'
$config.dynamicTtsEnabled = $false
$config.dialogueLocale = 'es_es'
$config | Add-Member -NotePropertyName dialoguesFile -NotePropertyValue 'dialogues_es_es_v3.json' -Force
$config | ConvertTo-Json -Depth 30 | Set-Content -LiteralPath $configPath -Encoding UTF8
Write-Output "Banco v3 activado. Copia de configuración: $backup"
Write-Output ('Rollback: Copy-Item -LiteralPath "' + $backup + '" -Destination "' + $configPath + '" -Force')
