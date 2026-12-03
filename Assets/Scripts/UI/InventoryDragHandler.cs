using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public class SimpleDrag : MonoBehaviour, IPointerDownHandler, IPointerUpHandler
{
    private bool isDragging = false;
    private RectTransform rectTransform;

    void Awake()
    {
        rectTransform = GetComponent<RectTransform>();
    }

    public void OnPointerDown(PointerEventData eventData)
    {
        isDragging = true;
    }

    public void OnPointerUp(PointerEventData eventData)
    {
        isDragging = false;
    }

    void Update()
    {
        if (isDragging)
        {
            // Camera lấy theo render mode của Canvas (Overlay = null) → đúng cả khi Canvas là Screen Space - Camera
            Vector2 pos;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(
                transform.parent as RectTransform,
                Input.mousePosition,
                DragPayload.GetUICamera(rectTransform),
                out pos
            );
            rectTransform.anchoredPosition = pos;
        }
    }
}

public static class DragPayload
{
    public static GameObject CurrentDraggedIcon;
    public static ItemInstance ItemData;
    public static Sprite icon;

    public static string dragType = "";
    public static GameObject dragger;

    /// <summary>Camera dùng để đổi toạ độ màn hình ↔ UI: null nếu Canvas là Screen Space - Overlay.</summary>
    public static Camera GetUICamera(Component c)
    {
        Canvas canvas = c != null ? c.GetComponentInParent<Canvas>() : null;
        if (canvas != null) canvas = canvas.rootCanvas;
        if (canvas == null || canvas.renderMode == RenderMode.ScreenSpaceOverlay) return null;
        return canvas.worldCamera != null ? canvas.worldCamera : Camera.main;
    }

    /// <summary>Đặt icon theo vị trí con trỏ (toạ độ màn hình), đúng với mọi render mode của Canvas.</summary>
    public static void FollowPointer(RectTransform rt, Vector2 screenPos)
    {
        if (rt == null) return;
        RectTransform parent = rt.parent as RectTransform;
        if (parent == null) { rt.position = screenPos; return; }

        if (RectTransformUtility.ScreenPointToWorldPointInRectangle(parent, screenPos, GetUICamera(rt), out Vector3 world))
            rt.position = world;
    }
}