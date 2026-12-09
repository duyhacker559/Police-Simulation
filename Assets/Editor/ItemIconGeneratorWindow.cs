using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Tạo icon (PNG Sprite) từ prefab của <see cref="Item"/> rồi gán vào Item.icon.
/// Đặt file này trong thư mục Editor.  Menu: Tools / Items / Item Icon Generator
/// </summary>
public class ItemIconGeneratorWindow : EditorWindow
{
    private enum PrefabSourceMode
    {
        Auto,
        HeldModelRight,   // Item.HeldModelR  (model_R, trống thì dùng model)
        HeldModelLeft,    // Item.model_L
        WorldModel,       // Item.model
        ArmorModel        // Item.armor_Model
    }

    private const int PreviewDisplaySize = 256;

    [SerializeField] private Item selectedItem;
    [SerializeField] private string outputFolder = "Assets/Generated/ItemIcons";
    [SerializeField] private int imageSize = 256;
    [SerializeField] private float padding = 1.2f;

    [Header("Preview Camera (chỉ cần cho model 3D — game 2D để 0/0)")]
    [SerializeField] private float cameraYaw = 0f;
    [SerializeField] private float cameraPitch = 0f;

    [Header("Model Rotation")]
    [SerializeField] private Vector3 modelRotation = Vector3.zero;

    [Header("Background")]
    [SerializeField] private bool transparentBackground = true;
    [SerializeField] private Color backgroundColor = new Color(0.16f, 0.18f, 0.22f, 1f);

    [SerializeField] private PrefabSourceMode prefabSourceMode = PrefabSourceMode.Auto;
    [SerializeField] private bool skipItemsWithIcon = false;
    [SerializeField] private int typeFilterIndex = 0;   // 0 = All, i > 0 = ItemType thứ (i-1)

    private static readonly ItemType[] ItemTypeValues = (ItemType[])Enum.GetValues(typeof(ItemType));
    private static string[] typeFilterLabels;

    private static string[] TypeFilterLabels
    {
        get
        {
            if (typeFilterLabels == null)
            {
                typeFilterLabels = new string[ItemTypeValues.Length + 1];
                typeFilterLabels[0] = "All";
                for (int i = 0; i < ItemTypeValues.Length; i++)
                    typeFilterLabels[i + 1] = ItemTypeValues[i].ToString();
            }
            return typeFilterLabels;
        }
    }

    private bool MatchesTypeFilter(Item item)
    {
        if (typeFilterIndex <= 0 || typeFilterIndex > ItemTypeValues.Length)
            return true;
        return item._itemType == ItemTypeValues[typeFilterIndex - 1];
    }

    private Texture2D previewTexture;
    private string previewMessage = "Select an Item to preview its model.";
    private MessageType previewMessageType = MessageType.Info;

    private bool previewCacheInitialized;
    private Item lastPreviewItem;
    private PrefabSourceMode lastPreviewSourceMode;
    private int lastPreviewImageSize;
    private float lastPreviewPadding;
    private float lastPreviewYaw;
    private float lastPreviewPitch;
    private Vector3 lastPreviewModelRotation;
    private bool lastPreviewTransparentBackground;
    private Color lastPreviewBackgroundColor;

    [MenuItem("Tools/Items/Item Icon Generator")]
    private static void OpenWindow()
    {
        ItemIconGeneratorWindow window = GetWindow<ItemIconGeneratorWindow>("Item Icon Generator");
        window.minSize = new Vector2(360f, 620f);
        window.Show();
    }

    private void OnEnable()
    {
        if (selectedItem == null)
            selectedItem = Selection.activeObject as Item;

        previewCacheInitialized = false;
    }

    private void OnDisable()
    {
        ClearPreviewTexture();
    }

    // ─────────────────────────────────────────────────────────────────────────
    // GUI
    // ─────────────────────────────────────────────────────────────────────────
    private void OnGUI()
    {
        EditorGUILayout.LabelField("Static Item Icon Generator", EditorStyles.boldLabel);
        EditorGUILayout.HelpBox(
            "Preview model của một Item, chỉnh góc xoay / nền, rồi tạo PNG Sprite và gán vào Item.icon.",
            MessageType.Info);

        EditorGUI.BeginChangeCheck();
        selectedItem = (Item)EditorGUILayout.ObjectField("Item", selectedItem, typeof(Item), false);

        outputFolder = EditorGUILayout.TextField("Output Folder", outputFolder);
        imageSize = EditorGUILayout.IntPopup(
            "Image Size", imageSize,
            new[] { "128 x 128", "256 x 256", "512 x 512", "1024 x 1024" },
            new[] { 128, 256, 512, 1024 });
        padding = EditorGUILayout.Slider("Padding", padding, 1.0f, 1.8f);

        EditorGUILayout.Space(4f);
        EditorGUILayout.LabelField("Camera View", EditorStyles.boldLabel);
        cameraYaw = EditorGUILayout.Slider("Camera Yaw", cameraYaw, 0f, 360f);
        cameraPitch = EditorGUILayout.Slider("Camera Pitch", cameraPitch, -20f, 60f);

        EditorGUILayout.Space(4f);
        EditorGUILayout.LabelField("Model Rotation", EditorStyles.boldLabel);
        modelRotation = EditorGUILayout.Vector3Field("Model Rotation (X/Y/Z)", modelRotation);
        if (GUILayout.Button("Reset Model Rotation"))
            modelRotation = Vector3.zero;

        EditorGUILayout.Space(4f);
        EditorGUILayout.LabelField("Background", EditorStyles.boldLabel);
        transparentBackground = EditorGUILayout.Toggle("Transparent Background", transparentBackground);
        using (new EditorGUI.DisabledScope(transparentBackground))
        {
            backgroundColor = EditorGUILayout.ColorField("Background Color", backgroundColor);
        }

        prefabSourceMode = (PrefabSourceMode)EditorGUILayout.EnumPopup("Prefab Source", prefabSourceMode);
        bool settingsChanged = EditorGUI.EndChangeCheck();

        EditorGUILayout.Space(4f);
        EditorGUILayout.LabelField("Batch theo Item Type", EditorStyles.boldLabel);
        typeFilterIndex = Mathf.Clamp(typeFilterIndex, 0, TypeFilterLabels.Length - 1);
        typeFilterIndex = EditorGUILayout.Popup(
            new GUIContent("Item Type", "Chọn loại Item để tạo hoặc cập nhật hàng loạt (All = mọi loại)"),
            typeFilterIndex, TypeFilterLabels);
        skipItemsWithIcon = EditorGUILayout.Toggle(
            new GUIContent("Skip Items With Icon", "Bỏ qua item đã có icon"), skipItemsWithIcon);

        if (settingsChanged || NeedsPreviewRefresh())
            RefreshPreview();

        DrawPreviewSection();

        using (new EditorGUI.DisabledScope(selectedItem == null))
        {
            if (GUILayout.Button("Refresh Preview", GUILayout.Height(25f)))
                RefreshPreview();

            if (GUILayout.Button("Generate Selected Icon", GUILayout.Height(32f)))
                GenerateIcon(selectedItem, true);
        }

        string currentTypeLabel = TypeFilterLabels[Mathf.Clamp(typeFilterIndex, 0, TypeFilterLabels.Length - 1)];

        if (GUILayout.Button($"Generate Icons — {currentTypeLabel}", GUILayout.Height(32f)))
            GenerateAllIcons();

        if (GUILayout.Button($"Assign / Sync Existing Icons — {currentTypeLabel}", GUILayout.Height(28f)))
            SyncExistingIconsByType();

        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Auto Source Priority", EditorStyles.miniBoldLabel);
        EditorGUILayout.LabelField(
            "Armor → Armor Model (nếu có) • Held Model R (model_R / model) → Model L → Armor Model",
            EditorStyles.wordWrappedMiniLabel);

        if (selectedItem != null)
        {
            EditorGUILayout.LabelField("Selected Source", EditorStyles.miniBoldLabel);
            GameObject source = GetSourcePrefab(selectedItem);
            using (new EditorGUI.DisabledScope(true))
            {
                EditorGUILayout.ObjectField("Resolved Prefab", source, typeof(GameObject), false);
            }
        }
    }

    private void DrawPreviewSection()
    {
        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Model Preview", EditorStyles.boldLabel);

        EditorGUILayout.BeginVertical(EditorStyles.helpBox);
        Rect previewRect = GUILayoutUtility.GetRect(
            PreviewDisplaySize, PreviewDisplaySize,
            GUILayout.Width(PreviewDisplaySize), GUILayout.Height(PreviewDisplaySize));

        DrawCheckerboard(previewRect);

        if (previewTexture != null)
            GUI.DrawTexture(previewRect, previewTexture, ScaleMode.ScaleToFit, true);
        else
            GUI.Label(previewRect, "No model preview", EditorStyles.centeredGreyMiniLabel);

        EditorGUILayout.HelpBox(previewMessage, previewMessageType);
        EditorGUILayout.EndVertical();
    }

    private static void DrawCheckerboard(Rect rect)
    {
        const float cellSize = 16f;
        Color light = new Color(0.72f, 0.72f, 0.72f, 1f);
        Color dark = new Color(0.52f, 0.52f, 0.52f, 1f);

        int columns = Mathf.CeilToInt(rect.width / cellSize);
        int rows = Mathf.CeilToInt(rect.height / cellSize);

        for (int y = 0; y < rows; y++)
        {
            for (int x = 0; x < columns; x++)
            {
                Rect cell = new Rect(
                    rect.x + x * cellSize,
                    rect.y + y * cellSize,
                    Mathf.Min(cellSize, rect.width - x * cellSize),
                    Mathf.Min(cellSize, rect.height - y * cellSize));

                EditorGUI.DrawRect(cell, (x + y) % 2 == 0 ? light : dark);
            }
        }
    }

    // ─────────────────────────────────────────────────────────────────────────
    // Preview
    // ─────────────────────────────────────────────────────────────────────────
    private bool NeedsPreviewRefresh()
    {
        return !previewCacheInitialized ||
               selectedItem != lastPreviewItem ||
               prefabSourceMode != lastPreviewSourceMode ||
               imageSize != lastPreviewImageSize ||
               !Mathf.Approximately(padding, lastPreviewPadding) ||
               !Mathf.Approximately(cameraYaw, lastPreviewYaw) ||
               !Mathf.Approximately(cameraPitch, lastPreviewPitch) ||
               modelRotation != lastPreviewModelRotation ||
               transparentBackground != lastPreviewTransparentBackground ||
               backgroundColor != lastPreviewBackgroundColor;
    }

    private void RememberPreviewSettings()
    {
        previewCacheInitialized = true;
        lastPreviewItem = selectedItem;
        lastPreviewSourceMode = prefabSourceMode;
        lastPreviewImageSize = imageSize;
        lastPreviewPadding = padding;
        lastPreviewYaw = cameraYaw;
        lastPreviewPitch = cameraPitch;
        lastPreviewModelRotation = modelRotation;
        lastPreviewTransparentBackground = transparentBackground;
        lastPreviewBackgroundColor = backgroundColor;
    }

    private void RefreshPreview()
    {
        RememberPreviewSettings();
        ClearPreviewTexture();

        if (selectedItem == null)
        {
            previewMessage = "Select an Item above.";
            previewMessageType = MessageType.Info;
            Repaint();
            return;
        }

        GameObject sourcePrefab = GetSourcePrefab(selectedItem);
        if (sourcePrefab == null)
        {
            previewMessage = "No prefab found. Assign Model / Model R / Model L / Armor Model in the Item, or choose the matching source mode.";
            previewMessageType = MessageType.Warning;
            Repaint();
            return;
        }

        bool iconModel = IsIconModel(sourcePrefab);
        if (iconModel && selectedItem.icon == null)
        {
            previewMessage = "Model thuần icon (ItemIconModel): sprite lấy từ Item.icon nhưng Icon đang trống. Gán Icon cho item (không thể tạo Icon từ chính model này).";
            previewMessageType = MessageType.Warning;
            Repaint();
            return;
        }

        try
        {
            previewTexture = RenderPrefabToTexture(sourcePrefab, PreviewDisplaySize, selectedItem);
            previewMessage = iconModel
                ? $"Model thuần icon ({sourcePrefab.name}): đang hiển thị Icon có sẵn của item — không cần Generate."
                : $"Preview source: {sourcePrefab.name}";
            previewMessageType = MessageType.Info;
        }
        catch (Exception exception)
        {
            previewMessage = "Preview failed: " + exception.Message;
            previewMessageType = MessageType.Error;
            Debug.LogError(
                $"Item Icon Generator preview failed for '{selectedItem.name}' using '{sourcePrefab.name}': {exception}",
                selectedItem);
        }

        Repaint();
    }

    private void ClearPreviewTexture()
    {
        if (previewTexture != null)
        {
            UnityEngine.Object.DestroyImmediate(previewTexture);
            previewTexture = null;
        }
    }

    // ─────────────────────────────────────────────────────────────────────────
    // Generate & Sync Batch by ItemType
    // ─────────────────────────────────────────────────────────────────────────
    private List<Item> CollectItemsByFilter()
    {
        string[] guids = AssetDatabase.FindAssets("t:Item");
        List<Item> items = new List<Item>();
        foreach (string guid in guids)
        {
            Item item = AssetDatabase.LoadAssetAtPath<Item>(AssetDatabase.GUIDToAssetPath(guid));
            if (item != null && MatchesTypeFilter(item))
                items.Add(item);
        }
        return items;
    }

    private string GetIconAssetPath(Item item)
    {
        string baseName = string.IsNullOrWhiteSpace(item.itemName) ? item.name : item.itemName;
        string assetName = SanitizeFileName(baseName);
        if (!string.IsNullOrWhiteSpace(item.itemID))
            assetName += "_" + SanitizeFileName(item.itemID);

        return $"{outputFolder}/{assetName}.png";
    }

    private void SyncExistingIconsByType()
    {
        string typeLabel = TypeFilterLabels[Mathf.Clamp(typeFilterIndex, 0, TypeFilterLabels.Length - 1)];
        List<Item> items = CollectItemsByFilter();

        if (items.Count == 0)
        {
            EditorUtility.DisplayDialog("Sync Icons", $"No items of type '{typeLabel}' found.", "OK");
            return;
        }

        int assignedCount = 0;
        int missingPngCount = 0;

        try
        {
            for (int i = 0; i < items.Count; i++)
            {
                Item item = items[i];
                if (skipItemsWithIcon && item.icon != null)
                    continue;
                if (IsIconModel(GetSourcePrefab(item)))
                    continue;   // model thuần icon: Icon do người làm gán tay, không đồng bộ từ PNG đã tạo

                string path = GetIconAssetPath(item);
                Sprite sprite = AssetDatabase.LoadAssetAtPath<Sprite>(path);
                if (sprite == null)
                {
                    missingPngCount++;
                    continue;
                }

                if (item.icon != sprite)
                {
                    Undo.RecordObject(item, "Sync Item Icon");
                    item.icon = sprite;
                    EditorUtility.SetDirty(item);
                    assignedCount++;
                }
            }
        }
        finally
        {
            AssetDatabase.SaveAssets();
        }

        EditorUtility.DisplayDialog(
            "Sync Icons Complete",
            $"Type: {typeLabel}\nUpdated Item.icon: {assignedCount}\nPNG not found yet: {missingPngCount}",
            "OK");
    }

    private void GenerateAllIcons()
    {
        if (!EnsureOutputFolder())
            return;

        string typeLabel = TypeFilterLabels[Mathf.Clamp(typeFilterIndex, 0, TypeFilterLabels.Length - 1)];
        List<Item> items = CollectItemsByFilter();

        if (items.Count == 0)
        {
            EditorUtility.DisplayDialog("Generate Icons", $"No items of type '{typeLabel}' found.", "OK");
            return;
        }

        string overwriteNote = skipItemsWithIcon
            ? "Items that already have an icon will be skipped."
            : "Existing icons will be replaced.";
        if (!EditorUtility.DisplayDialog(
                "Generate Icons",
                $"Generate icons for {items.Count} item(s) of type '{typeLabel}'?\n{overwriteNote}",
                "Generate", "Cancel"))
            return;

        int generatedCount = 0;
        int skippedCount = 0;
        int failedCount = 0;

        try
        {
            for (int i = 0; i < items.Count; i++)
            {
                Item item = items[i];

                bool cancel = EditorUtility.DisplayCancelableProgressBar(
                    $"Generating Item Icons ({typeLabel})",
                    GetItemLabel(item),
                    (float)i / items.Count);

                if (cancel)
                    break;

                GameObject batchSource = GetSourcePrefab(item);
                if ((skipItemsWithIcon && item.icon != null) || batchSource == null || IsIconModel(batchSource))
                {
                    skippedCount++;
                    continue;
                }

                if (GenerateIcon(item, false))
                    generatedCount++;
                else
                    failedCount++;
            }
        }
        finally
        {
            EditorUtility.ClearProgressBar();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
        }

        Debug.Log($"Item Icon Generator ({typeLabel}): generated {generatedCount}, skipped {skippedCount}, failed {failedCount}.");
        EditorUtility.DisplayDialog(
            "Item Icon Generation Complete",
            $"Type: {typeLabel}\nGenerated: {generatedCount}\nSkipped (no prefab / already has icon / icon model): {skippedCount}\nFailed: {failedCount}\nOutput: {outputFolder}",
            "OK");
    }

    private bool GenerateIcon(Item item, bool showDialog)
    {
        if (item == null)
            return false;

        if (!EnsureOutputFolder())
            return false;

        GameObject sourcePrefab = GetSourcePrefab(item);
        if (sourcePrefab == null)
        {
            Debug.LogWarning(
                $"Item Icon Generator: No prefab assigned for '{item.name}'. Assign Model / Model R / Model L / Armor Model.",
                item);
            if (showDialog)
                EditorUtility.DisplayDialog("Missing Prefab", $"No source prefab is assigned for {item.name}.", "OK");
            return false;
        }

        // Model thuần icon: hình của model chính là Item.icon → tạo icon từ model là vòng tròn, không làm
        if (IsIconModel(sourcePrefab))
        {
            Debug.Log($"Item Icon Generator: '{item.name}' dùng model thuần icon (ItemIconModel) — dùng Icon có sẵn, bỏ qua.", item);
            if (showDialog)
                EditorUtility.DisplayDialog(
                    "Model thuần icon",
                    $"{item.name} dùng model thuần icon (ItemIconModel): hình của model lấy từ Item.icon nên không cần / không thể tạo icon từ model.\n\nHãy gán Icon thủ công cho item.",
                    "OK");
            return false;
        }

        byte[] pngBytes;
        Texture2D renderedTexture = null;
        try
        {
            renderedTexture = RenderPrefabToTexture(sourcePrefab, imageSize, item);
            pngBytes = renderedTexture.EncodeToPNG();
        }
        catch (Exception exception)
        {
            Debug.LogError(
                $"Item Icon Generator failed for '{item.name}' using '{sourcePrefab.name}': {exception}",
                item);
            if (showDialog)
                EditorUtility.DisplayDialog("Render Failed", exception.Message, "OK");
            return false;
        }
        finally
        {
            if (renderedTexture != null)
                UnityEngine.Object.DestroyImmediate(renderedTexture);
        }

        if (pngBytes == null || pngBytes.Length == 0)
        {
            Debug.LogError($"Item Icon Generator: Failed to encode '{item.name}' as PNG.", item);
            return false;
        }

        string assetPath = GetIconAssetPath(item);
        string absolutePath = Path.Combine(
            Application.dataPath,
            assetPath.Substring("Assets/".Length));

        Directory.CreateDirectory(Path.GetDirectoryName(absolutePath));
        File.WriteAllBytes(absolutePath, pngBytes);
        AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);

        TextureImporter importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
        if (importer != null)
        {
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.alphaIsTransparency = true;
            importer.mipmapEnabled = false;
            importer.filterMode = FilterMode.Bilinear;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.SaveAndReimport();
        }

        Sprite generatedSprite = AssetDatabase.LoadAssetAtPath<Sprite>(assetPath);
        if (generatedSprite == null)
        {
            Debug.LogError(
                $"Item Icon Generator: PNG was saved, but Unity could not load it as a Sprite: {assetPath}",
                item);
            return false;
        }

        Undo.RecordObject(item, "Generate Item Icon");
        item.icon = generatedSprite;
        EditorUtility.SetDirty(item);
        AssetDatabase.SaveAssets();

        Debug.Log($"Generated icon for '{item.name}': {assetPath}", item);

        if (showDialog)
            EditorUtility.DisplayDialog(
                "Item Icon Generated",
                $"Saved Sprite:\n{assetPath}\n\nAssigned it to {item.name}.icon.",
                "OK");

        return true;
    }

    private static string GetItemLabel(Item item)
    {
        return string.IsNullOrWhiteSpace(item.itemName) ? item.name : item.itemName;
    }

    // ─────────────────────────────────────────────────────────────────────────
    // Source prefab
    // ─────────────────────────────────────────────────────────────────────────
    private GameObject GetSourcePrefab(Item item)
    {
        switch (prefabSourceMode)
        {
            case PrefabSourceMode.HeldModelRight: return item.HeldModelR;
            case PrefabSourceMode.HeldModelLeft: return item.model_L;
            case PrefabSourceMode.WorldModel: return item.model;
            case PrefabSourceMode.ArmorModel: return item.armor_Model;

            default:
                if (item._itemType == ItemType.Armor && item.armor_Model != null)
                    return item.armor_Model;
                if (item.HeldModelR != null)
                    return item.HeldModelR;
                if (item.model_L != null)
                    return item.model_L;
                return item.armor_Model;
        }
    }

    /// <summary>Prefab chỉ là khung hiển thị Item.icon (có ItemIconModel): sprite chỉ có lúc chạy, nên không render trực tiếp được.</summary>
    private static bool IsIconModel(GameObject prefab)
    {
        return prefab != null && prefab.GetComponentInChildren<ItemIconModel>(true) != null;
    }

    private bool EnsureOutputFolder()
    {
        outputFolder = (outputFolder ?? string.Empty).Replace('\\', '/').TrimEnd('/');

        if (string.IsNullOrWhiteSpace(outputFolder) ||
            !(outputFolder == "Assets" || outputFolder.StartsWith("Assets/", StringComparison.Ordinal)))
        {
            EditorUtility.DisplayDialog(
                "Invalid Output Folder",
                "The output folder must be inside the Unity project Assets folder, for example Assets/Generated/ItemIcons.",
                "OK");
            return false;
        }

        string[] segments = outputFolder.Split('/');
        string currentPath = segments[0];

        for (int i = 1; i < segments.Length; i++)
        {
            string nextPath = currentPath + "/" + segments[i];
            if (!AssetDatabase.IsValidFolder(nextPath))
                AssetDatabase.CreateFolder(currentPath, segments[i]);
            currentPath = nextPath;
        }

        return AssetDatabase.IsValidFolder(outputFolder);
    }

    // ─────────────────────────────────────────────────────────────────────────
    // Render (hỗ trợ nền trong suốt thật sự qua RenderTexture RGBA32)
    // ─────────────────────────────────────────────────────────────────────────
    private Texture2D RenderPrefabToTexture(GameObject prefab, int requestedSize, Item owner = null)
    {
        if (prefab == null)
            throw new ArgumentNullException(nameof(prefab));

        int safeSize = Mathf.Clamp(requestedSize, 32, 4096);
        PreviewRenderUtility preview = null;
        RenderTexture renderTarget = null;
        Texture2D texture = null;
        RenderTexture previousActive = RenderTexture.active;

        try
        {
            preview = new PreviewRenderUtility();
            Color clearColor = transparentBackground
                ? new Color(0f, 0f, 0f, 0f)
                : new Color(backgroundColor.r, backgroundColor.g, backgroundColor.b, 1f);

            preview.camera.cameraType = CameraType.Preview;
            preview.camera.enabled = false;
            preview.camera.clearFlags = CameraClearFlags.SolidColor;
            preview.camera.backgroundColor = clearColor;
            preview.camera.orthographic = true;
            preview.camera.aspect = 1f;
            preview.camera.nearClipPlane = 0.01f;
            preview.camera.farClipPlane = 10000f;
            preview.camera.allowHDR = false;
            preview.camera.allowMSAA = false;
            preview.camera.useOcclusionCulling = false;
            preview.camera.cullingMask = ~0;
            preview.ambientColor = new Color(0.55f, 0.55f, 0.55f, 1f);

            if (preview.lights != null && preview.lights.Length > 0)
            {
                preview.lights[0].intensity = 1.25f;
                preview.lights[0].color = Color.white;
                preview.lights[0].transform.rotation = Quaternion.Euler(35f, -30f, 0f);
                preview.lights[0].shadows = LightShadows.None;
            }

            if (preview.lights != null && preview.lights.Length > 1)
            {
                preview.lights[1].intensity = 0.65f;
                preview.lights[1].color = Color.white;
                preview.lights[1].transform.rotation = Quaternion.Euler(20f, 145f, 0f);
                preview.lights[1].shadows = LightShadows.None;
            }

            GameObject instance = UnityEngine.Object.Instantiate(prefab);
            if (instance == null)
                throw new InvalidOperationException("Unity could not instantiate this prefab for preview rendering.");

            instance.name = prefab.name + "__PreviewInstance__";
            instance.hideFlags = HideFlags.HideAndDontSave;
            ItemIconModel.Apply(instance, owner);   // model thuần icon: gán sprite từ Item.icon trước khi đo bounds
            instance.transform.rotation = Quaternion.Euler(modelRotation) * instance.transform.rotation;

            preview.AddSingleGO(instance);

            foreach (MonoBehaviour script in instance.GetComponentsInChildren<MonoBehaviour>(true))
                if (script != null) script.enabled = false;

            foreach (Animator animator in instance.GetComponentsInChildren<Animator>(true))
                if (animator != null) animator.enabled = false;

            foreach (Collider collider in instance.GetComponentsInChildren<Collider>(true))
                if (collider != null) collider.enabled = false;

            foreach (Collider2D collider2D in instance.GetComponentsInChildren<Collider2D>(true))
                if (collider2D != null) collider2D.enabled = false;

            foreach (Rigidbody body in instance.GetComponentsInChildren<Rigidbody>(true))
            {
                if (body != null)
                {
                    body.isKinematic = true;
                    body.useGravity = false;
                }
            }

            foreach (Rigidbody2D body2D in instance.GetComponentsInChildren<Rigidbody2D>(true))
                if (body2D != null) body2D.simulated = false;

            foreach (ParticleSystem particles in instance.GetComponentsInChildren<ParticleSystem>(true))
                if (particles != null) particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            Bounds bounds = GetRendererBounds(instance);
            Quaternion cameraRotation = Quaternion.Euler(cameraPitch, cameraYaw, 0f);
            Quaternion inverseRotation = Quaternion.Inverse(cameraRotation);
            float maxHorizontal = 0f;
            float maxVertical = 0f;

            foreach (Vector3 corner in GetBoundsCorners(bounds))
            {
                Vector3 local = inverseRotation * (corner - bounds.center);
                maxHorizontal = Mathf.Max(maxHorizontal, Mathf.Abs(local.x));
                maxVertical = Mathf.Max(maxVertical, Mathf.Abs(local.y));
            }

            preview.camera.transform.rotation = cameraRotation;
            preview.camera.orthographicSize = Mathf.Max(0.01f, Mathf.Max(maxHorizontal, maxVertical) * padding);

            float distance = Mathf.Max(bounds.extents.magnitude * 2f + 1f, 2f);
            preview.camera.transform.position = bounds.center - cameraRotation * Vector3.forward * distance;

            renderTarget = new RenderTexture(safeSize, safeSize, 24, RenderTextureFormat.ARGB32);
            renderTarget.Create();

            preview.camera.targetTexture = renderTarget;
            RenderTexture.active = renderTarget;
            GL.Clear(true, true, clearColor);
            preview.camera.Render();

            texture = new Texture2D(safeSize, safeSize, TextureFormat.RGBA32, false);
            texture.ReadPixels(new Rect(0f, 0f, safeSize, safeSize), 0, 0, false);
            texture.Apply(false, false);

            preview.camera.targetTexture = null;

            if (transparentBackground)
            {
                Color32[] pixels = texture.GetPixels32();
                bool anyVisible = false;
                for (int i = 0; i < pixels.Length; i++)
                {
                    if (pixels[i].a > 8) { anyVisible = true; break; }
                }

                if (!anyVisible)
                {
                    UnityEngine.Object.DestroyImmediate(texture);
                    texture = null;
                    throw new InvalidOperationException(
                        "The prefab has renderers, but the rendered image is fully transparent. Check the sprite/material/shader, camera framing, and active render pipeline (URP/HDRP: make sure it is assigned in Project Settings > Graphics).");
                }
            }

            texture.name = "__ItemIconPreviewTexture__";
            return texture;
        }
        catch
        {
            if (texture != null)
                UnityEngine.Object.DestroyImmediate(texture);
            throw;
        }
        finally
        {
            RenderTexture.active = previousActive;
            if (preview != null && preview.camera != null)
                preview.camera.targetTexture = null;
            if (renderTarget != null)
            {
                renderTarget.Release();
                UnityEngine.Object.DestroyImmediate(renderTarget);
            }
            if (preview != null)
                preview.Cleanup();
        }
    }

    private static Bounds GetRendererBounds(GameObject root)
    {
        Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
        bool foundRenderer = false;
        Bounds bounds = new Bounds(root.transform.position, Vector3.zero);

        foreach (Renderer renderer in renderers)
        {
            if (renderer == null || !renderer.enabled || !renderer.gameObject.activeInHierarchy)
                continue;

            if (!foundRenderer)
            {
                bounds = renderer.bounds;
                foundRenderer = true;
            }
            else
            {
                bounds.Encapsulate(renderer.bounds);
            }
        }

        if (!foundRenderer)
            throw new InvalidOperationException(
                "The selected prefab has no active, enabled Renderer. Check that its visual uses SpriteRenderer, MeshRenderer, SkinnedMeshRenderer, or another Renderer component.");

        return bounds;
    }

    private static Vector3[] GetBoundsCorners(Bounds bounds)
    {
        Vector3 min = bounds.min;
        Vector3 max = bounds.max;

        return new[]
        {
            new Vector3(min.x, min.y, min.z),
            new Vector3(min.x, min.y, max.z),
            new Vector3(min.x, max.y, min.z),
            new Vector3(min.x, max.y, max.z),
            new Vector3(max.x, min.y, min.z),
            new Vector3(max.x, min.y, max.z),
            new Vector3(max.x, max.y, min.z),
            new Vector3(max.x, max.y, max.z)
        };
    }

    private static string SanitizeFileName(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return "Item";

        char[] invalidCharacters = { '\\', '/', ':', '*', '?', '"', '<', '>', '|', '\n', '\r', '\t' };
        foreach (char invalidCharacter in invalidCharacters)
            value = value.Replace(invalidCharacter, '_');

        foreach (char character in Path.GetInvalidFileNameChars())
            value = value.Replace(character, '_');

        value = value.Trim().Replace(' ', '_');
        return string.IsNullOrEmpty(value) ? "Item" : value;
    }
}