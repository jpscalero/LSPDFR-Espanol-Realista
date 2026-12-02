param(
    [Parameter(Position = 0)]
    [ValidateSet('help', 'test', 'test-cs', 'test-py', 'build', 'qa', 'doctor', 'package', 'clean')]
    [string]$Task = 'help',
    [string]$Version = '0.2.2'
)

$ErrorActionPreference = 'Stop'
$RepoRoot = $PSScriptRoot
Set-Location $RepoRoot

switch ($Task) {
    'help' {
        Write-Host 'LSPDFR Espanol Realista - Dev CLI (dev.ps1)' -ForegroundColor Cyan
        Write-Host '  .\dev.ps1 test      -> Compila C# + ejecuta 61 aserciones C# + 26+ tests Python + QA GTA V'
        Write-Host '  .\dev.ps1 test-cs   -> Compila y ejecuta solo las pruebas unitarias C# (csc.exe x64)'
        Write-Host '  .\dev.ps1 test-py   -> Compila sintacticamente tools/tests y ejecuta unittest'
        Write-Host '  .\dev.ps1 build     -> Compila ComunicacionTacticaES.dll hacia .\dist\'
        Write-Host '  .\dev.ps1 qa        -> Ejecuta auditoria_integral_final.py y verificar_realismo_final.py'
        Write-Host '  .\dev.ps1 doctor    -> Ejecuta diagnostico completo de la instalacion GTA V'
        Write-Host '  .\dev.ps1 package   -> Empaqueta ZIPs de Release (DLL+Audio, XMLs, Instalador) + SHA256SUMS.txt'
        Write-Host '  .\dev.ps1 clean     -> Elimina __pycache__, dist/*.tmp y temporales'
    }
    'test' {
        & (Join-Path $RepoRoot 'tools\qa\run_all_checks.ps1')
    }
    'test-cs' {
        & (Join-Path $RepoRoot 'tests\csharp\run_csharp_tests.ps1')
    }
    'test-py' {
        python -m compileall -f -q tools tests
        if ($LASTEXITCODE -ne 0) { throw "compileall fallo" }
        python -m unittest discover -s tests -v
        if ($LASTEXITCODE -ne 0) { throw "unittest fallo" }
    }
    'build' {
        & (Join-Path $RepoRoot 'src\ComunicacionTacticaES\build.ps1')
    }
    'qa' {
        python (Join-Path $RepoRoot 'tools\qa\auditoria_integral_final.py')
        if ($LASTEXITCODE -ne 0) { throw "auditoria_integral_final fallo" }
        python (Join-Path $RepoRoot 'tools\qa\verificar_realismo_final.py')
        if ($LASTEXITCODE -ne 0) { throw "verificar_realismo_final fallo" }
    }
    'doctor' {
        & (Join-Path $RepoRoot 'tools\doctor.ps1')
    }
    'package' {
        & (Join-Path $RepoRoot 'src\ComunicacionTacticaES\build.ps1')
        $env:PKG_VERSION = $Version
        @'
import hashlib, os, re, zipfile

REPO_DIR = os.getcwd()
DIST_DIR = os.path.join(REPO_DIR, "dist")
VER = os.environ.get("PKG_VERSION", "0.2.2")
GTA = os.environ.get("GTAV_DIR", r"C:\Program Files (x86)\Steam\steamapps\common\Grand Theft Auto V")
LSPDFR = os.path.join(GTA, "plugins", "LSPDFR")
os.makedirs(DIST_DIR, exist_ok=True)

zip1 = f"ComunicacionTacticaES-v{VER}-win64.zip"
zip2 = f"Localization-XML-Configs-v{VER}.zip"
zip3 = f"Instalador-Facil-LSPDFR-Espanol-v{VER}.zip"

dll_src = os.path.join(DIST_DIR, "ComunicacionTacticaES.dll")
ini_src = os.path.join(REPO_DIR, "src", "ComunicacionTacticaES", "ComunicacionTacticaES.ini")
audio_src_dir = os.path.join(LSPDFR, "ComunicacionTacticaES", "Audio")
wavs = sorted(f for f in os.listdir(audio_src_dir) if f.lower().endswith(".wav"))
assert len(wavs) == 131, f"Se esperaban 131 WAVs, encontrados {len(wavs)}"

with zipfile.ZipFile(os.path.join(DIST_DIR, zip1), "w", compression=zipfile.ZIP_DEFLATED, compresslevel=6) as zf:
    zf.write(dll_src, "plugins/LSPDFR/ComunicacionTacticaES.dll")
    zf.write(ini_src, "plugins/LSPDFR/ComunicacionTacticaES.ini")
    for w in wavs:
        zf.write(os.path.join(audio_src_dir, w), f"plugins/LSPDFR/ComunicacionTacticaES/Audio/{w}")
    zf.writestr("LEEME_INSTALACION.txt", f"ComunicacionTacticaES v{VER} (DLL + 131 WAVs).\r\nExtrae 'plugins' en tu carpeta raiz de GTA V.\r\n".encode("utf-8"))

rel_files = [
    r"PolicingRedefined\PatDownItems.xml", r"PolicingRedefined\VehicleSearchItems.xml",
    r"PolicingRedefined\Questions.xml", r"PolicingRedefined\TrafficStopQuestions.xml",
    r"PolicingRedefined\Loadouts.xml", r"PolicingRedefined\Backup\SpecialUnits.xml",
    r"PolicingRedefined\Backup\CustomUnitNames.xml", r"NPCIXML\Responses.xml",
    r"NPCIXML\UserResponses.xml", r"StopThePed\PedAnswers.xml",
    r"StopThePed\TrafficStopQuestions.xml", r"UltimateBackup\SpecialUnits.xml",
    r"GrammarPolice\interface\es-ES.xml", r"CompuLite\Charges.xml",
    r"CompuLite\Citations.xml", r"ChillLSCallouts\Languages\DeadBodyFound\DeadBodyFound_es.xml",
    r"ChillLSCallouts\Languages\ChillLS_Callouts_es.xml", r"DynamicDispatch\DD_SpeechHints.txt",
]
for fn in (
    "Abbreviations.xml", "Banter.xml", "Callsigns.xml", "Commands.xml", "Conversations.xml",
    "DispatchCommands.xml", "DispatchPhrases.xml", "PartnerSimpleCommands.xml",
    "PlayerRadioChecks.xml", "PoliceCodes.xml",
):
    rel_files.append(os.path.join("LSPDFRPartners", "Radio", "Custom", fn))
for folder in (os.path.join(LSPDFR, "686Callouts", "Translations", "es"), os.path.join(LSPDFR, "GrammarPolice", "grammar", "es-ES", "default")):
    for root, _, files in os.walk(folder):
        for fn in sorted(files):
            if fn.endswith(".xml"):
                rel_files.append(os.path.relpath(os.path.join(root, fn), LSPDFR))

secret_re = re.compile(r"(AIza[0-9A-Za-z_-]{20,}|gsk_[0-9A-Za-z]{20,}|ghp_[0-9A-Za-z]{20,}|AQ\.Ab[0-9A-Za-z_-]{15,})")
user_re = re.compile(r"[A-Za-z]:[/\\]Users[/\\](?!TuUsuario|YourUser|Public|Default|<)[A-Za-z0-9._-]+", re.I)

with zipfile.ZipFile(os.path.join(DIST_DIR, zip2), "w", compression=zipfile.ZIP_DEFLATED, compresslevel=6) as zf:
    for rel in sorted(set(rel_files)):
        src = os.path.join(LSPDFR, rel)
        txt = open(src, encoding="utf-8-sig", errors="ignore").read()
        assert not secret_re.search(txt) and not user_re.search(txt)
        zf.write(src, "plugins/LSPDFR/" + rel.replace("\\", "/"))
    tmpl_dir = os.path.join(REPO_DIR, "templates", "ini")
    for fn in sorted(os.listdir(tmpl_dir)):
        if fn.endswith(".example.ini"):
            zf.write(os.path.join(tmpl_dir, fn), f"templates/ini/{fn}")

with zipfile.ZipFile(os.path.join(DIST_DIR, zip3), "w", compression=zipfile.ZIP_DEFLATED, compresslevel=6) as zf:
    for fn in ("Instalar-Facil.bat", "Instalar-LSPDFR-Espanol-Realista.ps1", "Desinstalar-Facil.bat", "Desinstalar-y-Restaurar.ps1"):
        zf.write(os.path.join(REPO_DIR, "installers", fn), fn)
    zf.write(os.path.join(REPO_DIR, "tools", "doctor.ps1"), "doctor.ps1")
    zf.writestr(
        "LEEME_PRIMERO.txt",
        (
            f"Instalador Facil v{VER} - LSPDFR Espanol Realista\r\n"
            "====================================================\r\n"
            "1. Haz doble clic en 'Instalar-Facil.bat'.\r\n"
            "2. El asistente detectara GTA V, hara backup automatico, descargara la ultima Release\r\n"
            "   verificada por SHA-256 (o usara tus ZIP si estan en esta misma carpeta) y configurara tu indicativo.\r\n"
            "3. Para revertir en cualquier momento: doble clic en 'Desinstalar-Facil.bat'.\r\n"
        ).encode("utf-8"),
    )

lines = []
for fn in (zip1, zip2, zip3):
    p = os.path.join(DIST_DIR, fn)
    h = hashlib.sha256(open(p, "rb").read()).hexdigest()
    lines.append(f"{h}  {fn}")
    print(f"{fn}: {os.path.getsize(p)} B | sha256={h}")
open(os.path.join(DIST_DIR, "SHA256SUMS.txt"), "w", encoding="utf-8", newline="\n").write("\n".join(lines) + "\n")
'@ | python -
    }
    'clean' {
        Get-ChildItem -Path tools, tests -Filter '__pycache__' -Recurse -Directory -ErrorAction SilentlyContinue | Remove-Item -Recurse -Force
        Write-Host 'Limpieza completada.' -ForegroundColor Green
    }
}
