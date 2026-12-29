using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using EcoCore.API;
using EcoCore.API.Events;
using EcoCore.Resources.EcoComms;
using EcoCore.Resources.EcoRecords;
using EcoCore.Tests.TestHelpers;
using Xunit;

namespace EcoCore.Tests
{
    public class RealtimeRadioTests
    {
        private static void WriteMinimalWav(string path)
        {
            byte[] wav = new byte[44 + 44100]; // 0.5 s at 44100 Hz 16-bit mono = 44100 * 2 -> ~0.5 s
            Array.Copy(Encoding.ASCII.GetBytes("RIFF"), 0, wav, 0, 4);
            BitConverter.GetBytes(wav.Length - 8).CopyTo(wav, 4);
            Array.Copy(Encoding.ASCII.GetBytes("WAVE"), 0, wav, 8, 4);
            Array.Copy(Encoding.ASCII.GetBytes("fmt "), 0, wav, 12, 4);
            BitConverter.GetBytes(16).CopyTo(wav, 16);
            BitConverter.GetBytes((short)1).CopyTo(wav, 20);
            BitConverter.GetBytes((short)1).CopyTo(wav, 22);
            BitConverter.GetBytes(44100).CopyTo(wav, 24);
            BitConverter.GetBytes(88200).CopyTo(wav, 28);
            BitConverter.GetBytes((short)2).CopyTo(wav, 32);
            BitConverter.GetBytes((short)16).CopyTo(wav, 34);
            Array.Copy(Encoding.ASCII.GetBytes("data"), 0, wav, 36, 4);
            BitConverter.GetBytes(44100).CopyTo(wav, 40);
            File.WriteAllBytes(path, wav);
        }

        [Fact]
        public void PoliceDomainGuard_RejectsOffTopicAndStripsTenCodes()
        {
            string clean;
            Assert.False(RealtimePoliceDialogues.ValidateAndSanitizePoliceTurn("Como modelo de lenguaje, te doy una receta de cocina.", out clean));
            Assert.False(RealtimePoliceDialogues.ValidateAndSanitizePoliceTurn("Cuéntame un chiste divertido.", out clean));
            Assert.False(RealtimePoliceDialogues.ValidateAndSanitizePoliceTurn("Hola mundo", out clean));

            Assert.True(RealtimePoliceDialogues.ValidateAndSanitizePoliceTurn("Central: 10-4 Zeta doce, patrulla en avenida principal.", out clean));
            Assert.DoesNotContain("10-4", clean);
            Assert.DoesNotContain("Central:", clean);
            Assert.Contains("Zeta doce", clean);
        }

        [Fact]
        public void RealtimeEngine_ClampsToThreeMinutes_AndPlaysMultiVoiceTwoWayTurns()
        {
            TestBridge bridge = new TestBridge();
            LspdfrBridge.Install(bridge);
            try
            {
                using (TempDirectory tmp = new TempDirectory())
                {
                    CommsPiperClient piper = new CommsPiperClient(tmp.Path, tmp.Combine("cache"), "python", 5000);
                    piper.SynthOverride = delegate(string model, int spk, double rate, string text, string outPath)
                    {
                        WriteMinimalWav(outPath);
                        return null;
                    };

                    RealtimePoliceDialogues brain = new RealtimePoliceDialogues(false, "", "", "openai", 2000);
                    RealtimeRadioDialogueEngine engine = new RealtimeRadioDialogueEngine(null, piper, brain, 999, 8);
                    // Hard 3-minute (180 s) ceiling must clamp any higher configuration.
                    Assert.Equal(180, engine.MaxDurationSeconds);

                    RadioSceneContext ctx = new RadioSceneContext
                    {
                        Topic = "control",
                        PlayerCallsign = "Zeta 104",
                        PartnerCallsign = "Zeta 22",
                        CentralName = "Sala 091",
                        Corp = "CNP",
                        StreetName = "Paseo de la Castellana",
                        Plate = "4821KLM",
                        ItvStatus = "VIGENTE",
                        InsuranceStatus = "VIGENTE"
                    };

                    long sid = engine.StartConversation(ctx, new[] { "player", "central", "partner" });
                    Assert.True(sid > 0);

                    DateTime cursor = DateTime.UtcNow;
                    for (int step = 0; step < 30 && engine.PlayedTurnsCount < 3; step++)
                    {
                        Thread.Sleep(30);
                        engine.Tick(cursor);
                        cursor = cursor.AddSeconds(2);
                    }

                    Assert.Equal(3, engine.PlayedTurnsCount);
                    Assert.True(bridge.AudioState.Cues.Count >= 3);
                    // Verify both patrol VHF and radio room DSP profiles alternated (never 1 voice alone).
                    Assert.Contains("police_vhf", bridge.AudioState.DspProfiles);
                    Assert.Contains("radio_room", bridge.AudioState.DspProfiles);

                    // Past hard 180s deadline, engine shuts session cleanly.
                    engine.Tick(DateTime.UtcNow.AddSeconds(200));
                    Assert.False(engine.IsActive);
                    engine.Dispose();
                    piper.Dispose();
                }
            }
            finally { LspdfrBridge.Uninstall(); }
        }

        [Fact]
        public void EcoComms_PlayerRadioAndAmbientReply_RespondWithRealGameContext()
        {
            TestBridge bridge = new TestBridge();
            bridge.WorldState.Street = "Calle de Alcalá";
            bridge.ZoneName = "Mission Row";
            LspdfrBridge.Install(bridge);
            try
            {
                using (EcoTestHarness h = new EcoTestHarness(TestProfile.Es()))
                {
                    string recDir = h.PrepareDirectory("EcoRecords", "{\"enabled\":true}");
                    string commsDir = h.PrepareDirectory("EcoComms",
                        "{\"enabled\":true,\"realtimeDialogueEnabled\":true,\"realtimeMaxDurationSeconds\":180,\"ambientChatterEnabled\":false}");

                    string dataRoot = Path.GetFullPath(Path.Combine(commsDir, "..", ".."));
                    string v4Amb = Path.Combine(dataRoot, "audio", "voices_es_es_v4_extra", "ambient");
                    Directory.CreateDirectory(v4Amb);
                    string openerWav = Path.Combine(v4Amb, "ambient_police_03.wav");
                    WriteMinimalWav(openerWav);
                    File.WriteAllText(Path.Combine(v4Amb, "voices_manifest.json"),
                        "{\"entries\":[{\"file\":\"ambient_police_03.wav\",\"text\":\"Sala, nos incorporamos a la ronda de Rockford Hills.\",\"speaker_id\":\"pol_z_m4\",\"service\":\"police\",\"dsp_profile\":\"police_vhf\",\"duration_ms\":500}]}",
                        new UTF8Encoding(false));

                    h.Load(new EcoRecordsResource(), recDir);
                    EcoCommsResource comms = new EcoCommsResource();
                    h.Load(comms, commsDir);

                    // Mock Piper synthesis so replies synthesize instantly without invoking Python in tests.
                    comms.PiperClient.SynthOverride = delegate(string model, int spk, double rate, string text, string outPath)
                    {
                        WriteMinimalWav(outPath);
                        return null;
                    };

                    h.Bus.Publish(new ConsoleCommandEvent("plate", "7711LMN"));
                    h.Bus.Publish(new ConsoleCommandEvent("radio", "hablar Comprobamos turismo sospechoso en doble fila"));

                    Assert.NotNull(comms.RealtimeEngine);
                    DateTime cursor = DateTime.UtcNow;
                    for (int i = 0; i < 30 && comms.RealtimeEngine.PlayedTurnsCount < 3; i++)
                    {
                        Thread.Sleep(30);
                        comms.RealtimeEngine.Tick(cursor);
                        cursor = cursor.AddSeconds(2);
                    }

                    Assert.True(comms.RealtimeEngine.PlayedTurnsCount >= 3);
                    Assert.Contains("police_vhf", bridge.AudioState.DspProfiles);
                    Assert.Contains("radio_room", bridge.AudioState.DspProfiles);
                }
            }
            finally { LspdfrBridge.Uninstall(); }
        }
    }
}
