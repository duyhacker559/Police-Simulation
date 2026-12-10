using System.IO;
using PoliceInterrogation.UI;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;

namespace PoliceInterrogation.Editor
{
    /// <summary>
    /// Creates and opens the standalone uGUI Canvas LLM Chat Test Scene
    /// (separate from RAGQueryTest.unity).
    /// </summary>
    public static class InterrogationChatSceneGenerator
    {
        public const string SceneDirectory = "Assets/Game/Interrogation/Scenes";
        public const string ScenePath = SceneDirectory + "/InterrogationChatTest.unity";
        private const string FontAssetPath = "Assets/Resources/Fonts/VietnameseArial SDF.asset";

        private static readonly Color BgRoot = new Color(0.09f, 0.11f, 0.14f, 1f);
        private static readonly Color BgPanel = new Color(0.14f, 0.17f, 0.21f, 0.96f);
        private static readonly Color BgCard = new Color(0.18f, 0.22f, 0.27f, 1f);
        private static readonly Color BgInput = new Color(0.07f, 0.09f, 0.12f, 1f);
        private static readonly Color BgButton = new Color(0.22f, 0.44f, 0.68f, 1f);
        private static readonly Color BgSecondaryBtn = new Color(0.27f, 0.31f, 0.37f, 1f);
        private static readonly Color TextPrimary = new Color(0.94f, 0.96f, 0.99f, 1f);

        [MenuItem("Tools/Interrogation/Create LLM Chat Test Scene")]
        public static void CreateChatTestSceneMenu()
        {
            CreateChatTestScene();
        }

        [MenuItem("Tools/Interrogation/Open LLM Chat Test Scene")]
        public static void OpenChatTestSceneMenu()
        {
            if (!File.Exists(ScenePath))
            {
                CreateChatTestScene();
                return;
            }

            if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            {
                EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            }
        }

        public static Scene CreateChatTestScene()
        {
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            {
                return default;
            }

            if (!AssetDatabase.IsValidFolder(SceneDirectory))
            {
                Directory.CreateDirectory(SceneDirectory);
                AssetDatabase.Refresh();
            }

            GenerationReport gen = Case001AssetGenerator.GenerateCase001(overwriteExisting: false);
            TMP_FontAsset font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontAssetPath);

            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);

            var harnessGo = new GameObject("InterrogationChatTestHarness");
            var harness = harnessGo.AddComponent<InterrogationChatTestHarness>();
            harness.caseDefinition = gen.CaseAsset;
            harness.aiSettings = gen.AISettingsAsset;
            harness.useLiveLlm = true;
            harness.useLiveEmbeddings = true;
            harness.fallbackToKeywordIfOffline = true;

            var eventSystemGo = new GameObject("EventSystem");
            eventSystemGo.AddComponent<EventSystem>();
            eventSystemGo.AddComponent<InputSystemUIInputModule>();

            var canvasGo = new GameObject("InterrogationChatCanvas");
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvasGo.AddComponent<UnityEngine.UI.CanvasScaler>();
            scaler.uiScaleMode = UnityEngine.UI.CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            canvasGo.AddComponent<UnityEngine.UI.GraphicRaycaster>();

            var view = canvasGo.AddComponent<InterrogationChatCanvasView>();
            view.harness = harness;

            BuildCanvas(canvasGo.transform, view, font);

            EditorSceneManager.SaveScene(scene, ScenePath);
            AssetDatabase.Refresh();

            Debug.Log($"[Interrogation] Saved uGUI LLM Chat Test scene at '{ScenePath}'. Press Play to test.",
                AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath));

            return scene;
        }

        private static void BuildCanvas(Transform root, InterrogationChatCanvasView view, TMP_FontAsset font)
        {
            GameObject backdrop = CreatePanel("Backdrop", root, BgRoot);
            SetRect(backdrop.GetComponent<RectTransform>(), Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);

            // Header bar
            GameObject header = CreatePanel("Header", backdrop.transform, BgPanel);
            SetRect(header.GetComponent<RectTransform>(), new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(16f, -82f), new Vector2(-16f, -12f));

            view.statusText = CreateText("StatusText", header.transform, "Initializing...", 20, font, TextPrimary, FontStyles.Bold);
            SetRect(view.statusText.rectTransform, new Vector2(0f, 0.48f), new Vector2(0.54f, 1f), new Vector2(14f, 0f), new Vector2(-8f, -4f));

            view.noteText = CreateText("NoteText", header.transform, string.Empty, 15, font, new Color(1f, 0.8f, 0.4f));
            SetRect(view.noteText.rectTransform, new Vector2(0f, 0f), new Vector2(0.54f, 0.48f), new Vector2(14f, 4f), new Vector2(-8f, 0f));

            view.liveLlmToggle = CreateToggle("LiveLlmToggle", header.transform, "Use Live LLM", font);
            SetRect(view.liveLlmToggle.GetComponent<RectTransform>(), new Vector2(0.55f, 0.15f), new Vector2(0.70f, 0.85f), Vector2.zero, Vector2.zero);

            view.saveButton = CreateButton("SaveButton", header.transform, "Save", BgButton, font, 16);
            SetRect(view.saveButton.GetComponent<RectTransform>(), new Vector2(0.71f, 0.15f), new Vector2(0.80f, 0.85f), Vector2.zero, Vector2.zero);

            view.loadButton = CreateButton("LoadButton", header.transform, "Load", BgSecondaryBtn, font, 16);
            SetRect(view.loadButton.GetComponent<RectTransform>(), new Vector2(0.81f, 0.15f), new Vector2(0.90f, 0.85f), Vector2.zero, Vector2.zero);

            view.resetButton = CreateButton("ResetButton", header.transform, "Reset", new Color(0.55f, 0.24f, 0.24f, 1f), font, 16);
            SetRect(view.resetButton.GetComponent<RectTransform>(), new Vector2(0.91f, 0.15f), new Vector2(0.99f, 0.85f), Vector2.zero, Vector2.zero);

            // Body columns
            GameObject body = CreateRect("Body", backdrop.transform);
            SetRect(body.GetComponent<RectTransform>(), Vector2.zero, Vector2.one, new Vector2(16f, 16f), new Vector2(-16f, -94f));

            BuildLeftStateColumn(body.transform, view, font);
            BuildCenterChatColumn(body.transform, view, font);
            BuildRightInspectorColumn(body.transform, view, font);
            BuildDealConfirmPopup(backdrop.transform, view, font);
        }

        private static void BuildDealConfirmPopup(Transform root, InterrogationChatCanvasView view, TMP_FontAsset font)
        {
            GameObject overlay = CreatePanel("DealConfirmPopup", root, new Color(0.03f, 0.04f, 0.07f, 0.85f));
            SetRect(overlay.GetComponent<RectTransform>(), Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            view.dealPopupRoot = overlay;

            GameObject card = CreatePanel("PopupCard", overlay.transform, BgPanel);
            SetRect(card.GetComponent<RectTransform>(), new Vector2(0.30f, 0.30f), new Vector2(0.70f, 0.70f), Vector2.zero, Vector2.zero);

            view.dealPopupTitleText = CreateText("DealTitle", card.transform, "Đề nghị thỏa thuận", 22, font, new Color(1f, 0.86f, 0.42f), FontStyles.Bold);
            SetRect(view.dealPopupTitleText.rectTransform, new Vector2(0f, 0.72f), new Vector2(1f, 1f), new Vector2(20f, 0f), new Vector2(-20f, -10f));

            view.dealPopupDescText = CreateText("DealDesc", card.transform, string.Empty, 17, font, TextPrimary);
            view.dealPopupDescText.alignment = TextAlignmentOptions.TopLeft;
            view.dealPopupDescText.textWrappingMode = TextWrappingModes.Normal;
            SetRect(view.dealPopupDescText.rectTransform, new Vector2(0f, 0.28f), new Vector2(1f, 0.72f), new Vector2(20f, 8f), new Vector2(-20f, -4f));

            view.dealAcceptButton = CreateButton("AcceptDealButton", card.transform, "Chấp nhận", new Color(0.18f, 0.56f, 0.32f, 1f), font, 17);
            SetRect(view.dealAcceptButton.GetComponent<RectTransform>(), new Vector2(0.08f, 0.08f), new Vector2(0.52f, 0.24f), Vector2.zero, Vector2.zero);
            view.dealAcceptButtonText = view.dealAcceptButton.GetComponentInChildren<TMP_Text>(true);

            view.dealDeclineButton = CreateButton("DeclineDealButton", card.transform, "Để sau", BgSecondaryBtn, font, 17);
            SetRect(view.dealDeclineButton.GetComponent<RectTransform>(), new Vector2(0.56f, 0.08f), new Vector2(0.92f, 0.24f), Vector2.zero, Vector2.zero);

            overlay.SetActive(false);
        }

        private static void BuildLeftStateColumn(Transform parent, InterrogationChatCanvasView view, TMP_FontAsset font)
        {
            GameObject panel = CreatePanel("LeftStateColumn", parent, BgPanel);
            SetRect(panel.GetComponent<RectTransform>(), new Vector2(0f, 0f), new Vector2(0.28f, 1f), Vector2.zero, new Vector2(-8f, 0f));

            Transform stack = CreateVerticalStack("StateStack", panel.transform, 10f, new Vector2(12f, 12f), new Vector2(-12f, -12f));

            AddSized(CreateText("Header", stack, "1. NPC & Runtime State", 18, font, TextPrimary, FontStyles.Bold).gameObject, 28f);

            view.npcDropdown = CreateDropdown("NPCDropdown", stack, font);
            AddSized(view.npcDropdown.gameObject, 38f);

            view.npcStatsText = CreateText("NPCStatsText", stack, "Cash: $0  |  Strategy: -", 15, font, TextPrimary);
            AddSized(view.npcStatsText.gameObject, 66f);

            view.currencyAndSaveText = CreateText("CurrencySaveText", stack, "Save: SAVE_A | Currency: 0", 15, font, TextPrimary);
            AddSized(view.currencyAndSaveText.gameObject, 64f);

            GameObject row = CreateHorizontalRow("CurrencySaveRow", stack, 36f);
            view.addCurrencyButton = CreateButton("AddCurrencyBtn", row.transform, "+500k", BgSecondaryBtn, font, 15);
            view.slotAButton = CreateButton("SlotABtn", row.transform, "SAVE_A", BgButton, font, 15);
            view.slotBButton = CreateButton("SlotBBtn", row.transform, "SAVE_B", BgSecondaryBtn, font, 15);

            AddSized(CreateText("EvLabel", stack, "2. Evidence & Negotiation", 18, font, TextPrimary, FontStyles.Bold).gameObject, 28f);

            view.evidenceDropdown = CreateDropdown("EvidenceDropdown", stack, font);
            AddSized(view.evidenceDropdown.gameObject, 38f);

            view.collectEvidenceToggle = CreateToggle("CollectEvidenceToggle", stack, "Collected selected evidence", font);
            AddSized(view.collectEvidenceToggle.gameObject, 30f);

            view.proposedPriceInput = CreateInputField("PriceInput", stack, "Proposed price (optional, e.g. 200)", font, multiline: false);
            AddSized(view.proposedPriceInput.gameObject, 38f);
        }

        private static void BuildCenterChatColumn(Transform parent, InterrogationChatCanvasView view, TMP_FontAsset font)
        {
            GameObject panel = CreatePanel("CenterChatColumn", parent, BgPanel);
            SetRect(panel.GetComponent<RectTransform>(), new Vector2(0.28f, 0f), new Vector2(0.70f, 1f), new Vector2(4f, 0f), new Vector2(-4f, 0f));

            TMP_Text header = CreateText("ChatHeader", panel.transform, "Interrogation Room (LLM Chat)", 19, font, TextPrimary, FontStyles.Bold);
            SetRect(header.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(12f, -38f), new Vector2(-12f, -8f));

            Transform scrollContent = CreateScrollView("TranscriptScroll", panel.transform, new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(12f, 148f), new Vector2(-12f, -44f), out UnityEngine.UI.ScrollRect scrollRect);
            view.transcriptScrollRect = scrollRect;

            view.transcriptText = CreateText("TranscriptText", scrollContent, "<i>Select an NPC on the left and enter a question below...</i>\n", 16, font, TextPrimary);
            view.transcriptText.textWrappingMode = TextWrappingModes.Normal;

            GameObject presetRow = CreateRect("PresetRow", panel.transform);
            SetRect(presetRow.GetComponent<RectTransform>(), new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(12f, 102f), new Vector2(-12f, 138f));
            var hlg = presetRow.AddComponent<UnityEngine.UI.HorizontalLayoutGroup>();
            hlg.spacing = 8f;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = true;

            view.presetAskButton = CreateButton("PresetAsk", presetRow.transform, "Ask truck time", BgSecondaryBtn, font, 14);
            view.presetPressureButton = CreateButton("PresetPressure", presetRow.transform, "Apply pressure", BgSecondaryBtn, font, 14);
            view.presetDealButton = CreateButton("PresetDeal", presetRow.transform, "Offer 200 deal", BgSecondaryBtn, font, 14);

            view.messageInput = CreateInputField("MessageInput", panel.transform, "Enter detective message...", font, multiline: false);
            SetRect(view.messageInput.GetComponent<RectTransform>(), new Vector2(0f, 0f), new Vector2(0.80f, 0f), new Vector2(12f, 14f), new Vector2(-6f, 92f));

            view.sendButton = CreateButton("SendButton", panel.transform, "Send", BgButton, font, 18);
            SetRect(view.sendButton.GetComponent<RectTransform>(), new Vector2(0.80f, 0f), new Vector2(1f, 0f), new Vector2(4f, 14f), new Vector2(-12f, 92f));
        }

        private static void BuildRightInspectorColumn(Transform parent, InterrogationChatCanvasView view, TMP_FontAsset font)
        {
            GameObject panel = CreatePanel("RightInspectorColumn", parent, BgPanel);
            SetRect(panel.GetComponent<RectTransform>(), new Vector2(0.70f, 0f), new Vector2(1f, 1f), new Vector2(8f, 0f), Vector2.zero);

            TMP_Text header = CreateText("InspectorHeader", panel.transform, "Pipeline Inspector (Debug)", 18, font, TextPrimary, FontStyles.Bold);
            SetRect(header.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(12f, -38f), new Vector2(-12f, -8f));

            Transform scrollContent = CreateScrollView("InspectorScroll", panel.transform, Vector2.zero, Vector2.one, new Vector2(12f, 12f), new Vector2(-12f, -44f), out _);
            view.inspectorText = CreateText("InspectorText", scrollContent, "No interrogation turns executed yet.", 14, font, TextPrimary);
            view.inspectorText.textWrappingMode = TextWrappingModes.Normal;
        }

        private static GameObject CreateRect(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return go;
        }

        private static GameObject CreatePanel(string name, Transform parent, Color color)
        {
            GameObject go = CreateRect(name, parent);
            var img = go.AddComponent<UnityEngine.UI.Image>();
            img.color = color;
            return go;
        }

        private static Transform CreateVerticalStack(string name, Transform parent, float spacing, Vector2 offsetMin, Vector2 offsetMax)
        {
            GameObject go = CreateRect(name, parent);
            SetRect(go.GetComponent<RectTransform>(), Vector2.zero, Vector2.one, offsetMin, offsetMax);
            var vlg = go.AddComponent<UnityEngine.UI.VerticalLayoutGroup>();
            vlg.spacing = spacing;
            vlg.childControlWidth = true;
            vlg.childControlHeight = false;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;
            return go.transform;
        }

        private static GameObject CreateHorizontalRow(string name, Transform parent, float height)
        {
            GameObject go = CreateRect(name, parent);
            AddSized(go, height);
            var hlg = go.AddComponent<UnityEngine.UI.HorizontalLayoutGroup>();
            hlg.spacing = 6f;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = true;
            hlg.childForceExpandHeight = true;
            return go;
        }

        private static void AddSized(GameObject go, float preferredHeight)
        {
            var le = go.AddComponent<UnityEngine.UI.LayoutElement>();
            le.preferredHeight = preferredHeight;
            le.minHeight = preferredHeight;
        }

        private static void SetRect(RectTransform rt, Vector2 anchorMin, Vector2 anchorMax, Vector2 offsetMin, Vector2 offsetMax)
        {
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.offsetMin = offsetMin;
            rt.offsetMax = offsetMax;
        }

        private static TMP_Text CreateText(string name, Transform parent, string text, int size, TMP_FontAsset font, Color color, FontStyles style = FontStyles.Normal)
        {
            GameObject go = CreateRect(name, parent);
            var tmp = go.AddComponent<TextMeshProUGUI>();
            tmp.text = text;
            tmp.fontSize = size;
            tmp.color = color;
            tmp.fontStyle = style;
            tmp.richText = true;
            if (font != null) tmp.font = font;
            return tmp;
        }

        private static UnityEngine.UI.Button CreateButton(string name, Transform parent, string label, Color bg, TMP_FontAsset font, int size)
        {
            GameObject go = CreatePanel(name, parent, bg);
            var btn = go.AddComponent<UnityEngine.UI.Button>();
            TMP_Text txt = CreateText("Label", go.transform, label, size, font, TextPrimary, FontStyles.Bold);
            txt.alignment = TextAlignmentOptions.Center;
            SetRect(txt.rectTransform, Vector2.zero, Vector2.one, new Vector2(4f, 2f), new Vector2(-4f, -2f));
            return btn;
        }

        private static UnityEngine.UI.Toggle CreateToggle(string name, Transform parent, string label, TMP_FontAsset font)
        {
            GameObject go = CreateRect(name, parent);
            var toggle = go.AddComponent<UnityEngine.UI.Toggle>();
            GameObject box = CreatePanel("Box", go.transform, BgInput);
            SetRect(box.GetComponent<RectTransform>(), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, -12f), new Vector2(24f, 12f));
            GameObject check = CreatePanel("Check", box.transform, BgButton);
            SetRect(check.GetComponent<RectTransform>(), new Vector2(0.15f, 0.15f), new Vector2(0.85f, 0.85f), Vector2.zero, Vector2.zero);
            toggle.targetGraphic = box.GetComponent<UnityEngine.UI.Image>();
            toggle.graphic = check.GetComponent<UnityEngine.UI.Image>();
            TMP_Text txt = CreateText("Label", go.transform, label, 15, font, TextPrimary);
            txt.alignment = TextAlignmentOptions.MidlineLeft;
            SetRect(txt.rectTransform, Vector2.zero, Vector2.one, new Vector2(32f, 0f), Vector2.zero);
            return toggle;
        }

        private static TMP_InputField CreateInputField(string name, Transform parent, string placeholder, TMP_FontAsset font, bool multiline)
        {
            GameObject go = CreatePanel(name, parent, BgInput);
            GameObject viewport = CreateRect("Viewport", go.transform);
            SetRect(viewport.GetComponent<RectTransform>(), Vector2.zero, Vector2.one, new Vector2(8f, 4f), new Vector2(-8f, -4f));
            viewport.AddComponent<UnityEngine.UI.RectMask2D>();

            TMP_Text ph = CreateText("Placeholder", viewport.transform, placeholder, 15, font, new Color(0.55f, 0.6f, 0.68f, 1f), FontStyles.Italic);
            SetRect(ph.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);

            TMP_Text text = CreateText("Text", viewport.transform, string.Empty, 16, font, TextPrimary);
            SetRect(text.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);

            var input = go.AddComponent<TMP_InputField>();
            input.textViewport = viewport.GetComponent<RectTransform>();
            input.textComponent = text;
            input.placeholder = ph;
            input.lineType = multiline ? TMP_InputField.LineType.MultiLineNewline : TMP_InputField.LineType.SingleLine;
            if (font != null) input.fontAsset = font;
            return input;
        }

        private static TMP_Dropdown CreateDropdown(string name, Transform parent, TMP_FontAsset font)
        {
            GameObject go = CreatePanel(name, parent, BgCard);
            var dd = go.AddComponent<TMP_Dropdown>();

            TMP_Text caption = CreateText("Label", go.transform, "Select...", 15, font, TextPrimary);
            caption.alignment = TextAlignmentOptions.MidlineLeft;
            SetRect(caption.rectTransform, Vector2.zero, Vector2.one, new Vector2(10f, 2f), new Vector2(-28f, -2f));
            dd.captionText = caption;

            GameObject template = CreatePanel("Template", go.transform, BgInput);
            SetRect(template.GetComponent<RectTransform>(), new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, -180f), new Vector2(0f, 0f));
            var scroll = template.AddComponent<UnityEngine.UI.ScrollRect>();
            template.SetActive(false);

            GameObject viewport = CreateRect("Viewport", template.transform);
            SetRect(viewport.GetComponent<RectTransform>(), Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            viewport.AddComponent<UnityEngine.UI.RectMask2D>();

            GameObject content = CreateRect("Content", viewport.transform);
            SetRect(content.GetComponent<RectTransform>(), new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -32f), Vector2.zero);

            GameObject item = CreateRect("Item", content.transform);
            SetRect(item.GetComponent<RectTransform>(), new Vector2(0f, 0.5f), new Vector2(1f, 0.5f), new Vector2(0f, -16f), new Vector2(0f, 16f));
            var itemToggle = item.AddComponent<UnityEngine.UI.Toggle>();
            var itemBg = CreatePanel("ItemBg", item.transform, BgCard);
            SetRect(itemBg.GetComponent<RectTransform>(), Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            itemToggle.targetGraphic = itemBg.GetComponent<UnityEngine.UI.Image>();
            TMP_Text itemLabel = CreateText("ItemLabel", item.transform, "Option", 15, font, TextPrimary);
            itemLabel.alignment = TextAlignmentOptions.MidlineLeft;
            SetRect(itemLabel.rectTransform, Vector2.zero, Vector2.one, new Vector2(10f, 0f), new Vector2(-10f, 0f));

            scroll.viewport = viewport.GetComponent<RectTransform>();
            scroll.content = content.GetComponent<RectTransform>();
            dd.template = template.GetComponent<RectTransform>();
            dd.itemText = itemLabel;
            return dd;
        }

        private static Transform CreateScrollView(string name, Transform parent, Vector2 anchorMin, Vector2 anchorMax, Vector2 offsetMin, Vector2 offsetMax, out UnityEngine.UI.ScrollRect scroll)
        {
            GameObject go = CreatePanel(name, parent, BgInput);
            SetRect(go.GetComponent<RectTransform>(), anchorMin, anchorMax, offsetMin, offsetMax);
            scroll = go.AddComponent<UnityEngine.UI.ScrollRect>();
            scroll.horizontal = false;

            GameObject viewport = CreateRect("Viewport", go.transform);
            SetRect(viewport.GetComponent<RectTransform>(), Vector2.zero, Vector2.one, new Vector2(8f, 8f), new Vector2(-8f, -8f));
            viewport.AddComponent<UnityEngine.UI.RectMask2D>();

            GameObject content = CreateRect("Content", viewport.transform);
            RectTransform contentRt = content.GetComponent<RectTransform>();
            contentRt.anchorMin = new Vector2(0f, 1f);
            contentRt.anchorMax = new Vector2(1f, 1f);
            contentRt.pivot = new Vector2(0.5f, 1f);
            contentRt.offsetMin = Vector2.zero;
            contentRt.offsetMax = Vector2.zero;

            var vlg = content.AddComponent<UnityEngine.UI.VerticalLayoutGroup>();
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            var csf = content.AddComponent<UnityEngine.UI.ContentSizeFitter>();
            csf.verticalFit = UnityEngine.UI.ContentSizeFitter.FitMode.PreferredSize;

            scroll.viewport = viewport.GetComponent<RectTransform>();
            scroll.content = contentRt;
            return content.transform;
        }
    }
}
