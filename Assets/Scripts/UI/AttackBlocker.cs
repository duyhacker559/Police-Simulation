using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Gắn lên bất kỳ UI (panel, nút, thanh chat...) mà khi chuột đang nằm trên đó thì KHÔNG được tấn công.
/// Tự đăng ký vào một danh sách tĩnh khi bật / tắt, nên chỉ cần gắn component, không phải kéo vào list nào.
///
/// Dùng: if (AttackBlocker.IsAttackBlocked()) return;   // trước khi bắn / vung vũ khí
///
/// - Hover: kiểm tra bằng RectTransform (không cần Raycast Target), đúng cả khi Canvas là Overlay hay Screen Space - Camera.
/// - Nhấn chuột bắt đầu trên UI thì giữ chặn tới khi nhả (kéo chuột ra ngoài khi đang giữ cũng không bắn nhầm).
/// - blockWhileActive: chặn suốt lúc UI đang bật dù chuột không hover (vd. inventory / shop toàn màn hình).
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(RectTransform))]
public class AttackBlocker : MonoBehaviour
{
    [Tooltip("Chặn suốt lúc UI này đang bật, không cần hover")]
    public bool blockWhileActive = false;

    private static readonly List<AttackBlocker> Active = new List<AttackBlocker>();

    private RectTransform _rt;
    private Canvas _rootCanvas;

    private void Awake() { _rt = (RectTransform)transform; }
    private void OnEnable() { if (!Active.Contains(this)) Active.Add(this); }
    private void OnDisable() { Active.Remove(this); }

    private bool IsPointerOver(Vector2 screenPos)
    {
        if (_rt == null) _rt = (RectTransform)transform;
        if (_rootCanvas == null)
        {
            Canvas c = GetComponentInParent<Canvas>();
            _rootCanvas = c != null ? c.rootCanvas : null;
        }

        // Overlay: camera = null. Screen Space - Camera / World Space: dùng worldCamera của Canvas
        Camera cam = null;
        if (_rootCanvas != null && _rootCanvas.renderMode != RenderMode.ScreenSpaceOverlay)
            cam = _rootCanvas.worldCamera != null ? _rootCanvas.worldCamera : Camera.main;

        return RectTransformUtility.RectangleContainsScreenPoint(_rt, screenPos, cam);
    }

    // ── API tĩnh ────────────────────────────────────────────────────────────
    private static int _frame = -1;
    private static bool _blocked;
    private static bool _pressedOnUI;

    /// <summary>Chuột đang nằm trên (hoặc bắt đầu nhấn trên) một AttackBlocker → true. Tính 1 lần mỗi frame.</summary>
    public static bool IsAttackBlocked()
    {
        if (_frame == Time.frameCount) return _blocked;
        _frame = Time.frameCount;

        Vector2 mouse = Input.mousePosition;
        bool over = false;
        bool always = false;

        for (int i = Active.Count - 1; i >= 0; i--)
        {
            AttackBlocker b = Active[i];
            if (b == null) { Active.RemoveAt(i); continue; }

            if (b.blockWhileActive) { always = true; break; }
            if (b.IsPointerOver(mouse)) { over = true; break; }
        }

        if (Input.GetMouseButtonDown(0)) _pressedOnUI = over;
        if (!Input.GetMouseButton(0)) _pressedOnUI = false;

        _blocked = always || over || _pressedOnUI;
        return _blocked;
    }

    /// <summary>Nhấn chuột bắt đầu trên UI (chưa nhả)?</summary>
    public static bool PressStartedOnUI => _pressedOnUI;

    // Reset khi vào Play mode lại (Domain Reload tắt)
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() { Active.Clear(); _frame = -1; _blocked = false; _pressedOnUI = false; }
}
