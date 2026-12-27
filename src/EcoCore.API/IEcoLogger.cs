using System;

namespace EcoCore.API
{
    /// <summary>Log verbosity levels, from most verbose to silent.</summary>
    public enum LogLevel
    {
        Debug = 0,
        Info = 1,
        Warn = 2,
        Error = 3,
        Off = 4
    }

    /// <summary>Simple logger contract. Implementations must never throw.</summary>
    public interface IEcoLogger
    {
        void Debug(string message);
        void Info(string message);
        void Warn(string message);
        void Error(string message, Exception exception = null);
    }
}
