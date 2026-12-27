using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using EcoCore.API;

namespace EcoCore.Diagnostics
{
    /// <summary>Captures kernel diagnostics and formats them for the developer console command.</summary>
    public static class EcoDiagnostics
    {
        public static DiagnosticsSnapshot Capture(EcoKernel kernel)
        {
            if (kernel == null) throw new ArgumentNullException("kernel");

            DiagnosticsSnapshot snapshot = new DiagnosticsSnapshot();
            snapshot.CapturedAt = DateTimeOffset.UtcNow;
            snapshot.IsStarted = kernel.IsStarted;

            try
            {
                Process process = Process.GetCurrentProcess();
                snapshot.WorkingSetBytes = process.WorkingSet64;
                snapshot.PrivateMemoryBytes = process.PrivateMemorySize64;
                process.Dispose();
            }
            catch
            {
            }
            snapshot.ManagedMemoryBytes = GC.GetTotalMemory(false);
            snapshot.Gen0Collections = GC.CollectionCount(0);
            snapshot.Gen1Collections = GC.CollectionCount(1);
            snapshot.Gen2Collections = GC.CollectionCount(2);

            snapshot.EventBus = kernel.EventBus != null ? kernel.EventBus.GetStatistics() : new EventBusStatistics(null);

            EcoCore.Resources.ResourceManager resources = kernel.ResourceManager;
            List<ResourceStatistics> loaded = new List<ResourceStatistics>();
            if (resources != null)
            {
                IReadOnlyList<ResourceStatistics> stats = resources.GetStatistics();
                for (int i = 0; i < stats.Count; i++) loaded.Add(stats[i]);
            }
            snapshot.Resources = loaded;
            snapshot.LoadedResourceCount = loaded.Count;

            List<ResourceStatistics> ranking = new List<ResourceStatistics>(loaded);
            ranking.Sort(delegate(ResourceStatistics a, ResourceStatistics b)
            {
                int byTotal = b.TotalTickMs.CompareTo(a.TotalTickMs);
                if (byTotal != 0) return byTotal;
                int byTicks = b.TickCount.CompareTo(a.TickCount);
                if (byTicks != 0) return byTicks;
                return string.Compare(a.ResourceName, b.ResourceName, StringComparison.OrdinalIgnoreCase);
            });
            snapshot.TickRanking = ranking;

            snapshot.DatabasePath = kernel.DatabasePath ?? string.Empty;
            snapshot.DatabaseSizeBytes = GetFileSize(snapshot.DatabasePath);
            return snapshot;
        }

        private static long GetFileSize(string path)
        {
            try
            {
                if (!string.IsNullOrEmpty(path) && File.Exists(path)) return new FileInfo(path).Length;
            }
            catch
            {
            }
            return 0;
        }

        /// <summary>Builds the plain text report printed by /eco diag.</summary>
        public static string FormatText(DiagnosticsSnapshot snapshot)
        {
            if (snapshot == null) throw new ArgumentNullException("snapshot");

            StringBuilder sb = new StringBuilder();
            sb.AppendLine("=== EcoCore diag (" + snapshot.CapturedAt.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + " UTC) ===");
            sb.AppendLine("Estado: " + (snapshot.IsStarted ? "iniciado" : "detenido") +
                " | Recursos cargados: " + snapshot.LoadedResourceCount +
                " | Base de datos: " + (string.IsNullOrEmpty(snapshot.DatabasePath) ? "(ninguna)" : snapshot.DatabasePath) + " (" + FormatKb(snapshot.DatabaseSizeBytes) + ")");
            sb.AppendLine("Memoria: working set " + FormatMb(snapshot.WorkingSetBytes) +
                " | privada " + FormatMb(snapshot.PrivateMemoryBytes) +
                " | gestionada " + FormatMb(snapshot.ManagedMemoryBytes) +
                " | GC 0/1/2: " + snapshot.Gen0Collections + "/" + snapshot.Gen1Collections + "/" + snapshot.Gen2Collections);
            sb.AppendLine("Suscripciones a eventos (total " + snapshot.EventBus.TotalSubscribers + " en " + snapshot.EventBus.EventTypeCount + " tipo(s)):");

            if (snapshot.EventBus.Subscriptions.Count == 0)
            {
                sb.AppendLine("  (sin suscripciones)");
            }
            else
            {
                for (int i = 0; i < snapshot.EventBus.Subscriptions.Count; i++)
                {
                    EventSubscriptionInfo sub = snapshot.EventBus.Subscriptions[i];
                    sb.AppendLine("  - " + sub.ShortName + ": " + sub.Subscribers);
                }
            }

            sb.AppendLine("Recursos cargados:");
            if (snapshot.Resources.Count == 0)
            {
                sb.AppendLine("  (ninguno)");
            }
            else
            {
                for (int i = 0; i < snapshot.Resources.Count; i++)
                {
                    ResourceStatistics resource = snapshot.Resources[i];
                    sb.AppendLine("  - " + resource.ResourceName + " v" + resource.Version + " (" + resource.AssemblyPath + ")");
                }
            }

            sb.AppendLine("Ranking OnTick (por tiempo total):");
            if (snapshot.TickRanking.Count == 0)
            {
                sb.AppendLine("  (ninguno)");
            }
            else
            {
                for (int i = 0; i < snapshot.TickRanking.Count; i++)
                {
                    ResourceStatistics resource = snapshot.TickRanking[i];
                    sb.AppendLine("  " + (i + 1) + ". " + resource.ResourceName +
                        " — total " + FormatMs(resource.TotalTickMs, "0.000") +
                        " ms | media " + FormatMs(resource.AverageTickMs, "0.000") +
                        " ms | max " + FormatMs(resource.MaxTickMs, "0.000") +
                        " ms | ultimo " + FormatMs(resource.LastTickMs, "0.000") +
                        " ms | ticks " + resource.TickCount +
                        " | errores " + resource.ErrorCount +
                        " | over budget " + resource.OverBudgetCount);
                }
            }
            return sb.ToString();
        }

        private static string FormatKb(long bytes)
        {
            return (bytes / 1024d).ToString("0.0", CultureInfo.InvariantCulture) + " KB";
        }

        private static string FormatMb(long bytes)
        {
            return (bytes / (1024d * 1024d)).ToString("0.0", CultureInfo.InvariantCulture) + " MB";
        }

        private static string FormatMs(double ms, string format)
        {
            return ms.ToString(format, CultureInfo.InvariantCulture);
        }
    }
}
