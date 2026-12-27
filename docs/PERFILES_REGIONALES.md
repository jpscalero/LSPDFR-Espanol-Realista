# Perfiles regionales (`us_sa` y `es`)

El perfil activo se define en `EcoSystem\ecocore.ini`:

```ini
[Core]
RegionProfile=us_sa
```

Valores admitidos: `us_sa` (San Andreas / EE.UU.) y `es` (España). El perfil se carga desde `EcoSystem\profiles\<id>.json`; si el archivo no existe, `ProfileService` usa la copia embebida en `EcoCore.dll` y la escribe en disco. Los cambios en el JSON se detectan en caliente (`ProfileService.Poll()` en cada tick) y publican `ProfileChangedEvent`.

Los archivos de referencia están en `config/profiles/us_sa.json` y `config/profiles/es.json`, y se despliegan en `EcoSystem\profiles\`.

## Comparativa

| Ajuste | `us_sa` | `es` |
|---|---|---|
| Región / idioma | San Andreas (EE.UU.) / `en-US` | España / `es-ES` |
| Unidad de velocidad | `mph` | `km/h` |
| Alcoholemia | `%`, límite `0.08` | `mg/L`, límite `0.5` |
| Símbolo de moneda | `$` | `€` |
| Agencias | `LSPD`, `BCSO`, `SAHP` | `CNP`, `GC`, `PL` |
| Derechos | `Miranda` | `Art. 520 LECrim` |
| Tribunales | San Andreas Superior Court | Juzgado de lo Penal |

## Agencias por zona

### `us_sa`

| Zona (`zoneAgencies`) | Agencia |
|---|---|
| Los Santos, Del Perro, Vinewood, Strawberry | `LSPD` |
| Sandy Shores, Paleto Bay, Blaine County | `BCSO` |
| Route 68, Freeway | `SAHP` |

### `es`

| Zona (`zoneAgencies`) | Agencia |
|---|---|
| Madrid, Barcelona, Sevilla | `CNP` |
| Toledo, Huesca | `GC` |
| Pueblo | `PL` |

`IEcoProfile.ResolveAgency(zona)` busca coincidencia exacta y, si no existe, coincidencia parcial por nombre. `EcoScene` usa el perfil para asignar agencia al crear escenas; `EcoCalloutsPack` lo usa para elegir la agencia de cada callout.

## Códigos de servicio (`dutyCodes`)

| Estado interno | Código |
|---|---|
| `OffDuty` | `10-42` |
| `OnDuty` | `10-41` |
| `Available` | `10-8` |
| `Busy` | `10-6` |
| `EnRoute` | `10-97` |
| `OnScene` | `10-23` |
| `Code4` | `10-4` |
| `Panic` | `10-99` |

`EcoRadio` muestra el estado con estos códigos y `EcoMDT.Web` publica `UnitStatusChangedEvent` con el código del perfil activo.

## Textos y legal

Cada perfil define `texts` (`rights`, `rightsText`, `probableCause`, `booking`, `court`, `verdictGuilty`, `verdictNotGuilty`, `annulled`, `dismissedByProcedure`) y `legal.seriousViolations`:

- `us_sa`: `miranda`, `bodycam`, `probableCause`.
- `es`: `art520`, `bodycam`, `probableCause`.

`EcoSOP` audita el checklist del perfil activo y publica `ProcedureViolationEvent` con el procedimiento correcto (`miranda` o `art520`). `EcoJustice` anula el caso por defecto (`annulled`) cuando recibe una infracción grave y `annulOnSeriousViolation=true`; el texto de la base legal sale de `dismissedByProcedure`.

Los códigos penales están en `src/EcoJustice/data/charges.json` y `src/EcoMDT.Web/data/penal_code.json` bajo la clave del perfil (`us_sa` / `es`).
