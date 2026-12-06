#if UNITY_EDITOR
#pragma warning disable 618   // TextureImporter.spritesheet (obsolete nhưng vẫn dùng được)
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Menu: Tools → NPC → Outfit Generator.
/// Ghép Body gốc (đầu + thân, màu da cố định, không có tay) + Clothes + Face thành mọi tổ hợp Clothes × Face.
/// Mỗi tổ hợp xuất ra 1 png đã slice trong folder Outfit: "..._0" = body (đã ghép), "..._1" = hand (hand gốc, không đổi).
/// Sau đó bấm Import trên NpcGenderProfile để nạp vào outfits.
/// Layer phải cùng kích thước canvas với Body gốc (sprite tĩnh 1 frame), nền trong suốt.
/// </summary>
public class NpcOutfitGenerator : EditorWindow
{
    private Texture2D baseBody;
    private Texture2D hand;
    private string facesFolder = "Assets/Sprites/Npc/Faces";
    private string clothesFolder = "Assets/Sprites/Npc/Clothes";
    private string outputFolder = "Assets/Sprites/Npc/Outfit";
    private bool faceOnTop = true;
    private bool overwrite = true;
    private string log = "";

    [MenuItem("Tools/NPC/Outfit Generator")]
    private static void Open() => GetWindow<NpcOutfitGenerator>("NPC Outfit Generator");

    private void OnGUI()
    {
        EditorGUILayout.HelpBox(
            "Body gốc = đầu + thân màu da (không tay, không đồ, không mặt).\nHand gốc = tay màu da.\n" +
            "Mỗi tổ hợp Clothes × Face → 1 png trong Output (_0 body, _1 hand).", MessageType.Info);

        baseBody = (Texture2D)EditorGUILayout.ObjectField("Body gốc", baseBody, typeof(Texture2D), false);
        hand = (Texture2D)EditorGUILayout.ObjectField("Hand gốc", hand, typeof(Texture2D), false);
        facesFolder = EditorGUILayout.TextField("Faces folder", facesFolder);
        clothesFolder = EditorGUILayout.TextField("Clothes folder", clothesFolder);
        outputFolder = EditorGUILayout.TextField("Output folder", outputFolder);
        faceOnTop = EditorGUILayout.Toggle("Face vẽ đè lên Clothes", faceOnTop);
        overwrite = EditorGUILayout.Toggle("Ghi đè file đã có", overwrite);

        int f = Pngs(facesFolder).Count, c = Pngs(clothesFolder).Count;
        EditorGUILayout.LabelField($"Faces: {f}   Clothes: {c}   → {Mathf.Max(1, f) * Mathf.Max(1, c)} outfit");

        using (new EditorGUI.DisabledScope(baseBody == null || hand == null))
            if (GUILayout.Button("Generate")) Generate();

        if (!string.IsNullOrEmpty(log)) EditorGUILayout.HelpBox(log, MessageType.Info);
    }

    private static List<string> Pngs(string folder)
    {
        if (string.IsNullOrEmpty(folder) || !AssetDatabase.IsValidFolder(folder)) return new List<string>();
        var l = AssetDatabase.FindAssets("t:Texture2D", new[] { folder })
            .Select(AssetDatabase.GUIDToAssetPath)
            .Where(p => p.EndsWith(".png", System.StringComparison.OrdinalIgnoreCase) &&
                        Path.GetDirectoryName(p).Replace('\\', '/') == folder)
            .ToList();
        l.Sort((a, b) => EditorUtility.NaturalCompare(a, b));
        return l;
    }

    // Đọc từ file (không cần bật Read/Write trên texture)
    private static Texture2D Load(string path)
    {
        var t = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        t.LoadImage(File.ReadAllBytes(path));
        return t;
    }

    private static Vector2 PivotOf(string path)
    {
        var imp = AssetImporter.GetAtPath(path) as TextureImporter;
        return imp != null && imp.spriteImportMode == SpriteImportMode.Single ? imp.spritePivot : new Vector2(0.5f, 0.5f);
    }

    private static void Over(Color32[] dst, Color32[] src)
    {
        for (int i = 0; i < dst.Length; i++)
        {
            Color32 s = src[i];
            if (s.a == 0) continue;
            Color32 d = dst[i];
            float sa = s.a / 255f, da = d.a / 255f;
            float oa = sa + da * (1f - sa);
            if (oa <= 0f) continue;
            dst[i] = new Color32(
                (byte)((s.r * sa + d.r * da * (1f - sa)) / oa),
                (byte)((s.g * sa + d.g * da * (1f - sa)) / oa),
                (byte)((s.b * sa + d.b * da * (1f - sa)) / oa),
                (byte)(oa * 255f));
        }
    }

    private void Generate()
    {
        string basePath = AssetDatabase.GetAssetPath(baseBody), handPath = AssetDatabase.GetAssetPath(hand);
        Texture2D body = Load(basePath), handTex = Load(handPath);
        Vector2 bodyPivot = PivotOf(basePath), handPivot = PivotOf(handPath);
        int ppu = (AssetImporter.GetAtPath(basePath) as TextureImporter)?.spritePixelsPerUnit > 0
            ? (int)((TextureImporter)AssetImporter.GetAtPath(basePath)).spritePixelsPerUnit : 100;

        var faces = Pngs(facesFolder);
        var clothes = Pngs(clothesFolder);
        if (faces.Count == 0) faces.Add(null);       // không có folder → bỏ qua layer đó
        if (clothes.Count == 0) clothes.Add(null);

        EnsureFolder(outputFolder);
        int made = 0, skipped = 0;
        var warn = new List<string>();

        try
        {
            AssetDatabase.StartAssetEditing();
            foreach (string cp in clothes)
                foreach (string fp in faces)
                {
                    string cn = cp != null ? Path.GetFileNameWithoutExtension(cp) : "NoClothes";
                    string fn = fp != null ? Path.GetFileNameWithoutExtension(fp) : "NoFace";
                    string name = $"Outfit_{cn}_{fn}";
                    string outPath = $"{outputFolder}/{name}.png";
                    if (!overwrite && File.Exists(outPath)) { skipped++; continue; }

                    Color32[] px = body.GetPixels32();
                    Texture2D clothTex = cp != null ? Load(cp) : null;
                    Texture2D faceTex = fp != null ? Load(fp) : null;

                    if (clothTex != null && !SameSize(clothTex, body)) { warn.Add($"{cn} khác kích thước body"); Object.DestroyImmediate(clothTex); Object.DestroyImmediate(faceTex); continue; }
                    if (faceTex != null && !SameSize(faceTex, body)) { warn.Add($"{fn} khác kích thước body"); Object.DestroyImmediate(clothTex); Object.DestroyImmediate(faceTex); continue; }

                    if (faceOnTop)
                    {
                        if (clothTex != null) Over(px, clothTex.GetPixels32());
                        if (faceTex != null) Over(px, faceTex.GetPixels32());
                    }
                    else
                    {
                        if (faceTex != null) Over(px, faceTex.GetPixels32());
                        if (clothTex != null) Over(px, clothTex.GetPixels32());
                    }

                    // Sheet: body bên trái (_0), hand bên phải (_1), cách nhau 1px trong suốt
                    int w = body.width + 1 + handTex.width, h = Mathf.Max(body.height, handTex.height);
                    var sheet = new Texture2D(w, h, TextureFormat.RGBA32, false);
                    sheet.SetPixels32(new Color32[w * h]);
                    sheet.SetPixels(0, 0, body.width, body.height, ToColors(px));
                    sheet.SetPixels(body.width + 1, 0, handTex.width, handTex.height, handTex.GetPixels());
                    File.WriteAllBytes(outPath, sheet.EncodeToPNG());

                    pending.Add((outPath, name, body.width, body.height, handTex.width, handTex.height, bodyPivot, handPivot, ppu));
                    Object.DestroyImmediate(sheet); Object.DestroyImmediate(clothTex); Object.DestroyImmediate(faceTex);
                    made++;
                }
        }
        finally { AssetDatabase.StopAssetEditing(); }

        AssetDatabase.Refresh();
        foreach (var p in pending) Slice(p);
        pending.Clear();
        AssetDatabase.SaveAssets();
        Object.DestroyImmediate(body); Object.DestroyImmediate(handTex);

        log = $"Đã tạo {made} outfit" + (skipped > 0 ? $", bỏ qua {skipped} file đã có" : "") +
              (warn.Count > 0 ? "\nBỏ qua (khác kích thước): " + string.Join(", ", warn) : "") +
              "\nBấm Import trên NpcGenderProfile để nạp vào outfits.";
    }

    private readonly List<(string path, string name, int bw, int bh, int hw, int hh, Vector2 bp, Vector2 hp, int ppu)> pending
        = new List<(string, string, int, int, int, int, Vector2, Vector2, int)>();

    private static void Slice((string path, string name, int bw, int bh, int hw, int hh, Vector2 bp, Vector2 hp, int ppu) p)
    {
        var imp = AssetImporter.GetAtPath(p.path) as TextureImporter;
        if (imp == null) return;
        imp.textureType = TextureImporterType.Sprite;
        imp.spriteImportMode = SpriteImportMode.Multiple;
        imp.spritePixelsPerUnit = p.ppu;
        imp.filterMode = FilterMode.Point;
        imp.mipmapEnabled = false;
        imp.textureCompression = TextureImporterCompression.Uncompressed;
        imp.spritesheet = new[]
        {
            new SpriteMetaData { name = p.name + "_0", rect = new Rect(0, 0, p.bw, p.bh), alignment = (int)SpriteAlignment.Custom, pivot = p.bp },
            new SpriteMetaData { name = p.name + "_1", rect = new Rect(p.bw + 1, 0, p.hw, p.hh), alignment = (int)SpriteAlignment.Custom, pivot = p.hp },
        };
        imp.SaveAndReimport();
    }

    private static bool SameSize(Texture2D a, Texture2D b) => a.width == b.width && a.height == b.height;

    private static Color[] ToColors(Color32[] c)
    {
        var r = new Color[c.Length];
        for (int i = 0; i < c.Length; i++) r[i] = c[i];
        return r;
    }

    private static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        string parent = Path.GetDirectoryName(path).Replace('\\', '/');
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
    }
}
#endif
