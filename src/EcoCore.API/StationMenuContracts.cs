using System;
using System.Collections.Generic;

namespace EcoCore.API
{
    public sealed class StationMenuItem
    {
        public StationMenuItem(string id, string label)
            : this(id, label, string.Empty, string.Empty, false) { }

        public StationMenuItem(string id, string label, string description, string rightLabel = "", bool closeOnSelect = false)
        {
            Id = id;
            Label = label;
            Description = description ?? string.Empty;
            RightLabel = rightLabel ?? string.Empty;
            CloseOnSelect = closeOnSelect;
        }

        public string Id { get; private set; }
        public string Label { get; private set; }
        public string Description { get; private set; }
        public string RightLabel { get; private set; }
        public bool CloseOnSelect { get; private set; }
    }

    public interface IEcoStationMenu
    {
        bool IsStationMenuOpen { get; }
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

    /// <summary>Component/prop specification for applying authentic EUP freemode uniforms directly from C#.</summary>
    public sealed class EcoOutfitSpec
    {
        public string Id { get; set; }
        public string DisplayName { get; set; }
        public string Description { get; set; }
        public string ModelName { get; set; }
        public bool IsCop { get; set; }
        public int[][] Components { get; set; }
        public int[][] Props { get; set; }
    }

    /// <summary>Optional capability on ILspdfrBridge implementations to apply full EUP freemode uniforms.</summary>
    public interface IEcoOutfitWearer
    {
        bool ApplyPlayerOutfit(EcoOutfitSpec spec, out string error);
    }
}
