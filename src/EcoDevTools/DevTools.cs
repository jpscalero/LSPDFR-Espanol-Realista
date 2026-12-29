using System;
using System.Collections.Concurrent;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows.Forms;
using EcoCore;
using EcoCore.API;
using EcoCore.API.Events;
using EcoCore.Diagnostics;
using RAGENativeUI;
using RAGENativeUI.Elements;

namespace EcoDevTools
{
    /// <summary>
    /// Developer tools of EcoCore: console subcommands (diag, reload, panel), a plain text
    /// report and an in-game RAGENativeUI panel with the event bus state and per-resource
    /// OnTick performance. Console requests are queued and executed on the game thread in <see cref="Tick"/>.
    /// </summary>
    public sealed class DevTools : IDisposable
    {
        private struct ConsoleRequest
        {
            public string Subcommand;
            public string Argument;

            public ConsoleRequest(string subcommand, string argument)
            {
                Subcommand = subcommand ?? string.Empty;
                Argument = argument ?? string.Empty;
            }
        }

        private static DevTools _active;
        private readonly EcoKernel _kernel;
        private readonly Action<string> _consoleOutput;
        private readonly ConcurrentQueue<ConsoleRequest> _commands = new ConcurrentQueue<ConsoleRequest>();
        private MenuPool _pool;
        private UIMenu _panel;
        private DateTime _lastPanelRefreshUtc = DateTime.MinValue;
        private bool _refreshRequested;
        private bool _disposed;
        private readonly EcoKey _panelKey;
        private bool _panelKeyWasDown;

        public DevTools(EcoKernel kernel, Action<string> consoleOutput = null)
        {
            if (kernel == null) throw new ArgumentNullException("kernel");
            _kernel = kernel;
            _consoleOutput = consoleOutput;
            _active = this;
            _panelKey = EcoKeys.Parse(ReadPanelKey(kernel), EcoKey.F9);
        }

        /// <summary>Reads the configured panel key from EcoSystem\DevTools\config.json (created with F9 if missing).</summary>
        private static string ReadPanelKey(EcoKernel kernel)
        {
            try
            {
                string dir = Path.Combine(kernel.DataDirectory, "DevTools");
                string path = Path.Combine(dir, "config.json");
                if (!File.Exists(path))
                {
                    Directory.CreateDirectory(dir);
                    File.WriteAllText(path, "{\n  \"panelKey\": \"F9\"\n}\n");
                }
                object parsed;
                if (EcoJson.TryParse(File.ReadAllText(path), out parsed))
                {
                    string key = EcoJson.GetString(EcoJson.AsObject(parsed), "panelKey", "F9");
                    if (!string.IsNullOrWhiteSpace(key)) return key;
                }
            }
            catch { }
            return "F9";
        }

        /// <summary>True when the RAGENativeUI panel was created and is visible.</summary>
        public bool IsPanelVisible
        {
            get { return _panel != null && _panel.Visible; }
        }

        /// <summary>
        /// Entry point used by the RPH console commands. Accepts the subcommand and its argument
        /// and also a full line such as "reload Dispatch" or "/eco diag".
        /// </summary>
        public static void HandleConsoleCommand(string action, string argument)
        {
            DevTools active = _active;
            if (active == null)
            {
                try { Rage.Game.Console.Print("[EcoCore] EcoDevTools no está inicializado."); }
                catch { }
                return;
            }

            string combined = ((action ?? string.Empty) + " " + (argument ?? string.Empty)).Trim();
            if (combined.Length == 0)
            {
                active.Enqueue(new ConsoleRequest("diag", string.Empty));
                return;
            }

            string[] tokens = combined.Split(new[] { ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            int start = 0;
            if (tokens.Length > 0 && string.Equals(tokens[0].TrimStart('/'), "eco", StringComparison.OrdinalIgnoreCase))
            {
                start = 1;
                if (tokens.Length == 1)
                {
                    active.Enqueue(new ConsoleRequest("diag", string.Empty));
                    return;
                }
            }

            string subcommand = tokens[start].TrimStart('/').ToLowerInvariant();
            string value = tokens.Length > start + 1 ? string.Join(" ", tokens, start + 1, tokens.Length - start - 1) : string.Empty;
            active.Enqueue(new ConsoleRequest(subcommand, value));
        }

        private void Enqueue(ConsoleRequest request)
        {
            if (_disposed) return;
            _commands.Enqueue(request);
        }

        /// <summary>Processes queued console requests and updates the RAGENativeUI panel. Call once per frame on the game thread.</summary>
        public void Tick()
        {
            if (_disposed) return;

            ConsoleRequest request;
            while (_commands.TryDequeue(out request))
            {
                try
                {
                    Execute(request);
                }
                catch (Exception ex)
                {
                    Print("[EcoCore] Error en el comando 'eco " + request.Subcommand + "': " + ex.Message);
                }
            }

            try
            {
                if (_panelKey != EcoKey.None)
                {
                    Keys vk = (Keys)((int)Keys.F1 + ((int)_panelKey - 1));
                    bool down = false;
                    try { down = Rage.Game.IsKeyDown(vk); } catch { down = false; }
                    if (down && !_panelKeyWasDown) TogglePanel();
                    _panelKeyWasDown = down;
                }
            }
            catch { }

            if (_panel == null) return;
            try
            {
                _pool.ProcessMenus();

                if (_refreshRequested)
                {
                    _refreshRequested = false;
                    RefreshPanel();
                }
                else if (_panel.Visible && (DateTime.UtcNow - _lastPanelRefreshUtc).TotalMilliseconds >= 2000)
                {
                    RefreshPanel();
                }
            }
            catch (Exception ex)
            {
                Print("[EcoCore] Error en el panel EcoDevTools: " + ex.Message);
            }
        }

        private void Execute(ConsoleRequest request)
        {
            switch (request.Subcommand)
            {
                case "diag":
                    PrintLines(EcoDiagnostics.FormatText(EcoDiagnostics.Capture(_kernel)));
                    break;

                case "reload":
                    if (string.IsNullOrWhiteSpace(request.Argument))
                    {
                        Print("Uso: eco reload <ResourceName>");
                        break;
                    }
                    string message;
                    bool reloaded = _kernel.ReloadResource(request.Argument, out message);
                    Print("[EcoCore] " + message);
                    if (reloaded && _panel != null && _panel.Visible) _refreshRequested = true;
                    break;

                case "panel":
                    TogglePanel();
                    break;

                case "help":
                    PrintUsage();
                    break;

                case "status":
                case "plate":
                case "id":
                case "bolo":
                case "radar":
                case "alpr":
                case "bac":
                case "fst":
                case "drugtest":
                case "booking":
                case "case":
                case "audit":
                case "rights":
                case "evidence":
                case "lab":
                case "cam":
                case "voice":
                case "interrogate":
                case "career":
                case "fleet":
                case "scene":
                case "mdt":
                case "callout":
                case "dialogue":
                case "stations":
                case "uniform":
                case "windows":
                case "multa":
                case "citation":
                case "citations":
                case "expediente":
                case "contrato":
                case "agente":
                case "officer":
                case "documentos":
                case "docs":
                case "radio":
                case "hablar":
                case "ambient":
                    try
                    {
                        _kernel.Events.Publish(new ConsoleCommandEvent(request.Subcommand, request.Argument) { Source = "EcoDevTools" });
                    }
                    catch (Exception ex)
                    {
                        Print("[EcoCore] No se pudo ejecutar 'eco " + request.Subcommand + "': " + ex.Message);
                    }
                    break;

                default:
                    Print("[EcoCore] Subcomando desconocido: '" + request.Subcommand + "'. Uso: eco diag | eco reload <Recurso> | eco panel | eco status <estado> | eco plate <matricula> | eco help");
                    break;
            }
        }

        private void TogglePanel()
        {
            if (_panel == null || !_panel.Visible)
            {
                EnsurePanel();
                RefreshPanel();
                _panel.Visible = true;
                Print("[EcoCore] Panel EcoDevTools abierto. Usa Back/ESC o 'eco panel' para cerrarlo.");
            }
            else
            {
                _panel.Visible = false;
                Print("[EcoCore] Panel EcoDevTools cerrado.");
            }
        }

        private void EnsurePanel()
        {
            if (_panel != null) return;

            _pool = new MenuPool();
            _panel = new UIMenu("EcoCore DevTools", "Bus de eventos y rendimiento");
            _panel.WidthOffset = 120;
            _panel.OnItemSelect += OnItemSelect;
            _pool.Add(_panel);
        }

        private void OnItemSelect(UIMenu sender, UIMenuItem selectedItem, int index)
        {
            if (sender != _panel || selectedItem == null) return;
            string text = selectedItem.Text ?? string.Empty;
            if (text.StartsWith("Actualizar", StringComparison.OrdinalIgnoreCase)) _refreshRequested = true;
        }

        private void RefreshPanel()
        {
            if (_panel == null) return;

            DiagnosticsSnapshot snapshot = EcoDiagnostics.Capture(_kernel);
            int selected = _panel.HasSelection ? _panel.CurrentSelection : 0;
            _panel.Clear();
            int count = 0;

            UIMenuItem refreshItem = new UIMenuItem("Actualizar ahora", "Vuelve a leer el estado del kernel.");
            refreshItem.RightLabel = "Refresh";
            _panel.AddItem(refreshItem);
            count++;

            UIMenuItem resourcesItem = new UIMenuItem("Recursos cargados: " + snapshot.LoadedResourceCount, "Recursos activos en el kernel.");
            resourcesItem.RightLabel = snapshot.LoadedResourceCount.ToString(CultureInfo.InvariantCulture);
            _panel.AddItem(resourcesItem);
            count++;

            UIMenuItem busItem = new UIMenuItem(
                "Suscripciones: " + snapshot.EventBus.TotalSubscribers + " en " + snapshot.EventBus.EventTypeCount + " tipo(s)",
                "Estado del bus de eventos (suscripciones activas).");
            busItem.RightLabel = snapshot.EventBus.TotalSubscribers.ToString(CultureInfo.InvariantCulture);
            _panel.AddItem(busItem);
            count++;

            UIMenuItem memoryItem = new UIMenuItem(
                "Memoria: WS " + FormatMb(snapshot.WorkingSetBytes) + " | gestionada " + FormatMb(snapshot.ManagedMemoryBytes),
                "Memoria del proceso: working set " + FormatMb(snapshot.WorkingSetBytes) +
                ", privada " + FormatMb(snapshot.PrivateMemoryBytes) +
                ", gestionada " + FormatMb(snapshot.ManagedMemoryBytes) +
                ", GC 0/1/2 " + snapshot.Gen0Collections + "/" + snapshot.Gen1Collections + "/" + snapshot.Gen2Collections + ".");
            _panel.AddItem(memoryItem);
            count++;

            count += AddSeparator("--- Bus de eventos ---");
            if (snapshot.EventBus.Subscriptions.Count == 0)
            {
                count += AddDisabled("(sin suscripciones)");
            }
            else
            {
                for (int i = 0; i < snapshot.EventBus.Subscriptions.Count; i++)
                {
                    EventSubscriptionInfo subscription = snapshot.EventBus.Subscriptions[i];
                    UIMenuItem item = new UIMenuItem(
                        subscription.ShortName + ": " + subscription.Subscribers,
                        "Tipo: " + subscription.EventType);
                    item.RightLabel = subscription.Subscribers.ToString(CultureInfo.InvariantCulture);
                    _panel.AddItem(item);
                    count++;
                }
            }

            count += AddSeparator("--- Rendimiento OnTick (ranking) ---");
            if (snapshot.TickRanking.Count == 0)
            {
                count += AddDisabled("(sin recursos)");
            }
            else
            {
                for (int i = 0; i < snapshot.TickRanking.Count; i++)
                {
                    ResourceStatistics resource = snapshot.TickRanking[i];
                    UIMenuItem item = new UIMenuItem(
                        (i + 1) + ". " + resource.ResourceName,
                        "Total " + FormatMs(resource.TotalTickMs) + " ms | media " + FormatMs(resource.AverageTickMs) +
                        " ms | max " + FormatMs(resource.MaxTickMs) + " ms | ticks " + resource.TickCount +
                        " | errores " + resource.ErrorCount);
                    item.RightLabel = FormatMs(resource.TotalTickMs) + " ms";
                    _panel.AddItem(item);
                    count++;
                }
            }

            _panel.RefreshIndex();
            if (count > 0)
            {
                int target = Math.Max(0, Math.Min(selected, count - 1));
                _panel.CurrentSelection = target;
            }
            _lastPanelRefreshUtc = DateTime.UtcNow;
        }

        private int AddSeparator(string text)
        {
            UIMenuItem item = new UIMenuItem(text, "Separa secciones del panel.");
            item.Enabled = false;
            _panel.AddItem(item);
            return 1;
        }

        private int AddDisabled(string text)
        {
            UIMenuItem item = new UIMenuItem(text);
            item.Enabled = false;
            _panel.AddItem(item);
            return 1;
        }

        private static string FormatMb(long bytes)
        {
            return (bytes / (1024d * 1024d)).ToString("0.0", CultureInfo.InvariantCulture) + " MB";
        }

        private static string FormatMs(double ms)
        {
            return ms.ToString("0.000", CultureInfo.InvariantCulture);
        }

        private void PrintUsage()
        {
            Print("EcoCore DevTools. Uso: eco diag | eco reload <Recurso> | eco panel | eco stations | eco uniform <cnp|uip|gc|samur> | eco multa <codigo> | eco expediente <tipo> | eco agente | eco radio <dialogo|hablar|parar> | eco ambient <status|start|attach|abort> | eco windows <down|up|toggle>");
        }

        private void PrintLines(string text)
        {
            string normalized = (text ?? string.Empty).Replace("\r\n", "\n").Replace('\r', '\n');
            string[] lines = normalized.Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                if (lines[i].Length > 0) Print(lines[i]);
            }
        }

        private void Print(string message)
        {
            if (string.IsNullOrEmpty(message)) return;
            Action<string> output = _consoleOutput;
            if (output != null)
            {
                try
                {
                    output(message);
                    return;
                }
                catch
                {
                }
            }
            try { Rage.Game.Console.Print(message); }
            catch { }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            if (_active == this) _active = null;
            if (_panel != null)
            {
                try { _panel.OnItemSelect -= OnItemSelect; }
                catch { }
                _panel.Visible = false;
            }
            if (_pool != null)
            {
                try { _pool.CloseAllMenus(); }
                catch { }
            }
            _panel = null;
            _pool = null;
        }
    }
}
