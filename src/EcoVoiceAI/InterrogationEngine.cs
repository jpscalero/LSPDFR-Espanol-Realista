using System;
using System.Collections.Generic;
using EcoCore.API;

namespace EcoCore.Resources.EcoVoiceAI
{
    /// <summary>Multi-turn interrogation memory and suspect progression: denial -> excuse -> contradiction -> confession.</summary>
    public sealed class InterrogationEngine
    {
        private readonly IEcoDatabase _database;
        private readonly string _suspectId;
        private readonly string _caseNumber;
        private readonly List<VoiceMessage> _history = new List<VoiceMessage>();
        private int _turn;
        private int _lastEvidenceCount;
        private int _lastWarrantCount;
        private int _lastPriorCount;

        public InterrogationEngine(IEcoDatabase database, string suspectId, string caseNumber = null)
        {
            _database = database;
            _suspectId = (suspectId ?? string.Empty).Trim().ToUpperInvariant();
            _caseNumber = string.IsNullOrWhiteSpace(caseNumber) ? null : caseNumber.Trim();
        }

        public string SuspectId { get { return _suspectId; } }
        public int TurnCount { get { return _turn; } }
        public int CurrentPhase { get { return Math.Min(3, Math.Max(0, _turn - 1)); } }
        public int LastEvidenceCount { get { return _lastEvidenceCount; } }
        public int LastWarrantCount { get { return _lastWarrantCount; } }
        public int LastPriorCount { get { return _lastPriorCount; } }
        public IReadOnlyList<VoiceMessage> History { get { return _history; } }

        public string Ask(string question)
        {
            string text = (question ?? string.Empty).Trim();
            if (text.Length == 0) text = "...";
            VoiceMessage user = new VoiceMessage("user", text);
            _history.Add(user);
            _turn++;
            _lastEvidenceCount = CountEvidence();
            _lastWarrantCount = CountActive("SELECT COUNT(*) FROM rms_warrants WHERE identifier = @id AND status = 'active'");
            _lastPriorCount = CountActive("SELECT COUNT(*) FROM rms_criminal_history WHERE identifier = @id AND verdict = 'guilty'");
            string response = OfflineRuleProvider.BuildSuspectResponse(CurrentPhase, _suspectId, text, _lastEvidenceCount, _lastWarrantCount, _lastPriorCount);
            _history.Add(new VoiceMessage("assistant", response));
            return response;
        }

        public void RecordAssistantReply(string reply)
        {
            if (!string.IsNullOrWhiteSpace(reply)) _history.Add(new VoiceMessage("assistant", reply));
        }

        private int CountEvidence()
        {
            if (_database == null) return 0;
            string caseKey = _caseNumber ?? _suspectId;
            try
            {
                object linked = _database.Scalar("SELECT COUNT(*) FROM ev_items WHERE case_number = @key", EcoParams.From(new { key = caseKey }));
                int count = Convert.ToInt32(linked);
                if (count > 0) return count;
                try
                {
                    object viaCase = _database.Scalar("SELECT COUNT(*) FROM ev_items WHERE case_number IN (SELECT case_number FROM justice_cases WHERE defendant = @id)", EcoParams.From(new { id = _suspectId }));
                    count = Convert.ToInt32(viaCase);
                    if (count > 0) return count;
                }
                catch { }
                object all = _database.Scalar("SELECT COUNT(*) FROM ev_items");
                return Convert.ToInt32(all);
            }
            catch { return 0; }
        }

        private int CountActive(string sql)
        {
            if (_database == null) return 0;
            try { return Convert.ToInt32(_database.Scalar(sql, EcoParams.From(new { id = _suspectId }))); }
            catch { return 0; }
        }
    }
}
