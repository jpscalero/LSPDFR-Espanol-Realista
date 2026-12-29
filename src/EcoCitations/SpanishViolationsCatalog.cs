using System;
using System.Collections.Generic;
using EcoCore.API;

namespace EcoCore.Resources.EcoCitations
{
    /// <summary>Loads the embedded or disk Spanish DGT/LSV/RGC/LO 4/2015 catalog cleanly without external dependencies.</summary>
    internal sealed class SpanishViolationsCatalog
    {
        private readonly List<ViolationCategory> _categories = new List<ViolationCategory>();
        private readonly List<ViolationEntry> _entries = new List<ViolationEntry>();

        public IReadOnlyList<ViolationCategory> Categories { get { return _categories; } }
        public IReadOnlyList<ViolationEntry> Entries { get { return _entries; } }

        public void Load(string resourceDirectory)
        {
            _categories.Clear();
            _entries.Clear();
            try
            {
                object parsed = EcoContent.LoadJson(
                    typeof(EcoCitationsResource).Assembly,
                    resourceDirectory ?? string.Empty,
                    "data/spanish_violations.json",
                    "EcoCore.Resources.EcoCitations.data.spanish_violations.json");
                Dictionary<string, object> root = EcoJson.AsObject(parsed);
                foreach (object rawCat in EcoJson.AsArray(root.ContainsKey("categories") ? root["categories"] : null))
                {
                    Dictionary<string, object> obj = EcoJson.AsObject(rawCat);
                    string id = EcoJson.GetString(obj, "id", string.Empty).Trim();
                    string label = EcoJson.GetString(obj, "label", id).Trim();
                    if (id.Length > 0) _categories.Add(new ViolationCategory { Id = id, Label = label });
                }
                foreach (object rawEntry in EcoJson.AsArray(root.ContainsKey("violations") ? root["violations"] : null))
                {
                    Dictionary<string, object> obj = EcoJson.AsObject(rawEntry);
                    string id = EcoJson.GetString(obj, "id", string.Empty).Trim();
                    if (id.Length == 0) continue;
                    _entries.Add(new ViolationEntry
                    {
                        Id = id,
                        Category = EcoJson.GetString(obj, "category", "conduccion"),
                        Code = EcoJson.GetString(obj, "code", "LSV / RGC"),
                        Title = EcoJson.GetString(obj, "title", id),
                        Description = EcoJson.GetString(obj, "description", string.Empty),
                        AmountEur = EcoJson.GetDouble(obj, "amountEur", 200d),
                        Points = EcoJson.GetInt(obj, "points", 0),
                        Immobilize = EcoJson.GetBool(obj, "immobilize", false),
                        CriminalOffense = EcoJson.GetBool(obj, "criminalOffense", false)
                    });
                }
            }
            catch { }

            if (_entries.Count == 0) SeedFallback();
        }

        public List<ViolationEntry> GetByCategory(string categoryId)
        {
            List<ViolationEntry> result = new List<ViolationEntry>();
            foreach (ViolationEntry entry in _entries)
            {
                if (string.Equals(entry.Category, categoryId, StringComparison.OrdinalIgnoreCase))
                    result.Add(entry);
            }
            return result;
        }

        public ViolationEntry Find(string query)
        {
            if (string.IsNullOrWhiteSpace(query)) return null;
            string q = query.Trim();
            foreach (ViolationEntry entry in _entries)
            {
                if (string.Equals(entry.Id, q, StringComparison.OrdinalIgnoreCase)) return entry;
            }
            foreach (ViolationEntry entry in _entries)
            {
                if (entry.Title.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0 ||
                    entry.Code.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0 ||
                    entry.Id.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0)
                    return entry;
            }
            return null;
        }

        private void SeedFallback()
        {
            _categories.Add(new ViolationCategory { Id = "velocidad", Label = "Velocidad (LSV / RGC)" });
            _categories.Add(new ViolationCategory { Id = "seguridad_ciudadana", Label = "Seguridad Ciudadana (LO 4/2015)" });
            _entries.Add(new ViolationEntry
            {
                Id = "VEL-300", Category = "velocidad", Code = "Art. 50 RGC · Art. 76.a LSV",
                Title = "Exceso de velocidad grave (+21 a +30 km/h)",
                Description = "Circular superando la velocidad máxima establecida.", AmountEur = 300d, Points = 2
            });
            _entries.Add(new ViolationEntry
            {
                Id = "SC-DES", Category = "seguridad_ciudadana", Code = "Art. 36.6 LO 4/2015",
                Title = "Desobediencia o resistencia a los agentes",
                Description = "Desobediencia o negativa a identificarse.", AmountEur = 601d, Points = 0
            });
        }
    }
}
