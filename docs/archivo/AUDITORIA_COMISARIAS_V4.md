# Auditoría de comisarías v4

## Evidencia local

- `ScriptHookVDotNet.log` registra el fallo de carga de `EnableAllinteriors.Class1` por la referencia a `iFruitAddon2, Version=2.1.0.0`. La DLL faltaba en la raíz de `scripts`. El ZIP local `166d36-Enable All Interiors Mod FIles 47.1.zip` incluye la versión 2.1.1.0. Su nota de instalación recomienda también esa versión para Legacy. `build/fix_interior_dependencies.ps1` instala la dependencia en la raíz y cambia los dos bloqueadores a `False`, conservando una copia del INI. La carga efectiva requiere comprobar un nuevo arranque.
- Los tres MLO están habilitados en `lml/mods.xml`. Los registros VFS muestran carga de Del Perro y avisos de caché para Mission Row y Paleto. En los RPF abiertos de Del Perro y Paleto, `setup2.xml` identifica respectivamente `dlc_wolf_c_pier_police` y `dlc_paletopd`. Sus `MountName` externos son `EcoDelPerroPD` y `EcoPaletoSheriff`. El nombre de montaje LML puede diferir del dispositivo interno. No se modificaron a ciegas.
- El RPF de Mission Row está cifrado. VFS referencia `dlc_MRPD:/x64/replacement.rpf` y una caché no válida. No se pudo verificar su `setup2.xml` sin descifrarlo. La presencia del paquete en disco no demuestra que el mapa cargue.
- `lspdfr/data/stations.xml` tiene el garaje de Mission Row en Z=-200. Para alternarlo con copia de seguridad se dispone de `build/fix_mrpd_garage.ps1 -Restore -Apply` o `-Disable -Apply`. Sin `-Apply` solo se muestra el cambio.

## Puntos y puertas

La posición de recepción de Del Perro conserva Z=13.1259. Las coordenadas iniciales de Mission Row y Paleto son referencias de acceso, pendientes de verificar dentro del juego. No se dispone de coordenadas interiores verificadas para cada sala ni de identificadores de puerta confirmados para estos tres MLO. Por ello, las salas pendientes se guardan sin coordenadas y no generan interacciones superpuestas. Las puertas solo se desbloquean si están declaradas, registradas y a menos de 80 m. Su estado anterior se restaura al alejarse o descargar el recurso.

En cada sala, sitúese en el punto deseado y ejecute `eco stations calibrate lspd-mission-row locker`, sustituyendo estación y sala según corresponda. Se escribe una copia del JSON y el cambio se conserva sin BOM. Repita para `duty`, `garage`, `evidence`, `interview`, `cells`, `ops` y `office`. `staff` añade una posición de personal y `garage_spawn` guarda la salida del garaje. Las posiciones de puertas requieren identificadores reales y deben verificarse antes de declararlas en `doors`.

Los identificadores restantes son `lspd-del-perro` y `bcso-paleto`. Para depuración, `allowDebugTeleport` habilita `eco stations tp <estación> <sala>` únicamente para puntos existentes. Por defecto está desactivado.

## Validación en juego

1. Compruebe los tres interiores, sus accesos y la ausencia de geometría duplicada.
2. Verifique la disponibilidad real de F6 en cada sala calibrada y el personal en recepción y patio.
3. Pruebe el garaje con su rampa despejada. Restaure Z=28.7524 solo si el MLO lo requiere.
4. Compruebe el registro `EcoStations ready v3.0.0`, seis estaciones, F6 y BOM OK.
