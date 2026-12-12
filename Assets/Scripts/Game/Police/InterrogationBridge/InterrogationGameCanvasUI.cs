using System.Collections.Generic;
using System.Text;
using Fusion;
using TMPro;
using UnityEngine;

/// <summary>
/// Unified in-game interrogation UI inside InterrogationSystem.prefab.
/// Completely replaces PlayerUI's legacy Interrogation_UI panel without modifying PlayerUI.prefab.
/// Supports both AI Case NPCs (Fear/Trust/Evidence/Deals) and standard street NPCs.
/// </summary>
public sealed class InterrogationGameCanvasUI : MonoBehaviour
{
    [Header("Root Panel")]
    public GameObject panelRoot;

    [Header("Header")]
    public TMP_Text titleText;
    public TMP_Text modeBadgeText;
    public TMP_Text statsText;
    public UnityEngine.UI.Button closeButton;

    [Header("AI Controls (Hidden for Street NPCs)")]
    public GameObject aiControlsBar;
    public TMP_Dropdown evidenceDropdown;
    public TMP_InputField priceInput;
    public TMP_Text dealStatusText;

    [Header("Transcript")]
    public UnityEngine.UI.ScrollRect transcriptScrollRect;
    public TMP_Text transcriptText;

    [Header("Quick Action Buttons")]
    public UnityEngine.UI.Button askCrimeButton;
    public UnityEngine.UI.Button confrontButton;
    public UnityEngine.UI.Button surrenderButton;
    public UnityEngine.UI.Button endButton;

    [Header("Chat Input")]
    public TMP_InputField chatInput;
    public UnityEngine.UI.Button sendButton;
    public TMP_Text statusText;

    [Header("Quick Test Spawner")]
    public UnityEngine.UI.Button quickSpawnNpcsButton;

    [Header("Money Deal Popup")]
    public GameObject dealPopupRoot;
    public TMP_Text dealPopupTitleText;
    public TMP_Text dealPopupDescText;
    public UnityEngine.UI.Button dealAcceptButton;
    public TMP_Text dealAcceptButtonText;
    public UnityEngine.UI.Button dealDeclineButton;

    private readonly StringBuilder _log = new StringBuilder();
    private readonly List<string> _evidenceIds = new List<string>();
    private bool _isAiMode;
    private bool _waitingReply;
    private int _lastCurrency;
    private string _pendingDealId;
    private string _pendingDealTitle;
    private int _pendingDealPrice;

    private void Awake()
    {
        // Only take over from PlayerUI's native Interrogation_UI when talking to an AI NPC.
        InteractionHUD.UseExternalUI = false;
        if (panelRoot != null) panelRoot.SetActive(false);
        if (dealPopupRoot != null) dealPopupRoot.SetActive(false);
        WireControls();
    }

    private void OnEnable()
    {
        InteractionHUD.InterrogationOpened += OnInterrogationOpened;
        InteractionHUD.InterrogationMessageReceived += OnMessageReceived;
        InteractionHUD.InterrogationClosed += OnInterrogationClosed;
        Player.AiInterrogationSynced += OnAiStateSynced;
        Player.AiMoneyDealOffered += OnMoneyDealOffered;
    }

    private void OnDisable()
    {
        InteractionHUD.InterrogationOpened -= OnInterrogationOpened;
        InteractionHUD.InterrogationMessageReceived -= OnMessageReceived;
        InteractionHUD.InterrogationClosed -= OnInterrogationClosed;
        Player.AiInterrogationSynced -= OnAiStateSynced;
        Player.AiMoneyDealOffered -= OnMoneyDealOffered;
    }

    private void OnDestroy()
    {
        InteractionHUD.UseExternalUI = false;
        SetChatLock(false);
    }

    private void Update()
    {
        if (quickSpawnNpcsButton != null)
        {
            bool shouldShowSpawn = InterrogationGameBridge.Instance != null &&
                                   InterrogationGameBridge.Instance.showQuickSpawnButton &&
                                   !InteractionHUD.InterrogationOpen;
            if (quickSpawnNpcsButton.gameObject.activeSelf != shouldShowSpawn)
            {
                quickSpawnNpcsButton.gameObject.SetActive(shouldShowSpawn);
            }
        }

        if (panelRoot != null && panelRoot.activeSelf && Input.GetKeyDown(KeyCode.Escape))
        {
            InteractionHUD.Close();
        }
    }

    private void WireControls()
    {
        if (closeButton != null) closeButton.onClick.AddListener(InteractionHUD.Close);
        if (endButton != null) endButton.onClick.AddListener(InteractionHUD.Close);

        if (askCrimeButton != null) askCrimeButton.onClick.AddListener(() => InteractionHUD.Choose(0));
        if (confrontButton != null) confrontButton.onClick.AddListener(() => InteractionHUD.Choose(1));
        if (surrenderButton != null) surrenderButton.onClick.AddListener(() => InteractionHUD.Choose(2));

        if (sendButton != null) sendButton.onClick.AddListener(SubmitChat);
        if (quickSpawnNpcsButton != null)
        {
            quickSpawnNpcsButton.onClick.AddListener(() => InterrogationGameBridge.Instance?.SpawnAllTestObjects());
        }

        if (chatInput != null)
        {
            chatInput.onSelect.AddListener(_ => SetChatLock(true));
            chatInput.onDeselect.AddListener(_ => SetChatLock(false));
            chatInput.onSubmit.AddListener(_ => SubmitChat());
        }

        if (priceInput != null)
        {
            priceInput.onSelect.AddListener(_ => SetChatLock(true));
            priceInput.onDeselect.AddListener(_ => SetChatLock(false));
        }

        if (dealAcceptButton != null) dealAcceptButton.onClick.AddListener(AcceptPendingMoneyDeal);
        if (dealDeclineButton != null) dealDeclineButton.onClick.AddListener(HideDealPopup);
    }

    private void OnInterrogationOpened(NetworkId npcId, string npcName)
    {
        _log.Clear();
        _waitingReply = false;
        _isAiMode = false;
        HideDealPopup();

        if (titleText != null) titleText.text = $"Interrogation - {npcName}";
        if (modeBadgeText != null) modeBadgeText.text = "[Street NPC]";
        if (statsText != null) statsText.text = string.Empty;
        if (dealStatusText != null) dealStatusText.text = string.Empty;
        if (statusText != null) statusText.text = "Ready";

        ApplyModeVisibility(false);
        AppendLine($"<i>Started questioning {npcName}.</i>");

        // Wait for Rpc_SyncAiInterrogation(isAiMode: true) before overriding PlayerUI's native panel.
        InteractionHUD.UseExternalUI = false;
        if (panelRoot != null) panelRoot.SetActive(false);
        UpdateInteractability();
    }

    private void OnAiStateSynced(
        string profileId,
        float fear,
        float trust,
        int currency,
        string strategy,
        string emotion,
        string collectedEvidenceCsv,
        string dealSummary,
        bool isAiMode)
    {
        _isAiMode = isAiMode;
        _waitingReply = false;
        _lastCurrency = currency;

        InteractionHUD.UseExternalUI = isAiMode;
        ApplyModeVisibility(isAiMode);

        if (isAiMode)
        {
            if (panelRoot != null && InteractionHUD.InterrogationOpen) panelRoot.SetActive(true);
            if (modeBadgeText != null) modeBadgeText.text = $"[AI: {profileId}]";
            if (statsText != null) statsText.text = $"Cash: ${currency}  |  {strategy}";
            if (dealStatusText != null) dealStatusText.text = dealSummary ?? string.Empty;
            if (statusText != null) statusText.text = "Ready";

            RefreshEvidenceDropdown(collectedEvidenceCsv);
        }
        else
        {
            HideDealPopup();
            SetChatLock(false);
            if (panelRoot != null) panelRoot.SetActive(false);
        }

        UpdateInteractability();
    }

    private void OnMessageReceived(string text, bool end)
    {
        _waitingReply = false;
        UpdateInteractability();

        if (!string.IsNullOrWhiteSpace(text))
        {
            AppendLine($"<color=#FFE082>{text}</color>");
        }

        if (statusText != null) statusText.text = end ? "Closed" : "Ready";
    }

    private void OnInterrogationClosed()
    {
        _waitingReply = false;
        _isAiMode = false;
        InteractionHUD.UseExternalUI = false;
        HideDealPopup();
        SetChatLock(false);
        if (chatInput != null) chatInput.SetTextWithoutNotify(string.Empty);
        if (panelRoot != null) panelRoot.SetActive(false);
    }

    private void OnMoneyDealOffered(string dealId, string dealTitle, string offerDescription, int price)
    {
        if (string.IsNullOrWhiteSpace(dealId) || dealPopupRoot == null) return;

        _pendingDealId = dealId;
        _pendingDealTitle = dealTitle;
        _pendingDealPrice = price;

        bool canAfford = _lastCurrency >= price;
        if (dealPopupTitleText != null)
        {
            dealPopupTitleText.text = $"Đề nghị thỏa thuận: {dealTitle}";
        }
        if (dealPopupDescText != null)
        {
            dealPopupDescText.text = $"{offerDescription}\n\nChi phí: <b>${price}</b>  (Tiền hiện có: <b>${_lastCurrency}</b>)";
        }
        if (dealAcceptButton != null)
        {
            dealAcceptButton.interactable = canAfford && !_waitingReply;
        }
        if (dealAcceptButtonText != null)
        {
            dealAcceptButtonText.text = canAfford ? $"Chấp nhận (-${price})" : $"Thiếu tiền (${price})";
        }

        dealPopupRoot.SetActive(true);
    }

    private void AcceptPendingMoneyDeal()
    {
        if (_waitingReply || string.IsNullOrWhiteSpace(_pendingDealId)) return;

        string dealId = _pendingDealId;
        string title = _pendingDealTitle;
        int price = _pendingDealPrice;
        HideDealPopup();

        if (InteractionHUD.AcceptAiDeal(dealId))
        {
            AppendLine($"<color=#88FF99><b>[Deal]</b> Chấp nhận '{title}' (-${price})</color>");
            _waitingReply = true;
            if (statusText != null) statusText.text = "Processing deal...";
            UpdateInteractability();
        }
    }

    private void HideDealPopup()
    {
        _pendingDealId = null;
        if (dealPopupRoot != null) dealPopupRoot.SetActive(false);
    }

    private void SubmitChat()
    {
        if (chatInput == null || _waitingReply) return;
        string msg = chatInput.text?.Trim();
        if (string.IsNullOrWhiteSpace(msg)) return;

        if (_isAiMode)
        {
            string selectedEv = string.Empty;
            if (evidenceDropdown != null && evidenceDropdown.value >= 0 && evidenceDropdown.value < _evidenceIds.Count)
            {
                selectedEv = _evidenceIds[evidenceDropdown.value];
            }

            int proposedPrice = -1;
            if (priceInput != null && int.TryParse(priceInput.text?.Trim(), out int p) && p >= 0)
            {
                proposedPrice = p;
            }

            if (InteractionHUD.SendAiTurn(msg, selectedEv, proposedPrice))
            {
                string evSuffix = !string.IsNullOrEmpty(selectedEv) ? $" <i>[Presenting {selectedEv}]</i>" : string.Empty;
                AppendLine($"<color=#7CC6FF><b>[You]</b></color>{evSuffix} {msg}");
                _waitingReply = true;
                if (statusText != null) statusText.text = "Waiting for AI response...";
                UpdateInteractability();
                chatInput.SetTextWithoutNotify(string.Empty);
                chatInput.ActivateInputField();
            }
        }
        else
        {
            if (InteractionHUD.SendChat(msg))
            {
                AppendLine($"<color=#7CC6FF><b>[You]</b></color> {msg}");
                chatInput.SetTextWithoutNotify(string.Empty);
                chatInput.ActivateInputField();
            }
        }
    }

    private void ApplyModeVisibility(bool aiMode)
    {
        if (aiControlsBar != null) aiControlsBar.SetActive(aiMode);
        if (askCrimeButton != null) askCrimeButton.gameObject.SetActive(!aiMode);
        if (confrontButton != null) confrontButton.gameObject.SetActive(!aiMode);
    }

    private void RefreshEvidenceDropdown(string collectedCsv)
    {
        if (evidenceDropdown == null) return;

        string prevSelection = evidenceDropdown.value >= 0 && evidenceDropdown.value < _evidenceIds.Count
            ? _evidenceIds[evidenceDropdown.value]
            : string.Empty;

        _evidenceIds.Clear();
        var options = new List<TMP_Dropdown.OptionData>
        {
            new TMP_Dropdown.OptionData("-- No Evidence --")
        };
        _evidenceIds.Add(string.Empty);

        if (!string.IsNullOrWhiteSpace(collectedCsv))
        {
            string[] parts = collectedCsv.Split(',');
            for (int i = 0; i < parts.Length; i++)
            {
                string id = parts[i]?.Trim();
                if (string.IsNullOrWhiteSpace(id)) continue;
                _evidenceIds.Add(id);
                options.Add(new TMP_Dropdown.OptionData($"Present: {id}"));
            }
        }

        evidenceDropdown.options = options;
        int idx = Mathf.Max(0, _evidenceIds.IndexOf(prevSelection));
        evidenceDropdown.value = idx;
        evidenceDropdown.RefreshShownValue();
    }

    private void AppendLine(string line)
    {
        _log.AppendLine(line);
        if (transcriptText != null) transcriptText.text = _log.ToString();
        if (transcriptScrollRect != null)
        {
            Canvas.ForceUpdateCanvases();
            transcriptScrollRect.verticalNormalizedPosition = 0f;
        }
    }

    private void UpdateInteractability()
    {
        if (sendButton != null) sendButton.interactable = !_waitingReply;
    }

    private static void SetChatLock(bool locked)
    {
        if (PlayerUI.Instance != null)
        {
            PlayerUI.Instance.ToggleIsChatting(locked);
        }
        else
        {
            PlayerUI.isChatting = locked;
        }
    }
}
