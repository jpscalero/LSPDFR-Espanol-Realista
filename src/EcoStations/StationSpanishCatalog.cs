using System;
using System.Collections.Generic;
using EcoCore.API;

namespace EcoCore.Resources.EcoStations
{
    /// <summary>Full Spanish police fleet catalog, jurisdiction-aware station spawning, and EUP component outfits.</summary>
    public static class StationSpanishCatalog
    {
        public static readonly string[] DefaultGarageModels =
        {
            "police", "c4stella", "cnpleon", "cnpmondeo", "cnpjumpyuip", "police3", "police4", "policeb", "policet", "fbi",
            "police2", "pmmc4", "pmmaltea", "pmmjumpy", "pmmpathf",
            "sheriff", "sheriff2", "pranger", "pathfigc", "pathfigar", "pathfiff", "gcaltea", "gcjumpy", "gcmondeo",
            "zafiradgt", "gcbmw", "atgcleon", "atgcmond", "atgcjumpy",
            "polmav", "gcheli",
            "sprintersamur", "ambulance", "bmwsamur", "porschesamur", "swift2",
            "firetruk", "fbi2", "bmwdgpe", "towtruck", "towtruck2", "taxi"
        };

        private static readonly Dictionary<string, string> ExtraLabels = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "cnpleon", "CNP · SEAT León Z (091)" },
            { "cnpmondeo", "CNP · Ford Mondeo Z (091)" },
            { "cnpjumpyuip", "CNP · Citroën Jumpy UIP/UPR" },
            { "policet", "CNP · Furgón Celular UIP" },
            { "pmmc4", "PMM Madrid · Citroën C4 Picasso (092)" },
            { "pmmaltea", "PMM Madrid · SEAT Altea XL (092)" },
            { "pmmjumpy", "PMM Madrid · Furgón Unidad Integral" },
            { "pmmpathf", "PMM Madrid · Nissan Pathfinder UCE" },
            { "sheriff2", "Guardia Civil · Todoterreno Rural (062)" },
            { "pranger", "Guardia Civil · SEPRONA Todo Terreno" },
            { "gcaltea", "Guardia Civil · SEAT Altea Rural (062)" },
            { "gcjumpy", "Guardia Civil · Furgón USECIC / GRS" },
            { "gcmondeo", "Guardia Civil · Ford Mondeo Seguridad" },
            { "atgcleon", "GC Tráfico · SEAT León Atestados (ATGC)" },
            { "atgcmond", "GC Tráfico · Ford Mondeo Radar (ATGC)" },
            { "atgcjumpy", "GC Tráfico · Furgón Atestados/Etilómetro" },
            { "gcheli", "Guardia Civil · Helicóptero EC-145 (SAER)" },
            { "towtruck2", "Grúa Asistencia Mapfre / Plataforma" },
            { "taxi", "Taxi de Madrid (Servicio Público)" }
        };

        private static readonly string[] CnpParked = { "police", "c4stella", "cnpleon", "cnpmondeo", "police4", "police3", "cnpjumpyuip", "policeb" };
        private static readonly string[] PmmParked = { "police2", "pmmc4", "pmmaltea", "pmmjumpy", "pmmpathf", "policeb" };
        private static readonly string[] GcParked = { "sheriff", "sheriff2", "gcaltea", "gcmondeo", "gcjumpy", "pathfigc", "zafiradgt", "atgcleon", "gcbmw", "pranger" };

        private static readonly Dictionary<string, EcoOutfitSpec> Outfits = new Dictionary<string, EcoOutfitSpec>(StringComparer.OrdinalIgnoreCase)
        {
            {
                "eup_cnp_sc_m",
                new EcoOutfitSpec
                {
                    Id = "eup_cnp_sc_m", DisplayName = "EUP · CNP Seguridad Ciudadana (Hombre)",
                    Description = "Uniforme oficial CNP bicolor azul con chaleco exterior.",
                    ModelName = "mp_m_freemode_01", IsCop = true,
                    Components = new[] { new[] { 1, 101, 0 }, new[] { 3, 4, 0 }, new[] { 4, 35, 0 }, new[] { 5, 52, 0 }, new[] { 6, 51, 0 }, new[] { 7, 8, 0 }, new[] { 8, 56, 0 }, new[] { 9, 14, 0 }, new[] { 10, 0, 0 }, new[] { 11, 193, 0 } },
                    Props = new[] { new[] { 0, -1, 0 } }
                }
            },
            {
                "eup_cnp_sc_f",
                new EcoOutfitSpec
                {
                    Id = "eup_cnp_sc_f", DisplayName = "EUP · CNP Seguridad Ciudadana (Mujer)",
                    Description = "Uniforme femenino CNP bicolor azul con chaleco antibalas.",
                    ModelName = "mp_f_freemode_01", IsCop = true,
                    Components = new[] { new[] { 1, 101, 0 }, new[] { 3, 3, 0 }, new[] { 4, 34, 0 }, new[] { 5, 52, 0 }, new[] { 6, 52, 0 }, new[] { 7, 8, 0 }, new[] { 8, 33, 0 }, new[] { 9, 16, 0 }, new[] { 10, 0, 0 }, new[] { 11, 195, 0 } },
                    Props = new[] { new[] { 0, -1, 0 } }
                }
            },
            {
                "eup_cnp_uip_m",
                new EcoOutfitSpec
                {
                    Id = "eup_cnp_uip_m", DisplayName = "EUP · CNP UIP Antidisturbios (Hombre)",
                    Description = "Equipación UIP intervención, boina y chaleco táctico pesado.",
                    ModelName = "mp_m_freemode_01", IsCop = true,
                    Components = new[] { new[] { 1, 101, 0 }, new[] { 3, 4, 0 }, new[] { 4, 86, 2 }, new[] { 5, 63, 0 }, new[] { 6, 24, 0 }, new[] { 7, 8, 0 }, new[] { 8, 94, 0 }, new[] { 9, 37, 0 }, new[] { 10, 0, 0 }, new[] { 11, 209, 0 } },
                    Props = new[] { new[] { 0, -1, 0 } }
                }
            },
            {
                "eup_cnp_geo_m",
                new EcoOutfitSpec
                {
                    Id = "eup_cnp_geo_m", DisplayName = "EUP · CNP GEO Operaciones Especiales",
                    Description = "Uniforme táctico negro Grupo Especial de Operaciones.",
                    ModelName = "mp_m_freemode_01", IsCop = true,
                    Components = new[] { new[] { 1, 101, 0 }, new[] { 3, 11, 0 }, new[] { 4, 86, 2 }, new[] { 5, 63, 0 }, new[] { 6, 24, 0 }, new[] { 7, 8, 0 }, new[] { 8, 94, 0 }, new[] { 9, 37, 0 }, new[] { 10, 0, 0 }, new[] { 11, 212, 0 } },
                    Props = new[] { new[] { 0, -1, 0 } }
                }
            },
            {
                "eup_gc_sc_m",
                new EcoOutfitSpec
                {
                    Id = "eup_gc_sc_m", DisplayName = "EUP · Guardia Civil Seguridad Ciudadana (Hombre)",
                    Description = "Bicolor verde Benemérita para demarcación rural y pueblos.",
                    ModelName = "mp_m_freemode_01", IsCop = true,
                    Components = new[] { new[] { 1, 0, 0 }, new[] { 3, 4, 0 }, new[] { 4, 25, 0 }, new[] { 5, 53, 0 }, new[] { 6, 51, 0 }, new[] { 7, 8, 0 }, new[] { 8, 38, 1 }, new[] { 9, 13, 0 }, new[] { 10, 0, 0 }, new[] { 11, 193, 2 } },
                    Props = new[] { new[] { 0, -1, 0 } }
                }
            },
            {
                "eup_gc_atgc_m",
                new EcoOutfitSpec
                {
                    Id = "eup_gc_atgc_m", DisplayName = "EUP · Guardia Civil Tráfico ATGC",
                    Description = "Uniforme Agrupación de Tráfico con pantalón motorista y botas altas.",
                    ModelName = "mp_m_freemode_01", IsCop = true,
                    Components = new[] { new[] { 1, 0, 0 }, new[] { 3, 20, 0 }, new[] { 4, 32, 2 }, new[] { 5, 53, 0 }, new[] { 6, 13, 0 }, new[] { 7, 8, 0 }, new[] { 8, 38, 1 }, new[] { 9, 0, 0 }, new[] { 10, 0, 0 }, new[] { 11, 193, 2 } },
                    Props = new[] { new[] { 0, 17, 2 } }
                }
            },
            {
                "eup_pmm_m",
                new EcoOutfitSpec
                {
                    Id = "eup_pmm_m", DisplayName = "EUP · Policía Municipal de Madrid (Hombre)",
                    Description = "Uniforme azul marino Policía Municipal de Madrid con chaleco.",
                    ModelName = "mp_m_freemode_01", IsCop = true,
                    Components = new[] { new[] { 1, 101, 0 }, new[] { 3, 11, 0 }, new[] { 4, 35, 0 }, new[] { 5, 52, 0 }, new[] { 6, 51, 0 }, new[] { 7, 8, 0 }, new[] { 8, 56, 0 }, new[] { 9, 13, 0 }, new[] { 10, 0, 0 }, new[] { 11, 190, 0 } },
                    Props = new[] { new[] { 0, -1, 0 } }
                }
            },
            {
                "eup_pmm_f",
                new EcoOutfitSpec
                {
                    Id = "eup_pmm_f", DisplayName = "EUP · Policía Municipal de Madrid (Mujer)",
                    Description = "Uniforme femenino Policía Municipal de Madrid.",
                    ModelName = "mp_f_freemode_01", IsCop = true,
                    Components = new[] { new[] { 1, 101, 0 }, new[] { 3, 9, 0 }, new[] { 4, 34, 0 }, new[] { 5, 52, 0 }, new[] { 6, 52, 0 }, new[] { 7, 8, 0 }, new[] { 8, 33, 0 }, new[] { 9, 14, 0 }, new[] { 10, 0, 0 }, new[] { 11, 192, 0 } },
                    Props = new[] { new[] { 0, -1, 0 } }
                }
            },
            {
                "eup_samur_m",
                new EcoOutfitSpec
                {
                    Id = "eup_samur_m", DisplayName = "EUP · SAMUR-PC Emergencias Sanitarias",
                    Description = "Uniforme naranja reflectante alta visibilidad sanitario.",
                    ModelName = "mp_m_freemode_01", IsCop = false,
                    Components = new[] { new[] { 1, 0, 0 }, new[] { 3, 4, 0 }, new[] { 4, 35, 0 }, new[] { 5, 57, 1 }, new[] { 6, 51, 0 }, new[] { 7, 0, 0 }, new[] { 8, 88, 0 }, new[] { 9, 0, 0 }, new[] { 10, 0, 0 }, new[] { 11, 75, 7 } },
                    Props = new[] { new[] { 0, -1, 0 } }
                }
            },
            {
                "eup_cnp_cazadora_m",
                new EcoOutfitSpec
                {
                    Id = "eup_cnp_cazadora_m", DisplayName = "EUP · CNP Cazadora Operativa / Cortavientos (H)",
                    Description = "Cazadora oficial Policía Nacional con escudo CNP 091 y gorra.",
                    ModelName = "mp_m_freemode_01", IsCop = true,
                    Components = new[] { new[] { 1, 101, 0 }, new[] { 3, 4, 0 }, new[] { 4, 10, 4 }, new[] { 5, 52, 0 }, new[] { 6, 10, 0 }, new[] { 7, 6, 0 }, new[] { 8, 179, 1 }, new[] { 9, 17, 0 }, new[] { 10, 0, 0 }, new[] { 11, 325, 0 } },
                    Props = new[] { new[] { 0, 135, 0 } }
                }
            },
            {
                "eup_cnp_cazadora_f",
                new EcoOutfitSpec
                {
                    Id = "eup_cnp_cazadora_f", DisplayName = "EUP · CNP Cazadora Operativa / Cortavientos (M)",
                    Description = "Cazadora femenina Policía Nacional con escudo CNP 091 y gorra.",
                    ModelName = "mp_f_freemode_01", IsCop = true,
                    Components = new[] { new[] { 1, 101, 0 }, new[] { 3, 3, 0 }, new[] { 4, 3, 3 }, new[] { 5, 52, 0 }, new[] { 6, 29, 0 }, new[] { 7, 6, 0 }, new[] { 8, 217, 1 }, new[] { 9, 21, 0 }, new[] { 10, 0, 0 }, new[] { 11, 318, 0 } },
                    Props = new[] { new[] { 0, 134, 0 } }
                }
            },
            {
                "eup_cnp_polo_m",
                new EcoOutfitSpec
                {
                    Id = "eup_cnp_polo_m", DisplayName = "EUP · CNP Polo Patrulla y Gorra (H)",
                    Description = "Polo técnico azul marino Policía Nacional 091 con placa y gorra.",
                    ModelName = "mp_m_freemode_01", IsCop = true,
                    Components = new[] { new[] { 1, 101, 0 }, new[] { 3, 4, 0 }, new[] { 4, 86, 7 }, new[] { 5, 52, 0 }, new[] { 6, 25, 0 }, new[] { 7, 8, 0 }, new[] { 8, 53, 0 }, new[] { 9, 37, 0 }, new[] { 10, 0, 0 }, new[] { 11, 311, 0 } },
                    Props = new[] { new[] { 0, 135, 0 } }
                }
            },
            {
                "eup_gc_cazadora_m",
                new EcoOutfitSpec
                {
                    Id = "eup_gc_cazadora_m", DisplayName = "EUP · Guardia Civil Cazadora Verde 062 (H)",
                    Description = "Cazadora verde benemérita con divisas Guardia Civil y gorra.",
                    ModelName = "mp_m_freemode_01", IsCop = true,
                    Components = new[] { new[] { 1, 0, 0 }, new[] { 3, 4, 0 }, new[] { 4, 25, 0 }, new[] { 5, 53, 0 }, new[] { 6, 51, 0 }, new[] { 7, 6, 0 }, new[] { 8, 179, 1 }, new[] { 9, 17, 1 }, new[] { 10, 0, 0 }, new[] { 11, 325, 1 } },
                    Props = new[] { new[] { 0, 135, 1 } }
                }
            },
            {
                "eup_gc_polo_m",
                new EcoOutfitSpec
                {
                    Id = "eup_gc_polo_m", DisplayName = "EUP · Guardia Civil Polo Servicio Rural 062 (H)",
                    Description = "Polo técnico verde Guardia Civil Seguridad Ciudadana y USECIC.",
                    ModelName = "mp_m_freemode_01", IsCop = true,
                    Components = new[] { new[] { 1, 0, 0 }, new[] { 3, 4, 0 }, new[] { 4, 86, 7 }, new[] { 5, 53, 0 }, new[] { 6, 25, 0 }, new[] { 7, 8, 0 }, new[] { 8, 53, 0 }, new[] { 9, 37, 1 }, new[] { 10, 0, 0 }, new[] { 11, 311, 1 } },
                    Props = new[] { new[] { 0, 135, 1 } }
                }
            },
            {
                "eup_gc_trafico_hv_m",
                new EcoOutfitSpec
                {
                    Id = "eup_gc_trafico_hv_m", DisplayName = "EUP · GC Tráfico Chaqueta Alta Visibilidad (H)",
                    Description = "Cazadora reflectante Agrupación de Tráfico de la Guardia Civil.",
                    ModelName = "mp_m_freemode_01", IsCop = true,
                    Components = new[] { new[] { 1, 0, 0 }, new[] { 3, 4, 0 }, new[] { 4, 32, 2 }, new[] { 5, 53, 0 }, new[] { 6, 13, 0 }, new[] { 7, 6, 0 }, new[] { 8, 179, 1 }, new[] { 9, 17, 1 }, new[] { 10, 0, 0 }, new[] { 11, 325, 2 } },
                    Props = new[] { new[] { 0, 17, 2 } }
                }
            },
            {
                "eup_pmm_cazadora_m",
                new EcoOutfitSpec
                {
                    Id = "eup_pmm_cazadora_m", DisplayName = "EUP · Policía Municipal Madrid Cazadora (H)",
                    Description = "Cazadora oficial Policía Municipal de Madrid 092 y gorra.",
                    ModelName = "mp_m_freemode_01", IsCop = true,
                    Components = new[] { new[] { 1, 101, 0 }, new[] { 3, 4, 0 }, new[] { 4, 35, 0 }, new[] { 5, 52, 0 }, new[] { 6, 51, 0 }, new[] { 7, 6, 0 }, new[] { 8, 179, 1 }, new[] { 9, 37, 2 }, new[] { 10, 0, 0 }, new[] { 11, 325, 3 } },
                    Props = new[] { new[] { 0, 135, 2 } }
                }
            },
            {
                "eup_pmm_polo_m",
                new EcoOutfitSpec
                {
                    Id = "eup_pmm_polo_m", DisplayName = "EUP · Policía Municipal Madrid Polo y Gorra (H)",
                    Description = "Polo azul cobalto Policía Municipal Madrid 092 con chaleco.",
                    ModelName = "mp_m_freemode_01", IsCop = true,
                    Components = new[] { new[] { 1, 101, 0 }, new[] { 3, 4, 0 }, new[] { 4, 35, 0 }, new[] { 5, 52, 0 }, new[] { 6, 25, 0 }, new[] { 7, 8, 0 }, new[] { 8, 53, 0 }, new[] { 9, 37, 2 }, new[] { 10, 0, 0 }, new[] { 11, 311, 2 } },
                    Props = new[] { new[] { 0, 135, 2 } }
                }
            }
        };

        public static string ExtraFriendlyName(string model)
        {
            string label;
            return ExtraLabels.TryGetValue(model ?? string.Empty, out label) ? label : null;
        }

        public static string PickParkedVehicle(string stationId, string agency, int slotIndex)
        {
            string id = (stationId ?? string.Empty).ToLowerInvariant();
            string ag = (agency ?? string.Empty).ToUpperInvariant();
            string[] pool;
            if (ag == "LSSD" || ag == "SAHP" || id.Contains("paleto") || id.Contains("sandy") || id.Contains("beaver"))
                pool = GcParked;
            else if (id.Contains("del-perro") || id.Contains("vespucci") || id.Contains("rockford"))
                pool = PmmParked;
            else
                pool = CnpParked;
            return pool[Math.Abs(slotIndex) % pool.Length];
        }

        public static bool TryGetOutfit(string id, out EcoOutfitSpec spec)
        {
            return Outfits.TryGetValue(id ?? string.Empty, out spec);
        }

        public static IEnumerable<EcoOutfitSpec> AllOutfits()
        {
            return Outfits.Values;
        }
    }
}
