using System;
using System.Collections.Generic;
using System.IO;
using EcoCore.API;
using EcoCore.Resources.EcoVoiceAI;
using EcoCore.Tests.TestHelpers;
using Xunit;

namespace EcoCore.Tests
{
    public class VoiceRulesPhaseTests
    {
        [Fact]
        public void OfflineRules_StaticSuspectResponses_ReadVoiceRulesJson_WithEightVariantsPerPhase()
        {
            string[] phases = { "denial", "excuse", "contradiction", "confession" };
            for (int p = 0; p < phases.Length; p++)
            {
                IReadOnlyList<string> variants = OfflineRuleProvider.GetSuspectVariants("es", phases[p]);
                Assert.True(variants.Count >= 8, phases[p] + " has " + variants.Count);
            }
            HashSet<string> seen = new HashSet<string>();
            for (int i = 0; i < 8; i++)
                seen.Add(OfflineRuleProvider.BuildSuspectResponse(0, "SUSPECT-1", "¿Dónde estabas?", 1, 0, 0));
            Assert.True(seen.Count >= 6, "expected varied responses, got " + seen.Count);
            string contradiction = OfflineRuleProvider.BuildSuspectResponse(2, "SUSPECT-1", "¿Dónde estabas?", 3, 1, 2);
            Assert.Contains("3", contradiction);
            string en = OfflineRuleProvider.BuildSuspectResponse(1, "S-EN", "Where were you?", 0, 0, 0);
            Assert.False(string.IsNullOrWhiteSpace(en));
        }

        [Fact]
        public void OfflineParser_AcceptsSpanishProtocolAliases()
        {
            OfflineRuleProvider provider = new OfflineRuleProvider(null);
            Assert.Equal("Available", provider.ParseIntent("unidad libre").Argument);
            Assert.Equal("EnRoute", provider.ParseIntent("en camino").Argument);
            Assert.Equal("OnScene", provider.ParseIntent("en el lugar").Argument);
            Assert.Equal("Code4", provider.ParseIntent("controlado").Argument);
            Assert.Equal("Panic", provider.ParseIntent("apoyo urgente").Argument);
            Assert.Equal("Detained", provider.ParseIntent("sospechoso detenido").Argument);
        }

        [Fact]
        public void InterrogationEngine_DoesNotCountEvidenceFromOtherCases()
        {
            using (EcoTestHarness h = new EcoTestHarness(TestProfile.UsSa()))
            {
                h.Db.Execute("CREATE TABLE IF NOT EXISTS ev_items (id INTEGER PRIMARY KEY AUTOINCREMENT, case_number TEXT, evidence_type TEXT)");
                h.Db.Execute("INSERT INTO ev_items (case_number, evidence_type) VALUES ('OTHER-CASE', 'weapon')");
                InterrogationEngine engine = new InterrogationEngine(h.Db, "INNOCENT-1", "NO-CASE");
                engine.Ask("¿Dónde estabas?");
                Assert.Equal(0, engine.LastEvidenceCount);
                InterrogationEngine linked = new InterrogationEngine(h.Db, "SUSPECT-2", "OTHER-CASE");
                linked.Ask("¿Dónde estabas?");
                Assert.Equal(1, linked.LastEvidenceCount);
            }
        }
    }

    public class AudioSchedulerPhaseTests
    {
        [Fact]
        public void Scheduler_Ducking_Ttl_Overlap_And_Pause()
        {
            EcoAudioScheduler s = new EcoAudioScheduler();
            DateTime now = new DateTime(2026, 12, 27, 12, 0, 0, DateTimeKind.Utc);
            Assert.True(s.Enqueue("radio_available", EcoAudioBus.Dispatch, 1000, 5000, now));
            Assert.Equal("radio_available", s.ActiveCueId(EcoAudioBus.Dispatch));
            Assert.False(s.Enqueue("radio_available", EcoAudioBus.Dispatch, 1000, 5000, now)); // duplicate active
            Assert.True(s.Enqueue("radio_busy", EcoAudioBus.Dispatch, 1000, 5000, now));
            Assert.Equal(1, s.QueuedCount(EcoAudioBus.Dispatch));

            Assert.True(s.Enqueue("radio_panic", EcoAudioBus.Critical, 500, 5000, now));
            Assert.Equal(0.35f, s.GetBusGain(EcoAudioBus.Dispatch), 3);
            Assert.Equal(0.45f, s.GetBusGain(EcoAudioBus.Scene3D), 3);
            Assert.Equal(0.20f, s.GetBusGain(EcoAudioBus.Ambient), 3);
            Assert.Equal(1f, s.GetBusGain(EcoAudioBus.Critical), 3);
            s.PushToTalk = true;
            Assert.Equal(0f, s.GetBusGain(EcoAudioBus.Ambient), 3);
            s.PushToTalk = false;
            s.Paused = true;
            Assert.Equal(0f, s.GetBusGain(EcoAudioBus.Critical), 3);
            s.Paused = false;

            // TTL: a cue queued for 100 ms expires before the active one ends.
            EcoAudioScheduler ttl = new EcoAudioScheduler();
            Assert.True(ttl.Enqueue("a", EcoAudioBus.Ambient, 5000, 5000, now));
            Assert.True(ttl.Enqueue("stale", EcoAudioBus.Ambient, 500, 100, now));
            Assert.True(ttl.Enqueue("fresh", EcoAudioBus.Ambient, 500, 5000, now));
            ttl.Tick(now.AddMilliseconds(1000));
            Assert.Equal("a", ttl.ActiveCueId(EcoAudioBus.Ambient));
            Assert.Equal("fresh", ttl.OnEnded(EcoAudioBus.Ambient, now.AddMilliseconds(1000)));
            Assert.Equal("fresh", ttl.ActiveCueId(EcoAudioBus.Ambient));

            EcoAudioScheduler overlap = new EcoAudioScheduler();
            overlap.AvoidOverlap = true;
            Assert.True(overlap.Enqueue("one", EcoAudioBus.Dispatch, 1000, 5000, now));
            Assert.False(overlap.Enqueue("two", EcoAudioBus.Dispatch, 1000, 5000, now));
            Assert.True(overlap.Enqueue("scene", EcoAudioBus.Scene3D, 1000, 5000, now));
        }

        [Fact]
        public void Keys_ParseModifiers_AndExtendedKeys()
        {
            Assert.Equal(EcoKey.F6, EcoKeys.Parse("F6", EcoKey.None));
            Assert.Equal(EcoKey.None, EcoKeys.Parse("None", EcoKey.F1));
            EcoKey combo = EcoKeys.Parse("Ctrl+Shift+F6", EcoKey.None);
            Assert.Equal(6, EcoKeys.BaseKey(combo));
            Assert.True((EcoKeys.Modifiers(combo) & (int)EcoKey.Ctrl) != 0);
            Assert.True((EcoKeys.Modifiers(combo) & (int)EcoKey.Shift) != 0);
            Assert.Equal(0, EcoKeys.Modifiers(combo) & (int)EcoKey.Alt);
            Assert.Equal(0x42, EcoKeys.BaseKey(EcoKeys.Parse("Ctrl+B", EcoKey.None)));
            Assert.Equal(EcoKey.F6, EcoKeys.Parse("Basura+F6", EcoKey.F6));
        }
    }
}
