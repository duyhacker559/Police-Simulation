
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(NpcNameList))]
public class NpcNameListEditor : Editor
{
    private string firstNamesInput = "";
    private string lastNamesInput = "";

    private SerializedProperty firstNamesProp;
    private SerializedProperty lastNamesProp;

    private void OnEnable()
    {
        firstNamesProp = serializedObject.FindProperty("firstNames");
        lastNamesProp = serializedObject.FindProperty("lastNames");
    }

    public override void OnInspectorGUI()
    {
        serializedObject.Update();

        EditorGUILayout.LabelField("NPC Name List", EditorStyles.boldLabel);

        EditorGUILayout.PropertyField(firstNamesProp, true);
        EditorGUILayout.PropertyField(lastNamesProp, true);

        EditorGUILayout.Space(10);
        EditorGUILayout.LabelField("Quick Name Import", EditorStyles.boldLabel);

        DrawImportSection(
            "First Names",
            ref firstNamesInput,
            firstNamesProp,
            true
        );

        EditorGUILayout.Space(8);

        DrawImportSection(
            "Last Names",
            ref lastNamesInput,
            lastNamesProp,
            false
        );

        serializedObject.ApplyModifiedProperties();

        EditorGUILayout.Space(10);

        EditorGUILayout.HelpBox(
            $"Total possible combinations: {firstNamesProp.arraySize * lastNamesProp.arraySize}",
            MessageType.Info
        );
    }

    private void DrawImportSection(
        string label,
        ref string input,
        SerializedProperty property,
        bool isFirstName)
    {
        EditorGUILayout.LabelField(label, EditorStyles.boldLabel);

        input = EditorGUILayout.TextArea(
            input,
            GUILayout.MinHeight(55)
        );

        List<string> parsedNames = ParseNames(input);

        EditorGUILayout.LabelField(
            $"Detected: {parsedNames.Count} unique names",
            EditorStyles.miniLabel
        );

        EditorGUILayout.BeginHorizontal();

        GUI.enabled = parsedNames.Count > 0;

        if (GUILayout.Button("Append"))
        {
            ApplyNames(property, parsedNames, false);
        }

        if (GUILayout.Button("Replace"))
        {
            ApplyNames(property, parsedNames, true);
        }

        GUI.enabled = true;

        if (GUILayout.Button("Clear Input", GUILayout.Width(90)))
        {
            input = "";
        }

        EditorGUILayout.EndHorizontal();
    }

    private List<string> ParseNames(string input)
    {
        return input
            .Split('/')
            .Select(name => name.Trim())
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private void ApplyNames(
        SerializedProperty property,
        List<string> newNames,
        bool replace)
    {
        NpcNameList asset = (NpcNameList)target;

        Undo.RecordObject(asset, "Update NPC Name List");

        List<string> result = replace
            ? new List<string>()
            : new List<string>(ReadNames(property));

        HashSet<string> existing = new HashSet<string>(
            result,
            StringComparer.OrdinalIgnoreCase
        );

        foreach (string name in newNames)
        {
            if (existing.Add(name))
                result.Add(name);
        }

        if (property.name == "firstNames")
            asset.firstNames = result;
        else
            asset.lastNames = result;

        EditorUtility.SetDirty(asset);

        serializedObject.Update();
    }

    private List<string> ReadNames(SerializedProperty property)
    {
        List<string> result = new List<string>();

        for (int i = 0; i < property.arraySize; i++)
            result.Add(property.GetArrayElementAtIndex(i).stringValue);

        return result;
    }
}
