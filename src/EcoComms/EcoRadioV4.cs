using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using EcoCore.API;

namespace EcoCore.Resources.EcoComms
{
    /// <summary>Schedules short city transmissions only while on duty and the channel is free.</summary>
    public sealed class AmbientRadioChatter
    {
        private readonly Random _random;
        private readonly List<string> _files = new List<string>();
        private DateTime _next = DateTime.MinValue;
        private int _last = -1;
        public bool Enabled = true;
        public int MinSeconds = 45, MaxSeconds = 120;
        public float Volume = .42f;
        public AmbientRadioChatter(int seed) { _random = new Random(seed); }
        public void SetFiles(IEnumerable<string> files) { _files.Clear(); if (files != null) _files.AddRange(files); _next = DateTime.MinValue; _last = -1; }
        public void Reset() { _next = DateTime.MinValue; }
        private DateTime Next(DateTime now)
        {
            int min = Math.Max(1, MinSeconds), max = Math.Max(min, MaxSeconds);
            return now.AddSeconds(_random.Next(min, max + 1));
        }
        public string Tick(DateTime now, bool onDuty, bool paused, IEcoAudioBridge audio)
        {
            if (!Enabled || !onDuty || paused || _files.Count == 0 || audio == null)
            { Reset(); return null; }
            if (_next == DateTime.MinValue) { _next = Next(now); return null; }
            if (now < _next) return null;
            _next = Next(now);
            if (audio.IsBusActive(EcoAudioBus.Critical) || audio.IsBusActive(EcoAudioBus.Dispatch)) return null;
            int index = _random.Next(_files.Count);
            if (index == _last && _files.Count > 1) index = (index + 1 + _random.Next(_files.Count - 1)) % _files.Count;
            _last = index;
            return _files[index];
        }
    }

    /// <summary>Builds a sequence only when every required prerecorded fragment exists.</summary>
    public sealed class EcoSpeechStitcher
    {
        private readonly Dictionary<string, string> _clips = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public void Load(string directory)
        {
            _clips.Clear();
            string manifest = Path.Combine(directory, "voices_manifest.json");
            if (!File.Exists(manifest)) return;
            object parsed;
            if (!EcoJson.TryParse(File.ReadAllText(manifest, Encoding.UTF8), out parsed)) return;
            Dictionary<string, object> root = EcoJson.AsObject(parsed);
            object raw;
            if (!root.TryGetValue("entries", out raw)) return;
            foreach (object item in EcoJson.AsArray(raw))
            {
                Dictionary<string, object> entry = EcoJson.AsObject(item);
                string key = EcoJson.GetString(entry, "key", "");
                string file = EcoJson.GetString(entry, "file", "");
                if (key.Length == 0 || Path.GetFileName(file) != file) continue;
                string path = Path.Combine(directory, file);
                if (File.Exists(path) && !_clips.ContainsKey(key)) _clips.Add(key, path);
            }
        }
        public bool TryPlate(string plate, string zoneCode, string statusKey, out string[] paths)
        { return TryPlate(plate,zoneCode,statusKey,null,null,out paths); }

        public bool TryPlate(string plate, string zoneCode, string statusKey, string vehicleType, string color, out string[] paths)
        {
            paths = null;
            if (string.IsNullOrWhiteSpace(plate)) return false;
            List<string> keys = new List<string> { "prefix_plate" };
            foreach (char c in plate.ToUpperInvariant())
            {
                if (c >= '0' && c <= '9') keys.Add("digit_" + c);
                else if (c >= 'A' && c <= 'Z') keys.Add("letter_" + char.ToLowerInvariant(c));
                else if (c != ' ' && c != '-') return false;
            }
            if (keys.Count == 1) return false;
            if (!string.IsNullOrWhiteSpace(vehicleType)) keys.Add("type_" + vehicleType.ToLowerInvariant());
            if (!string.IsNullOrWhiteSpace(color)) keys.Add("color_" + color.ToLowerInvariant());
            if (!string.IsNullOrWhiteSpace(zoneCode)) keys.Add("zone_" + zoneCode.ToUpperInvariant());
            if (!string.IsNullOrWhiteSpace(statusKey)) keys.Add("status_" + statusKey.ToLowerInvariant());
            else keys.Add("suffix_confirm");
            List<string> result = new List<string>();
            foreach (string key in keys)
            {
                string path;
                if (!_clips.TryGetValue(key, out path)) return false;
                result.Add(path);
            }
            paths = result.ToArray();
            return true;
        }
    }
}
