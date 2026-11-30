using System;
using System.Collections.Generic;
using UnityEngine;

namespace GameInterrogation
{
    public enum NpcPersonality
    {
        Cautious = 0,
        Defiant = 1
    }

    public enum StatementKind
    {
        Public = 0,
        Hint = 1,
        Truth = 2,
        Cover = 3
    }

    public enum StatementUnlockRule
    {
        Always = 0,
        CameraEvidencePresented = 1,
        CameraEvidenceAndWeakness = 2,
        TruckEvidencePresented = 3
    }

    [Serializable]
    public class WeaknessConfig
    {
        public bool hasWeakness;
        [TextArea(2, 4)]
        public string weaknessSummary;
        [Range(0, 100)]
        public int minTrustToSatisfy = 40;
        public int trustDelta = 20;
        public int fearDelta = -10;
    }

    [Serializable]
    public class InterrogationStatement
    {
        public string id;
        public string topicId;
        [TextArea(2, 4)]
        public string text;
        public StatementKind kind = StatementKind.Public;
        public StatementUnlockRule unlockRule = StatementUnlockRule.Always;
        [Tooltip("Optional: ID of the cover statement superseded when this statement is disclosed.")]
        public string replacesStatementId;
    }

    [CreateAssetMenu(fileName = "NpcInterrogationProfile", menuName = "Interrogation/NpcInterrogationProfile")]
    public class NpcInterrogationProfile : ScriptableObject
    {
        [Header("Identity")]
        public string npcKey = "minh";
        public string displayName = "Minh";
        public NpcPersonality personality = NpcPersonality.Cautious;

        [TextArea(2, 4)]
        public string speechStyle = "Xưng 'tôi', gọi điều tra viên là 'anh'. Nói ngắn, dè dặt, lo lắng.";

        [Header("Initial Psychology (0..100)")]
        [Range(0, 100)] public int initialTrust = 40;
        [Range(0, 100)] public int initialFear = 20;

        [Header("Weakness")]
        public WeaknessConfig weakness = new WeaknessConfig();

        [Header("Statements")]
        public List<InterrogationStatement> statements = new List<InterrogationStatement>();

        [Header("Public Facts (Allowed context only)")]
        [TextArea(1, 3)]
        public List<string> publicFacts = new List<string>();

        public InterrogationStatement FindStatement(string statementId)
        {
            if (string.IsNullOrEmpty(statementId)) return null;
            for (int i = 0; i < statements.Count; i++)
            {
                if (statements[i] != null && statements[i].id == statementId)
                    return statements[i];
            }
            return null;
        }

        public bool ValidateConfig(out string error)
        {
            if (string.IsNullOrWhiteSpace(npcKey))
            {
                error = "npcKey is empty.";
                return false;
            }
            if (string.IsNullOrWhiteSpace(displayName))
            {
                error = "displayName is empty.";
                return false;
            }

            var ids = new HashSet<string>();
            for (int i = 0; i < statements.Count; i++)
            {
                var st = statements[i];
                if (st == null || string.IsNullOrWhiteSpace(st.id) || string.IsNullOrWhiteSpace(st.text))
                {
                    error = $"Statement at index {i} is missing id or text.";
                    return false;
                }
                if (!ids.Add(st.id))
                {
                    error = $"Duplicate statement id '{st.id}'.";
                    return false;
                }
                if (!InterrogationRules.IsKnownTopic(st.topicId))
                {
                    error = $"Statement '{st.id}' has unknown topicId '{st.topicId}'.";
                    return false;
                }
                if (!Enum.IsDefined(typeof(StatementUnlockRule), st.unlockRule))
                {
                    error = $"Statement '{st.id}' has invalid unlockRule.";
                    return false;
                }
            }

            for (int i = 0; i < statements.Count; i++)
            {
                var st = statements[i];
                if (!string.IsNullOrEmpty(st.replacesStatementId) && FindStatement(st.replacesStatementId) == null)
                {
                    error = $"Statement '{st.id}' references missing replacesStatementId '{st.replacesStatementId}'.";
                    return false;
                }
            }

            error = null;
            return true;
        }
    }
}
