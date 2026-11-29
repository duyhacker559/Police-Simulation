using System.Collections.Generic;
using UnityEngine;

/// <summary>Khu vực giao nộp NPC: đồn cảnh sát (bắt giữ) hoặc bệnh xá (cứu chữa).</summary>
public class DropOffZone : MonoBehaviour
{
    public enum ZoneType { PoliceStation, Infirmary }

    public ZoneType zone = ZoneType.PoliceStation;
    [Tooltip("Dùng khi object không có Collider2D")]
    public float radius = 3f;

    private Collider2D _col;
    private static readonly List<DropOffZone> All = new List<DropOffZone>();

    private void Awake() { _col = GetComponent<Collider2D>(); }
    private void OnEnable() { All.Add(this); }
    private void OnDisable() { All.Remove(this); }

    public bool Contains(Vector2 p)
    {
        if (_col != null) return _col.OverlapPoint(p);
        return Vector2.Distance(p, transform.position) <= radius;
    }

    public static DropOffZone FindByType(ZoneType type)
    {
        for (int i = 0; i < All.Count; i++)
            if (All[i] != null && All[i].zone == type) return All[i];
        return null;
    }

    public static DropOffZone Find(Vector2 p)
    {
        for (int i = 0; i < All.Count; i++)
            if (All[i] != null && All[i].Contains(p)) return All[i];
        return null;
    }

    private void OnDrawGizmos()
    {
        Gizmos.color = zone == ZoneType.PoliceStation ? new Color(0.2f, 0.4f, 1f, 0.5f) : new Color(0.2f, 1f, 0.4f, 0.5f);
        if (GetComponent<Collider2D>() == null) Gizmos.DrawWireSphere(transform.position, radius);
    }
}
