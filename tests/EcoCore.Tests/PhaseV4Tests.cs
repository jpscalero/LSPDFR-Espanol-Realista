using System;
using System.IO;
using System.Linq;
using EcoCore.API;
using EcoCore.Resources.EcoComms;
using EcoCore.Resources.EcoTraffic;
using System.Collections.Generic;
using EcoCore.Tests.TestHelpers;
using Xunit;

namespace EcoCore.Tests
{
    public class PhaseV4Tests
    {
        [Fact]
        public void VoicePatch_HasUniqueTurnKeysAndNoTenCodes()
        {
            DirectoryInfo root=new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory);
            while (root!=null && !File.Exists(Path.Combine(root.FullName,"EcoSystem.sln"))) root=root.Parent;
            Assert.NotNull(root);
            string path=Path.Combine(root.FullName,"src","EcoComms","data","dialogues_es_es_v4_patch.json");
            var data=EcoJson.AsObject(EcoJson.Parse(File.ReadAllText(path)));
            var files=new HashSet<string>();
            var turns=new HashSet<string>();
            foreach (object raw in EcoJson.AsArray(data["entries"]))
            {
                var entry=EcoJson.AsObject(raw);
                Assert.True(files.Add(EcoJson.GetString(entry,"file","")));
                string key=EcoJson.GetString(entry,"dialogue_id","")+":"+
                    EcoJson.GetDouble(entry,"variant",0)+":"+EcoJson.GetDouble(entry,"turn_index",0);
                Assert.True(turns.Add(key));
                Assert.DoesNotContain("10-",EcoJson.GetString(entry,"text",""));
            }
        }

        private sealed class Audio : IEcoAudioBridge
        {
            public EcoAudioBus? Active;
            public bool PlayCue(string id,string path,EcoAudioBus bus,int ttl,int duration,bool click=false) { return true; }
            public bool PlayCue(string id,string path,EcoAudioBus bus,int ttl,int duration,bool click,string profile) { return true; }
            public bool PlayCue3D(string id,string path,EcoVector3 p,float distance,int ttl,int duration=1200) { return true; }
            public void StopBus(EcoAudioBus bus) { if (Active==bus) Active=null; }
            public void SetAvoidOverlap(bool enabled) { }
            public void SetPushToTalk(bool active) { }
            public bool IsBusActive(EcoAudioBus bus) { return Active==bus; }
        }

        [Fact]
        public void Ambient_RespectsDutyPauseIntervalAndPriority()
        {
            var chatter=new AmbientRadioChatter(1) { MinSeconds=45, MaxSeconds=45 };
            chatter.SetFiles(new[] {"a.wav","b.wav"});
            var audio=new Audio();
            var t=new DateTime(2026,1,1);
            Assert.Null(chatter.Tick(t,false,false,audio));
            Assert.Null(chatter.Tick(t,true,false,audio));
            Assert.Null(chatter.Tick(t.AddSeconds(44),true,false,audio));
            audio.Active=EcoAudioBus.Critical;
            Assert.Null(chatter.Tick(t.AddSeconds(45),true,false,audio));
            audio.Active=EcoAudioBus.Dispatch;
            Assert.Null(chatter.Tick(t.AddSeconds(90),true,false,audio));
            audio.Active=null;
            Assert.NotNull(chatter.Tick(t.AddSeconds(135),true,false,audio));
            Assert.Null(chatter.Tick(t.AddSeconds(136),true,true,audio));
            Assert.Null(chatter.Tick(t.AddSeconds(200),true,false,audio));
        }

        [Fact]
        public void Stitcher_RequiresEveryFragmentAndPreservesPlateOrder()
        {
            using (var dir=new TempDirectory())
            {
                string[] keys={"prefix_plate","digit_1","letter_a","digit_2","zone_VINE","suffix_confirm"};
                foreach (string key in keys) File.WriteAllBytes(dir.Combine(key+".wav"),new byte[] {1});
                string entries=string.Join(",",keys.Select(k => "{\"key\":\""+k+"\",\"file\":\""+k+".wav\"}"));
                File.WriteAllText(dir.Combine("voices_manifest.json"),"{\"entries\":["+entries+"]}");
                var stitch=new EcoSpeechStitcher(); stitch.Load(dir.Path);
                string[] paths;
                Assert.True(stitch.TryPlate("1A-2","VINE",null,out paths));
                Assert.Equal(new[] {"prefix_plate.wav","digit_1.wav","letter_a.wav","digit_2.wav","zone_VINE.wav","suffix_confirm.wav"},paths.Select(Path.GetFileName));
                Assert.False(stitch.TryPlate("1A-2","UNKNOWN",null,out paths));
                Assert.Null(paths);
            }
        }

        [Fact]
        public void RadioProfiles_KeepTelephoneCleanAndStreetSquelch()
        {
            Assert.False(RadioAcoustics.HasClick("radio_room",false,EcoAudioBus.Dispatch));
            Assert.True(RadioAcoustics.HasClick("radio_room",true,EcoAudioBus.Dispatch));
            Assert.False(RadioAcoustics.HasSquelch("radio_room"));
            Assert.False(RadioAcoustics.HasClick("police_vhf",false,EcoAudioBus.Dispatch));
            Assert.True(RadioAcoustics.HasClick("police_vhf",true,EcoAudioBus.Dispatch));
            Assert.True(RadioAcoustics.HasSquelch("police_vhf"));
            foreach (string p in new[] {"telephone_internal","telephone_commercial"})
            {
                Assert.False(RadioAcoustics.HasClick(p,true,EcoAudioBus.Critical));
                Assert.False(RadioAcoustics.HasSquelch(p));
            }
            var scheduler=new EcoAudioScheduler();
            scheduler.Enqueue("critical",EcoAudioBus.Critical,1000,2000,DateTime.UtcNow);
            Assert.Equal(.2f,scheduler.GetBusGain(EcoAudioBus.Ambient));
        }

        [Fact]
        public void SpeechMix_NormalizesAndBlendsWithinBounds()
        {
            Assert.InRange(SpeechMixMath.NormalizationGain(.1,.2),1.737f,1.739f);
            Assert.Equal(0f,SpeechMixMath.NormalizationGain(0,0));
            Assert.Equal(.5f,SpeechMixMath.Blend(0,1,.5f));
            Assert.Equal(1f,SpeechMixMath.Blend(0,1,2));
        }

        [Fact]
        public void SceneLimitsAndForensicsGuardAreBounded()
        {
            Assert.True(ScenePropBudget.CanAdd(23,100));
            Assert.False(ScenePropBudget.CanAdd(24,100));
            Assert.False(ScenePropBudget.CanAdd(0,0));
            Assert.True(EmergencyScenePolicy.RequestForensics(EmergencyService.Ems,true,false));
            Assert.False(EmergencyScenePolicy.RequestForensics(EmergencyService.Ems,true,true));
            Assert.False(EmergencyScenePolicy.RequestForensics(EmergencyService.Fire,true,false));
        }

        [Fact]
        public void PlateCache_ExpiresAndEvictsLeastRecentlyUsed()
        {
            var cache=new PlateLookupCache<string>(2);
            var t=new DateTime(2026,1,1);
            cache.Put("a","",t.AddSeconds(10)); cache.Put("b","alert",t.AddSeconds(10));
            string value;
            Assert.True(cache.TryGet("A",t,out value)); Assert.Equal("",value);
            cache.Put("c","",t.AddSeconds(10));
            Assert.False(cache.TryGet("b",t,out value));
            Assert.False(cache.TryGet("a",t.AddSeconds(10),out value));
        }
    }
}
