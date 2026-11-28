using UnityEngine;
using UnityEngine.UI;
using TMPro;
using Fusion;

public class PlayerEntryUI : MonoBehaviour
{
    public Image playerAvatar;
    public GameObject leftArrow;
    public GameObject rightArrow;

    public static PlayerClass[] playerClass;

    private PlayerRef _playerRef;
    private NetworkRunner _runner;

    void Awake()
    {
        playerClass = Resources.LoadAll<PlayerClass>("Add/PlayerClass");
    }

    public void SetPlayerInfo(PlayerRef player, NetworkRunner runner, int classIndex)
    {
        _playerRef = player;
        _runner = runner;

        ApplyAvatar(classIndex);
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
        return _playerRef == _runner.LocalPlayer;
    }

    private void ChangeAvatar(int direction)
    {
        if (playerClass == null || playerClass.Length == 0) return;

        PlayerRegistry registry = PlayerRegistry.Instance;
        if (registry == null || !registry.TryGet(_playerRef, out var data)) return;

        int next = (data.ClassIndex + direction + playerClass.Length) % playerClass.Length;

        // Lưu để lần vào phòng sau vẫn giữ class đã chọn
        PlayerPrefs.SetInt("SelectedClass", next);
        PlayerPrefs.Save();

        // Chỉ gửi yêu cầu; UI tự cập nhật khi host đồng bộ về
        registry.Submit(data.Nick.ToString(), next);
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