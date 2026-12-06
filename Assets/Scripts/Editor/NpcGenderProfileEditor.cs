#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Inspector cho NpcGenderProfile: nút import nhanh sprite từ spriteFolder/{Outfit,Leg,Hair}.
/// - Outfit: mỗi file png đã slice → sprite "..._0" = body, "..._1" = hand.
/// - Leg / Hair: mỗi file png = 1 sprite (file có slice thì lấy sprite đầu tiên, "_0").
/// </summary>
[CustomEditor(typeof(NpcGenderProfile))]
public class NpcGenderProfileEditor : Editor
{
    private string _log = "";

    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();

        var profile = (NpcGenderProfile)target;
        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Import Sprites", EditorStyles.boldLabel);
        EditorGUILayout.HelpBox(
            "Đọc " + profile.spriteFolder + "/Outfit, /Leg, /Hair.\nOutfit: sprite _0 = body, _1 = hand.\n" +
            "Replace: dựng lại danh sách theo thư mục (giữ animatorController của outfit trùng tên file).\n" +
            "Add new: chỉ thêm file chưa có, không xoá gì.", MessageType.None);

        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("Import (Replace)")) Import(profile, true);
            if (GUILayout.Button("Import (Add new only)")) Import(profile, false);
        }

        if (!string.IsNullOrEmpty(_log)) EditorGUILayout.HelpBox(_log, MessageType.Info);
    }

    private void Import(NpcGenderProfile profile, bool replace)
    {
        string root = profile.spriteFolder.TrimEnd('/', '\\');
        if (!AssetDatabase.IsValidFolder(root))
        {
            _log = "Không có thư mục: " + root;
            return;
        }

        Undo.RecordObject(profile, "Import NPC sprites");
        var sb = new System.Text.StringBuilder();

        // ── Outfit ──
        var outfits = new List<NpcOutfit>();
        var skipped = new List<string>();
        foreach (string path in PngPaths(root + "/Outfit"))
        {
            List<Sprite> sprites = SpritesAt(path);
            Sprite body = sprites.FirstOrDefault(x => x.name.EndsWith("_0"));
            Sprite hand = sprites.FirstOrDefault(x => x.name.EndsWith("_1"));
            if (body == null || hand == null) { skipped.Add(Path.GetFileName(path)); continue; }
            outfits.Add(new NpcOutfit { label = Path.GetFileNameWithoutExtension(path), bodySprite = body, handSprite = hand });
        }

        if (replace)
        {
            foreach (var o in outfits)
            {
                var old = profile.outfits.Find(x => x.label == o.label);
                if (old != null) o.animatorController = old.animatorController;
            }
            profile.outfits = outfits;
        }
        else
        {
            foreach (var o in outfits)
                if (!profile.outfits.Exists(x => x.label == o.label || x.bodySprite == o.bodySprite)) profile.outfits.Add(o);
        }
        sb.AppendLine($"Outfit: {outfits.Count} bộ" + (skipped.Count > 0 ? $" (bỏ qua thiếu _0/_1: {string.Join(", ", skipped)})" : ""));

        // ── Leg / Hair ──
        sb.AppendLine("Leg: " + ImportSingle(root + "/Leg", profile.legs, replace));
        sb.AppendLine("Hair: " + ImportSingle(root + "/Hair", profile.hairs, replace));

        EditorUtility.SetDirty(profile);
        AssetDatabase.SaveAssets();
        _log = sb.ToString().TrimEnd();
    }

    private static string ImportSingle(string folder, List<Sprite> list, bool replace)
    {
        if (!AssetDatabase.IsValidFolder(folder)) return "không có thư mục " + folder;

        var found = new List<Sprite>();
        foreach (string path in PngPaths(folder))
        {
            List<Sprite> sprites = SpritesAt(path);
            if (sprites.Count == 0) continue;
            found.Add(sprites.FirstOrDefault(x => x.name.EndsWith("_0")) ?? sprites[0]);
        }

        if (replace) { list.Clear(); list.AddRange(found); }
        else foreach (var sp in found) if (!list.Contains(sp)) list.Add(sp);
        return found.Count + " sprite";
    }

    private static List<string> PngPaths(string folder)
    {
        if (!AssetDatabase.IsValidFolder(folder)) return new List<string>();
        var paths = AssetDatabase.FindAssets("t:Texture2D", new[] { folder })
            .Select(AssetDatabase.GUIDToAssetPath)
            .Where(p => p.EndsWith(".png", System.StringComparison.OrdinalIgnoreCase) &&
                        Path.GetDirectoryName(p).Replace('\\', '/') == folder)   // không đệ quy folder con
            .ToList();
        paths.Sort((a, b) => EditorUtility.NaturalCompare(a, b));
        return paths;
    }

    private static List<Sprite> SpritesAt(string path)
    {
        var sprites = AssetDatabase.LoadAllAssetsAtPath(path).OfType<Sprite>().ToList();
        sprites.Sort((a, b) => EditorUtility.NaturalCompare(a.name, b.name));
        return sprites;
    }
}
#endif
