using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace PoliceInterrogation.Editor
{
    [CustomEditor(typeof(GameDataSO), true)]
    public class GameDataSOInspector : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            var data = (GameDataSO)target;

            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.LabelField("Stable Identity", EditorStyles.boldLabel);

            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField("Stable ID", string.IsNullOrWhiteSpace(data.Id) ? "<Missing>" : data.Id);
            if (GUILayout.Button("Copy ID", GUILayout.Width(72)))
            {
                EditorGUIUtility.systemCopyBuffer = data.Id ?? string.Empty;
            }
            if (GUILayout.Button(string.IsNullOrWhiteSpace(data.Id) ? "Generate ID" : "New ID", GUILayout.Width(86)))
            {
                if (string.IsNullOrWhiteSpace(data.Id) ||
                    EditorUtility.DisplayDialog("Regenerate Stable ID",
                        $"Changing stable ID '{data.Id}' may break existing save references. Continue?",
                        "Regenerate", "Cancel"))
                {
                    Undo.RecordObject(data, "Assign Stable ID");
                    data.SetIdEditor(StableIdUtility.GenerateUniqueId(data, null));
                    EditorUtility.SetDirty(data);
                }
            }
            EditorGUILayout.EndHorizontal();

            if (string.IsNullOrWhiteSpace(data.Id))
            {
                EditorGUILayout.HelpBox("Missing stable ID. Use 'Generate ID' or Tools/Interrogation/IDs/Assign Missing Stable IDs.", MessageType.Warning);
            }
            else if (AssetDatabase.Contains(data))
            {
                List<GameDataSO> matches = StableIdUtility.FindAssetsWithId(data.Id);
                if (matches.Count > 1)
                {
                    EditorGUILayout.HelpBox($"Duplicate ID detected! {matches.Count} assets share ID '{data.Id}'.", MessageType.Error);
                }
            }

            EditorGUILayout.EndVertical();
            EditorGUILayout.Space(4);

            DrawDefaultInspector();
        }
    }
}
