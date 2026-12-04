param(
    [string]$GtaDir = $(if ($env:GTAV_DIR) { $env:GTAV_DIR } else { 'C:\Program Files (x86)\Steam\steamapps\common\Grand Theft Auto V' }),
    [string]$RphSdk = $(if ($env:RPH_SDK_DLL) { $env:RPH_SDK_DLL } else { (Resolve-Path (Join-Path $PSScriptRoot '..\..\..\rph_sdk\lib\net472\RagePluginHook.dll') -ErrorAction SilentlyContinue).Path }),
    [string]$OutDll = ''
)

$ErrorActionPreference = 'Stop'
if (-not $RphSdk -or -not (Test-Path -LiteralPath $RphSdk)) {
    throw "No se encontro RagePluginHook.dll del SDK. Pasa -RphSdk o define env:RPH_SDK_DLL."
}
if (-not (Test-Path -LiteralPath (Join-Path $GtaDir 'plugins\LSPD First Response.dll'))) {
    throw "No se encontro 'plugins\LSPD First Response.dll' en: $GtaDir. Pasa -GtaDir o define env:GTAV_DIR."
}
if (-not $OutDll) {
    $OutDll = Join-Path $PSScriptRoot '..\..\dist\ComunicacionTacticaES.dll'
}
$outParent = Split-Path -Parent $OutDll
if ($outParent) { New-Item -ItemType Directory -Force -Path $outParent | Out-Null }

$ns = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\netstandard.dll'
$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'

& $csc /nologo /t:library /platform:x64 /optimize+ /warn:4 /warnaserror+ /langversion:5 `
    "/r:$ns" "/r:Microsoft.CSharp.dll" "/r:$RphSdk" `
    "/r:$GtaDir\plugins\LSPD First Response.dll" `
    "/r:$GtaDir\NAudio.dll" "/r:$GtaDir\NAudio.Core.dll" "/r:$GtaDir\NAudio.WinMM.dll" `
    "/out:$OutDll" `
    "$PSScriptRoot\AssemblyInfo.cs" "$PSScriptRoot\Config.cs" "$PSScriptRoot\LocationResolver.cs" "$PSScriptRoot\SidechainDuckingProvider.cs" `
    "$PSScriptRoot\AudioQueueManager.cs" "$PSScriptRoot\TypedEventBus.cs" "$PSScriptRoot\MetricsReporter.cs" `
    "$PSScriptRoot\TransmissionLibrary.cs" "$PSScriptRoot\EmsFireMonitor.cs" "$PSScriptRoot\RadioRealityBinder.cs" "$PSScriptRoot\RadioUnitSpawner.cs" "$PSScriptRoot\RadioArrivalPoint.cs" "$PSScriptRoot\Main.cs"

if ($LASTEXITCODE -ne 0) { throw "Error de compilacion (codigo $LASTEXITCODE)" }
Get-Item -LiteralPath $OutDll | Select-Object FullName, Length, LastWriteTime
