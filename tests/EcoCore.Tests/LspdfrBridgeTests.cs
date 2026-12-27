using System;
using System.Collections.Generic;
using EcoCore.API;
using Xunit;

namespace EcoCore.Tests
{
    public class LspdfrBridgeTests
    {
        private sealed class FakeGame : ILspdfrGame
        {
            public bool IsLoading { get; set; }
            public bool IsPaused { get; set; }
            public string PlayerName { get; set; }
            public int PlayerWantedLevel { get; set; }
            public string LastConsoleLine { get; private set; }
            public string LastNotification { get; private set; }

            public void PrintToConsole(string message) { LastConsoleLine = message; }
            public void ShowNotification(string message) { LastNotification = message; }
        }

        private sealed class FakeWorld : ILspdfrWorld
        {
            public bool IsPlayerInVehicle { get; set; }
            public EcoVector3 PlayerPosition { get; set; }
            public EcoVector3 NextStreetPosition { get; set; }
            public string StreetName { get; set; }

            public EcoVector3 GetPlayerPosition() { return PlayerPosition; }
            public EcoVector3 GetNextPositionOnStreet(EcoVector3 position) { return NextStreetPosition; }
            public string GetStreetName(EcoVector3 position) { return StreetName; }
        }

        private sealed class FakePed : ILspdfrPed
        {
            public EcoPedInfo Player { get; set; }
            public EcoPedInfo GetPlayerPed() { return Player; }
        }

        private sealed class FakeVehicle : ILspdfrVehicle
        {
            public EcoVehicleInfo PlayerVehicle { get; set; }
            public EcoVehicleInfo GetPlayerVehicle() { return PlayerVehicle; }
        }

        private sealed class FakeBridge : ILspdfrBridge
        {
            public FakeGame GameAccessor { get; set; }
            public FakeWorld WorldAccessor { get; set; }
            public FakePed PedAccessor { get; set; }
            public FakeVehicle VehicleAccessor { get; set; }

            public Type RegisteredCallout { get; private set; }
            public int RegisterCalls { get; private set; }
            public bool RegisterResult { get; set; }
            public int BackupCalls { get; private set; }
            public EcoVector3 BackupPosition { get; private set; }
            public EcoBackupResponseType BackupResponseType { get; private set; }
            public EcoBackupUnitType BackupUnitType { get; private set; }
            public bool BackupResult { get; set; }
            public string BackupError { get; set; }

            public List<EcoVehicleInfo> NearbyVehicles { get; set; }
            public bool SirenSilent { get; private set; }
            public bool SirenOn { get; set; }
            public bool LightsOn { get; set; }
            public bool Armed { get; set; }
            public float SpeedMps { get; set; }
            public string ZoneName { get; set; }
            public string LastHudText { get; private set; }
            public string LastCue { get; private set; }
            public HashSet<EcoKey> PressedKeys { get; set; }

            public FakeBridge()
            {
                RegisterResult = true;
                BackupResult = true;
                NearbyVehicles = new List<EcoVehicleInfo>();
                PressedKeys = new HashSet<EcoKey>();
            }

            public IEcoAudioBridge Audio { get { return null; } }
            public bool SpawnEmergencyUnit(EmergencyService service, string[] modelCandidates, EcoVector3 spawnPos, EcoVector3 targetPos, out int handle, out string error)
            { handle = 0; error = "fake"; return false; }
            public bool GetEntityState(int handle, out EcoVector3 pos, out double speedMps, out bool isValid)
            { pos = new EcoVector3(); speedMps = 0d; isValid = false; return false; }
            public bool TaskUnitDriveTo(int handle, EcoVector3 targetPos, double speedMps) { return false; }
            public bool DismissEmergencyUnit(int handle) { return false; }
            public bool IsModelAvailable(string modelName) { return false; }
            public bool IsPedDead(int handle) { return false; }
            public IReadOnlyList<EcoVehicleInfo> GetNearbyVehicles(float radius) { return NearbyVehicles; }
            public bool SetPlayerVehicleSirenSilent(bool silent) { SirenSilent = silent; return true; }
            public bool IsPlayerVehicleSirenOn { get { return SirenOn; } }
            public bool ArePlayerVehicleLightsOn { get { return LightsOn; } }
            public bool IsPlayerArmed { get { return Armed; } }
            public float GetPlayerVehicleSpeedMps() { return SpeedMps; }
            public EcoVector3 GetPlayerForwardVector() { return new EcoVector3(0d, 1d, 0d); }
            public string GetCurrentZoneName() { return ZoneName ?? string.Empty; }
            public string GetCurrentAgencyZone() { return ZoneName ?? string.Empty; }
            public bool PlayRadioAudioCue(string cueId) { LastCue = cueId; return true; }
            public bool DrawHudText(string id, string text, float x, float y, float scale) { LastHudText = text; return true; }
            public bool IsKeyPressed(EcoKey key)
            {
                if (!PressedKeys.Contains(key)) return false;
                PressedKeys.Remove(key);
                return true;
            }

            public bool RegisterCallout(Type calloutType)
            {
                RegisterCalls++;
                RegisteredCallout = calloutType;
                return RegisterResult;
            }

            public bool RequestBackup(EcoVector3 position, EcoBackupResponseType responseType, EcoBackupUnitType unitType, out string error)
            {
                BackupCalls++;
                BackupPosition = position;
                BackupResponseType = responseType;
                BackupUnitType = unitType;
                error = BackupError;
                return BackupResult;
            }

            public ILspdfrGame Game { get { return GameAccessor; } }
            public ILspdfrWorld World { get { return WorldAccessor; } }
            public ILspdfrPed Ped { get { return PedAccessor; } }
            public ILspdfrVehicle Vehicle { get { return VehicleAccessor; } }
        }

        [Fact]
        public void EcoVector3_DistanceAndFormatting()
        {
            EcoVector3 a = new EcoVector3(0, 0, 0);
            EcoVector3 b = new EcoVector3(3, 4, 0);
            Assert.Equal(5d, a.DistanceTo(b), 6);
            Assert.Equal(0d, a.DistanceTo(a), 6);
            Assert.Equal("3.0, 4.0, 0.0", b.ToString());
        }

        [Fact]
        public void Bridge_WithoutImplementation_ReturnsSafeDefaults()
        {
            LspdfrBridge.Uninstall();
            try
            {
                Assert.False(LspdfrBridge.IsInstalled);
                Assert.Null(LspdfrBridge.Current);
                Assert.Null(LspdfrBridge.Game);
                Assert.Null(LspdfrBridge.World);
                Assert.Null(LspdfrBridge.Ped);
                Assert.Null(LspdfrBridge.Vehicle);

                Assert.False(LspdfrBridge.RegisterCallout(typeof(object)));

                string error;
                Assert.False(LspdfrBridge.RequestBackup(new EcoVector3(1, 2, 3), EcoBackupResponseType.Code3, EcoBackupUnitType.LocalUnit, out error));
                Assert.False(string.IsNullOrEmpty(error));

                Assert.Throws<ArgumentNullException>(() => LspdfrBridge.Install(null));
                Assert.Throws<ArgumentNullException>(() => LspdfrBridge.RegisterCallout((Type)null));
                Assert.Throws<ArgumentNullException>(() => LspdfrBridge.RegisterCallout((object)null));
            }
            finally
            {
                LspdfrBridge.Uninstall();
            }
        }

        [Fact]
        public void Bridge_InstallRegisterCalloutRequestBackupAndAccessors()
        {
            LspdfrBridge.Uninstall();
            try
            {
                FakeGame game = new FakeGame { IsLoading = false, IsPaused = true, PlayerName = "Officer Test", PlayerWantedLevel = 2 };
                FakeWorld world = new FakeWorld
                {
                    IsPlayerInVehicle = true,
                    PlayerPosition = new EcoVector3(10, 20, 30),
                    NextStreetPosition = new EcoVector3(11, 21, 31),
                    StreetName = "Vespucci Boulevard"
                };
                FakePed ped = new FakePed { Player = new EcoPedInfo(7, true, 100, new EcoVector3(1, 2, 3), true) };
                FakeVehicle vehicle = new FakeVehicle { PlayerVehicle = new EcoVehicleInfo(9, "police", new EcoVector3(4, 5, 6), 12.5f, true) };
                FakeBridge fake = new FakeBridge
                {
                    GameAccessor = game,
                    WorldAccessor = world,
                    PedAccessor = ped,
                    VehicleAccessor = vehicle
                };

                LspdfrBridge.Install(fake);
                Assert.True(LspdfrBridge.IsInstalled);
                Assert.Same(fake, LspdfrBridge.Current);

                // Controlled Game / World / Ped / Vehicle access.
                Assert.Same(game, LspdfrBridge.Game);
                Assert.Same(world, LspdfrBridge.World);
                Assert.Same(ped, LspdfrBridge.Ped);
                Assert.Same(vehicle, LspdfrBridge.Vehicle);

                Assert.False(LspdfrBridge.Game.IsLoading);
                Assert.True(LspdfrBridge.Game.IsPaused);
                Assert.Equal("Officer Test", LspdfrBridge.Game.PlayerName);
                LspdfrBridge.Game.PlayerWantedLevel = 4;
                Assert.Equal(4, game.PlayerWantedLevel);
                LspdfrBridge.Game.PrintToConsole("hola");
                Assert.Equal("hola", game.LastConsoleLine);
                LspdfrBridge.Game.ShowNotification("aviso");
                Assert.Equal("aviso", game.LastNotification);

                Assert.True(LspdfrBridge.World.IsPlayerInVehicle);
                Assert.Equal(30d, LspdfrBridge.World.GetPlayerPosition().Z, 6);
                Assert.Equal(11d, LspdfrBridge.World.GetNextPositionOnStreet(new EcoVector3()).X, 6);
                Assert.Equal("Vespucci Boulevard", LspdfrBridge.World.GetStreetName(new EcoVector3()));

                Assert.Equal(7, LspdfrBridge.Ped.GetPlayerPed().Handle);
                Assert.True(LspdfrBridge.Ped.GetPlayerPed().IsAlive);
                Assert.Equal("police", LspdfrBridge.Vehicle.GetPlayerVehicle().ModelName);
                Assert.Equal(12.5f, LspdfrBridge.Vehicle.GetPlayerVehicle().Speed, 3);

                // RegisterCallout accepts a Type or an instance.
                Assert.True(LspdfrBridge.RegisterCallout(typeof(string)));
                Assert.Equal(typeof(string), fake.RegisteredCallout);
                Assert.Equal(1, fake.RegisterCalls);

                object instance = new object();
                Assert.True(LspdfrBridge.RegisterCallout(instance));
                Assert.Equal(typeof(object), fake.RegisteredCallout);
                Assert.Equal(2, fake.RegisterCalls);

                fake.RegisterResult = false;
                Assert.False(LspdfrBridge.RegisterCallout(typeof(int)));
                Assert.False(fake.RegisterResult);

                // RequestBackup forwards the position, response type and unit type.
                Assert.True(LspdfrBridge.RequestBackup(new EcoVector3(1, 2, 3), EcoBackupResponseType.Code3, EcoBackupUnitType.Ambulance));
                Assert.Equal(1, fake.BackupCalls);
                Assert.Equal(1d, fake.BackupPosition.X, 6);
                Assert.Equal(2d, fake.BackupPosition.Y, 6);
                Assert.Equal(3d, fake.BackupPosition.Z, 6);
                Assert.Equal(EcoBackupResponseType.Code3, fake.BackupResponseType);
                Assert.Equal(EcoBackupUnitType.Ambulance, fake.BackupUnitType);

                fake.BackupResult = false;
                fake.BackupError = "sin unidades disponibles";
                string error;
                Assert.False(LspdfrBridge.RequestBackup(new EcoVector3(), EcoBackupResponseType.Code2, EcoBackupUnitType.LocalUnit, out error));
                Assert.Equal("sin unidades disponibles", error);

                // Uninstall only removes the matching bridge.
                FakeBridge other = new FakeBridge();
                LspdfrBridge.Uninstall(other);
                Assert.True(LspdfrBridge.IsInstalled);
                Assert.Same(fake, LspdfrBridge.Current);

                LspdfrBridge.Uninstall(fake);
                Assert.False(LspdfrBridge.IsInstalled);
                Assert.Null(LspdfrBridge.Game);
                Assert.False(LspdfrBridge.RegisterCallout(typeof(string)));
            }
            finally
            {
                LspdfrBridge.Uninstall();
            }
        }
    }
}
