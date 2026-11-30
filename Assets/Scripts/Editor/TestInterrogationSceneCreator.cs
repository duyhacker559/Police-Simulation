using System.IO;
using Fusion;
using Fusion.Editor;
using PoliceSimulation.Interrogation.Editor;
using PoliceSimulation.Interrogation.Integration;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;

namespace PoliceSimulation.Editor
{
    [InitializeOnLoad]
    public static class TestInterrogationSceneCreator
    {
        private const string ScenePath = "Assets/Scence/TestInterrogation.unity";
        private const string NpcDataFolder = "Assets/Resources/Add/Npc";
        private const string NpcPrefabPath = "Assets/Resources/Add/NpcModel/InterrogationTestNpc.prefab";
        private const string EvidencePrefabPath = "Assets/Resources/Add/EvidenceModel/InterrogationTestEvidence.prefab";
        private const string PlayerUiPrefabPath = "Assets/Prefabs/PlayerUI.prefab";

        static TestInterrogationSceneCreator()
        {
            EditorApplication.delayCall += EnsureSceneExistsOnce;
        }

        private static void EnsureSceneExistsOnce()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            if (!File.Exists(ScenePath) || !File.Exists(NpcPrefabPath))
            {
                CreateAndSaveScene(openScene: false);
            }
        }

        [MenuItem("Tools/Interrogation/Create TestInterrogation Scene")]
        public static void CreateTestSceneMenu()
        {
            CreateAndSaveScene(openScene: true);
        }

        private static void CreateAndSaveScene(bool openScene)
        {
            WarehouseCaseAssetGenerator.GenerateAssets();

            var npcPrefab = EnsureNpcPrefab();
            EnsureEvidencePrefab();
            EnsureNpcData("npc_minh_01", "Minh", 0.35f, npcPrefab);
            EnsureNpcData("npc_hung_01", "Hùng", 0.80f, npcPrefab);

            NetworkProjectConfigUtilities.RebuildPrefabTable();

            string dir = Path.GetDirectoryName(ScenePath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                Directory.CreateDirectory(dir);

            Scene newScene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            Scene prevActive = SceneManager.GetActiveScene();
            SceneManager.SetActiveScene(newScene);

            var camGo = new GameObject("Main Camera");
            var cam = camGo.AddComponent<Camera>();
            cam.tag = "MainCamera";
            cam.orthographic = true;
            cam.orthographicSize = 6f;
            cam.backgroundColor = new Color(0.14f, 0.16f, 0.20f, 1f);
            cam.clearFlags = CameraClearFlags.SolidColor;
            camGo.transform.position = new Vector3(0f, 0f, -10f);
            camGo.AddComponent<AudioListener>();

            new GameObject("Players");
            new GameObject("Npcs");
            new GameObject("Items");
            new GameObject("Enemies");
            new GameObject("Projectiles");
            new GameObject("Game").AddComponent<Game>();

            var uiCam = new GameObject("UICam");
            var min = new GameObject("MinimapCam");
            min.transform.SetParent(uiCam.transform, false);
            min.AddComponent<FollowObject>();
            var trk = new GameObject("PlayerTrackerCam");
            trk.transform.SetParent(uiCam.transform, false);
            trk.AddComponent<FollowObject>();

            var playerUiPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerUiPrefabPath);
            if (playerUiPrefab != null)
            {
                var uiGo = (GameObject)PrefabUtility.InstantiatePrefab(playerUiPrefab);
                uiGo.name = "PlayerUI";
            }

            var gmGo = new GameObject("GameManager");
            gmGo.AddComponent<NetworkObject>();
            gmGo.AddComponent<GameManager>();

            var esGo = new GameObject("EventSystem");
            esGo.AddComponent<EventSystem>();
            esGo.AddComponent<InputSystemUIInputModule>().AssignDefaultActions();

            new GameObject("TestInterrogationBootstrap").AddComponent<TestInterrogationBootstrap>();

            EditorSceneManager.SaveScene(newScene, ScenePath);
            EnsureSceneInBuildSettings(ScenePath);

            if (!openScene)
            {
                if (prevActive.IsValid()) SceneManager.SetActiveScene(prevActive);
                EditorSceneManager.CloseScene(newScene, true);
            }

            AssetDatabase.Refresh();
            Debug.Log($"[Interrogation] Created and set up gameplay scene {ScenePath} + prefabs.");
        }

        private static void EnsureSceneInBuildSettings(string path)
        {
            var scenes = new System.Collections.Generic.List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            foreach (var s in scenes)
            {
                if (s.path == path) return;
            }
            scenes.Add(new EditorBuildSettingsScene(path, true));
            EditorBuildSettings.scenes = scenes.ToArray();
        }

        private static GameObject EnsureNpcPrefab()
        {
            EnsureFolder(Path.GetDirectoryName(NpcPrefabPath));
            var go = new GameObject("InterrogationTestNpc");
            go.AddComponent<NetworkObject>();
            go.AddComponent<NetworkTransform>();
            var rb = go.AddComponent<Rigidbody2D>();
            rb.gravityScale = 0f;
            rb.freezeRotation = true;
            rb.bodyType = RigidbodyType2D.Kinematic;

            var agent = go.AddComponent<NavMeshAgent>();
            agent.enabled = false;

            go.AddComponent<HealthSystem>();
            var col = go.AddComponent<BoxCollider2D>();
            col.size = new Vector2(0.9f, 0.9f);

            var npc = go.AddComponent<Npc>();
            npc.interactRange = 2.5f;

            var adapter = go.AddComponent<NpcInterrogationAdapter>();
            adapter.useLlmInterrogation = true;

            AddVisualSquare(go.transform, Color.cyan, "NPC", new Vector3(4f, 4f, 1f));

            var prefab = PrefabUtility.SaveAsPrefabAsset(go, NpcPrefabPath);
            Object.DestroyImmediate(go);
            return prefab;
        }

        private static GameObject EnsureEvidencePrefab()
        {
            EnsureFolder(Path.GetDirectoryName(EvidencePrefabPath));
            var go = new GameObject("InterrogationTestEvidence");
            go.AddComponent<NetworkObject>();
            var ev = go.AddComponent<EvidenceItem>();
            ev.interactRange = 2f;

            AddVisualSquare(go.transform, new Color(0.95f, 0.85f, 0.25f), "Evidence", new Vector3(2.5f, 2.5f, 1f));

            var prefab = PrefabUtility.SaveAsPrefabAsset(go, EvidencePrefabPath);
            Object.DestroyImmediate(go);
            return prefab;
        }

        private static NpcData EnsureNpcData(string id, string displayName, float bravery, GameObject npcPrefab)
        {
            EnsureFolder(NpcDataFolder);
            string path = $"{NpcDataFolder}/{id}.asset";
            var asset = AssetDatabase.LoadAssetAtPath<NpcData>(path);
            if (asset == null)
            {
                asset = ScriptableObject.CreateInstance<NpcData>();
                AssetDatabase.CreateAsset(asset, path);
            }

            asset.ID = id;
            asset.displayName = displayName;
            asset.NpcModel = npcPrefab;
            asset.path = "Add/NpcModel/InterrogationTestNpc";
            asset.speed = 0f;
            asset.runSpeed = 0f;
            asset.wanderRadius = 0f;
            asset.bravery = bravery;
            asset.braveryBonusRange = 0f;
            asset.criminalChance = 0f;
            EditorUtility.SetDirty(asset);
            AssetDatabase.SaveAssets();
            return asset;
        }

        private static void EnsureFolder(string path)
        {
            if (!string.IsNullOrEmpty(path) && !Directory.Exists(path))
                Directory.CreateDirectory(path);
        }

        private static void AddVisualSquare(Transform parent, Color color, string label, Vector3 scale)
        {
            var vis = new GameObject("Visual");
            vis.transform.SetParent(parent, false);
            vis.transform.localScale = scale;
            var sr = vis.AddComponent<SpriteRenderer>();
            sr.sprite = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Background.psd");
            sr.color = color;

            var txtGo = new GameObject("Label");
            txtGo.transform.SetParent(parent, false);
            txtGo.transform.localPosition = new Vector3(0f, 0.85f, 0f);
            txtGo.transform.localScale = new Vector3(0.12f, 0.12f, 1f);
            var tm = txtGo.AddComponent<TextMesh>();
            tm.text = label;
            tm.fontSize = 32;
            tm.anchor = TextAnchor.MiddleCenter;
            tm.alignment = TextAlignment.Center;
            tm.color = Color.white;
        }
    }
}
