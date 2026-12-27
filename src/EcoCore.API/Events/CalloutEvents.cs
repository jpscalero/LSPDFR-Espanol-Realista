using System;

namespace EcoCore.API.Events
{
    /// <summary>Published when an LSPDFR callout is accepted by the player.</summary>
    public sealed class CalloutStartedEvent : EcoEventBase
    {
        public CalloutStartedEvent(string calloutName, string calloutType, string agency, string zone, string location)
            : base("callout.started")
        {
            CalloutName = calloutName ?? string.Empty;
            CalloutType = calloutType ?? string.Empty;
            Agency = agency ?? string.Empty;
            Zone = zone ?? string.Empty;
            Location = location ?? string.Empty;
        }

        public string CalloutName { get; private set; }
        public string CalloutType { get; private set; }
        public string Agency { get; private set; }
        public string Zone { get; private set; }
        public string Location { get; private set; }
    }

    /// <summary>Published when a callout ends, with its duration and result.</summary>
    public sealed class CalloutCompletedEvent : EcoEventBase
    {
        public CalloutCompletedEvent(string calloutName, string calloutType, string agency, string zone, TimeSpan duration, string result)
            : base("callout.completed")
        {
            CalloutName = calloutName ?? string.Empty;
            CalloutType = calloutType ?? string.Empty;
            Agency = agency ?? string.Empty;
            Zone = zone ?? string.Empty;
            Duration = duration < TimeSpan.Zero ? TimeSpan.Zero : duration;
            Result = result ?? string.Empty;
        }

        public string CalloutName { get; private set; }
        public string CalloutType { get; private set; }
        public string Agency { get; private set; }
        public string Zone { get; private set; }
        public TimeSpan Duration { get; private set; }
        public double DurationSeconds { get { return Duration.TotalSeconds; } }
        public string Result { get; private set; }
    }

    /// <summary>Published when a dispatch record (for example a callout history row) is created or updated.</summary>
    public sealed class DispatchRecordCreatedEvent : EcoEventBase
    {
        public DispatchRecordCreatedEvent(long recordId, string recordType, string status, string title, string agency, string zone, string result, double durationSeconds)
            : base("dispatch.recordCreated")
        {
            RecordId = recordId;
            RecordType = recordType ?? string.Empty;
            Status = status ?? string.Empty;
            Title = title ?? string.Empty;
            Agency = agency ?? string.Empty;
            Zone = zone ?? string.Empty;
            Result = result ?? string.Empty;
            DurationSeconds = durationSeconds < 0d ? 0d : durationSeconds;
        }

        public long RecordId { get; private set; }
        public string RecordType { get; private set; }
        public string Status { get; private set; }
        public string Title { get; private set; }
        public string Agency { get; private set; }
        public string Zone { get; private set; }
        public string Result { get; private set; }
        public double DurationSeconds { get; private set; }
    }

    /// <summary>Severity of a <see cref="NotificationEvent"/>.</summary>
    public enum NotificationLevel
    {
        Info = 0,
        Success = 1,
        Warning = 2,
        Error = 3
    }

    /// <summary>Published to show a notification to the player (the host displays it in game) and to log it.</summary>
    public sealed class NotificationEvent : EcoEventBase
    {
        public NotificationEvent(string title, string message, NotificationLevel level = NotificationLevel.Info)
            : base("notification")
        {
            Title = title ?? string.Empty;
            Message = message ?? string.Empty;
            Level = level;
        }

        public string Title { get; private set; }
        public string Message { get; private set; }
        public NotificationLevel Level { get; private set; }
    }
}
