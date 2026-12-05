# Guía de Contribución (`CONTRIBUTING.md`)

¡Gracias por tu interés en contribuir a **LSPDFR Español Realista**! Este proyecto sigue estándares estrictos de fidelidad policial, neutralidad lingüística e integridad acústica.

---

## 1. Reglas Inquebrantables del Proyecto

1. **Español Neutro y Terminología Policial Precisa:**
   - Evita regionalismos marcados, voseo o vosotros (*"vosotros"*, *"tío"*, *"carné"*, *"salpicadero"* → usa *"licencia de conducir"*, *"tablero"*, *"identificación"*, *"central"*, *"recibido"*).
   - Respeta las equivalencias oficiales registradas en [`docs/TABLA_FONETICA_ES.md`](docs/TABLA_FONETICA_ES.md).
2. **Estándar Acústico Estricto (`0/0/0/0`):**
   - Cualquier script que genere o modifique `.wav` debe preservar `framerate`, canales y `16-bit PCM` (`sw=2`), mantener **RMS `3000–9000`**, pico **`8000–32767`** y silencios inicial/final entre **`4–120 ms`**.
   - Las piezas concatenables intermedias (`*_PIECE`) **nunca** llevan clic PTT ni cola squelch.
3. **Cero Secretos ni Rutas Personales en Commits:**
   - **Nunca** incluyas claves de API (`GeminiApiKey`, `GroqApiKey`, tokens), logs personales con rutas locales ni nombres de usuario de Windows (`C:\Users\<usuario>\...`). Usa variables de entorno (`GTAV_DIR`, `RPH_SDK_DLL`, `PYLIBS_DIR`, `ROTOR_WAV`).
   - **Nunca** subas archivos `.rpf`, `.awc` del juego base ni DLLs propietarias de terceros.

---

## 2. Entorno de Desarrollo Local

```powershell
# 1. Instalar dependencias Python
python -m pip install -r tools/requirements.txt

# 2. Configurar rutas mediante variables de entorno (opcional si usas Steam por defecto)
$env:GTAV_DIR = "C:\Program Files (x86)\Steam\steamapps\common\Grand Theft Auto V"
$env:RPH_SDK_DLL = "ruta\al\RagePluginHook.dll"

# 3. Compilar ComunicacionTacticaES.dll (.NET Framework 4.7.2 x64)
.\src\ComunicacionTacticaES\build.ps1
```

Compatibilidad de sintaxis en C#: el script `build.ps1` usa el compilador `csc.exe` nativo de .NET Framework 4.x (`LangVersion=5` en `.csproj`), por lo que el código en [`src/ComunicacionTacticaES/`](src/ComunicacionTacticaES/) debe mantenerse compatible con **C# 5** (sin *expression-bodied members*, `$""` o `nameof()`).

---

## 3. Verificación Obligatoria Antes de Abrir un Pull Request

Antes de enviar cambios, ejecuta localmente las comprobaciones equivalentes al workflow [`.github/workflows/ci-audit.yml`](.github/workflows/ci-audit.yml) y la batería completa contra tu entorno GTA V si modificaste audio o XMLs:

```powershell
# Compilación sintáctica de todos los scripts Python
python -m compileall -q tools tests

# Pruebas unitarias offline (fonética OTAN/calles, contratos C#5/WAV y síntesis DSP)
python -m unittest discover -s tests -v

# Auditorías integrales contra tu instalación de prueba
python tools/qa/auditoria_integral_final.py
python tools/qa/verificar_realismo_final.py
```

Todo Pull Request debe mantener:
- **`100%`** de pruebas unitarias pasando en `tests/`.
- **`0`** errores en `auditoria_integral_final.py` y **`0/0/0/0`** en `verificar_realismo_final.py`.
- **`0`** claves API ni rutas personales detectadas por el CI.
- Entrada correspondiente bajo `## [Unreleased]` en [`CHANGELOG.md`](CHANGELOG.md).

---

## 4. Política de Versiones

El proyecto sigue [Versionado Semántico](https://semver.org/lang/es/) con tres niveles (detalle completo en [`docs/ROADMAP.md`](docs/ROADMAP.md) § 0.1):

| Nivel | Formato | Uso |
| :--- | :--- | :--- |
| **Parche** | `X.Y.Z` | Corrección o actualización simple, rápida o urgente, publicable en cuanto aparece el error. No ocupa hueco en la hoja de ruta. |
| **Menor** | `X.Y.0` | Actualización algo importante: función, módulo o mejora perceptible sin cambio de arquitectura. |
| **Mayor** | `X.0.0` | Hito super importante: arquitectura nueva, edición LTS o suite final. Reservados a `v1.0.0` y `v2.0.0`. |

Cada release debe llevar la misma versión en `AssemblyInfo.cs`, el `.csproj`, `CHANGELOG.md`, el tag de Git y los ZIP de `dist/`.

Los **parches** tienen presupuesto cerrado: 4–6 h si son simples, 6–10 h si son normales y 10–16 h si son complejos. Si el fallo exige rediseño o más de 16 h, se convierte en la siguiente versión menor. Detalle y desglose en [`docs/ROADMAP.md`](docs/ROADMAP.md) § 0.2.

## 5. Estilo de Commits

Se recomienda seguir [Conventional Commits](https://www.conventionalcommits.org/):
- `feat(audio): añade soporte DSP para unidad portuaria`
- `fix(tactica): corrige detección de bailout en autopistas`
- `docs(roadmap): detalla criterios de aceptación para v0.4.0`
- `localization(callouts): traduce cadenas restantes en xml`
