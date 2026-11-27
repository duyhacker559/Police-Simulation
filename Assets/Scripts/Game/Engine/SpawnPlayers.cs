using UnityEngine;
using Fusion;
using Fusion.Sockets;
using System.Collections;
using System.Collections.Generic;

/// <summary>
/// Đặt script này lên một GameObject trong scene Game (có BoxCollider2D làm spawn area).
/// KHÔNG cần NetworkObject.
/// </summary>
public class SpawnPlayers : MonoBehaviour, INetworkRunnerCallbacks
{
    public GameObject playerPrefab;

    private NetworkRunner _runner;
    private bool _spawned = false;

    private void Awake()
    {
        _runner = FindObjectOfType<NetworkRunner>();
        if (_runner != null)
            _runner.AddCallbacks(this);
        else
            Debug.LogError("[SpawnPlayers] Không tìm thấy NetworkRunner.");
    }

    private void Start()
    {
        // Fallback: nếu OnPlayerJoined đã fired trước Awake
        if (!_spawned && _runner != null && _runner.IsRunning)
            StartCoroutine(SpawnAfterFrame(_runner));
    }

    private void OnDestroy()
    {
        if (_runner != null)
            _runner.RemoveCallbacks(this);
    }

    public void OnPlayerJoined(NetworkRunner runner, PlayerRef player)
    {
        if (player != runner.LocalPlayer) return;
        StartCoroutine(SpawnAfterFrame(runner));
    }

    private IEnumerator SpawnAfterFrame(NetworkRunner runner)
    {
        if (_spawned) yield break;
        _spawned = true;

        yield return null; // chờ 1 frame để prefab load xong

        BoxCollider2D area = GetComponent<BoxCollider2D>();
        Vector2 spawnPos = area != null
            ? DayNightCycle2D.GetRandomPositionInBarrier(area, new Vector2(2, 2))
            : (Vector2)transform.position;

        int classIndex = 0;
        if (LobbyNetworkManager.PlayerAvatars != null)
            LobbyNetworkManager.PlayerAvatars.TryGetValue(runner.LocalPlayer, out classIndex);

        int capturedClass = classIndex;

        Debug.Log($"[SpawnPlayers] Spawning player class={capturedClass} at {spawnPos}");

        runner.Spawn(
            playerPrefab,
            spawnPos,
            Quaternion.identity,
            runner.LocalPlayer,
            (r, networkObject) =>
            {
                Player p = networkObject.GetComponent<Player>();
                if (p != null)
                    p.ClassIndex = capturedClass;
            }
        );
    }

    // --- Unused INetworkRunnerCallbacks stubs ---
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
    public void OnHostMigration(NetworkRunner runner, HostMigrationToken hostMigrationToken) { }
    public void OnReliableDataReceived(NetworkRunner runner, PlayerRef player, ReliableKey key, System.ReadOnlySpan<byte> data) { }
    public void OnReliableDataProgress(NetworkRunner runner, PlayerRef player, ReliableKey key, float progress) { }
    public void OnSceneLoadDone(NetworkRunner runner) { }
    public void OnSceneLoadStart(NetworkRunner runner) { }
    public void OnObjectExitAOI(NetworkRunner runner, NetworkObject obj, PlayerRef player) { }
    public void OnObjectEnterAOI(NetworkRunner runner, NetworkObject obj, PlayerRef player) { }
}
