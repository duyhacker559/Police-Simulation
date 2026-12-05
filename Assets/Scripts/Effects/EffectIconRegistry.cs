using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Tra icon của DamageEffect theo ID. Sprite không gửi qua mạng được, nên host chỉ gửi ID
/// còn mỗi máy tự tra icon từ dữ liệu Item/Enemy mà máy nào cũng có (Resources/Add/...).
/// Mỗi effect cần ID duy nhất, effect trùng ID thì dùng chung một icon.
/// </summary>
public static class EffectIconRegistry
{
    private static readonly Dictionary<string, Sprite> icons = new Dictionary<string, Sprite>();
    private static bool built;

    public static Sprite GetIcon(string id)
    {
        if (string.IsNullOrEmpty(id)) return null;
        if (!built) Build();
        icons.TryGetValue(id, out Sprite sprite);
        return sprite;
    }

    /// <summary>Đăng ký thủ công (dùng cho effect tạo bằng code / nằm ngoài Item và Enemy).</summary>
    public static void Register(DamageEffect effect)
    {
        if (effect == null || string.IsNullOrEmpty(effect.id) || effect.icon == null) return;
        icons[effect.id] = effect.icon;
    }

    /// <summary>Gọi lại nếu danh sách Item/Enemy được nạp lại.</summary>
    public static void Clear() { icons.Clear(); built = false; }

    private static void Build()
    {
        if (Game.items == null && Game.enemies == null) return;   // Game chưa nạp xong, thử lại lần sau
        built = true;

        if (Game.items != null)
            foreach (Item item in Game.items)
                if (item != null) { RegisterAll(item.effects); RegisterAll(item.passiveDamageEffects); }

        if (Game.enemies != null)
        {
            foreach (EnemyData enemy in Game.enemies)
            {
                if (enemy == null) continue;
                RegisterAll(enemy.explode_Effect);
                if (enemy.meleeAttacks != null)
                    foreach (EnemyMeleeAttack a in enemy.meleeAttacks) if (a != null) RegisterAll(a.Attack_Effect);
                if (enemy.rangedAttacks != null)
                    foreach (EnemyRangedAttack a in enemy.rangedAttacks) if (a != null) RegisterAll(a.Attack_Effect);
            }
        }
    }

    private static void RegisterAll(List<DamageEffect> list)
    {
        if (list == null) return;
        foreach (DamageEffect e in list) Register(e);
    }
}
