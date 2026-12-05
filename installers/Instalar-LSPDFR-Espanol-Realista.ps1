param(
    [string]$GtaDir = $(if ($env:GTAV_DIR) { $env:GTAV_DIR } else { '' }),
    [string]$LocalAssetsDir = '',
    [string]$Callsign = '',
    [switch]$NonInteractive,
    [switch]$SkipShaVerification
)

$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8

$RepoSlug = 'jpscalero/LSPDFR-Espanol-Realista'
$ReleaseApiUrl = "https://api.github.com/repos/$RepoSlug/releases/latest"

function Write-Info([string]$Msg) { Write-Host "[INFO] $Msg" -ForegroundColor Cyan }
function Write-Ok([string]$Msg)   { Write-Host "[OK]   $Msg" -ForegroundColor Green }
function Write-Warn([string]$Msg) { Write-Host "[AVISO] $Msg" -ForegroundColor Yellow }
function Write-Err([string]$Msg)  { Write-Host "[ERROR] $Msg" -ForegroundColor Red }

function Copy-TreeLiteral([string]$SrcDir, [string]$DstDir) {
    if (-not (Test-Path -LiteralPath $SrcDir)) { return }
    New-Item -ItemType Directory -Force -Path $DstDir | Out-Null
    foreach ($item in (Get-ChildItem -LiteralPath $SrcDir)) {
        $target = Join-Path $DstDir $item.Name
        if ($item.PSIsContainer) {
            Copy-TreeLiteral $item.FullName $target
        } else {
            Copy-Item -LiteralPath $item.FullName -Destination $target -Force
        }
    }
}

function Is-TacticaOwnedRelPath([string]$RelPath) {
    $norm = ($RelPath -replace '/', '\').TrimStart('\')
    if ($norm -ieq 'plugins\LSPDFR\ComunicacionTacticaES.dll') { return $true }
    if ($norm -ieq 'plugins\LSPDFR\ComunicacionTacticaES.ini') { return $true }
    if ($norm -ieq 'plugins\LSPDFR\_lspdfr_es_manifest.json') { return $true }
    if ($norm -like 'plugins\LSPDFR\ComunicacionTacticaES\*') { return $true }
    if ($norm -like 'plugins\LSPDFR\_Plantillas_INI_ES\*') { return $true }
    return $false
}

function Select-MatchedZipPair([string]$SearchDir) {
    $tZips = @(Get-ChildItem -LiteralPath $SearchDir -Filter 'ComunicacionTacticaES-*-win64.zip' -File | Sort-Object Name -Descending)
    if ($tZips.Count -eq 0) {
        $tZips = @(Get-ChildItem -LiteralPath $SearchDir -Filter 'ComunicacionTacticaES-*.zip' -File | Sort-Object LastWriteTime -Descending)
    }
    $lZips = @(Get-ChildItem -LiteralPath $SearchDir -Filter 'Localization-XML-Configs-*.zip' -File | Sort-Object Name -Descending)
    if ($tZips.Count -eq 0 -or $lZips.Count -eq 0) { return $null }

    foreach ($tz in $tZips) {
        if ($tz.Name -match 'ComunicacionTacticaES-(v[^-]+)') {
            $verTag = $Matches[1]
            $exactL = $lZips | Where-Object { $_.Name -ieq "Localization-XML-Configs-$verTag.zip" } | Select-Object -First 1
            if ($exactL) {
                return @{ Tactica = $tz.FullName; Loc = $exactL.FullName }
            }
        }
    }
    return @{
        Tactica = ($tZips | Sort-Object LastWriteTime -Descending | Select-Object -First 1).FullName
        Loc = ($lZips | Sort-Object LastWriteTime -Descending | Select-Object -First 1).FullName
    }
}

function Find-GtaVDirectory {
    $candidates = New-Object System.Collections.Generic.List[string]

    foreach ($regPath in @(
        'HKLM:\SOFTWARE\WOW6432Node\Rockstar Games\Grand Theft Auto V',
        'HKLM:\SOFTWARE\Rockstar Games\Grand Theft Auto V',
        'HKLM:\SOFTWARE\WOW6432Node\Rockstar Games\GTAV'
    )) {
        try {
            $val = (Get-ItemProperty -LiteralPath $regPath -ErrorAction SilentlyContinue).InstallFolder
            if ($val) { $candidates.Add($val) }
        } catch {}
    }

    foreach ($steamReg in @('HKCU:\Software\Valve\Steam', 'HKLM:\SOFTWARE\WOW6432Node\Valve\Steam')) {
        try {
            $sp = (Get-ItemProperty -LiteralPath $steamReg -ErrorAction SilentlyContinue).SteamPath
            if (-not $sp) { $sp = (Get-ItemProperty -LiteralPath $steamReg -ErrorAction SilentlyContinue).InstallPath }
            if ($sp -and (Test-Path -LiteralPath $sp)) {
                $candidates.Add((Join-Path $sp 'steamapps\common\Grand Theft Auto V'))
                $vdf = Join-Path $sp 'steamapps\libraryfolders.vdf'
                if (Test-Path -LiteralPath $vdf) {
                    $raw = Get-Content -LiteralPath $vdf -Raw -ErrorAction SilentlyContinue
                    foreach ($m in [regex]::Matches($raw, '"path"\s+"([^"]+)"')) {
                        $lib = $m.Groups[1].Value -replace '\\\\', '\'
                        $candidates.Add((Join-Path $lib 'steamapps\common\Grand Theft Auto V'))
                    }
                }
            }
        } catch {}
    }

    foreach ($drive in @('C', 'D', 'E', 'F', 'G')) {
        $candidates.Add("${drive}:\Program Files (x86)\Steam\steamapps\common\Grand Theft Auto V")
        $candidates.Add("${drive}:\Program Files\Epic Games\GTAV")
        $candidates.Add("${drive}:\Program Files\Rockstar Games\Grand Theft Auto V")
        $candidates.Add("${drive}:\SteamLibrary\steamapps\common\Grand Theft Auto V")
        $candidates.Add("${drive}:\Games\Grand Theft Auto V")
        $candidates.Add("${drive}:\Juegos\Grand Theft Auto V")
    }

    foreach ($c in ($candidates | Select-Object -Unique)) {
        if ($c -and (Test-Path -LiteralPath (Join-Path $c 'GTA5.exe')) -and (Test-Path -LiteralPath (Join-Path $c 'plugins\LSPD First Response.dll'))) {
            return $c
        }
    }
    return ''
}

function Select-GtaFolderDialog {
    try {
        Add-Type -AssemblyName System.Windows.Forms
        $dlg = New-Object System.Windows.Forms.FolderBrowserDialog
        $dlg.Description = 'Selecciona la carpeta raiz de GTA V Legacy (donde esta GTA5.exe y plugins\LSPD First Response.dll)'
        $dlg.ShowNewFolderButton = $false
        if ($dlg.ShowDialog() -eq [System.Windows.Forms.DialogResult]::OK) {
            return $dlg.SelectedPath
        }
    } catch {}
    return ''
}

Write-Host '======================================================================' -ForegroundColor White
Write-Host '   INSTALADOR FACIL - LSPDFR ESPANOL REALISTA' -ForegroundColor Cyan
Write-Host '======================================================================' -ForegroundColor White

function Assert-GameNotRunningFrom([string]$TargetDir) {
    $procs = @(Get-Process -Name 'GTA5' -ErrorAction SilentlyContinue)
    if ($procs.Count -eq 0) { return }
    $target = ($TargetDir -replace '/', '\').TrimEnd('\')
    foreach ($p in $procs) {
        $exePath = ''
        try { $exePath = $p.MainModule.FileName } catch { $exePath = '' }
        if (-not $exePath) {
            Write-Err 'GTA5.exe esta abierto y no se pudo determinar su carpeta. Cierra el juego y RAGE Plugin Hook antes de instalar.'
            exit 1
        }
        $runningDir = (Split-Path -Parent $exePath).TrimEnd('\')
        if ($runningDir -ieq $target) {
            Write-Err 'GTA5.exe esta abierto en este momento desde esa carpeta. Cierra el juego y RAGE Plugin Hook antes de instalar.'
            exit 1
        }
    }
}

if (-not $GtaDir) {
    $GtaDir = Find-GtaVDirectory
}
if (-not $GtaDir -and -not $NonInteractive) {
    Write-Warn 'No se detecto automaticamente GTA V con LSPDFR. Selecciona la carpeta manualmente...'
    $GtaDir = Select-GtaFolderDialog
    if (-not $GtaDir) {
        $GtaDir = Read-Host 'Pega la ruta completa de tu carpeta GTA V'
    }
}

if (-not $GtaDir -or -not (Test-Path -LiteralPath $GtaDir)) {
    Write-Err 'No se proporciono una carpeta valida de GTA V.'
    exit 1
}

Assert-GameNotRunningFrom $GtaDir

$LspdfrDll = Join-Path $GtaDir 'plugins\LSPD First Response.dll'
if (-not (Test-Path -LiteralPath $LspdfrDll)) {
    Write-Err "No se encontro 'plugins\LSPD First Response.dll' en: $GtaDir. Instala LSPDFR primero."
    exit 1
}
Write-Ok "Carpeta GTA V validada: $GtaDir"

$missingNaudio = @('NAudio.dll', 'NAudio.Core.dll', 'NAudio.WinMM.dll') | Where-Object { -not (Test-Path -LiteralPath (Join-Path $GtaDir $_)) }
if ($missingNaudio.Count -gt 0) {
    Write-Warn ("Faltan librerias NAudio en la raiz de GTA V (" + ($missingNaudio -join ', ') + "). ComunicacionTacticaES las requiere.")
}

$tempDownloadDir = Join-Path $env:TEMP ('lspdfr_es_install_' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Force -Path $tempDownloadDir | Out-Null

try {
    $searchDirs = @()
    if ($LocalAssetsDir) { $searchDirs += $LocalAssetsDir }
    $searchDirs += $PSScriptRoot
    $repoDist = Join-Path (Split-Path -Parent $PSScriptRoot) 'dist'
    if (Test-Path -LiteralPath $repoDist) { $searchDirs += $repoDist }

    $zipTactica = $null
    $zipLoc = $null
    $shaFile = $null

    foreach ($sd in $searchDirs) {
        if (-not (Test-Path -LiteralPath $sd)) { continue }
        $pair = Select-MatchedZipPair $sd
        $s = Join-Path $sd 'SHA256SUMS.txt'
        if ($pair) {
            $zipTactica = $pair.Tactica
            $zipLoc = $pair.Loc
            if (Test-Path -LiteralPath $s) { $shaFile = $s }
            Write-Ok "Paquetes locales detectados en: $sd"
            break
        }
    }

    if (-not $zipTactica -or -not $zipLoc) {
        Write-Info "Descargando la ultima version oficial desde GitHub Releases ($RepoSlug)..."
        [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
        $rel = Invoke-RestMethod -Uri $ReleaseApiUrl -Headers @{ 'User-Agent' = 'LSPDFR-ES-Installer/1.0' }
        Write-Info "Release encontrada: $($rel.tag_name)"

        $assetT = $rel.assets | Where-Object { $_.name -like 'ComunicacionTacticaES-*-win64.zip' } | Select-Object -First 1
        $assetL = $rel.assets | Where-Object { $_.name -like 'Localization-XML-Configs-*.zip' } | Select-Object -First 1
        $assetS = $rel.assets | Where-Object { $_.name -eq 'SHA256SUMS.txt' } | Select-Object -First 1

        if (-not $assetT -or -not $assetL) {
            throw "La Release $($rel.tag_name) no contiene los paquetes ZIP esperados."
        }

        $zipTactica = Join-Path $tempDownloadDir $assetT.name
        $zipLoc = Join-Path $tempDownloadDir $assetL.name
        Invoke-WebRequest -Uri $assetT.browser_download_url -OutFile $zipTactica -UseBasicParsing
        Invoke-WebRequest -Uri $assetL.browser_download_url -OutFile $zipLoc -UseBasicParsing
        if ($assetS) {
            $shaFile = Join-Path $tempDownloadDir 'SHA256SUMS.txt'
            Invoke-WebRequest -Uri $assetS.browser_download_url -OutFile $shaFile -UseBasicParsing
        }
        Write-Ok 'Descarga completada.'
    }

    # Verificacion estricta de integridad SHA-256 (salvo -SkipShaVerification explicito)
    if (-not $SkipShaVerification) {
        if (-not $shaFile -or -not (Test-Path -LiteralPath $shaFile)) {
            throw 'Falta SHA256SUMS.txt requerido para verificar integridad de los paquetes (usa -SkipShaVerification solo para depuracion).'
        }
        Write-Info 'Verificando integridad SHA-256 de los paquetes...'
        $expectedMap = @{}
        foreach ($line in (Get-Content -LiteralPath $shaFile -Encoding UTF8)) {
            if ($line -match '^\s*([0-9a-fA-F]{64})\s+\*?(.+?)\s*$') {
                $expectedMap[$Matches[2].Trim()] = $Matches[1].ToLowerInvariant()
            }
        }
        foreach ($zf in @($zipTactica, $zipLoc)) {
            $fn = Split-Path -Leaf $zf
            if (-not $expectedMap.ContainsKey($fn)) {
                throw "SHA256SUMS.txt no contiene hash esperado para '$fn'."
            }
            $actual = (Get-FileHash -LiteralPath $zf -Algorithm SHA256).Hash.ToLowerInvariant()
            if ($actual -ne $expectedMap[$fn]) {
                throw "Fallo de integridad SHA-256 en $fn (esperado $($expectedMap[$fn]), obtenido $actual)"
            }
            Write-Ok "SHA-256 verificado: $fn"
        }
    }

    # Cargar o inicializar manifiesto y respaldo original previo (preserva baseline en re-instalaciones)
    $manifestPath = Join-Path $GtaDir 'plugins\LSPDFR\_lspdfr_es_manifest.json'
    $createdFiles = New-Object System.Collections.Generic.HashSet[string]([StringComparer]::OrdinalIgnoreCase)
    $baselineBackupName = ''
    $baselineBackup = ''

    if (Test-Path -LiteralPath $manifestPath) {
        try {
            $prevMan = Get-Content -LiteralPath $manifestPath -Raw -Encoding UTF8 | ConvertFrom-Json
            if ($prevMan.CreatedFiles) {
                foreach ($cf in $prevMan.CreatedFiles) {
                    if ($cf) { $null = $createdFiles.Add(($cf -replace '/', '\')) }
                }
            }
            if ($prevMan.BaselineBackupDir) {
                $cand = Join-Path $GtaDir ([string]$prevMan.BaselineBackupDir)
                if (Test-Path -LiteralPath $cand) {
                    $baselineBackupName = [string]$prevMan.BaselineBackupDir
                    $baselineBackup = $cand
                }
            }
        } catch {}
    }

    if (-not $baselineBackup) {
        $oldestValid = Get-ChildItem -LiteralPath $GtaDir -Directory -Filter '_backup_pre_lspdfr_es_*' -ErrorAction SilentlyContinue |
            Sort-Object Name |
            Where-Object { @(Get-ChildItem -LiteralPath $_.FullName -Recurse -File -ErrorAction SilentlyContinue).Count -gt 0 } |
            Select-Object -First 1
        if ($oldestValid) {
            $baselineBackupName = $oldestValid.Name
            $baselineBackup = $oldestValid.FullName
        } else {
            $stamp = Get-Date -Format 'yyyyMMdd_HHmmss'
            $baselineBackupName = "_backup_pre_lspdfr_es_$stamp"
            $baselineBackup = Join-Path $GtaDir $baselineBackupName
        }
    }

    Write-Info "Usando carpeta de respaldo original: $baselineBackup"
    New-Item -ItemType Directory -Force -Path $baselineBackup | Out-Null

    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $targetsNonCt = New-Object System.Collections.Generic.HashSet[string]([StringComparer]::OrdinalIgnoreCase)
    $expectedWavCountFromZip = 0
    foreach ($z in @($zipTactica, $zipLoc)) {
        $arch = [System.IO.Compression.ZipFile]::OpenRead($z)
        try {
            foreach ($entry in $arch.Entries) {
                $normEntry = $entry.FullName -replace '\\', '/'
                if ($normEntry.EndsWith('/')) { continue }
                if ($z -eq $zipTactica -and $normEntry -like 'plugins/LSPDFR/ComunicacionTacticaES/Audio/*.wav') {
                    $expectedWavCountFromZip++
                }
                if ($normEntry -like 'plugins/*') {
                    $relWin = $normEntry -replace '/', '\'
                    if (-not (Is-TacticaOwnedRelPath $relWin)) {
                        $null = $targetsNonCt.Add($relWin)
                    }
                }
            }
        }
        finally {
            $arch.Dispose()
        }
    }

    $backedUpNow = 0
    $newlyCreatedThisRun = New-Object System.Collections.Generic.List[string]
    $backedUpThisRun = New-Object System.Collections.Generic.List[string]
    foreach ($rel in $targetsNonCt) {
        $src = Join-Path $GtaDir $rel
        $bakDst = Join-Path $baselineBackup $rel
        if (Test-Path -LiteralPath $src) {
            if (-not $createdFiles.Contains($rel) -and -not (Test-Path -LiteralPath $bakDst)) {
                New-Item -ItemType Directory -Force -Path (Split-Path -Parent $bakDst) | Out-Null
                Copy-Item -LiteralPath $src -Destination $bakDst -Force
                $backedUpThisRun.Add($rel)
                $backedUpNow++
            }
        } else {
            if (-not $createdFiles.Contains($rel)) {
                $null = $createdFiles.Add($rel)
                $newlyCreatedThisRun.Add($rel)
            }
        }
    }
    Write-Ok "Respaldo base listo ($backedUpNow archivos originales guardados; anteriores preservados)."

    $tacticaIni = Join-Path $GtaDir 'plugins\LSPDFR\ComunicacionTacticaES.ini'
    $hadExistingIni = Test-Path -LiteralPath $tacticaIni
    $savedExistingIniText = if ($hadExistingIni) { Get-Content -LiteralPath $tacticaIni -Raw -Encoding UTF8 } else { $null }

    try {
        foreach ($zf in @($zipTactica, $zipLoc)) {
            $stage = Join-Path $tempDownloadDir ('extract_' + [IO.Path]::GetFileNameWithoutExtension($zf))
            New-Item -ItemType Directory -Force -Path $stage | Out-Null
            [System.IO.Compression.ZipFile]::ExtractToDirectory($zf, $stage)
            $pluginsSrc = Join-Path $stage 'plugins'
            if (Test-Path -LiteralPath $pluginsSrc) {
                Copy-TreeLiteral $pluginsSrc (Join-Path $GtaDir 'plugins')
            }
            $tmplSrc = Join-Path $stage 'templates'
            if (Test-Path -LiteralPath $tmplSrc) {
                $tmplDst = Join-Path $GtaDir 'plugins\LSPDFR\_Plantillas_INI_ES'
                Copy-TreeLiteral $tmplSrc $tmplDst
            }
        }

        # En actualizacion, conservar ajustes personalizados de ComunicacionTacticaES.ini previo
        if ($hadExistingIni -and $null -ne $savedExistingIniText) {
            $utf8NoBomIni = New-Object System.Text.UTF8Encoding($false)
            [System.IO.File]::WriteAllText($tacticaIni, $savedExistingIniText, $utf8NoBomIni)
        }

        if (-not $Callsign -and -not $NonInteractive) {
            $ans = Read-Host 'Indicativo policial para subtitulos [Enter = mantener actual / 1-Lincoln-18]'
            if (-not [string]::IsNullOrWhiteSpace($ans)) { $Callsign = $ans.Trim() }
        }
        if ($Callsign -and (Test-Path -LiteralPath $tacticaIni)) {
            $cleanCallsign = ($Callsign -replace '[\r\n]+', ' ').Trim()
            if ($cleanCallsign) {
                $iniTxt = Get-Content -LiteralPath $tacticaIni -Raw -Encoding UTF8
                $safeRepl = $cleanCallsign.Replace('$', '$$')
                $iniTxt = [regex]::Replace($iniTxt, "(?m)^PlayerCallsign=.*$", "PlayerCallsign=$safeRepl")
                $iniTxt = $iniTxt -replace "`r?`n", "`r`n"
                $utf8NoBom = New-Object System.Text.UTF8Encoding($false)
                [System.IO.File]::WriteAllText($tacticaIni, $iniTxt, $utf8NoBom)
                Write-Ok "Indicativo actualizado a '$cleanCallsign' en ComunicacionTacticaES.ini"
            }
        }

        # Verificacion post-instalacion
        $dllInstalled = Test-Path -LiteralPath (Join-Path $GtaDir 'plugins\LSPDFR\ComunicacionTacticaES.dll')
        $audioTarget = Join-Path $GtaDir 'plugins\LSPDFR\ComunicacionTacticaES\Audio'
        $wavCount = if (Test-Path -LiteralPath $audioTarget) { (Get-ChildItem -LiteralPath $audioTarget -Filter '*.wav' -File).Count } else { 0 }
        $minExpectedWavs = [Math]::Max(131, $expectedWavCountFromZip)
        if (-not $dllInstalled -or $wavCount -lt $minExpectedWavs -or $wavCount -ne $expectedWavCountFromZip) {
            throw "Verificacion post-instalacion incompleta (DLL=$dllInstalled, WAVs=$wavCount/$expectedWavCountFromZip)."
        }

        # Persistir manifiesto limpio UTF-8 sin BOM
        $manObj = [ordered]@{
            Version = '0.3.2'
            BaselineBackupDir = $baselineBackupName
            CreatedFiles = @($createdFiles | Sort-Object)
        }
        $manJson = $manObj | ConvertTo-Json -Depth 4
        $utf8NoBomMan = New-Object System.Text.UTF8Encoding($false)
        [System.IO.File]::WriteAllText($manifestPath, $manJson, $utf8NoBomMan)
    }
    catch {
        Write-Warn 'Fallo durante la instalacion; revirtiendo cambios de esta ejecucion...'
        foreach ($rel in $newlyCreatedThisRun) {
            $p = Join-Path $GtaDir $rel
            if (Test-Path -LiteralPath $p) { Remove-Item -LiteralPath $p -Force -ErrorAction SilentlyContinue }
        }
        foreach ($rel in $backedUpThisRun) {
            $b = Join-Path $baselineBackup $rel
            $dst = Join-Path $GtaDir $rel
            if (Test-Path -LiteralPath $b) {
                New-Item -ItemType Directory -Force -Path (Split-Path -Parent $dst) | Out-Null
                Copy-Item -LiteralPath $b -Destination $dst -Force -ErrorAction SilentlyContinue
            }
        }
        throw
    }

    Write-Ok 'Plugin ComunicacionTacticaES, WAVs tacticos y localizaciones XML instalados.'
    Write-Host ''
    Write-Ok 'INSTALACION COMPLETADA CON EXITO.'
    Write-Host "  - DLL instalada   : $(Join-Path $GtaDir 'plugins\LSPDFR\ComunicacionTacticaES.dll')"
    Write-Host "  - Audios tacticos : $wavCount / $expectedWavCountFromZip WAVs listos"
    Write-Host "  - Respaldo previo : $baselineBackup"
    Write-Host '  - Si usas DynamicDispatch o LSPDFRPartners con Gemini/Groq, revisa plugins\LSPDFR\_Plantillas_INI_ES\'
}
finally {
    if (Test-Path -LiteralPath $tempDownloadDir) {
        Remove-Item -LiteralPath $tempDownloadDir -Recurse -Force -ErrorAction SilentlyContinue
    }
}
