using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;

namespace EcoCore.Plugin
{
    /// <summary>
    /// Resolves the folder that contains EcoCore.Plugin.dll. LSPDFR loads plugin assemblies from
    /// memory, so <see cref="Assembly.Location"/> can be empty and the application base can differ
    /// from the game folder. Each candidate is accepted only when it contains EcoCore.Plugin.dll
    /// or the EcoSystem\Resources folder, so the game root is never chosen by mistake.
    /// </summary>
    internal static class PluginPaths
    {
        private static readonly object Sync = new object();
        private static string _pluginDirectory;

        public static string PluginDirectory
        {
            get
            {
                string directory = _pluginDirectory;
                if (directory != null) return directory;
                lock (Sync)
                {
                    if (_pluginDirectory == null) _pluginDirectory = Resolve();
                    return _pluginDirectory;
                }
            }
        }

        private static string Resolve()
        {
            var candidates = new List<string>();
            try
            {
                string location = Assembly.GetExecutingAssembly().Location;
                if (!string.IsNullOrEmpty(location)) Add(candidates, Path.GetDirectoryName(location));
            }
            catch { }

            try
            {
                string codeBase = Assembly.GetExecutingAssembly().CodeBase;
                if (!string.IsNullOrEmpty(codeBase) && codeBase.StartsWith("file:", StringComparison.OrdinalIgnoreCase))
                    Add(candidates, Path.GetDirectoryName(new Uri(codeBase).LocalPath));
            }
            catch { }

            try
            {
                string lspdfrLocation = typeof(LSPD_First_Response.Mod.API.Functions).Assembly.Location;
                if (!string.IsNullOrEmpty(lspdfrLocation))
                {
                    string lspdfrDir = Path.GetDirectoryName(lspdfrLocation);
                    Add(candidates, Path.Combine(lspdfrDir, "LSPDFR"));
                    Add(candidates, lspdfrDir);
                }
            }
            catch { }

            try
            {
                string setupBase = AppDomain.CurrentDomain.SetupInformation.ApplicationBase;
                Add(candidates, Path.Combine(setupBase, "plugins", "LSPDFR"));
                Add(candidates, setupBase);
                Add(candidates, Path.Combine(setupBase, "LSPDFR"));
            }
            catch { }

            try
            {
                string baseDirectory = AppDomain.CurrentDomain.BaseDirectory;
                Add(candidates, Path.Combine(baseDirectory, "plugins", "LSPDFR"));
                Add(candidates, baseDirectory);
            }
            catch { }

            try
            {
                string current = Environment.CurrentDirectory;
                Add(candidates, Path.Combine(Path.Combine(current, "plugins"), "LSPDFR"));
                Add(candidates, Path.Combine(Path.Combine(current, "Plugins"), "LSPDFR"));
                Add(candidates, current);
            }
            catch { }

            string chosen = null;
            var report = new StringBuilder();
            for (int i = 0; i < candidates.Count; i++)
            {
                string candidate = candidates[i];
                bool valid = IsPluginDirectory(candidate);
                report.AppendLine("candidate: " + candidate + " -> " + (valid ? "OK" : "no"));
                if (valid && chosen == null) chosen = candidate;
            }
            if (chosen == null) chosen = ".";
            report.AppendLine("chosen: " + chosen);

            try { File.WriteAllText(Path.Combine(Path.GetTempPath(), "ecocore-paths.log"), report.ToString()); }
            catch { }

            return chosen;
        }

        private static void Add(List<string> candidates, string candidate)
        {
            if (string.IsNullOrWhiteSpace(candidate)) return;
            string full;
            try { full = Path.GetFullPath(candidate); }
            catch { return; }
            for (int i = 0; i < candidates.Count; i++)
            {
                if (string.Equals(candidates[i], full, StringComparison.OrdinalIgnoreCase)) return;
            }
            candidates.Add(full);
        }

        private static bool IsPluginDirectory(string directory)
        {
            try
            {
                if (File.Exists(Path.Combine(directory, "EcoCore.Plugin.dll"))) return true;
                return Directory.Exists(Path.Combine(Path.Combine(directory, "EcoSystem"), "Resources"));
            }
            catch { return false; }
        }
    }
}
