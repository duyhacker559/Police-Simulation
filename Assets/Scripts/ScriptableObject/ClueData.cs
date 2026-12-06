using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;

/// <summary>
/// Một đầu mối (clue) về tội phạm. Có hai cách lấy:
///  1) Tìm vật thể đầu mối ngoài thế giới (spawn ở các clue node gần zone của NPC) rồi nhặt.
///  2) Chat với NPC: khi chưa có AI, câu chat được lọc theo worldKeys / tên đầu mối.
/// Đặt asset trong Resources/Add/Clue (ID = tên asset).
/// </summary>
[CreateAssetMenu(fileName = "ClueData", menuName = "Items/ClueData")]
public class ClueData : ScriptableObject
{
    public string ID => name;

    [Header("Info")]
    public string clueName = "Clue";
    [Tooltip("ITEM của đầu mối: spawn ngoài thế giới như mọi item (ItemObject), nhặt vào inventory, có thể bán (Item.canSell/value). " +
             "Nên đặt Item Type = Evidence, Have Life Time = false. Trống = dùng kiểu cũ (ClueObject + model bên dưới)")]
    public Item item;
    [Tooltip("(Kiểu cũ) Model hiển thị ngoài thế giới của ClueObject. Chỉ dùng khi Item trống")]
    public GameObject model;
    [Tooltip("Điểm đầu mối cộng cho NPC khi lấy được đầu mối này")]
    public int points = 25;

    [Header("Chat offline (chưa có AI)")]
    [Tooltip("Từ / cụm từ khoá liên quan. Câu chat chứa một trong số này (hoặc đúng tên đầu mối) sẽ khớp. " +
             "Không phân biệt hoa thường, bỏ dấu.")]
    public string[] worldKeys = { };
    [Tooltip("Các câu NPC trả lời. Dùng {name} ở chỗ cần điền tên NPC. Ví dụ: \"That was me, {name}, near the docks.\"")]
    [TextArea(1, 3)]
    public string[] answers = { "I saw something... my name is {name}, I shouldn't say more." };

    public string GetAnswer(string npcName)
    {
        string line = (answers != null && answers.Length > 0) ? answers[Random.Range(0, answers.Length)] : "...";
        return line.Replace("{name}", npcName);
    }

    /// <summary>`foldedMessage` đã qua Fold(). Khớp theo nguyên từ (word boundary), không khớp một phần.</summary>
    public bool Matches(string foldedMessage)
    {
        if (string.IsNullOrEmpty(foldedMessage)) return false;
        string padded = " " + foldedMessage + " ";

        if (ContainsKey(padded, clueName)) return true;
        if (worldKeys != null)
            foreach (string k in worldKeys)
                if (ContainsKey(padded, k)) return true;
        return false;
    }

    /// <summary>`foldedMessage` (đã Fold) có chứa nguyên từ/cụm từ nào trong `keys` không (dùng cho preset chat của NPC).</summary>
    public static bool MatchesAny(string foldedMessage, string[] keys)
    {
        if (string.IsNullOrEmpty(foldedMessage) || keys == null) return false;
        string padded = " " + foldedMessage + " ";
        foreach (string k in keys) if (ContainsKey(padded, k)) return true;
        return false;
    }

    private static bool ContainsKey(string paddedMessage, string key)
    {
        string f = Fold(key);
        return !string.IsNullOrEmpty(f) && paddedMessage.Contains(" " + f + " ");
    }

    /// <summary>Chữ thường, bỏ dấu, chỉ giữ chữ + số, gộp khoảng trắng.</summary>
    public static string Fold(string s)
    {
        if (string.IsNullOrEmpty(s)) return "";

        string d = s.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(d.Length);
        bool lastSpace = true;

        foreach (char c in d)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;

            char ch = c;
            if (ch == '\u0111' || ch == '\u0110') ch = 'd';     // đ / Đ

            if (char.IsLetterOrDigit(ch)) { sb.Append(char.ToLowerInvariant(ch)); lastSpace = false; }
            else if (!lastSpace) { sb.Append(' '); lastSpace = true; }
        }
        return sb.ToString().Trim();
    }

    /// <summary>Số từ của một câu đã Fold().</summary>
    public static int WordCount(string folded)
    {
        if (string.IsNullOrEmpty(folded)) return 0;
        return folded.Split(' ').Length;
    }

    // ── Tra cứu theo ID (client cần để dựng model) ──────────────────────────
    private static Dictionary<string, ClueData> _cache;

    public static ClueData Find(string id)
    {
        if (string.IsNullOrEmpty(id)) return null;
        if (_cache == null)
        {
            _cache = new Dictionary<string, ClueData>();
            foreach (ClueData c in Resources.LoadAll<ClueData>("Add/Clue"))
                _cache[c.name] = c;
            foreach (ClueData c in Resources.LoadAll<ClueData>("Add/ClueData"))
                _cache[c.name] = c;
        }
        _cache.TryGetValue(id, out ClueData found);
        return found;
    }
}
