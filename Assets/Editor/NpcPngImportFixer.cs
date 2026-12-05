#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Menu: Tools → NPC → PNG Import Fixer.
/// Sửa hàng loạt import settings của các png trong một folder (pixel art): Texture Type, Point filter,
/// không nén, không mipmap, PPU, Read/Write... Không tạo file mới, không đụng tới slice đã có.
/// Cũng có thể bấm chuột phải folder → "NPC/Fix PNG Import Settings" để áp thẳng cho folder đó.
/// </summary>
public class NpcPngImportFixer : EditorWindow
{
    private string folder = "Assets/Sprites/Npc";
    private bool recursive = true;

    private bool setTextureType = true;
    private TextureImporterType textureType = TextureImporterType.Sprite;
    private bool setPpu = true;
    private int ppu = 100;
    private bool setFilter = true;
    private FilterMode filter = FilterMode.Point;
    private bool setCompression = true;
    private bool noMipmap = true;
    private bool setReadWrite = false;
    private bool readWrite = false;
    private bool clampWrap = true;
    private bool alphaIsTransparency = true;
    private string log = "";

    [MenuItem("Tools/NPC/PNG Import Fixer")]
    private static void Open() => GetWindow<NpcPngImportFixer>("PNG Import Fixer");

    [MenuItem("Assets/NPC/Fix PNG Import Settings")]
    private static void FixSelectedFolder()
    {
        string path = AssetDatabase.GetAssetPath(Selection.activeObject);
        if (!AssetDatabase.IsValidFolder(path)) { Debug.LogWarning("[PNG Import Fixer] Chọn một folder."); return; }
        var w = CreateInstance<NpcPngImportFixer>();
        w.folder = path;
        Debug.Log("[PNG Import Fixer] " + w.Apply());
        DestroyImmediate(w);
    }

    [MenuItem("Assets/NPC/Fix PNG Import Settings", true)]
    private static bool FixSelectedFolderValidate() => AssetDatabase.IsValidFolder(AssetDatabase.GetAssetPath(Selection.activeObject));

    private void OnGUI()
    {
        folder = EditorGUILayout.TextField("Folder", folder);
        recursive = EditorGUILayout.Toggle("Gồm folder con", recursive);
        EditorGUILayout.Space();

        setTextureType = EditorGUILayout.Toggle("Đặt Texture Type", setTextureType);
        if (setTextureType) textureType = (TextureImporterType)EditorGUILayout.EnumPopup("   Texture Type", textureType);
        setPpu = EditorGUILayout.Toggle("Đặt Pixels Per Unit", setPpu);
        if (setPpu) ppu = EditorGUILayout.IntField("   PPU", ppu);
        setFilter = EditorGUILayout.Toggle("Đặt Filter Mode", setFilter);
        if (setFilter) filter = (FilterMode)EditorGUILayout.EnumPopup("   Filter", filter);
        setCompression = EditorGUILayout.Toggle("Không nén (Uncompressed)", setCompression);
        noMipmap = EditorGUILayout.Toggle("Tắt Mipmap", noMipmap);
        clampWrap = EditorGUILayout.Toggle("Wrap Mode = Clamp", clampWrap);
        alphaIsTransparency = EditorGUILayout.Toggle("Alpha Is Transparency", alphaIsTransparency);
        setReadWrite = EditorGUILayout.Toggle("Đặt Read/Write", setReadWrite);
        if (setReadWrite) readWrite = EditorGUILayout.Toggle("   Read/Write Enabled", readWrite);

        EditorGUILayout.Space();
        if (GUILayout.Button("Apply")) log = Apply();
        if (!string.IsNullOrEmpty(log)) EditorGUILayout.HelpBox(log, MessageType.Info);
    }

    private string Apply()
    {
        if (!AssetDatabase.IsValidFolder(folder)) return "Không có folder: " + folder;

        string[] guids = AssetDatabase.FindAssets("t:Texture2D", new[] { folder });
        int changed = 0, total = 0;

        try
        {
            AssetDatabase.StartAssetEditing();
            foreach (string guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (!path.EndsWith(".png", System.StringComparison.OrdinalIgnoreCase)) continue;
                if (!recursive && Path.GetDirectoryName(path).Replace('\\', '/') != folder) continue;

                var imp = AssetImporter.GetAtPath(path) as TextureImporter;
                if (imp == null) continue;
                total++;

                bool dirty = false;
                if (setTextureType && imp.textureType != textureType) { imp.textureType = textureType; dirty = true; }
                if (setPpu && imp.textureType == TextureImporterType.Sprite && !Mathf.Approximately(imp.spritePixelsPerUnit, ppu)) { imp.spritePixelsPerUnit = ppu; dirty = true; }
                if (setFilter && imp.filterMode != filter) { imp.filterMode = filter; dirty = true; }
                if (setCompression && imp.textureCompression != TextureImporterCompression.Uncompressed) { imp.textureCompression = TextureImporterCompression.Uncompressed; dirty = true; }
                if (noMipmap && imp.mipmapEnabled) { imp.mipmapEnabled = false; dirty = true; }
                if (clampWrap && imp.wrapMode != TextureWrapMode.Clamp) { imp.wrapMode = TextureWrapMode.Clamp; dirty = true; }
                if (alphaIsTransparency && !imp.alphaIsTransparency) { imp.alphaIsTransparency = true; dirty = true; }
                if (setReadWrite && imp.isReadable != readWrite) { imp.isReadable = readWrite; dirty = true; }

                if (dirty) { imp.SaveAndReimport(); changed++; }
            }
        }
        finally { AssetDatabase.StopAssetEditing(); }

        AssetDatabase.SaveAssets();
        return $"Đã sửa {changed}/{total} file png trong {folder}.";
    }
}
#endif
