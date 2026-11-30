using System.Threading.Tasks;
using Fusion;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace GameInterrogation
{
    /// <summary>
    /// Spawn NPC và Clue của module thẩm vấn.
    /// - Trong scene Game chính: đặt createOfflineRunnerIfMissing = false để chờ NetworkRunner của game chính
    ///   (và GameManager / LocalPlayer) sẵn sàng rồi mới spawn trên cùng runner đó.
    /// - Trong scene InterrogationDemo độc lập: bật createOfflineRunnerIfMissing = true để tự chạy GameMode.Single.
    /// </summary>
    public class DemoSessionBootstrap : MonoBehaviour
    {
        [Header("Runner Mode")]
        [SerializeField] private bool createOfflineRunnerIfMissing = true;
        [SerializeField] private float delayAfterRunnerReady = 1.0f;

        [Header("Prefabs")]
        [SerializeField] private GameObject npcPrefab;
        [SerializeField] private GameObject cluePrefab;

        [Header("Demo Profiles")]
        [SerializeField] private NpcInterrogationProfile profileMinh;
        [SerializeField] private NpcInterrogationProfile profileHung;
        [SerializeField] private TMP_FontAsset vietnameseFont;

        [Header("Spawn Points")]
        [SerializeField] private Transform spawnPoint;
        [SerializeField] private Transform minhSpawnPoint;
        [SerializeField] private Transform hungSpawnPoint;
        [SerializeField] private Transform clueE001SpawnPoint;
        [SerializeField] private Transform clueE002SpawnPoint;

        private NetworkRunner _createdRunner;
        private bool _demoEntitiesSpawned;

        private async void Start()
        {
            if (createOfflineRunnerIfMissing && FindActiveRunner() == null)
            {
                await StartOfflineDemoAsync();
                return;
            }

            await WaitForMainRunnerAndSpawnAsync();
        }

        private static NetworkRunner FindActiveRunner()
        {
            if (GameManager.Instance != null && GameManager.Instance.Runner != null && !GameManager.Instance.Runner.IsShutdown)
                return GameManager.Instance.Runner;

            NetworkRunner[] runners = FindObjectsByType<NetworkRunner>(FindObjectsSortMode.None);
            for (int i = 0; i < runners.Length; i++)
            {
                if (runners[i] != null && !runners[i].IsShutdown)
                    return runners[i];
            }
            return null;
        }

        private async Task WaitForMainRunnerAndSpawnAsync()
        {
            while (this != null && gameObject.activeInHierarchy)
            {
                NetworkRunner runner = FindActiveRunner();
                bool gameManagerReady = GameManager.Instance != null
                    && GameManager.Instance.Object != null
                    && GameManager.Instance.Object.IsValid;

                if (runner != null && runner.IsRunning && !HostMigrationManager.IsResuming && gameManagerReady && Game.localPlayer != null)
                {
                    if (delayAfterRunnerReady > 0f)
                    {
                        await Task.Delay((int)(delayAfterRunnerReady * 1000f));
                        if (this == null || runner == null || runner.IsShutdown) return;
                    }

                    if (runner.IsServer)
                        SpawnDemoEntities(runner);
                    return;
                }

                await Task.Delay(150);
            }
        }

        private async Task StartOfflineDemoAsync()
        {

            var runnerGo = new GameObject("DemoNetworkRunner");
            var sceneMgr = runnerGo.AddComponent<NetworkSceneManagerDefault>();
            var runner = runnerGo.AddComponent<NetworkRunner>();
            runnerGo.AddComponent<PlayerInputCollector>();
            runner.ProvideInput = true;
            _createdRunner = runner;

            Scene activeScene = SceneManager.GetActiveScene();
            var args = new StartGameArgs
            {
                GameMode = GameMode.Single,
                SceneManager = sceneMgr
            };
            if (activeScene.buildIndex >= 0)
                args.Scene = SceneRef.FromIndex(activeScene.buildIndex);

            var result = await runner.StartGame(args);
            if (this == null || !result.Ok)
            {
                if (!result.Ok)
                    Debug.LogError("[DemoBootstrap] StartGame failed: " + result.ShutdownReason);
                return;
            }

            await Task.Yield();
            if (this == null || runner == null || runner.IsShutdown) return;

            if (delayAfterRunnerReady > 0f)
            {
                await Task.Delay((int)(delayAfterRunnerReady * 1000f));
                if (this == null || runner == null || runner.IsShutdown) return;
            }

            SpawnDemoEntities(runner);
        }

        private void SpawnDemoEntities(NetworkRunner runner)
        {
            if (_demoEntitiesSpawned || runner == null || !runner.IsServer || HostMigrationManager.IsResuming) return;
            _demoEntitiesSpawned = true;

            TMP_FontAsset font = vietnameseFont != null
                ? vietnameseFont
                : Resources.Load<TMP_FontAsset>("Fonts/VietnameseArial SDF");

            GameObject npcModelPrefab = npcPrefab != null
                ? npcPrefab
                : Resources.Load<GameObject>("Add/NpcModel/Citizen1");

            if (npcModelPrefab != null)
            {
                SpawnDemoNpc(runner, profileMinh, minhSpawnPoint != null ? minhSpawnPoint.position : new Vector3(-4f, 1.5f, 0f), font, npcModelPrefab);
                SpawnDemoNpc(runner, profileHung, hungSpawnPoint != null ? hungSpawnPoint.position : new Vector3(4f, 1.5f, 0f), font, npcModelPrefab);
            }
            else
            {
                Debug.LogError("[DemoBootstrap] Thiếu npcPrefab (Add/NpcModel/Citizen1).");
            }

            if (cluePrefab != null)
            {
                SpawnDemoClue(runner, "E001_CameraLog", "E001", clueE001SpawnPoint != null ? clueE001SpawnPoint.position : new Vector3(-4f, -1.5f, 0f));
                SpawnDemoClue(runner, "E002_TruckPhoto", "E002", clueE002SpawnPoint != null ? clueE002SpawnPoint.position : new Vector3(4f, -1.5f, 0f));
            }
            else
            {
                Debug.LogError("[DemoBootstrap] Thiếu cluePrefab (DemoClueObject).");
            }
        }

        private static void SpawnDemoNpc(
            NetworkRunner runner,
            NpcInterrogationProfile profile,
            Vector3 pos,
            TMP_FontAsset font,
            GameObject prefab)
        {
            NetworkObject spawned = runner.Spawn(prefab, pos, Quaternion.identity, null, (r, no) =>
            {
                Npc npc = no.GetComponent<Npc>();
                if (npc != null)
                {
                    npc.interrogationProfile = profile;
                    npc.stationaryDemoNpc = true;
                    npc.interactKey = KeyCode.E;
                    npc.interactRange = 2.5f;
                    npc.InitOnSpawn("DemoNpc", false, null);
                }
            });

            if (spawned != null && font != null)
            {
                TMP_Text[] tmps = spawned.GetComponentsInChildren<TMP_Text>(true);
                for (int i = 0; i < tmps.Length; i++)
                    tmps[i].font = font;
            }
        }

        private void SpawnDemoClue(NetworkRunner runner, string clueDataId, string evidenceId, Vector3 pos)
        {
            runner.Spawn(cluePrefab, pos, Quaternion.identity, null, (r, no) =>
            {
                ClueObject co = no.GetComponent<ClueObject>();
                if (co != null)
                {
                    co.InitOnSpawn(clueDataId, default, pos);
                    co.SetDemoEvidence(evidenceId);
                }
            });
        }

        private void OnDestroy()
        {
            if (_createdRunner != null && !_createdRunner.IsShutdown)
                _ = _createdRunner.Shutdown();
        }
    }
}
