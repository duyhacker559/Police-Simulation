using Fusion;
using Fusion.Sockets;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// MonoBehaviour đặt trong scene Menu/Lobby.
/// Gửi lựa chọn class lên server qua SessionProperty,
/// server broadcast lại cho tất cả client qua OnSessionListUpdated
/// hoặc dùng custom message.
///
/// Cách đơn giản nhất cho lobby: dùng Fusion SessionProperty
/// để lưu classIndex của từng player (key = "avatar_[ActorNumber]").
/// </summary>
public class AvatarBroadcaster : MonoBehaviour, INetworkRunnerCallbacks
{
    public static AvatarBroadcaster Instance { get; private set; }

    private NetworkRunner _runner;

    // Danh sách tất cả PlayerEntryUI trong scene để refresh
    private readonly List<PlayerEntryUI> _entries = new List<PlayerEntryUI>();

    private void Awake()
    {
        Instance = this;
        _runner  = FindObjectOfType<NetworkRunner>();
        if (_runner != null)
            _runner.AddCallbacks(this);
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
        if (_runner != null)
            _runner.RemoveCallbacks(this);
    }

    public void RegisterEntry(PlayerEntryUI entry)
    {
        if (!_entries.Contains(entry))
            _entries.Add(entry);
    }

    public void UnregisterEntry(PlayerEntryUI entry)
    {
        _entries.Remove(entry);
    }

    /// <summary>
    /// Gọi khi local player thay đổi class.
    /// Lưu vào SessionProperty để tất cả client đọc được.
    /// </summary>
    public void BroadcastAvatar(NetworkRunner runner, PlayerRef player, int classIndex)
    {
        if (runner == null || !runner.IsRunning) return;

        // Lưu vào session properties — Fusion sync tự động
        string key = "avatar_" + player.PlayerId;
        runner.SessionInfo.UpdateCustomProperties(
            new Dictionary<string, SessionProperty> {
                { key, classIndex }
            }
        );
    }

    // Fusion gọi khi SessionProperty thay đổi
    public void OnSessionListUpdated(NetworkRunner runner, List<SessionInfo> sessionList) { }

    // Nhận update khi session property thay đổi — không có callback trực tiếp trong Fusion 2
    // Dùng polling trong Update thay thế
    private float _pollTimer = 0f;

    private void Update()
    {
        if (_runner == null || !_runner.IsRunning) return;

        _pollTimer += Time.deltaTime;
        if (_pollTimer < 0.5f) return;
        _pollTimer = 0f;

        PollSessionProperties();
    }

    private void PollSessionProperties()
    {
        if (_runner.SessionInfo == null) return;

        var props = _runner.SessionInfo.Properties;
        if (props == null) return;

        foreach (var kvp in props)
        {
            if (!kvp.Key.StartsWith("avatar_")) continue;

            if (!int.TryParse(kvp.Key.Replace("avatar_", ""), out int playerId)) continue;

            // Tìm PlayerRef tương ứng
            foreach (PlayerRef p in _runner.ActivePlayers)
            {
                if (p.PlayerId != playerId) continue;

                int classIndex = kvp.Value;
                if (!LobbyNetworkManager.PlayerAvatars.TryGetValue(p, out int current)
                    || current != classIndex)
                {
                    LobbyNetworkManager.PlayerAvatars[p] = classIndex;
                    RefreshEntry(p);
                }
                break;
            }
        }
    }

    private void RefreshEntry(PlayerRef player)
    {
        if (!LobbyNetworkManager.PlayerNickNames.TryGetValue(player, out string nick)) return;

        foreach (PlayerEntryUI entry in _entries)
        {
            if (entry != null && entry.gameObject.name == nick)
            {
                entry.RefreshAvatar();
                break;
            }
        }
    }

    // --- Unused stubs ---
    public void OnPlayerJoined(NetworkRunner runner, PlayerRef player) { }
    public void OnPlayerLeft(NetworkRunner runner, PlayerRef player) { }
    public void OnInput(NetworkRunner runner, NetworkInput input) { }
    public void OnInputMissing(NetworkRunner runner, PlayerRef player, NetworkInput input) { }
    public void OnShutdown(NetworkRunner runner, ShutdownReason shutdownReason) { }
    public void OnConnectedToServer(NetworkRunner runner) { }
    public void OnDisconnectedFromServer(NetworkRunner runner, NetDisconnectReason reason) { }
    public void OnConnectRequest(NetworkRunner runner, NetworkRunnerCallbackArgs.ConnectRequest request, byte[] token) { }
    public void OnConnectFailed(NetworkRunner runner, NetAddress remoteAddress, NetConnectFailedReason reason) { }
    public void OnCustomAuthenticationResponse(NetworkRunner runner, Dictionary<string, object> data) { }
    public void OnHostMigration(NetworkRunner runner, HostMigrationToken hostMigrationToken) { }
    public void OnReliableDataReceived(NetworkRunner runner, PlayerRef player, ReliableKey key, System.ReadOnlySpan<byte> data) { }
    public void OnReliableDataProgress(NetworkRunner runner, PlayerRef player, ReliableKey key, float progress) { }
    public void OnSceneLoadDone(NetworkRunner runner) { }
    public void OnSceneLoadStart(NetworkRunner runner) { }
    public void OnObjectExitAOI(NetworkRunner runner, NetworkObject obj, PlayerRef player) { }
    public void OnObjectEnterAOI(NetworkRunner runner, NetworkObject obj, PlayerRef player) { }
}
