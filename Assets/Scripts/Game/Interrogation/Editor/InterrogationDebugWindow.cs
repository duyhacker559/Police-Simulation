using System.Threading;
using UnityEditor;
using UnityEngine;

namespace PoliceSimulation.Interrogation.Editor
{
    public class InterrogationDebugWindow : EditorWindow
    {
        private Vector2 _scroll;
        private string _healthStatus = "Not checked";

        [MenuItem("Tools/Interrogation/Debug Window")]
        public static void ShowWindow()
        {
            GetWindow<InterrogationDebugWindow>("Interrogation Debug");
        }

        private void OnGUI()
        {
            EditorGUILayout.LabelField("LM Studio Connection", EditorStyles.boldLabel);
            EditorGUILayout.LabelField("Status:", _healthStatus);

            if (GUILayout.Button("Check LM Studio (http://127.0.0.1:1234/v1)"))
            {
                CheckHealthAsync();
            }

            EditorGUILayout.Space(10);
            EditorGUILayout.LabelField("Runtime State & Traces", EditorStyles.boldLabel);

            if (!Application.isPlaying)
            {
                EditorGUILayout.HelpBox("Enter PlayMode to inspect live NPC psychology, deals, testimonies, and turn traces.", MessageType.Info);
                return;
            }

            var loc = FindFirstObjectByType<MonoBehaviour>(); // Avoid direct Integration asmdef coupling; inspect via Resources/logs if needed
            EditorGUILayout.HelpBox("Runtime traces are active in PlayMode. Use Integration/InterrogationServiceLocator.Instance.Logger.", MessageType.None);
        }

        private async void CheckHealthAsync()
        {
            _healthStatus = "Checking...";
            Repaint();
            var settings = CreateInstance<InterrogationLlmSettings>();
            settings.baseUrl = "http://127.0.0.1:1234/v1";
            settings.modelId = "qwen2.5-7b-instruct-1m";
            using var client = new LmStudioClient(settings);
            var res = await client.CheckHealthAsync(CancellationToken.None);
            _healthStatus = res.message;
            DestroyImmediate(settings);
            Repaint();
        }
    }
}
