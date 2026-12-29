# Informe de cierre v4

## Estado

| Fase | Resultado | Referencia |
|---|---|---|
| 1 | ✅ Bancos verificados y publicados; audio en juego pendiente de escucha | [EcoRadioV4](../src/EcoComms/EcoRadioV4.cs#L10), [mezclador](../src/EcoCore.Plugin/EcoAudioMixer.cs#L17) |
| 2 | ⚠️ 19 paquetes LML, 15 habilitados y 4 variantes deshabilitadas; faltan modelos y validación en juego | [Instalador](../build/install_downloaded_spanish.py#L17), [inventario](DESCARGAS_MANUALES_PENDIENTES.md) |
| 3 | ⚠️ Props, tareas y menús implementados; interiores y remolque físico pendientes de validación o integración | [Escenas](../src/EcoScene/EcoSceneResource.cs#L12), [despacho](../src/EcoEmergencyDispatch/EcoEmergencyDispatchResource.cs#L17), [estaciones](../src/EcoStations/EcoStationsResource.cs#L14) |
| 4 | ⚠️ Caché, procesamiento por turnos y escrituras agrupadas implementados; latencia real y estabilidad pendientes de medir | [Estabilidad](ESTABILIDAD_Y_RENDIMIENTO.md) |
| 5 | ✅ Debug y Release, pruebas, commits y despliegue completados | [Copia de despliegue](../build/ecosystem_deploy_backup.py) |

No se implementó micrófono, Vosk ni STT. Tampoco se implementó la dotación de armas del vestuario. El menú permite restaurar salud y protección y consultar la guía de EUP. La disponibilidad para avisos se controla con la función verificada de LSPDFR; el servicio real se inicia desde LSPDFR.

## Radio

- v3, `--check-out` con 1.512/1.512 WAV, 48/48 voces, cero archivos inválidos. RMS medio -15,20 dBFS. Las seis mediciones de semillas fueron 79,0, 90,3, 97,9, 161,7, 173,4 y 179,5 Hz.
- v4 adicional, 96/96 frases ambientales, 424/424 fragmentos y 912/912 correcciones. Los grupos usan 48, 4 y 48 voces respectivamente. Se verificaron los hashes de los archivos instalados. El análisis de los 1.432 WAV adicionales detectó cero muestras recortadas.
- Las 912 claves de turno son únicas. Algunas frases se repiten entre variantes y voces. El motor concatena matrícula y zona cuando dispone de los fragmentos. Los tipos y colores admitidos por el compositor aún no reciben datos reales del vehículo desde todos los eventos. No se verificó la escucha ni la ubicación de cada zona en el juego.
- La configuración en vivo apunta a `audio/voices_es_es_v3`. Los bancos anteriores se conservaron.

## Flota y dependencias

Se localizaron los 26 archivos seleccionados en Descargas y se comprobaron con Microsoft Defender. No se buscaron vehículos adicionales. [La tabla por archivo](DESCARGAS_MANUALES_PENDIENTES.md) distingue modelos, texturas y variantes. Se conservaron los paquetes US habilitados. Se instalaron 11 VCF en ELS con copias de los dos archivos preexistentes.

Se actualizaron con copia de seguridad `agency.xml`, `duty_selection.xml`, `DefaultRegions.xml`, `CustomRegions.xml` y `SpecialUnits.xml`. Los modelos de reserva son vanilla. El registro `SirenSettings.log` corresponde al arranque anterior. Las sirenas AS-320 y VisualV no se instalaron. El funcionamiento de las libreas, sirenas y prioridades LML requiere una prueba en juego.

Se instaló `iFruitAddon2` 2.1.1.0 desde el ZIP local y se cambiaron a `False` los bloqueadores de Paleto y Sandy. El registro de SHVDN del siguiente arranque permitirá confirmar la carga. Los detalles de los MLO, las limitaciones de coordenadas y la calibración figuran en [la auditoría](AUDITORIA_COMISARIAS_V4.md).

## Límites de la validación

Los puntos interiores sin verificar quedan pendientes de calibración y no se activan superpuestos. No se inventaron coordenadas de salas ni identificadores de puertas. El personal y los vehículos ambientales necesitan posiciones calibradas. El despacho de grúa no engancha vehículos ajenos sin un objetivo validado. El encadenamiento de forense depende de la confirmación de fallecimiento recibida en el evento. Las tareas y animaciones necesitan comprobación en GTA.

## Compilación y conservación

- Debug y Release, 0 errores y 0 advertencias en reconstrucción completa.
- xUnit Debug y Release, 144 pruebas aprobadas en cada configuración.
- Ocho scripts PowerShell analizados, cero errores de sintaxis.
- Commits `a74a107` y `b2565af` sobre `58ff193`. Sin push. Cero archivos binarios prohibidos rastreados.
- `ecocore.db` y `ComunicacionTacticaES.dll.disabled` conservaron sus hashes. Se comprobó la presencia de `CharlaLSAI.dll.disabled` y `AmbientAICallouts.dll.disabled`. Esta última tiene copia `AmbientAICallouts.dll.bak_20261229_010034_627`.
- `stations.json` está sin BOM y F6 configurado. No se ha iniciado GTA para comprobar el registro de arranque.

## Reversión

Con GTA cerrado, desde la raíz del repositorio en PowerShell. Defina primero la ruta del juego.

```powershell
$g = 'C:\Program Files (x86)\Steam\steamapps\common\Grand Theft Auto V'
python build/ecosystem_deploy_backup.py restore --gta "$g" --backup "$g\plugins\LSPDFR\EcoSystem\backups\pre_v4_20261229_012311" --apply
python build/rollback_downloaded_spanish.py --gta "$g" --backup "$g\plugins\LSPDFR\EcoSystem\backups\spanish_20261229_011730" --apply
```

Los scripts verifican los hashes antes de restaurar. La reversión LML conserva los paquetes retirados dentro de la copia. La copia del INI de interiores es `scripts/EnableAllInteriors.ini.bak_es_20261229_011742_781`. Las copias de agencia terminan en `.bak_es_20261229_011742`. El banco v4 es aditivo y puede permanecer en disco. La copia anterior de v3 es `Resources/EcoComms/config.json.bak_es_20261228_232707_582` bajo `EcoSystem`.

Para revertir el INI de interiores o rehabilitar AmbientAICallouts por separado, con GTA cerrado

```powershell
Copy-Item -LiteralPath "$g\scripts\EnableAllInteriors.ini.bak_es_20261229_011742_781" -Destination "$g\scripts\EnableAllInteriors.ini" -Force
Rename-Item -LiteralPath "$g\plugins\LSPDFR\AmbientAICallouts.dll.disabled" -NewName 'AmbientAICallouts.dll'
```

## Comprobación en GTA

1. Compruebe el arranque de SHVDN y los MLO de Mission Row, Del Perro y Paleto. Verifique puertas, personal y geometría.
2. Pruebe F6 en cada punto calibrado. Revise las opciones de servicio, pruebas, custodia, entrevista y garaje.
3. Escuche la radio ambiental y una lectura de matrícula. Compruebe conos, balizas, barreras y limpieza de la escena.
4. Observe las tareas de bomberos, sanitarios y forense. Compruebe la respuesta de grúa sin comprometer el vehículo del jugador.
5. Revise `ecocore.log` y `RagePluginHook.log`. El objetivo de 0–2 avisos superiores a 2 ms y cero fallos necesita una sesión real.
