using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(EditorCameraRenderTexture))]
public class EditorCameraRenderTextureEditor : Editor
{
    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();

        EditorGUILayout.Space(6);
        EditorCameraRenderTexture script = (EditorCameraRenderTexture)target;
        if (GUILayout.Button("Render Now", GUILayout.Height(28)))
        {
            script.RenderNow();
            EditorUtility.SetDirty(script.targetTexture);
        }
    }
}