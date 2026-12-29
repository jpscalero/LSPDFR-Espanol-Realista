# Estabilidad y rendimiento

## Evidencia

El último `RagePluginHook.log` registra `InvalidHandleableException` de AmbientAICallouts en `MVA.cs:318` a las 00:51:52. El usuario solicitó deshabilitar la DLL. Se renombró a `AmbientAICallouts.dll.disabled` y se conservó una copia con el mismo SHA-256. No se ha eliminado el complemento.

El equipo dispone de `HeapAdjuster.asi`, `PackfileLimitAdjuster.asi` y `SirenSetting_Limit_Adjuster.asi`. `HeapAdjuster.log` registra 478 → 1200. El INI de Packfile establece 7344 y el paquete LML `GameConfig_3889` está presente. `SirenSettings.log` muestra asignaciones de sirena. La presencia de estos archivos no garantiza ausencia de fallos nativos.

## Prueba A/B

1. Arranque en modo historia con AmbientAICallouts deshabilitado. Repita el recorrido y la carga de escenas que provocaron el fallo. Conserve los registros de cada sesión.
2. Compare excepciones y avisos de duración de `OnTick` en `ecocore.log`. El objetivo de 0–2 avisos superiores a 2 ms necesita medición dentro del juego.
3. Si persiste un fallo nativo, pruebe una sesión sin RealisticGoreV mediante un cambio reversible autorizado. Conserve la DLL y su copia, y restaure el nombre original al terminar. Cambie un solo componente por prueba.
4. Revise las entradas del ajustador de sirenas y la carga de los MLO. No modifique archivos RPF base.

## Cambios

EcoTraffic limita los escaneos y utiliza caché LRU/TTL para consultas de matrículas. EcoCam agrupa escrituras SQLite fuera del tick. EcoRadio espacia comprobaciones y prepara audio fuera del hilo del juego. EcoCalloutsPack reintenta cada cinco segundos y adelanta el reintento al entrar de servicio. EcoScene y el despacho procesan trabajo por turnos. Las pruebas unitarias no sustituyen una medición de rendimiento en GTA V.
