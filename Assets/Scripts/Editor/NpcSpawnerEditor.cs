using System.Collections.Generic;
using UnityEditor;
using UnityEditorInternal;
using UnityEngine;

/// <summary>
/// Inspector cho NpcSpawner: tự tìm mọi object có Tag = "Node" trong scene rồi điền vào danh sách nodes
/// (điểm đi dạo / chạy trốn của NPC). Vẽ số thứ tự các node trong Scene view.
/// </summary>
[CustomEditor(typeof(NpcSpawner))]
public class NpcSpawnerEditor : Editor
{
    private bool includeInactive = true;
    private string lastResult = "";

    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();

        NpcSpawner spawner = (NpcSpawner)target;
        string tag = NpcSpawner.NodeTag;

        EditorGUILayout.Space(8);
        EditorGUILayout.LabelField("Node Finder", EditorStyles.boldLabel);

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
            includeInactive = EditorGUILayout.ToggleLeft("Bao gồm object đang tắt (inactive)", includeInactive);

            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Find Nodes (Replace)"))
                    ApplyNodes(spawner, Collect(spawner, tag), replace: true);

                if (GUILayout.Button("Add New Only"))
                    ApplyNodes(spawner, Collect(spawner, tag), replace: false);
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Select Nodes"))
                    SelectNodes(spawner);

                if (GUILayout.Button("Clear"))
                {
                    Undo.RecordObject(spawner, "Clear NPC Nodes");
                    spawner.nodes.Clear();
                    MarkDirty(spawner);
                    lastResult = "Đã xoá danh sách node.";
                }
            }

            if (!string.IsNullOrEmpty(lastResult))
                EditorGUILayout.HelpBox(lastResult, MessageType.Info);

            int missing = 0;
            foreach (Transform n in spawner.nodes) if (n == null) missing++;
            if (missing > 0)
                EditorGUILayout.HelpBox($"{missing} phần tử trong danh sách đang trống (node đã bị xoá). Bấm Find Nodes (Replace) để làm sạch.", MessageType.Warning);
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

    private void ApplyNodes(NpcSpawner spawner, List<Transform> found, bool replace)
    {
        Undo.RecordObject(spawner, replace ? "Find NPC Nodes" : "Add NPC Nodes");

        int added = 0;
        if (replace)
        {
            spawner.nodes.Clear();
            spawner.nodes.AddRange(found);
            added = found.Count;
        }
        else
        {
            spawner.nodes.RemoveAll(n => n == null);
            foreach (Transform t in found)
            {
                if (spawner.nodes.Contains(t)) continue;
                spawner.nodes.Add(t);
                added++;
            }
        }

        MarkDirty(spawner);
        lastResult = replace
            ? $"Tìm thấy {found.Count} node có Tag \"{NpcSpawner.NodeTag}\"."
            : $"Tìm thấy {found.Count} node, thêm mới {added}. Tổng: {spawner.nodes.Count}.";

        if (found.Count == 0)
            lastResult += " (Kiểm tra lại: object đã gán Tag chưa, và có cùng scene với spawner không.)";
    }

    private void SelectNodes(NpcSpawner spawner)
    {
        var objs = new List<Object>();
        foreach (Transform n in spawner.nodes)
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
        if (spawner.nodes == null) return;

        Handles.color = Color.cyan;
        for (int i = 0; i < spawner.nodes.Count; i++)
        {
            Transform n = spawner.nodes[i];
            if (n == null) continue;

            Handles.DrawWireDisc(n.position, Vector3.forward, 0.4f);
            Handles.Label(n.position + Vector3.up * 0.6f, $"Node {i}");
        }
    }
}
