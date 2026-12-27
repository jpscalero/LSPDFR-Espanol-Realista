using System;
using System.IO;
using System.Runtime.InteropServices;

namespace EcoCore.Plugin
{
    /// <summary>
    /// Preloads the native SQLite interop library. LSPDFR loads System.Data.SQLite.dll from memory,
    /// so its default search for x64\SQLite.Interop.dll next to the assembly fails. Once the library
    /// is loaded by its full path, System.Data.SQLite finds it by name.
    /// </summary>
    internal static class NativeSqlite
    {
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr LoadLibraryW(string path);

        private static readonly object Sync = new object();
        private static bool _tried;

        public static void EnsureLoaded(string pluginDirectory)
        {
            lock (Sync)
            {
                if (_tried) return;
                _tried = true;

                try
                {
                    string arch = IntPtr.Size == 8 ? "x64" : "x86";
                    string path = Path.Combine(Path.Combine(pluginDirectory, arch), "SQLite.Interop.dll");
                    if (File.Exists(path)) LoadLibraryW(path);
                }
                catch { }
            }
        }
    }
}
