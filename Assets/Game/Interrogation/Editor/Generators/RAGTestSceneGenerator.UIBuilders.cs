using PoliceInterrogation.UI;
using TMPro;
using UnityEngine;

namespace PoliceInterrogation.Editor
{
    public static partial class RAGTestSceneGenerator
    {
        private static readonly Color BgRoot = new Color(0.10f, 0.12f, 0.15f, 1f);
        private static readonly Color BgPanel = new Color(0.14f, 0.17f, 0.21f, 0.96f);
        private static readonly Color BgCard = new Color(0.18f, 0.22f, 0.27f, 1f);
        private static readonly Color BgInput = new Color(0.08f, 0.10f, 0.13f, 1f);
        private static readonly Color BgButton = new Color(0.22f, 0.42f, 0.66f, 1f);
        private static readonly Color BgSecondaryBtn = new Color(0.26f, 0.30f, 0.36f, 1f);
        private static readonly Color TextPrimary = new Color(0.93f, 0.95f, 0.98f, 1f);

        private static void BuildCanvasHierarchy(Transform canvasRoot, RAGTestCanvasView view, TMP_FontAsset font)
        {
            GameObject backdrop = CreatePanel("Backdrop", canvasRoot, BgRoot);
            StretchFull(backdrop.GetComponent<RectTransform>());

            // Header bar (top 72px)
            GameObject header = CreatePanel("HeaderPanel", backdrop.transform, BgPanel);
            RectTransform headerRt = header.GetComponent<RectTransform>();
            headerRt.anchorMin = new Vector2(0f, 1f);
            headerRt.anchorMax = new Vector2(1f, 1f);
            headerRt.pivot = new Vector2(0.5f, 1f);
            headerRt.offsetMin = new Vector2(16f, -84f);
            headerRt.offsetMax = new Vector2(-16f, -12f);

            view.statusText = CreateText("StatusText", header.transform, "RAG Test Ready", 20, font, TextPrimary, FontStyles.Bold);
            SetRect(view.statusText.rectTransform, new Vector2(0f, 0.45f), new Vector2(0.65f, 1f), new Vector2(14f, 0f), new Vector2(-8f, -4f));

            view.noteText = CreateText("NoteText", header.transform, string.Empty, 15, font, new Color(1f, 0.8f, 0.4f));
            SetRect(view.noteText.rectTransform, new Vector2(0f, 0f), new Vector2(0.65f, 0.48f), new Vector2(14f, 4f), new Vector2(-8f, 0f));

            view.liveEmbeddingsToggle = CreateToggle("LiveEmbeddingsToggle", header.transform, "Use Live BGE-M3", font);
            SetRect(view.liveEmbeddingsToggle.GetComponent<RectTransform>(), new Vector2(0.66f, 0.15f), new Vector2(0.84f, 0.85f), Vector2.zero, Vector2.zero);

            view.rebuildIndexButton = CreateButton("RebuildIndexButton", header.transform, "Rebuild Index", BgButton, font, 18);
            SetRect(view.rebuildIndexButton.GetComponent<RectTransform>(), new Vector2(0.85f, 0.15f), new Vector2(0.99f, 0.85f), Vector2.zero, Vector2.zero);

            // Body container
            GameObject body = CreateRectObject("BodyContainer", backdrop.transform);
            RectTransform bodyRt = body.GetComponent<RectTransform>();
            bodyRt.anchorMin = new Vector2(0f, 0f);
            bodyRt.anchorMax = new Vector2(1f, 1f);
            bodyRt.offsetMin = new Vector2(16f, 16f);
            bodyRt.offsetMax = new Vector2(-16f, -96f);

            BuildLeftStatePanel(body.transform, view, font);
            BuildRightQueryPanel(body.transform, view, font);
        }

        private static void BuildLeftStatePanel(Transform parent, RAGTestCanvasView view, TMP_FontAsset font)
        {
            GameObject leftPanel = CreatePanel("LeftStatePanel", parent, BgPanel);
            SetRect(leftPanel.GetComponent<RectTransform>(), new Vector2(0f, 0f), new Vector2(0.37f, 1f), Vector2.zero, new Vector2(-8f, 0f));

            Transform content = CreateScrollView("StateScrollView", leftPanel.transform, Vector2.zero, Vector2.one, new Vector2(8f, 8f), new Vector2(-8f, -8f), out _);

            TMP_Text header = CreateText("StateHeader", content, "1. Runtime State Simulator", 20, font, TextPrimary, FontStyles.Bold);
            AddLayoutElement(header.gameObject, 32f);

            view.npcDropdown = CreateDropdown("NPCDropdown", content, font);
            AddLayoutElement(view.npcDropdown.gameObject, 38f);

            view.fearValueText = CreateText("FearLabel", content, "Fear: 0", 16, font, TextPrimary);
            AddLayoutElement(view.fearValueText.gameObject, 24f);
            view.fearSlider = CreateSlider("FearSlider", content);
            AddLayoutElement(view.fearSlider.gameObject, 28f);

            view.trustValueText = CreateText("TrustLabel", content, "Trust: 0", 16, font, TextPrimary);
            AddLayoutElement(view.trustValueText.gameObject, 24f);
            view.trustSlider = CreateSlider("TrustSlider", content);
            AddLayoutElement(view.trustSlider.gameObject, 28f);

            // Save & Currency row
            GameObject saveRow = CreateHorizontalRow("SaveRow", content, 36f);
            view.saveIdText = CreateText("SaveIdText", saveRow.transform, "Save: SAVE_A", 16, font, TextPrimary);
            view.saveAButton = CreateButton("SaveAButton", saveRow.transform, "SAVE_A", BgSecondaryBtn, font, 15);
            view.saveBButton = CreateButton("SaveBButton", saveRow.transform, "SAVE_B", BgSecondaryBtn, font, 15);

            GameObject curRow = CreateHorizontalRow("CurrencyRow", content, 36f);
            view.currencyText = CreateText("CurrencyText", curRow.transform, "Currency: 500$", 16, font, TextPrimary);
            view.addCurrencyButton = CreateButton("AddCurrencyButton", curRow.transform, "+200$", BgSecondaryBtn, font, 15);
            view.resetStateButton = CreateButton("ResetStateButton", curRow.transform, "Reset State", new Color(0.55f, 0.25f, 0.25f, 1f), font, 15);

            // Fact toggles
            view.f007DiscoveredToggle = CreateToggle("F007Toggle", content, "F007 Discovered (Safe Exists)", font);
            AddLayoutElement(view.f007DiscoveredToggle.gameObject, 28f);
            view.f010DiscoveredToggle = CreateToggle("F010Toggle", content, "F010 Discovered (Affair)", font);
            AddLayoutElement(view.f010DiscoveredToggle.gameObject, 28f);

            // Evidence list
            TMP_Text evTitle = CreateText("EvidenceSectionTitle", content, "Evidence (Owned / Present / Analyze)", 17, font, TextPrimary, FontStyles.Bold);
            AddLayoutElement(evTitle.gameObject, 28f);
            GameObject evContainer = CreateVerticalContainer("EvidenceListContent", content, 4f);
            view.evidenceListContent = evContainer.transform;
            view.evidenceRowTemplate = CreateEvidenceRowTemplate(evContainer.transform, font);

            // Deals list
            TMP_Text dealTitle = CreateText("DealsSectionTitle", content, "Deals", 17, font, TextPrimary, FontStyles.Bold);
            AddLayoutElement(dealTitle.gameObject, 28f);
            GameObject dealContainer = CreateVerticalContainer("DealsListContent", content, 4f);
            view.dealsListContent = dealContainer.transform;
            view.dealRowTemplate = CreateDealRowTemplate(dealContainer.transform, font);

            // Runtime Memory injection
            TMP_Text memTitle = CreateText("MemoryTitle", content, "Add Runtime Memory", 17, font, TextPrimary, FontStyles.Bold);
            AddLayoutElement(memTitle.gameObject, 28f);
            view.memoryInput = CreateInputField("MemoryInput", content, "Player promised to protect the accountant's family.", font);
            AddLayoutElement(view.memoryInput.gameObject, 38f);
            view.addMemoryButton = CreateButton("AddMemoryButton", content, "Insert Memory into VectorStore", BgButton, font, 16);
            AddLayoutElement(view.addMemoryButton.gameObject, 38f);
        }

        private static void BuildRightQueryPanel(Transform parent, RAGTestCanvasView view, TMP_FontAsset font)
        {
            GameObject rightPanel = CreatePanel("RightQueryPanel", parent, BgPanel);
            SetRect(rightPanel.GetComponent<RectTransform>(), new Vector2(0.37f, 0f), new Vector2(1f, 1f), new Vector2(8f, 0f), Vector2.zero);

            // Query input bar
            GameObject queryBar = CreateRectObject("QueryBar", rightPanel.transform);
            SetRect(queryBar.GetComponent<RectTransform>(), new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(12f, -104f), new Vector2(-12f, -12f));

            view.queryInput = CreateInputField("QueryInput", queryBar.transform, "Where does the boss keep documents?", font);
            SetRect(view.queryInput.GetComponent<RectTransform>(), new Vector2(0f, 0.52f), new Vector2(0.60f, 1f), Vector2.zero, new Vector2(-6f, 0f));

            view.hintsInput = CreateInputField("HintsInput", queryBar.transform, "Keyword hints (e.g., safe)", font);
            view.hintsInput.text = string.Empty;
            SetRect(view.hintsInput.GetComponent<RectTransform>(), new Vector2(0.60f, 0.52f), new Vector2(0.84f, 1f), new Vector2(4f, 0f), new Vector2(-6f, 0f));

            view.runQueryButton = CreateButton("RunQueryButton", queryBar.transform, "Run Hybrid RAG", BgButton, font, 18);
            SetRect(view.runQueryButton.GetComponent<RectTransform>(), new Vector2(0.84f, 0.52f), new Vector2(1f, 1f), new Vector2(4f, 0f), Vector2.zero);

            // Preset buttons row
            GameObject presetRow = CreateHorizontalRow("PresetRow", queryBar.transform, 38f);
            SetRect(presetRow.GetComponent<RectTransform>(), new Vector2(0f, 0f), new Vector2(1f, 0.44f), Vector2.zero, Vector2.zero);
            view.presetSafeButton = CreateButton("PresetSafe", presetRow.transform, "Where is the safe?", BgSecondaryBtn, font, 15);
            view.presetPasswordButton = CreateButton("PresetPassword", presetRow.transform, "Safe password?", BgSecondaryBtn, font, 15);
            view.presetCameraButton = CreateButton("PresetCamera", presetRow.transform, "Warehouse CCTV?", BgSecondaryBtn, font, 15);
            view.presetTransactionButton = CreateButton("PresetTransaction", presetRow.transform, "Final transaction?", BgSecondaryBtn, font, 15);

            // 3 Output ScrollViews
            GameObject outputs = CreateRectObject("OutputsArea", rightPanel.transform);
            SetRect(outputs.GetComponent<RectTransform>(), new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(12f, 12f), new Vector2(-12f, -112f));

            view.preGateText = CreateLabeledOutputScrollView("PreGateSection", outputs.transform, "2. Pre-Gate Hybrid RRF Candidates", new Vector2(0f, 0.67f), new Vector2(1f, 1f), font);
            view.postGateText = CreateLabeledOutputScrollView("PostGateSection", outputs.transform, "3. Post-Gate DisclosureEngine Result (Allowed / Denied)", new Vector2(0f, 0.33f), new Vector2(1f, 0.66f), font);
            view.actorJsonText = CreateLabeledOutputScrollView("ActorJsonSection", outputs.transform, "4. Filtered ActorContext JSON (Sent to Qwen 7B)", new Vector2(0f, 0f), new Vector2(1f, 0.32f), font);
        }

        private static TMP_Text CreateLabeledOutputScrollView(
            string name,
            Transform parent,
            string title,
            Vector2 anchorMin,
            Vector2 anchorMax,
            TMP_FontAsset font)
        {
            GameObject box = CreatePanel(name, parent, BgCard);
            SetRect(box.GetComponent<RectTransform>(), anchorMin, anchorMax, new Vector2(0f, 4f), new Vector2(0f, -4f));

            TMP_Text hdr = CreateText(name + "_Title", box.transform, title, 16, font, new Color(0.65f, 0.85f, 1f), FontStyles.Bold);
            SetRect(hdr.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(10f, -28f), new Vector2(-10f, -2f));

            Transform content = CreateScrollView(name + "_Scroll", box.transform, Vector2.zero, Vector2.one, new Vector2(8f, 6f), new Vector2(-8f, -30f), out _);
            TMP_Text bodyText = CreateText(name + "_Text", content, "(No query run yet)", 15, font, TextPrimary);
            bodyText.textWrappingMode = TextWrappingModes.Normal;
            bodyText.richText = true;
            return bodyText;
        }

        private static RAGTestEvidenceRowUI CreateEvidenceRowTemplate(Transform parent, TMP_FontAsset font)
        {
            GameObject rowGo = CreatePanel("EvidenceRowTemplate", parent, BgCard);
            AddLayoutElement(rowGo, 36f);
            var hlg = rowGo.AddComponent<UnityEngine.UI.HorizontalLayoutGroup>();
            hlg.spacing = 6f;
            hlg.padding = new RectOffset(6, 6, 4, 4);
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;

            UnityEngine.UI.Toggle tog = CreateToggle("OwnedToggle", rowGo.transform, string.Empty, font);
            AddLayoutElement(tog.gameObject, 28f, 28f);

            TMP_Text lbl = CreateText("Label", rowGo.transform, "E001", 14, font, TextPrimary);
            AddLayoutElement(lbl.gameObject, 28f, flexibleWidth: 1f);

            UnityEngine.UI.Button presentBtn = CreateButton("PresentBtn", rowGo.transform, "Present", BgSecondaryBtn, font, 13);
            AddLayoutElement(presentBtn.gameObject, 28f, 82f);

            UnityEngine.UI.Button analyzeBtn = CreateButton("AnalyzeBtn", rowGo.transform, "Analyze", BgButton, font, 13);
            AddLayoutElement(analyzeBtn.gameObject, 28f, 76f);

            var row = rowGo.AddComponent<RAGTestEvidenceRowUI>();
            row.ownedToggle = tog;
            row.labelText = lbl;
            row.presentButton = presentBtn;
            row.presentButtonText = presentBtn.GetComponentInChildren<TMP_Text>();
            row.analyzeButton = analyzeBtn;
            row.analyzeButtonText = analyzeBtn.GetComponentInChildren<TMP_Text>();
            return row;
        }

        private static RAGTestDealRowUI CreateDealRowTemplate(Transform parent, TMP_FontAsset font)
        {
            GameObject rowGo = CreatePanel("DealRowTemplate", parent, BgCard);
            AddLayoutElement(rowGo, 34f);
            var hlg = rowGo.AddComponent<UnityEngine.UI.HorizontalLayoutGroup>();
            hlg.spacing = 6f;
            hlg.padding = new RectOffset(6, 6, 3, 3);
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;

            TMP_Text lbl = CreateText("StatusLabel", rowGo.transform, "D001 [Available]", 14, font, TextPrimary);
            AddLayoutElement(lbl.gameObject, 26f, flexibleWidth: 1f);

            UnityEngine.UI.Button accBtn = CreateButton("AcceptBtn", rowGo.transform, "Accept", BgSecondaryBtn, font, 13);
            AddLayoutElement(accBtn.gameObject, 26f, 72f);

            UnityEngine.UI.Button fulBtn = CreateButton("FulfillBtn", rowGo.transform, "Fulfill", BgButton, font, 13);
            AddLayoutElement(fulBtn.gameObject, 26f, 72f);

            var row = rowGo.AddComponent<RAGTestDealRowUI>();
            row.statusText = lbl;
            row.acceptButton = accBtn;
            row.fulfillButton = fulBtn;
            return row;
        }

        private static Transform CreateScrollView(
            string name,
            Transform parent,
            Vector2 anchorMin,
            Vector2 anchorMax,
            Vector2 offsetMin,
            Vector2 offsetMax,
            out UnityEngine.UI.ScrollRect scrollRect)
        {
            GameObject sv = CreateRectObject(name, parent);
            SetRect(sv.GetComponent<RectTransform>(), anchorMin, anchorMax, offsetMin, offsetMax);
            scrollRect = sv.AddComponent<UnityEngine.UI.ScrollRect>();
            scrollRect.horizontal = false;
            scrollRect.vertical = true;
            scrollRect.scrollSensitivity = 28f;

            GameObject viewport = CreatePanel("Viewport", sv.transform, new Color(1f, 1f, 1f, 0.01f));
            StretchFull(viewport.GetComponent<RectTransform>());
            var mask = viewport.AddComponent<UnityEngine.UI.Mask>();
            mask.showMaskGraphic = false;

            GameObject content = CreateRectObject("Content", viewport.transform);
            RectTransform cRt = content.GetComponent<RectTransform>();
            cRt.anchorMin = new Vector2(0f, 1f);
            cRt.anchorMax = new Vector2(1f, 1f);
            cRt.pivot = new Vector2(0.5f, 1f);
            cRt.sizeDelta = Vector2.zero;

            var vlg = content.AddComponent<UnityEngine.UI.VerticalLayoutGroup>();
            vlg.spacing = 6f;
            vlg.padding = new RectOffset(6, 6, 6, 6);
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            var csf = content.AddComponent<UnityEngine.UI.ContentSizeFitter>();
            csf.horizontalFit = UnityEngine.UI.ContentSizeFitter.FitMode.Unconstrained;
            csf.verticalFit = UnityEngine.UI.ContentSizeFitter.FitMode.PreferredSize;

            scrollRect.viewport = viewport.GetComponent<RectTransform>();
            scrollRect.content = cRt;
            return content.transform;
        }

        private static GameObject CreateVerticalContainer(string name, Transform parent, float spacing)
        {
            GameObject go = CreateRectObject(name, parent);
            var vlg = go.AddComponent<UnityEngine.UI.VerticalLayoutGroup>();
            vlg.spacing = spacing;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;
            return go;
        }

        private static GameObject CreateHorizontalRow(string name, Transform parent, float height)
        {
            GameObject go = CreateRectObject(name, parent);
            AddLayoutElement(go, height);
            var hlg = go.AddComponent<UnityEngine.UI.HorizontalLayoutGroup>();
            hlg.spacing = 6f;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = true;
            hlg.childForceExpandHeight = true;
            return go;
        }

        private static GameObject CreateRectObject(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return go;
        }

        private static GameObject CreatePanel(string name, Transform parent, Color color)
        {
            GameObject go = CreateRectObject(name, parent);
            var img = go.AddComponent<UnityEngine.UI.Image>();
            img.color = color;
            return go;
        }

        private static TMP_Text CreateText(
            string name,
            Transform parent,
            string text,
            float size,
            TMP_FontAsset font,
            Color color,
            FontStyles style = FontStyles.Normal)
        {
            GameObject go = CreateRectObject(name, parent);
            var tmp = go.AddComponent<TextMeshProUGUI>();
            if (font != null) tmp.font = font;
            tmp.text = text;
            tmp.fontSize = size;
            tmp.color = color;
            tmp.fontStyle = style;
            tmp.alignment = TextAlignmentOptions.MidlineLeft;
            return tmp;
        }

        private static UnityEngine.UI.Button CreateButton(
            string name,
            Transform parent,
            string label,
            Color bgColor,
            TMP_FontAsset font,
            float fontSize)
        {
            GameObject go = CreatePanel(name, parent, bgColor);
            var btn = go.AddComponent<UnityEngine.UI.Button>();
            TMP_Text txt = CreateText("Text", go.transform, label, fontSize, font, TextPrimary, FontStyles.Bold);
            txt.alignment = TextAlignmentOptions.Center;
            StretchFull(txt.rectTransform);
            return btn;
        }

        private static UnityEngine.UI.Toggle CreateToggle(string name, Transform parent, string label, TMP_FontAsset font)
        {
            GameObject root = CreateRectObject(name, parent);
            var toggle = root.AddComponent<UnityEngine.UI.Toggle>();

            GameObject bg = CreatePanel("Background", root.transform, BgInput);
            SetRect(bg.GetComponent<RectTransform>(), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(2f, -11f), new Vector2(24f, 11f));

            GameObject check = CreatePanel("Checkmark", bg.transform, new Color(0.35f, 0.85f, 0.55f, 1f));
            SetRect(check.GetComponent<RectTransform>(), Vector2.zero, Vector2.one, new Vector2(4f, 4f), new Vector2(-4f, -4f));

            toggle.targetGraphic = bg.GetComponent<UnityEngine.UI.Image>();
            toggle.graphic = check.GetComponent<UnityEngine.UI.Image>();

            if (!string.IsNullOrEmpty(label))
            {
                TMP_Text lbl = CreateText("Label", root.transform, label, 15, font, TextPrimary);
                SetRect(lbl.rectTransform, Vector2.zero, Vector2.one, new Vector2(30f, 0f), Vector2.zero);
            }
            return toggle;
        }

        private static UnityEngine.UI.Slider CreateSlider(string name, Transform parent)
        {
            GameObject root = CreateRectObject(name, parent);
            var slider = root.AddComponent<UnityEngine.UI.Slider>();

            GameObject bg = CreatePanel("Background", root.transform, BgInput);
            SetRect(bg.GetComponent<RectTransform>(), new Vector2(0f, 0.25f), new Vector2(1f, 0.75f), Vector2.zero, Vector2.zero);

            GameObject fillArea = CreateRectObject("Fill Area", root.transform);
            StretchFull(fillArea.GetComponent<RectTransform>());
            GameObject fill = CreatePanel("Fill", fillArea.transform, BgButton);
            StretchFull(fill.GetComponent<RectTransform>());

            GameObject handleArea = CreateRectObject("Handle Slide Area", root.transform);
            StretchFull(handleArea.GetComponent<RectTransform>());
            GameObject handle = CreatePanel("Handle", handleArea.transform, Color.white);
            SetRect(handle.GetComponent<RectTransform>(), new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(-8f, 0f), new Vector2(8f, 0f));

            slider.fillRect = fill.GetComponent<RectTransform>();
            slider.handleRect = handle.GetComponent<RectTransform>();
            slider.targetGraphic = handle.GetComponent<UnityEngine.UI.Image>();
            return slider;
        }

        private static TMP_InputField CreateInputField(string name, Transform parent, string initialText, TMP_FontAsset font)
        {
            GameObject root = CreatePanel(name, parent, BgInput);
            var input = root.AddComponent<TMP_InputField>();

            GameObject textArea = CreateRectObject("Text Area", root.transform);
            SetRect(textArea.GetComponent<RectTransform>(), Vector2.zero, Vector2.one, new Vector2(8f, 4f), new Vector2(-8f, -4f));
            textArea.AddComponent<UnityEngine.UI.RectMask2D>();

            TMP_Text placeholder = CreateText("Placeholder", textArea.transform, initialText, 15, font, new Color(0.55f, 0.6f, 0.68f, 0.75f));
            StretchFull(placeholder.rectTransform);
            TMP_Text textComp = CreateText("Text", textArea.transform, string.Empty, 15, font, TextPrimary);
            StretchFull(textComp.rectTransform);

            input.textViewport = textArea.GetComponent<RectTransform>();
            input.textComponent = textComp;
            input.placeholder = placeholder;
            input.text = initialText;
            return input;
        }

        private static TMP_Dropdown CreateDropdown(string name, Transform parent, TMP_FontAsset font)
        {
            GameObject root = CreatePanel(name, parent, BgInput);
            var dropdown = root.AddComponent<TMP_Dropdown>();

            TMP_Text caption = CreateText("Label", root.transform, "Select NPC", 16, font, TextPrimary);
            SetRect(caption.rectTransform, Vector2.zero, Vector2.one, new Vector2(10f, 2f), new Vector2(-28f, -2f));

            GameObject template = CreatePanel("Template", root.transform, BgCard);
            RectTransform tRt = template.GetComponent<RectTransform>();
            tRt.anchorMin = new Vector2(0f, 0f);
            tRt.anchorMax = new Vector2(1f, 0f);
            tRt.pivot = new Vector2(0.5f, 1f);
            tRt.sizeDelta = new Vector2(0f, 180f);
            var sr = template.AddComponent<UnityEngine.UI.ScrollRect>();

            GameObject viewport = CreatePanel("Viewport", template.transform, new Color(1f, 1f, 1f, 0.01f));
            StretchFull(viewport.GetComponent<RectTransform>());
            viewport.AddComponent<UnityEngine.UI.Mask>().showMaskGraphic = false;

            GameObject content = CreateRectObject("Content", viewport.transform);
            RectTransform cRt = content.GetComponent<RectTransform>();
            cRt.anchorMin = new Vector2(0f, 1f);
            cRt.anchorMax = new Vector2(1f, 1f);
            cRt.pivot = new Vector2(0.5f, 1f);
            cRt.sizeDelta = new Vector2(0f, 32f);

            GameObject item = CreateRectObject("Item", content.transform);
            SetRect(item.GetComponent<RectTransform>(), new Vector2(0f, 0.5f), new Vector2(1f, 0.5f), new Vector2(0f, -16f), new Vector2(0f, 16f));
            var itemToggle = item.AddComponent<UnityEngine.UI.Toggle>();
            GameObject itemBg = CreatePanel("Item Background", item.transform, BgSecondaryBtn);
            StretchFull(itemBg.GetComponent<RectTransform>());
            TMP_Text itemLabel = CreateText("Item Label", item.transform, "Option", 15, font, TextPrimary);
            SetRect(itemLabel.rectTransform, Vector2.zero, Vector2.one, new Vector2(10f, 0f), new Vector2(-10f, 0f));
            itemToggle.targetGraphic = itemBg.GetComponent<UnityEngine.UI.Image>();

            sr.viewport = viewport.GetComponent<RectTransform>();
            sr.content = cRt;
            dropdown.template = tRt;
            dropdown.captionText = caption;
            dropdown.itemText = itemLabel;
            template.SetActive(false);
            return dropdown;
        }

        private static void AddLayoutElement(GameObject go, float minHeight, float minWidth = -1f, float flexibleWidth = -1f)
        {
            var le = go.AddComponent<UnityEngine.UI.LayoutElement>();
            le.minHeight = minHeight;
            le.preferredHeight = minHeight;
            if (minWidth > 0f) { le.minWidth = minWidth; le.preferredWidth = minWidth; }
            if (flexibleWidth >= 0f) le.flexibleWidth = flexibleWidth;
        }

        private static void StretchFull(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
        }

        private static void SetRect(RectTransform rt, Vector2 anchorMin, Vector2 anchorMax, Vector2 offsetMin, Vector2 offsetMax)
        {
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.offsetMin = offsetMin;
            rt.offsetMax = offsetMax;
        }
    }
}
