using System;
using System.Globalization;

namespace EcoCore.API
{
    /// <summary>Snapshot of the latest real subject/vehicle captured from LSPDFR, StopThePed or nearby world scan.</summary>
    public sealed class EcoLiveSubjectSnapshot
    {
        public string FullName = string.Empty;
        public string Forename = string.Empty;
        public string Surname = string.Empty;
        public string Gender = string.Empty;
        public string BirthDate = string.Empty;
        public string LicenseState = string.Empty;
        public bool Wanted;
        public int PriorsCount;
        public string VehiclePlate = string.Empty;
        public string VehicleModel = string.Empty;
        public string VehicleColor = string.Empty;
        public string VehicleOwner = string.Empty;
        public bool VehicleStolen;
        public string StreetName = string.Empty;
        public string ZoneName = string.Empty;
        public EcoVector3 Position;
        public bool IsInVehicle;
        public string SourcePlugin = string.Empty;
        public DateTime CapturedUtc = DateTime.UtcNow;
        public bool FromLiveGame;
    }

    /// <summary>Optional bridge extension providing live subject/vehicle capture from LSPDFR/RAGE without coupling EcoCore.API to game DLLs.</summary>
    public interface IEcoLiveContextProvider
    {
        bool TryGetLatestContext(out EcoLiveSubjectSnapshot snapshot);
        bool TryScanClosestStoppedSubject(double maxRadius, out EcoLiveSubjectSnapshot snapshot);
        bool TryGetPlayerVehicleState(out string modelName, out string plate, out double fuelPercent, out double bodyHealthPercent, out double engineHealthPercent);
    }

    /// <summary>Optional bridge extension providing real physical station work: armory loadouts, vehicle workshop, hygiene and cell custody.</summary>
    public interface IEcoStationWork
    {
        bool EquipArmoryLoadout(string corp, string loadoutId, out string summary, out string error);
        bool ReturnArmoryWeapons(out string error);
        bool CleanAndRestorePlayer(bool fullArmor, out string error);
        bool ServicePlayerVehicle(bool repair, bool wash, bool refuel, int windowTint, out string summary, out string error);
        bool SpawnStationPrisoner(string caseNumber, string name, EcoVector3 cellPosition, out int handle, out string error);
        bool ReleaseStationPrisoner(int handle);
        bool TrySitAtComputer(EcoVector3 deskPosition, float heading);
    }

    /// <summary>Deterministic Spanish DNI and NIE generator and modulo-23 validator shared across EcoSystem.</summary>
    public static class SpanishDniHelper
    {
        private static readonly string Letters = "TRWAGMYFPDXBNJZSQVHLCKE";

        public static string GenerateDni(string seed)
        {
            uint hash = StableHash(seed ?? string.Empty);
            int number = 10000000 + (int)(hash % 89999999u);
            return number.ToString("00000000", CultureInfo.InvariantCulture) + Letters[number % 23];
        }

        public static string GenerateNie(string seed)
        {
            uint hash = StableHash((seed ?? string.Empty) + "|nie");
            int prefixIndex = (int)(hash % 3u);
            char prefix = "XYZ"[prefixIndex];
            int number = 1000000 + (int)((hash >> 8) % 8999999u);
            int combined = prefixIndex * 10000000 + number;
            return prefix + number.ToString("0000000", CultureInfo.InvariantCulture) + Letters[combined % 23];
        }

        public static bool IsValidDni(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return false;
            string v = value.Trim().ToUpperInvariant();
            if (v.Length != 9) return false;
            for (int i = 0; i < 8; i++) if (!char.IsDigit(v[i])) return false;
            int number;
            if (!int.TryParse(v.Substring(0, 8), NumberStyles.Integer, CultureInfo.InvariantCulture, out number)) return false;
            return v[8] == Letters[number % 23];
        }

        public static bool IsValidNie(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return false;
            string v = value.Trim().ToUpperInvariant();
            if (v.Length != 9) return false;
            int prefixIndex = v[0] == 'X' ? 0 : v[0] == 'Y' ? 1 : v[0] == 'Z' ? 2 : -1;
            if (prefixIndex < 0) return false;
            for (int i = 1; i < 8; i++) if (!char.IsDigit(v[i])) return false;
            int number;
            if (!int.TryParse(v.Substring(1, 7), NumberStyles.Integer, CultureInfo.InvariantCulture, out number)) return false;
            int combined = prefixIndex * 10000000 + number;
            return v[8] == Letters[combined % 23];
        }

        public static bool IsValidSpanishIdentifier(string value)
        {
            return IsValidDni(value) || IsValidNie(value);
        }

        private static uint StableHash(string text)
        {
            unchecked
            {
                uint hash = 2166136261u;
                string value = text ?? string.Empty;
                for (int i = 0; i < value.Length; i++) { hash ^= value[i]; hash *= 16777619u; }
                return hash == 0 ? 1u : hash;
            }
        }
    }
}
