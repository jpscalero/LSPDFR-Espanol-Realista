# Informe de cierre

## Estado

| Etapa | Estado | Evidencia |
|---|---|---|
| A | ✅ con una carencia | Banco v2 live, 832 WAV válidos y 47/48 voces. Falta `fire_aea_m1`. EcoComms usa v2 y TTS dinámico está desactivado. CTES está deshabilitado. |
| B | ✅ medición | `docs/AUDITORIA_VOCES_V3.md` contiene las 48 filas de pYIN y las 12 sustituciones. Son criterios acústicos, sin validación perceptiva de identidad o género. |
| C | ✅ | `src/EcoComms/data/dialogues_es_es_v3.json` contiene 36 matrices, 288 variantes y 1512 turnos distintos. 48/48 voces, mínimo 12 y máximo 88 turnos. Las pruebas no encontraron palabras clave sin tilde, códigos 10 ni duplicados exactos. |
| D | ⚠️ en curso | Generador v3 en segundo plano. La comprobación parcial a las 21:50 CET encontró 280 entradas válidas, 22 voces y 289 WAV en disco. El punto de control avanza por lotes. La comprobación completa y la activación quedan pendientes. |
| E | ⚠️ desplegada con calibración pendiente | `docs/AUDITORIA_COMISARIAS_ES.md` detalla ST-01 a ST-08. F6 y Del Perro están corregidos en live. Mission Row conserva el garaje deshabilitado hasta verificar la rampa. |

El proceso generador tiene PID 25048 y su proceso Python hijo PID 10768. El registro está en `tools/voice_gen/bank_v3_resumed.log`. Se reinició una vez el generador propio para corregir caracteres dañados y reanudó desde el punto de control. El proceso original solicitado con PID 26604 ya no estaba activo al comenzar.

## Despliegue y copias

El juego estaba cerrado durante los despliegues. El SHA-256 de `ecocore.db` antes y después fue `4943F242FF8C0E187C213179EE7972308C34E3AF854E5FCF8E7CEBCA5032D7C1`. Se conservaron los WAV de v1 y v2. En la primera ejecución del desplegador anterior se renovaron los manifiestos v1 y v2. No se dispone de sus hashes previos para confirmar si sus bytes cambiaron. El desplegador actual conserva los manifiestos existentes.

Las rutas siguientes son relativas a `<GTA>\plugins\LSPDFR\EcoSystem\backups\`.

- `disabled_CTES_20261228_210921` contiene la DLL y la configuración anterior de EcoComms.
- `deploy_20261228_210918`, `deploy_20261228_214259` y `deploy_20261228_214945` contienen DLL anteriores al despliegue correspondiente.
- `pre_stations_20261228_214259_509` contiene las configuraciones y datos anteriores a la ampliación de comisarías.
- En `Resources/EcoStations/data` quedan las copias de stations.json creadas al desplegar.

Con GTA cerrado, para restaurar la configuración anterior a v2 o volver a habilitar CTES, usar las órdenes correspondientes. Restaurar CTES exige revisar antes que no exista ya una DLL activa con ese nombre.

```powershell
$e='C:\Program Files (x86)\Steam\steamapps\common\Grand Theft Auto V\plugins\LSPDFR\EcoSystem'; Copy-Item -LiteralPath "$e\backups\disabled_CTES_20261228_210921\EcoComms.config.json" -Destination "$e\Resources\EcoComms\config.json" -Force
$p='C:\Program Files (x86)\Steam\steamapps\common\Grand Theft Auto V\plugins\LSPDFR\ComunicacionTacticaES.dll.disabled'; Rename-Item -LiteralPath $p -NewName 'ComunicacionTacticaES.dll'
$e='C:\Program Files (x86)\Steam\steamapps\common\Grand Theft Auto V\plugins\LSPDFR\EcoSystem'; Copy-Item -LiteralPath "$e\backups\pre_stations_20261228_214259_509\EcoStations\data\stations.json" -Destination "$e\Resources\EcoStations\data\stations.json" -Force
```

Cuando termine la generación, desde la raíz del repositorio y con GTA cerrado, ejecutar `.\build\activate_voice_bank_v3.ps1 -DryRun` y después `.\build\activate_voice_bank_v3.ps1 -Apply`. El script comprueba el banco, copia a un destino nuevo, vuelve a comprobarlo y guarda la configuración anterior. Imprime su orden de reversión. No activar v3 mientras esté incompleto.

## Verificación

Debug y Release compilaron sin errores ni avisos. xUnit obtuvo 137/137 en ambas configuraciones, con cero errores y cero omitidas. Los parsers PowerShell pasaron para deploy, validate_scripts, install_spanish_pack, apply_spanish_agencies y activate_voice_bank_v3. Ambas simulaciones de flota terminaron sin escrituras. No se instalaron mods españoles ni se desactivaron paquetes estadounidenses.

La comprobación v2 live devolvió `entries=832 bad=0 missing_speakers=1/48` y código 1 por la voz ausente. La comprobación parcial v3 devolvió código 1 por las voces aún ausentes. No sustituye la comprobación final.

Los commits de trabajo son `9b25197`, `ab01692` y `fbb3623`. No se hizo push. Se excluyeron los binarios, WAV, bases de datos y modelos de Git.

## Comprobaciones en GTA

Escuchar las voces y verificar pronunciación, continuidad y mezcla. Comprobar eventos de radio con incidentes reales del juego. Calibrar puntos y personal dentro de los MLO, verificar la rampa de Mission Row, los blips, marcadores, limpieza de entidades, rendimiento y aparición de vehículos. Las rutas de eventos que dependen de detalles de incidencias requieren que el evento incluya esa información. Los modelos españoles y las colisiones ELS requieren validación tras instalar los paquetes elegidos.
