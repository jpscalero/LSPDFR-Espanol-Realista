using System;
using System.Collections.Generic;

namespace EcoCore.API
{
    /// <summary>
    /// Configuration of one resource (config.json). Keys are dotted paths into the JSON document,
    /// for example "dispatch.intervalSeconds" or "enabled". A root key can also be read directly.
    /// </summary>
    public interface IEcoConfig
    {
        /// <summary>Name of the resource that owns this configuration.</summary>
        string ResourceName { get; }

        /// <summary>Full path of config.json, or null for an in-memory configuration.</summary>
        string FilePath { get; }

        /// <summary>UTC time of the last successful load, or <see cref="DateTimeOffset.MinValue"/> if none succeeded.</summary>
        DateTimeOffset LastLoadedAt { get; }

        /// <summary>Error message of the last failed reload, or null.</summary>
        string LastError { get; }

        /// <summary>True when the key exists and its value is not null.</summary>
        bool Has(string key);

        /// <summary>Returns the raw value of a key (string, bool, long, double, dictionary, list) or null.</summary>
        object GetRaw(string key);

        /// <summary>Returns a section (JSON object) as a dictionary, or an empty dictionary when missing.</summary>
        IReadOnlyDictionary<string, object> GetSection(string key);

        /// <summary>Returns an array of JSON objects (for example a list of templates). Never returns null.</summary>
        IReadOnlyList<IReadOnlyDictionary<string, object>> GetObjectList(string key);

        string GetString(string key, string defaultValue = "");
        bool GetBool(string key, bool defaultValue = false);

        /// <summary>Reads an integer. Returns the default when the key is missing or has another type.</summary>
        int GetInt(string key, int defaultValue = 0);

        /// <summary>Reads an integer and clamps it to [min, max].</summary>
        int GetInt(string key, int defaultValue, int min, int max);

        /// <summary>Reads a number. Returns the default when the key is missing or has another type.</summary>
        double GetDouble(string key, double defaultValue = 0d);

        /// <summary>Reads a number and clamps it to [min, max].</summary>
        double GetDouble(string key, double defaultValue, double min, double max);

        /// <summary>Reads a list of strings. A single string value is returned as a one-item list.</summary>
        IReadOnlyList<string> GetStringList(string key);

        /// <summary>Re-reads the configuration file. On failure the previous values are kept. Returns true on success.</summary>
        bool Reload();

        /// <summary>Raised after every reload attempt (manual or hot reload).</summary>
        event EventHandler<ConfigReloadedEventArgs> Reloaded;
    }

    /// <summary>Arguments of the <see cref="IEcoConfig.Reloaded"/> event.</summary>
    public sealed class ConfigReloadedEventArgs : EventArgs
    {
        public ConfigReloadedEventArgs(string resourceName, string filePath, bool succeeded, string error)
        {
            ResourceName = resourceName;
            FilePath = filePath;
            Succeeded = succeeded;
            Error = error;
        }

        public string ResourceName { get; private set; }
        public string FilePath { get; private set; }
        public bool Succeeded { get; private set; }
        public string Error { get; private set; }
    }

    /// <summary>Read access to the global ecocore.ini file.</summary>
    public interface IEcoGlobalConfig
    {
        /// <summary>Full path of ecocore.ini.</summary>
        string FilePath { get; }

        string GetString(string section, string key, string defaultValue = "");
        int GetInt(string section, string key, int defaultValue = 0, int min = int.MinValue, int max = int.MaxValue);
        bool GetBool(string section, string key, bool defaultValue = false);

        /// <summary>Re-reads ecocore.ini from disk.</summary>
        void Reload();

        /// <summary>Raised after <see cref="Reload"/> finishes.</summary>
        event EventHandler Reloaded;
    }
}
