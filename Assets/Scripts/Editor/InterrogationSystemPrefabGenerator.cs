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
    private const string AISettingsAssetPath = "Assets/Game/Interrogation/GameData/AISettings.asset";
    private const string NpcResourcesFolder = "Assets/Resources/Add/Npc";
    private const string DemoNpcAssetPath = NpcResourcesFolder + "/DemoNpc.asset";
    private const string EvidenceSpritePath = "Assets/Sprites/Effect/Proof.png";
    private const string CashSpritePath = "Assets/Sprites/cash.png";
    private const string SendSpritePath = "Assets/Sprites/Send.png";
    private const string BodyFontAssetPath = "Assets/Resources/Fonts/VietnameseArial SDF.asset";
    private const string DisplayFontAssetPath = "Assets/TextMesh Pro/Examples & Extras/Resources/Fonts & Materials/Bangers SDF.asset";

    // Project art-style tokens (matched to PlayerUI.prefab: Chat, ShopUI, PlayerInventory, InterrogationPanel, Menu.unity)
    private static readonly Color FrameBlue = new Color(0.00f, 0.65f, 1.00f, 1.00f);       // #00A5FE
    private static readonly Color FrameWhite = new Color(1.00f, 1.00f, 1.00f, 1.00f);      // #FFFFFF
    private static readonly Color FrameGold = new Color(0.88f, 0.69f, 0.00f, 1.00f);       // #E0B000
    private static readonly Color OutlineInk = new Color(0.02f, 0.05f, 0.12f, 1.00f);      // #060D1E
    private static readonly Color DropShadowCol = new Color(0.00f, 0.00f, 0.00f, 0.58f);

    private static readonly Color SurfaceNavy = new Color(0.035f, 0.078f, 0.184f, 0.98f);  // #09142F
    private static readonly Color SurfaceHeader = new Color(0.055f, 0.137f, 0.306f, 1.00f);// #0E234E
    private static readonly Color SurfaceStrip = new Color(0.063f, 0.141f, 0.302f, 1.00f); // #10244D
    private static readonly Color SurfaceWell = new Color(0.067f, 0.082f, 0.125f, 1.00f);  // #111520
    private static readonly Color SurfaceInput = new Color(0.094f, 0.133f, 0.224f, 1.00f); // #182239
    private static readonly Color SurfacePill = new Color(0.027f, 0.067f, 0.149f, 1.00f);  // #071126

    private static readonly Color TextPrimary = new Color(0.96f, 0.98f, 1.00f, 1.00f);     // #F5FAFF
    private static readonly Color TextGold = new Color(0.99f, 0.88f, 0.00f, 1.00f);        // #FCE100
    private static readonly Color TextCyan = new Color(0.40f, 0.85f, 1.00f, 1.00f);        // #66D8FE
    private static readonly Color TextGreen = new Color(0.41f, 0.96f, 0.26f, 1.00f);       // #69F542
    private static readonly Color TextMuted = new Color(0.62f, 0.72f, 0.86f, 1.00f);       // #9EB8DB
    private static readonly Color TextPlaceholder = new Color(0.55f, 0.65f, 0.80f, 0.85f);

    // 3-layer pixel-beveled arcade button palettes (OuterDark, TopLeftHighlight, Face)
    private struct BevelPalette
    {
        public Color Dark;
        public Color Highlight;
        public Color Face;
        public Color Text;
    }

    private static readonly BevelPalette BtnBlue = new BevelPalette
    {
        Dark = new Color(0.00f, 0.45f, 0.76f, 1f),      // #0072C2
        Highlight = new Color(0.57f, 0.85f, 1.00f, 1f), // #91D8FF
        Face = new Color(0.00f, 0.65f, 1.00f, 1f),      // #00A5FE
        Text = Color.white
    };

    private static readonly BevelPalette BtnGreen = new BevelPalette
    {
        Dark = new Color(0.28f, 0.55f, 0.04f, 1f),      // #478D0A
        Highlight = new Color(0.60f, 0.92f, 0.33f, 1f), // #9AEB53
        Face = new Color(0.35f, 0.75f, 0.00f, 1f),      // #59C000
        Text = Color.white
    };

    private static readonly BevelPalette BtnOrange = new BevelPalette
    {
        Dark = new Color(0.80f, 0.30f, 0.00f, 1f),      // #CC4C00
        Highlight = new Color(1.00f, 0.72f, 0.35f, 1f), // #FFB85A
        Face = new Color(1.00f, 0.52f, 0.00f, 1f),      // #FF8400
        Text = Color.white
    };

    private static readonly BevelPalette BtnDanger = new BevelPalette
    {
        Dark = new Color(0.62f, 0.08f, 0.04f, 1f),      // #9E1409
        Highlight = new Color(1.00f, 0.54f, 0.48f, 1f), // #FF8A7A
        Face = new Color(0.85f, 0.17f, 0.11f, 1f),      // #D92B1C
        Text = Color.white
    };

    private static readonly BevelPalette BtnSlate = new BevelPalette
    {
        Dark = new Color(0.14f, 0.21f, 0.33f, 1f),      // #243554
        Highlight = new Color(0.49f, 0.60f, 0.79f, 1f), // #7C9AC9
        Face = new Color(0.23f, 0.32f, 0.48f, 1f),      // #3B527A
        Text = Color.white
    };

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
            npcData.baseWeight = 0f;
            npcData.speed = 0f;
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

        Sprite proofSprite = LoadSubSprite(EvidenceSpritePath, "Proof_2");
        TMP_FontAsset font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(BodyFontAssetPath);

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
        if (!AssetDatabase.IsValidFolder(PrefabFolder))
        {
            Directory.CreateDirectory(PrefabFolder);
            AssetDatabase.Refresh();
        }

        TMP_FontAsset bodyFont = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(BodyFontAssetPath);
        TMP_FontAsset displayFont = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(DisplayFontAssetPath);
        if (displayFont == null) displayFont = bodyFont;

        Sprite badgeSprite = LoadSubSprite(EvidenceSpritePath, "Proof_56");
        Sprite folderSprite = LoadSubSprite(EvidenceSpritePath, "Proof_2");
        Sprite cashSprite = LoadSubSprite(CashSpritePath, "cash_0");
        Sprite sendSprite = LoadSubSprite(SendSpritePath, "Send_0");

        bool existingPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath) != null;
        GameObject root = existingPrefab
            ? PrefabUtility.LoadPrefabContents(PrefabPath)
            : new GameObject("InterrogationSystem");

        try
        {
            root.name = "InterrogationSystem";

            var runner = root.GetComponent<InterrogationSessionRunner>();
            if (runner == null) runner = root.AddComponent<InterrogationSessionRunner>();
            runner.useLiveLlm = true;
            runner.useLiveEmbeddings = true;
            runner.fallbackToKeywordIfOffline = true;

            var so = new SerializedObject(runner);
            so.FindProperty("caseDefinition").objectReferenceValue = null;
            so.FindProperty("aiSettings").objectReferenceValue = AssetDatabase.LoadMainAssetAtPath(AISettingsAssetPath);
            so.ApplyModifiedPropertiesWithoutUndo();

            var bridge = root.GetComponent<InterrogationGameBridge>();
            if (bridge == null) bridge = root.AddComponent<InterrogationGameBridge>();
            bridge.showQuickSpawnButton = false;
            bridge.spawnHotkey = KeyCode.None;
            var soBridge = new SerializedObject(bridge);
            soBridge.FindProperty("runner").objectReferenceValue = runner;
            soBridge.FindProperty("evidencePrefab").objectReferenceValue = AssetDatabase.LoadAssetAtPath<GameObject>(EvidencePrefabPath);
            soBridge.ApplyModifiedPropertiesWithoutUndo();

            var ui = root.GetComponent<InterrogationGameCanvasUI>();
            if (ui == null) ui = root.AddComponent<InterrogationGameCanvasUI>();

            // Replace only the child Canvas so root fileIDs stay intact for Game.unity PrefabInstance.
            for (int i = root.transform.childCount - 1; i >= 0; i--)
            {
                Object.DestroyImmediate(root.transform.GetChild(i).gameObject);
            }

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

            BuildOverlayWindow(canvasGo.transform, ui, bodyFont, displayFont, badgeSprite, folderSprite, cashSprite, sendSprite);

            // Unobtrusive quick-spawn test button at top-right corner (hidden unless showQuickSpawnButton == true)
            ui.quickSpawnNpcsButton = CreateBevelButton(
                "QuickSpawnCaseNpcsButton",
                canvasGo.transform,
                "SPAWN CASE TEST (F9)",
                BtnBlue,
                displayFont,
                16);
            RectTransform spRt = ui.quickSpawnNpcsButton.GetComponent<RectTransform>();
            spRt.anchorMin = new Vector2(1f, 1f);
            spRt.anchorMax = new Vector2(1f, 1f);
            spRt.pivot = new Vector2(1f, 1f);
            spRt.offsetMin = new Vector2(-268f, -54f);
            spRt.offsetMax = new Vector2(-16f, -14f);

            GameObject savedPrefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Debug.Log($"[Interrogation] Updated prefab at '{PrefabPath}' (inPlace={existingPrefab}).", savedPrefab);
            return savedPrefab;
        }
        finally
        {
            if (existingPrefab)
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
            else
            {
                Object.DestroyImmediate(root);
            }
        }
    }

    private static void BuildOverlayWindow(
        Transform canvasRoot,
        InterrogationGameCanvasUI ui,
        TMP_FontAsset bodyFont,
        TMP_FontAsset displayFont,
        Sprite badgeSprite,
        Sprite folderSprite,
        Sprite cashSprite,
        Sprite sendSprite)
    {
        // Compact bottom-center tactical window leaving top 36% of world visible so player & NPC stay in view.
        GameObject panel = CreatePanel("InterrogationWindow", canvasRoot, FrameBlue, raycastTarget: true);
        RectTransform panelRt = panel.GetComponent<RectTransform>();
        SetRect(panelRt, new Vector2(0.16f, 0.045f), new Vector2(0.84f, 0.64f), Vector2.zero, Vector2.zero);
        AddPixelOutlineAndShadow(panel, OutlineInk, new Vector2(2f, -2f), DropShadowCol, new Vector2(0f, -8f));
        ui.panelRoot = panel;

        // Crisp double-border frame matching PlayerUI.prefab (Electric Blue -> White -> Deep Navy)
        GameObject whiteFrame = CreatePanel("WhiteFrame", panel.transform, FrameWhite, raycastTarget: false);
        SetRect(whiteFrame.GetComponent<RectTransform>(), Vector2.zero, Vector2.one, new Vector2(5f, 5f), new Vector2(-5f, -5f));

        GameObject innerBody = CreatePanel("InnerBody", whiteFrame.transform, SurfaceNavy, raycastTarget: false);
        SetRect(innerBody.GetComponent<RectTransform>(), Vector2.zero, Vector2.one, new Vector2(3f, 3f), new Vector2(-3f, -3f));

        // ── HEADER BAR (78px) ───────────────────────────────────────────────────────
        GameObject header = CreatePanel("Header", innerBody.transform, SurfaceHeader, raycastTarget: false);
        SetRect(header.GetComponent<RectTransform>(), new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -78f), Vector2.zero);

        // Signature Police Gold Stripe along header bottom (matches Menu.unity #E0B000 accent)
        GameObject goldStripe = CreatePanel("GoldAccentStripe", header.transform, FrameGold, raycastTarget: false);
        SetRect(goldStripe.GetComponent<RectTransform>(), new Vector2(0f, 0f), new Vector2(1f, 0f), Vector2.zero, new Vector2(0f, 4f));

        // Police Badge framed icon slot (matches PlayerInventory slot frame)
        GameObject badgeFrame = CreatePanel("BadgeSlot", header.transform, FrameBlue, raycastTarget: false);
        SetRect(badgeFrame.GetComponent<RectTransform>(), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(14f, -25f), new Vector2(68f, 29f));
        GameObject badgeBg = CreatePanel("BadgeBg", badgeFrame.transform, SurfacePill, raycastTarget: false);
        SetRect(badgeBg.GetComponent<RectTransform>(), Vector2.zero, Vector2.one, new Vector2(2f, 2f), new Vector2(-2f, -2f));
        if (badgeSprite != null)
        {
            CreateIcon("BadgeIcon", badgeBg.transform, badgeSprite, Color.white, new Vector2(5f, 5f), new Vector2(-5f, -5f));
        }

        // Category micro-tag ("INTERROGATION") in display font
        TMP_Text tagText = CreateText("HeaderTag", header.transform, "POLICE INTERROGATION", 14, displayFont, TextCyan, FontStyles.Normal);
        tagText.characterSpacing = 4f;
        tagText.alignment = TextAlignmentOptions.MidlineLeft;
        SetRect(tagText.rectTransform, new Vector2(0f, 1f), new Vector2(0.55f, 1f), new Vector2(80f, -24f), new Vector2(-8f, -6f));

        // NPC Title in Police Gold (Vietnamese-safe font)
        ui.titleText = CreateText("TitleText", header.transform, "Street Informant", 23, bodyFont, TextGold, FontStyles.Bold);
        ui.titleText.alignment = TextAlignmentOptions.MidlineLeft;
        ui.titleText.overflowMode = TextOverflowModes.Ellipsis;
        SetRect(ui.titleText.rectTransform, new Vector2(0f, 1f), new Vector2(0.60f, 1f), new Vector2(80f, -52f), new Vector2(-8f, -22f));

        // Cash icon + Stats row
        float statsLeft = 80f;
        if (cashSprite != null)
        {
            GameObject cashIcon = CreateIcon("CashIcon", header.transform, cashSprite, Color.white, Vector2.zero, Vector2.zero);
            SetRect(cashIcon.GetComponent<RectTransform>(), new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(80f, 7f), new Vector2(102f, 25f));
            statsLeft = 108f;
        }
        ui.statsText = CreateText("StatsText", header.transform, "$0  |  Strategy: -", 14, bodyFont, TextGreen, FontStyles.Bold);
        ui.statsText.alignment = TextAlignmentOptions.MidlineLeft;
        ui.statsText.overflowMode = TextOverflowModes.Ellipsis;
        SetRect(ui.statsText.rectTransform, new Vector2(0f, 0f), new Vector2(0.64f, 0f), new Vector2(statsLeft, 6f), new Vector2(-8f, 27f));

        // Mode Badge Pill (framed pill on header right)
        GameObject badgePill = CreatePanel("ModeBadgePill", header.transform, FrameBlue, raycastTarget: false);
        SetRect(badgePill.GetComponent<RectTransform>(), new Vector2(0.65f, 0.5f), new Vector2(1f, 0.5f), new Vector2(0f, -15f), new Vector2(-68f, 19f));
        GameObject badgePillInner = CreatePanel("Inner", badgePill.transform, SurfacePill, raycastTarget: false);
        SetRect(badgePillInner.GetComponent<RectTransform>(), Vector2.zero, Vector2.one, new Vector2(2f, 2f), new Vector2(-2f, -2f));
        ui.modeBadgeText = CreateText("ModeBadgeText", badgePillInner.transform, "[AI CASE]", 14, bodyFont, TextCyan, FontStyles.Bold);
        ui.modeBadgeText.alignment = TextAlignmentOptions.Center;
        ui.modeBadgeText.overflowMode = TextOverflowModes.Ellipsis;
        SetRect(ui.modeBadgeText.rectTransform, Vector2.zero, Vector2.one, new Vector2(8f, 2f), new Vector2(-8f, -2f));

        // Close Button (3-layer orange arcade bevel, matches PlayerInventory/Close)
        ui.closeButton = CreateBevelButton("CloseButton", header.transform, "X", BtnOrange, displayFont, 24);
        SetRect(ui.closeButton.GetComponent<RectTransform>(), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-56f, -20f), new Vector2(-12f, 24f));

        // ── AI CONTROLS STRIP (48px) ────────────────────────────────────────────────
        GameObject aiBarBorder = CreatePanel("AIControlsBar", innerBody.transform, FrameBlue, raycastTarget: false);
        SetRect(aiBarBorder.GetComponent<RectTransform>(), new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(12f, -134f), new Vector2(-12f, -86f));
        ui.aiControlsBar = aiBarBorder;

        GameObject aiBarFill = CreatePanel("Fill", aiBarBorder.transform, SurfaceStrip, raycastTarget: false);
        SetRect(aiBarFill.GetComponent<RectTransform>(), Vector2.zero, Vector2.one, new Vector2(2f, 2f), new Vector2(-2f, -2f));

        ui.evidenceDropdown = CreateDropdown("EvidenceDropdown", aiBarFill.transform, bodyFont, folderSprite);
        SetRect(ui.evidenceDropdown.GetComponent<RectTransform>(), new Vector2(0f, 0.5f), new Vector2(0.38f, 0.5f), new Vector2(6f, -18f), new Vector2(-4f, 18f));

        ui.priceInput = CreateInputField("PriceInput", aiBarFill.transform, "Offer $ (vd: 200)", bodyFont, cashSprite);
        SetRect(ui.priceInput.GetComponent<RectTransform>(), new Vector2(0.38f, 0.5f), new Vector2(0.64f, 0.5f), new Vector2(4f, -18f), new Vector2(-4f, 18f));

        GameObject dealPill = CreatePanel("DealStatusPill", aiBarFill.transform, SurfacePill, raycastTarget: false);
        SetRect(dealPill.GetComponent<RectTransform>(), new Vector2(0.64f, 0.5f), new Vector2(1f, 0.5f), new Vector2(4f, -18f), new Vector2(-6f, 18f));
        ui.dealStatusText = CreateText("DealStatusText", dealPill.transform, string.Empty, 14, bodyFont, TextGreen, FontStyles.Bold);
        ui.dealStatusText.alignment = TextAlignmentOptions.MidlineLeft;
        ui.dealStatusText.overflowMode = TextOverflowModes.Ellipsis;
        SetRect(ui.dealStatusText.rectTransform, Vector2.zero, Vector2.one, new Vector2(10f, 2f), new Vector2(-8f, -2f));

        // ── TRANSCRIPT SCROLLVIEW (Double-bordered dark well) ───────────────────────
        GameObject transcriptOuter = CreatePanel("TranscriptFrame", innerBody.transform, FrameBlue, raycastTarget: false);
        SetRect(transcriptOuter.GetComponent<RectTransform>(), new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(12f, 122f), new Vector2(-12f, -142f));

        GameObject transcriptWhite = CreatePanel("WhiteBorder", transcriptOuter.transform, FrameWhite, raycastTarget: false);
        SetRect(transcriptWhite.GetComponent<RectTransform>(), Vector2.zero, Vector2.one, new Vector2(2f, 2f), new Vector2(-2f, -2f));

        Transform scrollContent = CreateScrollView(
            "TranscriptScroll",
            transcriptWhite.transform,
            Vector2.zero,
            Vector2.one,
            new Vector2(2f, 2f),
            new Vector2(-2f, -2f),
            out UnityEngine.UI.ScrollRect scrollRect);
        ui.transcriptScrollRect = scrollRect;

        ui.transcriptText = CreateText("TranscriptText", scrollContent, string.Empty, 17, bodyFont, TextPrimary);
        ui.transcriptText.textWrappingMode = TextWrappingModes.Normal;
        ui.transcriptText.lineSpacing = 8f;

        // ── QUICK ACTION BUTTONS ROW (40px) ─────────────────────────────────────────
        GameObject actionsRow = CreateRect("ActionsRow", innerBody.transform);
        SetRect(actionsRow.GetComponent<RectTransform>(), new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(12f, 72f), new Vector2(-12f, 114f));
        var hlg = actionsRow.AddComponent<UnityEngine.UI.HorizontalLayoutGroup>();
        hlg.spacing = 10f;
        hlg.childControlWidth = true;
        hlg.childControlHeight = true;
        hlg.childForceExpandWidth = true;
        hlg.childForceExpandHeight = true;

        ui.askCrimeButton = CreateBevelButton("AskCrimeBtn", actionsRow.transform, "ASK ABOUT CRIME", BtnSlate, displayFont, 19);
        ui.confrontButton = CreateBevelButton("ConfrontBtn", actionsRow.transform, "CONFRONT EVIDENCE", BtnOrange, displayFont, 19);
        ui.surrenderButton = CreateBevelButton("SurrenderBtn", actionsRow.transform, "DEMAND SURRENDER", BtnDanger, displayFont, 19);
        ui.endButton = CreateBevelButton("EndBtn", actionsRow.transform, "END CONVERSATION", BtnSlate, displayFont, 19);

        // ── CHAT INPUT FOOTER (50px) ────────────────────────────────────────────────
        ui.chatInput = CreateInputField("ChatInput", innerBody.transform, "Nhập câu hỏi thẩm vấn...", bodyFont, null, whiteInnerFrame: true);
        SetRect(ui.chatInput.GetComponent<RectTransform>(), new Vector2(0f, 0f), new Vector2(0.76f, 0f), new Vector2(12f, 14f), new Vector2(-6f, 64f));

        ui.sendButton = CreateBevelButton("SendButton", innerBody.transform, "SEND", BtnBlue, displayFont, 22, sendSprite);
        SetRect(ui.sendButton.GetComponent<RectTransform>(), new Vector2(0.76f, 0f), new Vector2(0.89f, 0f), new Vector2(4f, 14f), new Vector2(-4f, 64f));

        GameObject statusFrame = CreatePanel("StatusBadge", innerBody.transform, FrameBlue, raycastTarget: false);
        SetRect(statusFrame.GetComponent<RectTransform>(), new Vector2(0.89f, 0f), new Vector2(1f, 0f), new Vector2(4f, 14f), new Vector2(-12f, 64f));
        ui.statusBadgeBorder = statusFrame.GetComponent<UnityEngine.UI.Image>();

        GameObject statusFill = CreatePanel("Fill", statusFrame.transform, SurfacePill, raycastTarget: false);
        SetRect(statusFill.GetComponent<RectTransform>(), Vector2.zero, Vector2.one, new Vector2(2f, 2f), new Vector2(-2f, -2f));

        ui.statusText = CreateText("StatusText", statusFill.transform, "READY", 14, bodyFont, TextGreen, FontStyles.Bold);
        ui.statusText.alignment = TextAlignmentOptions.Center;
        ui.statusText.overflowMode = TextOverflowModes.Ellipsis;
        SetRect(ui.statusText.rectTransform, Vector2.zero, Vector2.one, new Vector2(4f, 2f), new Vector2(-4f, -2f));

        // ── MONEY DEAL POPUP (Gold-framed modal) ────────────────────────────────────
        BuildDealConfirmPopup(innerBody.transform, ui, bodyFont, cashSprite);

        panel.SetActive(false);
    }

    private static void BuildDealConfirmPopup(Transform panelRoot, InterrogationGameCanvasUI ui, TMP_FontAsset bodyFont, Sprite cashSprite)
    {
        GameObject overlay = CreatePanel("DealConfirmPopup", panelRoot, new Color(0.01f, 0.03f, 0.08f, 0.84f), raycastTarget: true);
        SetRect(overlay.GetComponent<RectTransform>(), Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        ui.dealPopupRoot = overlay;

        // Gold outer border -> White crisp inner frame -> Deep Navy card (compact, balanced proportions)
        GameObject cardOuter = CreatePanel("PopupCard", overlay.transform, FrameGold, raycastTarget: true);
        SetRect(cardOuter.GetComponent<RectTransform>(), new Vector2(0.18f, 0.23f), new Vector2(0.82f, 0.77f), Vector2.zero, Vector2.zero);
        AddPixelOutlineAndShadow(cardOuter, OutlineInk, new Vector2(2f, -2f), DropShadowCol, new Vector2(0f, -8f));

        GameObject cardWhite = CreatePanel("WhiteFrame", cardOuter.transform, FrameWhite, raycastTarget: false);
        SetRect(cardWhite.GetComponent<RectTransform>(), Vector2.zero, Vector2.one, new Vector2(4f, 4f), new Vector2(-4f, -4f));

        GameObject cardBody = CreatePanel("InnerBody", cardWhite.transform, SurfaceNavy, raycastTarget: false);
        SetRect(cardBody.GetComponent<RectTransform>(), Vector2.zero, Vector2.one, new Vector2(3f, 3f), new Vector2(-3f, -3f));

        // Header bar inside modal
        GameObject modalHeader = CreatePanel("ModalHeader", cardBody.transform, SurfaceHeader, raycastTarget: false);
        SetRect(modalHeader.GetComponent<RectTransform>(), new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -56f), Vector2.zero);
        GameObject modalGoldLine = CreatePanel("GoldLine", modalHeader.transform, FrameGold, raycastTarget: false);
        SetRect(modalGoldLine.GetComponent<RectTransform>(), new Vector2(0f, 0f), new Vector2(1f, 0f), Vector2.zero, new Vector2(0f, 3f));

        float titleLeft = 18f;
        if (cashSprite != null)
        {
            GameObject icon = CreateIcon("CashIcon", modalHeader.transform, cashSprite, Color.white, Vector2.zero, Vector2.zero);
            SetRect(icon.GetComponent<RectTransform>(), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(16f, -13f), new Vector2(46f, 15f));
            titleLeft = 56f;
        }

        ui.dealPopupTitleText = CreateText("DealTitle", modalHeader.transform, "Đề nghị thỏa thuận", 21, bodyFont, TextGold, FontStyles.Bold);
        ui.dealPopupTitleText.alignment = TextAlignmentOptions.MidlineLeft;
        ui.dealPopupTitleText.overflowMode = TextOverflowModes.Ellipsis;
        SetRect(ui.dealPopupTitleText.rectTransform, Vector2.zero, Vector2.one, new Vector2(titleLeft, 4f), new Vector2(-16f, -4f));

        // Recessed description well
        GameObject descBorder = CreatePanel("DescWell", cardBody.transform, FrameBlue, raycastTarget: false);
        SetRect(descBorder.GetComponent<RectTransform>(), new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(16f, 76f), new Vector2(-16f, -68f));
        GameObject descFill = CreatePanel("Fill", descBorder.transform, SurfaceWell, raycastTarget: false);
        SetRect(descFill.GetComponent<RectTransform>(), Vector2.zero, Vector2.one, new Vector2(2f, 2f), new Vector2(-2f, -2f));

        ui.dealPopupDescText = CreateText("DealDesc", descFill.transform, string.Empty, 17, bodyFont, TextPrimary);
        ui.dealPopupDescText.alignment = TextAlignmentOptions.TopLeft;
        ui.dealPopupDescText.textWrappingMode = TextWrappingModes.Normal;
        ui.dealPopupDescText.lineSpacing = 6f;
        SetRect(ui.dealPopupDescText.rectTransform, Vector2.zero, Vector2.one, new Vector2(16f, 12f), new Vector2(-16f, -12f));

        // Modal action buttons (Arcade Green Accept + Tactical Slate Decline)
        ui.dealAcceptButton = CreateBevelButton("AcceptDealButton", cardBody.transform, "Chấp nhận", BtnGreen, bodyFont, 18);
        SetRect(ui.dealAcceptButton.GetComponent<RectTransform>(), new Vector2(0.05f, 0f), new Vector2(0.54f, 0f), new Vector2(0f, 16f), new Vector2(-6f, 62f));
        ui.dealAcceptButtonText = ui.dealAcceptButton.GetComponentInChildren<TMP_Text>(true);

        ui.dealDeclineButton = CreateBevelButton("DeclineDealButton", cardBody.transform, "Để sau", BtnSlate, bodyFont, 18);
        SetRect(ui.dealDeclineButton.GetComponent<RectTransform>(), new Vector2(0.54f, 0f), new Vector2(0.95f, 0f), new Vector2(6f, 16f), new Vector2(0f, 62f));

        overlay.SetActive(false);
    }

    private static Sprite LoadSubSprite(string assetPath, string spriteName)
    {
        Object[] all = AssetDatabase.LoadAllAssetsAtPath(assetPath);
        if (all == null) return null;
        Sprite fallback = null;
        for (int i = 0; i < all.Length; i++)
        {
            if (all[i] is Sprite s)
            {
                if (fallback == null) fallback = s;
                if (string.Equals(s.name, spriteName, System.StringComparison.OrdinalIgnoreCase))
                {
                    return s;
                }
            }
        }
        return fallback;
    }

    private static GameObject CreateRect(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        return go;
    }

    private static GameObject CreatePanel(string name, Transform parent, Color color, bool raycastTarget = false)
    {
        GameObject go = CreateRect(name, parent);
        var img = go.AddComponent<UnityEngine.UI.Image>();
        img.color = color;
        img.raycastTarget = raycastTarget;
        return go;
    }

    private static GameObject CreateIcon(string name, Transform parent, Sprite sprite, Color color, Vector2 offsetMin, Vector2 offsetMax)
    {
        GameObject go = CreateRect(name, parent);
        var img = go.AddComponent<UnityEngine.UI.Image>();
        img.sprite = sprite;
        img.color = color;
        img.preserveAspect = true;
        img.raycastTarget = false;
        SetRect(go.GetComponent<RectTransform>(), Vector2.zero, Vector2.one, offsetMin, offsetMax);
        return go;
    }

    private static void AddPixelOutlineAndShadow(GameObject go, Color outlineColor, Vector2 outlineDist, Color shadowColor, Vector2 shadowDist)
    {
        var outline = go.AddComponent<UnityEngine.UI.Outline>();
        outline.effectColor = outlineColor;
        outline.effectDistance = outlineDist;
        outline.useGraphicAlpha = false;

        var shadow = go.AddComponent<UnityEngine.UI.Shadow>();
        shadow.effectColor = shadowColor;
        shadow.effectDistance = shadowDist;
        shadow.useGraphicAlpha = true;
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
        tmp.raycastTarget = false;
        if (font != null) tmp.font = font;
        return tmp;
    }

    private static UnityEngine.UI.Button CreateBevelButton(
        string name,
        Transform parent,
        string label,
        BevelPalette palette,
        TMP_FontAsset font,
        int fontSize,
        Sprite trailingIcon = null)
    {
        // 3-layer pixel-bevel matching ShopUI (Buy1), PlayerInventory (Use/Close), and Chat (Send)
        GameObject go = CreatePanel(name, parent, palette.Dark, raycastTarget: true);
        var outline = go.AddComponent<UnityEngine.UI.Outline>();
        outline.effectColor = OutlineInk;
        outline.effectDistance = new Vector2(1.5f, -1.5f);

        GameObject highlight = CreatePanel("BevelHighlight", go.transform, palette.Highlight, raycastTarget: false);
        SetRect(highlight.GetComponent<RectTransform>(), Vector2.zero, Vector2.one, new Vector2(0f, 3f), new Vector2(-3f, 0f));

        GameObject face = CreatePanel("BevelFace", go.transform, palette.Face, raycastTarget: false);
        SetRect(face.GetComponent<RectTransform>(), Vector2.zero, Vector2.one, new Vector2(3f, 3f), new Vector2(-3f, -3f));
        UnityEngine.UI.Image faceImg = face.GetComponent<UnityEngine.UI.Image>();

        var btn = go.AddComponent<UnityEngine.UI.Button>();
        btn.targetGraphic = faceImg;
        var colors = btn.colors;
        colors.normalColor = Color.white;
        colors.highlightedColor = new Color(1.14f, 1.14f, 1.14f, 1f);
        colors.pressedColor = new Color(0.76f, 0.76f, 0.76f, 1f);
        colors.selectedColor = new Color(1.08f, 1.08f, 1.08f, 1f);
        colors.disabledColor = new Color(0.45f, 0.48f, 0.54f, 0.72f);
        colors.fadeDuration = 0.08f;
        btn.colors = colors;

        // Subtle tactile hover pop matching project's ButtonHoverAnim component
        var hover = go.AddComponent<ButtonHoverAnim>();
        var soHover = new SerializedObject(hover);
        soHover.FindProperty("targetScaleTransform").objectReferenceValue = go.transform;
        soHover.FindProperty("hoverScale").floatValue = 1.03f;
        soHover.FindProperty("lerpSpeed").floatValue = 16f;
        soHover.ApplyModifiedPropertiesWithoutUndo();

        bool isBangers = font != null && font.name.Contains("Bangers");
        float leftPad = trailingIcon != null ? 14f : 6f;
        float rightPad = trailingIcon != null ? -34f : -6f;
        TMP_Text txt = CreateText("Label", go.transform, label, fontSize, font, palette.Text, isBangers ? FontStyles.Normal : FontStyles.Bold);
        txt.alignment = TextAlignmentOptions.Center;
        txt.characterSpacing = isBangers ? 1.5f : 0f;
        SetRect(txt.rectTransform, Vector2.zero, Vector2.one, new Vector2(leftPad, 2f), new Vector2(rightPad, -2f));

        if (trailingIcon != null)
        {
            GameObject icon = CreateIcon("Icon", go.transform, trailingIcon, palette.Text, Vector2.zero, Vector2.zero);
            SetRect(icon.GetComponent<RectTransform>(), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-28f, -9f), new Vector2(-10f, 9f));
        }

        return btn;
    }

    private static TMP_InputField CreateInputField(
        string name,
        Transform parent,
        string placeholder,
        TMP_FontAsset font,
        Sprite leadingIcon = null,
        bool whiteInnerFrame = false)
    {
        GameObject go = CreatePanel(name, parent, FrameBlue, raycastTarget: true);

        Transform innerParent = go.transform;
        float wellInset = 2f;
        if (whiteInnerFrame)
        {
            GameObject white = CreatePanel("WhiteBorder", go.transform, FrameWhite, raycastTarget: false);
            SetRect(white.GetComponent<RectTransform>(), Vector2.zero, Vector2.one, new Vector2(2f, 2f), new Vector2(-2f, -2f));
            innerParent = white.transform;
            wellInset = 2f;
        }

        GameObject fill = CreatePanel("Fill", innerParent, SurfaceInput, raycastTarget: false);
        SetRect(fill.GetComponent<RectTransform>(), Vector2.zero, Vector2.one, new Vector2(wellInset, wellInset), new Vector2(-wellInset, -wellInset));

        float leftPad = 12f;
        if (leadingIcon != null)
        {
            GameObject icon = CreateIcon("Icon", fill.transform, leadingIcon, Color.white, Vector2.zero, Vector2.zero);
            SetRect(icon.GetComponent<RectTransform>(), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(8f, -10f), new Vector2(30f, 10f));
            leftPad = 36f;
        }

        GameObject viewport = CreateRect("Viewport", fill.transform);
        SetRect(viewport.GetComponent<RectTransform>(), Vector2.zero, Vector2.one, new Vector2(leftPad, 4f), new Vector2(-10f, -4f));
        viewport.AddComponent<UnityEngine.UI.RectMask2D>();

        TMP_Text ph = CreateText("Placeholder", viewport.transform, placeholder, 15, font, TextPlaceholder, FontStyles.Italic);
        ph.alignment = TextAlignmentOptions.MidlineLeft;
        SetRect(ph.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);

        TMP_Text text = CreateText("Text", viewport.transform, string.Empty, 16, font, TextPrimary);
        text.alignment = TextAlignmentOptions.MidlineLeft;
        SetRect(text.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);

        var input = go.AddComponent<TMP_InputField>();
        input.targetGraphic = fill.GetComponent<UnityEngine.UI.Image>();
        input.textViewport = viewport.GetComponent<RectTransform>();
        input.textComponent = text;
        input.placeholder = ph;
        input.caretColor = TextGold;
        input.selectionColor = new Color(0.00f, 0.65f, 1.00f, 0.35f);
        if (font != null) input.fontAsset = font;
        return input;
    }

    private static TMP_Dropdown CreateDropdown(string name, Transform parent, TMP_FontAsset font, Sprite leadingIcon)
    {
        GameObject go = CreatePanel(name, parent, FrameBlue, raycastTarget: true);
        GameObject fill = CreatePanel("Fill", go.transform, SurfacePill, raycastTarget: false);
        SetRect(fill.GetComponent<RectTransform>(), Vector2.zero, Vector2.one, new Vector2(2f, 2f), new Vector2(-2f, -2f));

        var dd = go.AddComponent<TMP_Dropdown>();
        dd.targetGraphic = fill.GetComponent<UnityEngine.UI.Image>();
        var ddColors = dd.colors;
        ddColors.normalColor = Color.white;
        ddColors.highlightedColor = new Color(1.25f, 1.25f, 1.35f, 1f);
        ddColors.pressedColor = new Color(0.85f, 0.85f, 0.90f, 1f);
        dd.colors = ddColors;

        float leftPad = 10f;
        if (leadingIcon != null)
        {
            GameObject icon = CreateIcon("EvidenceIcon", fill.transform, leadingIcon, Color.white, Vector2.zero, Vector2.zero);
            SetRect(icon.GetComponent<RectTransform>(), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(6f, -11f), new Vector2(28f, 11f));
            leftPad = 34f;
        }

        TMP_Text caption = CreateText("Label", fill.transform, "-- No Evidence --", 15, font, TextPrimary, FontStyles.Bold);
        caption.alignment = TextAlignmentOptions.MidlineLeft;
        caption.overflowMode = TextOverflowModes.Ellipsis;
        SetRect(caption.rectTransform, Vector2.zero, Vector2.one, new Vector2(leftPad, 2f), new Vector2(-26f, -2f));
        dd.captionText = caption;

        TMP_Text arrow = CreateText("Arrow", fill.transform, "▼", 12, font, TextCyan, FontStyles.Bold);
        arrow.alignment = TextAlignmentOptions.Center;
        SetRect(arrow.rectTransform, new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(-24f, 0f), new Vector2(-4f, 0f));

        // Dropdown popup template (opens downward with crisp blue frame)
        GameObject template = CreatePanel("Template", go.transform, FrameBlue, raycastTarget: true);
        RectTransform tplRt = template.GetComponent<RectTransform>();
        tplRt.anchorMin = new Vector2(0f, 0f);
        tplRt.anchorMax = new Vector2(1f, 0f);
        tplRt.pivot = new Vector2(0.5f, 1f);
        tplRt.anchoredPosition = new Vector2(0f, -2f);
        tplRt.sizeDelta = new Vector2(0f, 168f);
        var scroll = template.AddComponent<UnityEngine.UI.ScrollRect>();
        scroll.horizontal = false;
        scroll.movementType = UnityEngine.UI.ScrollRect.MovementType.Clamped;
        template.SetActive(false);

        GameObject viewport = CreatePanel("Viewport", template.transform, SurfacePill, raycastTarget: true);
        SetRect(viewport.GetComponent<RectTransform>(), Vector2.zero, Vector2.one, new Vector2(2f, 2f), new Vector2(-2f, -2f));
        viewport.AddComponent<UnityEngine.UI.RectMask2D>();

        GameObject content = CreateRect("Content", viewport.transform);
        RectTransform contentRt = content.GetComponent<RectTransform>();
        contentRt.anchorMin = new Vector2(0f, 1f);
        contentRt.anchorMax = new Vector2(1f, 1f);
        contentRt.pivot = new Vector2(0.5f, 1f);
        contentRt.anchoredPosition = Vector2.zero;
        contentRt.sizeDelta = new Vector2(0f, 34f);

        GameObject item = CreateRect("Item", content.transform);
        SetRect(item.GetComponent<RectTransform>(), new Vector2(0f, 0.5f), new Vector2(1f, 0.5f), new Vector2(0f, -17f), new Vector2(0f, 17f));
        var itemToggle = item.AddComponent<UnityEngine.UI.Toggle>();
        GameObject itemBg = CreatePanel("ItemBg", item.transform, SurfaceStrip, raycastTarget: true);
        SetRect(itemBg.GetComponent<RectTransform>(), Vector2.zero, Vector2.one, new Vector2(2f, 1f), new Vector2(-2f, -1f));
        itemToggle.targetGraphic = itemBg.GetComponent<UnityEngine.UI.Image>();
        var itemColors = itemToggle.colors;
        itemColors.normalColor = Color.white;
        itemColors.highlightedColor = new Color(0.16f, 0.52f, 0.90f, 1f);
        itemColors.pressedColor = new Color(0.08f, 0.35f, 0.65f, 1f);
        itemToggle.colors = itemColors;

        TMP_Text itemLabel = CreateText("ItemLabel", item.transform, "Option", 15, font, TextPrimary);
        itemLabel.alignment = TextAlignmentOptions.MidlineLeft;
        SetRect(itemLabel.rectTransform, Vector2.zero, Vector2.one, new Vector2(12f, 0f), new Vector2(-10f, 0f));

        scroll.viewport = viewport.GetComponent<RectTransform>();
        scroll.content = contentRt;
        dd.template = tplRt;
        dd.itemText = itemLabel;
        dd.options.Add(new TMP_Dropdown.OptionData("-- No Evidence --"));
        dd.value = 0;
        dd.RefreshShownValue();
        return dd;
    }

    private static Transform CreateScrollView(
        string name,
        Transform parent,
        Vector2 anchorMin,
        Vector2 anchorMax,
        Vector2 offsetMin,
        Vector2 offsetMax,
        out UnityEngine.UI.ScrollRect scroll)
    {
        GameObject go = CreatePanel(name, parent, SurfaceWell, raycastTarget: true);
        SetRect(go.GetComponent<RectTransform>(), anchorMin, anchorMax, offsetMin, offsetMax);
        scroll = go.AddComponent<UnityEngine.UI.ScrollRect>();
        scroll.horizontal = false;
        scroll.vertical = true;
        scroll.movementType = UnityEngine.UI.ScrollRect.MovementType.Clamped;
        scroll.scrollSensitivity = 32f;

        // Viewport has transparent Image (raycastTarget = true) so dragging empty space scrolls cleanly
        GameObject viewport = CreatePanel("Viewport", go.transform, new Color(0f, 0f, 0f, 0f), raycastTarget: true);
        SetRect(viewport.GetComponent<RectTransform>(), Vector2.zero, Vector2.one, new Vector2(14f, 10f), new Vector2(-24f, -10f));
        viewport.AddComponent<UnityEngine.UI.RectMask2D>();

        GameObject content = CreateRect("Content", viewport.transform);
        RectTransform contentRt = content.GetComponent<RectTransform>();
        contentRt.anchorMin = new Vector2(0f, 1f);
        contentRt.anchorMax = new Vector2(1f, 1f);
        contentRt.pivot = new Vector2(0.5f, 1f);
        contentRt.offsetMin = Vector2.zero;
        contentRt.offsetMax = Vector2.zero;

        var vlg = content.AddComponent<UnityEngine.UI.VerticalLayoutGroup>();
        vlg.padding = new RectOffset(4, 6, 6, 8);
        vlg.childControlWidth = true;
        vlg.childControlHeight = true;
        vlg.childForceExpandWidth = true;
        vlg.childForceExpandHeight = false;

        var csf = content.AddComponent<UnityEngine.UI.ContentSizeFitter>();
        csf.verticalFit = UnityEngine.UI.ContentSizeFitter.FitMode.PreferredSize;

        // Crisp vertical scrollbar (Direction: BottomToTop per uGUI ScrollRect docs)
        GameObject sbGo = CreatePanel("ScrollbarVertical", go.transform, SurfacePill, raycastTarget: true);
        RectTransform sbRt = sbGo.GetComponent<RectTransform>();
        sbRt.anchorMin = new Vector2(1f, 0f);
        sbRt.anchorMax = new Vector2(1f, 1f);
        sbRt.pivot = new Vector2(1f, 0.5f);
        sbRt.offsetMin = new Vector2(-18f, 8f);
        sbRt.offsetMax = new Vector2(-6f, -8f);

        GameObject slidingArea = CreateRect("Sliding Area", sbGo.transform);
        SetRect(slidingArea.GetComponent<RectTransform>(), Vector2.zero, Vector2.one, new Vector2(2f, 2f), new Vector2(-2f, -2f));

        GameObject handle = CreatePanel("Handle", slidingArea.transform, FrameBlue, raycastTarget: true);
        SetRect(handle.GetComponent<RectTransform>(), Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);

        var scrollbar = sbGo.AddComponent<UnityEngine.UI.Scrollbar>();
        scrollbar.direction = UnityEngine.UI.Scrollbar.Direction.BottomToTop;
        scrollbar.handleRect = handle.GetComponent<RectTransform>();
        scrollbar.targetGraphic = handle.GetComponent<UnityEngine.UI.Image>();
        var sbColors = scrollbar.colors;
        sbColors.normalColor = Color.white;
        sbColors.highlightedColor = TextCyan;
        sbColors.pressedColor = FrameWhite;
        scrollbar.colors = sbColors;

        scroll.viewport = viewport.GetComponent<RectTransform>();
        scroll.content = contentRt;
        scroll.verticalScrollbar = scrollbar;
        scroll.verticalScrollbarVisibility = UnityEngine.UI.ScrollRect.ScrollbarVisibility.AutoHideAndExpandViewport;
        scroll.verticalScrollbarSpacing = 4f;
        return content.transform;
    }
}
