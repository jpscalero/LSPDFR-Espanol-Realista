# Controles, comandos y flujo de juego

## Teclas configurables

Todas las teclas viven en el `config.json` de su recurso (o en `EcoSystem\DevTools\config.json` para el panel). El valor `"None"` desactiva la tecla. Se muestrean F1–F12 una vez por frame en `LspdfrBridgeImpl.PollKeys()` y cada recurso consume la suya con `IsKeyPressed`.

| Tecla por defecto | Archivo | Clave | Acción |
|---|---|---|---|
| `F6` | `EcoSystem\Resources\EcoStations\config.json` | `quickKey` | Menú de comisaría (`duty`, `locker` con uniformes CNP/UIP/GC/SAMUR, `garage`, etc.). |
| `None` | `EcoSystem\Resources\EcoRadio\config.json` | `toggleKey` | Desactivada por defecto. Usar `eco status <estado>`. |
| `None` | `EcoSystem\Resources\EcoTraffic\config.json` | `toggleKey` | Desactivada por defecto. Usar `eco radar`. |
| `None` | `EcoSystem\Resources\EcoCareer\config.json`, `EcoScene\config.json`, `EcoEvidence\config.json` | `quickKey` | Desactivada para dejar `F7`/`F8` libres. Usar `eco career status`, `eco scene status` y `eco lab`. |
| `F9` | `EcoSystem\DevTools\config.json` | `panelKey` | Abre/cierra el panel EcoDevTools. |
| `F10` | `EcoSystem\Resources\EcoCam\config.json` | `toggleKey` | Bodycam manual on/off. |

No se asignan `E`, `B`, `Y`, `N`, `F`, `J`, `G`, `M` ni `T`.

Ejemplo para desactivar una tecla:

```json
{ "toggleKey": "None" }
```

## Comandos de consola RPH

Se escriben en la consola de RAGE Plugin Hook (sin `/`). `EcoDevTools` también acepta `eco_diag`, `eco_reload <Recurso>` y `eco_panel`.

### Núcleo

| Comando | Resultado |
|---|---|
| `eco diag` / `eco` | Diagnóstico: recursos, suscripciones, memoria, ranking `OnTick` y `OverBudgetCount`. |
| `eco reload <Recurso>` | Recarga en caliente un recurso (descarga, recarga `config.json` y `OnLoad`). |
| `eco panel` | Abre/cierra el panel RAGENativeUI. |
| `eco uniform <cnp\|cnp_gorra\|uip\|gc\|samur\|freemode_m\|freemode_f>` | Cambia el modelo del jugador al uniforme español o a `mp_m_freemode_01` / `mp_f_freemode_01` para EUPMenu (mantiene armas/chaleco). |
| `eco stations <use\|spawn\|uniform\|...>` | Interactúa con puntos de comisaría o equipa uniforme (`eco stations uniform cnp`). |
| `eco windows <down\|up\|toggle\|status>` | Baja/sube la ventanilla del conductor con `ROLL_DOWN_WINDOW`/`ROLL_UP_WINDOW` nativos. Sin tecla dedicada. Config en `ecocore.ini`, sección `[Player]`: `RollDownWindowOnAim=true` baja al apuntar desde dentro y `RollUpWindowDelayMs=1000` la sube al dejar de apuntar. No modifica conducción, físicas, cinturón ni encendido. |
| `eco help` | Lista de subcomandos. |

### Fase 1 — Realismo

| Comando | Resultado |
|---|---|
| `eco status <estado\|código>` | Cambia estado de unidad. Acepta `OffDuty`, `OnDuty`, `Available`, `Busy`, `EnRoute`, `OnScene`, `Code4`, `Panic`, etiquetas (`disponible`, `en ruta`, `ocupado`, `code4`...) y códigos (`10-8`, `10-97`, `10-4`, `10-99`...). |
| `eco plate <matrícula>` | Consulta/genera vehículo y propietario deterministas en `rms_vehicles`; publica `PlateQueriedEvent`. |
| `eco id <documento>` | Consulta/genera ciudadano en `rms_citizens`; publica `IdentityQueriedEvent`. |
| `eco radar` | Enciende/apaga radar y overlay. |
| `eco alpr` | Muestra estado/intervalo/cooldown del ALPR. |
| `eco bac <valor> [sujeto]` | Alcoholemia (`%` en `us_sa`, `mg/L` en `es`); publica `SobrietyTestCompletedEvent`. |
| `eco fst <pass\|fail>` | Prueba de campo (FST). |
| `eco drugtest <positive\|negative>` | Narcotest. |

### Fase 2 — Justicia y SOP

| Comando / endpoint | Resultado |
|---|---|
| `eco booking <documento> <código penal>` | Crea caso pendiente, charges y booking; el veredicto se calcula en segundo plano tras `verdictDelaySeconds`. |
| `eco case <número>` | Consulta un caso de justicia. |
| `eco audit` | (Enrutado al bus) muestra estado de auditoría SOP si el recurso está cargado. |
| `eco rights` | (Enrutado al bus) lectura de derechos. |

### Fase 3 — Forense, bodycam e IA

| Comando | Resultado |
|---|---|
| `eco evidence collect <tipo> <caso> [ubicación]` | Recoge evidencia; tipos: `shell_casing`, `blood_dna`, `gsr_swab`, `narcotics`, `weapon`, `document`, `photo`. Añade cadena de custodia y, si aplica, trabajo de laboratorio. |
| `eco evidence types` | Lista tipos disponibles. |
| `eco lab` | Lista trabajos de laboratorio. |
| `eco cam` | (Enrutado) estado de bodycam; `F10` activa/apaga. |
| `eco voice <orden>` | Orden de despacho ES/EN: `estado 10-8`, `en ruta`, `consulta matrícula ABC123`, `necesito refuerzos`, `código 4`, `officer down`. |
| `eco interrogate <documento> <pregunta>` | Interrogatorio multi-turno (4 fases). |

### Fase 4 — Carrera, escena y callouts

| Comando | Resultado |
|---|---|
| `eco career start` / `end` / `status` / `rest` | Inicia/cierra turno (con briefing de BOLOs, órdenes y flota), muestra estado, reinicia fatiga. |
| `eco career award <puntos> [motivo]` | Concede puntos; puede provocar ascenso (`Cadete → Agente → Oficial 1ª → Detective → Sargento → Teniente`). |
| `eco fleet fuel\|damage <0-100>` / `weapon <nombre>` / `ammo <n>` | Actualiza el estado persistente del vehículo/armamento. |
| `eco scene create <tipo> [zona/ubicación]` | Crea escena; resuelve zona y agencia según el perfil. |
| `eco scene secure [notas]` | Asegura la escena (coloca props por defecto). |
| `eco scene prop <tape\|cone\|flare> <on\|off>` | Coloca/retira props lógicos. |
| `eco scene backup <police\|ems\|fire\|tow\|forensics>` | Solicita refuerzo vía `LspdfrBridge.RequestBackup`. |
| `eco scene clear [resultado]` | Cierra la escena. |
| `eco scene status` | Muestra la escena más reciente. |
| `eco callout` | Lista los 4 callouts y si se registraron en LSPDFR. |

## Flujo de juego recomendado

1. Ponte en servicio en LSPDFR (`10-41`/`OnDuty`).
2. `eco career start` para recibir el briefing del turno.
3. Patrulla: `EcoRadio` y `EcoTraffic` funcionan en segundo plano (`F7`/`F8` desactivadas por defecto; usar `eco status` o `eco radar`); el ALPR avisa de matrículas robadas, BOLOs u órdenes activas. Al apuntar desde el coche baja la ventanilla del conductor; al dejar de apuntar sube tras 1 s (`eco windows` también la controla).
4. Acepta callouts de `EcoCalloutsPack` (BOLO Vehicle, Domestic Disturbance, Suspected DUI, Crime Scene); al aceptar se publica `CalloutStartedEvent` y Radio pasa a `10-97`.
5. En una parada: `eco bac`, `eco fst`, `eco drugtest`; si procede, `eco booking <doc> <código>`.
6. Recoge evidencia: `eco evidence collect shell_casing CASE-1 Calle Mayor`; abre la bodycam con `F10` o deja que se active por sirena/desenfunde/10-99.
7. Cierra el turno con `eco career end` y revisa `EcoSystem\logs\*.log` y `ecocore.db`.

## Cambios de teclas y controles (29-12-2026)

| Mod | Antes | Ahora | Motivo |
|---|---|---|---|
| `ELS.ini` | `Toggle_SECL = 80` (`P`) | `Toggle_SECL = 100` (`NumPad 4`) | `P` abre la pausa de GTA V. `NumPad 4` es la única tecla libre tras reservar `97/98/99` a `ChgPat_*`. |
| `ELS.ini` | `ChgPat_PRML = 73` (`I`) | `ChgPat_PRML = 97` (`NumPad 1`) | `I` es `Ignition` en `PatrolDrive`. |
| `ELS.ini` | `ChgPat_SECL = 73` (`I`) | `ChgPat_SECL = 99` (`NumPad 3`) | `I` es `Ignition` en `PatrolDrive`; sin duplicado con `ChgPat_PRML`. |
| `ELS.ini` | `ChgPat_WRNL = 79` (`O`) | `ChgPat_WRNL = 98` (`NumPad 2`) | `O` es `Seatbelt` en `PatrolDrive`. |
| `ELS.ini` | `ElsTrafCtrlOn = true` | `ElsTrafCtrlOn = false` | Evita que ELS controle el patrullero de tráfico. |
| `Clearance.ini` | `RoadblockKey=118` (`F7`), `PulloverRelocationKey=119` (`F8`) | `RoadblockKey=0`, `PulloverRelocationKey=0` | Desactiva `F7`/`F8` en Clearance (0 = `Keys.None`). |
| `LocalizadorCompuLiteES.ini` | `TeclaRastreoDirecto=F10`, `TeclaMenu=F11` | `TeclaRastreoDirecto=F7`, `TeclaMenu=F12` | `F10` es EcoCam y `F11` queda solo para SAPF. |
| `EcoCareer/EcoScene/EcoEvidence` | `quickKey=F11` | `quickKey=F8` | `F11` queda reservada a SAPF (grúa). |
| `PatrolDrive.ini` | `Toggle=F2`, `SpeedUnit=Mph` | `Toggle=F4`, `SpeedUnit=Kmh` | **Eliminado en la ronda final** (DLL, INI, sonidos e iconos); ya no aplica. |
| `CalloutInterface.ini` | `CalloutMenuKey=F8`, `ForceCalloutKey=F9` | `CalloutMenuKey=F3`, `ForceCalloutKey=F5` | `F8`/`F9` reservadas a EcoTraffic/EcoDevTools. |
| `plugins\EUP\settings.ini` | `MenuToggle=Oemplus` | `MenuToggle=Add` | La tecla `+` del bloque numérico en teclado ES-ES abre EUPMenu. `Oemplus` es la tecla `+` de la fila de números. |
| `plugins\EUP\settings.ini` | `SkipInstallCheck=false`, `SkipDLCCheck=false` | `true`, `true` | Omite las comprobaciones de instalación y DLC de EUPMenu 2.3.0.0. |

### Tabla final de teclas (sin colisiones)

| Tecla | Mod / recurso | Acción |
|---|---|---|
| `F1` | RAGE Plugin Hook | Consola RPH (`ConsoleKey`). |
| `F2` | chillLSCallouts | Menú de callouts (`CalloutMenuKey`). |
| `F3` | CalloutInterface | Menú de llamadas. |
| `F4` | — | Libre (PatrolDrive eliminado). |
| `F5` | CalloutInterface (`LControl` + `F5`) | Forzar callout. |
| `F6` | EcoStations | Menú de comisaría. |
| `F7` | — | Libre (Localizador `TeclaRastreoDirecto=None`; Clearance `RoadblockKey=0`). |
| `F8` | — | Libre (EcoCareer/EcoScene/EcoEvidence `quickKey=None`; Clearance `PulloverRelocationKey=0`). |
| `F9` | EcoDevTools | Panel de desarrollo. |
| `F10` | EcoCam | Bodycam manual. |
| `F11` | SAPF | Grúa/incautación (doble pulsación en tierra junto a un coche). |
| `F12` | LocalizadorCompuLiteES | Menú completo (historial, casos, ajustes). |
| `NumPad 1` / `NumPad 2` / `NumPad 3` / `NumPad 4` | ELS | Cambiar patrón PRML / WRNL / SECL / activar tráfico SECL. |
| `+` (Numpad Add) | EUPMenu | Abrir menú EUP (`MenuToggle=Add`). |
| `K` | SAPF | Interacción con ordenador/silla (`interactionKey=K`; ya no usa `E`). |

`Clearance` no usa `F7` ni `F8` (`0` = sin tecla). `PatrolDrive` está eliminado: no queda ninguna tecla de encendido, cinturón ni crucero. Las ventanillas se controlan con `eco windows` o automáticamente al apuntar (`[Player]` en `ecocore.ini`), sin tecla dedicada. `SAPF` crea `plugins\LSPDFR\SAPF\Config` en el primer arranque; `F11` queda reservada a la grúa.

America/EUP: las teclas de `StopThePed` (`E`), `CompuLite` (`E`) y `Pullover+` (`E`) corresponden a otros plugins y no las usa EcoSystem.

### Comisaría y puertas

- `eco stations calibrate <estación> <tipo>` mueve un punto al lugar del jugador. `<tipo>` admite `duty`, `locker`, `garage`, `evidence`, `interview`, `cells`, `ops`, `office`, `mdt`, `entrance`, `staff` y `garage_spawn`. Guarda una copia `stations.json.bak_*`.
- Las puertas de `stations.json` se registran con `ADD_DOOR_TO_SYSTEM` y un hash propio por puerta (modelo + posición) si el juego no las tiene registradas. Se desbloquean con estado 0 y se restauran al salir.
- `SAPF` necesita **Modo ventana sin bordes** para bodycam y dashcam.
- **Comisarías vanilla**: al acercarse a Sandy Shores (150 m), `LspdfrBridgeImpl` solicita con `REQUEST_IPL` el interior base `v_sheriff` y lo fija en memoria (`PIN_INTERIOR_IN_MEMORY`). Los MLO de Mission Row, Paleto y Del Perro no se tocan. Davis y Vespucci no tienen interior vanilla en el juego base; sus puntos son de exterior (fachada, garaje y ordenador SAPF reales). `EnableMultiplayerMaps` (`ON_ENTER_MP`) sigue activo en `EcoStations`.
- **MLO reparados (ronda final)**: `MloAudit.Repair` puso `useCacheLoader=false` en `MissionRowPD_MLO` y `PaletoSheriff_MLO` para eliminar los avisos `cacheLoaderData_DLC/*_cache_y.dat`; `MloAudit.Validate` pasa en los 3 MLO (`lml/MissionRowPD_MLO`, `lml/PaletoSheriff_MLO`, `lml/DelPerroPD_MLO`). El RPF aplicado y su backup están en `.local/file_tx_backups` (journal `5b4f1789…`).
- **Puntos de estación**: `stations.json` ya no tiene ningún punto `null` ni `needsInGameCalibration: true`. Mission Row usa el centro real de `PH_CORRIDOR03_ROOM` para `interview`; Del Perro reutiliza centros reales de `locker`, `entry` y `cell` (el MLO no tiene salas de pruebas/entrevistas/briefing dedicadas); Mission Row, Paleto y Del Perro tienen `staffPositions` y `ambientVehicles` reales (spawn de garaje).
- **Sandy, Davis y Vespucci**: sin MLO nuevo instalado (no se pudo verificar ninguno gratuito compatible con b3889 sin acceso web). Sandy usa el ancla interior real de `v_sheriff` y coordenadas reales de `stations.xml`/SAPF; Davis y Vespucci usan solo coordenadas reales de exterior (`stations.xml` y ordenador de SAPF). Los puntos interiores comparten coordenadas reales en esos casos; queda pendiente de comprobación visual en partida. `EnableAllInteriors` sigue deshabilitado.
- **ELS**: `ELS/pack_default` se limpió de 47 VCF huérfanos y de `POLICE5.xml` (Sample VCF); quedan los 15 VCF activos. Los 15 usan solo extras azules/ámbar (sin extras rojos) según auditoría del XML. `ELS.asi` 1.05 y `AdvancedHookV.dll` 0.1 no se actualizaron: no hubo acceso web para verificar una versión compatible con b3889. `SirenSetting_Limit_Adjuster` instalado es idéntico al ZIP 2.0.5 de Descargas.
- **Otros**: `SAPF` con `dutyFollowsClock=false`, `interactionKey=K`, `teleportToSeat=true`. `AmbientAICallouts.ini` con retardos 180/300 s (ese INI no permite desactivar `Fighting`/`PrankCall` por separado). `NPCMemory.dll.disabled` sigue desactivado. `RealisticCarDamage` no se activó (sin `install.xml`, reemplaza `handling.meta`/`vehicles.meta` completos y puede romper la flota ES). Los camiones de bomberos de Descargas no se integraron.
- **Pendiente de partida**: la comprobación visual de ventanillas, puertas, interiores, luces ELS y coordenadas de comisaría no se pudo hacer con GTA5.exe/RAGEPluginHook.exe cerrados.
- **`vehicles.meta` de flota**: `ES_Fleet_Lighting` monta `data` como `DataFiles`. `vfs.log` confirma que LML carga `addonDLC:/es_fleet_lighting/data/carvariations.meta` como data file; `vehicles.meta` se carga igual como data file adicional. No se usa `FileReplacement` porque sustituiría el `vehicles.meta` completo del juego.
- **Rendimiento**: `EcoStations` reutiliza buffers y claves de puerta; `EcoTraffic` reduce el escaneo nativo (750 ms), el radar (300 ms), el HUD (500 ms) y limita a 1 búsqueda ALPR por ciclo; `EcoCam` limita disparadores (250 ms) y overlay (500 ms); `EcoEvidence` consulta el laboratorio cada 10 s si no hay trabajos en cola (2 s si los hay).
