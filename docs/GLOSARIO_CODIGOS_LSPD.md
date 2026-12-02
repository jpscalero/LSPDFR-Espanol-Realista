# Glosario de Códigos Policiales EE. UU. Adaptados al Español Neutro

Referencia oficial de los códigos operativos, indicativos de radio y alfabeto fonético utilizados por `ComunicacionTacticaES`, `GrammarPolice (es-ES)`, `LSPDFRPartners` y el scanner base de LSPDFR.

---

## 1. Códigos Diez (`10-Codes`) y Señales Prioritarias

| Código | En Radio (Español Neutro) | Significado Operativo |
| :--- | :--- | :--- |
| **10-4** | *"Diez-cuatro"* | Recibido / Enterado / Afirmativo. |
| **10-7** | *"Diez-siete"* | Fuera de servicio (temporal o fin de turno). |
| **10-8** | *"Diez-ocho"* | En servicio y disponible para asignaciones. |
| **10-15** | *"Diez-quince"* | Sospechoso detenido bajo custodia / arresto efectuado. |
| **10-20** | *"Diez-veinte"* | Ubicación actual de la unidad. |
| **10-33** | *"Diez-treinta y tres"* | **Emergencia máxima:** disparos activos o agente bajo fuego (prioridad absoluta de canal). |
| **10-55 / DOA** | *"Deceso / DOA"* | Fallecido en escena (EMS declara muerte y Central despacha Medicina Forense). |
| **10-97** | *"Diez-noventa y siete"* | Unidad en escena / en el lugar del incidente. |
| **10-99** | *"Diez-noventa y nueve"* | Emergencia grave de agente solicitando ayuda inmediata. |
| **Señal 100** | *"Señal cien"* | Restricción de canal táctico: tráfico no urgente en silencio (persecución activa o `10-33`). |

---

## 2. Códigos de Respuesta y Situación (`Code`)

| Código | Significado | Uso en Juego |
| :--- | :--- | :--- |
| **Código 2** | Respuesta prioritaria sin luces/sirena constantes | Control de tráfico o incidentes menores. |
| **Código 3** | **Respuesta de emergencia con luces y sirenas** | Persecuciones, `10-33`, incendios o llamadas críticas. |
| **Código 4** | **Situación controlada / Escena asegurada** | Fin de aviso o parada vehicular sin novedad adicional. |
| **Código 99** | Alerta general de emergencia de todas las unidades | Solicitud de refuerzos masivos en toda el área. |

---

## 3. Indicativos Tácticos del Ecosistema

| Indicativo | Unidad / Rol | Canal Acústico Aplicado |
| :--- | :--- | :--- |
| **`1-Lincoln-18`** | Unidad unipersonal del jugador (Carlos Mendoza) | `UNIT_GROUND` (Motorola APX) |
| **`2-Adam-12` / `4-Adam-10`** | Patrullas bipersonales de apoyo cercano | `UNIT_GROUND` |
| **`3-Lincoln-14`** | Patrulla nocturna / patrullaje sectorial | `UNIT_GROUND` |
| **`Sargento 14`** | Supervisión de turno y coordinación en persecuciones | `UNIT_GROUND` |
| **`Motor 4`** | Unidad motorizada de tránsito / radar | `UNIT_GROUND` |
| **`Unidad 5 (K-9)`** | Binomio canino para búsquedas y narcóticos | `UNIT_GROUND` |
| **`Ángel 1`** | Helicóptero policial (`polmav`), reflector y cámara térmica | `UNIT_AIR` (rotor filtrado `< 340 Hz`) |
| **`Médico 12` / `Médico 8`** | Ambulancia / Soporte Vital Avanzado (EMS) | `EMS_FIRE` / `UNIT_GROUND` |
| **`Máquina 7` / `Camión 3`** | Departamento de Bomberos de Los Santos (LSFD) | `EMS_FIRE` / `UNIT_GROUND` |

---

## 4. Alfabeto Fonético LAPD y OTAN (Españolizado)

- **LAPD (Indicativos de Patrulla):** *Adam, Boy, Charles, David, Edward, Frank, George, Henry, Ida, John, King, Lincoln, Mary, Nora, Ocean, Paul, Queen, Robert, Sam, Tom, Union, Víctor, William, Equis Rai, Young, Zebra* (**`AIR` = `Ángel`**).
- **OTAN (Matrículas en `phonetic_map_es.py`):** *Alfa, Bravo, Charlie, Delta, Eco, Foxtrot, Golf, Hotel, India, Juliet, Kilo, Lima, Maik, Noviembre, Óscar, Papa, Quebec, Romeo, Sierra, Tango, Uniforme, Víctor, Whiski, Equis Rai, Yanki, Zulú*.

---

## 5. Familias Legales EE. UU. en CompuLite (`localization/CompuLite/`)

| Prefijo | Código Legal Real (EE. UU. / San Andreas) | Uso en CompuLite (`Charges.xml` / `Citations.xml`) |
| :--- | :--- | :--- |
| **`VC`** | *California Vehicle Code (CVC)* | Tráfico, velocidades (`VC 22349`/`22348(b)`), DUI (`VC 23152`/`23153`), menores (`VC 23136`/`23140`/`23572`), CDL/HazMat (`VC 23152(d)`/`32000.5`), huida (`VC 2800.1–2800.4`), inhibidores (`VC 28150`) y robo vehicular (`VC 10851`). |
| **`PC`** | *California Penal Code (PC)* | Homicidios (`PC 187`, `189`, `190.2`), tortura/trata (`PC 206`, `236.1`), agresiones (`PC 240–247`), robos/carjacking (`PC 211`, `215`, `459`, `487`), fraude/ciberdelito (`PC 484g`, `502`, `530.5`, `550`), armas Parte 6 (`PC 25400`, `29180`, `30315`, `30605`, `33215`, `33410`, `626.9`) y corrupción/fugas (`PC 67/68`, `118`, `148`, `4530`, `4532`). |
| **`HS` / `BP`** | *Health & Safety* / *Business & Professions* | Narcóticos/fentanilo/gran volumen (`HS 11350–11383`, `11370.4`), uso de menores (`HS 11353`, `11380`), recetas falsas (`HS 11368`), cannabis (`HS 11357–11362.3`) y alcohol a menores (`BP 25658`, `25662`). |
| **`FGC` / `HNC` / `PRC`** | *Fish & Game*, *Harbors* & *Public Resources* | Caza/pesca ilícita (`FGC 2000`, `3007`, `7145`, `12002`), navegación bajo efectos (`HNC 655(b)` / `655.2`) y fuego en zona forestal (`PRC 4421`). |
| **`18 / 21 / 26 / 49 / 8 USC`** | *United States Code* (Federal) | Delitos federales: láser a aeronave (`18 USC 39A`), tripulación aérea (`49 USC 46504`), armas NFA (`26 USC 5861`), moneda falsa (`18 USC 471/472`), fraude postal/wire (`18 USC 1341/1343`), Hobbs/RICO (`18 USC 1951/1962`), robo bancario (`18 USC 2113`), secuestro/terrorismo (`18 USC 1201/2332b`), narcotráfico/conspiración (`21 USC 841/846`) e indocumentados (`8 USC 1324`). |
