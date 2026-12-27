using EcoCore.API;

namespace EcoCore.Tests
{
    public sealed class TestPingEvent : EcoEventBase
    {
        public TestPingEvent(string payload = "") : base("test.ping")
        {
            Payload = payload ?? string.Empty;
        }

        public string Payload { get; private set; }
    }

    public sealed class TestOtherEvent : EcoEventBase
    {
        public TestOtherEvent(string payload = "") : base("test.other")
        {
            Payload = payload ?? string.Empty;
        }

        public string Payload { get; private set; }
    }
}
