using Rage.Attributes;

namespace EcoDevTools
{
    /// <summary>
    /// RAGE Plugin Hook console command "eco". Usage: eco diag | eco reload &lt;ResourceName&gt; | eco panel.
    /// The commands are queued and executed on the game thread by <see cref="DevTools.Tick"/>.
    /// </summary>
    public static class EcoConsoleCommands
    {
        [ConsoleCommand(Name = "eco", Description = "EcoCore DevTools. Uso: eco diag | eco reload <ResourceName> | eco panel")]
        public static void Command_Eco(
            [ConsoleCommandParameter(Description = "Subcomando: diag, reload o panel. Por defecto diag.")] string action = "diag",
            [ConsoleCommandParameter(Description = "Nombre del recurso (para reload).")] string argument = "")
        {
            DevTools.HandleConsoleCommand(action, argument);
        }
    }

    /// <summary>
    /// Alternative single-word commands, registered as a fallback in case the RPH build does
    /// not accept optional parameters in console command methods.
    /// </summary>
    public static class EcoConsoleCommandsFallback
    {
        [ConsoleCommand(Name = "eco_diag", Description = "EcoCore DevTools: muestra el diagnostico del kernel.")]
        public static void Command_EcoDiag()
        {
            DevTools.HandleConsoleCommand("diag", string.Empty);
        }

        [ConsoleCommand(Name = "eco_reload", Description = "EcoCore DevTools: recarga un recurso en caliente.")]
        public static void Command_EcoReload(
            [ConsoleCommandParameter(Description = "Nombre del recurso a recargar.")] string resourceName)
        {
            DevTools.HandleConsoleCommand("reload", resourceName);
        }

        [ConsoleCommand(Name = "eco_panel", Description = "EcoCore DevTools: abre o cierra el panel en juego.")]
        public static void Command_EcoPanel()
        {
            DevTools.HandleConsoleCommand("panel", string.Empty);
        }
    }
}
