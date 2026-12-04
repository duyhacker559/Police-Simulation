using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

[System.Serializable]
public class Modify
{
    public bool _show = false;
    public string modify_ID;
    public ValueType modify_Type = ValueType.Int;
    public string modify_Des;
    // Value

    public int modify_IntValue;
    public float modify_FloatValue;
    public bool modify_BoolValue;
    public string modify_StringValue;

    // Chỉ dùng cho Modify dạng stat (MaxHP, MaxMP, SpeedBoost...): cộng thẳng hay cộng theo %.
    public ModifyMode modify_Mode = ModifyMode.Flat;

    /// <summary>Giá trị số theo modify_Type (Int/Float). Bool/String trả về 0.</summary>
    public float NumericValue
    {
        get
        {
            switch (modify_Type)
            {
                case ValueType.Int: return modify_IntValue;
                case ValueType.Float: return modify_FloatValue;
                default: return 0f;
            }
        }
    }

    public Modify Clone()
    {
        return new Modify
        {
            modify_ID = modify_ID,
            modify_Type = modify_Type,
            modify_Des = modify_Des,
            modify_IntValue = modify_IntValue,
            modify_FloatValue = modify_FloatValue,
            modify_BoolValue = modify_BoolValue,
            modify_StringValue = modify_StringValue,
            modify_Mode = modify_Mode
        };
    }
}
