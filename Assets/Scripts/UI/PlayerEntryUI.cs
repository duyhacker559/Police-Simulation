using UnityEngine;
using UnityEngine.UI;
using TMPro;
using Fusion;
using System.Collections.Generic;

public class PlayerEntryUI : MonoBehaviour
{
    // Static registry of avatar selections keyed by PlayerRef.
    // The local player writes to this dict and broadcasts the change via LobbyNetworkManager.
    public static Dictionary<PlayerRef, int> PlayerAvatars = new Dictionary<PlayerRef, int>();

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

    /// <summary>
    /// Binds this UI entry to a Fusion PlayerRef.
    /// Call this instead of the old SetPlayerInfo(Photon.Realtime.Player).
    /// </summary>
    public void SetPlayerInfo(PlayerRef player, NetworkRunner runner)
    {
        _playerRef = player;
        _runner    = runner;
        UpdatePlayerItem(_playerRef);
    }

    private void ChangeAvatar(int direction)
    {
        if (playerClass == null || playerClass.Length == 0)
        {
            Debug.LogError("Mảng avatars không có phần tử.");
            return;
        }

        PlayerAvatars.TryGetValue(_playerRef, out int currentAvatar);
        currentAvatar = (currentAvatar + direction + playerClass.Length) % playerClass.Length;
        PlayerAvatars[_playerRef] = currentAvatar;

        Debug.Log($"Avatar đã thay đổi sang {currentAvatar}.");
        playerAvatar.sprite = playerClass[currentAvatar].icon;
        transform.Find("PlayerClass").GetComponent<TextMeshProUGUI>().SetText(playerClass[currentAvatar].name);
        Debug.Log($"Cập nhật avatar: {playerAvatar.sprite.name}");
    }

    public void OnclickLeftArrow()
    {
        if (_runner == null) return;
        // Only allow the owning player to change their own entry
        if (LobbyNetworkManager.PlayerNickNames.TryGetValue(_runner.LocalPlayer, out var nick)
            && nick == gameObject.name)
        {
            Debug.Log("Nhấn nút mũi tên trái");
            ChangeAvatar(-1);
        }
    }

    public void OnClickRightArrow()
    {
        if (_runner == null) return;
        if (LobbyNetworkManager.PlayerNickNames.TryGetValue(_runner.LocalPlayer, out var nick)
            && nick == gameObject.name)
        {
            Debug.Log("Nhấn nút mũi tên phải");
            ChangeAvatar(1);
        }
    }

    /// <summary>
    /// Call this whenever PlayerAvatars[playerRef] changes so the UI stays in sync.
    /// (Replaces OnPlayerPropertiesUpdate from PUN2.)
    /// </summary>
    public void RefreshAvatar()
    {
        UpdatePlayerItem(_playerRef);
    }

    private void UpdatePlayerItem(PlayerRef targetPlayer)
    {
        if (!PlayerAvatars.TryGetValue(targetPlayer, out int avatarIndex))
        {
            avatarIndex = 0;
            PlayerAvatars[targetPlayer] = 0;
        }

        if (playerClass == null || playerClass.Length == 0) return;
        avatarIndex = Mathf.Clamp(avatarIndex, 0, playerClass.Length - 1);

        playerAvatar.sprite = playerClass[avatarIndex].icon;
        transform.Find("PlayerClass").GetComponent<TextMeshProUGUI>().SetText(playerClass[avatarIndex].name);
        Debug.Log($"Cập nhật avatar: {playerAvatar.sprite.name}");
    }
}
