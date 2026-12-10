using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Biến mọi AudioSource trên object này (và con) thành âm thanh KHÔNG GIAN: càng xa người nghe càng nhỏ, ngoài Max Distance thì im.
/// Gắn vào ROOT của prefab Player / Npc / Enemy / Vehicle / hiệu ứng... (bước chân, súng, hurt/heal, động cơ).
/// Không gắn cho âm thanh UI (mua bán, nhặt đồ, nhạc nền) — các nguồn đó giữ 2D.
/// Áp dụng lúc Awake nên không phải chỉnh tay từng AudioSource trong Inspector.
/// </summary>
[DisallowMultipleComponent]
public class SpatialSound : MonoBehaviour
{
    [SerializeField] private bool includeChildren = true;
    [Tooltip("Trong khoảng này âm thanh còn to nhất (đơn vị world). Game 2D thường 1.5 – 3")]
    [SerializeField, Min(0.1f)] private float minDistance = 2f;
    [Tooltip("Xa hơn khoảng này thì không nghe thấy. Cỡ nửa chiều rộng màn hình + một chút (thường 10 – 16)")]
    [SerializeField, Min(0.2f)] private float maxDistance = 14f;
    [SerializeField] private AudioRolloffMode rolloff = AudioRolloffMode.Linear;
    [Tooltip("1 = hoàn toàn 3D (nghe theo khoảng cách). Dưới 1 sẽ vẫn nghe được ở xa một phần")]
    [SerializeField, Range(0f, 1f)] private float spatialBlend = 1f;
    [SerializeField] private List<AudioSource> exclude = new List<AudioSource>();

    private void Awake() { Apply(); }

    [ContextMenu("Apply Now")]
    public void Apply()
    {
        AudioSource[] sources = includeChildren ? GetComponentsInChildren<AudioSource>(true) : GetComponents<AudioSource>();
        foreach (AudioSource s in sources)
        {
            if (s == null || exclude.Contains(s)) continue;
            s.spatialBlend = spatialBlend;
            s.rolloffMode = rolloff;
            s.minDistance = minDistance;
            s.maxDistance = Mathf.Max(maxDistance, minDistance + 0.1f);
            s.dopplerLevel = 0f;   // game 2D: không méo tiếng khi di chuyển nhanh
            s.spread = 0f;
        }
    }
}
