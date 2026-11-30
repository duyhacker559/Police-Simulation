using System;
using System.Collections;
using System.Collections.Generic;
using Fusion;
using Fusion.Sockets;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace PoliceSimulation.Interrogation.Integration
{
    /// <summary>
    /// Khởi động NetworkRunner (GameMode.Single), chờ OnPlayerJoined rồi spawn Player thật,
    /// NPC 1, NPC 2 và EvidenceItem — không dùng OnGUI, không cần sửa Npc.cs.
    /// </summary>
    public class TestInterrogationBootstrap : MonoBehaviour, INetworkRunnerCallbacks
    {
        private NetworkRunner _runner;
        private bool _spawned;

        private void Awake()
        {
            EnsureContainer("Players");
            EnsureContainer("Npcs");
            EnsureContainer("Items");
            EnsureContainer("Enemies");
            EnsureContainer("Projectiles");
            EnsureUICam();
            EnsureEventSystem();
            CreateHintBannerCanvas();

            if (FindFirstObjectByType<Game>() == null)
            {
                new GameObject("Game").AddComponent<Game>();
            }
        }

        private async void Start()
        {
            var runnerGo = new GameObject("TestNetworkRunner");
            _runner = runnerGo.AddComponent<NetworkRunner>();
            _runner.ProvideInput = true;
            _runner.AddCallbacks(this);
            runnerGo.AddComponent<PlayerInputCollector>();
            var sceneMgr = runnerGo.AddComponent<NetworkSceneManagerDefault>();

            var result = await _runner.StartGame(new StartGameArgs
            {
                GameMode = GameMode.Single,
                SessionName = "TestInterrogation",
                SceneManager = sceneMgr
            });

            if (!result.Ok)
            {
                Debug.LogError($"[TestInterrogation] Failed to start NetworkRunner: {result.ShutdownReason}");
                return;
            }

            Debug.Log($"[TestInterrogation] Runner started. IsServer={_runner.IsServer}, LocalPlayer={_runner.LocalPlayer}");
        }

        public void OnPlayerJoined(NetworkRunner runner, PlayerRef player)
        {
            if (_spawned || !runner.IsServer) return;
            _spawned = true;
            StartCoroutine(SpawnSceneEntitiesRoutine(runner, player));
        }

        private IEnumerator SpawnSceneEntitiesRoutine(NetworkRunner runner, PlayerRef player)
        {
            yield return null;

            SpawnPlayer(runner, player);
            SpawnNpc(runner, "npc_minh_01", "minh_01", "Minh", new Vector3(-3f, 2f, 0f), new Color(0.25f, 0.65f, 0.95f));
            SpawnNpc(runner, "npc_hung_01", "hung_01", "Hùng", new Vector3(3f, 2f, 0f), new Color(0.95f, 0.55f, 0.25f));
            SpawnEvidence(runner, "E001", "Log camera", new Vector3(-3f, -2f, 0f));
            SpawnEvidence(runner, "E002", "Ảnh xe tải", new Vector3(0f, -2f, 0f));
            SpawnEvidence(runner, "E003", "Dấu cửa phụ", new Vector3(3f, -2f, 0f));
        }

        private void SpawnPlayer(NetworkRunner runner, PlayerRef player)
        {
            var playerPrefab = Resources.Load<GameObject>("LocalPlayer");
            if (playerPrefab == null)
            {
                Debug.LogError("[TestInterrogation] Missing Assets/Resources/LocalPlayer.prefab");
                return;
            }

            var no = runner.Spawn(playerPrefab, Vector3.zero, Quaternion.identity, player);
            Debug.Log($"[TestInterrogation] Spawned Player: {(no != null ? no.name : "NULL")}");
        }

        private void SpawnNpc(NetworkRunner runner, string npcDefId, string persistentId, string label, Vector3 pos, Color tint)
        {
            var npcPrefab = Resources.Load<GameObject>("Add/NpcModel/InterrogationTestNpc");
            if (npcPrefab == null)
            {
                Debug.LogError("[TestInterrogation] Missing Assets/Resources/Add/NpcModel/InterrogationTestNpc.prefab. Run Tools -> Interrogation -> Create TestInterrogation Scene.");
                return;
            }

            var no = runner.Spawn(npcPrefab, pos, Quaternion.identity, null, (r, obj) =>
            {
                var npc = obj.GetComponent<Npc>();
                if (npc != null)
                    npc.InitOnSpawn(npcDefId, false, null);

                var adapter = obj.GetComponent<NpcInterrogationAdapter>();
                if (adapter != null)
                {
                    adapter.useLlmInterrogation = true;
                    adapter.npcDefinitionId = npcDefId;
                    adapter.npcPersistentId = persistentId;
                }

                var sr = obj.GetComponentInChildren<SpriteRenderer>();
                if (sr != null) sr.color = tint;

                var tm = obj.GetComponentInChildren<TextMesh>();
                if (tm != null) tm.text = $"{label} ({npcDefId})";
            });
            Debug.Log($"[TestInterrogation] Spawned NPC {label}: {(no != null ? no.name : "NULL")}");
        }

        private void SpawnEvidence(NetworkRunner runner, string evidenceId, string displayName, Vector3 pos)
        {
            var evPrefab = Resources.Load<GameObject>("Add/EvidenceModel/InterrogationTestEvidence");
            if (evPrefab == null) return;

            runner.Spawn(evPrefab, pos, Quaternion.identity, null, (r, obj) =>
            {
                var ev = obj.GetComponent<EvidenceItem>();
                if (ev != null)
                {
                    ev.evidenceId = evidenceId;
                    ev.displayName = displayName;
                }
                var tm = obj.GetComponentInChildren<TextMesh>();
                if (tm != null) tm.text = $"[{evidenceId}] {displayName}";
            });
        }

        private void CreateHintBannerCanvas()
        {
            var canvasGo = new GameObject("TestHintCanvas");
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 50;

            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            var boxGo = new GameObject("HintBox", typeof(RectTransform));
            boxGo.transform.SetParent(canvasGo.transform, false);
            var rt = boxGo.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(16f, -16f);
            rt.sizeDelta = new Vector2(460f, 76f);

            var img = boxGo.AddComponent<UnityEngine.UI.Image>();
            img.color = new Color(0.08f, 0.1f, 0.14f, 0.85f);
            img.raycastTarget = false;

            var txtGo = new GameObject("Label", typeof(RectTransform));
            txtGo.transform.SetParent(boxGo.transform, false);
            var trt = txtGo.GetComponent<RectTransform>();
            trt.anchorMin = Vector2.zero;
            trt.anchorMax = Vector2.one;
            trt.offsetMin = new Vector2(12f, 8f);
            trt.offsetMax = new Vector2(-12f, -8f);

            var tmp = txtGo.AddComponent<TextMeshProUGUI>();
            var osFont = Font.CreateDynamicFontFromOSFont(new[] { "Segoe UI", "Arial", "Tahoma" }, 24);
            if (osFont != null) tmp.font = TMP_FontAsset.CreateFontAsset(osFont);
            tmp.fontSize = 16f;
            tmp.color = Color.white;
            tmp.raycastTarget = false;
            tmp.SetText("WASD: Di chuyển | [G]: Nhặt vật chứng / Mở popup thẩm vấn\nLM Studio: http://127.0.0.1:1234 (qwen2.5-7b-instruct-1m)");
        }

        private static void EnsureContainer(string name)
        {
            if (GameObject.Find(name) == null)
                new GameObject(name);
        }

        private static void EnsureUICam()
        {
            if (GameObject.Find("UICam") == null)
            {
                var uiCam = new GameObject("UICam");
                var min = new GameObject("MinimapCam");
                min.transform.SetParent(uiCam.transform, false);
                min.AddComponent<FollowObject>();
                var trk = new GameObject("PlayerTrackerCam");
                trk.transform.SetParent(uiCam.transform, false);
                trk.AddComponent<FollowObject>();
            }
        }

        private static void EnsureEventSystem()
        {
            if (FindFirstObjectByType<EventSystem>() != null) return;
            var esGo = new GameObject("EventSystem");
            esGo.AddComponent<EventSystem>();
            var module = esGo.AddComponent<InputSystemUIInputModule>();
            module.AssignDefaultActions();
        }

        private void OnDestroy()
        {
            if (_runner != null)
            {
                _runner.RemoveCallbacks(this);
                _runner.Shutdown();
            }
        }

        public void OnPlayerLeft(NetworkRunner runner, PlayerRef player) { }
        public void OnInput(NetworkRunner runner, NetworkInput input) { }
        public void OnInputMissing(NetworkRunner runner, PlayerRef player, NetworkInput input) { }
        public void OnShutdown(NetworkRunner runner, ShutdownReason shutdownReason) { }
        public void OnConnectedToServer(NetworkRunner runner) { }
        public void OnDisconnectedFromServer(NetworkRunner runner, NetDisconnectReason reason) { }
        public void OnConnectRequest(NetworkRunner runner, NetworkRunnerCallbackArgs.ConnectRequest request, byte[] token) { }
        public void OnConnectFailed(NetworkRunner runner, NetAddress remoteAddress, NetConnectFailedReason reason) { }
        public void OnUserSimulationMessage(NetworkRunner runner, SimulationMessagePtr message) { }
        public void OnSessionListUpdated(NetworkRunner runner, List<SessionInfo> sessionList) { }
        public void OnCustomAuthenticationResponse(NetworkRunner runner, Dictionary<string, object> data) { }
        public void OnHostMigration(NetworkRunner runner, HostMigrationToken hostMigrationToken) { }
        public void OnReliableDataReceived(NetworkRunner runner, PlayerRef player, ReliableKey key, System.ArraySegment<byte> data) { }
        public void OnReliableDataProgress(NetworkRunner runner, PlayerRef player, ReliableKey key, float progress) { }
        public void OnSceneLoadDone(NetworkRunner runner) { }
        public void OnSceneLoadStart(NetworkRunner runner) { }
        public void OnObjectExitAOI(NetworkRunner runner, NetworkObject obj, PlayerRef player) { }
        public void OnObjectEnterAOI(NetworkRunner runner, NetworkObject obj, PlayerRef player) { }

        public void OnReliableDataReceived(NetworkRunner runner, PlayerRef player, ReliableKey key, ReadOnlySpan<byte> data)
        {
            throw new NotImplementedException();
        }

    }
}
