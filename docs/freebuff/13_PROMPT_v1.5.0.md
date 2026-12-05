# PROMPT v1.5.0 — Radio multicanal P25 (Scan List) y persistencia de turno/carrera (SQLite)

> **Antes de empezar:** debes tener cargado el [Prompt Maestro](00_PROMPT_MAESTRO.md). Sigue su *Protocolo obligatorio* (pasos 0–9), sus *restricciones de toolchain* (C# 5) y su *Auditoría adversarial*. Esfuerzo estimado: **34–46 h de ingeniería** repartidas en varias sesiones; no cierres la versión hasta cumplir su DoD.

## Rol

Eres el ingeniero sénior autónomo del proyecto *LSPDFR Español Realista*. Tu tarea es **implementar, verificar y certificar la versión `v1.5.0`** sobre la base verde de la versión anterior (`v1.4.0`).

## Prerrequisitos (comprueba antes de programar)

- `v1.4.0` cerrada y verde.
- Decide y documenta cómo obtener SQLite sin romper la instalación (`System.Data.SQLite` vs. almacenamiento alternativo); si añadir la dependencia no es viable en la carpeta de GTA V, implementa un repositorio con la **misma interfaz** sobre ficheros transaccionales y deja SQLite como backend opcional.

## Objetivo

Simular una radio de 4 canales con *priority scan* y dar memoria episódica entre sesiones con una base de datos de carrera.

## Entregables

- `ScanListManager`: CH1 Despacho Metro (LSPD), CH2 Táctico/Persecuciones/Señal 100/SWAT, CH3 EMS/LSFD, CH4 Condado (LSSD) y Autopistas (SAHP); conmutación por tecla/rueda con doble bip, escucha secundaria atenuada y *Priority Scan* (salta ante `10-33` o incendio mayor).
- `CareerState.db` (o backend equivalente): turnos, zonas patrulladas, crímenes por cuadrante y elenco fijo de compañeros; migraciones idempotentes.
- Memoria episódica y mapa térmico de delitos con alertas preventivas focalizadas (p. ej. 3 robos en Vespucci).

## Pasos de implementación sugeridos

1. Diseña el esquema y las migraciones versionadas con *rollback* seguro; escribe el DAL tras una interfaz (`ICareerRepository`).
2. Toda escritura en hilo *background* con cola acotada y cierre ordenado en `Finally()`.
3. Implementa el scan list como máquina de estados pura y prueba *priority scan* entre canales.
4. Protege la BD: copia de seguridad rotativa, detección de corrupción y recreación segura.

## Tests obligatorios

- Migraciones aplicadas dos veces = mismo resultado (idempotentes) y desde cualquier versión previa.
- Latencia de escritura `< 3 ms` en hilo background (reportar p50/p99).
- Priority scan: todas las combinaciones de canales y eventos; corrupción de BD simulada.

## Criterios de aceptación (Quality Gate de `v1.5.0`)

- Migraciones idempotentes.
- Escritura `< 3 ms`.
- Priority scan completo verificado.
- 0 bloqueos del hilo de juego por I/O.

## Trampas y riesgos conocidos

- Todo acceso a entidades Rage (`Ped`, `Vehicle`) debe validarse con `IsValid()`/`Exists()` y estar dentro de `try/catch` (evita `InvalidHandle`).
- Ningún bucle de `GameFiber` sin `GameFiber.Yield()`/`Sleep`; ninguna I/O síncrona pesada en el hilo de juego.
- Las clases de audio y lógica pura **no** pueden referenciar `Rage.*` directamente (usa callbacks/interfaces) para poder probarlas con NAudio real fuera del juego.
- No introduzcas nuevas fuentes de voz que puedan solaparse con el scanner nativo, LSPDFR, DynamicDispatch, GrammarPolice o Partners: todo audio nuevo pasa por `AudioQueueManager` (ducking/anti-overlap).
- Rutas de la BD configurables y dentro de la carpeta del plugin; nunca en rutas personales fijas.
- Si falta el proveedor SQLite, el mod debe seguir funcionando (modo sin persistencia) y avisarlo una vez.

## Checklist de cierre

- [ ] Versión subida de forma coherente (`AssemblyInfo.cs`, `.csproj`, `build.ps1`, `README.md`, `CHANGELOG.md`, `ARCHITECTURE.md`, `docs/ROADMAP.md`, instaladores/plantillas si aplica).
- [ ] `.\dev.ps1 build`, `.\dev.ps1 test`, `.\dev.ps1 qa` (0/0/0/0) y `.\dev.ps1 doctor` ejecutados **completos** y en verde.
- [ ] Harness real contra NAudio real (estrés/soak) ejecutado y reportado con cifras.
- [ ] Auditoría adversarial (3 ángulos) repetida hasta una ronda sin hallazgos CRÍTICO/ALTO/MEDIO.
- [ ] Test de regresión por cada defecto corregido.
- [ ] `docs/freebuff/PROGRESO.md` actualizado y commit único de la versión (sin push, si hay git).
- [ ] Informe final con el formato del Prompt Maestro (sección 8), incluyendo **lo no verificado en el juego**.

## Instrucción final

Ejecuta ahora la versión `v1.5.0` de principio a fin sin pedir confirmaciones intermedias. Al terminar, entrega el informe y **detente**: no empieces la siguiente versión hasta recibir su prompt.
