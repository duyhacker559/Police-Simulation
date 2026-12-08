using System;
using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;

namespace Game.Interrogation.UI
{
    /// <summary>
    /// Standard uGUI Canvas view for interactive LLM interrogation chat testing.
    /// Placed under Scripts/UI/ (no OnGUI).
    /// </summary>
    public sealed class InterrogationChatCanvasView : MonoBehaviour
    {
        [Header("Logic Harness")]
        public InterrogationChatTestHarness harness;

        [Header("Header")]
        public TMP_Text statusText;
        public TMP_Text noteText;
        public UnityEngine.UI.Toggle liveLlmToggle;
        public UnityEngine.UI.Button saveButton;
        public UnityEngine.UI.Button loadButton;
        public UnityEngine.UI.Button resetButton;

        [Header("Left State Column")]
        public TMP_Dropdown npcDropdown;
        public TMP_Text npcStatsText;
        public TMP_Text currencyAndSaveText;
        public UnityEngine.UI.Button addCurrencyButton;
        public UnityEngine.UI.Button slotAButton;
        public UnityEngine.UI.Button slotBButton;
        public TMP_Dropdown evidenceDropdown;
        public UnityEngine.UI.Toggle collectEvidenceToggle;
        public TMP_InputField proposedPriceInput;

        [Header("Center Chat Column")]
        public TMP_Text transcriptText;
        public UnityEngine.UI.ScrollRect transcriptScrollRect;
        public TMP_InputField messageInput;
        public UnityEngine.UI.Button sendButton;
        public UnityEngine.UI.Button presetAskButton;
        public UnityEngine.UI.Button presetPressureButton;
        public UnityEngine.UI.Button presetDealButton;

        [Header("Right Inspector Column")]
        public TMP_Text inspectorText;

        [Header("Money Deal Popup")]
        public GameObject dealPopupRoot;
        public TMP_Text dealPopupTitleText;
        public TMP_Text dealPopupDescText;
        public UnityEngine.UI.Button dealAcceptButton;
        public TMP_Text dealAcceptButtonText;
        public UnityEngine.UI.Button dealDeclineButton;

        private readonly StringBuilder _chatLog = new StringBuilder();
        private readonly List<string> _evidenceIds = new List<string>();
        private bool _updatingUi;
        private string _pendingDealId;
        private string _pendingDealTitle;
        private int _pendingDealPrice;

        private void Awake()
        {
            if (dealPopupRoot != null) dealPopupRoot.SetActive(false);
            WireControls();
        }

        private void OnEnable()
        {
            if (harness == null) return;
            harness.StateChanged += RefreshStateUI;
            harness.StatusChanged += RefreshStatusUI;
            harness.TurnCompleted += OnTurnCompleted;
            harness.TurnFailed += OnTurnFailed;
        }

        private void OnDisable()
        {
            if (harness == null) return;
            harness.StateChanged -= RefreshStateUI;
            harness.StatusChanged -= RefreshStatusUI;
            harness.TurnCompleted -= OnTurnCompleted;
            harness.TurnFailed -= OnTurnFailed;
        }

        private void Start()
        {
            RefreshStatusUI();
            RefreshStateUI();
        }

        private void WireControls()
        {
            if (liveLlmToggle != null)
            {
                liveLlmToggle.onValueChanged.AddListener(val =>
                {
                    if (_updatingUi || harness == null) return;
                    harness.SetUseLiveLlm(val);
                });
            }

            if (saveButton != null) saveButton.onClick.AddListener(() => harness?.SaveCurrentSlot());
            if (loadButton != null) loadButton.onClick.AddListener(() => harness?.LoadCurrentSlot());
            if (resetButton != null)
            {
                resetButton.onClick.AddListener(() =>
                {
                    _chatLog.Clear();
                    if (transcriptText != null) transcriptText.text = string.Empty;
                    harness?.ResetCaseState();
                });
            }

            if (npcDropdown != null) npcDropdown.onValueChanged.AddListener(i => { if (!_updatingUi) harness?.SelectNpc(i); });
            if (addCurrencyButton != null) addCurrencyButton.onClick.AddListener(() => harness?.AddCurrency(500000));
            if (slotAButton != null) slotAButton.onClick.AddListener(() => harness?.SwitchSaveSlot("SAVE_A"));
            if (slotBButton != null) slotBButton.onClick.AddListener(() => harness?.SwitchSaveSlot("SAVE_B"));

            if (evidenceDropdown != null)
            {
                evidenceDropdown.onValueChanged.AddListener(i =>
                {
                    if (_updatingUi || harness == null) return;
                    string evId = i >= 0 && i < _evidenceIds.Count ? _evidenceIds[i] : string.Empty;
                    harness.SelectEvidenceForTurn(evId);
                });
            }

            if (collectEvidenceToggle != null)
            {
                collectEvidenceToggle.onValueChanged.AddListener(val =>
                {
                    if (_updatingUi || harness == null) return;
                    if (!string.IsNullOrWhiteSpace(harness.SelectedEvidenceId))
                    {
                        harness.CollectEvidence(harness.SelectedEvidenceId, val);
                    }
                });
            }

            if (sendButton != null) sendButton.onClick.AddListener(SubmitCurrentMessage);
            if (messageInput != null)
            {
                messageInput.onSubmit.AddListener(_ => SubmitCurrentMessage());
            }

            if (presetAskButton != null)
            {
                presetAskButton.onClick.AddListener(() => SetPrompt("What time did you see the truck leave that night?"));
            }
            if (presetPressureButton != null)
            {
                presetPressureButton.onClick.AddListener(() => SetPrompt("Stop denying it, we already have warehouse CCTV footage from 11:15 PM!"));
            }
            if (presetDealButton != null)
            {
                presetDealButton.onClick.AddListener(() =>
                {
                    SetPrompt("I'll pay you 200 if you tell me who supplies the drugs.");
                    if (proposedPriceInput != null) proposedPriceInput.text = "200";
                });
            }

            if (dealAcceptButton != null) dealAcceptButton.onClick.AddListener(AcceptPendingDeal);
            if (dealDeclineButton != null) dealDeclineButton.onClick.AddListener(HideDealPopup);
        }

        private void SetPrompt(string text)
        {
            if (messageInput != null)
            {
                messageInput.text = text;
            }
        }

        private async void SubmitCurrentMessage()
        {
            if (harness == null || messageInput == null || harness.IsBusy) return;
            string msg = messageInput.text;
            if (string.IsNullOrWhiteSpace(msg)) return;

            int? proposedPrice = null;
            if (proposedPriceInput != null && int.TryParse(proposedPriceInput.text?.Trim(), out int parsedPrice) && parsedPrice >= 0)
            {
                proposedPrice = parsedPrice;
            }

            _chatLog.AppendLine($"<color=#7CC6FF><b>[Detective]</b></color> {msg}");
            UpdateTranscriptUI();
            messageInput.text = string.Empty;

            await harness.SendPlayerMessageAsync(msg, proposedPrice);
        }

        private void OnTurnCompleted(InterrogationTurnResult result)
        {
            if (result == null) return;

            string npcName = harness?.SelectedNPC?.DisplayName ?? result.NPCId;
            string fallbackTag = result.Response.usedFallback ? " <color=#FF9966>[FALLBACK]</color>" : string.Empty;
            _chatLog.AppendLine(
                $"<color=#FFE082><b>[{npcName}]</b></color> ({result.Decision.selectedStrategy} | {result.Decision.derivedEmotion}){fallbackTag}: {result.Response.npcReply}\n" +
                $"<size=13><color=#9AA6B2>   dFear: {result.AppliedFearDelta:+0.#;-0.#;0} | dTrust: {result.AppliedTrustDelta:+0.#;-0.#;0} | Intent: {result.Intent.intent}</color></size>\n");
            UpdateTranscriptUI();
            RenderInspector(result);
            CheckPendingMoneyDealPopup(result);
        }

        private void CheckPendingMoneyDealPopup(InterrogationTurnResult result)
        {
            if (dealPopupRoot == null || result?.NegotiationResult?.Deal == null || result.NegotiationResult.Directive == null)
                return;

            DealSO deal = result.NegotiationResult.Deal;
            ActorDealDirective dir = result.NegotiationResult.Directive;
            bool isMoneyPending = deal.benefitType == DealBenefitType.Money &&
                                  (dir.currentStatus == DealStatus.Proposed || dir.currentStatus == DealStatus.Negotiating) &&
                                  (dir.directiveType == "propose_offer" || dir.directiveType == "counter_offer");

            if (!isMoneyPending) return;

            int price = dir.counterOfferPrice ?? (dir.proposedPrice > 0 ? dir.proposedPrice : deal.initialPrice);
            int cash = harness?.CaseState != null ? harness.CaseState.PlayerCurrency : 0;
            bool canAfford = cash >= price;

            _pendingDealId = deal.Id;
            _pendingDealTitle = deal.DisplayName;
            _pendingDealPrice = price;

            if (dealPopupTitleText != null) dealPopupTitleText.text = $"Đề nghị thỏa thuận: {deal.DisplayName}";
            if (dealPopupDescText != null) dealPopupDescText.text = $"{deal.offerDescription}\n\nChi phí: <b>${price}</b>  (Tiền hiện có: <b>${cash}</b>)";
            if (dealAcceptButton != null) dealAcceptButton.interactable = canAfford && (harness == null || !harness.IsBusy);
            if (dealAcceptButtonText != null) dealAcceptButtonText.text = canAfford ? $"Chấp nhận (-${price})" : $"Thiếu tiền (${price})";
            dealPopupRoot.SetActive(true);
        }

        private async void AcceptPendingDeal()
        {
            if (harness == null || harness.IsBusy || string.IsNullOrWhiteSpace(_pendingDealId)) return;

            string dealId = _pendingDealId;
            string title = _pendingDealTitle;
            int price = _pendingDealPrice;
            HideDealPopup();

            _chatLog.AppendLine($"<color=#88FF99><b>[Deal]</b> Chấp nhận '{title}' (-${price})</color>");
            UpdateTranscriptUI();
            await harness.AcceptPendingMoneyDealAsync(dealId);
        }

        private void HideDealPopup()
        {
            _pendingDealId = null;
            if (dealPopupRoot != null) dealPopupRoot.SetActive(false);
        }

        private void OnTurnFailed(string error)
        {
            _chatLog.AppendLine($"<color=#FF6B6B><b>[LLM Error - State Rolled Back]</b></color> {error}\n");
            UpdateTranscriptUI();
        }

        private void UpdateTranscriptUI()
        {
            if (transcriptText != null)
            {
                transcriptText.text = _chatLog.ToString();
            }
            if (transcriptScrollRect != null)
            {
                Canvas.ForceUpdateCanvases();
                transcriptScrollRect.verticalNormalizedPosition = 0f;
            }
        }

        private void RefreshStatusUI()
        {
            if (harness == null) return;
            if (statusText != null) statusText.text = harness.StatusText;
            if (noteText != null) noteText.text = harness.LastNote;

            bool busy = harness.IsBusy;
            if (sendButton != null) sendButton.interactable = !busy;
            if (liveLlmToggle != null)
            {
                _updatingUi = true;
                liveLlmToggle.isOn = harness.useLiveLlm;
                _updatingUi = false;
            }
        }

        private void RefreshStateUI()
        {
            if (harness == null || harness.CaseState == null) return;

            _updatingUi = true;
            try
            {
                if (npcDropdown != null)
                {
                    var options = new List<TMP_Dropdown.OptionData>();
                    for (int i = 0; i < harness.NPCs.Count; i++)
                    {
                        NPCProfileSO n = harness.NPCs[i];
                        bool unlocked = harness.CaseState.UnlockedNPCs.Contains(n.Id);
                        string label = unlocked ? $"{n.DisplayName} ({n.Id})" : $"[LOCKED] {n.DisplayName} ({n.Id})";
                        options.Add(new TMP_Dropdown.OptionData(label));
                    }
                    npcDropdown.options = options;
                    npcDropdown.value = Mathf.Clamp(harness.SelectedNpcIndex, 0, Mathf.Max(0, options.Count - 1));
                    npcDropdown.RefreshShownValue();
                }

                if (evidenceDropdown != null && harness.CaseDefinition != null)
                {
                    _evidenceIds.Clear();
                    var evOptions = new List<TMP_Dropdown.OptionData> { new TMP_Dropdown.OptionData("-- Do Not Present --") };
                    _evidenceIds.Add(string.Empty);

                    if (harness.CaseDefinition.evidence != null)
                    {
                        for (int i = 0; i < harness.CaseDefinition.evidence.Count; i++)
                        {
                            EvidenceSO ev = harness.CaseDefinition.evidence[i];
                            if (ev == null) continue;
                            _evidenceIds.Add(ev.Id);
                            bool has = harness.CaseState.HasEvidence(ev.Id);
                            evOptions.Add(new TMP_Dropdown.OptionData($"{ev.DisplayName} ({ev.Id}) {(has ? "[Collected]" : "[Not Collected]")}"));
                        }
                    }

                    evidenceDropdown.options = evOptions;
                    int idx = Mathf.Max(0, _evidenceIds.IndexOf(harness.SelectedEvidenceId));
                    evidenceDropdown.value = idx;
                    evidenceDropdown.RefreshShownValue();

                    if (collectEvidenceToggle != null)
                    {
                        collectEvidenceToggle.interactable = !string.IsNullOrWhiteSpace(harness.SelectedEvidenceId);
                        collectEvidenceToggle.isOn = !string.IsNullOrWhiteSpace(harness.SelectedEvidenceId) &&
                                                     harness.CaseState.HasEvidence(harness.SelectedEvidenceId);
                    }
                }

                NPCProfileSO npc = harness.SelectedNPC;
                if (npcStatsText != null && npc != null)
                {
                    NPCState ns = harness.CaseState.GetOrCreateNPCState(npc);
                    npcStatsText.text =
                        $"<b>{npc.DisplayName}</b>\n" +
                        $"Fear: {ns.Fear:0.#}/100  |  Trust: {ns.Trust:0.#}/100\n" +
                        $"Last Strategy: {ns.PreviousDialogueStrategy} | Turns: {ns.InteractionCount}";
                }

                if (currencyAndSaveText != null)
                {
                    currencyAndSaveText.text =
                        $"Save: <b>{harness.SaveGameId}</b> | Currency: <b>{harness.CaseState.PlayerCurrency:N0}</b>\n" +
                        $"Unlocked NPCs: {string.Join(", ", harness.CaseState.UnlockedNPCs)}\n" +
                        $"Facts Found: {harness.CaseState.PlayerKnowledge.DiscoveredFacts.Count}";
                }
            }
            finally
            {
                _updatingUi = false;
            }
        }

        private void RenderInspector(InterrogationTurnResult result)
        {
            if (inspectorText == null || result == null) return;

            var sb = new StringBuilder(512);
            sb.AppendLine($"<b>TURN #{result.TurnId}</b> | Intent: <b>{result.Intent.intent}</b>");
            if (result.Intent.matchedKeywords != null && result.Intent.matchedKeywords.Length > 0)
            {
                sb.AppendLine($"Keywords: {string.Join(", ", result.Intent.matchedKeywords)}");
            }

            sb.AppendLine($"Strategy: <b>{result.Decision.selectedStrategy}</b> | Emotion: {result.Decision.derivedEmotion}");
            if (result.NegotiationResult?.Directive != null)
            {
                ActorDealDirective d = result.NegotiationResult.Directive;
                sb.AppendLine($"Deal: {d.dealId} -> {d.currentStatus} ({d.directiveType})");
            }

            sb.AppendLine();
            sb.AppendLine($"<b>Allowed Claims ({result.AuthorizedContext.allowedClaims.Count}):</b>");
            for (int i = 0; i < result.AuthorizedContext.allowedClaims.Count; i++)
            {
                AllowedClaim c = result.AuthorizedContext.allowedClaims[i];
                sb.AppendLine($"- [{c.factId}:{c.disclosureLevel}] {c.content}");
            }

            if (result.Decision?.authorizedCoverStory != null && !string.IsNullOrWhiteSpace(result.Decision.authorizedCoverStory))
            {
                sb.AppendLine($"- [CoverStory] {result.Decision.authorizedCoverStory}");
            }

            if (harness?.CaseState != null)
            {
                sb.AppendLine();
                sb.AppendLine("<b>Player Knowledge:</b>");
                foreach (KeyValuePair<string, DisclosureLevel> kvp in harness.CaseState.PlayerKnowledge.DiscoveredFacts)
                {
                    sb.AppendLine($"- {kvp.Key}: {kvp.Value}");
                }
            }

            inspectorText.text = sb.ToString();
        }
    }
}
