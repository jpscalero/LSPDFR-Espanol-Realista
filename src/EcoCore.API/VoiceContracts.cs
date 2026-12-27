using System.Collections.Generic;

namespace EcoCore.API
{
    public sealed class VoiceMessage
    {
        public VoiceMessage(string role, string content)
        {
            Role = role ?? "user";
            Content = content ?? string.Empty;
        }

        public string Role { get; private set; }
        public string Content { get; private set; }
    }

    /// <summary>Speech-to-text provider contract. Offline implementations are allowed.</summary>
    public interface ISpeechToTextProvider
    {
        string Name { get; }
        string Transcribe(byte[] audio);
    }

    /// <summary>LLM provider contract used by EcoVoiceAI (offline rule provider or optional HTTP provider).</summary>
    public interface ILlmProvider
    {
        string Name { get; }
        string Complete(IReadOnlyList<VoiceMessage> messages, string systemPrompt);
    }

    /// <summary>Text-to-speech provider contract. Offline/silent implementations return false.</summary>
    public interface ITextToSpeechProvider
    {
        string Name { get; }
        bool Speak(string text, string outputPath = null);
    }
}
