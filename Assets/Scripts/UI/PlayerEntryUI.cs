using UnityEngine;
using UnityEngine.UI;
using TMPro;
using Fusion;

public class PlayerEntryUI : MonoBehaviour
{
    public Image playerAvatar;
    public GameObject leftArrow;
    public GameObject rightArrow;
    public Transform classText;

    public static PlayerClass[] playerClass;

    private PlayerRef _playerRef;
    private NetworkRunner _runner;

    void Awake()
    {
        playerClass = Resources.LoadAll<PlayerClass>("Add/PlayerClass");
    }

    public void SetPlayerInfo(PlayerRef player, NetworkRunner runner)
    {
        _playerRef = player;
        _runner    = runner;

        // Đăng ký với broadcaster để nhận refresh khi avatar thay đổi
        AvatarBroadcaster.Instance?.RegisterEntry(this);

        RefreshAvatar();
    }

    private void OnDestroy()
    {
        AvatarBroadcaster.Instance?.UnregisterEntry(this);
    }

    // ── Arrow buttons ────────────────────────────────────────────────────────

    public void OnclickLeftArrow()
    {
        if (!IsOwnEntry()) return;
        ChangeAvatar(-1);
    }

    public void OnClickRightArrow()
    {
        if (!IsOwnEntry()) return;
        ChangeAvatar(1);
    }

    // ── Internal ─────────────────────────────────────────────────────────────

    private bool IsOwnEntry()
    {
        if (_runner == null) return false;
        // Chỉ cho phép local player thay đổi entry của chính mình
        return _playerRef == _runner.LocalPlayer;
    }

    private void ChangeAvatar(int direction)
    {
        if (playerClass == null || playerClass.Length == 0) return;

        // Đọc từ dict chung
        LobbyNetworkManager.PlayerAvatars.TryGetValue(_playerRef, out int current);
        current = (current + direction + playerClass.Length) % playerClass.Length;

        // Ghi vào dict chung
        LobbyNetworkManager.PlayerAvatars[_playerRef] = current;

        // Cập nhật UI local ngay
        ApplyAvatar(current);

        // Broadcast sang các client khác trong room
        AvatarBroadcaster.Instance?.BroadcastAvatar(_runner, _playerRef, current);

        Debug.Log($"[PlayerEntryUI] Avatar changed to {current} ({playerClass[current].name})");
    }

    // Gọi từ bên ngoài khi dict thay đổi (do nhận broadcast)
    public void RefreshAvatar()
    {
        if (!LobbyNetworkManager.PlayerAvatars.TryGetValue(_playerRef, out int idx))
            idx = 0;

        idx = Mathf.Clamp(idx, 0, playerClass != null ? playerClass.Length - 1 : 0);
        ApplyAvatar(idx);
    }

    private void ApplyAvatar(int idx)
    {
        if (playerClass == null || playerClass.Length == 0) return;
        idx = Mathf.Clamp(idx, 0, playerClass.Length - 1);

        if (playerAvatar != null)
            playerAvatar.sprite = playerClass[idx].icon;

        Transform ct = transform.Find("PlayerClass");
        if (ct != null)
            ct.GetComponent<TextMeshProUGUI>().SetText(playerClass[idx].name);
    }
}
