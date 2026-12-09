using UnityEngine;
using UnityEngine.UI;

public class Game : MonoBehaviour
{
    public static Game Instance;

    public static GameObject g_enemies;
    public static GameObject g_items;
    public static GameObject g_clues;     // cha của các ClueObject (tự tạo nếu scene chưa có)
    public static GameObject g_players;
    public static GameObject g_projectiles;
    public static GameObject g_shops;
    public static GameObject g_blackSmiths;
    public static GameObject g_npcs;

    public static GameObject[] effects;

    [Header("Folder chứa entity spawn ra — kéo thả vào đây để khỏi phải Find lúc vào game")]
    [Tooltip("Trống = tìm theo tên như trước (chậm hơn). Dùng menu ⋮ của component → Auto Assign Folders để điền sẵn")]
    [SerializeField] private GameObject enemiesFolder;
    [SerializeField] private GameObject itemsFolder;
    [SerializeField] private GameObject cluesFolder;
    [SerializeField] private GameObject playersFolder;
    [SerializeField] private GameObject projectilesFolder;
    [SerializeField] private GameObject shopsFolder;
    [SerializeField] private GameObject blackSmithsFolder;
    [SerializeField] private GameObject npcsFolder;

    public static Item[] items;

    public static EnemyData[] enemies;

    public static NpcData[] npcs;
    public static MajorCaseData[] majorCases;

    /// <summary>Prefab xe (Resources/Add/Vehicle) — mỗi prefab có NetworkObject + Vehicle, tên prefab = ID xe.</summary>
    public static GameObject[] vehicles;

    public static GameObject ItemObjectSample;
    public static GameObject AreaAtkSample;

    public static PlayerClass[] player_Class;

    public static GameObject prefab;

    public static GameObject localPlayer;

    /// <summary>
    /// Tìm object nhóm theo tên, không phân biệt hoa/thường và KỂ CẢ object đang inactive
    /// (GameObject.Find bỏ qua inactive và phân biệt hoa/thường, nên "NPCs" ≠ "Npcs").
    /// </summary>
    private static GameObject FindGroup(params string[] names)
    {
        foreach (Transform t in UnityEngine.Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (!t.gameObject.scene.IsValid()) continue;
            // Bỏ qua object entity (NPC/Player...) tình cờ trùng tên "Npc" — chỉ nhận folder thuần
            if (t.GetComponent<Fusion.NetworkObject>() != null || t.GetComponent<Npc>() != null) continue;
            foreach (string n in names)
                if (string.Equals(t.name, n, System.StringComparison.OrdinalIgnoreCase)) return t.gameObject;
        }
        return null;
    }

    /// <summary>Folder chứa NPC. Tìm lại / tạo lại nếu tham chiếu cũ đã bị huỷ (đổi scene, host migration...).</summary>
    public static Transform NpcGroup
    {
        get
        {
            if (g_npcs == null) g_npcs = FindGroup("Npcs", "NPCs", "Npc", "NPC") ?? new GameObject("Npcs");
            return g_npcs.transform;
        }
    }

    private void Awake()
    {
        if (Instance == null)
        {
            Instance = this;

            // Ưu tiên folder đã gán trong Inspector (không tốn Find). Ô nào trống thì tìm theo tên như trước.
            var unassigned = new System.Collections.Generic.List<string>();

            g_enemies = enemiesFolder;
            if (g_enemies == null) { unassigned.Add("Enemies"); g_enemies = GameObject.Find("Enemies"); }
            if (g_enemies == null) g_enemies = new GameObject("Enemies");   // thiếu thì Enemy.Start() sẽ NRE ở SetParent

            g_items = itemsFolder;
            if (g_items == null) { unassigned.Add("Items"); g_items = GameObject.Find("Items"); }

            g_clues = cluesFolder;
            if (g_clues == null) { unassigned.Add("Clues"); g_clues = GameObject.Find("Clues"); }
            if (g_clues == null) g_clues = new GameObject("Clues");

            g_players = playersFolder;
            if (g_players == null) { unassigned.Add("Players"); g_players = GameObject.Find("Players"); }

            g_projectiles = projectilesFolder;
            if (g_projectiles == null) { unassigned.Add("Projectiles"); g_projectiles = GameObject.Find("Projectiles"); }

            g_shops = shopsFolder;
            if (g_shops == null) { unassigned.Add("Shops"); g_shops = GameObject.Find("Shops"); }

            g_blackSmiths = blackSmithsFolder;
            if (g_blackSmiths == null) { unassigned.Add("BlackSmiths"); g_blackSmiths = GameObject.Find("BlackSmiths"); }

            g_npcs = npcsFolder;
            if (g_npcs == null) { unassigned.Add("Npcs"); g_npcs = FindGroup("Npcs", "NPCs", "Npc", "NPC"); }
            if (g_npcs == null)
            {
                Debug.LogWarning("[Game] Không tìm thấy folder 'Npcs' trong scene — tự tạo mới ở root.");
                g_npcs = new GameObject("Npcs");
            }

            if (unassigned.Count > 0)
                Debug.LogWarning("[Game] Folder chưa gán trong Inspector (đang tìm theo tên, chậm hơn): " + string.Join(", ", unassigned) +
                                 ". Dùng menu ⋮ của component Game → Auto Assign Folders.", this);

            ItemObjectSample = Resources.Load<GameObject>("Add/ItemObject");
            AreaAtkSample = Resources.Load<GameObject>("Add/AreaAttack");

            Game.items = Resources.LoadAll<Item>("Add/Item");
            Game.enemies = Resources.LoadAll<EnemyData>("Add/Enemy");
            Game.npcs = Resources.LoadAll<NpcData>("Add/Npc");
            Game.majorCases = Resources.LoadAll<MajorCaseData>("Add/MajorCase");   // kịch bản vụ án lớn: random 1 vụ khi game bắt đầu
            Game.npcGenders = Resources.LoadAll<NpcGenderProfile>("Add/NpcGender");
            Game.vehicles = LoadVehiclePrefabs();
            Game.player_Class = Resources.LoadAll<PlayerClass>("Add/PlayerClass");

            Game.effects = Resources.LoadAll<GameObject>("Add/Effect");

            foreach (var obj in Game.enemies)
            {
                obj.ID = obj.name;
                obj.path = "Add/EnemyModel/" + obj.EnemyModel.name;
            }

            foreach (var obj in Game.effects)
            {
                Debug.Log(obj.name);
            }
        }
        else
        {
            Destroy(gameObject);
        }
    }

    private void Start()
    {
        
    }

#if UNITY_EDITOR
    /// <summary>Điền sẵn các ô folder còn trống bằng cách tìm theo tên trong scene (chạy một lần trong Editor, không tốn gì lúc chơi).</summary>
    [ContextMenu("Auto Assign Folders")]
    private void AutoAssignFolders()
    {
        UnityEditor.Undo.RecordObject(this, "Auto Assign Folders");

        var filled = new System.Collections.Generic.List<string>();
        var missing = new System.Collections.Generic.List<string>();

        Assign(ref enemiesFolder, "Enemies", filled, missing, "Enemies");
        Assign(ref itemsFolder, "Items", filled, missing, "Items");
        Assign(ref cluesFolder, "Clues", filled, missing, "Clues");
        Assign(ref playersFolder, "Players", filled, missing, "Players");
        Assign(ref projectilesFolder, "Projectiles", filled, missing, "Projectiles");
        Assign(ref shopsFolder, "Shops", filled, missing, "Shops");
        Assign(ref blackSmithsFolder, "BlackSmiths", filled, missing, "BlackSmiths");
        Assign(ref npcsFolder, "Npcs", filled, missing, "Npcs", "NPCs", "Npc", "NPC");

        UnityEditor.EditorUtility.SetDirty(this);
        Debug.Log("[Game] Auto Assign Folders — đã điền: " + (filled.Count > 0 ? string.Join(", ", filled) : "(không có)") +
                  (missing.Count > 0 ? " | không tìm thấy trong scene: " + string.Join(", ", missing) : ""), this);
    }

    private static void Assign(ref GameObject slot, string label, System.Collections.Generic.List<string> filled,
                               System.Collections.Generic.List<string> missing, params string[] names)
    {
        if (slot != null) return;
        slot = FindGroup(names);
        if (slot != null) filled.Add(label); else missing.Add(label);
    }
#endif

    public static PlayerClass GetClassFromName(string name)
    {
        PlayerClass playerClass = null;
        foreach (PlayerClass item in player_Class)
        {
            if (item.name == name)
            {
                playerClass = item;
                break;
            }
        }
        return playerClass;
    }

    public static EnemyData GetEnemyData(string enemyID)
    {
        EnemyData enemyData = null;
        foreach (var obj in Game.enemies)
        {
            if (enemyID == obj.ID)
            {
                enemyData = obj;
                break;
            }
        }

        return enemyData;
    } 

    private static GameObject[] LoadVehiclePrefabs()
    {
        var list = new System.Collections.Generic.List<GameObject>();
        foreach (GameObject go in Resources.LoadAll<GameObject>("Add/Vehicle"))
        {
            if (go.GetComponent<Vehicle>() == null) { Debug.LogWarning($"[Game] Add/Vehicle/{go.name} không có component Vehicle — bỏ qua."); continue; }
            list.Add(go);
        }
        return list.ToArray();
    }

    /// <summary>Lấy prefab xe theo tên prefab trong Resources/Add/Vehicle (không phân biệt hoa thường). Không thấy → null.</summary>
    public static GameObject GetVehiclePrefab(string vehicleID)
    {
        if (vehicles == null || string.IsNullOrEmpty(vehicleID)) return null;
        foreach (GameObject v in vehicles)
            if (string.Equals(v.name, vehicleID, System.StringComparison.OrdinalIgnoreCase)) return v;
        return null;
    }

    public static NpcGenderProfile[] npcGenders = new NpcGenderProfile[0];

    public static NpcGenderProfile GetGenderProfile(NpcGender g)
    {
        if (npcGenders == null) return null;
        foreach (var p in npcGenders) if (p != null && p.gender == g) return p;
        return null;
    }

    public static NpcData GetNpcData(string npcID)
    {
        NpcData npcData = null;
        foreach (var obj in Game.npcs)
        {
            if (npcID == obj.ID)
            {
                npcData = obj;
                break;
            }
        }

        return npcData;
    }

    public static Item GetItemDataFromName(string name)
    {
        Item itemRef = null;
        foreach(Item item in items)
        {
            if (item.itemID == name)
            {
                itemRef = item;
                break;
            }
        }
        return itemRef;
    }

    public static int ToINT(string text)
    {
        int ans = 1;

        if (int.TryParse(text, out int result))
        {
            ans = result;
        }

        return ans;
    }
}
