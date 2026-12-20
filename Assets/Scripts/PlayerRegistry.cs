using System;
using Fusion;
using UnityEngine;

public struct LobbyPlayerData : INetworkStruct
{
    public NetworkString<_32> Nick;
    public int ClassIndex;
}

/// <summary>
/// Danh sách nick + class do host giữ. Gắn lên một prefab có NetworkObject,
/// host Spawn đúng 1 lần sau StartGame. Object này sống qua cả scene Game.
/// </summary>
public class PlayerRegistry : NetworkBehaviour, IPlayerLeft
{
    private const int MAX_PLAYERS = 4;

    public static PlayerRegistry Instance { get; private set; }

    /// <summary>Được gọi trên mọi máy mỗi khi danh sách thay đổi.</summary>
    public static event Action Changed;

    /// <summary>Được gọi trên mọi máy khi có tin nhắn: (nick, nội dung, có phải của mình).</summary>
    public static event Action<string, string, bool> ChatReceived;

    [Networked, Capacity(MAX_PLAYERS)]
    private NetworkDictionary<PlayerRef, LobbyPlayerData> Players => default;

    private ChangeDetector _changes;

    public override void Spawned()
    {
        Instance = this;
        Runner.MakeDontDestroyOnLoad(gameObject);
        _changes = GetChangeDetector(ChangeDetector.Source.SimulationState);

        // Mỗi máy (kể cả host) tự gửi thông tin của chính mình
        Submit(LobbyNetworkManager.LocalPlayerNickName, PlayerPrefs.GetInt("SelectedClass", 0));

        NotifyChanged();
    }

    public override void Despawned(NetworkRunner runner, bool hasState)
    {
        if (Instance == this) Instance = null;
    }

    public override void Render()
    {
        foreach (var propertyName in _changes.DetectChanges(this))
        {
            if (propertyName == nameof(Players)) NotifyChanged();
        }
    }

    // Chỉ host xử lý: xóa người đã thoát
    public void PlayerLeft(PlayerRef player)
    {
        if (HasStateAuthority) Players.Remove(player);
    }

    /// <summary>Gửi nick + class của người chơi trên máy này lên host.</summary>
    public void Submit(string nick, int classIndex)
    {
        Rpc_Submit(nick, classIndex);
    }

    /// <summary>Host: xoá slot của người không còn trong phòng (dùng sau host migration).</summary>
    public void PruneInactive(System.Collections.Generic.ICollection<PlayerRef> active)
    {
        if (!HasStateAuthority) return;

        var stale = new System.Collections.Generic.List<PlayerRef>();
        foreach (var pair in Players)
            if (!active.Contains(pair.Key)) stale.Add(pair.Key);

        foreach (var p in stale) Players.Remove(p);
    }

    public bool TryGet(PlayerRef player, out LobbyPlayerData data)
    {
        return Players.TryGet(player, out data);
    }

    // ── Chat ─────────────────────────────────────────────────────────────────

    // RPC tối đa 512 byte. 100 ký tự C# tốn nhiều nhất 300 byte UTF-8, còn chỗ cho nick.
    public const int MAX_CHAT_LENGTH = 100;

    public void SendChat(string message)
    {
        if (string.IsNullOrWhiteSpace(message)) return;

        Rpc_SendChat(LimitChat(message.Trim()));
    }

    private static string LimitChat(string message)
    {
        if (message.Length <= MAX_CHAT_LENGTH) return message;

        int length = MAX_CHAT_LENGTH;
        if (char.IsHighSurrogate(message[length - 1])) length--; // không cắt đôi emoji
        return message.Substring(0, length);
    }

    // Client → Host: host lấy nick từ registry nên không giả tên người khác được
    [Rpc(RpcSources.All, RpcTargets.StateAuthority, HostMode = RpcHostMode.SourceIsHostPlayer)]
    private void Rpc_SendChat(string message, RpcInfo info = default)
    {
        if (string.IsNullOrEmpty(message)) return;
        if (!Players.TryGet(info.Source, out var data)) return;

        Rpc_ReceiveChat(info.Source, data.Nick.ToString(), LimitChat(message));
    }

    // Host → tất cả mọi người trong phòng
    /// <summary>Host bấm Start: mọi máy (host + client) bật loading screen của lobby.
    /// Phải đi qua NetworkBehaviour này vì LobbyNetworkManager là MonoBehaviour thường — [Rpc] ở đó không được weave nên chỉ chạy local.</summary>
    public void BroadcastStartGameLoading()
    {
        if (HasStateAuthority) Rpc_StartGameLoading();
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    private void Rpc_StartGameLoading()
    {
        LobbyNetworkManager lobby = FindFirstObjectByType<LobbyNetworkManager>();
        if (lobby != null) lobby.ShowStartGameLoading();
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    private void Rpc_ReceiveChat(PlayerRef sender, string nick, string message)
    {
        ChatReceived?.Invoke(nick, message, sender == Runner.LocalPlayer);
    }

    // info.Source do Fusion điền, nên client không thể sửa dữ liệu của người khác
    [Rpc(RpcSources.All, RpcTargets.StateAuthority, HostMode = RpcHostMode.SourceIsHostPlayer)]
    private void Rpc_Submit(NetworkString<_32> nick, int classIndex, RpcInfo info = default)
    {
        Players.Set(info.Source, new LobbyPlayerData
        {
            Nick = MakeUniqueNick(nick.ToString(), info.Source),
            ClassIndex = Mathf.Max(0, classIndex)
        });
    }

    // Host: nick trùng (không phân biệt hoa thường) với người khác thì thêm hậu tố " (2)", " (3)"...
    // Người đang gửi lại nick của chính mình không bị tính là trùng.
    private string MakeUniqueNick(string nick, PlayerRef owner)
    {
        nick = (nick ?? "").Trim();
        if (nick.Length == 0) nick = "Player";

        string candidate = nick;
        for (int n = 2; IsNickTaken(candidate, owner); n++)
        {
            string suffix = " (" + n + ")";
            // NetworkString<_32>: tối đa 32 ký tự, cắt phần tên để chừa chỗ cho hậu tố
            int keep = Mathf.Min(nick.Length, 32 - suffix.Length);
            candidate = nick.Substring(0, keep) + suffix;
        }
        return candidate;
    }

    private bool IsNickTaken(string nick, PlayerRef owner)
    {
        foreach (var pair in Players)
        {
            if (pair.Key == owner) continue;
            if (string.Equals(pair.Value.Nick.ToString(), nick, StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }

    private void NotifyChanged()
    {
        // Chép ra dictionary tĩnh để các script cũ vẫn dùng được (chỉ đọc)
        foreach (var pair in Players)
        {
            LobbyNetworkManager.PlayerNickNames[pair.Key] = pair.Value.Nick.ToString();
            LobbyNetworkManager.PlayerAvatars[pair.Key] = pair.Value.ClassIndex;
        }

        Changed?.Invoke();
    }
}