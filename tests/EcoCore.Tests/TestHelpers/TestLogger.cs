using System;
using System.Collections.Generic;
using EcoCore.API;

namespace EcoCore.Tests.TestHelpers
{
    internal sealed class TestLogger : IEcoLogger
    {
        private readonly List<string> _lines = new List<string>();

        public IReadOnlyList<string> Lines
        {
            get { lock (_lines) return _lines.ToArray(); }
        }

        public void Debug(string message) { Add("DEBUG", message, null); }
        public void Info(string message) { Add("INFO", message, null); }
        public void Warn(string message) { Add("WARN", message, null); }
        public void Error(string message, Exception exception = null) { Add("ERROR", message, exception); }

        public bool Contains(string fragment)
        {
            lock (_lines)
            {
                for (int i = 0; i < _lines.Count; i++)
                {
                    if (_lines[i].IndexOf(fragment, StringComparison.OrdinalIgnoreCase) >= 0) return true;
                }
                return false;
            }
        }

        private void Add(string level, string message, Exception exception)
        {
            lock (_lines)
            {
                _lines.Add(level + ": " + message + (exception != null ? " | " + exception.GetType().Name + ": " + exception.Message : string.Empty));
            }
        }
    }
}
