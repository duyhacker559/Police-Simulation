using System.Collections.Generic;
using UnityEditor;
using UnityEditorInternal;
using UnityEngine;

/// <summary>
/// Inspector cho NpcSpawner: tự tìm mọi object có Tag = "Node" (điểm đi dạo / chạy trốn) và
/// Tag = "ClueNode" (điểm spawn đầu mối) trong scene rồi điền vào hai danh sách tương ứng.
/// Vẽ số thứ tự các node trong Scene view.
/// </summary>
[CustomEditor(typeof(NpcSpawner))]
public class NpcSpawnerEditor : Editor
{
    private bool includeInactive = true;
    private string resultNodes = "";
    private string resultClues = "";

    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();

        NpcSpawner spawner = (NpcSpawner)target;

        EditorGUILayout.Space(8);
        includeInactive = EditorGUILayout.ToggleLeft("Node Finder: bao gồm object đang tắt (inactive)", includeInactive);

        DrawFinder("Wander / Flee Nodes", NpcSpawner.NodeTag, spawner, spawner.nodes, ref resultNodes);
        DrawFinder("Clue Nodes", NpcSpawner.ClueNodeTag, spawner, spawner.clueNodes, ref resultClues);
    }

    private void DrawFinder(string title, string tag, NpcSpawner spawner, List<Transform> list, ref string result)
    {
        EditorGUILayout.Space(4);
        EditorGUILayout.LabelField(title, EditorStyles.boldLabel);

        using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
        {
            if (!TagExists(tag))
            {
                EditorGUILayout.HelpBox($"Tag \"{tag}\" chưa tồn tại trong project.", MessageType.Warning);
                if (GUILayout.Button($"Create Tag \"{tag}\""))
                    CreateTag(tag);
                return;
            }

            EditorGUILayout.LabelField($"Tìm object có Tag = \"{tag}\" trong scene của spawner", EditorStyles.miniLabel);

            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Find (Replace)"))
                    result = Apply(spawner, list, Collect(spawner, tag), tag, replace: true);

                if (GUILayout.Button("Add New Only"))
                    result = Apply(spawner, list, Collect(spawner, tag), tag, replace: false);
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Select"))
                    SelectNodes(list);

                if (GUILayout.Button("Clear"))
                {
                    Undo.RecordObject(spawner, "Clear NPC Nodes");
                    list.Clear();
                    MarkDirty(spawner);
                    result = "Đã xoá danh sách.";
                }
            }

            if (!string.IsNullOrEmpty(result))
                EditorGUILayout.HelpBox(result, MessageType.Info);

            int missing = 0;
            foreach (Transform n in list) if (n == null) missing++;
            if (missing > 0)
                EditorGUILayout.HelpBox($"{missing} phần tử đang trống (node đã bị xoá). Bấm Find (Replace) để làm sạch.", MessageType.Warning);
        }
    }

    // ───────────────────────────── Logic ─────────────────────────────

    private List<Transform> Collect(NpcSpawner spawner, string tag)
    {
        var found = new List<Transform>();
        var scene = spawner.gameObject.scene;

        foreach (Transform t in Object.FindObjectsOfType<Transform>(includeInactive))
        {
            if (EditorUtility.IsPersistent(t)) continue;                 // bỏ prefab asset
            if (t.gameObject.scene != scene) continue;                   // chỉ scene của spawner
            if (t == spawner.transform) continue;
            if (!t.CompareTag(tag)) continue;
            found.Add(t);
        }

        // Thứ tự ổn định giữa các lần bấm
        found.Sort((a, b) => EditorUtility.NaturalCompare(GetPath(a), GetPath(b)));
        return found;
    }

    private string Apply(NpcSpawner spawner, List<Transform> list, List<Transform> found, string tag, bool replace)
    {
        Undo.RecordObject(spawner, replace ? "Find NPC Nodes" : "Add NPC Nodes");

        int added = 0;
        if (replace)
        {
            list.Clear();
            list.AddRange(found);
            added = found.Count;
        }
        else
        {
            list.RemoveAll(n => n == null);
            foreach (Transform t in found)
            {
                if (list.Contains(t)) continue;
                list.Add(t);
                added++;
            }
        }

        MarkDirty(spawner);

        string msg = replace
            ? $"Tìm thấy {found.Count} node có Tag \"{tag}\"."
            : $"Tìm thấy {found.Count} node, thêm mới {added}. Tổng: {list.Count}.";

        if (found.Count == 0)
            msg += " (Kiểm tra lại: object đã gán Tag chưa, và có cùng scene với spawner không.)";
        return msg;
    }

    private static void SelectNodes(List<Transform> list)
    {
        var objs = new List<Object>();
        foreach (Transform n in list)
            if (n != null) objs.Add(n.gameObject);
        Selection.objects = objs.ToArray();
    }

    private static void MarkDirty(NpcSpawner spawner)
    {
        EditorUtility.SetDirty(spawner);
        if (PrefabUtility.IsPartOfPrefabInstance(spawner))
            PrefabUtility.RecordPrefabInstancePropertyModifications(spawner);
        if (!Application.isPlaying)
            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(spawner.gameObject.scene);
    }

    private static string GetPath(Transform t)
    {
        string path = t.name;
        while (t.parent != null)
        {
            t = t.parent;
            path = t.name + "/" + path;
        }
        return path;
    }

    // ───────────────────────────── Tag ─────────────────────────────

    private static bool TagExists(string tag)
    {
        foreach (string t in InternalEditorUtility.tags)
            if (t == tag) return true;
        return false;
    }

    private static void CreateTag(string tag)
    {
        var assets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset");
        if (assets == null || assets.Length == 0) return;

        var tagManager = new SerializedObject(assets[0]);
        SerializedProperty tags = tagManager.FindProperty("tags");

        for (int i = 0; i < tags.arraySize; i++)
            if (tags.GetArrayElementAtIndex(i).stringValue == tag) return;

        tags.InsertArrayElementAtIndex(tags.arraySize);
        tags.GetArrayElementAtIndex(tags.arraySize - 1).stringValue = tag;
        tagManager.ApplyModifiedProperties();
    }

    // ───────────────────────────── Scene view ─────────────────────────────

    private void OnSceneGUI()
    {
        NpcSpawner spawner = (NpcSpawner)target;

        DrawLabels(spawner.nodes, Color.cyan, "Node");
        DrawLabels(spawner.clueNodes, Color.yellow, "Clue");

        // Khung zone
        Handles.color = new Color(0.3f, 1f, 0.3f, 0.9f);
        for (int i = 0; i < spawner.zones.Count; i++)
        {
            BoxCollider2D z = spawner.zones[i];
            if (z == null) continue;
            Bounds b = z.bounds;
            Handles.DrawWireCube(b.center, new Vector3(b.size.x, b.size.y, 0f));
            Handles.Label(b.center + Vector3.up * (b.extents.y + 0.3f), $"Zone {i}");
        }
    }

    private static void DrawLabels(List<Transform> list, Color color, string prefix)
    {
        if (list == null) return;
        Handles.color = color;
        for (int i = 0; i < list.Count; i++)
        {
            Transform n = list[i];
            if (n == null) continue;

            Handles.DrawWireDisc(n.position, Vector3.forward, 0.4f);
            Handles.Label(n.position + Vector3.up * 0.6f, $"{prefix} {i}");
        }
    }
}
