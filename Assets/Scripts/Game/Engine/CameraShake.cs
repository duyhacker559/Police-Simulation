using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Rung camera cục bộ (mỗi máy tự tính, không cần mạng). Nguồn rung: <see cref="Add"/> (ví dụ vụ nổ của AreaAttack).
/// Player.UpdateCamera cộng <see cref="Sample"/> vào vị trí camera mỗi frame.
/// Nhiều vụ rung cùng lúc cộng dồn (giới hạn ở MaxOffset); độ mạnh giảm dần theo thời gian và theo khoảng cách tới camera.
/// </summary>
public static class CameraShake
{
    private struct Shake { public float intensity, duration, elapsed; }

    /// <summary>Độ lệch tối đa (đơn vị thế giới) dù cộng dồn nhiều vụ nổ.</summary>
    public const float MaxOffset = 1.0f;

    private static readonly List<Shake> shakes = new List<Shake>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() { shakes.Clear(); }

    /// <param name="source">Vị trí xảy ra vụ nổ.</param>
    /// <param name="intensity">Độ lệch camera lớn nhất (đơn vị thế giới) khi đứng sát nguồn.</param>
    /// <param name="duration">Thời gian rung (giây).</param>
    /// <param name="radius">Bán kính ảnh hưởng: càng xa càng yếu, ngoài bán kính thì không rung. 0 = không giảm theo khoảng cách.</param>
    public static void Add(Vector2 source, float intensity, float duration, float radius)
    {
        if (intensity <= 0f || duration <= 0f) return;

        float scale = 1f;
        if (radius > 0f)
        {
            Camera cam = Camera.main;
            if (cam != null)
            {
                float dist = Vector2.Distance(source, cam.transform.position);
                scale = Mathf.Clamp01(1f - dist / radius);
            }
        }
        if (scale <= 0f) return;

        shakes.Add(new Shake { intensity = intensity * scale, duration = duration, elapsed = 0f });
    }

    /// <summary>Độ lệch camera frame này (gọi đúng một lần mỗi frame). Zero khi không có vụ rung nào.</summary>
    public static Vector2 Sample(float dt)
    {
        if (shakes.Count == 0) return Vector2.zero;

        float amplitude = 0f;
        for (int i = shakes.Count - 1; i >= 0; i--)
        {
            Shake s = shakes[i];
            s.elapsed += dt;
            if (s.elapsed >= s.duration) { shakes.RemoveAt(i); continue; }

            float k = 1f - s.elapsed / s.duration;   // giảm dần về 0
            amplitude += s.intensity * k * k;
            shakes[i] = s;
        }

        return Random.insideUnitCircle * Mathf.Min(amplitude, MaxOffset);
    }
}
