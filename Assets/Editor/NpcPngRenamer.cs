#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Menu: Tools → NPC → PNG Renamer (hoặc chuột phải folder → NPC → Renumber PNGs).
/// Đánh số lại mọi png trong 1 folder (Outfit / Leg / Hair): Prefix_01, Prefix_02... theo thứ tự tên hiện tại.
/// - Đổi tên bằng AssetDatabase.RenameAsset nên GUID giữ nguyên, mọi tham chiếu (prefab, profile) không mất.
/// - Slice của png được đổi theo tên file mới: "Cũ_0" → "Mới_0" (spriteID giữ nguyên nên tham chiếu sprite không mất).
/// </summary>
public class NpcPngRenamer : EditorWindow
{
    private string folder = "Assets/Sprites/Npc/Outfit";
    private string prefix = "Outfit";
    private int startIndex = 1;
    private int minDigits = 2;
    private Vector2 scroll;
    private string log = "";

    [MenuItem("Tools/NPC/PNG Renamer")]
    private static void Open() => GetWindow<NpcPngRenamer>("PNG Renamer");

    [MenuItem("Assets/NPC/Renumber PNGs")]
    private static void OpenForSelected()
    {
        var w = GetWindow<NpcPngRenamer>("PNG Renamer");
        string path = AssetDatabase.GetAssetPath(Selection.activeObject);
        if (AssetDatabase.IsValidFolder(path)) { w.folder = path; w.prefix = Path.GetFileName(path); }
    }

    private void OnGUI()
    {
        folder = EditorGUILayout.TextField("Folder", folder);
        prefix = EditorGUILayout.TextField("Prefix", prefix);
        startIndex = EditorGUILayout.IntField("Số bắt đầu", startIndex);
        minDigits = Mathf.Clamp(EditorGUILayout.IntField("Số chữ số tối thiểu", minDigits), 1, 6);

        var plan = Plan();
        EditorGUILayout.LabelField($"{plan.Count} file (không gồm folder con)", EditorStyles.boldLabel);
        scroll = EditorGUILayout.BeginScrollView(scroll, GUILayout.MaxHeight(220));
        foreach (var p in plan)
            EditorGUILayout.LabelField(p.oldName + "  →  " + p.newName + (p.oldName == p.newName ? "  (giữ)" : ""));
        EditorGUILayout.EndScrollView();

        using (new EditorGUI.DisabledScope(plan.Count == 0 || string.IsNullOrWhiteSpace(prefix)))
            if (GUILayout.Button("Rename")) log = Apply(plan);

        EditorGUILayout.Space();
        EditorGUILayout.HelpBox("Đồng bộ tên slice (sprite sinh ra từ png) theo tên file png: \"tênfile_0\", \"tênfile_1\"... " +
                                "Slice đã có đuôi _số thì giữ số; chưa có thì đánh theo vị trí (trên→dưới, trái→phải).", MessageType.None);
        if (GUILayout.Button("Sync slice names to file name")) log = SyncSliceNames();
        if (!string.IsNullOrEmpty(log)) EditorGUILayout.HelpBox(log, MessageType.Info);
    }

    private struct Item { public string path, oldName, newName; }

    private List<Item> Plan()
    {
        var list = new List<Item>();
        if (!AssetDatabase.IsValidFolder(folder)) return list;

        var paths = AssetDatabase.FindAssets("t:Texture2D", new[] { folder })
            .Select(AssetDatabase.GUIDToAssetPath)
            .Where(p => p.EndsWith(".png", System.StringComparison.OrdinalIgnoreCase) &&
                        Path.GetDirectoryName(p).Replace('\\', '/') == folder)
            .ToList();
        paths.Sort((a, b) => EditorUtility.NaturalCompare(Path.GetFileNameWithoutExtension(a), Path.GetFileNameWithoutExtension(b)));

        int digits = Mathf.Max(minDigits, (startIndex + paths.Count).ToString().Length);
        for (int i = 0; i < paths.Count; i++)
        {
            string old = Path.GetFileNameWithoutExtension(paths[i]);
            list.Add(new Item { path = paths[i], oldName = old, newName = prefix.Trim() + "_" + (startIndex + i).ToString("D" + digits) });
        }
        return list;
    }

    private string Apply(List<Item> plan)
    {
        int renamed = 0;
        var errors = new List<string>();
        string stamp = "__rn" + System.Guid.NewGuid().ToString("N").Substring(0, 6) + "_";

        try
        {
            AssetDatabase.StartAssetEditing();
            // Lượt 1: đổi sang tên tạm để tên mới không đụng file cũ chưa được đổi
            for (int i = 0; i < plan.Count; i++)
            {
                if (plan[i].oldName == plan[i].newName) continue;
                string err = AssetDatabase.RenameAsset(plan[i].path, stamp + i);
                if (!string.IsNullOrEmpty(err)) errors.Add(plan[i].oldName + ": " + err);
            }
        }
        finally { AssetDatabase.StopAssetEditing(); }
        AssetDatabase.Refresh();

        // Lượt 2: tên tạm → tên cuối
        for (int i = 0; i < plan.Count; i++)
        {
            if (plan[i].oldName == plan[i].newName) continue;
            string tmpPath = folder + "/" + stamp + i + ".png";
            string err = AssetDatabase.RenameAsset(tmpPath, plan[i].newName);
            if (!string.IsNullOrEmpty(err)) { errors.Add(plan[i].newName + ": " + err); continue; }
            renamed++;

            FixSliceNames(folder + "/" + plan[i].newName + ".png", plan[i].oldName, plan[i].newName);
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        return $"Đã đổi {renamed} file." + (errors.Count > 0 ? "\nLỗi: " + string.Join("; ", errors) : "") +
               "\nNếu dùng NpcGenderProfile: bấm Import (Replace) lại để nhãn outfit khớp tên mới.";
    }

#pragma warning disable 618
    private string SyncSliceNames()
    {
        if (!AssetDatabase.IsValidFolder(folder)) return "Không có folder: " + folder;
        int files = 0, slices = 0;
        foreach (string guid in AssetDatabase.FindAssets("t:Texture2D", new[] { folder }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (!path.EndsWith(".png", System.StringComparison.OrdinalIgnoreCase)) continue;
            if (Path.GetDirectoryName(path).Replace('\\', '/') != folder) continue;

            var imp = AssetImporter.GetAtPath(path) as TextureImporter;
            if (imp == null || imp.spriteImportMode != SpriteImportMode.Multiple) continue;

            string file = Path.GetFileNameWithoutExtension(path);
            SpriteMetaData[] sheet = imp.spritesheet;   // sửa trên bản sao → spriteID giữ nguyên
            var order = Enumerable.Range(0, sheet.Length)
                .OrderByDescending(i => Mathf.Round(sheet[i].rect.y)).ThenBy(i => sheet[i].rect.x).ToList();

            bool dirty = false;
            for (int k = 0; k < order.Count; k++)
            {
                int i = order[k];
                string n = sheet[i].name;
                int u = n.LastIndexOf('_');
                string suffix = (u >= 0 && u < n.Length - 1 && n.Substring(u + 1).All(char.IsDigit)) ? n.Substring(u + 1) : k.ToString();
                string target = file + "_" + suffix;
                if (n != target) { sheet[i].name = target; dirty = true; slices++; }
            }
            if (dirty) { imp.spritesheet = sheet; imp.SaveAndReimport(); files++; }
        }
        AssetDatabase.SaveAssets();
        return $"Đã đổi tên {slices} slice trong {files} file png.";
    }

    private static void FixSliceNames(string path, string oldName, string newName)
    {
        var imp = AssetImporter.GetAtPath(path) as TextureImporter;
        if (imp == null || imp.spriteImportMode != SpriteImportMode.Multiple) return;

        SpriteMetaData[] sheet = imp.spritesheet;   // sửa trên bản sao → spriteID giữ nguyên
        bool dirty = false;
        for (int i = 0; i < sheet.Length; i++)
        {
            if (sheet[i].name.StartsWith(oldName))
            {
                sheet[i].name = newName + sheet[i].name.Substring(oldName.Length);
                dirty = true;
            }
        }
        if (!dirty) return;
        imp.spritesheet = sheet;
        imp.SaveAndReimport();
    }
#pragma warning restore 618
}
#endif
