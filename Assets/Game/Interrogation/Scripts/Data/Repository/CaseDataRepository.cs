using System;
using System.Collections.Generic;

namespace PoliceInterrogation
{
    public interface ICaseDataRepository
    {
        CaseDefinitionSO CaseDefinition { get; }
        NPCProfileSO GetNPC(string npcId);
        CaseFactSO GetFact(string factId);
        IReadOnlyList<KnowledgeEntry> GetKnowledgeEntries(string npcId);
        EvidenceSO GetEvidence(string evidenceId);
        DealSO GetDeal(string dealId);
        LocationData GetLocation(string locationId);
        ProgressionRuleData GetProgressionRule(string ruleId);
        ObjectiveData GetObjective(string objectiveId);
        EndingData GetEnding(string endingId);

        IReadOnlyCollection<NPCProfileSO> AllNPCs { get; }
        IReadOnlyCollection<CaseFactSO> AllFacts { get; }
        IReadOnlyCollection<EvidenceSO> AllEvidence { get; }
        IReadOnlyCollection<DealSO> AllDeals { get; }
        IReadOnlyCollection<LocationData> AllLocations { get; }
        IReadOnlyCollection<ProgressionRuleData> AllProgressionRules { get; }
        IReadOnlyCollection<ObjectiveData> AllObjectives { get; }
        IReadOnlyCollection<EndingData> AllEndings { get; }
    }

    /// <summary>
    /// Runtime read-only lookup repository built from a CaseDefinitionSO.
    /// Reads case-scoped knowledge entries directly from NPCProfileSO without mutating assets.
    /// </summary>
    public sealed class CaseDataRepository : ICaseDataRepository
    {
        private readonly Dictionary<string, NPCProfileSO> _npcs = new Dictionary<string, NPCProfileSO>();
        private readonly Dictionary<string, CaseFactSO> _facts = new Dictionary<string, CaseFactSO>();
        private readonly Dictionary<string, IReadOnlyList<KnowledgeEntry>> _knowledgeByNpcId = new Dictionary<string, IReadOnlyList<KnowledgeEntry>>();
        private readonly Dictionary<string, EvidenceSO> _evidence = new Dictionary<string, EvidenceSO>();
        private readonly Dictionary<string, DealSO> _deals = new Dictionary<string, DealSO>();
        private readonly Dictionary<string, LocationData> _locations = new Dictionary<string, LocationData>();
        private readonly Dictionary<string, ProgressionRuleData> _progressionRules = new Dictionary<string, ProgressionRuleData>();
        private readonly Dictionary<string, ObjectiveData> _objectives = new Dictionary<string, ObjectiveData>();
        private readonly Dictionary<string, EndingData> _endings = new Dictionary<string, EndingData>();

        public CaseDefinitionSO CaseDefinition { get; }

        public CaseDataRepository(CaseDefinitionSO caseDefinition)
        {
            CaseDefinition = caseDefinition ?? throw new ArgumentNullException(nameof(caseDefinition));
            IndexById(caseDefinition.npcs, _npcs);
            IndexById(caseDefinition.facts, _facts);
            IndexById(caseDefinition.evidence, _evidence);
            IndexById(caseDefinition.deals, _deals);
            IndexNPCKnowledge(caseDefinition);
            IndexSerializable(caseDefinition.locations, l => l?.locationId, _locations);
            IndexSerializable(caseDefinition.progression, r => r?.ruleId, _progressionRules);
            IndexSerializable(caseDefinition.objectives, o => o?.objectiveId, _objectives);
            IndexSerializable(caseDefinition.endings, e => e?.endingId, _endings);
        }

        public NPCProfileSO GetNPC(string npcId) => Lookup(_npcs, npcId);
        public CaseFactSO GetFact(string factId) => Lookup(_facts, factId);
        public EvidenceSO GetEvidence(string evidenceId) => Lookup(_evidence, evidenceId);
        public DealSO GetDeal(string dealId) => Lookup(_deals, dealId);
        public LocationData GetLocation(string locationId) => Lookup(_locations, locationId);
        public ProgressionRuleData GetProgressionRule(string ruleId) => Lookup(_progressionRules, ruleId);
        public ObjectiveData GetObjective(string objectiveId) => Lookup(_objectives, objectiveId);
        public EndingData GetEnding(string endingId) => Lookup(_endings, endingId);

        public IReadOnlyList<KnowledgeEntry> GetKnowledgeEntries(string npcId)
        {
            if (string.IsNullOrWhiteSpace(npcId)) return Array.Empty<KnowledgeEntry>();
            return _knowledgeByNpcId.TryGetValue(npcId, out IReadOnlyList<KnowledgeEntry> list)
                ? list
                : Array.Empty<KnowledgeEntry>();
        }

        public IReadOnlyCollection<NPCProfileSO> AllNPCs => _npcs.Values;
        public IReadOnlyCollection<CaseFactSO> AllFacts => _facts.Values;
        public IReadOnlyCollection<EvidenceSO> AllEvidence => _evidence.Values;
        public IReadOnlyCollection<DealSO> AllDeals => _deals.Values;
        public IReadOnlyCollection<LocationData> AllLocations => _locations.Values;
        public IReadOnlyCollection<ProgressionRuleData> AllProgressionRules => _progressionRules.Values;
        public IReadOnlyCollection<ObjectiveData> AllObjectives => _objectives.Values;
        public IReadOnlyCollection<EndingData> AllEndings => _endings.Values;

        public EndingData ResolveBestEnding(RuleContext context)
        {
            if (context == null) return null;

            EndingData best = null;
            foreach (EndingData ending in _endings.Values)
            {
                if (ending == null || !ConditionEvaluator.IsEndingSatisfied(ending, context)) continue;
                if (best == null || ending.priority > best.priority)
                {
                    best = ending;
                }
            }
            return best;
        }

        private void IndexNPCKnowledge(CaseDefinitionSO caseDef)
        {
            if (caseDef.npcs == null) return;
            for (int i = 0; i < caseDef.npcs.Count; i++)
            {
                NPCProfileSO npc = caseDef.npcs[i];
                if (npc == null || string.IsNullOrWhiteSpace(npc.Id) || _knowledgeByNpcId.ContainsKey(npc.Id))
                {
                    continue;
                }

                var scoped = new List<KnowledgeEntry>();
                if (npc.knowledge != null)
                {
                    for (int k = 0; k < npc.knowledge.Count; k++)
                    {
                        KnowledgeEntry entry = npc.knowledge[k];
                        if (entry != null && NPCProfileSO.IsEntryInCase(entry, caseDef.Id))
                        {
                            scoped.Add(entry);
                        }
                    }
                }
                _knowledgeByNpcId.Add(npc.Id, scoped);
            }
        }

        private static void IndexById<T>(List<T> source, Dictionary<string, T> target) where T : GameDataSO
        {
            if (source == null) return;
            for (int i = 0; i < source.Count; i++)
            {
                T item = source[i];
                if (item == null || string.IsNullOrWhiteSpace(item.Id)) continue;
                if (!target.ContainsKey(item.Id))
                {
                    target.Add(item.Id, item);
                }
            }
        }

        private static void IndexSerializable<T>(List<T> source, Func<T, string> idSelector, Dictionary<string, T> target) where T : class
        {
            if (source == null) return;
            for (int i = 0; i < source.Count; i++)
            {
                T item = source[i];
                if (item == null) continue;
                string id = idSelector(item);
                if (!string.IsNullOrWhiteSpace(id) && !target.ContainsKey(id))
                {
                    target.Add(id, item);
                }
            }
        }

        private static T Lookup<T>(Dictionary<string, T> map, string id) where T : class
        {
            if (string.IsNullOrWhiteSpace(id)) return null;
            return map.TryGetValue(id, out T value) ? value : null;
        }
    }
}
