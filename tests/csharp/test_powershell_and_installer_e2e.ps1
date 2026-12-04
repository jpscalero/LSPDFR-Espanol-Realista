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

# 2. Test End-to-End en sandbox del instalador, doctor y desinstalador (incluyendo corchetes [Test], doble instalacion e integridad estricta SHA-256)
Add-Type -AssemblyName System.IO.Compression.FileSystem
$sandbox = Join-Path $env:TEMP ('lspdfr_e2e_' + [Guid]::NewGuid().ToString('N'))
$gtaMock = Join-Path $sandbox 'MockGTAV [Test]'
$assetsDir = Join-Path $sandbox 'Assets'

try {
    New-Item -ItemType Directory -Force -Path (Join-Path $gtaMock 'plugins\LSPDFR\StopThePed') | Out-Null
    New-Item -ItemType Directory -Force -Path (Join-Path $gtaMock 'lspdfr\audio\scanner\STREETS') | Out-Null
    New-Item -ItemType Directory -Force -Path (Join-Path $gtaMock 'lspdfr\audio\scanner\AREAS') | Out-Null
    New-Item -ItemType Directory -Force -Path $assetsDir | Out-Null

    foreach ($fn in @('GTA5.exe', 'RAGEPluginHook.exe', 'NAudio.dll', 'NAudio.Core.dll', 'NAudio.WinMM.dll')) {
        Set-Content -LiteralPath (Join-Path $gtaMock $fn) -Value 'MOCK' -Encoding ASCII
    }
    Set-Content -LiteralPath (Join-Path $gtaMock 'plugins\LSPD First Response.dll') -Value 'MOCK_LSPDFR' -Encoding ASCII
    Set-Content -LiteralPath (Join-Path $gtaMock 'lspdfr\audio\scanner\STREETS\STREET_POWER_STREET.wav') -Value 'RIFF' -Encoding ASCII
    Set-Content -LiteralPath (Join-Path $gtaMock 'lspdfr\audio\scanner\AREAS\AREA_MISSION_ROW_01.wav') -Value 'RIFF' -Encoding ASCII

    # Estado previo que debe preservarse y restaurarse tras DOBLE instalacion + desinstalacion
    $origXml = '<Answers><Answer>ORIGINAL_BEFORE_INSTALL</Answer></Answers>'
    $utf8NoBom = New-Object System.Text.UTF8Encoding($false)
    [System.IO.File]::WriteAllText((Join-Path $gtaMock 'plugins\LSPDFR\StopThePed\PedAnswers.xml'), $origXml, $utf8NoBom)

    # Construir ZIPs sinteticos v0.3.0
    $stage1 = Join-Path $sandbox 'stage_tactica'
    $audioStage = Join-Path $stage1 'plugins\LSPDFR\ComunicacionTacticaES\Audio'
    New-Item -ItemType Directory -Force -Path $audioStage | Out-Null
    Set-Content -LiteralPath (Join-Path $stage1 'plugins\LSPDFR\ComunicacionTacticaES.dll') -Value 'MOCK_DLL_NEW' -Encoding ASCII
    Copy-Item -LiteralPath (Join-Path $repoRoot 'src\ComunicacionTacticaES\ComunicacionTacticaES.ini') -Destination (Join-Path $stage1 'plugins\LSPDFR\ComunicacionTacticaES.ini')
    for ($i = 1; $i -le 131; $i++) {
        Set-Content -LiteralPath (Join-Path $audioStage ("CLIP_{0:D3}.wav" -f $i)) -Value 'WAV' -Encoding ASCII
    }
    $z1 = Join-Path $assetsDir 'ComunicacionTacticaES-v0.3.0-win64.zip'
    [System.IO.Compression.ZipFile]::CreateFromDirectory($stage1, $z1)

    $stage2 = Join-Path $sandbox 'stage_loc'
    New-Item -ItemType Directory -Force -Path (Join-Path $stage2 'plugins\LSPDFR\StopThePed') | Out-Null
    New-Item -ItemType Directory -Force -Path (Join-Path $stage2 'plugins\LSPDFR\ChillLSCallouts\Languages') | Out-Null
    New-Item -ItemType Directory -Force -Path (Join-Path $stage2 'templates\ini') | Out-Null
    [System.IO.File]::WriteAllText((Join-Path $stage2 'plugins\LSPDFR\StopThePed\PedAnswers.xml'), '<Answers><Answer>TRADUCIDO_ES</Answer></Answers>', $utf8NoBom)
    [System.IO.File]::WriteAllText((Join-Path $stage2 'plugins\LSPDFR\ChillLSCallouts\Languages\NewOrphan.xml'), '<Loc />', $utf8NoBom)
    Copy-Item -LiteralPath (Join-Path $repoRoot 'templates\ini\DynamicDispatch.example.ini') -Destination (Join-Path $stage2 'templates\ini\DynamicDispatch.example.ini')
    $z2 = Join-Path $assetsDir 'Localization-XML-Configs-v0.3.0.zip'
    [System.IO.Compression.ZipFile]::CreateFromDirectory($stage2, $z2)

    $h1 = (Get-FileHash -LiteralPath $z1 -Algorithm SHA256).Hash.ToLowerInvariant()
    $h2 = (Get-FileHash -LiteralPath $z2 -Algorithm SHA256).Hash.ToLowerInvariant()
    $shaFile = Join-Path $assetsDir 'SHA256SUMS.txt'

    # 2A-1. Verificar que SHA-256 alterado bloquea
    # El instalador rechaza via throw (stderr). Los rechazos esperados no deben
    # abortar el harness por ErrorActionPreference=Stop antes de mirar $LASTEXITCODE.
    $ErrorActionPreference = 'Continue'
    $badSha = '0' * 64
    [System.IO.File]::WriteAllText($shaFile, "$badSha  $(Split-Path -Leaf $z1)`n$h2  $(Split-Path -Leaf $z2)`n", $utf8NoBom)
    & powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $repoRoot 'installers\Instalar-LSPDFR-Espanol-Realista.ps1') `
        -GtaDir $gtaMock -LocalAssetsDir $assetsDir -Callsign '2-Adam-12' -NonInteractive 2>$null | Out-Null
    if ($LASTEXITCODE -eq 0) { throw 'El instalador debio rechazar un ZIP con SHA-256 invalido.' }

    # 2A-2. Verificar que SHA256SUMS incompleto o ausente TAMBIEN bloquea
    [System.IO.File]::WriteAllText($shaFile, "$h1  $(Split-Path -Leaf $z1)`n", $utf8NoBom)
    & powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $repoRoot 'installers\Instalar-LSPDFR-Espanol-Realista.ps1') `
        -GtaDir $gtaMock -LocalAssetsDir $assetsDir -Callsign '2-Adam-12' -NonInteractive 2>$null | Out-Null
    if ($LASTEXITCODE -eq 0) { throw 'El instalador debio rechazar SHA256SUMS incompleto.' }
    Remove-Item -LiteralPath $shaFile -Force
    & powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $repoRoot 'installers\Instalar-LSPDFR-Espanol-Realista.ps1') `
        -GtaDir $gtaMock -LocalAssetsDir $assetsDir -Callsign '2-Adam-12' -NonInteractive 2>$null | Out-Null
    if ($LASTEXITCODE -eq 0) { throw 'El instalador debio rechazar ausencia de SHA256SUMS.txt.' }
    $ErrorActionPreference = 'Stop'

    # 2B. Primera instalacion valida (incluyendo $ en Callsign y comprobacion sin BOM/CRLF)
    [System.IO.File]::WriteAllText($shaFile, "$h1  $(Split-Path -Leaf $z1)`n$h2  $(Split-Path -Leaf $z2)`n", $utf8NoBom)
    $global:LASTEXITCODE = 0
    & (Join-Path $repoRoot 'installers\Instalar-LSPDFR-Espanol-Realista.ps1') `
        -GtaDir $gtaMock -LocalAssetsDir $assetsDir -Callsign '1-$9-Alpha' -NonInteractive | Out-Null
    if ($LASTEXITCODE -ne 0) { throw 'Instalador fallo en primera instalacion sandbox [Test].' }

    $iniPath = Join-Path $gtaMock 'plugins\LSPDFR\ComunicacionTacticaES.ini'
    $iniBytes = [System.IO.File]::ReadAllBytes($iniPath)
    if ($iniBytes.Length -ge 3 -and $iniBytes[0] -eq 0xEF -and $iniBytes[1] -eq 0xBB -and $iniBytes[2] -eq 0xBF) {
        throw 'El instalador inserto BOM UTF-8 en ComunicacionTacticaES.ini.'
    }
    $iniOut = [System.IO.File]::ReadAllText($iniPath, [System.Text.Encoding]::UTF8)
    if (-not $iniOut.Contains('PlayerCallsign=1-$9-Alpha')) {
        throw 'El instalador corrompio el simbolo $ en PlayerCallsign.'
    }

    # Modificar ajuste personalizado del usuario antes de segunda instalacion (upgrade)
    $iniCustom = $iniOut.Replace('MasterVolume=0.88', 'MasterVolume=0.55')
    [System.IO.File]::WriteAllText($iniPath, $iniCustom, $utf8NoBom)

    # 2C. Segunda instalacion (re-instalacion/upgrade): debe conservar ajuste INI y NO sobreescribir el backup ingles
    & (Join-Path $repoRoot 'installers\Instalar-LSPDFR-Espanol-Realista.ps1') `
        -GtaDir $gtaMock -LocalAssetsDir $assetsDir -NonInteractive | Out-Null
    if ($LASTEXITCODE -ne 0) { throw 'Segunda instalacion (upgrade) fallo.' }
    $iniAfterUpgrade = [System.IO.File]::ReadAllText($iniPath, [System.Text.Encoding]::UTF8)
    if (-not $iniAfterUpgrade.Contains('MasterVolume=0.55')) {
        throw 'La re-instalacion sobreescribio configuracion personalizada previa en ComunicacionTacticaES.ini.'
    }

    # 2D. Ejecutar doctor.ps1 sobre ruta con corchetes [Test]
    & (Join-Path $repoRoot 'tools\doctor.ps1') -GtaDir $gtaMock | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "doctor.ps1 fallo sobre sandbox valido (codigo $LASTEXITCODE)" }

    # 2E. Desinstalar tras doble instalacion: NO debe resucitar DLL/INI, debe limpiar huerfanos y restaurar XML original
    & (Join-Path $repoRoot 'installers\Desinstalar-y-Restaurar.ps1') -GtaDir $gtaMock -NonInteractive | Out-Null
    if ($LASTEXITCODE -ne 0) { throw 'Desinstalador fallo en sandbox.' }
    if (Test-Path -LiteralPath (Join-Path $gtaMock 'plugins\LSPDFR\ComunicacionTacticaES.dll')) {
        throw 'Doble instalacion resucito ComunicacionTacticaES.dll al desinstalar.'
    }
    if (Test-Path -LiteralPath $iniPath) {
        throw 'Doble instalacion resucito ComunicacionTacticaES.ini al desinstalar.'
    }
    if (Test-Path -LiteralPath (Join-Path $gtaMock 'plugins\LSPDFR\ChillLSCallouts\Languages\NewOrphan.xml')) {
        throw 'Desinstalador dejo archivo huerfano NewOrphan.xml tras instalacion.'
    }
    $pedRestored = ([System.IO.File]::ReadAllText((Join-Path $gtaMock 'plugins\LSPDFR\StopThePed\PedAnswers.xml'), [System.Text.Encoding]::UTF8)).Trim()
    if ($pedRestored -ne $origXml) {
        throw "Doble instalacion corrompio rollback de PedAnswers.xml ($pedRestored)"
    }

    Write-Host 'Sandbox Double-Install + Strict SHA256 + Bracket Path + Doctor + Clean Uninstaller E2E PASSED.'
}
finally {
    if (Test-Path -LiteralPath $sandbox) {
        Remove-Item -LiteralPath $sandbox -Recurse -Force -ErrorAction SilentlyContinue
    }
}
