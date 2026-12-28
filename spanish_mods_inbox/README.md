# Entrada de mods

Coloca cada ZIP o carpeta descomprimida en la categoría correspondiente. Los archivos RAR y 7z requieren extracción manual. Revisa las licencias y las dependencias de cada ficha.

Ejecuta build\install_spanish_pack.ps1 -DryRun para revisar el plan. Para aplicarlo con GTA cerrado, usa -Apply. Las retexturas de comisarías requieren -AllowStationRetexture. Los VCF existentes se conservan salvo que se indique -AllowElsOverwrite.

Los archivos de audio AWC y RPF sin estructura LML se separan en _manual_openiv_o_lml al aplicar. No se modifica el juego base. Para desactivar paquetes estadounidenses después de instalar vehículos españoles, usa -Apply -DisableUSPacks. Conserva la ruta de rollback que imprime el instalador.
