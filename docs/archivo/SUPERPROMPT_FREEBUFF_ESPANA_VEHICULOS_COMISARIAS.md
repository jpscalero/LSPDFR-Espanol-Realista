# SUPER PROMPT PARA FREEBUFF — AUDITORÍA Y CORRECCIÓN TOTAL DE COMISARÍAS (`EcoStations` + `LML`) E INFRAESTRUCTURA DE VEHÍCULOS/EMERGENCIAS DE ESPAÑA

**Fecha:** 2026-12-28
**Rutas:**
- Repo `EcoSystem`: `C:\Users\jpsca\Desktop\freebuff\MODS\GTA V\LSPDFR`
- GTA V Legacy: `C:\Program Files (x86)\Steam\steamapps\common\Grand Theft Auto V`

---

## 0. REGLAS INNEGOCIABLES

1. **NO borres ni sobrescribas** `ecocore.db`, `lspdfr\audio\scanner\`, `ComunicacionTacticaES\Audio\`, `StopThePed\Audio\`, `audio\voices_es_es*`, ni `CharlaLSAI.dll.disabled`.
2. **NO intentes saltarte CAPTCHAs / anti-bot** ni descargar mods de forma ilegal o automatizada si una página exige acción manual del usuario. **Crea el catálogo de descarga manual + la carpeta `spanish_mods_inbox\` + el instalador LML automático** para que el usuario solo tenga que soltar los archivos `.zip`/`.rar` descargados.
3. **NO uses `mods\` ni modifiques `update.rpf` base** (no hay `OpenIV.asi` instalado; toda la instalación actual funciona con **LML**). Todo vehículo/retextura/interior/EUP debe ir por **LML** (`lml\<Pack>\` + `lml\mods.xml`) y backups previos.
4. **NO pongas mods de pago** ni Enhanced-only. **NO mezcles dos MLOs que editen el interior de Mission Row PD.**
5. **NO borres packs de `lml\` sin backup/autorización:** solo **desactiva** (`<Enabled>false</Enabled>`) tras guardar copia de `lml\mods.xml`, o documenta exactamente cuánto ocupan.
6. **NO inventes nombres de modelos (`<Vehicle>`) que no estén instalados** en `lml\` o vanilla; toda plantilla XML española debe validar `IsModelAvailable` o caer a vanilla (`police`, `police2`, `policeb`, `polmav`, `ambulance`, `firetruk`, `towtruck`, `romero`).
7. **NO cierres GTA V a la fuerza.** Verifica `GTA5.exe` cerrado antes de editar archivos del juego. NO hagas `git push`. NO reintroduzcas `EcoMDT.Web`. `EcoCore.API` sin RAGE/LSPDFR/NAudio.

---

## 1. HALLAZGOS REALES VERIFICADOS EN DISCO (CORREGIR TODOS)

Estos **8 problemas** fueron confirmados directamente en el equipo (2026-12-28):

| ID | Sev. | Archivo / Ubicación | Problema exacto |
|---|---|---|---|
| **ST-01** | **Alta** | `plugins\LSPDFR\EcoSystem\Resources\EcoStations\config.json` vs `src\EcoStations\config.json` | El live sigue en **`"quickKey": "F7"`** (pisa a `EcoRadio` `F7`!), confirmado por `EcoStations.log`: `EcoStations ready (3 estación(es), tecla F7).` El repo ya tiene `"F6"`. |
| **ST-02** | **Alta** | `src\EcoStations\data\stations.json:19` (y live) | **Del Perro PD está `6,2 m` flotando en el aire:** tiene `-1625.71, -996.89, z=19.32` (copiado por error de Vespucci PD). En `lspdfr\data\stations.xml:118`, Del Perro está en **`-1632.15, -1015.55, z=13.13`**. El punto `duty` es inalcanzable a pie. |
| **ST-03** | **Alta** | `lspdfr\data\stations.xml:17` | **Garaje de Mission Row PD enterrado a `Z = -200`:** `<!-- SAPF: garage disabled --><GaragePosition>434.0721f, -1014.013f, -200f; 90f</GaragePosition>`. Original era `434.0721f, -1014.013f, 28.7524f; 90f`. (Ojo: comprobar si choca con el MLO de SLB2k11 antes de restaurar, o reubicarlo a la rampa/patio exterior del MLO.) |
| **ST-04** | **Alta** | `src\EcoStations\EcoStationsResource.cs:228-250` + `data\stations.json` | **Comisarías "de cartón":** solo tienen **`1` punto** (`duty`) por comisaría, **0** blips, **0** marcadores 3D, **0** NPCs/vida ambiental, y pulsar la tecla **solo** inserta en `station_interactions` y muestra una notificación. No ejecuta turno, vestuario, garaje, pruebas, interrogatorio, celdas ni centro de operaciones. |
| **ST-05** | **Media** | `lml\mods.xml` vs carpetas en `lml\` | Existen 4 carpetas en `lml\` que **NO figuran** en `lml\mods.xml`: `LivelyWorld` (`11,8 MB`), `NextGenEuphoria` (`0,2 MB`), `RealisticCarDamage` (`8,7 MB`) y `RealisticLawEnforcement` (`combatbehaviour.meta`). Auditar `ModManager.log` y `vfs.log` para confirmar si LML las carga realmente o las ignora, y dejarlo explícito. |
| **ST-06** | **Media** | `vfs.log:22052, 22383, 22827, 23009` | Avisos reales de archivos ausentes: `dlc_MRPD:/x64/data/cacheLoaderData_DLC/mrpd_361394825_cache_y.dat`, `dlc_paletopd:/x64/data/cacheLoaderData_DLC/paletopd_2072559191_cache_y.dat`, y typo `dlc_JedLSPD:/data/carraddonContentUnlocks.meta`. Auditar en los `install.xml` / `content.xml` si son benignos o afectan oclusión/cargas. |
| **ST-07** | **Media** | `lml\` + `ELS\pack_default\` + `lspdfr\data\agency.xml` | **100 % EE.UU., 0 % España:** los 3 MLOs (`MissionRowPD_MLO` 22,7 MB, `DelPerroPD_MLO` 6,8 MB, `PaletoSheriff_MLO` 15,2 MB), `EUP_L&O_Public` (949,5 MB), los packs policiales (`JedLSPD` 906,3 MB, `Preston_LSPD_Reflective` 539 MB off, `ArteX_LSPD` 439,6 MB off, `rabbitghost22charger` 125,5 MB, `WecanX_2026_F250` 64,5 MB, `WecanX_2026_Charger` 31,5 MB) y los 49 XMLs de `ELS\pack_default\` son estadounidenses. |
| **ST-08** | **Baja** | `lml\GL_*` + `SirenSettings.log` | 4 packs de hiperdeportivos (`GL_M3AdroDrag` 63 MB, `GL_RS7` 38,9 MB, `GL_Agera` 29,8 MB, `GL_Gemera` 21,4 MB = **153,1 MB**) consumen IDs de sirena (`213–216`). Documentar y ofrecer desactivación limpia en `mods.xml` (sin borrar) junto con `ArteX_LSPD`/`Preston_LSPD_Reflective` (ya off). |

---

## 2. FASE 1 — CORRECCIÓN INTEGRAL DE COMISARÍAS (`EcoStations` v2 + `stations.xml` + `LML`)

1. **Arreglar los fallos inmediatos en disco y repo:**
   - Actualiza `plugins\LSPDFR\EcoSystem\Resources\EcoStations\config.json` (con backup) de `"F7"` → **`"F6"`** (sin colisión con `EcoRadio` `F7` ni `CharlaLSAI` `LAlt+T`).
   - En `src\EcoStations\data\stations.json` (y en el despliegue si existe live): corrige **Del Perro PD** a la altura real (`z` alineado a `stations.xml`: `13.13`, NO `19.32`!).
   - Revisa `lspdfr\data\stations.xml:17`: documenta si `GaragePosition` de Mission Row (`-200f`) debe restaurarse a `28.7524f` o ubicarse en el acceso exterior del MLO SLB2k11 (haz backup `stations.xml.bak_pre_eco` antes de editar!). **Marca claramente** cualquier coordenada interior estimada como `"needsInGameCalibration": true` y ofrece el comando **`eco stations calibrate <stationId> <pointType>`** que toma la posición exacta actual del jugador y actualiza `stations.json` (con backup automático!).
   - Audita `ModManager.log` y `vfs.log` sobre `LivelyWorld`, `NextGenEuphoria`, `RealisticCarDamage`, `RealisticLawEnforcement` (ST-05) y sobre los `WARN` `cache_y.dat` / `carraddonContentUnlocks.meta` (ST-06). Repórtalo con exactitud (sin inventar arreglos binarios dentro de `.rpf`).
2. **Convertir `EcoStations` en comisarías VIVAS y funcionales (estilo FiveM):**
   - Amplía `src\EcoStations\data\stations.json` para **Mission Row PD**, **Del Perro PD**, **Paleto Bay Sheriff's Office**, **Davis Sheriff's Station**, **Vespucci PD** y **Sandy Shores Sheriff's Office** con puntos diferenciados (los que no tengan MLO interior usan fachada/garaje/patio exterior real de `stations.xml` sin meterse bajo el mapa):
     - `duty` (entrar/salir de servicio + inicio/fin turno en `EcoCareer`)
     - `locker` (acceso rápido a uniforme/equipamiento / notificación EUP + chaleco/armas vía bridge seguro si procede)
     - `garage` (abre selector o comando `eco stations spawn <modelo>` con flota validada por `IsModelAvailable` y limpieza al cambiar de vehículo; **no** spawnea encima del jugador ni rompe si falta el modelo!)
     - `evidence` (resumen real de pruebas pendientes y cadena de custodia leyendo `ev_items` en SQLite con SQL parametrizado)
     - `interview` (inicia/continúa interrogatorio vía evento a `EcoVoiceAI` o guía rápida de `eco voice`)
     - `cells` (resumen de detenidos/casos activos en `justice_cases` / `rms_*` y registro de ingreso en custodia)
     - `ops` (sala de mando: lista incidentes abiertos de `EcoEmergencyDispatch` y permite despachar/cancelar `fire`, `ems`, `tow`, `forensics` vía `EventBus`)
     - `office` (informe de turno: horas, detenciones, ascensos y fatiga de `EcoCareer` + `PatrolStats`)
   - **Blips, marcadores y vida ambiental en comisaría (opcional por `config.json`, bajo presupuesto `< 2 ms`):**
     - `showBlips: true` (blips de comisaría con nombre/agencia si `LspdfrBridge` lo soporta; añade métodos seguros `CreateBlip`/`RemoveBlip`/`SpawnStationPed` en `ILspdfrBridge` — sin RAGE en `EcoCore.API`!).
     - `ambientStaff: true` con tope estricto (`maxAmbientPeds: 6`, `maxAmbientVehicles: 4` cerca de la comisaría donde está el jugador, radio de streaming `120 m`, limpieza total en `OnUnload()` y al alejarse `> 160 m`). Peds de recepción / agentes en patio con `IsPersistent = true` y escenarios estáticos (libreta/portapapeles/guardia) que **NO** salgan huyendo al menor ruido ni saturen el mapa.
   - **Soporte bilingüe de agencias (`stationLocale: "es_es"` o `"us_sa"`):** en `es_es` etiqueta Mission Row como **Comisaría CNP (Distrito Centro)**, Del Perro como **Comisaría Policía Local / Distrito Oeste**, Paleto Bay como **Casa Cuartel Guardia Civil (Puesto Norte)**, Sandy Shores como **Puesto Guardia Civil (Sierra / ATGC)**, Davis como **Comisaría CNP (Distrito Sur)**. (Cambiando `stationLocale` vuelven los nombres `LSPD/BCSO/SAHP` al instante.)
   - **Cero acoplamiento directo:** `EcoStations` solo habla por `EventBus` y SQLite de lectura/tabla propia `station_interactions` / `station_custody_log`.

---

## 3. FASE 2 — INFRAESTRUCTURA COMPLETA DE VEHÍCULOS Y EMERGENCIAS DE ESPAÑA (GRATIS, VÍA LML)

1. **Crea la carpeta de entrada** `C:\Users\jpsca\Desktop\freebuff\MODS\GTA V\LSPDFR\spanish_mods_inbox\` con subcarpetas:
   - `01_CNP_PoliciaNacional\`
   - `02_GuardiaCivil\`
   - `03_PoliciaLocal_Autonomica\`
   - `04_Bomberos\`
   - `05_Sanitarios_SAMUR_SUMMA\`
   - `06_Gruas_Asistencia\`
   - `07_Funeraria_Forense\`
   - `08_EUP_Uniformes\`
   - `09_Sirenas_AS320\`
   - `10_Comisarias_Retexturas\`
2. **Crea `docs\CATALOGO_MODS_ESPANA_DESCARGA.md`** (gratuito, GTA V Legacy, sin inventar URLs ni prometer builds no verificados): incluye tabla por categoría con **nombre exacto, autor, plataforma (`gta5-mods.com` / `lcpdfr.com`), tipo (ELS / Non-ELS / Audio / EUP / Mapa), ruta `inbox` destino y advertencias de instalación** basándote en los mods reales investigados:
   - **Policía Nacional (CNP):** Citroën C4 Picasso Z [ELS], Seat Altea XL Z [ELS], Hyundai Kona CNP [ELS], Citroën Jumpy UPR [ELS], BMW RT1200 UPR (`CNPjesus`), EC135 CNP / SMA (`CNPjesus`).
   - **Guardia Civil:** Pack Nissan Pathfinder GC [ELS, Replace/Add-On], Toyota LandCruiser Prado GC [ELS], Seat León USECIC [ELS], Opel Insignia GC Tráfico [ELS], BMW R1200RT GC Tráfico (`juanmmt12Spain`), Pack Yamaha FJR & Ford Mondeo GC Tráfico (`juanmmt12Spain`), EC-145 Guardia Civil (`Mods112`).
   - **Policía Local / Municipal / DGT:** Guàrdia Urbana de Barcelona (Skoda Octavia / Ford Mondeo / Toyota Prius / Sprinter), Policía Municipal de Madrid, DGT (Opel Zafira / Vivaro), Policía Local Galicia/Albacete/Valladolid.
   - **Bomberos (Madrid / Consorcios):** Mercedes-Benz Atego Bomba Urbana Pesada (BUP) [ELS + script], Mercedes-Benz Atego Camión Escalera (Metz/Magirus), Land Rover Bomberos de Madrid.
   - **Sanitarios (SAMUR / SUMMA 112):** Pack ADD-ON SAMUR Madrid V4 (Mercedes Sprinter, Porsche Cayenne VIR, BMW X5), Ambulancia Mercedes Sprinter SAMUR [ELS], Mercedes Sprinter SUMMA 112 UVI Móvil, Helicóptero SUMMA 112 (`Minimuh`).
   - **Grúas / Asistencia:** Grúa asistencia en carretera Mapfre España (`jhonnyecija`), Pack de Grúas Mapfre (`Alexbello3` / `F5544`).
   - **Funeraria / Forense:** sin packs españoles específicos abundantes en `gta5-mods.com` → usar `romero` / `speedo` (o furgón neutro con librea discreta).
   - **Uniformes EUP:** `Uniform - Policía Nacional UPR - CNP` y `Woman` (`CNPjesus`), `Uniforme UIP` (`juanmmt12Spain`), `Uniform GEO - CNP`, `USECIC / GRS Guardia Civil`, `Uniform - Protección Civil - SAMUR` (`CNPjesus`), `Policía Municipal de Madrid` EUP (`Jaimenunez10`).
   - **Sirenas reales de España (Federal Signal Vama AS-320):** *European Federal Signal Vama AS-320 siren* (`baciu007`, `gta5-mods.com`) y *AS-320 Sirena España // Guardia Civil, Policía Local, Bomberos, Ambulancias* (`maxter paradise`, `lcpdfr.com`).
   - **Comisarías / Cuarteles españoles (retexturas compatibles, advertir NO pisar MLOs interiores):** *Comisarias de Policia Nacional Española (CNP-DGP)* (`gta5-mods.com`) y *Casas cuartel de la Guardia Civil + bandera de España 2.0* (`gta5-mods.com`).
   - *(Para cada entrada donde no hayas comprobado el enlace directo hoy, escribe la búsqueda exacta en `gta5-mods.com` / `lcpdfr.com` en vez de inventar una URL.)*
3. **Crea el instalador automático `build\install_spanish_pack.ps1`** (idempotente, `-DryRun` por defecto para revisar antes de aplicar, `-Backup:$true`, **verifica `GTA5.exe` cerrado**):
   - Escanea `spanish_mods_inbox\` (admite `.zip` y carpetas ya descomprimidas; si detecta `.rar`/`.7z` sin `7z.exe`, avisa claramente).
   - Clasifica `.yft`/`.ytd`/`.meta`/`dlc.rpf` → estructura limpia en `lml\ES_<Nombre>\` con `install.xml` válido y entrada en `lml\mods.xml` (con backup `mods.xml.bak_es_<timestamp>`).
   - Copia automáticamente cualquier `.xml` VCF de ELS → `ELS\pack_default\` (backup si ya existe) y **avisa** de colisiones de nombre (`POLICE.xml`, etc.) o de `SirenSetting` duplicados.
   - **NO** instala a ciegas archivos `.awc`/`.rpf` de sirenas que requieran sustituir `resident.rpf` del juego base: los separa en `_manual_openiv_o_lml\` con instrucciones claras para usar LML `replace/` y **nunca** dañar el audio original!
   - **NO** instala automáticamente retexturas de comisarías que choquen con `MissionRowPD_MLO`, `DelPerroPD_MLO` o `PaletoSheriff_MLO` sin pasar `-AllowStationRetexture`.
   - Permite `-DisableUSPacks` (opcional) para poner `<Enabled>false</Enabled>` en `JedLSPD`, `rabbitghost22charger`, `WecanX_2026_Charger`, `WecanX_2026_F250`, `GL_*`, **sin borrar ningún archivo** y con rollback en 1 línea restaurando `mods.xml.bak_es_*`.
4. **Crea generador y plantillas XML españolas para LSPDFR + UltimateBackup** (`config\agencies_es\` + `build\apply_spanish_agencies.ps1` con `-DryRun` y `-Backup:$true`):
   - Plantillas declarativas para: `agency.es.xml` (CNP `lspd`, Guardia Civil `lssd`/`sahp`, UIP/GEO `lspd_swat`/`noose`, Policía Local, Bomberos `lsfd_fire`, SAMUR/SUMMA `lsfd`, Cóndor/Cuco `lspd_asu`/`noose_asu`), `DefaultRegions.es.xml`, `CustomRegions.es.xml`, `SpecialUnits.es.xml`, `duty_selection.es.xml`.
   - **Regla de oro:** el script **detecta qué modelos reales están instalados en `lml\`** (leyendo nombres de `.yft` / `vehicles.meta`) y **sustituye automáticamente cualquier modelo no instalado por su fallback vanilla** (`police`, `police2`, `police3`, `policeb`, `polmav`, `ambulance`, `firetruk`, `policet`, `fbi`, `fbi2`). Así el juego **jamás** intenta spawnear un modelo inexistente ni crashea!
   - Añade también la lista de modelos españoles a `EcoEmergencyDispatch\config.json` (`fireModels`, `emsModels`, `towModels`, `forensicsModels`) con fallback a vanilla (`firetruk`, `ambulance`, `towtruck`, `towtruck2`, `flatbed`, `romero`, `speedo`).
5. **Revisa `build\deploy.ps1`:** asegura que despliegue `EcoStations.dll`, `config.json` (solo creando si falta o actualizando `F7 → F6` con backup si el usuario mantiene el default viejo), `data\stations.json` (sin perder calibraciones del usuario), `config\agencies_es\`, etc.

---

## 4. FASE 3 — TESTS, COMPILACIÓN, COMMIT Y DESPLIEGUE SEGURO

1. **Tests xUnit nuevos** (`tests\EcoCore.Tests\StationsAndSpanishFleetTests.cs`):
   - Valida **todas** las coordenadas de `src\EcoStations\data\stations.json` (Del Perro `z` en `[10, 17]`, NO `19.32`!; ninguna coordenada `0,0,0` ni `NaN`; Mission Row y Paleto con múltiples puntos `duty`/`locker`/`garage`/`evidence`/`interview`/`cells`/`ops`/`office`).
   - Valida acciones funcionales de `EcoStations` (interacción `duty` cambia/publica evento, `ops` consulta `emergency_incidents`, `evidence` consulta `ev_items`, `cells` consulta `justice_cases`, `garage` usa `IsModelAvailable` antes de spawnear, `OnUnload` limpia blips y peds ambientales).
   - Valida `calibrate` (actualiza coordenada del punto en memoria/disco temporal y crea backup).
   - Valida `agency.es.xml` / mapeo con fallback vanilla (ningún XML queda con un modelo ausente).
2. **Compila `EcoSystem.sln` en Debug y Release** (`0` errores, `0` avisos) y ejecuta **todos** los tests xUnit en Debug y Release.
3. **Parser PowerShell OK** en `build\deploy.ps1`, `build\validate_scripts.ps1`, `build\install_spanish_pack.ps1` y `build\apply_spanish_agencies.ps1`.
4. **Prueba `-DryRun` de `install_spanish_pack.ps1` y `apply_spanish_agencies.ps1`** confirmando salida limpia y `0` escrituras destructivas.
5. **Git:** verifica 0 binarios/WAV/ONNX/DB en `git ls-files` y crea **commit limpio**.
6. **Despliegue seguro** (solo si `GTA5.exe` NO está en ejecución):
   - Ejecuta `build\deploy.ps1 -Backup:$true`.
   - Aplica (con backup) los fixes inmediatos ST-01 (`F7 → F6` en `EcoStations\config.json` live), ST-02 (`Del Perro` en `EcoStations\data\stations.json` live), y deja documentado ST-03 (`stations.xml:17` restaurado o pendiente de calibrar dentro del MLO SLB2k11 — **no** adivinar si tapa la rampa!).
   - NO actives `-DisableUSPacks` todavía hasta que el usuario haya soltado packs españoles en `spanish_mods_inbox\`, para no dejar el juego sin coches de policía custom.

---

## 5. INFORME FINAL EXIGIDO

1. Tabla de estado ST-01..ST-08 (✅/⚠️/❌) con `archivo:línea`.
2. Resultado real de la auditoría de `ModManager.log` y `vfs.log` sobre `LivelyWorld`, `NextGenEuphoria`, `RealisticCarDamage`, `RealisticLawEnforcement`, `cache_y.dat` y `JedLSPD`.
3. Inventario de puntos por comisaría en `stations.json` (marcando cuáles están verificados contra `stations.xml` y cuáles requieren `eco stations calibrate` dentro de GTA V).
4. Estado de `spanish_mods_inbox\`, `docs\CATALOGO_MODS_ESPANA_DESCARGA.md`, `install_spanish_pack.ps1 -DryRun` y `apply_spanish_agencies.ps1 -DryRun`.
5. Salida resumida real de Debug, Release, xUnit Debug/Release y parsers PowerShell.
6. Hash del commit Git, rutas de backups creados y **comandos exactos de 1 línea** para:
   - Instalar los mods españoles cuando el usuario los meta en `spanish_mods_inbox\`.
   - Aplicar `agency.es.xml` / `DefaultRegions.es.xml`.
   - Desactivar los packs US (`JedLSPD`, `WecanX`, `rabbitghost`, `GL_*`) y hacer rollback si hiciera falta.
7. Lista honesta de lo que requiere comprobación visual dentro de GTA V (ubicación exacta de interiores MLO, rampa de garaje de Mission Row, spawns de vehículos españoles reales y calibración de `eco stations calibrate`).
