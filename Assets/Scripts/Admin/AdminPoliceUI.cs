using System;
using System.Collections.Generic;
using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Dựng thêm panel lệnh test Police Simulation vào Admin UI lúc chạy (không cần sửa prefab).
/// Nhân bản chính Button / Dropdown / Amount của các hàng admin có sẵn để giữ nguyên giao diện.
/// Mỗi lệnh = một hàng: [Dropdown nếu cần] [ô nhập số nếu cần] [Button].
/// </summary>
public static class AdminPoliceUI
{
    private static readonly List<Action> _refreshers = new List<Action>();
    private static Transform _content;
    private static GameObject _btnT, _inputT, _dropT;

    public static void Build(Admin admin, List<Transform> templates)
    {
        // Template lấy từ hàng sẵn có: [0]=SpawnItem(Button,Dropdown,Amount), [1]=SetHealth(Button,Amount)
        _btnT = templates[1].Find("Button").gameObject;
        _inputT = templates[1].Find("Amount").gameObject;
        _dropT = templates[0].Find("Dropdown").gameObject;

        RectTransform host = admin.transform as RectTransform;
        if (host == null)
        {
            Canvas c = admin.GetComponentInParent<Canvas>();
            host = c != null ? c.transform as RectTransform : null;
        }
        if (host == null) { Debug.LogError("[AdminPoliceUI] No RectTransform host"); return; }

        BuildPanel(host);
        BuildRows();
    }

    public static void Refresh()
    {
        foreach (var r in _refreshers) r?.Invoke();
    }

    // ── Panel cuộn ─────────────────────────────────────────────────────────
    private static void BuildPanel(RectTransform host)
    {
        var panel = new GameObject("PoliceCommands", typeof(RectTransform), typeof(Image), typeof(ScrollRect));
        var prt = (RectTransform)panel.transform;
        prt.SetParent(host, false);
        prt.anchorMin = new Vector2(1f, 0f);
        prt.anchorMax = new Vector2(1f, 1f);
        prt.pivot = new Vector2(1f, 0.5f);
        prt.offsetMin = new Vector2(-600f, 10f);
        prt.offsetMax = new Vector2(-10f, -10f);
        panel.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.8f);

        var viewport = new GameObject("Viewport", typeof(RectTransform), typeof(RectMask2D));
        var vrt = (RectTransform)viewport.transform;
        vrt.SetParent(prt, false);
        vrt.anchorMin = Vector2.zero;
        vrt.anchorMax = Vector2.one;
        vrt.offsetMin = new Vector2(8f, 8f);
        vrt.offsetMax = new Vector2(-8f, -8f);

        var content = new GameObject("Content", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
        var crt = (RectTransform)content.transform;
        crt.SetParent(vrt, false);
        crt.anchorMin = new Vector2(0f, 1f);
        crt.anchorMax = new Vector2(1f, 1f);
        crt.pivot = new Vector2(0.5f, 1f);
        crt.anchoredPosition = Vector2.zero;
        crt.sizeDelta = Vector2.zero;

        var v = content.GetComponent<VerticalLayoutGroup>();
        v.spacing = 6f;
        v.padding = new RectOffset(4, 4, 4, 4);
        v.childControlWidth = true;
        v.childControlHeight = true;
        v.childForceExpandWidth = true;
        v.childForceExpandHeight = false;
        content.GetComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        var sr = panel.GetComponent<ScrollRect>();
        sr.viewport = vrt;
        sr.content = crt;
        sr.horizontal = false;
        sr.vertical = true;
        sr.movementType = ScrollRect.MovementType.Clamped;
        sr.scrollSensitivity = 30f;

        _content = crt;
    }

    // ── Các hàng lệnh ──────────────────────────────────────────────────────
    private static void BuildRows()
    {
        Header("POLICE SIM — TEST COMMANDS");

        Header("Reputation / Cash");
        Row("Add Reputation", null, "10", (_, v) => AdminCommands.Run(AdminCmd.AddReputation, "", v));
        Row("Set Reputation", null, "100", (_, v) => AdminCommands.Run(AdminCmd.SetReputation, "", v));
        Row("Pay Daily Income Now", null, null, (_, v) => AdminCommands.Run(AdminCmd.PayDailyIncome));
        Row("Add Cash (me)", null, "500", (_, v) => AdminCommands.AddCash(v));

        Header("NPC");
        Row("Spawn NPC", NpcIds, "1", (a, v) => AdminCommands.Run(AdminCmd.SpawnNpc, a, v));
        Row("Spawn Criminal NPC", NpcIds, "1", (a, v) => AdminCommands.Run(AdminCmd.SpawnCriminalNpc, a, v));
        Row("Set Nearest NPC State", () => new List<string> { "Idle", "Fleeing", "Aggro", "Surrender", "Down" }, null,
            (a, v) => AdminCommands.Run(AdminCmd.NpcSetState, a));
        Row("Criminal? (1/0) nearest NPC", null, "1", (_, v) => AdminCommands.Run(AdminCmd.NpcSetCriminal, "", v));
        Row("Add Guilt (nearest NPC)", null, "50", (_, v) => AdminCommands.Run(AdminCmd.NpcAddGuilt, "", v));
        Row("Set Bravery 0-1 (nearest NPC)", null, "0.5", (_, v) => AdminCommands.Run(AdminCmd.NpcSetBravery, "", v));
        Row("Morale Damage (nearest NPC)", null, "0.3", (_, v) => AdminCommands.Run(AdminCmd.NpcMoraleDamage, "", v));
        Row("Remove All NPCs", null, null, (_, v) => AdminCommands.Run(AdminCmd.ClearNpcs));

        Header("Enemy");
        Row("Surrender Nearest Enemy", null, null, (_, v) => AdminCommands.Run(AdminCmd.EnemySurrender));
        Row("Morale Damage (nearest Enemy)", null, "0.3", (_, v) => AdminCommands.Run(AdminCmd.EnemyMoraleDamage, "", v));

        Header("Building");
        Row("Spawn Building", BuildingNames, null, (a, v) => AdminCommands.Run(AdminCmd.SpawnBuilding, a));
        Row("Damage Nearest Building", null, "100", (_, v) => AdminCommands.Run(AdminCmd.DamageBuilding, "", v));
        Row("Upgrade Nearest Building (free)", null, null, (_, v) => AdminCommands.Run(AdminCmd.UpgradeBuilding));
        Row("Destroy ALL Buildings (Game Over)", null, null, (_, v) => AdminCommands.Run(AdminCmd.DestroyAllBuildings));

        Header("Teleport");
        Row("Teleport To Zone", () => new List<string> { "PoliceStation", "Infirmary" }, null,
            (a, v) => AdminCommands.Run(AdminCmd.TeleportZone, a));
    }

    private static List<string> NpcIds()
    {
        var l = new List<string>();
        if (Game.npcs != null) foreach (var n in Game.npcs) l.Add(n.ID);
        if (l.Count == 0) l.Add("(no NpcData)");
        return l;
    }

    private static List<string> BuildingNames()
    {
        var l = new List<string>();
        var sp = UnityEngine.Object.FindObjectOfType<BuildingSpawner>();
        if (sp != null) foreach (var g in sp.buildingPrefabs) if (g != null) l.Add(g.name);
        if (l.Count == 0) l.Add("(no prefab)");
        return l;
    }

    // ── Dựng UI ────────────────────────────────────────────────────────────
    private static void Header(string text)
    {
        var go = new GameObject("Header", typeof(RectTransform), typeof(TextMeshProUGUI), typeof(LayoutElement));
        go.transform.SetParent(_content, false);
        var t = go.GetComponent<TextMeshProUGUI>();
        t.text = text;
        t.fontSize = 20;
        t.fontStyle = FontStyles.Bold;
        t.color = new Color(1f, 0.85f, 0.3f);
        go.GetComponent<LayoutElement>().preferredHeight = 30f;
    }

    private static void Row(string label, Func<List<string>> options, string defaultAmount, Action<string, float> onClick)
    {
        var row = new GameObject("Row", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
        row.transform.SetParent(_content, false);
        var h = row.GetComponent<HorizontalLayoutGroup>();
        h.spacing = 6f;
        h.childControlWidth = true;
        h.childControlHeight = true;
        h.childForceExpandWidth = false;
        h.childForceExpandHeight = true;
        row.GetComponent<LayoutElement>().preferredHeight = 38f;

        TMP_Dropdown dd = null;
        TMP_InputField input = null;

        if (options != null)
        {
            GameObject d = Clone(_dropT, row.transform, 170f);
            dd = d.GetComponent<TMP_Dropdown>();
            dd.onValueChanged.RemoveAllListeners();
            Action refresh = () =>
            {
                dd.ClearOptions();
                dd.AddOptions(options());
                dd.value = 0;
                dd.RefreshShownValue();
            };
            _refreshers.Add(refresh);
            refresh();
        }

        if (defaultAmount != null)
        {
            GameObject i = Clone(_inputT, row.transform, 90f);
            input = i.GetComponent<TMP_InputField>();
            input.text = defaultAmount;
        }

        GameObject b = Clone(_btnT, row.transform, 0f);
        var le = b.GetComponent<LayoutElement>();
        le.flexibleWidth = 1f;           // nút chiếm phần còn lại của hàng
        le.minWidth = 140f;
        SetLabel(b, label);

        Button btn = b.GetComponent<Button>();
        btn.onClick.RemoveAllListeners();
        btn.onClick.AddListener(() =>
        {
            string arg = "";
            if (dd != null && dd.options.Count > 0) arg = dd.options[dd.value].text;

            float val = 1f;
            if (input != null &&
                !float.TryParse(input.text.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out val))
                val = 1f;

            onClick(arg, val);
        });
    }

    private static GameObject Clone(GameObject template, Transform parent, float width)
    {
        GameObject c = UnityEngine.Object.Instantiate(template, parent, false);
        c.SetActive(true);
        var le = c.GetComponent<LayoutElement>();
        if (le == null) le = c.AddComponent<LayoutElement>();
        if (width > 0f) { le.preferredWidth = width; le.minWidth = width; le.flexibleWidth = 0f; }
        return c;
    }

    private static void SetLabel(GameObject btn, string text)
    {
        var tmp = btn.GetComponentInChildren<TMP_Text>(true);
        if (tmp != null)
        {
            tmp.text = text;
            tmp.enableAutoSizing = true;
            tmp.fontSizeMin = 9f;
            tmp.fontSizeMax = 18f;
            return;
        }
        var t = btn.GetComponentInChildren<Text>(true);
        if (t != null) t.text = text;
    }
}
