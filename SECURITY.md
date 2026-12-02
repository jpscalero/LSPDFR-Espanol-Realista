# Política de Seguridad (`SECURITY.md`)

## 1. Alcance y Manejo de Credenciales

Este proyecto interactúa opcionalmente con plugins de terceros que utilizan claves personales de API externas (`DynamicDispatch.ini`, `LSPDFRPartners\Radio\Default\RadioSettings.ini`).

- **Política estricta de cero secretos:** Nunca incluyas claves reales (`GeminiApiKey`, `GroqApiKey`, tokens OAuth o archivos `.log` con rutas personales de sistema) en *Issues*, *Pull Requests* ni commits.
- Toda configuración distribuida en este repositorio vive exclusivamente en [`templates/ini/`](templates/ini/) con marcadores seguros (`TU_CLAVE_GEMINI_AQUI`, `TU_CLAVE_GROQ_AQUI`).
- Cada commit y *Pull Request* es auditado automáticamente mediante [`.github/workflows/ci-audit.yml`](.github/workflows/ci-audit.yml) para bloquear filtraciones de credenciales y rutas privadas.

## 2. Versiones Soportadas

| Versión | Soporte de Seguridad y Parches |
| :--- | :---: |
| `0.2.x` (`main`) | ✅ Activo |
| `< 0.2.0` | ❌ Sin soporte |

## 3. Cómo Reportar un Problema de Seguridad

Si detectas una vulnerabilidad en el código C# ([`src/ComunicacionTacticaES/`](src/ComunicacionTacticaES/)), un riesgo de ejecución arbitraria en los scripts de herramientas ([`tools/`](tools/)) o una exposición accidental de secretos en algún paquete publicado:

1. **No abras un Issue público** con los detalles explotables ni claves expuestas.
2. Utiliza la pestaña privada **Security → Advisories → Report a vulnerability** en GitHub si está disponible, o abre un aviso mínimo solicitando contacto directo al mantenedor (`@jpscalero`) sin adjuntar credenciales ni trazas sensibles.
3. Si publicaste una clave personal por error en un foro o Issue, **revócala inmediatamente** en Google AI Studio / Groq Console antes de reportarlo.
