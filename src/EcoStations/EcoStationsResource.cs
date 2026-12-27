using System;
using System.Collections.Generic;
using System.Globalization;
using EcoCore.API;
using EcoCore.API.Events;

namespace EcoCore.Resources.EcoStations
{
    /// <summary>
    /// Registry of police stations (LSPD / Sheriff / Highway Patrol) and their interaction points.
    /// Stations and points are declarative (data/stations.json) and validated on load. No teleports:
    /// only proximity prompts and events that other resources consume.
    /// </summary>
    public sealed class EcoStationsResource : IEcoResource
    {
        private sealed class StationPoint
        {
            public string Type;
            public string Label;
            public EcoVector3 Position;
            public double Radius;
        }

        private sealed class Station
        {
            public string Id;
            public string Agency;
            public string Name;
            public string Zone;
            public bool Enabled;
            public readonly List<StationPoint> Points = new List<StationPoint>();
        }

        private static readonly HashSet<string> AllowedPointTypes = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "entrance", "duty", "locker", "garage", "evidence", "interview", "cells", "mdt", "ops", "office"
        };

        private const string HudId = "EcoStations";
        private readonly object _sync = new object();
        private readonly List<Station> _stations = new List<Station>();
        private IEcoCore _core;
        private IEcoConfig _config;
        private bool _enabled = true;
        private EcoKey _quickKey = EcoKey.F6;
        private double _defaultRadius = 2.5d;
        private DateTime _lastScanUtc = DateTime.MinValue;
        private StationPoint _activePoint;
        private bool _hudShown;

        public string ResourceName { get { return "EcoStations"; } }
        public Version Version { get { return new Version(1, 0, 0); } }
        public int StationCount { get { lock (_sync) return _stations.Count; } }

        public void OnLoad(IEcoCore core)
        {
            if (core == null) throw new ArgumentNullException("core");
            _core = core;
            _config = core.Config;
            core.Database.ExecuteScript(Schema);
            LoadContent();
            ApplyConfig();
            _config.Reloaded += OnConfigReloaded;
            core.Events.Subscribe<ConsoleCommandEvent>(OnConsoleCommand);
            core.Log.Info("EcoStations ready (" + _stations.Count + " estación(es), tecla " + _quickKey + ").");
        }

        public void OnUnload()
        {
            if (_config != null) _config.Reloaded -= OnConfigReloaded;
            ClearHudLocked();
        }

        public void OnTick()
        {
            if (!_enabled) return;
            try
            {
                DateTime now = DateTime.UtcNow;
                if ((now - _lastScanUtc).TotalMilliseconds < 250d) return;
                _lastScanUtc = now;
                ILspdfrWorld world = LspdfrBridge.World;
                if (world == null) return;
                EcoVector3 player = world.GetPlayerPosition();
                StationPoint nearest = null;
                Station nearestStation = null;
                double bestDistance = double.MaxValue;
                lock (_sync)
                {
                    foreach (Station station in _stations)
                    {
                        if (!station.Enabled) continue;
                        foreach (StationPoint point in station.Points)
                        {
                            double distance = point.Position.DistanceTo(player);
                            if (distance <= point.Radius && distance < bestDistance)
                            {
                                bestDistance = distance;
                                nearest = point;
                                nearestStation = station;
                            }
                        }
                    }
                }
                if (nearest == null)
                {
                    _activePoint = null;
                    ClearHudLocked();
                    return;
                }
                _activePoint = nearest;
                if ((now - _lastHudUtc).TotalMilliseconds >= 500d)
                {
                    LspdfrBridge.DrawHudText(HudId, "[" + _quickKey + "] " + nearest.Label + " - " + nearestStation.Name, 0.02f, 0.06f, 0.4f);
                    _lastHudUtc = now;
                    _hudShown = true;
                }
                if (LspdfrBridge.IsKeyPressed(_quickKey)) HandleInteraction(nearestStation, nearest);
            }
            catch (Exception ex)
            {
                if (_core != null) _core.Log.Warn("EcoStations tick: " + ex.Message);
            }
        }

        private void ClearHudLocked()
        {
            if (!_hudShown) return;
            _hudShown = false;
        }

        private void OnConfigReloaded(object sender, ConfigReloadedEventArgs e)
        {
            if (e != null && e.Succeeded) ApplyConfig();
        }

        private void ApplyConfig()
        {
            _enabled = _config.GetBool("enabled", true);
            _quickKey = EcoKeys.Parse(_config.GetString("quickKey", "F6"), EcoKey.F6);
            _defaultRadius = _config.GetDouble("defaultRadius", 2.5d, 1d, 10d);
        }

        private void LoadContent()
        {
            lock (_sync)
            {
                _stations.Clear();
                object parsed = EcoContent.LoadJson(typeof(EcoStationsResource).Assembly, _core.ResourceDirectory, "data/stations.json", "EcoCore.Resources.EcoStations.data.stations.json");
                Dictionary<string, object> root = EcoJson.AsObject(parsed);
                object listValue;
                if (!root.TryGetValue("stations", out listValue)) return;
                HashSet<string> ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (object item in EcoJson.AsArray(listValue))
                {
                    Dictionary<string, object> obj = EcoJson.AsObject(item);
                    string id = EcoJson.GetString(obj, "id", string.Empty).Trim();
                    string name = EcoJson.GetString(obj, "name", string.Empty).Trim();
                    string agency = EcoJson.GetString(obj, "agency", string.Empty).Trim();
                    if (id.Length == 0 || name.Length == 0 || agency.Length == 0)
                    {
                        _core.Log.Warn("EcoStations: estación sin id/name/agency, ignorada.");
                        continue;
                    }
                    if (!ids.Add(id))
                    {
                        _core.Log.Warn("EcoStations: id duplicado '" + id + "', ignorado.");
                        continue;
                    }
                    Station station = new Station
                    {
                        Id = id,
                        Name = name,
                        Agency = agency,
                        Zone = EcoJson.GetString(obj, "zone", string.Empty).Trim(),
                        Enabled = EcoJson.GetBool(obj, "enabled", true)
                    };
                    object pointsValue;
                    if (obj.TryGetValue("points", out pointsValue))
                    {
                        foreach (object pointItem in EcoJson.AsArray(pointsValue))
                        {
                            Dictionary<string, object> p = EcoJson.AsObject(pointItem);
                            string type = EcoJson.GetString(p, "type", string.Empty).Trim();
                            if (!AllowedPointTypes.Contains(type))
                            {
                                _core.Log.Warn("EcoStations: punto de tipo desconocido '" + type + "' en " + id + ", ignorado.");
                                continue;
                            }
                            double x = EcoJson.GetDouble(p, "x", double.NaN);
                            double y = EcoJson.GetDouble(p, "y", double.NaN);
                            double z = EcoJson.GetDouble(p, "z", double.NaN);
                            if (!IsValidPoint(x, y, z))
                            {
                                _core.Log.Warn("EcoStations: coordenadas no válidas en " + id + "/" + type + ", punto ignorado.");
                                continue;
                            }
                            double radius = EcoJson.GetDouble(p, "radius", _defaultRadius);
                            if (radius < 1d || radius > 10d) radius = _defaultRadius;
                            StationPoint point = new StationPoint
                            {
                                Type = type,
                                Label = EcoJson.GetString(p, "label", type).Trim(),
                                Position = new EcoVector3(x, y, z),
                                Radius = radius
                            };
                            station.Points.Add(point);
                        }
                    }
                    if (station.Points.Count == 0)
                    {
                        _core.Log.Warn("EcoStations: estación '" + id + "' sin puntos válidos, desactivada.");
                        station.Enabled = false;
                    }
                    _stations.Add(station);
                }
            }
        }

        /// <summary>San Andreas map bounds with margin for interiors; rejects zero/NaN/out-of-world values.</summary>
        public static bool IsValidPoint(double x, double y, double z)
        {
            if (double.IsNaN(x) || double.IsNaN(y) || double.IsNaN(z)) return false;
            if (double.IsInfinity(x) || double.IsInfinity(y) || double.IsInfinity(z)) return false;
            if (x < -6000d || x > 6000d) return false;
            if (y < -6000d || y > 8000d) return false;
            if (z < -500d || z > 2000d) return false;
            return !(Math.Abs(x) < 0.001d && Math.Abs(y) < 0.001d);
        }

        private void HandleInteraction(Station station, StationPoint point)
        {
            if (station == null || point == null) return;
            if ((DateTime.UtcNow - _lastInteractionUtc).TotalMilliseconds < 1000d) return;
            _lastInteractionUtc = DateTime.UtcNow;
            try
            {
                lock (_sync)
                {
                    _core.Database.Execute("INSERT INTO station_interactions (station_id, agency, point_type, interacted_at_utc) VALUES (@stationId, @agency, @type, @now)",
                        EcoParams.From(new { stationId = station.Id, agency = station.Agency, type = point.Type, now = DateTimeOffset.UtcNow }));
                }
            }
            catch (Exception ex)
            {
                _core.Log.Warn("EcoStations: no se pudo registrar la interacción: " + ex.Message);
            }
            _core.Events.Publish(new StationInteractionEvent(station.Id, station.Agency, station.Zone, point.Type, station.Name));
            string message = "[" + station.Name + "] " + point.Label + " (" + point.Type + ")";
            _core.Log.Info("Interacción: " + message);
            EcoOutput.Print("[EcoStations] " + message);
            ILspdfrGame game = LspdfrBridge.Game;
            if (game != null) game.ShowNotification(message);
        }

        private DateTime _lastInteractionUtc = DateTime.MinValue;
        private DateTime _lastHudUtc = DateTime.MinValue;

        private void OnConsoleCommand(ConsoleCommandEvent evt)
        {
            if (evt == null || !string.Equals(evt.Command, "stations", StringComparison.OrdinalIgnoreCase)) return;
            string action = (evt.Argument ?? string.Empty).Trim().ToLowerInvariant();
            if (action == "here")
            {
                DescribeHere();
                return;
            }
            lock (_sync)
            {
                EcoOutput.Print("[EcoStations] " + _stations.Count + " estación(es):");
                foreach (Station station in _stations)
                {
                    EcoOutput.Print("  " + station.Id + " | " + station.Agency + " | " + station.Name + " | " + station.Zone + " | " + (station.Enabled ? "activa" : "desactivada") + " | " + station.Points.Count + " punto(s)");
                }
                EcoOutput.Print("[EcoStations] Uso: eco stations [here]");
            }
        }

        private void DescribeHere()
        {
            EcoVector3 player = LspdfrBridge.World != null ? LspdfrBridge.World.GetPlayerPosition() : new EcoVector3(0d, 0d, 0d);
            EcoOutput.Print(string.Format(CultureInfo.InvariantCulture, "[EcoStations] Posición actual: {0:0.00}, {1:0.00}, {2:0.00}", player.X, player.Y, player.Z));
        }

        private const string Schema = @"
CREATE TABLE IF NOT EXISTS station_interactions (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    station_id TEXT NOT NULL,
    agency TEXT NOT NULL,
    point_type TEXT NOT NULL,
    interacted_at_utc TEXT NOT NULL
);";
    }
}
