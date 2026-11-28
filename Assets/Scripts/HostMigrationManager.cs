using Fusion;
using Fusion.Sockets;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Xử lý host migration cho cả lobby lẫn scene Game.
/// Tự tạo một GameObject DontDestroyOnLoad; mỗi NetworkRunner mới phải gọi
/// HostMigrationManager.Attach(runner) để manager nhận callback OnHostMigration.
///
/// Khi host rớt:
///  1. Client shutdown runner cũ, tạo runner mới (đủ NetworkSceneManager + PlayerInputCollector).
///  2. StartGame bằng HostMigrationToken. Fusion chọn 1 client làm host mới.
///  3. Host mới spawn lại toàn bộ NetworkObject từ snapshot (HostMigrationResume):
///     người chơi, enemy, item, PlayerRegistry... và copy lại state.
///  4. Dọn Player của người host cũ (không còn ai điều khiển).
/// </summary>
public class HostMigrationManager : MonoBehaviour, INetworkRunnerCallbacks
{
    private static HostMigrationManager _instance;

    /// <summary>true từ lúc bắt đầu migrate đến khi resume + dọn dẹp xong.</summary>
    public static bool IsResuming { get; private set; }

    /// <summary>Phát ra khi runner mới đã chạy (mọi máy). Lobby dùng để cập nhật _runner.</summary>
    public static event Action<NetworkRunner> Migrated;

    /// <summary>Phát ra khi migrate thất bại và không thể tiếp tục.</summary>
    public static event Action Failed;

    private bool _migrating;
    private NetworkRunner _current;

    // Chờ client khác kết nối lại vào host mới trước khi dọn Player mồ côi
    private const float PRUNE_DELAY = 4f;

    private static HostMigrationManager Ensure()
    {
        if (_instance != null) return _instance;
        var go = new GameObject("HostMigrationManager");
        DontDestroyOnLoad(go);
        _instance = go.AddComponent<HostMigrationManager>();
        return _instance;
    }

    /// <summary>Gọi mỗi khi tạo NetworkRunner mới (lobby, solo, host, client).</summary>
    public static void Attach(NetworkRunner runner)
    {
        if (runner == null) return;
        var m = Ensure();
        if (m._current != null && m._current != runner) m._current.RemoveCallbacks(m);
        m._current = runner;
        runner.RemoveCallbacks(m);
        runner.AddCallbacks(m);
    }

    // ── Callback chính ───────────────────────────────────────────────────────

    public async void OnHostMigration(NetworkRunner runner, HostMigrationToken hostMigrationToken)
    {
        if (_migrating) return;
        _migrating = true;
        IsResuming = true;
        Debug.LogWarning("[HostMigration] Host disconnected — migrating...");

        NetworkRunner newRunner = null;
        try
        {
            if (runner != null)
            {
                runner.RemoveCallbacks(this);
                await runner.Shutdown(shutdownReason: ShutdownReason.HostMigration);
            }

            // Cho Unity kịp huỷ GameObject runner cũ để FindObjectOfType không bắt nhầm
            await Task.Yield();
            if (this == null) return;

            var go = new GameObject("NetworkRunner");
            DontDestroyOnLoad(go);

            var sceneManager = go.AddComponent<NetworkSceneManagerDefault>();
            newRunner = go.AddComponent<NetworkRunner>();
            newRunner.ProvideInput = true;

            // Đang ở scene Game thì cần thu input mỗi tick
            if (SceneManager.GetActiveScene().name == "Game")
                go.AddComponent<PlayerInputCollector>();

            Attach(newRunner);

            var args = new StartGameArgs
            {
                GameMode = hostMigrationToken.GameMode,
                HostMigrationToken = hostMigrationToken,
                HostMigrationResume = HostMigrationResume,
                SceneManager = sceneManager,
                // Scene đang chạy: scene manager dùng lại, không load lại
                Scene = SceneRef.FromIndex(SceneManager.GetActiveScene().buildIndex),
            };

            var result = await newRunner.StartGame(args);

            if (!result.Ok)
            {
                Debug.LogError("[HostMigration] StartGame failed: " + result.ShutdownReason);
                Fail(newRunner);
                return;
            }

            Debug.Log($"[HostMigration] Done. IsServer={newRunner.IsServer}");

            // SpawnPlayers (nếu đang ở scene Game) phải bám runner mới
            var spawner = FindObjectOfType<SpawnPlayers>();
            if (spawner != null) spawner.Rebind(newRunner);

            Migrated?.Invoke(newRunner);

            StartCoroutine(FinishResume(newRunner));
        }
        catch (Exception e)
        {
            Debug.LogError("[HostMigration] Exception: " + e);
            Fail(newRunner);
        }
        finally
        {
            _migrating = false;
        }
    }

    // ── Resume: chỉ host mới được gọi ───────────────────────────────────────

    private void HostMigrationResume(NetworkRunner runner)
    {
        foreach (var resumeNO in runner.GetResumeSnapshotNetworkObjects())
        {
            // Vị trí: Player lưu ở transform (NetworkTransform đã ghi vào snapshot)
            Vector3 position = resumeNO.transform.position;
            Quaternion rotation = resumeNO.transform.rotation;

            // Người chơi giữ nguyên quyền điều khiển của chủ cũ
            PlayerRef inputAuthority = resumeNO.InputAuthority;

            runner.Spawn(resumeNO, position, rotation, inputAuthority,
                (r, newNO) =>
                {
                    newNO.CopyStateFrom(resumeNO);

                    // Copy state của từng NetworkBehaviour (cùng thứ tự component)
                    var oldB = resumeNO.GetComponents<NetworkBehaviour>();
                    var newB = newNO.GetComponents<NetworkBehaviour>();
                    int n = Mathf.Min(oldB.Length, newB.Length);
                    for (int i = 0; i < n; i++)
                        newB[i].CopyStateFrom(oldB[i]);
                });
        }
    }

    // Dọn Player của host cũ và kết thúc trạng thái resume
    private IEnumerator FinishResume(NetworkRunner runner)
    {
        yield return new WaitForSeconds(PRUNE_DELAY);

        if (runner != null && !runner.IsShutdown && runner.IsServer)
        {
            var active = new HashSet<PlayerRef>(runner.ActivePlayers);
            foreach (Player p in FindObjectsOfType<Player>())
            {
                if (p == null || p.Object == null) continue;
                if (!active.Contains(p.Object.InputAuthority))
                {
                    Debug.Log($"[HostMigration] Despawn orphan player '{p.name}'");
                    runner.Despawn(p.Object);
                }
            }
        }

        IsResuming = false;
    }

    // Migrate thất bại: dọn runner và đưa về menu
    private void Fail(NetworkRunner runner)
    {
        IsResuming = false;
        Failed?.Invoke();
        StartCoroutine(BackToMenu(runner));
    }

    private IEnumerator BackToMenu(NetworkRunner runner)
    {
        if (runner != null && !runner.IsShutdown)
        {
            var t = runner.Shutdown();
            while (!t.IsCompleted) yield return null;
        }
        SceneManager.LoadScene("Menu");
    }

    // ── Các callback không dùng ─────────────────────────────────────────────
    public void OnPlayerJoined(NetworkRunner runner, PlayerRef player) { }
    public void OnPlayerLeft(NetworkRunner runner, PlayerRef player) { }
    public void OnInput(NetworkRunner runner, NetworkInput input) { }
    public void OnInputMissing(NetworkRunner runner, PlayerRef player, NetworkInput input) { }
    public void OnShutdown(NetworkRunner runner, ShutdownReason shutdownReason) { }
    public void OnConnectedToServer(NetworkRunner runner) { }
    public void OnDisconnectedFromServer(NetworkRunner runner, NetDisconnectReason reason) { }
    public void OnConnectRequest(NetworkRunner runner, NetworkRunnerCallbackArgs.ConnectRequest request, byte[] token) { }
    public void OnConnectFailed(NetworkRunner runner, NetAddress remoteAddress, NetConnectFailedReason reason) { }
    public void OnSessionListUpdated(NetworkRunner runner, List<SessionInfo> sessionList) { }
    public void OnCustomAuthenticationResponse(NetworkRunner runner, Dictionary<string, object> data) { }
    public void OnReliableDataReceived(NetworkRunner runner, PlayerRef player, ReliableKey key, ReadOnlySpan<byte> data) { }
    public void OnReliableDataProgress(NetworkRunner runner, PlayerRef player, ReliableKey key, float progress) { }
    public void OnSceneLoadDone(NetworkRunner runner) { }
    public void OnSceneLoadStart(NetworkRunner runner) { }
    public void OnObjectExitAOI(NetworkRunner runner, NetworkObject obj, PlayerRef player) { }
    public void OnObjectEnterAOI(NetworkRunner runner, NetworkObject obj, PlayerRef player) { }
}
