using System;
using System.Collections.Generic;
using EcoCore.API;

namespace EcoCore.Tests.TestHelpers
{
    internal sealed class RecordingResource : IEcoResource
    {
        private readonly List<string> _calls;

        public RecordingResource(string name, List<string> calls)
        {
            _calls = calls;
            ResourceName = name;
        }

        public string ResourceName { get; private set; }
        public Version Version { get { return new Version(2, 1, 0); } }
        public IEcoCore Core { get; private set; }
        public int TickCount { get; private set; }
        public TestPingEvent LastPing { get; private set; }

        public void OnLoad(IEcoCore core)
        {
            Core = core;
            _calls.Add(ResourceName + ":load");
            core.Events.Subscribe<TestPingEvent>(delegate(TestPingEvent e)
            {
                LastPing = e;
                _calls.Add(ResourceName + ":ping");
            });
        }

        public void OnUnload()
        {
            _calls.Add(ResourceName + ":unload");
        }

        public void OnTick()
        {
            TickCount++;
            _calls.Add(ResourceName + ":tick");
        }
    }

    /// <summary>Throws in OnTick following a repeating pattern of true (throw) / false (success).</summary>
    internal sealed class PatternTickResource : IEcoResource
    {
        private readonly bool[] _pattern;
        private int _index;

        public PatternTickResource(string name, params bool[] pattern)
        {
            ResourceName = name;
            _pattern = pattern;
        }

        public string ResourceName { get; private set; }
        public Version Version { get { return new Version(1, 0); } }
        public int TickCalls;
        public int UnloadCalls;
        public IEcoCore Core;

        public void OnLoad(IEcoCore core)
        {
            Core = core;
            core.Events.Subscribe<TestPingEvent>(delegate { });
        }

        public void OnUnload()
        {
            UnloadCalls++;
        }

        public void OnTick()
        {
            TickCalls++;
            bool shouldThrow = _pattern[_index % _pattern.Length];
            _index++;
            if (shouldThrow) throw new InvalidOperationException("boom " + ResourceName);
        }
    }

    internal sealed class ThrowingLoadResource : IEcoResource
    {
        public string ResourceName { get { return "BrokenLoad"; } }
        public Version Version { get { return new Version(1, 0); } }

        public void OnLoad(IEcoCore core)
        {
            core.Events.Subscribe<TestPingEvent>(delegate { });
            throw new InvalidOperationException("load failed");
        }

        public void OnUnload() { }
        public void OnTick() { }
    }
}
