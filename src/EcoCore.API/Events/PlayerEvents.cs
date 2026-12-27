namespace EcoCore.API.Events
{
    /// <summary>Published by the host once a valid player character is available.</summary>
    public sealed class PlayerReadyEvent : EcoEventBase
    {
        public PlayerReadyEvent(string playerName) : base("player.ready") { PlayerName = playerName ?? string.Empty; }
        public string PlayerName { get; private set; }
    }

    /// <summary>Published by the host when the player wanted level changes.</summary>
    public sealed class PlayerWantedLevelChangedEvent : EcoEventBase
    {
        public PlayerWantedLevelChangedEvent(int previousLevel, int currentLevel) : base("player.wantedLevelChanged")
        {
            PreviousLevel = previousLevel;
            CurrentLevel = currentLevel;
        }

        public int PreviousLevel { get; private set; }
        public int CurrentLevel { get; private set; }
    }

    /// <summary>Published by the host when the player goes on or off duty in LSPDFR.</summary>
    public sealed class PlayerOnDutyChangedEvent : EcoEventBase
    {
        public PlayerOnDutyChangedEvent(bool onDuty) : base("player.dutyChanged") { OnDuty = onDuty; }
        public bool OnDuty { get; private set; }
    }
}
