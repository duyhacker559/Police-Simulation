using System.Collections.Generic;
using UnityEngine;

public enum NpcGender : byte { Male = 0, Female = 1 }

/// <summary>
/// Một bộ trang phục: body + tay LUÔN đi cùng nhau (body đã có đầu nên NPC không còn Head sprite riêng).
/// animatorController: nếu Body của rig được vẽ bằng Animation thì gán controller tương ứng với body này.
/// </summary>
[System.Serializable]
public class NpcOutfit
{
    public string label;
    public Sprite bodySprite;
    public Sprite handSprite;
    [Tooltip("Trống = giữ controller của prefab / NpcData.animatorController")]
    public RuntimeAnimatorController animatorController;
}

/// <summary>
/// Một giới tính của NPC: combo tên riêng + các bộ quần áo riêng.
/// Đặt asset ở Resources/Add/NpcGender (mỗi giới 1 asset). Create → Items → NpcGenderProfile.
/// </summary>
[CreateAssetMenu(fileName = "NpcGenderProfile", menuName = "Items/NpcGenderProfile")]
public class NpcGenderProfile : ScriptableObject
{
    public NpcGender gender = NpcGender.Male;

    [Tooltip("Tỉ lệ spawn tương đối của giới này (vd Male 1, Female 1 = 50/50)")]
    [Min(0)] public int spawnWeight = 1;

    [Header("Tên (Họ + Tên riêng của giới này)")]
    public NpcNameList nameList;

    [Header("Import (xem Inspector: nút Import Sprites)")]
    [Tooltip("Thư mục chứa 3 folder con Outfit / Leg / Hair. Mỗi giới trỏ một thư mục riêng, vd Assets/Sprites/Npc/Male")]
    public string spriteFolder = "Assets/Sprites/Npc";

    [Header("Trang phục")]
    [Tooltip("Body + tay đi chung một bộ")]
    public List<NpcOutfit> outfits = new List<NpcOutfit>();
    [Tooltip("Chân (dùng cho cả trái và phải). Trống = giữ sprite của prefab")]
    public List<Sprite> legs = new List<Sprite>();
    [Tooltip("Tóc. Trống = giữ sprite của prefab")]
    public List<Sprite> hairs = new List<Sprite>();

    public NpcOutfit GetOutfit(int i) => i >= 0 && i < outfits.Count ? outfits[i] : null;
    public Sprite GetLeg(int i) => i >= 0 && i < legs.Count ? legs[i] : null;
    public Sprite GetHair(int i) => i >= 0 && i < hairs.Count ? hairs[i] : null;

    /// <summary>Chỉ số ngẫu nhiên, -1 nếu danh sách trống.</summary>
    public static int RandomIndex(int count) => count > 0 ? Random.Range(0, count) : -1;
}
