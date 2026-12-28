param(
    [string]$GtaDir = "C:\Program Files (x86)\Steam\steamapps\common\Grand Theft Auto V",
    [switch]$DryRun,
    [switch]$Apply,
    [bool]$Backup = $true
)
$ErrorActionPreference='Stop'
if ($Apply -and $DryRun) { throw 'Elige -Apply o -DryRun.' }
if ($Apply -and -not $Backup) { throw 'Se requiere backup.' }
if ($Apply -and (Get-Process GTA5 -ErrorAction SilentlyContinue)) { throw 'GTA5.exe está activo.' }
$python=Get-Command python.exe -ErrorAction Stop
$root=Split-Path -Parent $PSScriptRoot
$arguments=@((Join-Path $PSScriptRoot 'spanish_agencies.py'),'--gta',$GtaDir,'--templates',(Join-Path $root 'config\agencies_es'))
if ($Apply) { $arguments+='--apply' }
& $python.Source @arguments
exit $LASTEXITCODE
