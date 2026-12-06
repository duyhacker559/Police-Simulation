using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Tra icon theo phím. Thứ tự tìm:
///   1) list `icons` trong asset này (kéo thả tay, ưu tiên cao nhất — dùng để ghi đè / làm bộ icon riêng),
///   2) tự động trong Resources/KeyIcons theo tên file (xem <see cref="FromResources"/>).
/// Không cần tạo asset nếu icon đã nằm đúng thư mục: PromptHUD để trống ô Key Icons thì chỉ dùng Resources.
/// Phím nào không tìm thấy thì PromptEntryUI hiện chữ (Label).
/// </summary>
[CreateAssetMenu(fileName = "KeyIconSet", menuName = "UI/Key Icon Set")]
public class KeyIconSet : ScriptableObject
{
    public const string ResourcesFolder = "KeyIcons";

    [Serializable]
    public struct Entry
    {
        public KeyCode key;
        public Sprite icon;
    }

    [Tooltip("Ghi đè thủ công: phím nào có ở đây thì dùng icon này, không thì tự tìm trong Resources/KeyIcons")]
    public List<Entry> icons = new List<Entry>();

    private Dictionary<KeyCode, Sprite> _map;

    private void OnValidate() { _map = null; }

    /// <summary>Icon của phím (list thủ công trước, rồi Resources/KeyIcons); null nếu không có.</summary>
    public Sprite Get(KeyCode key)
    {
        if (_map == null)
        {
            _map = new Dictionary<KeyCode, Sprite>();
            foreach (Entry e in icons)
                if (e.icon != null) _map[e.key] = e.icon;   // trùng key thì lấy cái sau
        }
        return _map.TryGetValue(key, out Sprite s) ? s : FromResources(key);
    }

    // ───────────────────── Tự động theo tên file trong Resources/KeyIcons ─────────────────────

    private static Dictionary<string, Sprite> _byName;                       // tên đã chuẩn hóa → sprite
    private static readonly Dictionary<KeyCode, Sprite> _cache = new Dictionary<KeyCode, Sprite>();
    private static readonly HashSet<KeyCode> _warned = new HashSet<KeyCode>();

    private static readonly string[] Prefixes = { "", "key", "keyboard", "keys", "button", "btn" };
    private static readonly string[] Suffixes = { "", "key", "icon", "button", "default" };

    /// <summary>
    /// Tìm icon trong Resources/KeyIcons, không phân biệt hoa thường và bỏ qua dấu cách / '-' / '_'.
    /// Chấp nhận các kiểu tên: E, Key_E, keyboard_e, E_Key, E-icon... và tên thay thế cho phím đặc biệt
    /// (Mouse0 ↔ LMB / MouseLeft, LeftShift ↔ Shift, Return ↔ Enter, Alpha1 ↔ 1...).
    /// Ảnh phải để Texture Type = Sprite (2D and UI) thì Unity mới nạp được thành Sprite.
    /// </summary>
    public static Sprite FromResources(KeyCode key)
    {
        if (_cache.TryGetValue(key, out Sprite cached)) return cached;

        if (_byName == null)
        {
            _byName = new Dictionary<string, Sprite>();
            foreach (Sprite sp in Resources.LoadAll<Sprite>(ResourcesFolder))
            {
                string n = Normalize(sp.name);
                if (!_byName.ContainsKey(n)) _byName[n] = sp;
            }
        }

        Sprite found = null;
        foreach (string cand in Candidates(key))
        {
            string c = Normalize(cand);
            foreach (string pre in Prefixes)
            {
                foreach (string suf in Suffixes)
                {
                    if (_byName.TryGetValue(pre + c + suf, out found)) goto done;
                }
            }
        }

        done:
        _cache[key] = found;
        if (found == null && _warned.Add(key))
            Debug.LogWarning($"[KeyIconSet] Không có icon cho phím {key} trong Resources/{ResourcesFolder} " +
                             $"(đặt tên file '{key}' hoặc '{Label(key)}', và để Texture Type = Sprite). Tạm hiện chữ.");
        return found;
    }

    private static string Normalize(string s)
    {
        return s.ToLowerInvariant().Replace(" ", "").Replace("_", "").Replace("-", "");
    }

    private static IEnumerable<string> Candidates(KeyCode key)
    {
        yield return key.ToString();
        yield return Label(key);

        switch (key)
        {
            case KeyCode.Mouse0: yield return "LMB"; yield return "MouseLeft"; yield return "LeftMouse"; yield return "LeftClick"; break;
            case KeyCode.Mouse1: yield return "RMB"; yield return "MouseRight"; yield return "RightMouse"; yield return "RightClick"; break;
            case KeyCode.Mouse2: yield return "MMB"; yield return "MouseMiddle"; yield return "MiddleMouse"; break;
            case KeyCode.LeftShift: yield return "Shift"; yield return "LShift"; break;
            case KeyCode.RightShift: yield return "Shift"; yield return "RShift"; break;
            case KeyCode.LeftControl: yield return "Ctrl"; yield return "Control"; yield return "LCtrl"; break;
            case KeyCode.RightControl: yield return "Ctrl"; yield return "Control"; yield return "RCtrl"; break;
            case KeyCode.LeftAlt: yield return "Alt"; yield return "LAlt"; break;
            case KeyCode.RightAlt: yield return "Alt"; yield return "RAlt"; break;
            case KeyCode.Return: yield return "Enter"; break;
            case KeyCode.KeypadEnter: yield return "Enter"; yield return "NumEnter"; break;
            case KeyCode.Escape: yield return "Esc"; break;
            case KeyCode.Backspace: yield return "Back"; yield return "Backspace"; break;
            case KeyCode.UpArrow: yield return "Up"; yield return "ArrowUp"; break;
            case KeyCode.DownArrow: yield return "Down"; yield return "ArrowDown"; break;
            case KeyCode.LeftArrow: yield return "Left"; yield return "ArrowLeft"; break;
            case KeyCode.RightArrow: yield return "Right"; yield return "ArrowRight"; break;
            case KeyCode.BackQuote: yield return "Tilde"; yield return "Grave"; break;
            case KeyCode.Minus: yield return "Dash"; break;
            case KeyCode.Equals: yield return "Equal"; break;
            case KeyCode.Comma: yield return ","; break;
            case KeyCode.Period: yield return "."; yield return "Dot"; break;
            case KeyCode.Slash: yield return "/"; break;
            case KeyCode.Semicolon: yield return ";"; break;
            case KeyCode.Quote: yield return "'"; break;
            case KeyCode.LeftBracket: yield return "["; break;
            case KeyCode.RightBracket: yield return "]"; break;
            case KeyCode.Backslash: yield return "\\"; break;
        }
    }

    /// <summary>Chữ ngắn gọn dùng khi chưa có icon (Alpha1 → "1", Mouse0 → "LMB"...).</summary>
    public static string Label(KeyCode key)
    {
        switch (key)
        {
            case KeyCode.Mouse0: return "LMB";
            case KeyCode.Mouse1: return "RMB";
            case KeyCode.Mouse2: return "MMB";
            case KeyCode.Return: return "Enter";
            case KeyCode.LeftShift: case KeyCode.RightShift: return "Shift";
            case KeyCode.LeftControl: case KeyCode.RightControl: return "Ctrl";
            case KeyCode.LeftAlt: case KeyCode.RightAlt: return "Alt";
        }
        string n = key.ToString();
        if (n.StartsWith("Alpha")) return n.Substring(5);
        if (n.StartsWith("Keypad")) return n.Substring(6);
        return n;
    }
}
