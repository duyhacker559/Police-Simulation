using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Danh sách gán tội phạm cho một mốc giờ (Gen.criminalPackage): mỗi dòng là một CriminalPackage (hồ sơ + đầu mối)
/// và số NPC vô tội bị gán theo hồ sơ đó. Tạo: Create ▸ Items ▸ CriminalPackageList.
/// </summary>
[CreateAssetMenu(menuName = "Items/CriminalPackageList", fileName = "CriminalPackageList")]
public class CriminalPackageList : ScriptableObject
{
    [Serializable]
    public class Entry
    {
        public CriminalPackage package;
        [Min(1)] public int amount = 1;
    }

    public List<Entry> entries = new List<Entry>();
}
