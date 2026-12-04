using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>Cách cộng giá trị của một Modify số (Int/Float).</summary>
[Serializable]
public enum ModifyMode
{
    [Tooltip("Cộng thẳng vào giá trị gốc (vd. +20)")]
    Flat,
    [Tooltip("Cộng theo % giá trị gốc (Value = 10 nghĩa là +10%, -30 nghĩa là -30%)")]
    Percent
}

/// <summary>
/// Key (Modify.modify_ID) thường dùng. Chỉ là hằng số cho tiện, KHÔNG bắt buộc: bất kỳ chuỗi nào
/// cũng là key hợp lệ, miễn là script của bạn gọi HealthSystem.GetValue("key", giáTrịGốc).
/// Key không phân biệt hoa/thường.
/// </summary>
public static class ModifyKeys
{
    public const string MaxHP = "MaxHP";
    public const string MaxMP = "MaxMP";
    public const string ArmorBoost = "ArmorBoost";
    public const string ArmorRegenBoost = "ArmorRegenBoost";
    public const string DefenseBoost = "DefenseBoost";
    public const string SpeedBoost = "SpeedBoost";
    public const string AttackPowerBoost = "AttackPowerBoost";
    public const string ManaRegenBoost = "ManaRegenBoost";

    // Key "hành động" cũ: được xử lý theo từng tick (HealthSystem) hoặc lúc dùng item (PlayerInventory).
    // Không coi là passive modifier.
    public const string HP = "HP";
    public const string MP = "MP";
    public const string AP = "AP";
    public const string Cash = "Cash";

    /// <summary>Gợi ý cho dropdown trong Inspector (không giới hạn: vẫn gõ tay key khác được).</summary>
    public static readonly string[] Suggested =
    {
        MaxHP, MaxMP, ArmorBoost, ArmorRegenBoost, DefenseBoost, SpeedBoost, AttackPowerBoost, ManaRegenBoost
    };

    public static readonly string[] LegacyActions = { HP, MP, AP, Cash };

    public static bool IsLegacyAction(string id)
    {
        for (int i = 0; i < LegacyActions.Length; i++)
            if (string.Equals(LegacyActions[i], id, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    /// <summary>Modify này là passive modifier (có key và không phải key hành động cũ).</summary>
    public static bool IsPassive(Modify mod) =>
        mod != null && !string.IsNullOrEmpty(mod.modify_ID) && !IsLegacyAction(mod.modify_ID);

    public static bool HasPassive(List<Modify> list)
    {
        if (list == null) return false;
        for (int i = 0; i < list.Count; i++) if (IsPassive(list[i])) return true;
        return false;
    }

    /// <summary>Hash ổn định giữa các máy (string.GetHashCode thì không) — dùng để replicate key qua mạng.</summary>
    public static int Hash(string key)
    {
        unchecked
        {
            uint h = 2166136261;
            for (int i = 0; i < key.Length; i++) { h ^= char.ToLowerInvariant(key[i]); h *= 16777619; }
            return (int)h == 0 ? 1 : (int)h;   // 0 dành cho "ô trống"
        }
    }
}

/// <summary>Tổng cộng dồn của số: flat và percent (0.1 = +10%).</summary>
public struct NumericBonus
{
    public float flat;
    public float pct;

    public NumericBonus(float flat, float pct) { this.flat = flat; this.pct = pct; }

    /// <summary>(gốc + flat) × (1 + pct). Percent cộng dồn với nhau (+10% và +20% = +30%), không nhân chồng.</summary>
    public float Apply(float baseValue) => (baseValue + flat) * (1f + pct);

    public static NumericBonus operator +(NumericBonus a, NumericBonus b) => new NumericBonus(a.flat + b.flat, a.pct + b.pct);
}

/// <summary>Kết quả cộng dồn của mọi Modify cùng một key.</summary>
public struct ModifierEntry
{
    public NumericBonus numeric;
    public bool hasBool;     // có Modify Bool nào cho key này
    public bool boolValue;   // OR của mọi Modify Bool
    public bool hasString;
    public string stringValue; // Modify String cuối cùng thắng
}

/// <summary>Bảng cộng dồn Modify theo key (string, không phân biệt hoa/thường).</summary>
public class ModifierSet
{
    private readonly Dictionary<string, ModifierEntry> entries =
        new Dictionary<string, ModifierEntry>(StringComparer.OrdinalIgnoreCase);

    public void Clear() { entries.Clear(); }

    public bool Has(string key) => !string.IsNullOrEmpty(key) && entries.ContainsKey(key);

    public ModifierEntry Get(string key)
    {
        if (string.IsNullOrEmpty(key)) return default;
        entries.TryGetValue(key, out ModifierEntry e);
        return e;
    }

    public void Add(Modify mod)
    {
        if (!ModifyKeys.IsPassive(mod)) return;

        entries.TryGetValue(mod.modify_ID, out ModifierEntry e);
        switch (mod.modify_Type)
        {
            case ValueType.Int:
            case ValueType.Float:
                float v = mod.NumericValue;
                if (mod.modify_Mode == ModifyMode.Percent) e.numeric.pct += v / 100f;
                else e.numeric.flat += v;
                break;
            case ValueType.Bool:
                e.hasBool = true;
                e.boolValue |= mod.modify_BoolValue;
                break;
            case ValueType.String:
                e.hasString = true;
                e.stringValue = mod.modify_StringValue;
                break;
        }
        entries[mod.modify_ID] = e;
    }

    public void AddRange(List<Modify> list)
    {
        if (list == null) return;
        for (int i = 0; i < list.Count; i++) Add(list[i]);
    }
}
