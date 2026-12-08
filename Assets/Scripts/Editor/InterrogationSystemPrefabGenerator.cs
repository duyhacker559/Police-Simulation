using System.IO;
using PoliceInterrogation;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class InterrogationSystemPrefabGenerator
{
    public const string PrefabFolder = "Assets/Game/Interrogation/Prefabs";
    public const string PrefabPath = PrefabFolder + "/InterrogationSystem.prefab";
    public const string EvidencePrefabPath = PrefabFolder + "/CaseEvidenceItem.prefab";
    public const string GameScenePath = "Assets/Scence/Game.unity";
    private const string Case001AssetPath = "Assets/Game/Interrogation/GameData/Cases/CASE_001/Case001.asset";
    private const string AISettingsAssetPath = "Assets/Game/Interrogation/GameData/AISettings.asset";
    private const string NpcResourcesFolder = "Assets/Resources/Add/Npc";
    private const string DemoNpcAssetPath = NpcResourcesFolder + "/DemoNpc.asset";
    private const string EvidenceSpritePath = "Assets/Sprites/Effect/Proof.png";
    private const string FontAssetPath = "Assets/Resources/Fonts/VietnameseArial SDF.asset";

    private static readonly Color BgWindow = new Color(0.10f, 0.12f, 0.16f, 0.94f);
    private static readonly Color BgHeader = new Color(0.14f, 0.18f, 0.24f, 1f);
    private static readonly Color BgInput = new Color(0.07f, 0.09f, 0.12f, 1f);
    private static readonly Color BgButton = new Color(0.22f, 0.44f, 0.68f, 1f);
    private static readonly Color BgSecondary = new Color(0.25f, 0.29f, 0.36f, 1f);
    private static readonly Color BgDanger = new Color(0.58f, 0.22f, 0.22f, 1f);
    private static readonly Color TextPrimary = new Color(0.94f, 0.96f, 0.99f, 1f);

    [MenuItem("Tools/Interrogation/Create Case 001 NpcData Assets")]
    public static void CreateCase001NpcDataAssetsMenu()
    {
        int createdOrUpdated = CreateCase001NpcDataAssets();
        Debug.Log($"[Interrogation] Created/Updated {createdOrUpdated} Case 001 NpcData assets in '{NpcResourcesFolder}'.");
    }

    [MenuItem("Tools/Interrogation/Create InterrogationSystem Prefab")]
    public static GameObject CreatePrefabMenu()
    {
        return CreateOrUpdatePrefab();
    }

    [MenuItem("Tools/Interrogation/Install InterrogationSystem In Game Scene")]
    public static void InstallInGameSceneMenu()
    {
        GameObject prefab = CreateOrUpdatePrefab();
        if (prefab == null) return;

        if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
        {
            return;
        }

        Scene scene = EditorSceneManager.OpenScene(GameScenePath, OpenSceneMode.Single);
        var existing = Object.FindFirstObjectByType<InterrogationSessionRunner>(FindObjectsInactive.Include);
        if (existing == null)
        {
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
            instance.name = "InterrogationSystem";
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log("[Interrogation] Installed InterrogationSystem.prefab into Assets/Scence/Game.unity.", instance);
        }
        else
        {
            Debug.Log("[Interrogation] InterrogationSystem already exists in Assets/Scence/Game.unity.", existing.gameObject);
        }
    }

    public static int CreateCase001NpcDataAssets()
    {
        if (!AssetDatabase.IsValidFolder(NpcResourcesFolder))
        {
            Directory.CreateDirectory(NpcResourcesFolder);
            AssetDatabase.Refresh();
        }

        NpcData template = AssetDatabase.LoadAssetAtPath<NpcData>(DemoNpcAssetPath);
        var specs = new (string id, string displayName)[]
        {
            ("NPC_INFORMANT", "Street Informant"),
            ("NPC_DEALER", "Dealer"),
            ("NPC_GUARD", "Warehouse Guard"),
            ("NPC_ACCOUNTANT", "Accountant"),
            ("NPC_WIFE", "Boss's Wife"),
            ("NPC_BODYGUARD", "Bodyguard")
        };

        int count = 0;
        for (int i = 0; i < specs.Length; i++)
        {
            string id = specs[i].id;
            string title = specs[i].displayName;
            string assetPath = $"{NpcResourcesFolder}/{id}.asset";

            NpcData npcData = AssetDatabase.LoadAssetAtPath<NpcData>(assetPath);
            if (npcData == null)
            {
                npcData = ScriptableObject.CreateInstance<NpcData>();
                if (template != null) EditorUtility.CopySerialized(template, npcData);
                AssetDatabase.CreateAsset(npcData, assetPath);
            }

            npcData.ID = id;
            npcData.displayName = title;
            npcData.interrogationProfileId = id;
            npcData.baseWeight = 0f; // Never randomly spawned by ambient street NpcSpawner
            npcData.speed = 0f;      // Stationary at designated test spawn point
            npcData.wanderRadius = 0f;
            if (template != null && string.IsNullOrEmpty(npcData.path)) npcData.path = template.path;

            EditorUtility.SetDirty(npcData);
            count++;
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        return count;
    }

    public static GameObject CreateOrUpdateEvidencePrefab()
    {
        if (!AssetDatabase.IsValidFolder(PrefabFolder))
        {
            Directory.CreateDirectory(PrefabFolder);
            AssetDatabase.Refresh();
        }

        Sprite proofSprite = AssetDatabase.LoadAssetAtPath<Sprite>(EvidenceSpritePath);
        TMP_FontAsset font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontAssetPath);

        var go = new GameObject("CaseEvidenceItem");
        try
        {
            go.AddComponent<Fusion.NetworkObject>();
            var item = go.AddComponent<EvidenceItem>();
            item.interactRange = 2f;

            var sr = go.AddComponent<SpriteRenderer>();
            if (proofSprite != null) sr.sprite = proofSprite;
            sr.color = new Color(1f, 0.9f, 0.35f, 1f);
            sr.sortingOrder = 5;

            var col = go.AddComponent<CircleCollider2D>();
            col.isTrigger = true;
            col.radius = 0.6f;

            var labelGo = new GameObject("Label");
            labelGo.transform.SetParent(go.transform, false);
            labelGo.transform.localPosition = new Vector3(0f, 0.7f, 0f);
            var tmp = labelGo.AddComponent<TextMeshPro>();
            tmp.text = "Evidence";
            tmp.fontSize = 3f;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.color = Color.yellow;
            if (font != null) tmp.font = font;
            tmp.GetComponent<MeshRenderer>().sortingOrder = 6;

            GameObject saved = PrefabUtility.SaveAsPrefabAsset(go, EvidencePrefabPath);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            AssetDatabase.ImportAsset("Assets/Photon/Fusion/Resources/NetworkProjectConfig.fusion", ImportAssetOptions.ForceUpdate);
            return saved;
        }
        finally
        {
            Object.DestroyImmediate(go);
        }
    }

    public static GameObject CreateOrUpdatePrefab()
    {
        CreateCase001NpcDataAssets();
        GameObject evidencePrefab = CreateOrUpdateEvidencePrefab();

        if (!AssetDatabase.IsValidFolder(PrefabFolder))
        {
            Directory.CreateDirectory(PrefabFolder);
            AssetDatabase.Refresh();
        }

        TMP_FontAsset font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontAssetPath);

        var root = new GameObject("InterrogationSystem");
        try
        {
            var runner = root.AddComponent<InterrogationSessionRunner>();
            runner.useLiveLlm = true;
            runner.useLiveEmbeddings = true;
            runner.fallbackToKeywordIfOffline = true;

            // Assign CaseDefinitionSO & AISettingsSO via SerializedObject to avoid Game namespace collision in Assembly-CSharp-Editor
            var so = new SerializedObject(runner);
            so.FindProperty("caseDefinition").objectReferenceValue = AssetDatabase.LoadMainAssetAtPath(Case001AssetPath);
            so.FindProperty("aiSettings").objectReferenceValue = AssetDatabase.LoadMainAssetAtPath(AISettingsAssetPath);
            so.ApplyModifiedPropertiesWithoutUndo();

            var bridge = root.AddComponent<InterrogationGameBridge>();
            var soBridge = new SerializedObject(bridge);
            soBridge.FindProperty("runner").objectReferenceValue = runner;
            soBridge.FindProperty("evidencePrefab").objectReferenceValue = evidencePrefab;
            soBridge.ApplyModifiedPropertiesWithoutUndo();

            var ui = root.AddComponent<InterrogationGameCanvasUI>();

            // Child Canvas (independent from PlayerUI.prefab)
            var canvasGo = new GameObject("InterrogationCanvas");
            canvasGo.transform.SetParent(root.transform, false);
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 50;

            var scaler = canvasGo.AddComponent<UnityEngine.UI.CanvasScaler>();
            scaler.uiScaleMode = UnityEngine.UI.CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            canvasGo.AddComponent<UnityEngine.UI.GraphicRaycaster>();

            BuildOverlayWindow(canvasGo.transform, ui, font);

        // Unobtrusive quick-spawn test button at top-right corner
        ui.quickSpawnNpcsButton = CreateButton("QuickSpawnCaseNpcsButton", canvasGo.transform, "Spawn All NPC & Evidence (F9)", BgButton, font, 14);
        RectTransform spRt = ui.quickSpawnNpcsButton.GetComponent<RectTransform>();
        spRt.anchorMin = new Vector2(1f, 1f);
        spRt.anchorMax = new Vector2(1f, 1f);
        spRt.pivot = new Vector2(1f, 1f);
        spRt.offsetMin = new Vector2(-280f, -54f);
        spRt.offsetMax = new Vector2(-16f, -14f);

            GameObject savedPrefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Debug.Log($"[Interrogation] Created/Updated prefab at '{PrefabPath}'. Drag it into Game.unity or use Tools/Interrogation/Install InterrogationSystem In Game Scene.", savedPrefab);
            return savedPrefab;
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    private static void BuildOverlayWindow(Transform canvasRoot, InterrogationGameCanvasUI ui, TMP_FontAsset font)
    {
        // Compact centered-bottom window leaving surrounding world visible
        GameObject panel = CreatePanel("InterrogationWindow", canvasRoot, BgWindow);
        RectTransform panelRt = panel.GetComponent<RectTransform>();
        SetRect(panelRt, new Vector2(0.18f, 0.06f), new Vector2(0.82f, 0.62f), Vector2.zero, Vector2.zero);
        ui.panelRoot = panel;

        // Header bar
        GameObject header = CreatePanel("Header", panel.transform, BgHeader);
        SetRect(header.GetComponent<RectTransform>(), new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -66f), Vector2.zero);

        ui.titleText = CreateText("TitleText", header.transform, "Interrogation", 22, font, TextPrimary, FontStyles.Bold);
        SetRect(ui.titleText.rectTransform, new Vector2(0f, 0.45f), new Vector2(0.45f, 1f), new Vector2(16f, 0f), new Vector2(-8f, -4f));

        ui.modeBadgeText = CreateText("ModeBadgeText", header.transform, "[Street Citizen]", 15, font, new Color(0.55f, 0.85f, 1f), FontStyles.Bold);
        SetRect(ui.modeBadgeText.rectTransform, new Vector2(0.45f, 0.45f), new Vector2(0.88f, 1f), new Vector2(4f, 0f), new Vector2(-8f, -4f));

        ui.statsText = CreateText("StatsText", header.transform, "Cash: $0  |  Strategy: -", 15, font, new Color(0.95f, 0.88f, 0.65f));
        SetRect(ui.statsText.rectTransform, new Vector2(0f, 0f), new Vector2(0.88f, 0.46f), new Vector2(16f, 4f), new Vector2(-8f, 0f));

        ui.closeButton = CreateButton("CloseButton", header.transform, "X", BgDanger, font, 18);
        SetRect(ui.closeButton.GetComponent<RectTransform>(), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-50f, -20f), new Vector2(-12f, 20f));

        // AI Controls strip (Evidence + Deal Price + Deal Status)
        GameObject aiBar = CreatePanel("AIControlsBar", panel.transform, BgHeader);
        SetRect(aiBar.GetComponent<RectTransform>(), new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(12f, -114f), new Vector2(-12f, -72f));
        ui.aiControlsBar = aiBar;

        ui.evidenceDropdown = CreateDropdown("EvidenceDropdown", aiBar.transform, font);
        SetRect(ui.evidenceDropdown.GetComponent<RectTransform>(), new Vector2(0f, 0.08f), new Vector2(0.38f, 0.92f), new Vector2(6f, 0f), new Vector2(-4f, 0f));

        ui.priceInput = CreateInputField("PriceInput", aiBar.transform, "Deal price (optional, e.g. 200)", font);
        SetRect(ui.priceInput.GetComponent<RectTransform>(), new Vector2(0.38f, 0.08f), new Vector2(0.64f, 0.92f), new Vector2(4f, 0f), new Vector2(-4f, 0f));

        ui.dealStatusText = CreateText("DealStatusText", aiBar.transform, string.Empty, 14, font, new Color(0.75f, 0.95f, 0.75f));
        ui.dealStatusText.alignment = TextAlignmentOptions.MidlineLeft;
        SetRect(ui.dealStatusText.rectTransform, new Vector2(0.64f, 0.05f), new Vector2(1f, 0.95f), new Vector2(6f, 0f), new Vector2(-6f, 0f));

        // Transcript ScrollView
        Transform scrollContent = CreateScrollView("TranscriptScroll", panel.transform, new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(12f, 114f), new Vector2(-12f, -120f), out UnityEngine.UI.ScrollRect scrollRect);
        ui.transcriptScrollRect = scrollRect;

        ui.transcriptText = CreateText("TranscriptText", scrollContent, string.Empty, 17, font, TextPrimary);
        ui.transcriptText.textWrappingMode = TextWrappingModes.Normal;

        // Quick action buttons row
        GameObject actionsRow = CreateRect("ActionsRow", panel.transform);
        SetRect(actionsRow.GetComponent<RectTransform>(), new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(12f, 68f), new Vector2(-12f, 106f));
        var hlg = actionsRow.AddComponent<UnityEngine.UI.HorizontalLayoutGroup>();
        hlg.spacing = 8f;
        hlg.childControlWidth = true;
        hlg.childControlHeight = true;
        hlg.childForceExpandWidth = true;

        ui.askCrimeButton = CreateButton("AskCrimeBtn", actionsRow.transform, "Ask About Crime", BgSecondary, font, 15);
        ui.confrontButton = CreateButton("ConfrontBtn", actionsRow.transform, "Confront Evidence", BgSecondary, font, 15);
        ui.surrenderButton = CreateButton("SurrenderBtn", actionsRow.transform, "Demand Surrender", BgDanger, font, 15);
        ui.endButton = CreateButton("EndBtn", actionsRow.transform, "End Conversation", BgSecondary, font, 15);

        // Chat Input bar
        ui.chatInput = CreateInputField("ChatInput", panel.transform, "Ask the suspect a question...", font);
        SetRect(ui.chatInput.GetComponent<RectTransform>(), new Vector2(0f, 0f), new Vector2(0.80f, 0f), new Vector2(12f, 14f), new Vector2(-6f, 60f));

        ui.sendButton = CreateButton("SendButton", panel.transform, "Send", BgButton, font, 18);
        SetRect(ui.sendButton.GetComponent<RectTransform>(), new Vector2(0.80f, 0f), new Vector2(0.92f, 0f), new Vector2(4f, 14f), new Vector2(-6f, 60f));

        ui.statusText = CreateText("StatusText", panel.transform, "Ready", 13, font, new Color(0.7f, 0.8f, 0.9f));
        ui.statusText.alignment = TextAlignmentOptions.Center;
        SetRect(ui.statusText.rectTransform, new Vector2(0.92f, 0f), new Vector2(1f, 0f), new Vector2(2f, 14f), new Vector2(-10f, 60f));

        BuildDealConfirmPopup(panel.transform, ui, font);

        panel.SetActive(false);
    }

    private static void BuildDealConfirmPopup(Transform panelRoot, InterrogationGameCanvasUI ui, TMP_FontAsset font)
    {
        GameObject overlay = CreatePanel("DealConfirmPopup", panelRoot, new Color(0.03f, 0.04f, 0.07f, 0.86f));
        SetRect(overlay.GetComponent<RectTransform>(), Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        ui.dealPopupRoot = overlay;

        GameObject box = CreatePanel("PopupCard", overlay.transform, new Color(0.14f, 0.18f, 0.25f, 1f));
        SetRect(box.GetComponent<RectTransform>(), new Vector2(0.22f, 0.24f), new Vector2(0.78f, 0.76f), Vector2.zero, Vector2.zero);

        ui.dealPopupTitleText = CreateText("DealTitle", box.transform, "Đề nghị thỏa thuận", 22, font, new Color(1f, 0.86f, 0.42f), FontStyles.Bold);
        ui.dealPopupTitleText.alignment = TextAlignmentOptions.MidlineLeft;
        SetRect(ui.dealPopupTitleText.rectTransform, new Vector2(0f, 0.72f), new Vector2(1f, 1f), new Vector2(20f, 0f), new Vector2(-20f, -10f));

        ui.dealPopupDescText = CreateText("DealDesc", box.transform, string.Empty, 17, font, TextPrimary);
        ui.dealPopupDescText.alignment = TextAlignmentOptions.TopLeft;
        ui.dealPopupDescText.textWrappingMode = TextWrappingModes.Normal;
        SetRect(ui.dealPopupDescText.rectTransform, new Vector2(0f, 0.28f), new Vector2(1f, 0.72f), new Vector2(20f, 8f), new Vector2(-20f, -4f));

        ui.dealAcceptButton = CreateButton("AcceptDealButton", box.transform, "Chấp nhận", new Color(0.18f, 0.56f, 0.32f, 1f), font, 17);
        SetRect(ui.dealAcceptButton.GetComponent<RectTransform>(), new Vector2(0.08f, 0.06f), new Vector2(0.52f, 0.24f), Vector2.zero, Vector2.zero);
        ui.dealAcceptButtonText = ui.dealAcceptButton.GetComponentInChildren<TMP_Text>(true);

        ui.dealDeclineButton = CreateButton("DeclineDealButton", box.transform, "Để sau", BgSecondary, font, 17);
        SetRect(ui.dealDeclineButton.GetComponent<RectTransform>(), new Vector2(0.56f, 0.06f), new Vector2(0.92f, 0.24f), Vector2.zero, Vector2.zero);

        overlay.SetActive(false);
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

    private static TMP_InputField CreateInputField(string name, Transform parent, string placeholder, TMP_FontAsset font)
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
        if (font != null) input.fontAsset = font;
        return input;
    }

    private static TMP_Dropdown CreateDropdown(string name, Transform parent, TMP_FontAsset font)
    {
        GameObject go = CreatePanel(name, parent, BgSecondary);
        var dd = go.AddComponent<TMP_Dropdown>();

        TMP_Text caption = CreateText("Label", go.transform, "-- No Evidence --", 15, font, TextPrimary);
        caption.alignment = TextAlignmentOptions.MidlineLeft;
        SetRect(caption.rectTransform, Vector2.zero, Vector2.one, new Vector2(10f, 2f), new Vector2(-28f, -2f));
        dd.captionText = caption;

        GameObject template = CreatePanel("Template", go.transform, BgInput);
        SetRect(template.GetComponent<RectTransform>(), new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, -150f), Vector2.zero);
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
        var itemBg = CreatePanel("ItemBg", item.transform, BgSecondary);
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
        SetRect(viewport.GetComponent<RectTransform>(), Vector2.zero, Vector2.one, new Vector2(10f, 8f), new Vector2(-10f, -8f));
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
