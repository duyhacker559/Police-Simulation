#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

/// <summary>
/// Inspector cho DailyTask: mỗi task là một thẻ có màu theo loại, tiêu đề "HH:MM · Loại · tag",
/// chỉ hiện các field của loại đang chọn. Có nút Add / Sort by time / Remove / Move.
/// </summary>
[CustomEditor(typeof(DailyTask))]
public class DailyTaskEditor : Editor
{
    private SerializedProperty _tasks;

    private static readonly Color EnemyColor = new Color(0.90f, 0.35f, 0.35f);
    private static readonly Color ItemColor  = new Color(0.35f, 0.70f, 0.95f);
    private static readonly Color NpcColor   = new Color(0.95f, 0.75f, 0.25f);
    private static readonly Color MinorColor = new Color(0.35f, 0.80f, 0.70f);

    private void OnEnable() { _tasks = serializedObject.FindProperty("tasks"); }

    private static Color ColorOf(DailyTaskType t)
    {
        switch (t)
        {
            case DailyTaskType.Enemy:     return EnemyColor;
            case DailyTaskType.Item:      return ItemColor;
            case DailyTaskType.MinorCase: return MinorColor;
            default:                      return NpcColor;
        }
    }

    public override void OnInspectorGUI()
    {
        serializedObject.Update();

        int total = _tasks.arraySize;
        EditorGUILayout.LabelField($"Tasks ({total})", EditorStyles.boldLabel);

        int remove = -1, moveUp = -1, moveDown = -1;

        for (int i = 0; i < _tasks.arraySize; i++)
        {
            SerializedProperty t = _tasks.GetArrayElementAtIndex(i);
            SerializedProperty time = t.FindPropertyRelative("time");
            SerializedProperty type = t.FindPropertyRelative("type");
            SerializedProperty tag = t.FindPropertyRelative("tag");
            DailyTaskType tt = (DailyTaskType)type.enumValueIndex;

            Color old = GUI.backgroundColor;
            GUI.backgroundColor = ColorOf(tt);
            EditorGUILayout.BeginVertical("helpbox");
            GUI.backgroundColor = old;

            // Header: foldout + nút điều khiển
            EditorGUILayout.BeginHorizontal();
            string typeLabel = tt == DailyTaskType.MinorCase
                ? $"MinorCase/{MinorCaseEditor.SubTypeOf(t.FindPropertyRelative("minorCase"))}"
                : tt.ToString();
            string title = $"{DailyTask.FormatTime(time.floatValue)}  ·  {typeLabel}" + (string.IsNullOrEmpty(tag.stringValue) ? "" : "  ·  " + tag.stringValue);
            t.isExpanded = EditorGUILayout.Foldout(t.isExpanded, title, true, EditorStyles.foldoutHeader);
            GUI.enabled = i > 0;
            if (GUILayout.Button("▲", GUILayout.Width(24))) moveUp = i;
            GUI.enabled = i < _tasks.arraySize - 1;
            if (GUILayout.Button("▼", GUILayout.Width(24))) moveDown = i;
            GUI.enabled = true;
            if (GUILayout.Button("✕", GUILayout.Width(24))) remove = i;
            EditorGUILayout.EndHorizontal();

            if (t.isExpanded)
            {
                EditorGUI.indentLevel++;
                EditorGUILayout.PropertyField(tag);
                EditorGUILayout.PropertyField(time);
                EditorGUILayout.PropertyField(type);
                EditorGUILayout.Space(2);

                switch (tt)
                {
                    case DailyTaskType.Enemy:
                        EditorGUILayout.PropertyField(t.FindPropertyRelative("zoneGroup"));
                        EditorGUILayout.PropertyField(t.FindPropertyRelative("enemyPackage"));
                        if (t.FindPropertyRelative("enemyPackage").objectReferenceValue == null)
                            EditorGUILayout.HelpBox("Chưa gán EnemyPackage — task sẽ không làm gì.", MessageType.Warning);
                        break;

                    case DailyTaskType.Item:
                        EditorGUILayout.PropertyField(t.FindPropertyRelative("zoneGroup"));
                        EditorGUILayout.PropertyField(t.FindPropertyRelative("itemPackage"));
                        if (t.FindPropertyRelative("itemPackage").objectReferenceValue == null)
                            EditorGUILayout.HelpBox("Chưa gán ItemPackage — task sẽ không làm gì.", MessageType.Warning);
                        break;

                    case DailyTaskType.SpawnNPC:
                        SerializedProperty npc = t.FindPropertyRelative("npcData");
                        SerializedProperty crime = t.FindPropertyRelative("crime");
                        EditorGUILayout.PropertyField(npc, new GUIContent("NPC Data (override)"));
                        EditorGUILayout.HelpBox(npc.objectReferenceValue != null
                            ? "Spawn đúng loại NPC này."
                            : "Trống → random theo weight của NpcSpawner (tăng theo loop).", MessageType.None);
                        EditorGUILayout.PropertyField(crime, new GUIContent("Crime (kịch bản tội)"));
                        if (crime.objectReferenceValue == null)
                            EditorGUILayout.HelpBox("Trống → dùng CriminalSystem.defaultPackage.", MessageType.None);
                        EditorGUILayout.PropertyField(t.FindPropertyRelative("amount"));
                        EditorGUILayout.PropertyField(t.FindPropertyRelative("npcZone"), new GUIContent("NPC Zone (-1 = random)"));
                        break;

                    case DailyTaskType.MinorCase:
                        MinorCaseEditor.Draw(t.FindPropertyRelative("minorCase"));
                        break;
                }
                EditorGUI.indentLevel--;
            }

            EditorGUILayout.EndVertical();
        }

        if (remove >= 0) _tasks.DeleteArrayElementAtIndex(remove);
        else if (moveUp >= 0) _tasks.MoveArrayElement(moveUp, moveUp - 1);
        else if (moveDown >= 0) _tasks.MoveArrayElement(moveDown, moveDown + 1);

        EditorGUILayout.Space();
        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("+ Enemy")) AddTask(DailyTaskType.Enemy);
            if (GUILayout.Button("+ Item")) AddTask(DailyTaskType.Item);
            if (GUILayout.Button("+ SpawnNPC")) AddTask(DailyTaskType.SpawnNPC);
            if (GUILayout.Button("+ MinorCase")) AddTask(DailyTaskType.MinorCase);
        }
        if (GUILayout.Button("Sort by time"))
        {
            serializedObject.ApplyModifiedProperties();
            Undo.RecordObject(target, "Sort DailyTask");
            ((DailyTask)target).SortByTime();
            EditorUtility.SetDirty(target);
            serializedObject.Update();
        }

        serializedObject.ApplyModifiedProperties();
    }

    private void AddTask(DailyTaskType type)
    {
        int i = _tasks.arraySize;
        _tasks.arraySize++;
        SerializedProperty t = _tasks.GetArrayElementAtIndex(i);
        // Phần tử mới nhân bản phần tử trước trong Unity → đặt lại các field về mặc định
        t.FindPropertyRelative("tag").stringValue = "";
        t.FindPropertyRelative("time").floatValue = i > 0 ? _tasks.GetArrayElementAtIndex(i - 1).FindPropertyRelative("time").floatValue : 6f;
        t.FindPropertyRelative("type").enumValueIndex = (int)type;
        t.FindPropertyRelative("zoneGroup").intValue = 0;
        t.FindPropertyRelative("enemyPackage").objectReferenceValue = null;
        t.FindPropertyRelative("itemPackage").objectReferenceValue = null;
        t.FindPropertyRelative("npcData").objectReferenceValue = null;
        t.FindPropertyRelative("crime").objectReferenceValue = null;
        t.FindPropertyRelative("amount").intValue = 1;
        t.FindPropertyRelative("npcZone").intValue = -1;
        MinorCaseEditor.Reset(t.FindPropertyRelative("minorCase"));
        t.isExpanded = true;
    }
}
#endif
