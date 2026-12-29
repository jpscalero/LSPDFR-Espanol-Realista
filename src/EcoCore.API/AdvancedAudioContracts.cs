namespace EcoCore.API
{
    public static class RadioAcoustics
    {
        public static bool IsTelephone(string profile) { return profile!=null && profile.StartsWith("telephone_",System.StringComparison.OrdinalIgnoreCase); }
        public static bool IsStreet(string profile) { return profile=="police_vhf" || profile=="police_air" || profile=="fire_vhf" || profile=="ems_vhf"; }
        public static bool HasClick(string profile, bool requested, EcoAudioBus bus)
        {
            return !IsTelephone(profile) && (bus==EcoAudioBus.Dispatch || bus==EcoAudioBus.Critical) &&
                (requested || IsStreet(profile) || profile=="radio_room" || profile=="police_room");
        }
        public static bool HasSquelch(string profile) { return IsStreet(profile); }
    }

    public static class SpeechMixMath
    {
        public static float NormalizationGain(double rms,double peak)
        {
            if (rms<=0 || peak<=0) return 0;
            return (float)System.Math.Min(0.89125/peak,0.17378/rms);
        }
        public static float Blend(float a,float b,float fraction)
        {
            float t=System.Math.Max(0f,System.Math.Min(1f,fraction));
            return a*(1f-t)+b*t;
        }
    }
    /// <summary>Optional audio composition on the host. File preparation runs outside the game tick.</summary>
    public interface IEcoSequenceAudioBridge
    {
        bool PlaySequence(string id, string[] paths, EcoAudioBus bus, int ttlMs,
            int durationHintMs, string dspProfile, float gain, int crossfadeMs);
    }

    public interface IEcoZoneContext
    {
        string GetPlayerZoneCode();
    }

    public interface IEcoRadioEnvironment
    {
        void SetRadioEnvironment(bool enabled, bool enRoute);
    }
}
