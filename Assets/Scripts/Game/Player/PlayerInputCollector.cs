using Fusion;
using Fusion.Sockets;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Đặt lên cùng GameObject với NetworkRunner (hoặc bất kỳ MonoBehaviour nào trong scene).
/// Thu thập input mỗi frame và đưa vào Fusion network tick.
/// </summary>
public class PlayerInputCollector : MonoBehaviour, INetworkRunnerCallbacks
{
    private NetworkRunner _runner;

    private void Awake()
    {
        // Component nằm cùng GameObject với runner → lấy trực tiếp, tránh bắt nhầm runner cũ khi host migration
        _runner = GetComponent<NetworkRunner>();
        if (_runner == null) _runner = FindObjectOfType<NetworkRunner>();
        if (_runner != null)
            _runner.AddCallbacks(this);
    }

    private void OnDestroy()
    {
        if (_runner != null)
            _runner.RemoveCallbacks(this);
    }

    // Fusion gọi hàm này mỗi network tick trên client có input authority
    public void OnInput(NetworkRunner runner, NetworkInput input)
    {
        var data = new PlayerNetworkInput();

        if (!PlayerUI.isChatting)
        {
            data.Movement = new Vector2(Input.GetAxisRaw("Horizontal"), Input.GetAxisRaw("Vertical"));
            data.Dash = Input.GetKey(KeyCode.Q);
            data.Sprint = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
            data.Fire = Input.GetMouseButton(0) && !AttackBlocker.IsAttackBlocked();
            data.Reload = Input.GetKeyDown(KeyCode.R);
            data.SwitchWP = Input.GetKeyDown(KeyCode.F);
            data.Inventory = Input.GetKeyDown(KeyCode.B);
            data.Interact = Input.GetKey(KeyCode.E);
        }

        // Mouse world position — cần camera của local player
        if (Camera.main != null)
            data.MouseWorldPos = Camera.main.ScreenToWorldPoint(Input.mousePosition);

        input.Set(data);
    }

    // --- Unused stubs ---
    public void OnPlayerJoined(NetworkRunner runner, PlayerRef player) { }
    public void OnPlayerLeft(NetworkRunner runner, PlayerRef player) { }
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