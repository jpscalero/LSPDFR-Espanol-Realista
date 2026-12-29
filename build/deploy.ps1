param(
    [string]$GtaDir = "C:\Program Files (x86)\Steam\steamapps\common\Grand Theft Auto V",
    [string]$Configuration = "Release",
    [string]$NuGet = "nuget.exe",
    [bool]$Backup = $true,
    [switch]$IsolateExisting
)

$ErrorActionPreference = "Stop"
if (Get-Process GTA5 -ErrorAction SilentlyContinue) { throw 'Cierra GTA5.exe antes de desplegar.' }
$repoRoot = Split-Path -Parent $PSScriptRoot
$solution = Join-Path $repoRoot "EcoSystem.sln"
$pluginDir = Join-Path $GtaDir "plugins\LSPDFR"
$resourcesRoot = Join-Path $pluginDir "EcoSystem\Resources"

$resources = @(
    @{ Name = "Dispatch"; Project = "EcoCore.Resources.Dispatch"; Dll = "EcoCore.Resources.Dispatch.dll" },
    @{ Name = "PatrolStats"; Project = "EcoCore.Resources.PatrolStats"; Dll = "EcoCore.Resources.PatrolStats.dll" },
    @{ Name = "EcoExampleCallout"; Project = "EcoCore.Resources.EcoExampleCallout"; Dll = "EcoCore.Resources.EcoExampleCallout.dll" },
    @{ Name = "EcoRecords"; Project = "EcoRecords"; Dll = "EcoCore.Resources.EcoRecords.dll" },
    @{ Name = "EcoRadio"; Project = "EcoRadio"; Dll = "EcoCore.Resources.EcoRadio.dll" },
    @{ Name = "EcoTraffic"; Project = "EcoTraffic"; Dll = "EcoCore.Resources.EcoTraffic.dll" },
    @{ Name = "EcoJustice"; Project = "EcoJustice"; Dll = "EcoCore.Resources.EcoJustice.dll" },
    @{ Name = "EcoSOP"; Project = "EcoSOP"; Dll = "EcoCore.Resources.EcoSOP.dll" },
    @{ Name = "EcoEvidence"; Project = "EcoEvidence"; Dll = "EcoCore.Resources.EcoEvidence.dll" },
    @{ Name = "EcoCam"; Project = "EcoCam"; Dll = "EcoCore.Resources.EcoCam.dll" },
    @{ Name = "EcoVoiceAI"; Project = "EcoVoiceAI"; Dll = "EcoCore.Resources.EcoVoiceAI.dll" },
    @{ Name = "EcoCareer"; Project = "EcoCareer"; Dll = "EcoCore.Resources.EcoCareer.dll" },
    @{ Name = "EcoScene"; Project = "EcoScene"; Dll = "EcoCore.Resources.EcoScene.dll" },
    @{ Name = "EcoComms"; Project = "EcoComms"; Dll = "EcoCore.Resources.EcoComms.dll" },
    @{ Name = "EcoEmergencyDispatch"; Project = "EcoEmergencyDispatch"; Dll = "EcoCore.Resources.EcoEmergencyDispatch.dll" },
    @{ Name = "EcoCalloutsPack"; Project = "EcoCalloutsPack"; Dll = "EcoCore.Resources.EcoCalloutsPack.dll" },
    @{ Name = "EcoStations"; Project = "EcoStations"; Dll = "EcoCore.Resources.EcoStations.dll" },
    @{ Name = "EcoAmbientAI"; Project = "EcoAmbientAI"; Dll = "EcoCore.Resources.EcoAmbientAI.dll" },
    @{ Name = "EcoCitations"; Project = "EcoCitations"; Dll = "EcoCore.Resources.EcoCitations.dll" }
)

if (-not (Test-Path (Join-Path $GtaDir "plugins\LSPD First Response.dll"))) {
    throw "No se encuentra 'plugins\LSPD First Response.dll' en '$GtaDir'. Pasa -GtaDir con la carpeta correcta de GTA V Legacy."
}

# Optional, only when explicitly requested: move the existing plugins\LSPDFR folder aside for a clean deploy.
if ($IsolateExisting -and (Test-Path $pluginDir)) {
    $stamp = Get-Date -Format "yyyyMMdd_HHmmss"
    $isolatedDir = Join-Path (Split-Path -Parent $pluginDir) ("LSPDFR_backup_" + $stamp)
    Rename-Item -Path $pluginDir -NewName ("LSPDFR_backup_" + $stamp)
    Write-Host "Carpeta existente aislada en $isolatedDir"
}

$msbuildCandidates = @(
    "C:\Program Files (x86)\Microsoft Visual Studio\2022\BuildTools\MSBuild\Current\Bin\MSBuild.exe",
    "C:\Program Files\Microsoft Visual Studio\2022\Community\MSBuild\Current\Bin\MSBuild.exe",
    "C:\Program Files\Microsoft Visual Studio\2022\Professional\MSBuild\Current\Bin\MSBuild.exe",
    "C:\Program Files\Microsoft Visual Studio\2022\Enterprise\MSBuild\Current\Bin\MSBuild.exe"
)
$msbuild = $msbuildCandidates | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $msbuild) {
    $command = Get-Command msbuild.exe -ErrorAction SilentlyContinue
    if ($command) { $msbuild = $command.Source }
}
if (-not $msbuild) { throw "No se encontro MSBuild de Visual Studio 2022." }

# Before overwriting any DLL, copy the previous DLLs to EcoSystem\backups\deploy_yyyyMMdd_HHmmss.
if ($Backup) {
    $backupRoot = Join-Path $pluginDir ("EcoSystem\backups\deploy_" + (Get-Date -Format "yyyyMMdd_HHmmss"))
    $backupDlls = @(
        "EcoCore.Plugin.dll",
        "EcoDevTools.dll",
        "EcoCore.dll",
        "EcoCore.API.dll",
        "System.Data.SQLite.dll",
        "x64\SQLite.Interop.dll"
    )
    foreach ($resource in $resources) {
        $backupDlls += ("EcoSystem\Resources\" + $resource.Name + "\" + $resource.Dll)
    }
    $backedUp = 0
    foreach ($relativeDll in $backupDlls) {
        $existingDll = Join-Path $pluginDir $relativeDll
        if (Test-Path $existingDll) {
            New-Item -ItemType Directory -Force -Path $backupRoot | Out-Null
            Copy-Item -Path $existingDll -Destination (Join-Path $backupRoot ([System.IO.Path]::GetFileName($relativeDll))) -Force
            $backedUp++
        }
    }
    if ($backedUp -gt 0) {
        Write-Host "Copia de seguridad de $backedUp DLL(s) en $backupRoot"
    }
}

$nugetCmd = Get-Command $NuGet -ErrorAction SilentlyContinue
if ($null -ne $nugetCmd) {
    Write-Host "Restaurando paquetes NuGet..."
    & $NuGet restore $solution -Source "https://api.nuget.org/v3/index.json"
    if ($LASTEXITCODE -ne 0) { throw "Fallo nuget restore." }
} elseif (Test-Path (Join-Path $repoRoot "packages")) {
    Write-Host "nuget.exe no encontrado; se usan los paquetes ya restaurados en packages\."
} else {
    throw "nuget.exe no encontrado y no existe la carpeta packages\."
}

Write-Host "Compilando $Configuration y desplegando en $pluginDir ..."
& $msbuild $solution /p:Configuration=$Configuration /p:GtaDir="$GtaDir" /p:EcoPluginDir="$pluginDir" /m /v:minimal
if ($LASTEXITCODE -ne 0) { throw "Fallo la compilacion." }

New-Item -ItemType Directory -Force -Path $pluginDir | Out-Null
New-Item -ItemType Directory -Force -Path (Join-Path $pluginDir "x64") | Out-Null
New-Item -ItemType Directory -Force -Path $resourcesRoot | Out-Null
New-Item -ItemType Directory -Force -Path (Join-Path $pluginDir "EcoSystem\profiles") | Out-Null
New-Item -ItemType Directory -Force -Path (Join-Path $pluginDir "EcoSystem\DevTools") | Out-Null
New-Item -ItemType Directory -Force -Path (Join-Path $pluginDir "EcoSystem\documents") | Out-Null
New-Item -ItemType Directory -Force -Path (Join-Path $pluginDir "EcoSystem\documents\boletines") | Out-Null
New-Item -ItemType Directory -Force -Path (Join-Path $pluginDir "EcoSystem\documents\atestados") | Out-Null
New-Item -ItemType Directory -Force -Path (Join-Path $pluginDir "EcoSystem\documents\actas") | Out-Null
New-Item -ItemType Directory -Force -Path (Join-Path $pluginDir "EcoSystem\documents\expedientes") | Out-Null

function Copy-IfExists {
    param(
        [string]$Source,
        [string]$DestinationFolder,
        [string]$Label
    )
    if (Test-Path $Source) {
        New-Item -ItemType Directory -Force -Path $DestinationFolder | Out-Null
        Copy-Item -Path $Source -Destination $DestinationFolder -Force
    } elseif ($Label) {
        Write-Warning "No se encontro $Label ($Source)."
    }
}

# Host plugin and runtime dependencies (including EcoDevTools.dll) next to EcoCore.Plugin.dll.
$hostOut = Join-Path $repoRoot "src\EcoCore.Plugin\bin\$Configuration"
$hostFiles = @("EcoCore.Plugin.dll", "EcoCore.dll", "EcoCore.API.dll", "EcoDevTools.dll", "System.Data.SQLite.dll")
foreach ($file in $hostFiles) {
    Copy-IfExists (Join-Path $hostOut $file) $pluginDir $file
}
Copy-IfExists (Join-Path $hostOut "x64\SQLite.Interop.dll") (Join-Path $pluginDir "x64") "x64\SQLite.Interop.dll"

# EcoDevTools explicitly (it is a project of the solution, copied next to the host plugin).
Copy-IfExists (Join-Path $repoRoot "src\EcoDevTools\bin\$Configuration\EcoDevTools.dll") $pluginDir "EcoDevTools.dll"
Copy-IfExists (Join-Path $repoRoot "src\EcoDevTools\bin\$Configuration\EcoDevTools.pdb") $pluginDir $null

# Regional profiles (us_sa.json / es.json) copied to EcoSystem\profiles when missing.
$profilesSource = Join-Path $repoRoot "config\profiles"
if (Test-Path $profilesSource) {
    Get-ChildItem -Path $profilesSource -Filter "*.json" | ForEach-Object {
        $targetProfile = Join-Path $pluginDir ("EcoSystem\profiles\" + $_.Name)
        if (-not (Test-Path $targetProfile)) {
            Copy-Item -Path $_.FullName -Destination $targetProfile -Force
            Write-Host "Creado perfil regional $($_.Name)."
        }
    }
}

# Radio cue assets (EcoSystem\audio\*.wav); additive, never overwrite existing files.
$audioSource = Join-Path $repoRoot "audio"
if (Test-Path $audioSource) {
    $audioTarget = Join-Path $pluginDir "EcoSystem\audio"
    New-Item -ItemType Directory -Force -Path $audioTarget | Out-Null
    Get-ChildItem -Path $audioSource -Filter "*.wav" | ForEach-Object {
        $targetWav = Join-Path $audioTarget $_.Name
        if (-not (Test-Path $targetWav)) {
            Copy-Item -Path $_.FullName -Destination $targetWav -Force
            Write-Host "Creado cue de audio $($_.Name)."
        }
    }
    # Multivoice es_ES bank (210 WAVs + voices_manifest.json); additive for WAVs, manifest refreshed.
    $bankSource = Join-Path $audioSource "voices_es_es"
    if (Test-Path $bankSource) {
        $bankTarget = Join-Path $audioTarget "voices_es_es"
        New-Item -ItemType Directory -Force -Path $bankTarget | Out-Null
        Get-ChildItem -Path $bankSource -Filter "*.wav" | ForEach-Object {
            $targetWav = Join-Path $bankTarget $_.Name
            if (-not (Test-Path $targetWav)) { Copy-Item -Path $_.FullName -Destination $targetWav -Force }
        }
        $manifestSource = Join-Path $bankSource "voices_manifest.json"
        if ((Test-Path $manifestSource) -and -not (Test-Path (Join-Path $bankTarget "voices_manifest.json"))) { Copy-Item -Path $manifestSource -Destination (Join-Path $bankTarget "voices_manifest.json") }
        Write-Host "Banco voices_es_es desplegado en EcoSystem\audio\voices_es_es."
    }

    # Multivoice es_ES bank v2 (48 voices, multi-turn dialogues): additive WAVs, manifest refreshed. Keeps v1 for rollback.
    $bankV2Source = Join-Path $audioSource "voices_es_es_v2"
    if (Test-Path $bankV2Source) {
        $bankV2Target = Join-Path $audioTarget "voices_es_es_v2"
        New-Item -ItemType Directory -Force -Path $bankV2Target | Out-Null
        Get-ChildItem -Path $bankV2Source -Filter "*.wav" | ForEach-Object {
            $targetWav = Join-Path $bankV2Target $_.Name
            if (-not (Test-Path $targetWav)) { Copy-Item -Path $_.FullName -Destination $targetWav -Force }
        }
        $manifestV2Source = Join-Path $bankV2Source "voices_manifest.json"
        if ((Test-Path $manifestV2Source) -and -not (Test-Path (Join-Path $bankV2Target "voices_manifest.json"))) { Copy-Item -Path $manifestV2Source -Destination (Join-Path $bankV2Target "voices_manifest.json") }
        Write-Host "Banco voices_es_es_v2 desplegado en EcoSystem\audio\voices_es_es_v2."
    }

    # Publish v3 only when its checkpoint describes a complete bank.
    $bankV3Source = Join-Path $audioSource "voices_es_es_v3"
    $manifestV3Source = Join-Path $bankV3Source "voices_manifest.json"
    if (Test-Path $manifestV3Source) {
        $v3 = Get-Content -LiteralPath $manifestV3Source -Raw -Encoding UTF8 | ConvertFrom-Json
        if ($v3.failed -eq 0 -and $v3.generated -eq $v3.expected_turns -and $v3.speaker_count -eq 48) {
            $bankV3Target = Join-Path $audioTarget "voices_es_es_v3"
            New-Item -ItemType Directory -Force -Path $bankV3Target | Out-Null
            Get-ChildItem -LiteralPath $bankV3Source -Filter "*.wav" | ForEach-Object {
                $target = Join-Path $bankV3Target $_.Name
                if (-not (Test-Path $target)) { Copy-Item -LiteralPath $_.FullName -Destination $target }
            }
            $targetManifest = Join-Path $bankV3Target "voices_manifest.json"
            if (-not (Test-Path $targetManifest)) { Copy-Item -LiteralPath $manifestV3Source -Destination $targetManifest }
        } else { Write-Warning "Banco v3 incompleto; no se despliega." }
    }

    # Additive v4 extra radio assets (ambient, stitch fragments, patch).
    $bankV4Source = Join-Path $audioSource "voices_es_es_v4_extra"
    if (Test-Path $bankV4Source) {
        $bankV4Target = Join-Path $audioTarget "voices_es_es_v4_extra"
        foreach ($sub in @("ambient", "stitch", "patch")) {
            $subSrc = Join-Path $bankV4Source $sub
            if (-not (Test-Path $subSrc)) { continue }
            $subDst = Join-Path $bankV4Target $sub
            New-Item -ItemType Directory -Force -Path $subDst | Out-Null
            Get-ChildItem -LiteralPath $subSrc -File | Where-Object { $_.Extension -in ".wav", ".json" } | ForEach-Object {
                $dstFile = Join-Path $subDst $_.Name
                if (-not (Test-Path $dstFile) -or $_.Extension -eq ".json") {
                    Copy-Item -LiteralPath $_.FullName -Destination $dstFile -Force
                }
            }
        }
        Write-Host "Banco voices_es_es_v4_extra desplegado en EcoSystem\audio\voices_es_es_v4_extra."
    }

    # Additive v5 Spanish realism expansion (new GC/PL/status/ambient clips).
    $bankV5Source = Join-Path $audioSource "voices_es_es_v5"
    $manifestV5Source = Join-Path $bankV5Source "voices_manifest.json"
    if (Test-Path $manifestV5Source) {
        $v5 = Get-Content -LiteralPath $manifestV5Source -Raw -Encoding UTF8 | ConvertFrom-Json
        if ($v5.failed -eq 0 -and $v5.generated -eq $v5.expected_turns) {
            $bankV5Target = Join-Path $audioTarget "voices_es_es_v5"
            New-Item -ItemType Directory -Force -Path $bankV5Target | Out-Null
            Get-ChildItem -LiteralPath $bankV5Source -Filter "*.wav" | ForEach-Object {
                $dstFile = Join-Path $bankV5Target $_.Name
                if (-not (Test-Path $dstFile)) { Copy-Item -LiteralPath $_.FullName -Destination $dstFile }
            }
            Copy-Item -LiteralPath $manifestV5Source -Destination (Join-Path $bankV5Target "voices_manifest.json") -Force
            Write-Host "Banco voices_es_es_v5 desplegado en EcoSystem\audio\voices_es_es_v5 ($($v5.generated) WAVs)."
        } else { Write-Warning "Banco v5 incompleto; no se despliega." }
    }

    # Dynamic Piper fallback models (tools\voice_gen\models -> EcoSystem\voice_models); additive.
    $modelsSource = Join-Path $repoRoot "tools\voice_gen\models"
    if (Test-Path $modelsSource) {
        $modelsTarget = Join-Path $pluginDir "EcoSystem\voice_models"
        New-Item -ItemType Directory -Force -Path $modelsTarget | Out-Null
        Get-ChildItem -Path $modelsSource -File | Where-Object { $_.Name -like "*.onnx" -or $_.Name -like "*.onnx.json" } | ForEach-Object {
            $targetModel = Join-Path $modelsTarget $_.Name
            if (-not (Test-Path $targetModel)) {
                Copy-Item -Path $_.FullName -Destination $targetModel -Force
                Write-Host "Creado modelo de voz $($_.Name)."
            }
        }
    }

}

# EcoDevTools hotkey config (panelKey, default F9); never overwrite user config.
$devToolsConfig = Join-Path $pluginDir "EcoSystem\DevTools\config.json"
if (-not (Test-Path $devToolsConfig)) {
    $devToolsSource = Join-Path $repoRoot "src\EcoDevTools\config.json"
    if (Test-Path $devToolsSource) {
        Copy-Item -Path $devToolsSource -Destination $devToolsConfig -Force
        Write-Host "Creado EcoSystem\DevTools\config.json (panelKey)."
    }
}

# Resources: DLLs, config.json (never overwrite user config) and data\*.json content.
foreach ($resource in $resources) {
    $targetDir = Join-Path $resourcesRoot $resource.Name
    New-Item -ItemType Directory -Force -Path $targetDir | Out-Null

    $projectDir = Join-Path $repoRoot ("src\" + $resource.Project)
    $binDir = Join-Path $projectDir ("bin\" + $Configuration)
    Copy-IfExists (Join-Path $binDir $resource.Dll) $targetDir $resource.Dll
    $pdbName = [System.IO.Path]::ChangeExtension($resource.Dll, ".pdb")
    Copy-IfExists (Join-Path $binDir $pdbName) $targetDir $null

    $targetConfig = Join-Path $targetDir "config.json"
    if (-not (Test-Path $targetConfig)) {
        $sourceConfig = Join-Path $projectDir "config.json"
        if (-not (Test-Path $sourceConfig)) { throw "No se encuentra el config.json de $($resource.Name): $sourceConfig" }
        Copy-Item -Path $sourceConfig -Destination $targetConfig
        Write-Host "Creado config.json para $($resource.Name)."
    }

    if ($resource.Name -eq "EcoStations" -and (Test-Path $targetConfig)) {
        $stationConfig = Get-Content -LiteralPath $targetConfig -Raw -Encoding UTF8 | ConvertFrom-Json
        $stationChanged = $false
        if ($stationConfig.quickKey -eq "F7") {
            $stationConfig.quickKey = "F6"
            $stationChanged = $true
        }
        $defaults = Get-Content -LiteralPath (Join-Path $projectDir "config.json") -Raw -Encoding UTF8 | ConvertFrom-Json
        $models = @($stationConfig.garageModels | Where-Object { $_ })
        foreach ($model in $defaults.garageModels) {
            if ($model -notin $models) { $models += $model; $stationChanged = $true }
        }
        if ($stationChanged) {
            $stationConfig | Add-Member -NotePropertyName "garageModels" -NotePropertyValue $models -Force
            Copy-Item -LiteralPath $targetConfig -Destination ($targetConfig + ".bak_es_" + (Get-Date -Format "yyyyMMdd_HHmmss_fff"))
            [System.IO.File]::WriteAllText($targetConfig, ($stationConfig | ConvertTo-Json -Depth 30), (New-Object System.Text.UTF8Encoding($false)))
        }
    }

    $disabledHotkeys = @{
        "EcoRadio"   = "F7"
        "EcoTraffic" = "F8"
    }
    if ($disabledHotkeys.ContainsKey($resource.Name) -and (Test-Path $targetConfig)) {
        $legacyKey = $disabledHotkeys[$resource.Name]
        $keyConfig = Get-Content -LiteralPath $targetConfig -Raw -Encoding UTF8 | ConvertFrom-Json
        if ($keyConfig.toggleKey -eq $legacyKey) {
            Copy-Item -LiteralPath $targetConfig -Destination ($targetConfig + ".bak_es_" + (Get-Date -Format "yyyyMMdd_HHmmss_fff"))
            $keyConfig.toggleKey = "None"
            [System.IO.File]::WriteAllText($targetConfig, ($keyConfig | ConvertTo-Json -Depth 10), (New-Object System.Text.UTF8Encoding($false)))
            Write-Host "Actualizada $($resource.Name) toggleKey $legacyKey -> None."
        }
    }

    if ($resource.Name -eq "EcoComms" -and (Test-Path $targetConfig)) {
        $commsDefaults = Get-Content -LiteralPath (Join-Path $projectDir "config.json") -Raw -Encoding UTF8 | ConvertFrom-Json
        $commsLive = Get-Content -LiteralPath $targetConfig -Raw -Encoding UTF8 | ConvertFrom-Json
        $commsChanged = $false
        if ($commsLive.dynamicTtsEnabled -ne $true) {
            $commsLive | Add-Member -NotePropertyName "dynamicTtsEnabled" -NotePropertyValue $true -Force
            $commsChanged = $true
        }
        foreach ($prop in $commsDefaults.PSObject.Properties) {
            if ($prop.Name -like "realtime*" -or $prop.Name -like "llm*") {
                if (-not $commsLive.PSObject.Properties[$prop.Name]) {
                    $commsLive | Add-Member -NotePropertyName $prop.Name -NotePropertyValue $prop.Value -Force
                    $commsChanged = $true
                }
            }
        }
        if ($commsChanged) {
            Copy-Item -LiteralPath $targetConfig -Destination ($targetConfig + ".bak_es_" + (Get-Date -Format "yyyyMMdd_HHmmss_fff"))
            [System.IO.File]::WriteAllText($targetConfig, ($commsLive | ConvertTo-Json -Depth 20), (New-Object System.Text.UTF8Encoding($false)))
            Write-Host "Actualizada config de EcoComms (TTS dinámico y diálogo bidireccional <= 3 min)."
        }
    }

    $sourceData = Join-Path $projectDir "data"
    if (Test-Path $sourceData) {
        $targetData = Join-Path $targetDir "data"
        New-Item -ItemType Directory -Force -Path $targetData | Out-Null
        Get-ChildItem -Path $sourceData -Filter "*.json" | ForEach-Object {
            $destination = Join-Path $targetData $_.Name
            if ($resource.Name -eq "EcoStations" -and $_.Name -eq "stations.json" -and (Test-Path $destination)) {
                $sourceStations = Get-Content -LiteralPath $_.FullName -Raw -Encoding UTF8 | ConvertFrom-Json
                $oldStations = Get-Content -LiteralPath $destination -Raw -Encoding UTF8 | ConvertFrom-Json
                foreach ($station in $sourceStations.stations) {
                    $oldStation = $oldStations.stations | Where-Object { $_.id -eq $station.id } | Select-Object -First 1
                    if (-not $oldStation) { continue }
                    foreach ($point in $station.points) {
                        # Only preserve coordinates explicitly calibrated by the player in-game.
                        $oldPoint = $oldStation.points | Where-Object { $_.type -eq $point.type -and $_.coordinateSource -eq "in-game calibration" -and $_.needsInGameCalibration -eq $false } | Select-Object -First 1
                        if ($oldPoint -and $null -ne $oldPoint.x -and $null -ne $oldPoint.y -and $null -ne $oldPoint.z) {
                            foreach ($axis in @("x","y","z")) {
                                $point | Add-Member -NotePropertyName $axis -NotePropertyValue $oldPoint.$axis -Force
                            }
                            $point.coordinateSource = $oldPoint.coordinateSource
                            $point.needsInGameCalibration = $false
                        }
                    }
                    if ($oldStation.PSObject.Properties["doors"] -and $oldStation.doors -and -not ($station.PSObject.Properties["doors"] -and $station.doors.Count -gt 0)) {
                        $station | Add-Member -NotePropertyName "doors" -NotePropertyValue $oldStation.doors -Force
                    }
                }
                Copy-Item -LiteralPath $destination -Destination ($destination + ".bak_es_" + (Get-Date -Format "yyyyMMdd_HHmmss_fff"))
                [System.IO.File]::WriteAllText($destination, ($sourceStations | ConvertTo-Json -Depth 40), (New-Object System.Text.UTF8Encoding($false)))
            } else {
                if ($Backup -and (Test-Path -LiteralPath $destination)) {
                    Copy-Item -LiteralPath $destination -Destination ($destination + ".bak_es_" + (Get-Date -Format "yyyyMMdd_HHmmss_fff"))
                }
                Copy-Item -LiteralPath $_.FullName -Destination $destination -Force
            }
        }
    }
}

$agenciesSource = Join-Path $repoRoot "config\agencies_es"
$agenciesTarget = Join-Path $pluginDir "EcoSystem\config\agencies_es"
if (Test-Path $agenciesSource) {
    New-Item -ItemType Directory -Force -Path $agenciesTarget | Out-Null
    Get-ChildItem -LiteralPath $agenciesSource -Filter "*.xml" | ForEach-Object {
        $destination = Join-Path $agenciesTarget $_.Name
        if (-not (Test-Path $destination)) { Copy-Item -LiteralPath $_.FullName -Destination $destination }
    }
}

# Verify the files required at runtime (user config.json and ecocore.db are never overwritten).
$required = @(
    (Join-Path $pluginDir "EcoCore.Plugin.dll"),
    (Join-Path $pluginDir "EcoDevTools.dll"),
    (Join-Path $pluginDir "EcoCore.dll"),
    (Join-Path $pluginDir "EcoCore.API.dll"),
    (Join-Path $pluginDir "System.Data.SQLite.dll"),
    (Join-Path $pluginDir "x64\SQLite.Interop.dll"),
    (Join-Path $pluginDir "EcoSystem\profiles\us_sa.json"),
    (Join-Path $pluginDir "EcoSystem\profiles\es.json"),
    (Join-Path $pluginDir "EcoSystem\DevTools\config.json")
)
foreach ($resource in $resources) {
    $required += (Join-Path $resourcesRoot ($resource.Name + "\" + $resource.Dll))
    $required += (Join-Path $resourcesRoot ($resource.Name + "\config.json"))
}
$missing = $required | Where-Object { -not (Test-Path $_) }
if ($missing) { throw ("Faltan archivos desplegados: " + ($missing -join ", ")) }

Write-Host "Listo. Desplegado en $pluginDir :"
Write-Host "  EcoCore.Plugin.dll, EcoDevTools.dll y dependencias del host"
Write-Host "  EcoSystem\profiles\ (us_sa.json, es.json)"
foreach ($resource in $resources) {
    Write-Host ("  EcoSystem\Resources\" + $resource.Name + "\ (" + $resource.Dll + " + config.json + data)")
}
