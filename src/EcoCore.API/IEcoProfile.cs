using System.Collections.Generic;

namespace EcoCore.API
{
    /// <summary>Regional profile (us_sa / es) with agencies, units, rights and legal settings.</summary>
    public interface IEcoProfile
    {
        string Id { get; }
        string RegionName { get; }
        string Language { get; }
        string MeasurementSystem { get; }
        string SpeedUnit { get; }
        string BacUnit { get; }
        double BacLimit { get; }
        string CurrencySymbol { get; }
        IReadOnlyList<string> Agencies { get; }
        IReadOnlyList<string> SeriousViolations { get; }
        IReadOnlyDictionary<string, string> ZoneAgencies { get; }

        /// <summary>Maps a zone name to an agency using the profile zoneAgencies table.</summary>
        string ResolveAgency(string zone);

        /// <summary>Reads a localized text from the profile "texts" object.</summary>
        string GetText(string key, string fallback = "");

        /// <summary>Returns the radio code of a status key (OffDuty, OnDuty, Available...).</summary>
        string GetDutyCode(string statusKey);
    }
}
