using System;
using System.Collections.Generic;

namespace EcoCore.API
{
    public sealed class StationMenuItem
    {
        public StationMenuItem(string id, string label) { Id = id; Label = label; }
        public string Id { get; private set; }
        public string Label { get; private set; }
    }

    public interface IEcoStationMenu
    {
        void OpenStationMenu(string title, string subtitle, IReadOnlyList<StationMenuItem> items, Action<string> selected);
        void CloseStationMenu();
        bool SetStationPlayerPosition(EcoVector3 position);
        bool SetAvailableForCalls(bool available);
        bool RestorePlayerCondition();
        bool EnterStationVehicle(int handle);
        bool ApplyPlayerModelUniform(string modelName, bool withHeadgear, out string error);
    }

    public sealed class StationDoor
    {
        public uint Id { get; set; }
        public EcoVector3 Position { get; set; }
    }

    public interface IEcoStationInteriors
    {
        void EnableMultiplayerMaps();
        void UpdateStationDoors(IReadOnlyList<StationDoor> doors);
    }
}
