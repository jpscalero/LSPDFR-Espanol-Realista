# Guía de Soporte y Diagnóstico (`SUPPORT.md`)

¿Necesitas ayuda con la instalación, configuración o algún error en juego? Sigue estos 3 pasos para resolverlo rápido:

---

## 1. Ejecuta el Diagnóstico Automático

Abre PowerShell en la carpeta del proyecto (o desde la descarga de `Instalador-Facil`) y ejecuta:

```powershell
.\tools\doctor.ps1
```

*(Si tu GTA V está en otro disco: `.\tools\doctor.ps1 -GtaDir "D:\Juegos\Grand Theft Auto V"`)*

El asistente comprobará automáticamente:
- Presencia de `LSPD First Response.dll`, `RAGEPluginHook.exe` y `NAudio*.dll`.
- `ComunicacionTacticaES.dll` y sus `131` clips `.wav`.
- Scanner base (`STREETS` / `AREAS`) y voces SAPI en español (`es-*`).
- Conteo de entradas en `RagePluginHook.log`.

---

## 2. Consulta la Documentación Antes de Abrir un Issue

- **Guía paso a paso:** [Wiki — Instalación y Requisitos](https://github.com/jpscalero/LSPDFR-Espanol-Realista/wiki/Instalacion-y-Requisitos)
- **Problemas frecuentes (`HTTP 429`, duplicados XML, micrófono `es-ES`):** [Wiki — FAQ](https://github.com/jpscalero/LSPDFR-Espanol-Realista/wiki/Solucion-de-Problemas-FAQ)
- **Informe técnico de errores conocidos:** [`docs/AUDITORIA_Y_CORRECCIONES_v0.2.1.md`](docs/AUDITORIA_Y_CORRECCIONES_v0.2.1.md)

---

## 3. Cómo Abrir un Reporte Útil (y Seguro)

Si el problema persiste, abre un [Bug Report](https://github.com/jpscalero/LSPDFR-Espanol-Realista/issues/new?template=bug_report.md) incluyendo:
1. La salida de `.\tools\doctor.ps1`.
2. La versión exacta descargada (por ejemplo `v0.2.2`) y plataforma (Steam / Epic / Rockstar).
3. Solo las líneas relevantes de `RagePluginHook.log` (busca `[ComunicacionTacticaES]` o `ERROR`), **nunca adjuntes archivos `.ini` ni logs que contengan tus claves API de Gemini o Groq**.
