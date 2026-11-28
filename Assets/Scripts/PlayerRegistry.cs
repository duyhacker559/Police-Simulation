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

    public bool TryGet(PlayerRef player, out LobbyPlayerData data)
    {
        return Players.TryGet(player, out data);
    }

    // info.Source do Fusion điền, nên client không thể sửa dữ liệu của người khác
    [Rpc(RpcSources.All, RpcTargets.StateAuthority, HostMode = RpcHostMode.SourceIsHostPlayer)]
    private void Rpc_Submit(NetworkString<_32> nick, int classIndex, RpcInfo info = default)
    {
        Players.Set(info.Source, new LobbyPlayerData
        {
            Nick = nick,
            ClassIndex = Mathf.Max(0, classIndex)
        });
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
