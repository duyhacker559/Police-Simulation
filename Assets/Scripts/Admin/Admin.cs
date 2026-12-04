using System;
using System.Collections.Generic;
using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>Nguồn dữ liệu để đổ vào Dropdown của một hàng lệnh.</summary>
public enum AdminOptionSource { None, NpcIds, BuildingNames, NpcStates, TeleportZones, Custom, VehicleIds }   // VehicleIds thêm cuối để không lệch giá trị đã lưu trong prefab

/// <summary>
/// Một hàng lệnh trong Admin UI. Hàng (Button / Dropdown / Input) dựng sẵn trong prefab rồi gán qua Inspector
/// (Admin.commands); code không tự tạo UI.
/// </summary>
[Serializable]
public class AdminCommandRow
{
    [Tooltip("Chỉ để dễ nhìn trong Inspector")]
    public string name;
    public AdminCmd command;

    [Tooltip("Bắt buộc")]
    public Button button;
    [Tooltip("Nếu không trống thì ghi đè chữ trên nút")]
    public string buttonLabel;

    [Header("Tuỳ chọn")]
    public TMP_Dropdown dropdown;
    public AdminOptionSource options = AdminOptionSource.None;
    [Tooltip("Dùng khi Options = Custom")]
    public List<string> customOptions = new List<string>();

    public TMP_InputField input;
    [Tooltip("Giá trị mặc định điền vào ô nhập (nếu không trống)")]
    public string defaultAmount;
}

public class Admin : MonoBehaviour
{
    // [0]=SpawnItem, [1]=SetHealth, [2]=SetMana, [3]=SpawnEnemy (mỗi hàng có Button, Dropdown/Amount)
    public List<Transform> buttons = new List<Transform>();

    [Header("Vehicles")]
    [Tooltip("Kéo prefab xe (có NetworkObject + Vehicle) vào đây để chọn trong dropdown SpawnVehicle. " +
             "Để TRỐNG = dùng mặc định: mọi prefab trong Resources/Add/Vehicle. Prefab kéo vào phải có trong Network Prefab Table.")]
    [SerializeField] private List<GameObject> vehiclePrefabs = new List<GameObject>();

    /// <summary>Danh sách xe đang dùng: ưu tiên list kéo thả trong Inspector, trống thì lấy Game.vehicles (Resources/Add/Vehicle).</summary>
    private static List<GameObject> _inspectorVehicles;
    public static List<GameObject> ActiveVehiclePrefabs()
    {
        var l = new List<GameObject>();
        if (_inspectorVehicles != null)
            foreach (GameObject g in _inspectorVehicles)
                if (g != null && g.GetComponent<Vehicle>() != null && !l.Contains(g)) l.Add(g);
        if (l.Count == 0 && Game.vehicles != null) l.AddRange(Game.vehicles);
        return l;
    }

    public static GameObject FindVehiclePrefab(string vehicleID)
    {
        foreach (GameObject g in ActiveVehiclePrefabs())
            if (string.Equals(g.name, vehicleID, StringComparison.OrdinalIgnoreCase)) return g;
        return null;
    }

    [Header("Other admin commands")]
    [Tooltip("Mỗi hàng = 1 lệnh (AdminCmd). Dựng UI trong prefab rồi gán Button / Dropdown / Input vào đây.")]
    [SerializeField] private List<AdminCommandRow> commands = new List<AdminCommandRow>();

    private static readonly string[] NpcStates = { "Idle", "Fleeing", "Aggro", "Surrender", "Down" };
    private static readonly string[] Zones = { "PoliceStation", "Infirmary" };

    private bool loaded = false;
    private bool commandsBound = false;

    void OnEnable()
    {
        _inspectorVehicles = vehiclePrefabs;
        if (!loaded)
        {
            try
            {
                Transform SpawmItem = buttons[0];
                UnityEngine.UI.Button spawnButton = SpawmItem.Find("Button").GetComponent<UnityEngine.UI.Button>();
                TMP_Dropdown selections = SpawmItem.Find("Dropdown").GetComponent<TMP_Dropdown>();
                TMP_InputField amount = SpawmItem.Find("Amount").GetComponent<TMP_InputField>();
                spawnButton.onClick.AddListener(() => GameManager.Instance.SpawnItem(selections.options[selections.value].text, (int.TryParse(amount.text, out int result)) ? result : 1, Game.localPlayer.transform.position, new Quaternion(0, 0, 0, 0)));

                Transform SetHealth = buttons[1];
                UnityEngine.UI.Button setHealthButton = SetHealth.Find("Button").GetComponent<UnityEngine.UI.Button>();
                TMP_InputField setHealthAmount = SetHealth.Find("Amount").GetComponent<TMP_InputField>();
                setHealthButton.onClick.AddListener(() => GameManager.SetHealth(Game.localPlayer.gameObject, (float.TryParse(setHealthAmount.text, out float result)) ? result : 1f));

                Transform SetMana = buttons[2];
                UnityEngine.UI.Button setManaButton = SetMana.Find("Button").GetComponent<UnityEngine.UI.Button>();
                TMP_InputField setManaAmount = SetMana.Find("Amount").GetComponent<TMP_InputField>();
                setManaButton.onClick.AddListener(() => GameManager.SetMana(Game.localPlayer.gameObject, (float.TryParse(setManaAmount.text, out float result)) ? result : 1f));

                Transform SpawmEnemy = buttons[3];
                UnityEngine.UI.Button spawnEnemyButton = SpawmEnemy.Find("Button").GetComponent<UnityEngine.UI.Button>();
                TMP_Dropdown e_selections = SpawmEnemy.Find("Dropdown").GetComponent<TMP_Dropdown>();
                TMP_InputField e_amount = SpawmEnemy.Find("Amount").GetComponent<TMP_InputField>();
                spawnEnemyButton.onClick.AddListener(() => GameManager.Instance.TrySpawnEnemy(Game.GetEnemyData(e_selections.options[e_selections.value].text), Game.localPlayer.transform.position));

                loaded = true;
            }
            catch { }
        }

        if (!commandsBound)
        {
            try { BindCommands(); commandsBound = true; }
            catch (Exception e) { Debug.LogError("[Admin] Command rows failed: " + e); }
        }
        RefreshCommandOptions();

        List<string> itemList = new List<string>();
        foreach (var obj in Game.items) itemList.Add(obj.name);
        TMP_Dropdown itemID = buttons[0].Find("Dropdown").GetComponent<TMP_Dropdown>();
        itemID.ClearOptions();
        itemID.AddOptions(itemList);

        itemList = new List<string>();
        foreach (var obj in Game.enemies) itemList.Add(obj.ID);
        itemID = buttons[3].Find("Dropdown").GetComponent<TMP_Dropdown>();
        itemID.ClearOptions();
        itemID.AddOptions(itemList);
    }

    void Start() { }
    void Update() { }

    // ===================== Command rows =====================

    /// <summary>Một lần: nhãn, giá trị mặc định, listener cho nút.</summary>
    private void BindCommands()
    {
        foreach (AdminCommandRow row in commands)
        {
            if (row == null) continue;
            if (row.button == null)
            {
                Debug.LogWarning($"[Admin] Row '{row.name}' ({row.command}) has no Button assigned.");
                continue;
            }

            if (!string.IsNullOrEmpty(row.buttonLabel))
            {
                TMP_Text tmp = row.button.GetComponentInChildren<TMP_Text>(true);
                if (tmp != null) tmp.text = row.buttonLabel;
                else
                {
                    Text legacy = row.button.GetComponentInChildren<Text>(true);
                    if (legacy != null) legacy.text = row.buttonLabel;
                }
            }

            if (row.input != null && !string.IsNullOrEmpty(row.defaultAmount))
                row.input.text = row.defaultAmount;

            AdminCommandRow r = row;
            row.button.onClick.AddListener(() => RunCommand(r));
        }
    }

    /// <summary>Mỗi lần panel mở: nạp lại danh sách cho các Dropdown (dữ liệu có thể đổi).</summary>
    private void RefreshCommandOptions()
    {
        foreach (AdminCommandRow row in commands)
        {
            if (row == null || row.dropdown == null || row.options == AdminOptionSource.None) continue;

            row.dropdown.ClearOptions();
            row.dropdown.AddOptions(GetOptions(row));
            row.dropdown.value = 0;
            row.dropdown.RefreshShownValue();
        }
    }

    private static void RunCommand(AdminCommandRow row)
    {
        string arg = "";
        if (row.dropdown != null && row.dropdown.options.Count > 0)
            arg = row.dropdown.options[row.dropdown.value].text;

        float value = 0f;
        if (row.input != null &&
            !float.TryParse(row.input.text.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out value))
            value = 1f;

        AdminCommands.Run(row.command, arg, value);
    }

    private static List<string> GetOptions(AdminCommandRow row)
    {
        switch (row.options)
        {
            case AdminOptionSource.NpcIds: return NpcIds();
            case AdminOptionSource.BuildingNames: return BuildingNames();
            case AdminOptionSource.NpcStates: return new List<string>(NpcStates);
            case AdminOptionSource.TeleportZones: return new List<string>(Zones);
            case AdminOptionSource.Custom: return new List<string>(row.customOptions);
            case AdminOptionSource.VehicleIds: return VehicleIds();
            default: return new List<string>();
        }
    }

    private static List<string> NpcIds()
    {
        var l = new List<string>();
        if (Game.npcs != null) foreach (var n in Game.npcs) l.Add(n.ID);
        if (l.Count == 0) l.Add("(no NpcData)");
        return l;
    }

    private static List<string> VehicleIds()
    {
        var l = new List<string>();
        foreach (GameObject v in ActiveVehiclePrefabs()) l.Add(v.name);
        if (l.Count == 0) l.Add("(no vehicle prefab)");
        return l;
    }

    private static List<string> BuildingNames()
    {
        var l = new List<string>();
        var sp = FindObjectOfType<BuildingSpawner>();
        if (sp != null) foreach (var g in sp.buildingPrefabs) if (g != null) l.Add(g.name);
        if (l.Count == 0) l.Add("(no prefab)");
        return l;
    }
}
