#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Inspector của District. Nút thêm zone vào khu:
///  - "+ Enemy / + Item / + NPC Zone": thêm các object đang CHỌN trong Hierarchy vào list tương ứng.
///  - "Collect from scene": tự gom các zone đã đăng ký trong DayNightCycle2D.zoneGroups và NpcSpawner.zones có tâm nằm trong Area của khu.
///  - "Collect by Tag": gom các object theo tag (npcZoneTag / enemyZoneTag / itemZoneTag của District) có tâm nằm trong Area của khu.
/// Zone đã thuộc một khu khác sẽ bị bỏ qua (một zone chỉ thuộc một khu).
/// </summary>
[CustomEditor(typeof(District))]
public class DistrictEditor : Editor
{
    private enum Kind { Enemy, Item, Npc }

    public override void OnInspectorGUI()
    {
        District d = (District)target;

        if (d.type == DistrictType.Any)
            EditorGUILayout.HelpBox("Type = Any không dùng cho khu thật — chọn Hometown / Mall / Storage.", MessageType.Warning);
        if (d.Area == null)
            EditorGUILayout.HelpBox("Thiếu Collider2D — khu cần một collider bao trùm làm Area.", MessageType.Error);

        DrawDefaultInspector();

        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Thêm zone vào khu", EditorStyles.boldLabel);
        int selected = SelectedSceneObjects(d).Count;
        EditorGUILayout.HelpBox("Chọn zone trong Hierarchy (chọn nhiều được) rồi bấm loại zone tương ứng.", MessageType.None);

        using (new EditorGUI.DisabledScope(selected == 0))
        {
            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button($"+ Enemy Zone ({selected})")) AddSelected(d, Kind.Enemy);
            if (GUILayout.Button($"+ Item Zone ({selected})"))  AddSelected(d, Kind.Item);
            if (GUILayout.Button($"+ NPC Zone ({selected})"))   AddSelected(d, Kind.Npc);
            EditorGUILayout.EndHorizontal();
        }

        EditorGUILayout.Space(2);
        using (new EditorGUI.DisabledScope(d.Area == null))
        {
            if (GUILayout.Button("Collect from scene (zone nằm trong Area)")) Collect(d);
        }
        using (new EditorGUI.DisabledScope(d.Area == null))
        {
            if (GUILayout.Button($"Collect by Tag ({TagLabel(d)})")) CollectByTag(d);
        }
        if (GUILayout.Button("Remove missing (null)")) RemoveMissing(d);

        EditorGUILayout.Space(2);
        EditorGUILayout.LabelField($"Enemy {d.enemyZones.Count}  ·  Item {d.itemZones.Count}  ·  NPC {d.npcZones.Count}", EditorStyles.miniLabel);
    }

    // ── Thêm theo lựa chọn ──────────────────────────────────────────────

    private static List<GameObject> SelectedSceneObjects(District d)
    {
        var list = new List<GameObject>();
        foreach (GameObject go in Selection.gameObjects)
        {
            if (go == d.gameObject) continue;
            if (EditorUtility.IsPersistent(go) || !go.scene.IsValid()) continue;   // bỏ asset / prefab trong Project
            list.Add(go);
        }
        return list;
    }

    private static void AddSelected(District d, Kind kind)
    {
        Undo.RecordObject(d, "Add zones to district");

        int added = 0, noBox = 0, dup = 0, other = 0;
        foreach (GameObject go in SelectedSceneObjects(d))
        {
            BoxCollider2D box = go.GetComponent<BoxCollider2D>();
            if (box == null) { noBox++; continue; }
            if (Contains(d, go.transform, box)) { dup++; continue; }
            if (OwnedByOther(d, go.transform, box)) { other++; continue; }

            Add(d, kind, go.transform, box);
            added++;
        }

        Finish(d);
        Debug.Log($"[District {d.DisplayName}] +{added} {kind} zone" +
                  (dup > 0 ? $", {dup} đã có sẵn" : "") +
                  (other > 0 ? $", {other} đã thuộc khu khác" : "") +
                  (noBox > 0 ? $", {noBox} bỏ qua vì thiếu BoxCollider2D" : "") + ".", d);
    }

    // ── Gom tự động ─────────────────────────────────────────────────────

    private static void Collect(District d)
    {
        Collider2D area = d.Area;
        if (area == null) return;

        Undo.RecordObject(d, "Collect district zones");
        int e = 0, i = 0, n = 0, other = 0;

        var day = Object.FindObjectOfType<DayNightCycle2D>();
        if (day != null && day.zoneGroups != null)
        {
            foreach (ZoneGroup g in day.zoneGroups)
            {
                if (g == null) continue;
                Gather(d, area, g.EnemyZone, Kind.Enemy, ref e, ref other);
                Gather(d, area, g.ItemZone, Kind.Item, ref i, ref other);
            }
        }
        else Debug.LogWarning($"[District {d.DisplayName}] Không tìm thấy DayNightCycle2D trong scene — bỏ qua enemy / item zone.", d);

        var spawner = Object.FindObjectOfType<NpcSpawner>();
        if (spawner != null)
        {
            foreach (BoxCollider2D z in spawner.zones)
            {
                if (z == null || !Inside(area, z) || Contains(d, z.transform, z)) continue;
                if (OwnedByOther(d, z.transform, z)) { other++; continue; }
                Add(d, Kind.Npc, z.transform, z);
                n++;
            }
        }
        else Debug.LogWarning($"[District {d.DisplayName}] Không tìm thấy NpcSpawner trong scene — bỏ qua NPC zone.", d);

        Finish(d);
        Debug.Log($"[District {d.DisplayName}] Collect: +{e} enemy, +{i} item, +{n} NPC zone" +
                  (other > 0 ? $" ({other} bỏ qua vì đã thuộc khu khác)" : "") + ".", d);
    }

    // ── Gom theo tag ────────────────────────────────────────────────────

    private static string TagLabel(District d)
    {
        return $"{Shown(d.npcZoneTag)} / {Shown(d.enemyZoneTag)} / {Shown(d.itemZoneTag)}";
    }

    private static string Shown(string tag) { return string.IsNullOrWhiteSpace(tag) ? "-" : tag; }

    private static void CollectByTag(District d)
    {
        Collider2D area = d.Area;
        if (area == null) return;

        Undo.RecordObject(d, "Collect district zones by tag");
        int n = 0, e = 0, i = 0, other = 0;

        GatherTag(d, area, d.npcZoneTag, Kind.Npc, ref n, ref other);
        GatherTag(d, area, d.enemyZoneTag, Kind.Enemy, ref e, ref other);
        GatherTag(d, area, d.itemZoneTag, Kind.Item, ref i, ref other);

        // NPC zone muốn spawn được thì phải nằm trong NpcSpawner.zones (NpcSpawner tự thêm khi vào game nếu bật collectZonesFromDistricts)
        var spawner = Object.FindObjectOfType<NpcSpawner>();
        int unregistered = 0;
        if (spawner != null && !spawner.collectZonesFromDistricts)
            foreach (BoxCollider2D z in d.npcZones)
                if (z != null && !spawner.zones.Contains(z)) unregistered++;

        Finish(d);
        Debug.Log($"[District {d.DisplayName}] Collect by Tag: +{n} NPC, +{e} enemy, +{i} item zone" +
                  (other > 0 ? $" ({other} bỏ qua vì đã thuộc khu khác)" : "") +
                  (unregistered > 0 ? $". Cảnh báo: {unregistered} NPC zone của khu chưa nằm trong NpcSpawner.zones nên NPC sẽ không spawn ở đó (bật Collect Zones From Districts trên NpcSpawner để tự thêm)" : "") + ".", d);
    }

    private static void GatherTag(District d, Collider2D area, string tag, Kind kind, ref int count, ref int other)
    {
        if (string.IsNullOrWhiteSpace(tag)) return;

        // FindGameObjectsWithTag ném lỗi nếu tag chưa được tạo trong Tag Manager
        if (System.Array.IndexOf(UnityEditorInternal.InternalEditorUtility.tags, tag) < 0)
        {
            Debug.LogWarning($"[District {d.DisplayName}] Tag '{tag}' chưa được tạo (Project Settings > Tags and Layers) — bỏ qua.", d);
            return;
        }

        var found = new List<Transform>();
        foreach (GameObject go in GameObject.FindGameObjectsWithTag(tag))
        {
            if (go == d.gameObject || go.GetComponent<District>() != null) continue;   // khu cũng có thể mang tag Zone
            if (EditorUtility.IsPersistent(go) || !go.scene.IsValid()) continue;
            found.Add(go.transform);
        }

        Gather(d, area, found, kind, ref count, ref other);
    }

    private static void Gather(District d, Collider2D area, List<Transform> source, Kind kind, ref int count, ref int other)
    {
        if (source == null) return;
        foreach (Transform t in source)
        {
            if (t == null) continue;
            BoxCollider2D box = t.GetComponent<BoxCollider2D>();
            if (box == null || !Inside(area, box) || Contains(d, t, box)) continue;
            if (OwnedByOther(d, t, box)) { other++; continue; }
            Add(d, kind, t, box);
            count++;
        }
    }

    // Tâm của zone nằm trong bounds của Area (AABB, đủ cho zone dạng hộp)
    private static bool Inside(Collider2D area, Collider2D zone)
    {
        Bounds b = area.bounds;
        Vector3 c = zone.bounds.center;
        return b.Contains(new Vector3(c.x, c.y, b.center.z));
    }

    // ── Tiện ích danh sách ──────────────────────────────────────────────

    private static void Add(District d, Kind kind, Transform t, BoxCollider2D box)
    {
        switch (kind)
        {
            case Kind.Enemy: d.enemyZones.Add(t); break;
            case Kind.Item:  d.itemZones.Add(t); break;
            default:         d.npcZones.Add(box); break;
        }
    }

    private static bool Contains(District d, Transform t, BoxCollider2D box)
    {
        return d.enemyZones.Contains(t) || d.itemZones.Contains(t) || d.npcZones.Contains(box);
    }

    // Zone đã thuộc một khu KHÁC?
    private static bool OwnedByOther(District self, Transform t, BoxCollider2D box)
    {
        foreach (District other in Object.FindObjectsOfType<District>())
            if (other != self && Contains(other, t, box)) return true;
        return false;
    }

    private static void RemoveMissing(District d)
    {
        Undo.RecordObject(d, "Remove missing zones");
        int removed = d.enemyZones.RemoveAll(z => z == null)
                    + d.itemZones.RemoveAll(z => z == null)
                    + d.npcZones.RemoveAll(z => z == null);
        Finish(d);
        Debug.Log($"[District {d.DisplayName}] Đã xoá {removed} zone bị thiếu.", d);
    }

    private static void Finish(District d)
    {
        EditorUtility.SetDirty(d);
        PrefabUtility.RecordPrefabInstancePropertyModifications(d);
    }
}
#endif
