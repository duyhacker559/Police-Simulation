using System.Collections.Generic;
using System.Text;
using Fusion;
using TMPro;
using UnityEngine;

/// <summary>
/// Unified in-game interrogation UI inside InterrogationSystem.prefab.
/// Styled to match the project's retro-arcade police UI (PlayerUI.prefab / Menu.unity).
/// Only overrides PlayerUI's legacy Interrogation_UI when talking to an AI Case NPC.
/// </summary>
public sealed class InterrogationGameCanvasUI : MonoBehaviour
{
    private static readonly Color StatusReadyColor = new Color(0.41f, 0.96f, 0.26f, 1f);    // #69F542
    private static readonly Color StatusBusyColor = new Color(0.99f, 0.88f, 0.00f, 1f);     // #FCE100
    private static readonly Color StatusClosedColor = new Color(0.62f, 0.72f, 0.86f, 1f);   // #9EB8DB
    private static readonly Color BorderActiveColor = new Color(0.00f, 0.65f, 1.00f, 1f);   // #00A5FE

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
    public UnityEngine.UI.Image statusBadgeBorder;

    [Header("Quick Test Spawner")]
    public UnityEngine.UI.Button quickSpawnNpcsButton;

    [Header("Money Deal Popup")]
    public GameObject dealPopupRoot;
    public TMP_Text dealPopupTitleText;
    public TMP_Text dealPopupDescText;
    public UnityEngine.UI.Button dealAcceptButton;
    public TMP_Text dealAcceptButtonText;
    public UnityEngine.UI.Button dealDeclineButton;

    [Header("Optional UI Audio")]
    public AudioSource uiAudioSource;
    public AudioClip buttonClickSfx;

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
            if (dealPopupRoot != null && dealPopupRoot.activeSelf)
            {
                HideDealPopup();
            }
            else
            {
                InteractionHUD.Close();
            }
        }
    }

    private void WireControls()
    {
        if (closeButton != null) closeButton.onClick.AddListener(() => { PlayClickSfx(); InteractionHUD.Close(); });
        if (endButton != null) endButton.onClick.AddListener(() => { PlayClickSfx(); InteractionHUD.Close(); });

        if (askCrimeButton != null) askCrimeButton.onClick.AddListener(() => { PlayClickSfx(); InteractionHUD.Choose(0); });
        if (confrontButton != null) confrontButton.onClick.AddListener(() => { PlayClickSfx(); InteractionHUD.Choose(1); });
        if (surrenderButton != null) surrenderButton.onClick.AddListener(() => { PlayClickSfx(); InteractionHUD.Choose(2); });

        if (sendButton != null) sendButton.onClick.AddListener(() => { PlayClickSfx(); SubmitChat(); });
        if (quickSpawnNpcsButton != null)
        {
            quickSpawnNpcsButton.onClick.AddListener(() => { PlayClickSfx(); InterrogationGameBridge.Instance?.SpawnAllTestObjects(); });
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

        if (dealAcceptButton != null) dealAcceptButton.onClick.AddListener(() => { PlayClickSfx(); AcceptPendingMoneyDeal(); });
        if (dealDeclineButton != null) dealDeclineButton.onClick.AddListener(() => { PlayClickSfx(); HideDealPopup(); });
    }

    private void OnInterrogationOpened(NetworkId npcId, string npcName)
    {
        _log.Clear();
        _waitingReply = false;
        _isAiMode = false;
        HideDealPopup();

        if (titleText != null) titleText.text = npcName;
        if (modeBadgeText != null) modeBadgeText.text = "STREET NPC";
        if (statsText != null) statsText.text = string.Empty;
        if (dealStatusText != null) dealStatusText.text = string.Empty;
        SetStatus("READY", StatusReadyColor, BorderActiveColor);

        ApplyModeVisibility(false);
        AppendLine($"<color=#8DAFD6><i>Started questioning {npcName}.</i></color>");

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
            if (modeBadgeText != null) modeBadgeText.text = $"AI • {profileId}";
            if (statsText != null)
            {
                string strat = string.IsNullOrWhiteSpace(strategy) ? "-" : strategy;
                statsText.text = $"<color=#69F542><b>${currency}</b></color>  <color=#5A7CA8>|</color>  <color=#C8E4FF>{strat}</color>";
            }
            if (dealStatusText != null)
            {
                dealStatusText.text = string.IsNullOrWhiteSpace(dealSummary)
                    ? "<color=#8DAFD6>No active deal</color>"
                    : $"<color=#78F566>{dealSummary}</color>";
            }
            SetStatus("READY", StatusReadyColor, BorderActiveColor);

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

        if (end)
        {
            SetStatus("CLOSED", StatusClosedColor, StatusClosedColor);
        }
        else
        {
            SetStatus("READY", StatusReadyColor, BorderActiveColor);
        }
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
        string cashColor = canAfford ? "#69F542" : "#FF6B5A";
        if (dealPopupTitleText != null)
        {
            dealPopupTitleText.text = $"Đề nghị thỏa thuận: {dealTitle}";
        }
        if (dealPopupDescText != null)
        {
            dealPopupDescText.text = $"{offerDescription}\n\n<color=#FCE100>Chi phí:</color> <b>${price}</b>   <color=#5A7CA8>|</color>   <color=#C8E4FF>Tiền hiện có:</color> <color={cashColor}><b>${_lastCurrency}</b></color>";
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
            AppendLine($"<color=#78F566><b>[DEAL]</b> Chấp nhận '{title}' (-${price})</color>");
            _waitingReply = true;
            SetStatus("DEAL...", StatusBusyColor, StatusBusyColor);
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
                string evSuffix = !string.IsNullOrEmpty(selectedEv)
                    ? $" <color=#FFB85A><i>[Evidence: {selectedEv}]</i></color>"
                    : string.Empty;
                AppendLine($"<color=#53C8FF><b>[You]</b></color>{evSuffix} <color=#F5FAFF>{msg}</color>");
                _waitingReply = true;
                SetStatus("THINKING...", StatusBusyColor, StatusBusyColor);
                UpdateInteractability();
                chatInput.SetTextWithoutNotify(string.Empty);
                chatInput.ActivateInputField();
            }
        }
        else
        {
            if (InteractionHUD.SendChat(msg))
            {
                AppendLine($"<color=#53C8FF><b>[You]</b></color> <color=#F5FAFF>{msg}</color>");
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

    private void SetStatus(string label, Color textColor, Color borderColor)
    {
        if (statusText != null)
        {
            statusText.text = label;
            statusText.color = textColor;
        }
        if (statusBadgeBorder != null)
        {
            statusBadgeBorder.color = borderColor;
        }
    }

    private void UpdateInteractability()
    {
        if (sendButton != null) sendButton.interactable = !_waitingReply;
    }

    private void PlayClickSfx()
    {
        if (uiAudioSource != null && buttonClickSfx != null)
        {
            uiAudioSource.PlayOneShot(buttonClickSfx);
        }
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
