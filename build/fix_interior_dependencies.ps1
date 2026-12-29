param(
    [string]$GtaDir = 'C:\Program Files (x86)\Steam\steamapps\common\Grand Theft Auto V',
    [switch]$Apply
)
$ErrorActionPreference = 'Stop'
if ($Apply -and (Get-Process GTA5 -ErrorAction SilentlyContinue)) { throw 'GTA5.exe activo.' }
$root = Split-Path -Parent $PSScriptRoot
$source = Join-Path $root '.local\interiors_dependency\iFruitAddon2.dll'
$target = Join-Path $GtaDir 'scripts\iFruitAddon2.dll'
$ini = Join-Path $GtaDir 'scripts\EnableAllInteriors.ini'
$version = [Reflection.AssemblyName]::GetAssemblyName($source).Version
if ($version -ne [Version]'2.1.1.0') { throw 'Versión inesperada de iFruitAddon2.' }
if ((Test-Path -LiteralPath $target) -and (Get-FileHash $target).Hash -ne (Get-FileHash $source).Hash) {
    throw 'Ya existe otra versión de iFruitAddon2. Se conserva.'
}
$text = [IO.File]::ReadAllText($ini)
foreach ($key in @('PALETOBAYSHERIFFSTATIONBLOCKER','SANDYSHORESSHERIFFSTATIONBLOCKER')) {
    $pattern = '(?m)^(' + $key + '\s*=\s*)(True|False)(\s*)$'
    if ([regex]::Matches($text,$pattern).Count -ne 1) { throw "Entrada inesperada $key." }
    $text = [regex]::Replace($text,$pattern,'${1}False${3}')
}
Write-Host "iFruitAddon2 $version -> $target; bloqueadores Paleto y Sandy -> False"
if (-not $Apply) { return }
$backup = $ini + '.bak_es_' + (Get-Date -Format 'yyyyMMdd_HHmmss_fff')
Copy-Item -LiteralPath $ini -Destination $backup
if (-not (Test-Path -LiteralPath $target)) { Copy-Item -LiteralPath $source -Destination $target }
[IO.File]::WriteAllText($ini,$text,(New-Object Text.UTF8Encoding($false)))
Write-Host "Copia $backup"
