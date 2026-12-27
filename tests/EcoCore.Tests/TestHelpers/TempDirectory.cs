using System;
using System.IO;
using System.Threading;

namespace EcoCore.Tests.TestHelpers
{
    internal sealed class TempDirectory : IDisposable
    {
        public TempDirectory()
        {
            Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "EcoCoreTests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path);
        }

        public string Path { get; private set; }

        public string Combine(params string[] parts)
        {
            string result = Path;
            for (int i = 0; i < parts.Length; i++) result = System.IO.Path.Combine(result, parts[i]);
            return result;
        }

        public string CreateSubdirectory(string relativePath)
        {
            string full = Combine(relativePath.Split('/', '\\'));
            Directory.CreateDirectory(full);
            return full;
        }

        public void Dispose()
        {
            for (int attempt = 0; attempt < 10; attempt++)
            {
                try
                {
                    if (!Directory.Exists(Path)) return;
                    Directory.Delete(Path, true);
                    return;
                }
                catch (IOException) { Thread.Sleep(50); }
                catch (UnauthorizedAccessException) { Thread.Sleep(50); }
            }
        }
    }
}
