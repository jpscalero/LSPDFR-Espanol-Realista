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

function Find-GtaVDirectory {
    $candidates = New-Object System.Collections.Generic.List[string]

    # 1. Registro de Windows (Rockstar / Steam)
    foreach ($regPath in @(
        'HKLM:\SOFTWARE\WOW6432Node\Rockstar Games\Grand Theft Auto V',
        'HKLM:\SOFTWARE\Rockstar Games\Grand Theft Auto V',
        'HKLM:\SOFTWARE\WOW6432Node\Rockstar Games\GTAV'
    )) {
        try {
            $val = (Get-ItemProperty -Path $regPath -ErrorAction SilentlyContinue).InstallFolder
            if ($val) { $candidates.Add($val) }
        } catch {}
    }

    # 2. Steam libraryfolders.vdf
    foreach ($steamReg in @('HKCU:\Software\Valve\Steam', 'HKLM:\SOFTWARE\WOW6432Node\Valve\Steam')) {
        try {
            $sp = (Get-ItemProperty -Path $steamReg -ErrorAction SilentlyContinue).SteamPath
            if (-not $sp) { $sp = (Get-ItemProperty -Path $steamReg -ErrorAction SilentlyContinue).InstallPath }
            if ($sp -and (Test-Path $sp)) {
                $candidates.Add((Join-Path $sp 'steamapps\common\Grand Theft Auto V'))
                $vdf = Join-Path $sp 'steamapps\libraryfolders.vdf'
                if (Test-Path $vdf) {
                    $raw = Get-Content $vdf -Raw -ErrorAction SilentlyContinue
                    foreach ($m in [regex]::Matches($raw, '"path"\s+"([^"]+)"')) {
                        $lib = $m.Groups[1].Value -replace '\\\\', '\'
                        $candidates.Add((Join-Path $lib 'steamapps\common\Grand Theft Auto V'))
                    }
                }
            }
        } catch {}
    }

    # 3. Rutas habituales en discos C..G
    foreach ($drive in @('C', 'D', 'E', 'F', 'G')) {
        $candidates.Add("${drive}:\Program Files (x86)\Steam\steamapps\common\Grand Theft Auto V")
        $candidates.Add("${drive}:\Program Files\Epic Games\GTAV")
        $candidates.Add("${drive}:\Program Files\Rockstar Games\Grand Theft Auto V")
        $candidates.Add("${drive}:\SteamLibrary\steamapps\common\Grand Theft Auto V")
        $candidates.Add("${drive}:\Games\Grand Theft Auto V")
        $candidates.Add("${drive}:\Juegos\Grand Theft Auto V")
    }

    foreach ($c in ($candidates | Select-Object -Unique)) {
        if ($c -and (Test-Path (Join-Path $c 'GTA5.exe')) -and (Test-Path (Join-Path $c 'plugins\LSPD First Response.dll'))) {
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

# Verificar GTA5.exe cerrado
if (Get-Process -Name 'GTA5' -ErrorAction SilentlyContinue) {
    Write-Err 'GTA5.exe esta abierto en este momento. Cierra el juego y RAGE Plugin Hook antes de instalar.'
    exit 1
}

# Localizar carpeta GTA V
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

if (-not $GtaDir -or -not (Test-Path $GtaDir)) {
    Write-Err 'No se proporciono una carpeta valida de GTA V.'
    exit 1
}
$LspdfrDll = Join-Path $GtaDir 'plugins\LSPD First Response.dll'
if (-not (Test-Path $LspdfrDll)) {
    Write-Err "No se encontro 'plugins\LSPD First Response.dll' en: $GtaDir. Instala LSPDFR primero."
    exit 1
}
Write-Ok "Carpeta GTA V validada: $GtaDir"

# Comprobar NAudio (advertencia clara si falta)
$missingNaudio = @('NAudio.dll', 'NAudio.Core.dll', 'NAudio.WinMM.dll') | Where-Object { -not (Test-Path (Join-Path $GtaDir $_)) }
if ($missingNaudio.Count -gt 0) {
    Write-Warn ("Faltan librerias NAudio en la raiz de GTA V (" + ($missingNaudio -join ', ') + "). ComunicacionTacticaES las requiere (incluidas en StopThePed/GrammarPolice/LSPDFRPartners).")
}

# Resolver origen de assets (local primero, si no GitHub Releases latest)
$tempDownloadDir = Join-Path $env:TEMP ('lspdfr_es_install_' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Force -Path $tempDownloadDir | Out-Null

try {
    $searchDirs = @()
    if ($LocalAssetsDir) { $searchDirs += $LocalAssetsDir }
    $searchDirs += $PSScriptRoot
    $repoDist = Join-Path (Split-Path -Parent $PSScriptRoot) 'dist'
    if (Test-Path $repoDist) { $searchDirs += $repoDist }

    $zipTactica = $null
    $zipLoc = $null
    $shaFile = $null

    foreach ($sd in $searchDirs) {
        if (-not (Test-Path $sd)) { continue }
        $t = Get-ChildItem -Path $sd -Filter 'ComunicacionTacticaES-*-win64.zip' -File | Sort-Object LastWriteTime -Descending | Select-Object -First 1
        $l = Get-ChildItem -Path $sd -Filter 'Localization-XML-Configs-*.zip' -File | Sort-Object LastWriteTime -Descending | Select-Object -First 1
        $s = Join-Path $sd 'SHA256SUMS.txt'
        if ($t -and $l) {
            $zipTactica = $t.FullName
            $zipLoc = $l.FullName
            if (Test-Path $s) { $shaFile = $s }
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

    # Verificar SHA-256 si existe SHA256SUMS.txt
    if ($shaFile -and (Test-Path $shaFile) -and -not $SkipShaVerification) {
        Write-Info 'Verificando integridad SHA-256 de los archivos descargados...'
        $expectedMap = @{}
        foreach ($line in (Get-Content $shaFile -Encoding UTF8)) {
            if ($line -match '^\s*([0-9a-fA-F]{64})\s+\*?(.+?)\s*$') {
                $expectedMap[$Matches[2]] = $Matches[1].ToLowerInvariant()
            }
        }
        foreach ($zf in @($zipTactica, $zipLoc)) {
            $fn = Split-Path -Leaf $zf
            if ($expectedMap.ContainsKey($fn)) {
                $actual = (Get-FileHash -Path $zf -Algorithm SHA256).Hash.ToLowerInvariant()
                if ($actual -ne $expectedMap[$fn]) {
                    throw "Fallo de integridad SHA-256 en $fn (esperado $($expectedMap[$fn]), obtenido $actual)"
                }
                Write-Ok "SHA-256 verificado: $fn"
            }
        }
    }

    # Copia de seguridad antes de sobreescribir archivos en plugins\LSPDFR
    $stamp = Get-Date -Format 'yyyyMMdd_HHmmss'
    $backupRoot = Join-Path $GtaDir "_backup_pre_lspdfr_es_$stamp"
    Write-Info "Creando respaldo automatico en: $backupRoot"
    New-Item -ItemType Directory -Force -Path $backupRoot | Out-Null

    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $targetsToBackup = New-Object System.Collections.Generic.HashSet[string]([StringComparer]::OrdinalIgnoreCase)
    foreach ($z in @($zipTactica, $zipLoc)) {
        $arch = [System.IO.Compression.ZipFile]::OpenRead($z)
        try {
            foreach ($entry in $arch.Entries) {
                $normEntry = $entry.FullName -replace '\\', '/'
                if ($normEntry -like 'plugins/*' -and -not $normEntry.EndsWith('/')) {
                    $null = $targetsToBackup.Add(($normEntry -replace '/', '\'))
                }
            }
        }
        finally {
            $arch.Dispose()
        }
    }

    $backedUp = 0
    foreach ($rel in $targetsToBackup) {
        $src = Join-Path $GtaDir $rel
        if (Test-Path $src) {
            $dst = Join-Path $backupRoot $rel
            New-Item -ItemType Directory -Force -Path (Split-Path -Parent $dst) | Out-Null
            Copy-Item $src $dst -Force
            $backedUp++
        }
    }
    Write-Ok "Respaldo listo ($backedUp archivos previos guardados)."

    # Extraccion segura (solo plugins\ y templates\ opcionales en plugins\LSPDFR\_Plantillas_ES\)
    foreach ($zf in @($zipTactica, $zipLoc)) {
        $stage = Join-Path $tempDownloadDir ('extract_' + [IO.Path]::GetFileNameWithoutExtension($zf))
        Expand-Archive -Path $zf -DestinationPath $stage -Force
        $pluginsSrc = Join-Path $stage 'plugins'
        if (Test-Path $pluginsSrc) {
            Copy-Item -Path (Join-Path $pluginsSrc '*') -Destination (Join-Path $GtaDir 'plugins') -Recurse -Force
        }
        $tmplSrc = Join-Path $stage 'templates'
        if (Test-Path $tmplSrc) {
            $tmplDst = Join-Path $GtaDir 'plugins\LSPDFR\_Plantillas_INI_ES'
            New-Item -ItemType Directory -Force -Path $tmplDst | Out-Null
            Copy-Item -Path (Join-Path $tmplSrc '*') -Destination $tmplDst -Recurse -Force
        }
    }
    Write-Ok 'Plugin ComunicacionTacticaES, 131 WAVs y localizaciones XML instalados.'

    # Indicativo personalizado opcional
    $tacticaIni = Join-Path $GtaDir 'plugins\LSPDFR\ComunicacionTacticaES.ini'
    if (-not $Callsign -and -not $NonInteractive) {
        $ans = Read-Host 'Indicativo policial para subtitulos [Enter = 1-Lincoln-18]'
        if (-not [string]::IsNullOrWhiteSpace($ans)) { $Callsign = $ans.Trim() }
    }
    if ($Callsign -and (Test-Path $tacticaIni)) {
        $iniTxt = Get-Content $tacticaIni -Raw -Encoding UTF8
        $iniTxt = [regex]::Replace($iniTxt, '(?m)^PlayerCallsign=.*$', "PlayerCallsign=$Callsign")
        Set-Content -Path $tacticaIni -Value $iniTxt -Encoding UTF8 -NoNewline
        Write-Ok "Indicativo actualizado a '$Callsign' en ComunicacionTacticaES.ini"
    }

    # Verificacion final rapida
    $dllInstalled = Test-Path (Join-Path $GtaDir 'plugins\LSPDFR\ComunicacionTacticaES.dll')
    $wavCount = (Get-ChildItem -Path (Join-Path $GtaDir 'plugins\LSPDFR\ComunicacionTacticaES\Audio') -Filter '*.wav' -File).Count
    if (-not $dllInstalled -or $wavCount -ne 131) {
        throw "Verificacion post-instalacion incompleta (DLL=$dllInstalled, WAVs=$wavCount/131)."
    }

    Write-Host ''
    Write-Ok 'INSTALACION COMPLETADA CON EXITO.'
    Write-Host "  - DLL instalada   : $(Join-Path $GtaDir 'plugins\LSPDFR\ComunicacionTacticaES.dll')"
    Write-Host "  - Audios tacticos : $wavCount / 131 WAVs listos"
    Write-Host "  - Respaldo previo : $backupRoot"
    Write-Host '  - Si usas DynamicDispatch o LSPDFRPartners con Gemini/Groq, revisa plugins\LSPDFR\_Plantillas_INI_ES\'
}
finally {
    if (Test-Path $tempDownloadDir) {
        Remove-Item -Path $tempDownloadDir -Recurse -Force -ErrorAction SilentlyContinue
    }
}
