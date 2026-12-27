using System;
using System.Globalization;
using System.IO;
using System.Text;
using EcoCore.API;

namespace EcoCore.Logging
{
    /// <summary>Thread-safe file logger with size rotation and an optional console sink. Never throws.</summary>
    public sealed class EcoLogger : IEcoLogger, IDisposable
    {
        private readonly object _sync = new object();
        private readonly string _directory;
        private readonly string _fileName;
        private readonly long _maxBytes;
        private readonly int _maxFiles;
        private StreamWriter _writer;
        private bool _disposed;
        private LogLevel _minLevel;
        private Action<string> _consoleSink;

        public EcoLogger(string directory, string fileName, LogLevel minLevel, Action<string> consoleSink = null, long maxBytes = 2 * 1024 * 1024, int maxFiles = 3)
        {
            if (string.IsNullOrWhiteSpace(directory)) throw new ArgumentException("A log directory is required.", "directory");
            if (string.IsNullOrWhiteSpace(fileName)) throw new ArgumentException("A log file name is required.", "fileName");

            _directory = directory;
            _fileName = fileName;
            _maxBytes = Math.Max(4096, maxBytes);
            _maxFiles = Math.Max(1, maxFiles);
            _minLevel = minLevel;
            _consoleSink = consoleSink;

            Directory.CreateDirectory(_directory);
            LogFilePath = Path.Combine(_directory, _fileName);
        }

        public string LogFilePath { get; private set; }

        public LogLevel MinLevel
        {
            get { lock (_sync) return _minLevel; }
            set { lock (_sync) _minLevel = value; }
        }

        public void Configure(LogLevel minLevel, Action<string> consoleSink)
        {
            lock (_sync)
            {
                _minLevel = minLevel;
                _consoleSink = consoleSink;
            }
        }

        public void Debug(string message) { Write(LogLevel.Debug, "EcoCore", message, null); }
        public void Info(string message) { Write(LogLevel.Info, "EcoCore", message, null); }
        public void Warn(string message) { Write(LogLevel.Warn, "EcoCore", message, null); }
        public void Error(string message, Exception exception = null) { Write(LogLevel.Error, "EcoCore", message, exception); }

        internal void Write(LogLevel level, string source, string message, Exception exception)
        {
            Action<string> sink = null;
            string consoleText = null;

            lock (_sync)
            {
                if (_disposed || _minLevel == LogLevel.Off || level < _minLevel) return;
                try
                {
                    string line = FormatLine(level, source, message);
                    if (exception != null) line += Environment.NewLine + exception;
                    AppendLine(line);

                    if (_consoleSink != null)
                    {
                        sink = _consoleSink;
                        consoleText = FormatLine(level, source, message);
                        if (exception != null) consoleText += " | " + exception.GetType().Name + ": " + exception.Message;
                    }
                }
                catch
                {
                    // Logging must never break the game or the caller.
                }
            }

            if (sink != null)
            {
                try { sink(consoleText); }
                catch { }
            }
        }

        private static string FormatLine(LogLevel level, string source, string message)
        {
            string levelText;
            switch (level)
            {
                case LogLevel.Debug: levelText = "DEBUG"; break;
                case LogLevel.Warn: levelText = "WARN "; break;
                case LogLevel.Error: levelText = "ERROR"; break;
                default: levelText = "INFO "; break;
            }
            return string.Format(
                CultureInfo.InvariantCulture,
                "{0:yyyy-MM-dd HH:mm:ss.fff} [{1}] [{2}] {3}",
                DateTime.Now,
                levelText,
                string.IsNullOrEmpty(source) ? "EcoCore" : source,
                message ?? string.Empty);
        }

        private void AppendLine(string line)
        {
            if (_writer == null) OpenWriter();
            int byteCount = Encoding.UTF8.GetByteCount(line) + 2;
            if (_maxBytes > 0 && _writer.BaseStream.Length > 0 && _writer.BaseStream.Length + byteCount > _maxBytes)
            {
                Rotate();
            }
            _writer.WriteLine(line);
            _writer.Flush();
        }

        private void OpenWriter()
        {
            FileStream stream = new FileStream(LogFilePath, FileMode.Append, FileAccess.Write, FileShare.ReadWrite);
            _writer = new StreamWriter(stream, new UTF8Encoding(false));
        }

        private void CloseWriter()
        {
            if (_writer == null) return;
            try { _writer.Dispose(); }
            catch { }
            _writer = null;
        }

        private void Rotate()
        {
            CloseWriter();
            string baseName = Path.GetFileNameWithoutExtension(_fileName);
            string extension = Path.GetExtension(_fileName);
            if (string.IsNullOrEmpty(extension)) extension = ".log";

            try
            {
                if (_maxFiles <= 1)
                {
                    if (File.Exists(LogFilePath)) File.Delete(LogFilePath);
                }
                else
                {
                    string oldest = Path.Combine(_directory, baseName + "." + (_maxFiles - 1) + extension);
                    if (File.Exists(oldest)) File.Delete(oldest);

                    for (int i = _maxFiles - 2; i >= 1; i--)
                    {
                        string from = Path.Combine(_directory, baseName + "." + i + extension);
                        string to = Path.Combine(_directory, baseName + "." + (i + 1) + extension);
                        if (File.Exists(from)) File.Move(from, to);
                    }

                    if (File.Exists(LogFilePath))
                        File.Move(LogFilePath, Path.Combine(_directory, baseName + ".1" + extension));
                }
            }
            catch
            {
                // If rotation fails we keep appending to the current file.
            }

            OpenWriter();
        }

        public void Dispose()
        {
            lock (_sync)
            {
                if (_disposed) return;
                _disposed = true;
                CloseWriter();
            }
        }
    }

    /// <summary>Logger wrapper that prefixes every message with a source name.</summary>
    internal sealed class ScopedLogger : IEcoLogger
    {
        private readonly EcoLogger _inner;
        private readonly string _source;

        public ScopedLogger(EcoLogger inner, string source)
        {
            _inner = inner;
            _source = source;
        }

        public void Debug(string message) { _inner.Write(LogLevel.Debug, _source, message, null); }
        public void Info(string message) { _inner.Write(LogLevel.Info, _source, message, null); }
        public void Warn(string message) { _inner.Write(LogLevel.Warn, _source, message, null); }
        public void Error(string message, Exception exception = null) { _inner.Write(LogLevel.Error, _source, message, exception); }
    }
}
