using System;
using System.Collections.Generic;
using Fusion;
using PoliceSimulation.Interrogation.Integration;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace PoliceSimulation.Interrogation.Presentation
{
    /// <summary>
    /// Popup thẩm vấn thuần uGUI (Canvas + TextMeshPro), không dùng OnGUI.
    /// Tự dựng hierarchy nếu chưa gán sẵn trong Inspector.
    /// </summary>
    public class InterrogationView : MonoBehaviour
    {
        private static InterrogationView _inst;
        public static bool IsOpen { get; private set; }

        [Header("Optional Serialized Popup Refs")]
        [SerializeField] private GameObject popupRoot;
        [SerializeField] private TextMeshProUGUI titleText;
        [SerializeField] private TextMeshProUGUI statusText;
        [SerializeField] private ScrollRect chatScrollRect;
        [SerializeField] private RectTransform chatContent;
        [SerializeField] private RectTransform actionBar;
        [SerializeField] private TMP_InputField inputField;
        [SerializeField] private UnityEngine.UI.Button sendButton;
        [SerializeField] private UnityEngine.UI.Button closeButton;

        private TMP_FontAsset _viFont;
        private NetworkId _npcNetId;
        private string _npcName;
        private string _npcPersistentId;
        private bool _isWaiting;
        private int _turnCounter;
        private readonly List<GameObject> _messageObjects = new List<GameObject>();
        private readonly List<GameObject> _actionButtons = new List<GameObject>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            if (_inst != null) return;
            var go = new GameObject("InterrogationView");
            DontDestroyOnLoad(go);
            _inst = go.AddComponent<InterrogationView>();
        }

        private void Awake()
        {
            if (_inst != null && _inst != this)
            {
                Destroy(gameObject);
                return;
            }
            _inst = this;
            if (popupRoot != null) popupRoot.SetActive(false);
        }

        public static void Open(NetworkId npcNetId, string npcName, string npcPersistentId)
        {
            if (_inst == null) Boot();
            _inst.EnsureUiBuilt();
            _inst.EnsureEventSystem();

            _inst._npcNetId = npcNetId;
            _inst._npcName = npcName;
            _inst._npcPersistentId = npcPersistentId;
            _inst._isWaiting = false;

            _inst.ClearMessages();
            _inst.titleText.SetText($"Thẩm vấn — {npcName}");
            _inst.SetStatus("Sẵn sàng", false);
            _inst.AddMessage("Hệ thống", $"Bắt đầu thẩm vấn {npcName}. Nhập câu hỏi bằng tiếng Việt.", new Color(0.55f, 0.9f, 1f));

            _inst.popupRoot.SetActive(true);
            IsOpen = true;
            PlayerUI.isChatting = true;

            _inst.RefreshActionButtons();
            _inst.SetInteractable(true);
            _inst.inputField.SetTextWithoutNotify("");
            _inst.inputField.ActivateInputField();
        }

        public static void Close(string reason = null)
        {
            if (_inst == null) return;
            IsOpen = false;
            _inst._isWaiting = false;
            PlayerUI.isChatting = false;
            if (_inst.popupRoot != null)
                _inst.popupRoot.SetActive(false);

            if (!string.IsNullOrEmpty(reason))
                InteractionHUD.ShowToast(reason);
        }

        public static void ReceiveResult(string turnId, string dialogue, bool isError, string errorMessage, bool endConversation)
        {
            if (_inst == null) return;
            _inst._isWaiting = false;
            _inst.SetInteractable(true);
            _inst.SetStatus(isError ? "Lỗi" : "Sẵn sàng", isError);

            if (isError)
            {
                _inst.AddMessage("Hệ thống", $"[Lỗi] {errorMessage}", new Color(1f, 0.45f, 0.45f));
            }
            else if (!string.IsNullOrEmpty(dialogue))
            {
                _inst.AddMessage(_inst._npcName, dialogue, Color.white);
            }

            _inst.RefreshActionButtons();

            if (endConversation)
                Close(dialogue);
            else if (_inst.inputField != null && IsOpen)
                _inst.inputField.ActivateInputField();
        }

        private void Update()
        {
            if (!IsOpen) return;

            var runner = FindFirstObjectByType<NetworkRunner>();
            if (runner == null || !runner.TryFindObject(_npcNetId, out _))
            {
                Close("NPC không còn tồn tại.");
                return;
            }

            if (Input.GetKeyDown(KeyCode.Escape))
            {
                OnCloseClicked();
                return;
            }

            if (!_isWaiting &&
                (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)) &&
                string.IsNullOrEmpty(Input.compositionString))
            {
                OnSendClicked();
            }
        }

        private void OnSendClicked()
        {
            if (_isWaiting || inputField == null) return;
            string text = inputField.text;
            if (string.IsNullOrWhiteSpace(text)) return;

            inputField.SetTextWithoutNotify("");
            SendCommand(TurnCommandType.Chat, text, string.Empty);
        }

        private void OnCloseClicked()
        {
            Player me = Game.localPlayer != null ? Game.localPlayer.GetComponent<Player>() : null;
            if (me != null) me.RequestEndLlmInterrogation(_npcNetId);
            Close();
        }

        private void SendCommand(TurnCommandType cmd, string displayText, string targetId)
        {
            Player me = Game.localPlayer != null ? Game.localPlayer.GetComponent<Player>() : null;
            if (me == null) return;

            _isWaiting = true;
            SetInteractable(false);
            SetStatus("Đang phân tích & trả lời...", false);
            AddMessage("Bạn", displayText, new Color(1f, 0.92f, 0.45f));

            string turnId = $"t_{++_turnCounter}_{DateTime.UtcNow.Ticks}";
            me.RequestLlmInterrogationTurn(_npcNetId, (int)cmd, displayText, targetId ?? string.Empty, turnId);
        }

        private void SetStatus(string text, bool isError)
        {
            if (statusText == null) return;
            statusText.SetText(text);
            statusText.color = isError ? new Color(1f, 0.45f, 0.45f) : new Color(0.7f, 0.92f, 0.78f);
        }

        private void SetInteractable(bool interactable)
        {
            if (inputField != null) inputField.interactable = interactable;
            if (sendButton != null) sendButton.interactable = interactable;
            foreach (var btnObj in _actionButtons)
            {
                if (btnObj == null) continue;
                var btn = btnObj.GetComponent<UnityEngine.UI.Button>();
                if (btn != null) btn.interactable = interactable;
            }
        }

        private void AddMessage(string speaker, string body, Color color)
        {
            if (chatContent == null) return;

            var itemGo = new GameObject("MsgItem", typeof(RectTransform));
            itemGo.transform.SetParent(chatContent, false);

            var tmp = itemGo.AddComponent<TextMeshProUGUI>();
            tmp.font = GetVietnameseFont();
            tmp.fontSize = 20f;
            tmp.richText = false;
            tmp.textWrappingMode = TextWrappingModes.Normal;
            tmp.color = color;
            tmp.raycastTarget = false;
            tmp.SetText($"{speaker}: {body}");

            _messageObjects.Add(itemGo);

            Canvas.ForceUpdateCanvases();
            LayoutRebuilder.ForceRebuildLayoutImmediate(chatContent);
            if (chatScrollRect != null)
                chatScrollRect.verticalNormalizedPosition = 0f;
        }

        private void ClearMessages()
        {
            foreach (var go in _messageObjects)
            {
                if (go != null) Destroy(go);
            }
            _messageObjects.Clear();
        }

        private void RefreshActionButtons()
        {
            if (actionBar == null) return;
            foreach (var go in _actionButtons)
            {
                if (go != null) Destroy(go);
            }
            _actionButtons.Clear();

            if (!InterrogationServiceLocator.HasInstance) return;

            var store = InterrogationServiceLocator.Instance.Store;
            foreach (var ev in store.CaseData.evidences)
            {
                if (!store.HasEvidence(ev.evidenceId)) continue;
                string evId = ev.evidenceId;
                string evName = ev.displayName;
                CreateActionButton($"Trình {evId}", new Color(0.22f, 0.42f, 0.65f), () =>
                {
                    SendCommand(TurnCommandType.PresentEvidence, $"[Trình bằng chứng {evId}: {evName}]", evId);
                });
            }

            var state = store.GetReadOnlyStateCopy();
            var activeDeal = state.dealInstances.Find(d =>
                d.npcPersistentId == _npcPersistentId && d.dealDefinitionId == "D_PROTECT_FAMILY");

            if (activeDeal == null || activeDeal.status == DealStatus.Rejected)
            {
                CreateActionButton("Đề nghị bảo vệ gia đình", new Color(0.28f, 0.50f, 0.34f), () =>
                {
                    SendCommand(TurnCommandType.ProposeDeal, "Tôi có thể bố trí bảo vệ gia đình anh.", "D_PROTECT_FAMILY");
                });
            }
            else if (activeDeal.status == DealStatus.Accepted)
            {
                string dealInstId = activeDeal.dealInstanceId;
                CreateActionButton("Thực hiện bảo vệ gia đình", new Color(0.75f, 0.52f, 0.16f), () =>
                {
                    SendCommand(TurnCommandType.FulfillDeal, "[Đã kích hoạt bảo vệ gia đình]", dealInstId);
                });
            }
        }

        private void CreateActionButton(string label, Color bgColor, Action onClick)
        {
            var btnGo = new GameObject("ActionBtn", typeof(RectTransform));
            btnGo.transform.SetParent(actionBar, false);

            var img = btnGo.AddComponent<UnityEngine.UI.Image>();
            img.color = bgColor;
            img.raycastTarget = true;

            var btn = btnGo.AddComponent<UnityEngine.UI.Button>();
            btn.targetGraphic = img;
            btn.onClick.AddListener(() => onClick?.Invoke());

            var le = btnGo.AddComponent<LayoutElement>();
            le.minHeight = 38f;
            le.preferredHeight = 38f;
            le.flexibleWidth = 1f;

            var txtGo = new GameObject("Label", typeof(RectTransform));
            txtGo.transform.SetParent(btnGo.transform, false);
            var txtRt = txtGo.GetComponent<RectTransform>();
            txtRt.anchorMin = Vector2.zero;
            txtRt.anchorMax = Vector2.one;
            txtRt.offsetMin = new Vector2(8f, 2f);
            txtRt.offsetMax = new Vector2(-8f, -2f);

            var tmp = txtGo.AddComponent<TextMeshProUGUI>();
            tmp.font = GetVietnameseFont();
            tmp.fontSize = 16f;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.color = Color.white;
            tmp.raycastTarget = false;
            tmp.SetText(label);

            _actionButtons.Add(btnGo);
        }

        private TMP_FontAsset GetVietnameseFont()
        {
            if (_viFont != null) return _viFont;

            var baseFont = Resources.Load<TMP_FontAsset>("Fonts & Materials/LiberationSans SDF");
            Font osFont = Font.CreateDynamicFontFromOSFont(new[] { "Segoe UI", "Arial", "Tahoma" }, 32);
            if (osFont != null)
            {
                var viFallback = TMP_FontAsset.CreateFontAsset(osFont);
                if (viFallback != null)
                {
                    _viFont = viFallback;
                    if (baseFont != null)
                        _viFont.fallbackFontAssetTable = new List<TMP_FontAsset> { baseFont };
                    return _viFont;
                }
            }

            _viFont = baseFont;
            return _viFont;
        }

        private void EnsureEventSystem()
        {
            if (FindFirstObjectByType<EventSystem>() != null) return;
            var esGo = new GameObject("EventSystem");
            esGo.AddComponent<EventSystem>();
            var module = esGo.AddComponent<InputSystemUIInputModule>();
            module.AssignDefaultActions();
        }

        private void EnsureUiBuilt()
        {
            if (popupRoot != null) return;

            var canvasGo = new GameObject("InterrogationPopupCanvas");
            canvasGo.transform.SetParent(transform, false);

            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 200;

            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            canvasGo.AddComponent<GraphicRaycaster>();
            popupRoot = canvasGo;

            // Dim backdrop
            var backdropGo = CreateUiObject("DimBackdrop", canvasGo.transform);
            StretchFill(backdropGo.GetComponent<RectTransform>());
            var backdropImg = backdropGo.AddComponent<UnityEngine.UI.Image>();
            backdropImg.color = new Color(0f, 0f, 0f, 0.55f);
            backdropImg.raycastTarget = true;

            // Main popup panel
            var panelGo = CreateUiObject("PopupPanel", canvasGo.transform);
            var panelRt = panelGo.GetComponent<RectTransform>();
            panelRt.anchorMin = new Vector2(0.5f, 0.5f);
            panelRt.anchorMax = new Vector2(0.5f, 0.5f);
            panelRt.pivot = new Vector2(0.5f, 0.5f);
            panelRt.sizeDelta = new Vector2(960f, 680f);
            var panelImg = panelGo.AddComponent<UnityEngine.UI.Image>();
            panelImg.color = new Color(0.11f, 0.13f, 0.17f, 0.98f);
            panelImg.raycastTarget = true;

            var panelVlg = panelGo.AddComponent<VerticalLayoutGroup>();
            panelVlg.padding = new RectOffset(20, 20, 16, 16);
            panelVlg.spacing = 12f;
            panelVlg.childControlWidth = true;
            panelVlg.childControlHeight = true;
            panelVlg.childForceExpandWidth = true;
            panelVlg.childForceExpandHeight = false;

            // 1. Header row
            var headerGo = CreateUiObject("Header", panelGo.transform);
            var headerLe = headerGo.AddComponent<LayoutElement>();
            headerLe.preferredHeight = 46f;
            var headerHlg = headerGo.AddComponent<HorizontalLayoutGroup>();
            headerHlg.spacing = 12f;
            headerHlg.childControlWidth = true;
            headerHlg.childControlHeight = true;
            headerHlg.childForceExpandWidth = false;
            headerHlg.childForceExpandHeight = true;

            var titleGo = CreateUiObject("Title", headerGo.transform);
            titleGo.AddComponent<LayoutElement>().flexibleWidth = 1f;
            titleText = titleGo.AddComponent<TextMeshProUGUI>();
            titleText.font = GetVietnameseFont();
            titleText.fontSize = 26f;
            titleText.fontStyle = FontStyles.Bold;
            titleText.alignment = TextAlignmentOptions.MidlineLeft;
            titleText.color = Color.white;
            titleText.raycastTarget = false;

            var statusGo = CreateUiObject("Status", headerGo.transform);
            var statusLe = statusGo.AddComponent<LayoutElement>();
            statusLe.preferredWidth = 260f;
            statusText = statusGo.AddComponent<TextMeshProUGUI>();
            statusText.font = GetVietnameseFont();
            statusText.fontSize = 18f;
            statusText.alignment = TextAlignmentOptions.MidlineRight;
            statusText.raycastTarget = false;

            var closeGo = CreateSimpleButton("CloseButton", headerGo.transform, "Kết thúc", new Color(0.65f, 0.22f, 0.22f), 115f);
            closeButton = closeGo.GetComponent<UnityEngine.UI.Button>();
            closeButton.onClick.AddListener(OnCloseClicked);

            // 2. Chat ScrollView (matches ui-ugui scrollview-setup.md)
            var scrollGo = CreateUiObject("ChatScrollView", panelGo.transform);
            scrollGo.AddComponent<LayoutElement>().flexibleHeight = 1f;
            var scrollBg = scrollGo.AddComponent<UnityEngine.UI.Image>();
            scrollBg.color = new Color(0.07f, 0.08f, 0.11f, 1f);
            scrollBg.raycastTarget = true;

            chatScrollRect = scrollGo.AddComponent<ScrollRect>();
            chatScrollRect.horizontal = false;
            chatScrollRect.vertical = true;
            chatScrollRect.movementType = ScrollRect.MovementType.Clamped;
            chatScrollRect.scrollSensitivity = 25f;

            var viewportGo = CreateUiObject("Viewport", scrollGo.transform);
            StretchFill(viewportGo.GetComponent<RectTransform>());
            var vpImg = viewportGo.AddComponent<UnityEngine.UI.Image>();
            vpImg.color = Color.white;
            vpImg.raycastTarget = true;
            var mask = viewportGo.AddComponent<Mask>();
            mask.showMaskGraphic = false;

            var contentGo = CreateUiObject("Content", viewportGo.transform);
            chatContent = contentGo.GetComponent<RectTransform>();
            chatContent.anchorMin = new Vector2(0f, 1f);
            chatContent.anchorMax = new Vector2(1f, 1f);
            chatContent.pivot = new Vector2(0.5f, 1f);
            chatContent.sizeDelta = new Vector2(0f, 0f);

            var contentVlg = contentGo.AddComponent<VerticalLayoutGroup>();
            contentVlg.padding = new RectOffset(14, 14, 12, 12);
            contentVlg.spacing = 10f;
            contentVlg.childControlWidth = true;
            contentVlg.childControlHeight = true;
            contentVlg.childForceExpandWidth = true;
            contentVlg.childForceExpandHeight = false;

            var csf = contentGo.AddComponent<ContentSizeFitter>();
            csf.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            chatScrollRect.viewport = viewportGo.GetComponent<RectTransform>();
            chatScrollRect.content = chatContent;

            // 3. Action bar (Evidence + Deals)
            var actionGo = CreateUiObject("ActionBar", panelGo.transform);
            actionBar = actionGo.GetComponent<RectTransform>();
            actionGo.AddComponent<LayoutElement>().preferredHeight = 40f;
            var actionHlg = actionGo.AddComponent<HorizontalLayoutGroup>();
            actionHlg.spacing = 10f;
            actionHlg.childControlWidth = true;
            actionHlg.childControlHeight = true;
            actionHlg.childForceExpandWidth = false;
            actionHlg.childForceExpandHeight = true;

            // 4. Input bar
            var inputBarGo = CreateUiObject("InputBar", panelGo.transform);
            inputBarGo.AddComponent<LayoutElement>().preferredHeight = 48f;
            var inputHlg = inputBarGo.AddComponent<HorizontalLayoutGroup>();
            inputHlg.spacing = 10f;
            inputHlg.childControlWidth = true;
            inputHlg.childControlHeight = true;
            inputHlg.childForceExpandWidth = false;
            inputHlg.childForceExpandHeight = true;

            var inputFieldGo = CreateUiObject("ChatInputField", inputBarGo.transform);
            inputFieldGo.AddComponent<LayoutElement>().flexibleWidth = 1f;
            var inputImg = inputFieldGo.AddComponent<UnityEngine.UI.Image>();
            inputImg.color = new Color(0.18f, 0.21f, 0.27f, 1f);
            inputImg.raycastTarget = true;

            var textAreaGo = CreateUiObject("TextArea", inputFieldGo.transform);
            var textAreaRt = textAreaGo.GetComponent<RectTransform>();
            StretchFill(textAreaRt, 12f, 6f);
            textAreaGo.AddComponent<RectMask2D>();

            var placeholderGo = CreateUiObject("Placeholder", textAreaGo.transform);
            StretchFill(placeholderGo.GetComponent<RectTransform>());
            var placeholderTmp = placeholderGo.AddComponent<TextMeshProUGUI>();
            placeholderTmp.font = GetVietnameseFont();
            placeholderTmp.fontSize = 20f;
            placeholderTmp.color = new Color(0.6f, 0.65f, 0.72f, 0.8f);
            placeholderTmp.alignment = TextAlignmentOptions.MidlineLeft;
            placeholderTmp.raycastTarget = false;
            placeholderTmp.SetText("Nhập câu hỏi tiếng Việt...");

            var inputTextGo = CreateUiObject("Text", textAreaGo.transform);
            StretchFill(inputTextGo.GetComponent<RectTransform>());
            var inputTmp = inputTextGo.AddComponent<TextMeshProUGUI>();
            inputTmp.font = GetVietnameseFont();
            inputTmp.fontSize = 20f;
            inputTmp.color = Color.white;
            inputTmp.richText = false;
            inputTmp.alignment = TextAlignmentOptions.MidlineLeft;
            inputTmp.raycastTarget = false;

            inputField = inputFieldGo.AddComponent<TMP_InputField>();
            inputField.textViewport = textAreaRt;
            inputField.textComponent = inputTmp;
            inputField.placeholder = placeholderTmp;
            inputField.fontAsset = GetVietnameseFont();
            inputField.pointSize = 20f;
            inputField.characterLimit = 800;
            inputField.richText = false;

            var sendGo = CreateSimpleButton("SendButton", inputBarGo.transform, "Gửi", new Color(0.18f, 0.52f, 0.82f), 115f);
            sendButton = sendGo.GetComponent<UnityEngine.UI.Button>();
            sendButton.onClick.AddListener(OnSendClicked);

            popupRoot.SetActive(false);
        }

        private GameObject CreateSimpleButton(string name, Transform parent, string label, Color bgColor, float width)
        {
            var go = CreateUiObject(name, parent);
            var le = go.AddComponent<LayoutElement>();
            le.preferredWidth = width;
            le.minWidth = width;

            var img = go.AddComponent<UnityEngine.UI.Image>();
            img.color = bgColor;
            img.raycastTarget = true;

            var btn = go.AddComponent<UnityEngine.UI.Button>();
            btn.targetGraphic = img;

            var txtGo = CreateUiObject("Label", go.transform);
            StretchFill(txtGo.GetComponent<RectTransform>(), 6f, 2f);
            var tmp = txtGo.AddComponent<TextMeshProUGUI>();
            tmp.font = GetVietnameseFont();
            tmp.fontSize = 18f;
            tmp.fontStyle = FontStyles.Bold;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.color = Color.white;
            tmp.raycastTarget = false;
            tmp.SetText(label);

            return go;
        }

        private static GameObject CreateUiObject(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return go;
        }

        private static void StretchFill(RectTransform rt, float padX = 0f, float padY = 0f)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(padX, padY);
            rt.offsetMax = new Vector2(-padX, -padY);
        }
    }
}
