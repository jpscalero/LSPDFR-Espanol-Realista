param(
    [Parameter(Mandatory = $true)][string]$Tsv,
    [Parameter(Mandatory = $true)][string]$OutDir,
    [string]$Voice = "Microsoft Helena Desktop",
    [int]$Rate = 24000
)

Add-Type -AssemblyName System.Speech

$s = New-Object System.Speech.Synthesis.SpeechSynthesizer
try {
    $s.SelectVoice($Voice)
} catch {
    Write-Error "Voz no disponible: $Voice"
    exit 1
}

$fmt = New-Object System.Speech.AudioFormat.SpeechAudioFormatInfo(
    $Rate,
    [System.Speech.AudioFormat.AudioBitsPerSample]::Sixteen,
    [System.Speech.AudioFormat.AudioChannel]::Mono
)

$lineas = Get-Content -LiteralPath $Tsv -Encoding UTF8
$hechos = 0
foreach ($linea in $lineas) {
    if ([string]::IsNullOrWhiteSpace($linea)) { continue }
    $partes = $linea -split "`t", 2
    if ($partes.Count -lt 2) { continue }
    $id = $partes[0].Trim()
    $texto = $partes[1].Trim()
    if ([string]::IsNullOrWhiteSpace($texto)) { continue }
    $ruta = Join-Path $OutDir ($id + ".wav")
    $s.SetOutputToWaveFile($ruta, $fmt)
    $s.Speak($texto)
    $s.SetOutputToNull()
    $hechos++
}

$s.Dispose()
Write-Output "Renderizadas $hechos lineas."
