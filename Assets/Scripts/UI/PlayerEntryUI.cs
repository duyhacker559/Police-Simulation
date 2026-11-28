using UnityEngine;
using UnityEngine.UI;
using TMPro;
using Fusion;

public class PlayerEntryUI : MonoBehaviour
{
    public Image playerAvatar;
    public GameObject leftArrow;
    public GameObject rightArrow;

    [Header("UI")]
    [SerializeField] private Image prevClass;
    [SerializeField] private Image nextClass;

    public static PlayerClass[] playerClass;

    private PlayerRef _playerRef;
    private NetworkRunner _runner;
    private bool _isOffline; // entry trên panel solo, chưa có runner

    void Awake()
    {
        LoadClasses();
    }

    // Chỉ đọc asset một lần
    public static void LoadClasses()
    {
        if (playerClass == null || playerClass.Length == 0)
            playerClass = Resources.LoadAll<PlayerClass>("Add/PlayerClass");
    }

    public void SetOfflineInfo()
    {
        _isOffline = true;
        _runner = null;

        ApplyAvatar(PlayerPrefs.GetInt("SelectedClass", 0));
    }

    public void SetPlayerInfo(PlayerRef player, NetworkRunner runner, int classIndex)
    {
        _playerRef = player;
        _runner = runner;
        _isOffline = false;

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
        if (_isOffline) return true;
        if (_runner == null) return false;
        return _playerRef == _runner.LocalPlayer;
    }

    private void ChangeAvatar(int direction)
    {
        if (playerClass == null || playerClass.Length == 0) return;

        if (_isOffline)
        {
            int current = Mathf.Clamp(PlayerPrefs.GetInt("SelectedClass", 0), 0, playerClass.Length - 1);
            int selected = (current + direction + playerClass.Length) % playerClass.Length;

            // PlayerRegistry sẽ đọc giá trị này khi bấm Start
            PlayerPrefs.SetInt("SelectedClass", selected);
            PlayerPrefs.Save();
            ApplyAvatar(selected);
            return;
        }

        if (!IsOwnEntry())
        {
            nextClass.enabled = false;
            prevClass.enabled = false;
        }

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