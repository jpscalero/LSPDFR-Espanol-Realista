param(
    [string]$GtaDir = 'C:\Program Files (x86)\Steam\steamapps\common\Grand Theft Auto V',
    [switch]$Restore,
    [switch]$Disable,
    [switch]$Apply
)
$ErrorActionPreference = 'Stop'
if ($Restore -eq $Disable) { throw 'Elige -Restore o -Disable.' }
if ($Apply -and (Get-Process GTA5 -ErrorAction SilentlyContinue)) { throw 'GTA5.exe activo.' }
$path = Join-Path $GtaDir 'lspdfr\data\stations.xml'
$document = New-Object System.Xml.XmlDocument
$document.PreserveWhitespace = $true
$document.Load($path)
$stations = @($document.SelectNodes('/PoliceStations/Station[ScriptName="downtownInterior"]/GaragePosition'))
if ($stations.Count -ne 1) { throw 'No se encontró un único garaje de Mission Row.' }
$node = $stations[0]
$enabled = '434.0721f, -1014.013f, 28.7524f; 90f'
$disabled = '434.0721f, -1014.013f, -200f; 90f'
if ($node.InnerText -notin @($enabled,$disabled)) { throw 'Coordenadas distintas de las esperadas. No se modifica.' }
$desired = if ($Restore) { $enabled } else { $disabled }
Write-Host "$($node.InnerText) -> $desired"
if (-not $Apply -or $node.InnerText -eq $desired) { return }
$backup = $path + '.bak_es_' + (Get-Date -Format 'yyyyMMdd_HHmmss_fff')
Copy-Item -LiteralPath $path -Destination $backup
$node.InnerText = $desired
$document.Save($path)
Write-Host "Copia $backup"
