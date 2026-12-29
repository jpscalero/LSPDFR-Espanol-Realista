using System;

namespace EcoCore.API
{
    /// <summary>Optional game-thread services for station-owned entities.</summary>
    public interface IEcoStationWorld
    {
        void DrawStationMarker(EcoVector3 position);
        void DrawStationMarker(EcoVector3 position, string label, float radius);
        int CreateStationBlip(EcoVector3 position, string name);
        int CreateStationStaff(EcoVector3 position);
        int CreateStationVehicle(string model, EcoVector3 position);
        void ReleaseStationEntity(int handle);
    }
}
