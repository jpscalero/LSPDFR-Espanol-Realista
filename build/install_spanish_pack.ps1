param(
    [string]$GtaDir = "C:\Program Files (x86)\Steam\steamapps\common\Grand Theft Auto V",
    [switch]$DryRun,
    [switch]$Apply,
    [bool]$Backup = $true,
    [switch]$DisableUSPacks,
    [switch]$AllowStationRetexture,
    [switch]$AllowElsOverwrite
)
$ErrorActionPreference = 'Stop'
if ($Apply -and $DryRun) { throw 'Elige -Apply o -DryRun.' }
if ($Apply -and -not $Backup) { throw 'Se requiere backup para aplicar cambios.' }
if ($Apply -and (Get-Process GTA5 -ErrorAction SilentlyContinue)) { throw 'GTA5.exe está activo.' }
$root = Split-Path -Parent $PSScriptRoot
$python = Get-Command python.exe -ErrorAction SilentlyContinue
if (-not $python) { throw 'Se necesita Python 3 para el instalador.' }
$arguments = @((Join-Path $PSScriptRoot 'spanish_pack_installer.py'), '--gta', $GtaDir, '--inbox', (Join-Path $root 'spanish_mods_inbox'))
if ($Apply) { $arguments += '--apply' }
if ($DisableUSPacks) { $arguments += '--disable-us' }
if ($AllowStationRetexture) { $arguments += '--allow-stations' }
if ($AllowElsOverwrite) { $arguments += '--allow-els-overwrite' }
& $python.Source @arguments
exit $LASTEXITCODE
