using UnityEngine;

[CreateAssetMenu(fileName = "AreaAttackItem", menuName = "Scriptable Objects/AreaAttackItem")]
public class AreaAttackItem : ProjectileItem
{
    [Header("Camera shake (khi vùng đánh / vụ nổ xảy ra)")]
    [Tooltip("Bật: mỗi lần vùng đánh này xảy ra, camera của mọi người chơi gần đó rung")]
    public bool shakeCamera = false;
    [Tooltip("Độ lệch camera lớn nhất (đơn vị thế giới) khi đứng sát vụ nổ. Gợi ý: 0.15 nhẹ, 0.3 vừa, 0.6 mạnh")]
    [Min(0f)] public float shakeIntensity = 0.3f;
    [Tooltip("Thời gian rung (giây)")]
    [Min(0f)] public float shakeDuration = 0.35f;
    [Tooltip("Bán kính ảnh hưởng: càng xa càng rung yếu, ngoài bán kính thì không rung. 0 = rung đều bất kể xa gần")]
    [Min(0f)] public float shakeRadius = 12f;
}
