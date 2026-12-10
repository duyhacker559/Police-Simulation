using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;

namespace PoliceInterrogation.UI
{
    /// <summary>
    /// Standard uGUI Canvas presenter for RAGQueryTestHarness.
    /// Lives under Scripts/UI/ and renders all state controls, queries, and RAG inspection outputs on Canvas.
    /// </summary>
    public sealed class RAGTestCanvasView : MonoBehaviour
    {
        [Header("Core Logic")]
        public RAGQueryTestHarness harness;

        [Header("Header Controls")]
        public TMP_Text statusText;
        public TMP_Text noteText;
        public UnityEngine.UI.Toggle liveEmbeddingsToggle;
        public UnityEngine.UI.Button rebuildIndexButton;

        [Header("Runtime State Controls")]
        public TMP_Dropdown npcDropdown;
        public UnityEngine.UI.Slider fearSlider;
        public TMP_Text fearValueText;
        public UnityEngine.UI.Slider trustSlider;
        public TMP_Text trustValueText;
        public TMP_Text saveIdText;
        public UnityEngine.UI.Button saveAButton;
        public UnityEngine.UI.Button saveBButton;
        public TMP_Text currencyText;
        public UnityEngine.UI.Button addCurrencyButton;
        public UnityEngine.UI.Button resetStateButton;
        public UnityEngine.UI.Toggle f007DiscoveredToggle;
        public UnityEngine.UI.Toggle f010DiscoveredToggle;

        [Header("Dynamic Lists")]
        public Transform evidenceListContent;
        public RAGTestEvidenceRowUI evidenceRowTemplate;
        public Transform dealsListContent;
        public RAGTestDealRowUI dealRowTemplate;

        [Header("Memory Input")]
        public TMP_InputField memoryInput;
        public UnityEngine.UI.Button addMemoryButton;

        [Header("Query & Output Panels")]
        public TMP_InputField queryInput;
        public TMP_InputField hintsInput;
        public UnityEngine.UI.Button runQueryButton;
        public UnityEngine.UI.Button presetSafeButton;
        public UnityEngine.UI.Button presetPasswordButton;
        public UnityEngine.UI.Button presetCameraButton;
        public UnityEngine.UI.Button presetTransactionButton;
        public TMP_Text preGateText;
        public TMP_Text postGateText;
        public TMP_Text actorJsonText;

        private readonly Dictionary<string, RAGTestEvidenceRowUI> _evidenceRows = new Dictionary<string, RAGTestEvidenceRowUI>();
        private readonly Dictionary<string, RAGTestDealRowUI> _dealRows = new Dictionary<string, RAGTestDealRowUI>();
        private bool _rowsBuilt;

        private void Awake()
        {
            if (evidenceRowTemplate != null) evidenceRowTemplate.gameObject.SetActive(false);
            if (dealRowTemplate != null) dealRowTemplate.gameObject.SetActive(false);
            WireControls();
        }

        private void OnEnable()
        {
            if (harness == null) return;
            harness.StateChanged += RefreshStateUI;
            harness.StatusChanged += RefreshStatusUI;
            harness.QueryCompleted += RenderQueryResult;
        }

        private void OnDisable()
        {
            if (harness == null) return;
            harness.StateChanged -= RefreshStateUI;
            harness.StatusChanged -= RefreshStatusUI;
            harness.QueryCompleted -= RenderQueryResult;
        }

        private void Start()
        {
            RefreshStatusUI();
            RefreshStateUI();
        }

        private void WireControls()
        {
            if (liveEmbeddingsToggle != null && harness != null)
            {
                liveEmbeddingsToggle.SetIsOnWithoutNotify(harness.useLiveEmbeddings);
                liveEmbeddingsToggle.onValueChanged.AddListener(v => harness.useLiveEmbeddings = v);
            }

            if (rebuildIndexButton != null)
            {
                rebuildIndexButton.onClick.AddListener(async () =>
                {
                    if (harness != null) await harness.RebuildIndexAsync();
                });
            }

            if (npcDropdown != null)
            {
                npcDropdown.onValueChanged.AddListener(idx => harness?.SelectNpc(idx));
            }

            if (fearSlider != null)
            {
                fearSlider.minValue = 0f;
                fearSlider.maxValue = 100f;
                fearSlider.onValueChanged.AddListener(v => harness?.SetFear(v));
            }

            if (trustSlider != null)
            {
                trustSlider.minValue = 0f;
                trustSlider.maxValue = 100f;
                trustSlider.onValueChanged.AddListener(v => harness?.SetTrust(v));
            }

            if (saveAButton != null) saveAButton.onClick.AddListener(() => harness?.SetSaveGameId("SAVE_A"));
            if (saveBButton != null) saveBButton.onClick.AddListener(() => harness?.SetSaveGameId("SAVE_B"));
            if (addCurrencyButton != null) addCurrencyButton.onClick.AddListener(() => harness?.AddCurrency(200));
            if (resetStateButton != null) resetStateButton.onClick.AddListener(() => harness?.ResetCaseState());

            if (f007DiscoveredToggle != null)
                f007DiscoveredToggle.onValueChanged.AddListener(v => harness?.SetFactDiscovered("F007", v));
            if (f010DiscoveredToggle != null)
                f010DiscoveredToggle.onValueChanged.AddListener(v => harness?.SetFactDiscovered("F010", v));

            if (addMemoryButton != null)
            {
                addMemoryButton.onClick.AddListener(async () =>
                {
                    if (harness != null && memoryInput != null)
                    {
                        await harness.AddTestMemoryAsync(memoryInput.text);
                    }
                });
            }

            if (runQueryButton != null)
            {
                runQueryButton.onClick.AddListener(RunCurrentQuery);
            }

            WirePreset(presetSafeButton, "Where does the boss keep documents?", "safe");
            WirePreset(presetPasswordButton, "What is the safe password?", "password");
            WirePreset(presetCameraButton, "What did the warehouse camera record?", "camera");
            WirePreset(presetTransactionButton, "Where is the next transaction location?", "transaction");
        }

        private void WirePreset(UnityEngine.UI.Button btn, string q, string hints)
        {
            if (btn == null) return;
            btn.onClick.AddListener(() =>
            {
                if (queryInput != null) queryInput.text = q;
                if (hintsInput != null) hintsInput.text = hints;
                RunCurrentQuery();
            });
        }

        private async void RunCurrentQuery()
        {
            if (harness == null) return;
            string q = queryInput != null ? queryInput.text : string.Empty;
            string hints = hintsInput != null ? hintsInput.text : string.Empty;
            await harness.RunQueryAsync(q, hints);
        }

        private void RefreshStatusUI()
        {
            if (harness == null) return;

            if (statusText != null) statusText.text = harness.IndexStatus;
            if (noteText != null)
            {
                bool hasNote = !string.IsNullOrEmpty(harness.LastNote);
                noteText.gameObject.SetActive(hasNote);
                if (hasNote) noteText.text = harness.LastNote;
            }

            bool interactable = !harness.IsBusy;
            if (rebuildIndexButton != null) rebuildIndexButton.interactable = interactable;
            if (runQueryButton != null) runQueryButton.interactable = interactable;
        }

        private void RefreshStateUI()
        {
            if (harness == null || harness.CaseDefinition == null || harness.CaseState == null) return;

            if (!_rowsBuilt)
            {
                PopulateNpcDropdown();
                BuildDynamicRows();
                _rowsBuilt = true;
            }

            if (npcDropdown != null) npcDropdown.SetValueWithoutNotify(harness.SelectedNpcIndex);

            NPCState npcState = harness.GetSelectedNPCState();
            if (npcState != null)
            {
                if (fearSlider != null) fearSlider.SetValueWithoutNotify(npcState.Fear);
                if (fearValueText != null) fearValueText.text = $"Fear: {npcState.Fear:F0}";
                if (trustSlider != null) trustSlider.SetValueWithoutNotify(npcState.Trust);
                if (trustValueText != null) trustValueText.text = $"Trust: {npcState.Trust:F0}";
            }

            if (saveIdText != null) saveIdText.text = $"Save: {harness.SaveGameId}";
            if (currencyText != null) currencyText.text = $"Currency: {harness.CaseState.PlayerCurrency}$";

            if (f007DiscoveredToggle != null)
                f007DiscoveredToggle.SetIsOnWithoutNotify(harness.CaseState.PlayerKnowledge.IsFactDiscovered("F007"));
            if (f010DiscoveredToggle != null)
                f010DiscoveredToggle.SetIsOnWithoutNotify(harness.CaseState.PlayerKnowledge.IsFactDiscovered("F010"));

            string currentNpcId = harness.SelectedNPC != null ? harness.SelectedNPC.Id : string.Empty;
            if (harness.CaseDefinition.evidence != null)
            {
                foreach (EvidenceSO ev in harness.CaseDefinition.evidence)
                {
                    if (ev == null || !_evidenceRows.TryGetValue(ev.Id, out RAGTestEvidenceRowUI row)) continue;
                    bool owned = harness.CaseState.HasEvidence(ev.Id);
                    bool presented = harness.CaseState.IsEvidencePresentedTo(ev.Id, currentNpcId);
                    bool analyzed = harness.CaseState.IsEvidenceAnalyzed(ev.Id, "STAGE_IDENTIFIED");
                    bool supportsStage = ev.analysisStages != null && ev.analysisStages.Count > 1;
                    row.Refresh(owned, presented, analyzed, supportsStage);
                }
            }

            if (harness.CaseDefinition.deals != null)
            {
                foreach (DealSO deal in harness.CaseDefinition.deals)
                {
                    if (deal == null || !_dealRows.TryGetValue(deal.Id, out RAGTestDealRowUI row)) continue;
                    if (harness.CaseState.DealStates.TryGetValue(deal.Id, out DealState ds))
                    {
                        row.Refresh(ds.Status);
                    }
                }
            }
        }

        private void PopulateNpcDropdown()
        {
            if (npcDropdown == null) return;
            npcDropdown.ClearOptions();
            var options = new List<string>();
            for (int i = 0; i < harness.NPCs.Count; i++)
            {
                NPCProfileSO npc = harness.NPCs[i];
                options.Add($"{npc.DisplayName} ({npc.Id})");
            }
            npcDropdown.AddOptions(options);
        }

        private void BuildDynamicRows()
        {
            ClearRows(evidenceListContent, evidenceRowTemplate != null ? evidenceRowTemplate.gameObject : null);
            _evidenceRows.Clear();

            if (evidenceListContent != null && evidenceRowTemplate != null && harness.CaseDefinition.evidence != null)
            {
                foreach (EvidenceSO ev in harness.CaseDefinition.evidence)
                {
                    if (ev == null) continue;
                    RAGTestEvidenceRowUI row = Instantiate(evidenceRowTemplate, evidenceListContent);
                    row.gameObject.SetActive(true);
                    bool supportsStage = ev.analysisStages != null && ev.analysisStages.Count > 1;
                    row.Bind(
                        ev.Id,
                        ev.evidenceTitle,
                        supportsStage,
                        (id, val) => harness.SetEvidenceCollected(id, val),
                        id => harness.PresentEvidenceToSelectedNpc(id),
                        id => harness.AnalyzeEvidence(id, "STAGE_IDENTIFIED"));
                    _evidenceRows[ev.Id] = row;
                }
            }

            ClearRows(dealsListContent, dealRowTemplate != null ? dealRowTemplate.gameObject : null);
            _dealRows.Clear();

            if (dealsListContent != null && dealRowTemplate != null && harness.CaseDefinition.deals != null)
            {
                foreach (DealSO deal in harness.CaseDefinition.deals)
                {
                    if (deal == null) continue;
                    RAGTestDealRowUI row = Instantiate(dealRowTemplate, dealsListContent);
                    row.gameObject.SetActive(true);
                    row.Bind(
                        deal,
                        d => harness.AcceptDeal(d),
                        id => harness.FulfillDeal(id));
                    _dealRows[deal.Id] = row;
                }
            }
        }

        private static void ClearRows(Transform parent, GameObject templateToKeep)
        {
            if (parent == null) return;
            for (int i = parent.childCount - 1; i >= 0; i--)
            {
                GameObject child = parent.GetChild(i).gameObject;
                if (child == templateToKeep) continue;
                Destroy(child);
            }
        }

        private void RenderQueryResult(RAGQueryTestSnapshot snapshot)
        {
            if (snapshot == null) return;

            if (preGateText != null)
            {
                var sb = new StringBuilder();
                sb.AppendLine($"Candidates: {snapshot.Candidates.Count}");
                for (int i = 0; i < snapshot.Candidates.Count; i++)
                {
                    RetrievalCandidate c = snapshot.Candidates[i];
                    sb.AppendLine($"#{i + 1} {c.document.documentId} [{c.document.documentType} | {c.document.disclosureLevel}]");
                    sb.AppendLine($"   RRF={c.combinedScore:F4} (Sem={c.semanticScore:F3}, KW={c.keywordScore:F2})");
                    sb.AppendLine($"   {c.document.content}");
                }
                preGateText.text = sb.ToString();
            }

            if (postGateText != null && snapshot.AuthorizedContext != null)
            {
                var sb = new StringBuilder();
                foreach (AllowedClaim claim in snapshot.AuthorizedContext.allowedClaims)
                {
                    sb.AppendLine($"<color=#88FF99>[ALLOWED {claim.disclosureLevel}] {claim.claimId} ({claim.factId})</color>");
                    sb.AppendLine($"   {claim.content}");
                }
                foreach (string cover in snapshot.AuthorizedContext.authorizedCoverStories)
                {
                    sb.AppendLine($"<color=#99DDFF>[COVER STORY]</color> {cover}");
                }
                foreach (string mem in snapshot.AuthorizedContext.authorizedMemorySnippets)
                {
                    sb.AppendLine($"<color=#FFEE88>[MEMORY]</color> {mem}");
                }
                if (snapshot.AuthorizedContext.deniedDocumentIds.Count > 0)
                {
                    sb.AppendLine();
                    sb.AppendLine($"<color=#FF8888>[DENIED ({snapshot.AuthorizedContext.deniedDocumentIds.Count})]</color>");
                    sb.AppendLine(string.Join(", ", snapshot.AuthorizedContext.deniedDocumentIds));
                }
                postGateText.text = sb.ToString();
            }

            if (actorJsonText != null)
            {
                actorJsonText.text = snapshot.ActorContextJson;
            }
        }
    }
}
