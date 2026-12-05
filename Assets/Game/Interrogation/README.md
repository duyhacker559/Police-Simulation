# NPC Interrogation ScriptableObject Data System (Simplified 6-SO Architecture)

Reusable, designer-friendly ScriptableObject data architecture for detective interrogation scenarios, deterministic rule evaluation, offline RAG document generation, and future LM Studio (Qwen 7B Instruct + BGE-M3) integration.

## Primary ScriptableObjects (6 Types Only)

| ScriptableObject | Responsibility |
|---|---|
| `CaseDefinitionSO` | Investigation root: NPCs, facts, evidence, deals, locations, progression, objectives, endings |
| `NPCProfileSO` | Identity, persona, static personality (`Toughness`, `Greed`), initial psychology (`Fear`, `Trust`), case-scoped `KnowledgeEntry` list, deals, vulnerabilities, `BehaviorSettings` |
| `CaseFactSO` | Atomic case truth, keywords, importance, `StructuredFactValue` |
| `EvidenceSO` | Collectible evidence, `sourceLocationId`, keywords, `EvidenceAnalysisStage`s, `EvidenceLeverage` |
| `DealSO` | Negotiation setup, pricing, `ConditionSet` trigger/acceptance/fulfillment, rewards, broken-promise consequences |
| `AISettingsSO` | Consolidated LLM, BGE-M3 embedding, RAG settings, `PsychologyRuleData` table, default `BehaviorSettings`, and Prompt `TextAsset` references |

## Folder Structure

```text
Assets/Game/Interrogation/
├── Scripts/
│   ├── Data/
│   │   ├── Base/                    # GameDataSO
│   │   ├── Enums/                   # NPCTrait, ConditionType, DisclosureLevel, etc.
│   │   ├── ScriptableObjects/       # 6 primary SO types
│   │   ├── Serializable/            # PersonalityStats, PsychologyStats, KnowledgeEntry, ConditionSet, etc.
│   │   ├── Runtime/                 # NPCState, CaseState, DealState, EvidenceState, MemoryRecord, TestimonyRecord, RuleContext
│   │   └── Repository/              # CaseDataRepository & ICaseDataRepository
│   ├── Investigation/               # ConditionEvaluator
│   ├── RAG/                         # RAGDocument, RAGDocumentBuilder, RAGContracts
│   └── LLM/                         # LLMContracts (IntentRequest/Result, DirectorDecision, ActorContext/Response)
├── Prompts/                         # Prompt_*.txt TextAssets
├── GameData/
│   ├── AISettings.asset
│   └── Cases/CASE_001/
│       ├── Case001.asset
│       ├── NPCs/
│       ├── Facts/
│       ├── Evidence/
│       └── Deals/
├── Editor/
│   ├── Inspectors/                  # GameDataSOInspector, ConditionDataDrawer
│   ├── Validation/                  # CaseDataValidator, StableIdUtility
│   ├── Generators/                  # Case001AssetGenerator
│   └── Windows/                     # InterrogationCaseEditorWindow
└── Tests/
    └── EditMode/                    # InterrogationDataSystemTests
```

## Editor Tools

- **Validate Case**: `Tools/Interrogation/Validate Case`
- **Create Case 001 Assets**: `Tools/Interrogation/Create Case 001 Assets` (idempotent; preserves manual Inspector edits)
- **Preview RAG Documents**: `Tools/Interrogation/Preview RAG Documents` (works offline without LM Studio)
- **Case Designer**: `Tools/Interrogation/Case Designer` (Overview, NPC Knowledge Matrix, RAG Preview, Validation)
- **Stable ID Utilities**: `Tools/Interrogation/IDs/...`

## Authoring a New Case (e.g., CASE_002)

1. Create `Assets/Game/Interrogation/GameData/Cases/CASE_002/` with subfolders `NPCs/`, `Facts/`, `Evidence/`, `Deals/`.
2. Create `CaseDefinitionSO` (`Create > Interrogation > Case Definition`) and assign a unique stable ID (`CASE_002`).
3. Author atomic `CaseFactSO` assets (`Create > Interrogation > Case Fact`) with keywords and `structuredValue` where exact codes/passwords/locations apply.
4. Author `NPCProfileSO` assets (`Create > Interrogation > NPC Profile`), configuring `traits` (`NPCTrait` enum), `personality` (`Toughness`, `Greed`), `initialPsychology` (`Fear`, `Trust`), and `knowledge` entries (`ConditionSet` per `DisclosureEntry` + optional `coverStory`). If an NPC spans multiple cases, set `KnowledgeEntry.caseId`.
5. Author `EvidenceSO` and `DealSO` assets, then link everything into `CaseDefinitionSO` along with serializable `locations`, `progression`, `objectives`, and `endings`.
6. Run `Tools/Interrogation/Validate Case` and `Tools/Interrogation/Preview RAG Documents` to verify zero errors before playtesting.
