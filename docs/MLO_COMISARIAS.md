# Comisarias MLO e integracion EcoStations

Fecha: 2026-12-22. Entorno: GTA V Legacy 1.0.3889.0 + LSPDFR 0.4.9 + RPH + LML + EcoSystem.

## 1. Seleccion instalada (LML)

Los MLO se instalan como paquetes LML con `<DlcRpf>` (LML inyecta la entrada en `dlclist.xml`).
No se toca `update.rpf` ni `mods\` y no hace falta OpenIV. Los paquetes no se activan hasta
el siguiente arranque del juego, cuando LML los anade a `lml/mods.xml`.

| Estacion | Mod | Autor / version | Fuente | Licencia | Paquete LML |
|---|---|---|---|---|---|
| LSPD Mission Row | Community Mission Row PD | SLB2k11 1.2 (2019-08-31) | https://www.gta5-mods.com/maps/community-mission-row-pd | Gratis; prohibido revender/derivar | `lml/MissionRowPD_MLO` |
| LSPD Del Perro | Del Perro PD | WolfCustoms 1.3.1 (2025-06-20) | https://www.gta5-mods.com/maps/mlo-del-perro-pd-add-on-sp-alt-v-fivem | Gratis; creditar al autor | `lml/DelPerroPD_MLO` |
| Sheriff Paleto Bay | Paleto Bay Sheriff's Office Extended Interior (variante BCSO) | matus77 1.4 (2019-09-26) | https://www.gta5-mods.com/maps/paleto-bay-sheriff-s-office-extended-sp-and-fivem-mlo | Gratis; sin licencia formal | `lml/PaletoSheriff_MLO` |

Archivos: cada paquete tiene `install.xml` + `content/dlc.rpf`. Los ZIP/RAR originales y sus
SHA-256 estan en `C:\Users\jpsca\Desktop\BACKUPS\EcoSystem_MLO_<fecha>\downloads\`.
Copia de `lml/mods.xml` en la misma carpeta (`lml_backup`).

## 2. Mods investigados y NO instalados

- **SAHP Station Interior at La Mesa (3milo)**: el autor advierte de conflicto con el interior de
  Paleto de matus77 y otro de SLB2k11 (`sheriff2.ybn`). Ademas necesita reemplazar archivos de
  `x64j` (exterior). Se guarda el archivo descargado, sin instalar. No hay MLO CHP gratuito con
  paquete Single Player.
- **Extended Sandy PD (Bobo Boss 2.0)**: abandonado en 2023; comentarios reportan props/desks
  ausentes y crasheos. Se guarda el archivo descargado, sin instalar.
- **EnableAllInteriors**: sigue roto por falta de `iFruitAddon2.dll` (no se toca en este bloque).

## 3. Integracion EcoSystem: recurso EcoStations

Nuevo recurso `src/EcoStations` (net48, x64, C# 7.3, solo EcoCore.API). Desplegado en
`plugins\LSPDFR\EcoSystem\Resources\EcoStations\` (DLL + config.json + data/stations.json).

- Registro declarativo en `data/stations.json`: `id`, `agency`, `name`, `zone`, `enabled`,
  `points[{type,label,x,y,z,radius}]`.
- Tipos de punto admitidos: `entrance`, `duty`, `locker`, `garage`, `evidence`, `interview`,
  `cells`, `mdt`, `ops`, `office`.
- Validacion al cargar: id unico y no vacio, agencia/nombre obligatorios, tipo conocido,
  coordenadas finitas dentro del mapa (X -6000..6000, Y -6000..8000, Z -500..2000), radio 1..10 m.
  Un punto invalido se descarta con WARN; una estacion sin puntos validos queda desactivada.
- Sin teletransportes. En `OnTick` (escaneo cada 250 ms) se busca el punto activo mas cercano al
  jugador; si esta a <= radio, se dibuja un aviso HUD con la tecla (`quickKey`, por defecto `F7`).
- Al pulsar la tecla: publica `StationInteractionEvent(stationId, agency, zone, pointType, stationName)`,
  registra la interaccion en la tabla `station_interactions` y muestra notificacion.
- Consola RPH: `eco stations` lista estaciones; `eco stations here` imprime la posicion actual
  para capturar coordenadas reales en juego.
- Integracion real: `EcoCareer` se suscribe a `StationInteractionEvent` y, en puntos `duty`,
  alterna turno (`StartShift`/`EndShift`).

Coordenadas verificadas usadas (solo entrada/servicio; el resto de puntos se anade tras capturarlos
en juego con `eco stations here`):
- Mission Row: 434.7, -982.0, 30.8 (puertas de entrada, `v_ilev_ph_door01/002`, esx_doorlock).
- Del Perro: -1625.71, -996.89, 19.32 (coordenadas del autor en el OIV).
- Paleto Bay: -443.5, 6016.3, 32.0 (puerta doble de entrada, `v_ilev_shrf2door`).

## 4. Pruebas ejecutadas

- `7z t` de los 5 archivos descargados: OK.
- `install.xml` de los 3 paquetes LML: XML valido; `dlc.rpf` con SHA-256 copiado.
- Compilacion Release de la solucion (incluye EcoStations): OK.
- Tests xUnit: 103/103 OK (nuevo `Stations_ValidatesPoints_AndDutyPointTogglesCareerShift`).
- Despliegue de `EcoCore.API.dll`, `EcoCore.Resources.EcoCareer.dll` y
  `EcoCore.Resources.EcoStations.dll` a juego y staging con MD5 identico.
- Backup previo de DLLs en `EcoSystem\backups\deploy_20261222_233253\`.

## 5. Pendiente de validar en juego

GTA V estaba abierto (PID 29980) durante la instalacion. No se ha reiniciado el juego ni se ha
visto ninguna estacion dentro de GTA V. Al reiniciar hay que comprobar:
- `ModManager.log`: paquetes `MissionRowPD_MLO`, `DelPerroPD_MLO`, `PaletoSheriff_MLO` parseados.
- `lml/mods.xml`: nuevas entradas activas.
- Entrar en cada comisaria (colisiones, puertas, interiores).
- `ecocore.log`: `EcoStations ready (...)` y 16 recursos.
- En la puerta: aviso HUD `[F7]` y cambio de turno en `EcoCareer.log`.

## 6. Rollback

1. Cerrar GTA V.
2. Borrar las carpetas `lml\MissionRowPD_MLO`, `lml\DelPerroPD_MLO`, `lml\PaletoSheriff_MLO`
   (o poner `Enabled=false` en `lml\mods.xml`).
3. Restaurar `lml\mods.xml` desde `BACKUPS\EcoSystem_MLO_<fecha>\lml_backup\mods.xml`.
4. Para EcoStations: borrar `plugins\LSPDFR\EcoSystem\Resources\EcoStations\` y restaurar
   `EcoCore.API.dll` y `EcoCareer.dll` desde `EcoSystem\backups\deploy_20261222_233253\`.
