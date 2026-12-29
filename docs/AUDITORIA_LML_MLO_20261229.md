# Reparación de LML y comisarías

## Estado

Los cambios se aplicaron con GTA5.exe cerrado. La comprobación de disco pasa. Debug y Release compilaron sin avisos ni errores y las 144 pruebas pasaron en cada configuración. La comprobación visual en GTA sigue pendiente.

## Flota y uniformes

- La sesión de 01:37 a 01:41 analizó los XML españoles sin incluirlos en LoadOrder. Se incorporaron los 16 paquetes ES habilitados de los 19 instalados.
- Los reemplazos usan Resources y StreamingFiles. Pathfinder y SAMUR tienen MountName pathfigc y packsamur. Sus metadatos de vehículos contienen los modelos esperados.
- Los paquetes US solicitados quedaron deshabilitados y fuera de LoadOrder. Se activó el Mondeo municipal en police2 con su VCF en POLICE2.xml y un servicio Policía Local en la agencia lspd. DGT y las variantes alternativas siguen deshabilitadas.
- Se localizaron los 26 archivos seleccionados en Downloads. El inventario original está en .local/spanish_downloads/inventory.json.

## Interiores

- EnableAllInteriors.dll se renombró a .dll.disabled. EcoStations también tiene desactivada la carga de mapas multijugador. El resto de los archivos del complemento se conserva.
- Se inspeccionaron los tres RPF en modo lectura con [CodeWalker](https://github.com/dexyfex/CodeWalker), revisión 485d56bec00262ed7fa472261cce7bbc6202b96e. Los deviceName de setup2.xml son dlc_MRPD, dlc_paletopd y dlc_wolf_c_pier_police.
- Mission Row registra dlc_MRPD:/%PLATFORM%/replacement.rpf como RPF_FILE, con overlay y useCacheLoader activados. El cambio MRPD_MAP lo asocia a MO_JIM_L11. El archivo interno contiene 48 entradas, entre ellas geometría, colisiones y mapas con nombres hei_dt1_19 y hei_heist. El inventario completo está en MISSION_ROW_REPLACEMENT_ARCHIVOS.txt.
- El SHA-256 del dlc.rpf de Mission Row inspeccionado es 9daff51dfc82683ddb8fe84b7e84d0ede1414f6feed8450fe88dc1871d7aaefb. El paquete conserva referencias a recursos del interior del atraco. No se modificó el RPF ni se generó una caché ficticia. La compatibilidad visual con los mapas desactivados sigue pendiente de prueba.
- Del Perro ya figura en stations.xml. No se añadió una entrada duplicada.
- Los puntos sin calibración conservan su marca. Al entrar de servicio EcoStations avisa del comando eco stations calibrate <estación> <tipo>. Para personal se utiliza staff desde recepción. garage_spawn calibra la salida. Cada operación crea una copia del JSON.
- Se corrigió el título duplicado del briefing.

## Copias y reversión

Las copias de esta intervención están en plugins/LSPDFR/EcoSystem/backups dentro de GTA. Los directorios lml_repair_20261229_015141 y eco_fix_20261229_015523 contienen journal.json y los originales en before. Los archivos se verificaron por SHA-256.

Con GTA cerrado, desde la raíz del repositorio se puede comprobar una reversión con el comando siguiente, sustituyendo el directorio por la copia deseada.

~~~powershell
python build/repair_lml_v4.py --gta "C:\Program Files (x86)\Steam\steamapps\common\Grand Theft Auto V" --rollback "<directorio de copia>"
~~~

Añadir --apply ejecuta la reversión. El script comprueba los hashes y se detiene si encuentra cambios posteriores inesperados. Guarda también los archivos actuales en before_rollback.

## Verificación

La comprobación offline se ejecuta con build/verify_lml_v4.py y el argumento --gta. Comprueba el orden, los recursos, los modelos DLC y los metadatos disponibles.

El lector opcional build/rpf_audit utiliza CodeWalker.Core desde una copia local de su repositorio. Requiere el SDK de .NET 10. Se puede compilar y ejecutar con estas órdenes desde la raíz.

~~~powershell
dotnet build build/rpf_audit/rpf_audit.csproj "-p:CodeWalkerCoreProject=<ruta absoluta a CodeWalker.Core.csproj>" -c Release
dotnet build/rpf_audit/bin/Release/net10.0/rpf_audit.dll "C:\Program Files (x86)\Steam\steamapps\common\Grand Theft Auto V"
~~~

El lector solo abre los archivos en modo lectura y muestra nombres y referencias. Para generar el inventario se contaron las entradas de archivo del RPF interno, excluyendo su directorio raíz.

Antes de publicar cambios, iniciar RAGE Plugin Hook desde la carpeta de GTA. En una sesión nueva comprobar que vfs.log contiene solicitudes de los recursos ES y de los DLC pathfigc y packsamur. Probar los vehículos y uniformes, visitar Mission Row, Paleto y Del Perro y revisar la geometría, accesos y recepción. Comprobar también los avisos de caché y los modelos no válidos en los registros.

La prueba visual no se completó porque RAGE Plugin Hook quedó abierto en un diálogo de instalación incorrecta al iniciarse desde el control remoto. El proceso no aceptó el cierre desde el control disponible y Windows denegó su terminación. Cerrar ese diálogo antes del siguiente arranque. No se ha hecho push.
