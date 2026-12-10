using System.IO;
using PoliceInterrogation.UI;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;

namespace PoliceInterrogation.Editor
{
    /// <summary>
    /// Creates and opens a standalone PlayMode scene with a full uGUI Canvas hierarchy
    /// wired to RAGQueryTestHarness and RAGTestCanvasView (no OnGUI popups).
    /// </summary>
    public static partial class RAGTestSceneGenerator
    {
        public const string SceneDirectory = "Assets/Game/Interrogation/Scenes";
        public const string ScenePath = SceneDirectory + "/RAGQueryTest.unity";
        private const string FontAssetPath = "Assets/Resources/Fonts/VietnameseArial SDF.asset";

        [MenuItem("Tools/Interrogation/Create RAG Test Scene")]
        public static void CreateRagTestSceneMenu()
        {
            CreateRagTestScene(openAfterCreate: true);
        }

        [MenuItem("Tools/Interrogation/Open RAG Test Scene")]
        public static void OpenRagTestSceneMenu()
        {
            if (!File.Exists(ScenePath))
            {
                CreateRagTestScene(openAfterCreate: true);
                return;
            }

            if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            {
                EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            }
        }

        public static Scene CreateRagTestScene(bool openAfterCreate = true)
        {
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            {
                return default;
            }

            EnsureFolder(SceneDirectory);
            GenerationReport gen = Case001AssetGenerator.GenerateCase001(overwriteExisting: false);
            TMP_FontAsset uiFont = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontAssetPath);

            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);

            // Logic runner
            var runnerGo = new GameObject("RAGQueryTestHarness");
            var harness = runnerGo.AddComponent<RAGQueryTestHarness>();
            harness.caseDefinition = gen.CaseAsset;
            harness.aiSettings = gen.AISettingsAsset;
            harness.useLiveEmbeddings = true;
            harness.fallbackToKeywordIfOffline = true;

            // EventSystem
            var eventSystemGo = new GameObject("EventSystem");
            eventSystemGo.AddComponent<EventSystem>();
            eventSystemGo.AddComponent<InputSystemUIInputModule>();

            // Root Canvas
            var canvasGo = new GameObject("RAGTestCanvas");
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvasGo.AddComponent<UnityEngine.UI.CanvasScaler>();
            scaler.uiScaleMode = UnityEngine.UI.CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            canvasGo.AddComponent<UnityEngine.UI.GraphicRaycaster>();

            var view = canvasGo.AddComponent<RAGTestCanvasView>();
            view.harness = harness;

            BuildCanvasHierarchy(canvasGo.transform, view, uiFont);

            EditorSceneManager.SaveScene(scene, ScenePath);
            AssetDatabase.Refresh();

            Debug.Log($"[Interrogation] Saved uGUI Canvas RAG Test scene at '{ScenePath}'. Press Play to test.",
                AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath));

            if (openAfterCreate)
            {
                Selection.activeGameObject = canvasGo;
            }

            return scene;
        }

        private static void EnsureFolder(string folderPath)
        {
            string normalized = folderPath.Replace("\\", "/");
            if (AssetDatabase.IsValidFolder(normalized)) return;

            string parent = Path.GetDirectoryName(normalized)?.Replace("\\", "/");
            string name = Path.GetFileName(normalized);
            if (!string.IsNullOrEmpty(parent) && !AssetDatabase.IsValidFolder(parent))
            {
                EnsureFolder(parent);
            }
            if (!string.IsNullOrEmpty(parent) && !string.IsNullOrEmpty(name))
            {
                AssetDatabase.CreateFolder(parent, name);
            }
        }
    }
}
