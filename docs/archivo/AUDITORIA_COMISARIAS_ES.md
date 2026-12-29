# Auditoría de comisarías y flota española

## Estado al 28 de diciembre de 2026

| ID | Estado | Evidencia y actuación |
|---|---|---|
| ST-01 | ✅ | `src/EcoStations/config.json:3` usa F6. Se migró el F7 live con copia de seguridad. |
| ST-02 | ✅ | `src/EcoStations/data/stations.json:99` contiene Del Perro en −1632,1453 / −1015,5528 / 13,1259, según `lspdfr/data/stations.xml:118`. Pendiente comprobar acceso en el MLO. |
| ST-03 | ⚠️ | `lspdfr/data/stations.xml:17` conserva GaragePosition Z=−200 y el comentario original Z=28,7524. La salida GarageSpawnPosition de la línea 18 es 435,76 / −1017,744 / 28,48. No se modificó el XML. Comprobar la rampa de SLB2k11 antes de restaurar GaragePosition. |
| ST-04 | ⚠️ | `src/EcoStations/EcoStationsResource.cs:220` y `src/EcoStations/data/stations.json` incorporan servicios, eventos, consultas, blips, marcadores y personal opcional. Los interiores requieren calibración y prueba en juego. |
| ST-05 | ✅ | `lml/mods.xml` no enumera las cuatro carpetas examinadas y no se encontraron menciones a ellas en `ModManager.log` ni `vfs.log`. No hay evidencia de carga en esos registros. |
| ST-06 | ⚠️ | `vfs.log:22052,22383,22827,23009` registra las rutas indicadas abajo. Los archivos internos de RPF no se repararon. |
| ST-07 | ⚠️ | `docs/CATALOGO_MODS_ESPANA_DESCARGA.md`, `spanish_mods_inbox/`, `build/install_spanish_pack.ps1` y `config/agencies_es/`. No se instalaron paquetes españoles. |
| ST-08 | ⚠️ | `build/spanish_pack_installer.py` ofrece desactivación reversible. Los cuatro GL figuran activos; no se desactivaron. |

## Registros

Las búsquedas literales en ambos registros dieron cero coincidencias para LivelyWorld, NextGenEuphoria, RealisticCarDamage y RealisticLawEnforcement. No figuran en mods.xml ni tienen install.xml en su raíz.

| Carpeta | Archivos | Bytes |
|---|---:|---:|
| LivelyWorld | 2 | 12411025 |
| NextGenEuphoria | 1 | 234138 |
| RealisticCarDamage | 98 | 9078936 |
| RealisticLawEnforcement | 1 | 19637 |

`vfs.log:22052` indica `dlc_JedLSPD:/data/carraddonContentUnlocks.meta` como inexistente. `vfs.log:22383` y `:23009` indican `dlc_paletopd:/x64/data/cacheLoaderData_DLC/paletopd_2072559191_cache_y.dat`. `vfs.log:22827` indica `dlc_MRPD:/x64/data/cacheLoaderData_DLC/mrpd_361394825_cache_y.dat`. Son avisos de resolución de rutas. No permiten asegurar por sí solos que la oclusión o los interiores funcionen correctamente.

JedLSPD aparece montado en trazas de VFS. No se ha comprobado el contenido binario de los RPF ni se ha confirmado si el aviso de ese archivo tiene efectos visibles. Los cuatro GL activos ocupan 153,1 MiB aproximadamente. No se borró ninguna carpeta ni se alteró mods.xml.

## Coordenadas y servicios

Las seis entradas de stations.json incluyen duty, locker, garage, evidence, interview, cells, ops y office. Las coordenadas de referencia proceden de stations.xml. Cuando no existe una ubicación verificada para un servicio, se utiliza la referencia de la estación y se marca `needsInGameCalibration: true`. Los puntos pueden coincidir hasta calibrarlos. Las salidas de vehículo se basan en las posiciones de garaje o de aparición disponibles en XML y precisan comprobación visual.

En cada punto deseado, usar `eco stations calibrate <stationId> <pointType>`. También se admiten `staff` y `garage_spawn`. El comando guarda una copia de stations.json. El personal aparece después de calibrar su posición y se retira al alejarse o descargar el recurso. Los modelos de garaje se configuran en `garageModels` y se validan en el juego.

Los servicios usan eventos y consultas parametrizadas. El vestuario remite a EUPMenu y la entrevista a `eco interrogate`. Los puntos de servicio coincidentes se pueden seleccionar con `eco stations use <tipo>`. La posición de personal, los escenarios interiores y la rampa requieren prueba visual.

## Instalación y reversión

Desde la raíz del repositorio, con GTA cerrado, revisar primero el resultado de la simulación.

```powershell
.\build\install_spanish_pack.ps1 -DryRun
.\build\install_spanish_pack.ps1 -Apply -Backup:$true
.\build\apply_spanish_agencies.ps1 -DryRun
.\build\apply_spanish_agencies.ps1 -Apply -Backup:$true
```

Rellenar `config/agencies_es/models.json` con los nombres de modelo de los paquetes instalados. Las plantillas recurren a modelos vanilla cuando no se encuentra el modelo configurado en un paquete LML activo. Los modelos de emergencia configurados se prueban al crear una unidad de respaldo local.

Tras comprobar la flota española, simular y aplicar la desactivación de paquetes estadounidenses.

```powershell
.\build\install_spanish_pack.ps1 -DryRun -DisableUSPacks
.\build\install_spanish_pack.ps1 -Apply -Backup:$true -DisableUSPacks
```

El instalador imprime una orden de restauración de mods.xml con el nombre exacto de la copia. Para restaurar un XML de agencias, usar la orden impresa por apply_spanish_agencies.ps1. Las retexturas de comisaría requieren `-AllowStationRetexture`. Las colisiones ELS se omiten salvo autorización explícita con `-AllowElsOverwrite`. Revisar manualmente las sirenas AWC/RPF y las instrucciones del autor antes de montarlas por LML.

No se descargaron mods. Los paquetes EUP, mapas y DLC que requieran montaje específico deben revisarse conforme a su documentación. Las plantillas y la disponibilidad real de modelos personalizados requieren verificación en el juego.
