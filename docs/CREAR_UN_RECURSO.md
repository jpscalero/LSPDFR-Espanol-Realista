# Crear un recurso nuevo

Un recurso es una Class Library .NET Framework 4.8 que contiene una o más clases públicas que implementan `EcoCore.API.IEcoResource` y tienen constructor sin parámetros. Solo debe referenciar `EcoCore.API` (más las librerías que necesite, que deben quedar disponibles junto a su DLL).

## 1. Crear el proyecto

1. En Visual Studio 2022: **Nuevo proyecto → Biblioteca de clases (.NET Framework)**, nombre `EcoCore.Resources.MyResource`, Framework **.NET Framework 4.8**, plataforma **x64** o **AnyCPU**.
2. Añade referencia al proyecto `src\EcoCore.API\EcoCore.API.csproj` (o a `EcoCore.API.dll`).
3. Añade el proyecto a `EcoSystem.sln`.

## 2. Implementar `IEcoResource`

```csharp
using System;
using EcoCore.API;
using EcoCore.API.Events;

namespace EcoCore.Resources.MyResource
{
    public sealed class MyResource : IEcoResource
    {
        private IEcoCore _core;
        private IEcoConfig _config;
        private int _maxItems = 10;

        public string ResourceName { get { return "MyResource"; } }
        public Version Version { get { return new Version(1, 0, 0); } }

        public void OnLoad(IEcoCore core)
        {
            _core = core;
            _config = core.Config;

            // Tablas propias (script idempotente)
            core.Database.ExecuteScript(
                "CREATE TABLE IF NOT EXISTS my_items (" +
                "id INTEGER PRIMARY KEY AUTOINCREMENT, " +
                "label TEXT NOT NULL, " +
                "created_at_utc TEXT NOT NULL);");

            // Configuracion inicial y recarga en caliente
            ApplyConfig();
            _config.Reloaded += OnConfigReloaded;

            // Suscripciones (se eliminan solas al descargar el recurso)
            core.Events.Subscribe<CallCreatedEvent>(OnCallCreated);

            core.Log.Info("MyResource listo.");
        }

        public void OnUnload()
        {
            if (_config != null) { _config.Reloaded -= OnConfigReloaded; }
            if (_core != null) _core.Log.Info("MyResource descargado.");
        }

        public void OnTick()
        {
            // Logica ligera; se ejecuta una vez por frame en el hilo del juego.
        }

        private void ApplyConfig()
        {
            _maxItems = _config.GetInt("maxItems", 10, 1, 100);
        }

        private void OnConfigReloaded(object sender, ConfigReloadedEventArgs e)
        {
            if (e.Succeeded) ApplyConfig();
        }

        private void OnCallCreated(CallCreatedEvent evt)
        {
            _core.Database.Execute(
                "INSERT INTO my_items (label, created_at_utc) VALUES (@label, @now)",
                EcoParams.From(new { label = evt.Title, now = DateTimeOffset.UtcNow }));
            _core.Log.Info("Guardada la llamada #" + evt.CallId + " de " + evt.Source + ".");
        }
    }
}
```

## 3. Configuración (`config.json`)

Coloca un `config.json` junto al código del proyecto (o créalo en la carpeta de salida) con los valores por defecto:

```json
{
  "maxItems": 10
}
```

- Se copia a `Resources\MyResource\config.json` si no existe en destino.
- Se puede leer con rutas con punto: `core.Config.GetInt("seccion.clave", 0, min, max)`.
- Si el jugador edita el archivo, se recarga en caliente (el evento `Reloaded` avisa al recurso). Un JSON inválido conserva los valores anteriores y registra el error.
- Opcionalmente, si el archivo falta, el núcleo copia `config.default.json` si existe junto a la DLL.

## 4. Copiar la DLL a la carpeta de recursos

La forma recomendada es importar el target compartido `build\EcoResource.targets`, que fija `v4.8`, `LangVersion 7.3`, `x64`, referencia `EcoCore.API`, incrusta `data\*.json` y copia DLL, `config.json` (sin pisar el del usuario) y `data\*.json` a `$(EcoPluginDir)\EcoSystem\Resources\$(EcoResourceName)\`:

```xml
<PropertyGroup>
  <EcoResourceName>MyResource</EcoResourceName>
</PropertyGroup>
<ItemGroup>
  <Compile Include="*.cs" />
</ItemGroup>
<Import Project="..\..\build\EcoResource.targets" />
```

Si el recurso usa LSPDFR/RAGE añade `<EcoNeedsLspdfr>true</EcoNeedsLspdfr>` (como `EcoCalloutsPack`).

Alternativamente, añade a mano al `.csproj` un target `AfterBuild` como el de los recursos de ejemplo:

```xml
<PropertyGroup>
  <EcoResourceName>MyResource</EcoResourceName>
</PropertyGroup>

<Target Name="CopyResourceToEcoSystem" AfterTargets="Build">
  <PropertyGroup>
    <EcoResourceFolder>$(EcoPluginDir)\EcoSystem\Resources\$(EcoResourceName)\</EcoResourceFolder>
  </PropertyGroup>
  <MakeDir Directories="$(EcoResourceFolder)" />
  <Copy SourceFiles="$(TargetPath)" DestinationFolder="$(EcoResourceFolder)" SkipUnchangedFiles="true" />
  <Copy SourceFiles="$(TargetDir)$(TargetName).pdb" DestinationFolder="$(EcoResourceFolder)" SkipUnchangedFiles="true"
        Condition="Exists('$(TargetDir)$(TargetName).pdb')" />
  <Copy SourceFiles="config.json" DestinationFolder="$(EcoResourceFolder)"
        Condition="!Exists('$(EcoResourceFolder)config.json')" />
</Target>
```

`$(EcoPluginDir)` se define en `Directory.Build.props` (por defecto `<repo>\plugins\LSPDFR`; se puede apuntar a la carpeta del juego). El proyecto debe importar el target de `packages.config` para los ensamblados de referencia de net48; copia el bloque `<Import>` y el target `EnsureNuGetPackages` de `EcoCore.Resources.Dispatch.csproj` y añade `Microsoft.NETFramework.ReferenceAssemblies.net48` a su `packages.config`.

Si el recurso usa dependencias externas (por ejemplo `Newtonsoft.Json.dll`), cópialas también a `Resources\MyResource\` o evita dependencias externas como hacen los ejemplos.

## 5. Buenas prácticas

- **Logs por recurso:** usa `core.Log`; `LogManager` escribe `EcoSystem\logs\<ResourceName>.log` además de `ecocore.log`.
- **Contenido en JSON:** carga textos/plantillas con `EcoContent.LoadJson(assembly, core.ResourceDirectory, "data/...json", "<LogicalName>")`; no hardcodees textos.
- **Esquema de configuración:** puedes declarar `config.Schema = new ConfigSchema().RequireInt("port", 1, 65535).RequireString("mode").RequireArray("zones");`. Si una recarga no cumple el esquema, se conservan los valores previos, `LastError` se rellena y se publica `ResourceConfigReloadedEvent(Succeeded=false)`.
- **Sin `Thread.Sleep` en tick:** el HTTP, la IA, los backups y el disco van en `Task`/hilos de fondo; drena resultados con `ConcurrentQueue` en `OnTick`.
- **Tolerancia a assets faltantes:** si falta un WAV, una API key o internet, devuelve silencio/offline sin excepciones ni spam.
- **Teclas:** léelas de `config.json` con `EcoKeys.Parse(config.GetString("toggleKey", "None"), EcoKey.None)` y `LspdfrBridge.IsKeyPressed`; `"None"` desactiva.
- **No referencies otros recursos.** Usa eventos (`EcoCore.API.Events`) o la base de datos compartida.
- **No bloquees `OnTick`.** El tick se ejecuta cada frame; reparte el trabajo pesado o usa temporizadores con `DateTime.UtcNow`.
- **Aplica tu SQL en `OnLoad`** con `CREATE TABLE IF NOT EXISTS` para que sea idempotente.
- **No guardes el `IEcoCore` después de `OnUnload`.** El contexto queda inutilizable y lanza `ObjectDisposedException`.
- **Parámetros siempre enlazados** con `EcoParams.From(new { ... })` o un diccionario; nunca concatenes valores en el SQL.
- **Un recurso que lanza `MaxConsecutiveErrors` excepciones seguidas en `OnTick` se desactiva solo** y se avisa al host. Registra el motivo con `core.Log.Error`/`Warn`.
- **Lecturas de configuración en `ApplyConfig`**, no en `OnTick`, para no repetir avisos de tipo en cada frame.
- **Pruebas**: el runtime (`EcoCore`) no depende de RAGE, así que puedes probar tu lógica cargando el recurso con `ResourceManager.Load(...)` o usando `EcoKernel` en un directorio temporal, como en `tests/EcoCore.Tests`.

## 6. Probar el recurso

1. Compila la solución.
2. Comprueba que `plugins\LSPDFR\EcoSystem\Resources\MyResource\` contiene la DLL y `config.json`.
3. Copia `plugins\LSPDFR\` a la carpeta del juego (o compila con `EcoPluginDir` apuntando a ella) y arranca GTA V con RAGE Plugin Hook y LSPDFR.
4. Revisa `EcoSystem\logs\ecocore.log`:

```
Loaded resource 'MyResource' v1.0.0 in ... ms.
```

Si algo falla, el log indica el recurso, la fase (`OnLoad`, `OnTick`, `OnUnload`) y la excepción.
