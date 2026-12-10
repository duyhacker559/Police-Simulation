using UnityEngine;

/// <summary>
/// Giữ AudioListener ở cùng mặt phẳng (z = 0) với các nguồn âm thanh 2D.
/// Vì sao cần: camera 2D thường đặt ở z = -10; AudioListener trên camera nên MỌI nguồn âm luôn cách người nghe ít nhất 10 đơn vị
/// → âm thanh ở ngay bên cạnh vẫn bị coi là xa (nhỏ / mất), còn nếu để 2D thì nghe được khắp nơi.
///
/// Cách dùng: tạo object con của camera (vd "Listener"), chuyển AudioListener sang object đó (xoá AudioListener trên camera),
/// gắn script này vào object con. Script đặt z của listener = Plane Z mỗi frame, x/y vẫn theo camera.
/// </summary>
[RequireComponent(typeof(AudioListener))]
public class ListenerPlaneLock : MonoBehaviour
{
    [SerializeField] private float planeZ = 0f;

    private void Awake()
    {
        if (GetComponent<Camera>() != null)
            Debug.LogWarning("[ListenerPlaneLock] Script này đang nằm trên chính Camera — sẽ đẩy cả camera về z = " + planeZ +
                             ". Hãy chuyển AudioListener + script sang một object con của camera.", this);
    }

    private void LateUpdate()
    {
        Vector3 p = transform.position;
        if (!Mathf.Approximately(p.z, planeZ)) transform.position = new Vector3(p.x, p.y, planeZ);
    }
}
