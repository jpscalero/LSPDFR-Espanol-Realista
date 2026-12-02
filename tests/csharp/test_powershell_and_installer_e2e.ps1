$ErrorActionPreference = 'Stop'
$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path

# 1. Validar sintaxis AST de TODOS los scripts .ps1 del repositorio
$ps1Files = Get-ChildItem -Path $repoRoot -Filter '*.ps1' -Recurse -File | Where-Object { $_.FullName -notmatch '\\(dist|\.git)\\' }
$parsedCount = 0
foreach ($f in $ps1Files) {
    $tokens = $null
    $errors = $null
    $null = [System.Management.Automation.Language.Parser]::ParseFile($f.FullName, [ref]$tokens, [ref]$errors)
    if ($errors -and $errors.Count -gt 0) {
        $msg = ($errors | ForEach-Object { "$($f.Name):L$($_.Extent.StartLineNumber): $($_.Message)" }) -join "`n"
        throw "Error de sintaxis PowerShell:`n$msg"
    }
    $parsedCount++
}
Write-Host "PowerShell AST OK: $parsedCount scripts .ps1 validados sin errores."

# 2. Test End-to-End en sandbox del instalador, doctor y desinstalador (sin tocar GTA V real)
Add-Type -AssemblyName System.IO.Compression.FileSystem
$sandbox = Join-Path $env:TEMP ('lspdfr_e2e_' + [Guid]::NewGuid().ToString('N'))
$gtaMock = Join-Path $sandbox 'MockGTAV'
$assetsDir = Join-Path $sandbox 'Assets'

try {
    New-Item -ItemType Directory -Force -Path (Join-Path $gtaMock 'plugins\LSPDFR\ComunicacionTacticaES\Audio') | Out-Null
    New-Item -ItemType Directory -Force -Path (Join-Path $gtaMock 'plugins\LSPDFR\StopThePed') | Out-Null
    New-Item -ItemType Directory -Force -Path (Join-Path $gtaMock 'lspdfr\audio\scanner\STREETS') | Out-Null
    New-Item -ItemType Directory -Force -Path (Join-Path $gtaMock 'lspdfr\audio\scanner\AREAS') | Out-Null
    New-Item -ItemType Directory -Force -Path $assetsDir | Out-Null

    # Archivos nucleo esperados por el instalador y doctor
    foreach ($fn in @('GTA5.exe', 'RAGEPluginHook.exe', 'NAudio.dll', 'NAudio.Core.dll', 'NAudio.WinMM.dll')) {
        Set-Content -Path (Join-Path $gtaMock $fn) -Value 'MOCK' -Encoding ASCII
    }
    Set-Content -Path (Join-Path $gtaMock 'plugins\LSPD First Response.dll') -Value 'MOCK_LSPDFR' -Encoding ASCII
    Set-Content -Path (Join-Path $gtaMock 'lspdfr\audio\scanner\STREETS\STREET_POWER_STREET.wav') -Value 'RIFF' -Encoding ASCII
    Set-Content -Path (Join-Path $gtaMock 'lspdfr\audio\scanner\AREAS\AREA_MISSION_ROW_01.wav') -Value 'RIFF' -Encoding ASCII

    # Estado previo que debe preservarse y restaurarse al desinstalar
    $origXml = '<Answers><Answer>ORIGINAL_BEFORE_INSTALL</Answer></Answers>'
    Set-Content -Path (Join-Path $gtaMock 'plugins\LSPDFR\StopThePed\PedAnswers.xml') -Value $origXml -Encoding UTF8

    # Construir ZIPs sinteticos equivalentes al formato de Release
    $stage1 = Join-Path $sandbox 'stage_tactica'
    $audioStage = Join-Path $stage1 'plugins\LSPDFR\ComunicacionTacticaES\Audio'
    New-Item -ItemType Directory -Force -Path $audioStage | Out-Null
    Set-Content -Path (Join-Path $stage1 'plugins\LSPDFR\ComunicacionTacticaES.dll') -Value 'MOCK_DLL_NEW' -Encoding ASCII
    Copy-Item (Join-Path $repoRoot 'src\ComunicacionTacticaES\ComunicacionTacticaES.ini') (Join-Path $stage1 'plugins\LSPDFR\ComunicacionTacticaES.ini')
    for ($i = 1; $i -le 131; $i++) {
        Set-Content -Path (Join-Path $audioStage ("CLIP_{0:D3}.wav" -f $i)) -Value 'WAV' -Encoding ASCII
    }
    $z1 = Join-Path $assetsDir 'ComunicacionTacticaES-v0.0.0-win64.zip'
    [System.IO.Compression.ZipFile]::CreateFromDirectory($stage1, $z1)

    $stage2 = Join-Path $sandbox 'stage_loc'
    New-Item -ItemType Directory -Force -Path (Join-Path $stage2 'plugins\LSPDFR\StopThePed') | Out-Null
    New-Item -ItemType Directory -Force -Path (Join-Path $stage2 'templates\ini') | Out-Null
    Set-Content -Path (Join-Path $stage2 'plugins\LSPDFR\StopThePed\PedAnswers.xml') -Value '<Answers><Answer>TRADUCIDO_ES</Answer></Answers>' -Encoding UTF8
    Copy-Item (Join-Path $repoRoot 'templates\ini\DynamicDispatch.example.ini') (Join-Path $stage2 'templates\ini\DynamicDispatch.example.ini')
    $z2 = Join-Path $assetsDir 'Localization-XML-Configs-v0.0.0.zip'
    [System.IO.Compression.ZipFile]::CreateFromDirectory($stage2, $z2)

    $h1 = (Get-FileHash $z1 -Algorithm SHA256).Hash.ToLowerInvariant()
    $h2 = (Get-FileHash $z2 -Algorithm SHA256).Hash.ToLowerInvariant()
    $shaFile = Join-Path $assetsDir 'SHA256SUMS.txt'
    Set-Content -Path $shaFile -Value "$h1  $(Split-Path -Leaf $z1)`n$h2  $(Split-Path -Leaf $z2)`n" -Encoding UTF8

    # 2A. Verificar que un SHA-256 alterado bloquea la instalacion
    $badSha = '0' * 64
    Set-Content -Path $shaFile -Value "$badSha  $(Split-Path -Leaf $z1)`n$h2  $(Split-Path -Leaf $z2)`n" -Encoding UTF8
    $tamperFailed = $false
    try {
        & powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $repoRoot 'installers\Instalar-LSPDFR-Espanol-Realista.ps1') `
            -GtaDir $gtaMock -LocalAssetsDir $assetsDir -Callsign '2-Adam-12' -NonInteractive | Out-Null
    } catch {
        $tamperFailed = $true
    }
    if (-not $tamperFailed -and $LASTEXITCODE -eq 0) {
        throw 'El instalador debio rechazar un ZIP con SHA-256 invalido.'
    }

    # Restaurar SHA-256 valido y ejecutar instalacion real en sandbox
    Set-Content -Path $shaFile -Value "$h1  $(Split-Path -Leaf $z1)`n$h2  $(Split-Path -Leaf $z2)`n" -Encoding UTF8
    $global:LASTEXITCODE = 0
    & (Join-Path $repoRoot 'installers\Instalar-LSPDFR-Espanol-Realista.ps1') `
        -GtaDir $gtaMock -LocalAssetsDir $assetsDir -Callsign '2-Adam-12' -NonInteractive | Out-Null
    if ($LASTEXITCODE -ne 0) { throw 'Instalador fallo en sandbox.' }

    # Verificar que efectivamente creo respaldo del archivo previo
    $bkFolders = @(Get-ChildItem -Path $gtaMock -Directory -Filter '_backup_pre_lspdfr_es_*')
    if ($bkFolders.Count -eq 0 -or -not (Test-Path (Join-Path $bkFolders[0].FullName 'plugins\LSPDFR\StopThePed\PedAnswers.xml'))) {
        throw 'El instalador no guardo PedAnswers.xml en la carpeta de respaldo previo.'
    }

    # Comprobar indicativo personalizado, backup y plantillas
    $iniOut = Get-Content (Join-Path $gtaMock 'plugins\LSPDFR\ComunicacionTacticaES.ini') -Raw
    if ($iniOut -notmatch 'PlayerCallsign=2-Adam-12') { throw 'No actualizo PlayerCallsign=2-Adam-12' }
    $pedOut = Get-Content (Join-Path $gtaMock 'plugins\LSPDFR\StopThePed\PedAnswers.xml') -Raw
    if ($pedOut -notmatch 'TRADUCIDO_ES') { throw 'No instalo XML localizado' }
    if (-not (Test-Path (Join-Path $gtaMock 'plugins\LSPDFR\_Plantillas_INI_ES\ini\DynamicDispatch.example.ini')) -and
        -not (Test-Path (Join-Path $gtaMock 'plugins\LSPDFR\_Plantillas_INI_ES\DynamicDispatch.example.ini'))) {
        throw 'No copio plantillas INI seguras'
    }

    # 2B. Ejecutar doctor.ps1 sobre el sandbox instalado
    & (Join-Path $repoRoot 'tools\doctor.ps1') -GtaDir $gtaMock | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "doctor.ps1 fallo sobre sandbox valido (codigo $LASTEXITCODE)" }

    # 2C. Desinstalar y comprobar restauracion exacta del archivo original
    & (Join-Path $repoRoot 'installers\Desinstalar-y-Restaurar.ps1') -GtaDir $gtaMock -NonInteractive | Out-Null
    if ($LASTEXITCODE -ne 0) { throw 'Desinstalador fallo en sandbox.' }
    if (Test-Path (Join-Path $gtaMock 'plugins\LSPDFR\ComunicacionTacticaES.dll')) {
        throw 'No elimino ComunicacionTacticaES.dll al desinstalar.'
    }
    $pedRestored = (Get-Content (Join-Path $gtaMock 'plugins\LSPDFR\StopThePed\PedAnswers.xml') -Raw).Trim()
    if ($pedRestored -ne $origXml) {
        throw "No restauro PedAnswers.xml original ($pedRestored)"
    }

    Write-Host 'Sandbox Installer + SHA256 Tamper Check + Doctor + Uninstaller E2E PASSED.'
}
finally {
    if (Test-Path $sandbox) {
        Remove-Item -Path $sandbox -Recurse -Force -ErrorAction SilentlyContinue
    }
}
