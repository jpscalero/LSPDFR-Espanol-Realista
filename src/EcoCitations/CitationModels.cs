using System;
using EcoCore.API;

namespace EcoCore.Resources.EcoCitations
{
    public sealed class ViolationCategory
    {
        public string Id { get; set; }
        public string Label { get; set; }
    }

    public sealed class ViolationEntry
    {
        public string Id { get; set; }
        public string Category { get; set; }
        public string Code { get; set; }
        public string Title { get; set; }
        public string Description { get; set; }
        public double AmountEur { get; set; }
        public int Points { get; set; }
        public bool Immobilize { get; set; }
        public bool CriminalOffense { get; set; }
    }

    public sealed class OfficerProfile
    {
        public string Badge { get; set; }
        public string Name { get; set; }
        public string Rank { get; set; }
        public string Corp { get; set; }
        public string Callsign { get; set; }
        public string StationId { get; set; }
        public string UnitNumber { get; set; }
        public string ServiceSector { get; set; }
    }

    public sealed class CitationDraft
    {
        public string CaseNumber = string.Empty;
        public string OffenderName = "Ciudadano no identificado";
        public string OffenderDni = string.Empty;
        public string OffenderDob = string.Empty;
        public string OffenderAddress = "San Andreas";
        public string OffenderLicenseStatus = "valid";
        public string OffenderDataSource = "Generado";
        public string VehiclePlate = string.Empty;
        public string VehicleModel = string.Empty;
        public string VehicleColor = string.Empty;
        public string VehicleItv = string.Empty;
        public string VehicleInsurance = string.Empty;
        public string LocationStreet = "Vía pública · San Andreas";
        public string LocationZone = string.Empty;
        public EcoVector3 Position;
        public string Category = "conduccion";
        public string LegalCode = "Art. 76 LSV / RGC";
        public string ReasonSummary = "Infracción administrativa";
        public string FactsDetail = string.Empty;
        public string MeasuredValue = string.Empty;
        public string LegalLimit = string.Empty;
        public double AmountEur = 200d;
        public int PointsDeducted;
        public bool VehicleImmobilized;
        public bool CriminalOffense;
    }

    public sealed class PoliceCaseSummary
    {
        public long Id;
        public string CaseNumber = string.Empty;
        public string ContractType = string.Empty;
        public string Title = string.Empty;
        public string Status = "abierto";
        public string Priority = "media";
        public string StationId = string.Empty;
        public string OfficerBadge = string.Empty;
        public string OfficerName = string.Empty;
        public string LocationStreet = string.Empty;
        public string LocationZone = string.Empty;
        public EcoVector3 Position;
        public string OriginSource = "manual";
        public string Summary = string.Empty;
        public string FinalReport = string.Empty;
        public string OpenedAtUtc = string.Empty;
        public string UpdatedAtUtc = string.Empty;
        public string ClosedAtUtc = string.Empty;
        public int PersonCount;
        public int VehicleCount;
        public int StatementCount;
        public int CitationCount;
    }
}
