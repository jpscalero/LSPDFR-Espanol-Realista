namespace EcoCore.API
{
    /// <summary>Optional game-thread operations for props owned by EcoScene.</summary>
    public interface IEcoSceneWorld
    {
        bool SpawnSceneProp(string modelName, EcoVector3 position, float heading, out int handle, out string error);
        void DeleteSceneProp(int handle);
    }

    public static class ScenePropBudget
    {
        public const int HardLimit = 24;
        public static int Clamp(int configured) { return System.Math.Max(0, System.Math.Min(HardLimit, configured)); }
        public static bool CanAdd(int current, int configured) { return current >= 0 && current < Clamp(configured); }
    }

    public interface IEcoEmergencyWork
    {
        void StartEmergencyWork(int handle, EmergencyService service, EcoVector3 target);
        void TickEmergencyWork(int handle);
        void EndEmergencyWork(int handle);
    }

    public static class EmergencyScenePolicy
    {
        public static bool RequestForensics(EmergencyService service, bool dead, bool alreadyRequested)
        { return service == EmergencyService.Ems && dead && !alreadyRequested; }
    }
}
