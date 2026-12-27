using System;
using System.IO;

namespace EcoCore.Tests.TestHelpers
{
    internal static class TestPaths
    {
        public static string RepoRoot
        {
            get
            {
                DirectoryInfo directory = new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory);
                while (directory != null)
                {
                    if (File.Exists(Path.Combine(directory.FullName, "EcoSystem.sln"))) return directory.FullName;
                    directory = directory.Parent;
                }
                throw new InvalidOperationException("Repository root (EcoSystem.sln) was not found from " + AppDomain.CurrentDomain.BaseDirectory);
            }
        }

        public static string ReadFrameworkSchema()
        {
            return File.ReadAllText(Path.Combine(RepoRoot, "sql", "schema.sql"));
        }
    }
}
