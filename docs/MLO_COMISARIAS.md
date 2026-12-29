# Comisarías MLO e integración `EcoStations` (`v5.0.0`)

`EcoStations` (`F6`) proporciona **6 comisarías y cuarteles interactivos** con **12 departamentos reales por dependencia (72 puntos totales)** y gestión automática de **82 puertas físicas** de interiores MLO dentro de GTA V Legacy (`LSPDFR 0.4.9+` · `RPH` · `LML`).

---

## 1. Paquetes MLO instalados y reparados (`build/rpf_audit`)

Los MLO están montados mediante **LML** sin modificar `update.rpf`, y auditados/reparados a nivel binario RPF/YTYP/YMAP con **`build/rpf_audit/`** (`MloAudit.cs` sobre `CodeWalker.Core`):

| Estación | Mod / Autor | Paquete LML (`dlc.rpf`) | Reparaciones técnicas aplicadas |
|---|---|---|---|
| **Mission Row (CNP Centro)** | Community Mission Row PD · SLB2k11 1.2 | `lml/MissionRowPD_MLO` | Validación de `dlc_MRPD`, ajuste de `useCacheLoader=false` para evitar cachés rotas y extracción real de salas `CMloRoomDef`. |
| **Del Perro (PL Oeste)** | Del Perro PD · WolfCustoms 1.3.1 | `lml/DelPerroPD_MLO` | Eliminación de changeset duplicado (`GROUP_MAP_SP`) sobre `dlc_wolf_c_pier_police` y validación completa XML/YTYP/YMAP. |
| **Paleto Bay (Casa Cuartel GC)** | Paleto Bay Extended Interior · matus77 1.4 | `lml/PaletoSheriff_MLO` | Eliminación de `hei_dlc_heist_police.ytyp` y `hei_heist_dlc_police_txd*.ytd` en conflicto, `order=26` y validación limpia sin excepciones. |

Para **Sandy Shores**, `LspdfrBridgeImpl` solicita `REQUEST_IPL "v_sheriff"` y fija el interior en memoria mediante `PIN_INTERIOR_IN_MEMORY` al aproximarse a menos de 140 m.

---

## 2. Puertas físicas desbloqueadas (`ADD_DOOR_TO_SYSTEM`)

En lugar de bloquear pasillos o requerir scripts externos de puertas, `LspdfrBridgeImpl.UpdateStationDoors` registra automáticamente cada puerta configurada en `src/EcoStations/data/stations.json` usando su hash de modelo y coordenadas exactas, y mantiene su estado desbloqueado (`0`) con comprobación periódica eficiente:

| Estación | ID en `stations.json` | Puntos (`12` departamentos) | Puertas desbloqueadas |
|---|---|---:|---:|
| Mission Row Police Station | `lspd-mission-row` | 12 | 65 |
| Del Perro Police Station | `lspd-del-perro` | 12 | 8 |
| Paleto Bay Sheriff's Office | `bcso-paleto` | 12 | 9 |
| Davis Sheriff's Station | `bcso-davis` | 12 | 0 *(exterior + SAPF)* |
| Vespucci Police Station | `lspd-vespucci` | 12 | 0 *(exterior + SAPF)* |
| Sandy Shores Sheriff's Station | `bcso-sandy` | 12 | 0 *(`v_sheriff` + SAPF)* |
| **Total** | **6 dependencias** | **72 puntos** | **82 puertas** |

---

## 3. Los 12 departamentos interactivos (`EcoStations` + `F6`)

Pulsar **`F6`** abre el departamento cercano o el **Hub Unificado de Comisaría** (con navegación completa y opción `← Volver`):

1. **`entrance` (Recepción · ODAC)**: atención ciudadana real (hurto, daños, Viogén, extravío DNI, hallazgo, citación), verificación en `rms_warrants` y emisión de acta HTML5 A4 (`ACT-`).
2. **`duty` (Mostrador de Servicio)**: fichaje de turno en `career_shifts` y cambio de disponibilidad LSPDFR.
3. **`locker` (Vestuario)**: cambio inmediato entre `CNP UPR`, `CNP + Gorra`, `UIP Antidisturbios`, `Guardia Civil USECIC`, `SAMUR-PC` y modos Freemode (`freemode_m` / `freemode_f`) compatibles con `EUPMenu` (`+`), lavado de sangre y chaleco al 100 %.
4. **`armory` (Armería)**: entrega y devolución de 5 lotes reglamentarios con registro de número de serie (`ARM-`) en `station_armory_log`.
5. **`mdt` (Terminal Policial)**: consulta rápida RMS/DGT, BOLOs y enlace directo a `EcoCitations` (`F8`).
6. **`office` (Despacho / Diligencias)**: apertura y seguimiento de expedientes policiales (`EXP-`), antecedentes y citaciones.
7. **`archives` (Archivo)**: lectura y actualización de expedientes abiertos de sesiones anteriores (`police_cases` + `justice_cases`).
8. **`cells` (Calabozos · Art. 520 LECrim)**: reseña física de detenido en celda (`SpawnStationPrisoner`), emisión automática de atestado A4 (`ATD-`) y rondas de inspección.
9. **`interview` (Interrogatorios)**: toma de declaración contrastada con indicios reales de `ev_items` y registro en `case_statements`.
10. **`evidence` (Laboratorio y Custodia)**: procesamiento de pruebas pendientes e informe pericial A4 (`ACT-`).
11. **`ops` (Sala de Operaciones)**: coordinación de Bomberos, SAMUR, Grúa y Forense + parte de relevos A4 (`TRN-`).
12. **`garage` (Garaje y Taller)**: despliegue de 23 modelos españoles en la salida calibrada (`garageSpawn`) + reparación, lavado, repostaje y lunas (`station_fleet_log`).

---

## 4. Calibración y comandos de consola

- `eco stations` — lista estaciones activas y estado de carga.
- `eco stations here` — imprime las coordenadas exactas actuales dentro del MLO.
- `eco stations calibrate <stationId> <pointType|staff|garage_spawn>` — recalibra un punto en `stations.json` creando copia de seguridad automática.
- `eco stations use <pointType>` — activa un departamento por consola.

---

## 5. Verificación automatizada

```powershell
python build/verify_lml_v4.py --gta "C:\Program Files (x86)\Steam\steamapps\common\Grand Theft Auto V"
```

Comprueba automáticamente que no existen puntos con marcador `"auto"` ni `needsInGameCalibration`, valida los XML/RPF de los 3 MLO reparados (`MissionRowPD_MLO`, `DelPerroPD_MLO`, `PaletoSheriff_MLO`) y verifica todas las teclas y recursos de `EcoStations`.
