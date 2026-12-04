param(
    [string]$OutExe = ''
)

$ErrorActionPreference = 'Stop'
$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$srcDir = Join-Path $repoRoot 'src\ComunicacionTacticaES'
$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'

if (-not (Test-Path $csc)) {
    throw "No se encontro csc.exe en $csc"
}

if (-not $OutExe) {
    $OutExe = Join-Path $env:TEMP ('ComunicacionTacticaES.Tests.' + [Guid]::NewGuid().ToString('N') + '.exe')
}

try {
    & $csc /nologo /t:exe /platform:x64 /optimize+ /langversion:5 `
        "/r:System.dll" "/r:System.Core.dll" "/r:System.Drawing.dll" `
        "/out:$OutExe" `
        "$PSScriptRoot\RphStubs.cs" `
        "$srcDir\AssemblyInfo.cs" `
        "$srcDir\Config.cs" `
        "$srcDir\LocationResolver.cs" `
        "$srcDir\SidechainDuckingProvider.cs" `
        "$srcDir\AudioQueueManager.cs" `
        "$srcDir\TypedEventBus.cs" `
        "$srcDir\MetricsReporter.cs" `
        "$srcDir\TransmissionLibrary.cs" `
        "$srcDir\EmsFireMonitor.cs" `
        "$srcDir\RadioRealityBinder.cs" `
        "$srcDir\RadioUnitSpawner.cs" `
        "$srcDir\RadioArrivalPoint.cs" `
        "$srcDir\Main.cs" `
        "$PSScriptRoot\ComunicacionTacticaES.Tests.cs"

    if ($LASTEXITCODE -ne 0) { throw "Error compilando pruebas C# (codigo $LASTEXITCODE)" }

    & $OutExe
    if ($LASTEXITCODE -ne 0) { throw "Fallo en ejecucion de pruebas C# (codigo $LASTEXITCODE)" }
}
finally {
    if ($OutExe -and (Test-Path $OutExe)) {
        Remove-Item $OutExe -Force -ErrorAction SilentlyContinue
    }
}
