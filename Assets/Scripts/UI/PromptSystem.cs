using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>Một gợi ý tương tác: bấm `key` (giữ `holdTime` giây, 0 = bấm 1 lần) để làm `text`.
/// `key = KeyCode.None` = dòng THÔNG TIN (không có phím, ví dụ "Need a Medkit"): chỉ hiện chữ, không nhận input, không bị giới hạn theo phím.</summary>
public struct PromptInfo
{
    public KeyCode key;
    public string text;
    public float holdTime;
}

/// <summary>Đối tượng tham gia hệ thống prompt (item, NPC, xe...). Đăng ký bằng PromptSystem.Register.</summary>
public interface IPromptSource
{
    /// <summary>Điểm tính khoảng cách tới người chơi.</summary>
    Transform PromptPoint { get; }
    /// <summary>Trong bán kính này thì tính là "ở gần".</summary>
    float PromptRange { get; }
    /// <summary>Gợi ý hiện tại cho `player` (gọi mỗi frame trên máy local). false = lúc này không có gì để làm.</summary>
    bool TryGetPrompt(Player player, out PromptInfo info);
    /// <summary>Người chơi giữ đủ phím cho gợi ý này (đã là đối tượng gần nhất của phím đó).</summary>
    void OnPromptTriggered(Player player);
    /// <summary>Nhóm của đối tượng ("npc", "item", "vehicle"...). Vòng sáng chỉ hiện cho đối tượng GẦN NHẤT trong mỗi nhóm.</summary>
    string PromptGroup { get; }
    /// <summary>Bật/tắt trạng thái "đang ở gần" (mọi đối tượng trong tầm có prompt): hiện tên...</summary>
    void OnPromptNear(bool near);
    /// <summary>Bật/tắt vòng sáng dưới chân: chỉ đối tượng gần nhất của nhóm mình được bật.</summary>
    void OnPromptHighlight(bool on);
}

/// <summary>Dòng dữ liệu cho HUD.</summary>
public class PromptEntry
{
    public IPromptSource source;
    public PromptInfo info;
    public float distance;
    /// <summary>Đối tượng gần nhất của phím này → bấm phím là nó chạy. false = xếp hàng chờ (hiện mờ).</summary>
    public bool isActive;
    /// <summary>Số đối tượng KHÁC đang dùng cùng phím và đứng sau entry này (chỉ tính cho entry active).</summary>
    public int queued;
    /// <summary>Tiến độ giữ phím 0..1 (chỉ có ý nghĩa với entry đang active và holdTime &gt; 0).</summary>
    public float fill;
}

/// <summary>
/// Hệ thống prompt dùng chung (chỉ cho người chơi local). Mỗi frame:
/// 1) lấy các đối tượng đang ở gần, 2) gom theo phím, trong cùng phím xếp theo khoảng cách,
/// 3) đối tượng gần nhất của mỗi phím là "active" — bấm / giữ phím thì nó chạy (OnPromptTriggered),
/// 4) HUD đọc <see cref="Entries"/> để hiển thị (kể cả tiến độ giữ phím).
/// Gọi <see cref="Tick"/> mỗi frame từ code của người chơi local (PlayerInventory.Update).
/// </summary>
public static class PromptSystem
{
    private const float ScanInterval = 0.1f;

    private class KeyState
    {
        public IPromptSource source;
        public float power;
        public bool waitRelease;
    }

    private static readonly List<IPromptSource> _all = new List<IPromptSource>();
    private static readonly List<IPromptSource> _inRange = new List<IPromptSource>();
    private static readonly List<PromptEntry> _entries = new List<PromptEntry>();
    private static readonly Dictionary<KeyCode, KeyState> _keys = new Dictionary<KeyCode, KeyState>();
    private static readonly HashSet<IPromptSource> _near = new HashSet<IPromptSource>();
    private static readonly HashSet<IPromptSource> _nearNow = new HashSet<IPromptSource>();
    private static readonly HashSet<IPromptSource> _highlight = new HashSet<IPromptSource>();
    private static readonly HashSet<IPromptSource> _highlightNow = new HashSet<IPromptSource>();
    private static readonly Dictionary<string, PromptEntry> _groupNearest = new Dictionary<string, PromptEntry>();
    private static readonly List<KeyCode> _tmpKeys = new List<KeyCode>();
    private static readonly List<IPromptSource> _toTrigger = new List<IPromptSource>();
    private static float _scanTimer;

    /// <summary>Danh sách cho HUD: nhóm theo phím (nhóm có đối tượng gần nhất đứng trước), trong nhóm gần → xa.</summary>
    public static IReadOnlyList<PromptEntry> Entries => _entries;

    public static void Register(IPromptSource s) { if (s != null && !_all.Contains(s)) _all.Add(s); }
    public static void Unregister(IPromptSource s) { if (s == null) return; _all.Remove(s); _near.Remove(s); _highlight.Remove(s); }

    // Object Unity đã bị huỷ → chết. Lớp C# thường (ví dụ InteractablePrompt, ReloadPrompt) không phải UnityEngine.Object nên coi là còn sống.
    private static bool IsDead(IPromptSource s)
    {
        if (s == null) return true;
        return s is UnityEngine.Object o && o == null;
    }

    /// <summary>Gọi mỗi frame cho người chơi local.</summary>
    public static void Tick(Player player)
    {
        if (player == null || player.fallen) { Clear(); return; }

        _scanTimer -= Time.deltaTime;
        if (_scanTimer <= 0f) { _scanTimer = ScanInterval; Scan(player); }

        BuildEntries(player);
        UpdateNear();
        HandleInput(player);
    }

    /// <summary>Tắt mọi thứ (người chơi ngã / thoát).</summary>
    public static void Clear()
    {
        _inRange.Clear();
        _entries.Clear();
        _keys.Clear();
        foreach (IPromptSource s in _near) if (!IsDead(s)) s.OnPromptNear(false);
        _near.Clear();
        foreach (IPromptSource s in _highlight) if (!IsDead(s)) s.OnPromptHighlight(false);
        _highlight.Clear();
    }

    // Lọc theo bán kính (mỗi 0.1s). Dùng bình phương khoảng cách cho rẻ.
    private static void Scan(Player player)
    {
        _inRange.Clear();
        Vector2 me = player.transform.position;

        for (int i = _all.Count - 1; i >= 0; i--)
        {
            IPromptSource s = _all[i];
            if (IsDead(s)) { _all.RemoveAt(i); continue; }

            Transform p = s.PromptPoint;
            if (p == null) continue;
            float r = s.PromptRange;
            if (((Vector2)p.position - me).sqrMagnitude <= r * r) _inRange.Add(s);
        }
    }

    private static void BuildEntries(Player player)
    {
        _entries.Clear();
        Vector2 me = player.transform.position;

        foreach (IPromptSource s in _inRange)
        {
            if (IsDead(s) || s.PromptPoint == null) continue;
            if (!s.TryGetPrompt(player, out PromptInfo info)) continue;

            _entries.Add(new PromptEntry
            {
                source = s,
                info = info,
                distance = Vector2.Distance(me, s.PromptPoint.position)
            });
        }

        // Nhóm theo phím: nhóm nào có đối tượng gần nhất thì đứng trước; trong nhóm xếp gần → xa
        var groupNearest = new Dictionary<KeyCode, float>();
        foreach (PromptEntry e in _entries)
            if (!groupNearest.TryGetValue(e.info.key, out float d) || e.distance < d) groupNearest[e.info.key] = e.distance;

        _entries.Sort((a, b) =>
        {
            if (a.info.key != b.info.key)
            {
                int c = groupNearest[a.info.key].CompareTo(groupNearest[b.info.key]);
                return c != 0 ? c : ((int)a.info.key).CompareTo((int)b.info.key);   // hòa thì theo mã phím cho ổn định
            }
            return a.distance.CompareTo(b.distance);
        });

        // Phần tử đầu tiên của mỗi phím là active
        KeyCode last = KeyCode.None;
        bool first = true;
        PromptEntry head = null;
        foreach (PromptEntry e in _entries)
        {
            if (e.info.key == KeyCode.None) { e.isActive = true; continue; }   // dòng thông tin: không tranh phím với ai
            if (first || e.info.key != last) { e.isActive = true; last = e.info.key; first = false; head = e; }
            else if (head != null) head.queued++;
        }
    }

    // Đối tượng có prompt và đang ở gần → hiện vòng sáng / tên. Rời đi → tắt.
    private static void UpdateNear()
    {
        _nearNow.Clear();
        foreach (PromptEntry e in _entries) _nearNow.Add(e.source);

        foreach (IPromptSource s in _nearNow)
            if (_near.Add(s)) s.OnPromptNear(true);

        _tmpNearOff.Clear();
        foreach (IPromptSource s in _near)
            if (!_nearNow.Contains(s)) _tmpNearOff.Add(s);
        foreach (IPromptSource s in _tmpNearOff)
        {
            _near.Remove(s);
            if (!IsDead(s)) s.OnPromptNear(false);
        }

        // Vòng sáng: chỉ đối tượng GẦN NHẤT của mỗi nhóm (npc / item / vehicle...)
        _groupNearest.Clear();
        foreach (PromptEntry e in _entries)
        {
            string g = e.source.PromptGroup ?? "";
            if (!_groupNearest.TryGetValue(g, out PromptEntry best) || e.distance < best.distance) _groupNearest[g] = e;
        }

        _highlightNow.Clear();
        foreach (PromptEntry e in _groupNearest.Values) _highlightNow.Add(e.source);

        foreach (IPromptSource s in _highlightNow)
            if (_highlight.Add(s)) s.OnPromptHighlight(true);

        _tmpNearOff.Clear();
        foreach (IPromptSource s in _highlight)
            if (!_highlightNow.Contains(s)) _tmpNearOff.Add(s);
        foreach (IPromptSource s in _tmpNearOff)
        {
            _highlight.Remove(s);
            if (!IsDead(s)) s.OnPromptHighlight(false);
        }
    }
    private static readonly List<IPromptSource> _tmpNearOff = new List<IPromptSource>();

    private static void HandleInput(Player player)
    {
        bool blocked = PlayerUI.isChatting || InteractionHUD.InterrogationOpen;

        // Phím không còn entry nào thì bỏ trạng thái
        _tmpKeys.Clear();
        foreach (KeyCode k in _keys.Keys)
        {
            bool still = false;
            foreach (PromptEntry e in _entries) if (e.isActive && e.info.key == k) { still = true; break; }
            if (!still) _tmpKeys.Add(k);
        }
        foreach (KeyCode k in _tmpKeys) _keys.Remove(k);

        _toTrigger.Clear();
        foreach (PromptEntry e in _entries)
        {
            if (!e.isActive || e.info.key == KeyCode.None) continue;

            KeyCode key = e.info.key;
            if (!_keys.TryGetValue(key, out KeyState st)) { st = new KeyState(); _keys[key] = st; }

            // Đổi đối tượng gần nhất → làm lại từ đầu (không "thừa hưởng" tiến độ của cái trước)
            if (st.source != e.source) { st.source = e.source; st.power = 0f; }

            float hold = e.info.holdTime;
            if (!Input.GetKey(key)) st.waitRelease = false;

            if (!blocked && !st.waitRelease && (hold <= 0f ? Input.GetKeyDown(key) : Input.GetKey(key)))
            {
                st.power += Time.deltaTime;
                if (hold <= 0f || st.power >= hold)
                {
                    st.power = 0f;
                    st.waitRelease = true;   // chặn lặp khi vẫn đang giữ phím
                    _toTrigger.Add(e.source);
                }
            }
            else
            {
                st.power = 0f;
            }

            e.fill = hold > 0f ? Mathf.Clamp01(st.power / hold) : 0f;
        }

        // Chạy sau vòng lặp: hành động có thể làm đối tượng biến mất / đổi danh sách
        foreach (IPromptSource src in _toTrigger)
            if (!IsDead(src)) src.OnPromptTriggered(player);
    }
}
