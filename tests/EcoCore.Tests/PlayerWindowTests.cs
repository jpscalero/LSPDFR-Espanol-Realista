using System;
using System.IO;
using EcoCore.API;
using Xunit;

namespace EcoCore.Tests
{
    public class PlayerWindowTests
    {
        [Fact]
        public void WindowPolicy_RollsDownOnAim_AndUpAfterDelay()
        {
            PlayerWindowPolicy policy = new PlayerWindowPolicy(new PlayerWindowSettings { Enabled = true, RollUpDelayMs = 1000 });
            DateTime t0 = new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);

            Assert.Equal(PlayerWindowAction.RollDown, policy.Update(true, true, t0));
            Assert.True(policy.IsWindowDown);
            Assert.Equal(PlayerWindowAction.None, policy.Update(true, true, t0.AddMilliseconds(100)));

            // Stop aiming: raise is delayed by RollUpDelayMs.
            Assert.Equal(PlayerWindowAction.None, policy.Update(true, false, t0.AddMilliseconds(200)));
            Assert.Equal(PlayerWindowAction.None, policy.Update(true, false, t0.AddMilliseconds(1100)));
            Assert.Equal(PlayerWindowAction.RollUp, policy.Update(true, false, t0.AddMilliseconds(1200)));
            Assert.False(policy.IsWindowDown);
            Assert.Equal(PlayerWindowAction.None, policy.Update(true, false, t0.AddMilliseconds(1400)));

            // Aiming again before the delay cancels the pending roll-up.
            Assert.Equal(PlayerWindowAction.RollDown, policy.Update(true, true, t0.AddMilliseconds(2000)));
            Assert.Equal(PlayerWindowAction.None, policy.Update(true, false, t0.AddMilliseconds(2100)));
            Assert.Equal(PlayerWindowAction.None, policy.Update(true, true, t0.AddMilliseconds(2200)));
            Assert.True(policy.IsWindowDown);
            // Aiming at 2200 cancelled the pending raise; stopping at 3300 schedules it for 4300.
            Assert.Equal(PlayerWindowAction.None, policy.Update(true, false, t0.AddMilliseconds(3300)));
            Assert.Equal(PlayerWindowAction.None, policy.Update(true, false, t0.AddMilliseconds(4200)));
            Assert.Equal(PlayerWindowAction.RollUp, policy.Update(true, false, t0.AddMilliseconds(4300)));
        }

        [Fact]
        public void WindowPolicy_DisabledOrOnFoot_DoesNothing_AndResetsWhenLeavingVehicle()
        {
            PlayerWindowSettings disabled = new PlayerWindowSettings { Enabled = false };
            PlayerWindowPolicy off = new PlayerWindowPolicy(disabled);
            Assert.Equal(PlayerWindowAction.None, off.Update(true, true, DateTime.UtcNow));
            Assert.False(off.IsWindowDown);

            PlayerWindowPolicy policy = new PlayerWindowPolicy(new PlayerWindowSettings { Enabled = true, RollUpDelayMs = 500 });
            DateTime t0 = DateTime.UtcNow;
            Assert.Equal(PlayerWindowAction.None, policy.Update(false, true, t0));
            Assert.Equal(PlayerWindowAction.RollDown, policy.Update(true, true, t0.AddSeconds(1)));
            Assert.Equal(PlayerWindowAction.None, policy.Update(false, false, t0.AddSeconds(2)));
            Assert.False(policy.IsWindowDown);
            Assert.Equal(PlayerWindowAction.RollDown, policy.Update(true, true, t0.AddSeconds(3)));
        }

        [Fact]
        public void WindowPolicy_ManualCommandsHoldUntilManualUp_OrNextAimCycle()
        {
            PlayerWindowPolicy policy = new PlayerWindowPolicy(new PlayerWindowSettings { Enabled = true, RollUpDelayMs = 100 });
            DateTime t0 = DateTime.UtcNow;
            Assert.Equal(PlayerWindowAction.RollDown, policy.ManualDown());
            Assert.True(policy.IsWindowDown);
            // Manual down is held: it must not auto-raise while not aiming.
            Assert.Equal(PlayerWindowAction.None, policy.Update(true, false, t0));
            Assert.Equal(PlayerWindowAction.None, policy.Update(true, false, t0.AddSeconds(5)));
            Assert.True(policy.IsWindowDown);
            Assert.Equal(PlayerWindowAction.RollUp, policy.ManualUp());
            Assert.False(policy.IsWindowDown);
            Assert.Equal(PlayerWindowAction.RollDown, policy.ManualToggle());
            Assert.Equal(PlayerWindowAction.RollUp, policy.ManualToggle());
        }

        [Fact]
        public void WindowCommand_ParsesArguments()
        {
            Assert.Equal(PlayerWindowCommand.Toggle, PlayerWindowPolicy.ParseCommand(""));
            Assert.Equal(PlayerWindowCommand.Toggle, PlayerWindowPolicy.ParseCommand(" toggle "));
            Assert.Equal(PlayerWindowCommand.Down, PlayerWindowPolicy.ParseCommand("DOWN"));
            Assert.Equal(PlayerWindowCommand.Down, PlayerWindowPolicy.ParseCommand("bajar"));
            Assert.Equal(PlayerWindowCommand.Up, PlayerWindowPolicy.ParseCommand("subir"));
            Assert.Equal(PlayerWindowCommand.Status, PlayerWindowPolicy.ParseCommand("status"));
            Assert.Equal(PlayerWindowCommand.None, PlayerWindowPolicy.ParseCommand("invalid"));
        }

        [Fact]
        public void RepoConfig_ContainsPlayerWindowSettings_AndQuickKeysAreNone()
        {
            DirectoryInfo dir = new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory);
            while (dir != null && !File.Exists(Path.Combine(dir.FullName, "EcoSystem.sln"))) dir = dir.Parent;
            Assert.NotNull(dir);
            string root = dir.FullName;
            string ini = File.ReadAllText(Path.Combine(root, "config", "ecocore.ini"), System.Text.Encoding.UTF8);
            Assert.Contains("[Player]", ini);
            Assert.Contains("RollDownWindowOnAim=true", ini);
            Assert.Contains("RollUpWindowDelayMs=", ini);
            foreach (string resource in new[] { "EcoCareer", "EcoScene", "EcoEvidence" })
            {
                string cfg = File.ReadAllText(Path.Combine(root, "src", resource, "config.json"), System.Text.Encoding.UTF8);
                Assert.Contains("\"quickKey\": \"None\"", cfg);
                Assert.DoesNotContain("\"quickKey\": \"F8\"", cfg);
            }
        }
    }
}
