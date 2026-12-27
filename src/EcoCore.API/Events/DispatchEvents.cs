namespace EcoCore.API.Events
{
    /// <summary>Published when a dispatch call is created. Any resource can publish or consume it.</summary>
    public sealed class CallCreatedEvent : EcoEventBase
    {
        public CallCreatedEvent(long callId, string title, string description, string priority, string location) : base("dispatch.callCreated")
        {
            CallId = callId;
            Title = title;
            Description = description;
            Priority = priority;
            Location = location;
        }

        public long CallId { get; private set; }
        public string Title { get; private set; }
        public string Description { get; private set; }
        public string Priority { get; private set; }
        public string Location { get; private set; }
    }

    /// <summary>Published when a dispatch call is closed. Publish it to close a call opened by another resource.</summary>
    public sealed class CallClosedEvent : EcoEventBase
    {
        public CallClosedEvent(long callId, string outcome, string closedBy) : base("dispatch.callClosed")
        {
            CallId = callId;
            Outcome = outcome;
            ClosedBy = closedBy;
        }

        public long CallId { get; private set; }
        public string Outcome { get; private set; }
        public string ClosedBy { get; private set; }
    }
}
