# Controles, comandos y flujo de juego

## Tabla completa de teclas (sin colisiones)

| Tecla | Recurso / Mod | Archivo / Clave | Acción |
|---|---|---|---|
| `F1` | RAGE Plugin Hook | `RagePluginHook.ini` (`ConsoleKey`) | Abre/cierra la consola de comandos RPH. |
| `F2` | chillLSCallouts | `chillLSCallouts.ini` (`CalloutMenuKey`) | Menú de callouts. |
| `F3` | CalloutInterface | `CalloutInterface.ini` (`CalloutMenuKey`) | Menú de llamadas de CalloutInterface. |
| `F4` | *(Libre)* | — | Sin asignación (PatrolDrive eliminado). |
| `F5` | CalloutInterface | `CalloutInterface.ini` (`ForceCalloutKey`) | Forzar callout (`LControl + F5` según INI). |
| **`F6`** | **`EcoStations`** | `EcoStations/config.json` (`quickKey`) | Menú / Hub unificado de comisaría (12 departamentos). |
| **`F7`** | **`EcoAmbientAI`** | `EcoAmbientAI/config.json` (`attachKey`) | Engancharse / interactuar con incidente ambiental (`CNP 091` / `PL 092` / `GC 062`). |
| **`F8`** | **`EcoCitations`** | `EcoCitations/config.json` (`quickKey`) | Menú de denuncias oficiales DGT/LO 4/2015, expedientes A4 y radio en directo. |
| **`F9`** | **`EcoDevTools`** | `EcoSystem/DevTools/config.json` (`panelKey`) | Abre/cierra el panel diagnóstico EcoDevTools. |
| **`F10`** | **`EcoCam`** | `EcoCam/config.json` (`toggleKey`) | Bodycam manual on/off. |
| `F11` | SAPF | `SAPF/Config/settings.json` | Grúa / incautación junto a vehículo. |
| `F12` | LocalizadorCompuLiteES | `LocalizadorCompuLiteES.ini` (`TeclaMenu`) | Menú de localizador e historial. |
| `NumPad 1–4` | ELS | `ELS.ini` | Patrones `PRML`, `WRNL`, `SECL` y `Toggle_SECL`. |
| `+` *(NumPad Add)* | EUPMenu | `plugins/EUP/settings.ini` (`MenuToggle=Add`) | Abrir menú EUP (usar en vestuario `freemode_m` / `freemode_f`). |
| `K` | SAPF | `SAPF/Config/settings.json` (`interactionKey`) | Sentarse en puesto informático. |
| `E` | LSPDFR / StopThePed / CompuLite | Plugins base | Interacción de servicio, parada y menú LSPDFR. |
| `None` | `EcoRadio`, `EcoTraffic`, `EcoCareer`, `EcoScene`, `EcoEvidence` | `toggleKey` / `quickKey` | Teclas desactivadas por defecto; usar consola `eco ...`. |

## Comandos de consola RPH

Se escriben en la consola de RAGE Plugin Hook sin `/` inicial. `EcoDevTools` también acepta `eco_diag`, `eco_reload <Recurso>` y `eco_panel`.

### Núcleo y utilidad

| Comando | Resultado |
|---|---|
| `eco diag` / `eco` | Diagnóstico completo: recursos, suscripciones, memoria y ranking `OnTick` (`OverBudgetCount`). |
| `eco reload <Recurso>` | Recarga en caliente `config.json` y ciclo de vida de un recurso. |
| `eco panel` | Abre/cierra el panel RAGENativeUI. |
| `eco uniform <cnp\|cnp_gorra\|uip\|gc\|samur\|freemode_m\|freemode_f>` | Cambia uniforme español o modelo freemode para EUPMenu conservando armas y chaleco. |
| `eco stations <use\|spawn\|uniform\|book\|dispatch\|cancel\|calibrate\|tp\|here>` | Gestiona puntos de comisaría, garaje, calabozos y calibración. |
| `eco windows <down\|up\|toggle\|status>` | Sube/baja la ventanilla del conductor (`RollDownWindowOnAim` en `[Player]` de `ecocore.ini`). |
| `eco help` | Ayuda resumida de comandos. |

### Denuncias A4, Contratos y Radio en Tiempo Real (`EcoCitations` · `EcoComms`)

| Comando | Resultado |
|---|---|
| `eco multa <código\|nombre [dni] [importe] [motivo]>` | Emite boletín oficial `BD-` (ej. `eco multa VEL-500`), deduce puntos DGT y guarda HTML5 A4. |
| `eco expediente <tipo> <título>` / `eco expediente cerrar <EXP-...> <informe>` | Abre, actualiza o cierra un contrato/expediente policial multisesión. |
| `eco agente <Cuerpo> <TIP> [Indicativo] [Nombre]` | Guarda el perfil activo en `officer_profile` (ej. `eco agente CNP CNP-04281 Z-104`). |
| `eco documentos` | Muestra la ruta del archivo HTML offline `EcoSystem\documents\index.html`. |
| `eco radio dialogo [patrulla\|control\|radar\|persecucion\|novedades]` | Inicia conversación policial bidireccional en directo (`<= 3 min`) entre tu indicativo, Central y apoyo. |
| `eco radio hablar <mensaje>` · `eco hablar <mensaje>` | Tu personaje transmite el mensaje por VHF y recibe respuesta real de Sala/apoyo. |
| `eco radio parar` | Detiene la transmisión de radio actual. |
| `eco dialogue <matriz>` | Dispara una de las 44 matrices multi-turno del banco de voces clonadas. |
| `eco ambient <status\|start\|abort\|attach\|standing>` | Controla incidentes ambientales de `EcoAmbientAI`. |

### RMS, Tráfico, Justicia, SOP, Forense, Carrera y Escena

| Comando | Resultado |
|---|---|
| `eco plate <matrícula>` · `eco id <DNI>` | Consulta o genera vehículo (titular, ITV, SOA, IVTM) o ciudadano (DNI/NIE, saldo DGT, antecedentes). |
| `eco status <estado\|código>` | Estado de unidad (`disponible`, `en ruta`, `ocupado`, `code4`, `10-99`...). |
| `eco radar` · `eco alpr` · `eco bac <val>` · `eco fst <pass\|fail>` · `eco drugtest <pos\|neg>` | Controla radar/ALPR y pruebas de alcohol/drogas en parada. |
| `eco booking <doc> <código>` · `eco case <número>` · `eco audit` · `eco rights` | Booking penal, consulta de caso, auditoría SOP y lectura de derechos Art. 520. |
| `eco evidence collect <tipo> <caso> [lugar]` · `eco evidence types` · `eco lab` | Cadena de custodia inmutable y análisis de laboratorio. |
| `eco cam` | Estado actual de `EcoCam` (`F10` activa/apaga). |
| `eco voice <orden>` · `eco interrogate <doc> <pregunta>` | Despacho IA y toma de declaración de 4 fases. |
| `eco career <start\|end\|status\|rest\|award>` · `eco fleet <fuel\|damage\|weapon\|ammo>` | Turnos, ascensos, fatiga y estado del patrullero/armamento. |
| `eco scene <create\|secure\|prop\|backup\|clear\|status>` · `eco callout` | Gestión de escena, refuerzos (`police`, `ems`, `fire`, `tow`, `forensics`) y lista de callouts. |

## Flujo recomendado en partida

1. Inicia servicio en LSPDFR y ficha turno en **Comisaría (`F6` → Mostrador / Hub)**.
2. Desde el **Vestuario / Armería (`F6`)** equipa uniforme CNP/GC/PL/UIP o pasa a `EUP Freemode` (`+` abre `EUPMenu`) y coge tu lote de armas reglamentario; en **Garaje** prepara tu patrullero español.
3. En patrulla: `EcoComms` mantiene comunicaciones bidireccionales constantes y respuestas en vivo (`<= 3 min`); `EcoTraffic` escanea velocidad y matrículas reales; al apuntar desde dentro baja automáticamente tu ventanilla.
4. En paradas o callouts pulsa **`F8` (`EcoCitations`)** para emitir boletines DGT/LO 4/2015 con detracción real de puntos o abrir/actualizar expedientes multisesión, o inicia radio en directo con la Central.
5. Si detienes a un sospechoso, llévalo a **Calabozos (`F6`)** para reseña física, lectura Art. 520 LECrim y atestado `ATD-`, o entra en **Interrogatorios / Archivo** para continuar casos anteriores. Al terminar, abre `plugins\LSPDFR\EcoSystem\documents\index.html` para consultar o imprimir todos tus documentos A4 sin necesidad de servidor web.
