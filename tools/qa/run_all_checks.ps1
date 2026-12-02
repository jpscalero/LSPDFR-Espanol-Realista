param(
    [switch]$SkipBuild
)

$ErrorActionPreference = 'Stop'
$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
Set-Location $repoRoot

Write-Host "=== 1. Compilacion sintactica Python (tools & tests) ==="
Get-ChildItem -Path tools, tests -Filter '__pycache__' -Recurse -Directory -ErrorAction SilentlyContinue | Remove-Item -Recurse -Force
python -m compileall -f -q tools tests
if ($LASTEXITCODE -ne 0) { throw "compileall fallo" }

Write-Host "`n=== 2. Compilacion y pruebas unitarias C# (.NET Framework x64) ==="
& (Join-Path $repoRoot 'tests\csharp\run_csharp_tests.ps1')
if ($LASTEXITCODE -ne 0) { throw "Pruebas C# fallaron" }

Write-Host "`n=== 2B. Validacion AST PowerShell y prueba E2E de instalador/doctor/restore ==="
& (Join-Path $repoRoot 'tests\csharp\test_powershell_and_installer_e2e.ps1')
if ($LASTEXITCODE -ne 0) { throw "Pruebas PowerShell/E2E fallaron" }

$gtaDir = if ($env:GTAV_DIR) { $env:GTAV_DIR } else { 'C:\Program Files (x86)\Steam\steamapps\common\Grand Theft Auto V' }
if (-not $SkipBuild -and (Test-Path (Join-Path $gtaDir 'plugins\LSPD First Response.dll'))) {
    Write-Host "`n=== 3. Compilacion ComunicacionTacticaES.dll ==="
    & (Join-Path $repoRoot 'src\ComunicacionTacticaES\build.ps1')
}

Write-Host "`n=== 4. Suite completa Python unittest (Unit + DSP + Contratos + Higiene + GTA V) ==="
python -m unittest discover -s tests -v
if ($LASTEXITCODE -ne 0) { throw "unittest fallo" }

Write-Host "`nVERIFICACION TOTAL COMPLETADA: 100 % EN VERDE."
