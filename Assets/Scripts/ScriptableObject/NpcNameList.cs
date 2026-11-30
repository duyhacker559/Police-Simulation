using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Danh sách tên duy nhất dùng cho mọi NPC. Tên NPC gồm 2 chữ: "Họ" + "Tên" (ví dụ: "Lee Brown"),
/// được ghép ngẫu nhiên và đảm bảo không trùng với NPC đang có trên map.
/// Tạo asset: Create → Items → NpcNameList rồi gán vào NpcSpawner.nameList.
/// </summary>
[CreateAssetMenu(fileName = "NpcNameList", menuName = "Items/NpcNameList")]
public class NpcNameList : ScriptableObject
{
    public List<string> firstNames = new List<string> { "Lee", "Anna", "Marco", "Sofia", "Daniel", "Mai" };
    public List<string> lastNames = new List<string> { "Brown", "Nguyen", "Rossi", "Kim", "Garcia", "Tran" };

    /// <summary>Số tên tối đa có thể tạo ra (số tổ hợp Họ × Tên).</summary>
    public int Capacity => firstNames.Count * lastNames.Count;

    /// <summary>
    /// Ghép một tên 2 chữ chưa nằm trong `used`. Hết tổ hợp thì trả về tên ngẫu nhiên (có thể trùng)
    /// và log cảnh báo. Giới hạn 31 ký tự (NetworkString&lt;_32&gt;).
    /// </summary>
    public string GenerateUnique(HashSet<string> used)
    {
        if (firstNames.Count == 0 || lastNames.Count == 0) return "";

        for (int i = 0; i < 40; i++)
        {
            string n = Compose(firstNames[Random.Range(0, firstNames.Count)], lastNames[Random.Range(0, lastNames.Count)]);
            if (used == null || !used.Contains(n)) return n;
        }

        // Thử lần lượt toàn bộ tổ hợp (trường hợp danh sách nhỏ, gần hết tên)
        int startF = Random.Range(0, firstNames.Count), startL = Random.Range(0, lastNames.Count);
        for (int a = 0; a < firstNames.Count; a++)
            for (int b = 0; b < lastNames.Count; b++)
            {
                string n = Compose(firstNames[(startF + a) % firstNames.Count], lastNames[(startL + b) % lastNames.Count]);
                if (used == null || !used.Contains(n)) return n;
            }

        Debug.LogWarning("[NpcNameList] Hết tên duy nhất — hãy thêm tên vào danh sách.");
        return Compose(firstNames[Random.Range(0, firstNames.Count)], lastNames[Random.Range(0, lastNames.Count)]);
    }

    private static string Compose(string first, string last)
    {
        string n = (first.Trim() + " " + last.Trim());
        return n.Length > 31 ? n.Substring(0, 31) : n;
    }
}
