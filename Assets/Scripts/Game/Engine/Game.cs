using NUnit.Framework;
using System.Runtime.InteropServices.ComTypes;
using Unity.VisualScripting;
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

    public static Item[] items;

    public static EnemyData[] enemies;

    public static NpcData[] npcs;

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

            g_enemies = GameObject.Find("Enemies");
            if (g_enemies == null) g_enemies = new GameObject("Enemies");   // thiếu thì Enemy.Start() sẽ NRE ở SetParent
            g_items = GameObject.Find("Items");
            g_clues = GameObject.Find("Clues");
            if (g_clues == null) g_clues = new GameObject("Clues");
            g_players = GameObject.Find("Players");
            g_projectiles = GameObject.Find("Projectiles");
            g_shops = GameObject.Find("Shops");
            g_blackSmiths = GameObject.Find("BlackSmiths");
            g_npcs = FindGroup("Npcs", "NPCs", "Npc", "NPC");
            if (g_npcs == null)
            {
                Debug.LogWarning("[Game] Không tìm thấy folder 'Npcs' trong scene — tự tạo mới ở root.");
                g_npcs = new GameObject("Npcs");
            }

            ItemObjectSample = Resources.Load<GameObject>("Add/ItemObject");
            AreaAtkSample = Resources.Load<GameObject>("Add/AreaAttack");

            Game.items = Resources.LoadAll<Item>("Add/Item");
            Game.enemies = Resources.LoadAll<EnemyData>("Add/Enemy");
            Game.npcs = Resources.LoadAll<NpcData>("Add/Npc");
            Game.player_Class = Resources.LoadAll<PlayerClass>("Add/PlayerClass");

            Game.effects = Resources.LoadAll<GameObject>("Add/Effect");

            foreach (var obj in Game.enemies)
            {
                obj.ID = obj.name;
                obj.path = "Add/EnemyModel/" + obj.EnemyModel.name;
            }

            foreach (var obj in Game.npcs)
            {
                obj.ID = obj.name;
                if (obj.NpcModel != null) obj.path = "Add/NpcModel/" + obj.NpcModel.name;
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

    public static NpcData GetNpcData(string npcID)
    {
        if (npcs == null) return null;
        foreach (var obj in npcs)
            if (npcID == obj.ID) return obj;
        return null;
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
