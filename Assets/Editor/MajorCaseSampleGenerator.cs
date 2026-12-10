using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Tạo vụ Major Case mẫu "Syndicate" (kịch bản đường dây ma túy + rửa tiền): 6 đầu mối, 2 vật thể ngoài thế giới, 1 trùm.
/// Chưa dùng AI chat: đầu mối khai bằng cơ chế sẵn có (Ask / Threaten / JailThreat).
/// Menu: Tools ▸ Major Case ▸ Create Sample (Syndicate).
/// Kết quả: Assets/Resources/Add/MajorCase/MajorCase_Syndicate.asset (chạy lại sẽ ghi đè các node, giữ nguyên asset/GUID).
///
/// Cây (xong node con → node cha mở):
///   informant ─► dealer ─┬─► guard ────┐
///                        └─► cctv ─────┼─► accountant ─┬─► wife ─► safe ──┐
///                                      │               └─► bodyguard ─────┴─► BOSS
/// Tên zone bên dưới phải trùng tên GameObject BoxCollider2D trong NpcSpawner.zones (trong scene).
/// Zone nên nằm NGOÀI TRỜI (đường / vỉa hè có NavMesh), không đặt trong nhà. Không khớp → zone ngẫu nhiên + cảnh báo.
/// NpcData để trống = loại NPC random theo weight của NpcSpawner; tên NPC là tên cố định đặt ở node.
/// </summary>
public static class MajorCaseSampleGenerator
{
    // ── Chỉnh cho khớp scene ────────────────────────────────────────────
    private const string ZoneStreet    = "Zone_Street";     // đầu mối đường phố (hiện sẵn lúc bắt đầu)
    private const string ZoneOutskirts = "Zone_Outskirts";  // dealer
    private const string ZoneWarehouse = "Zone_Warehouse";  // bảo vệ kho + camera
    private const string ZoneDowntown  = "Zone_Downtown";   // kế toán
    private const string ZoneResidence = "Zone_Residence";  // vợ trùm
    private const string ZoneOffice    = "Zone_Office";     // két sắt + vệ sĩ + trùm

    private const string OutFolder = "Assets/Resources/Add/MajorCase";
    private const string OutPath = OutFolder + "/MajorCase_Syndicate.asset";

    private const MajorUnlockMethod Talk = MajorUnlockMethod.Ask | MajorUnlockMethod.Threaten | MajorUnlockMethod.JailThreat;

    [MenuItem("Tools/Major Case/Create Sample (Syndicate)")]
    public static void CreateSample()
    {
        if (!AssetDatabase.IsValidFolder(OutFolder))
        {
            Directory.CreateDirectory(OutFolder);
            AssetDatabase.Refresh();
        }

        var data = AssetDatabase.LoadAssetAtPath<MajorCaseData>(OutPath);
        bool isNew = data == null;
        if (isNew) data = ScriptableObject.CreateInstance<MajorCaseData>();

        data.caseName = "Syndicate: Drug Ring & Money Laundering";
        data.caseColor = new Color(0.70f, 0.45f, 0.95f);
        data.bossMode = MajorBossMode.Known;
        data.announcement = "A drug ring is operating in the city. Find the street informant and follow the trail to the boss.";
        data.startLocations = new List<string> { ZoneStreet };
        data.minLoop = 1;
        data.extraMinionsPerLoop = 1f;
        data.rewardReputation = 80;
        data.nodes = new List<MajorCaseData.Node>
        {
            // ── Tầng 1: lá ───────────────────────────────────────────
            Informant("informant", "Street Informant", ZoneStreet, 0.55f, startKnown: true,
                requires: null,
                evidence: "Informant: dealer on the outskirts",
                reveals: new[] { "dealer" }, revealZones: new[] { ZoneOutskirts },
                locked: "Do I look like a snitch? Move along.",
                reveal: "Fine. The dealer works the outskirts. Ask around there, but you didn't hear it from me."),

            // ── Tầng 2 ───────────────────────────────────────────────
            Informant("dealer", "Dealer", ZoneOutskirts, 0.35f, startKnown: false,
                requires: new[] { "informant" },
                evidence: "Dealer: warehouse location",
                reveals: new[] { "guard" }, revealZones: new[] { ZoneWarehouse },
                locked: "I don't talk to strangers. Who sent you?",
                reveal: "Alright! The goods are staged in a warehouse. Night guard at the gate, he sees everything."),

            // ── Tầng 3 ───────────────────────────────────────────────
            Informant("guard", "Warehouse Guard", ZoneWarehouse, 0.35f, startKnown: false,
                requires: new[] { "dealer" },
                evidence: "Guard: warehouse CCTV testimony",
                reveals: new[] { "accountant" }, revealZones: new[] { ZoneDowntown },
                locked: "Private property. Nothing to see here.",
                reveal: "The cameras caught a man hauling crates every night. The books are done by an accountant downtown."),

            new MajorCaseData.Node
            {
                id = "cctv", title = "Warehouse Camera", kind = MajorNodeKind.WorldObject,
                requires = new List<string> { "dealer" },
                zoneName = ZoneWarehouse,
                objectType = MajorObjectType.Building, anyBuilding = false, buildingSubType = BuildingSubType.Camera,
                evidenceName = "Warehouse CCTV footage", rewardReputation = 5,
                revealZones = new List<string> { ZoneOffice }
            },

            // ── Tầng 4 ───────────────────────────────────────────────
            Informant("accountant", "Accountant", ZoneDowntown, 0.30f, startKnown: false,
                requires: new[] { "guard", "cctv" },
                evidence: "Accountant: the safe and who holds the password",
                reveals: new[] { "wife", "bodyguard" }, revealZones: new[] { ZoneResidence },
                locked: "I just keep numbers. I know nothing about any warehouse.",
                reveal: "The ledgers are in a safe at his office. Only his wife knows the password. His bodyguard knows more than he says."),

            // ── Tầng 5 ───────────────────────────────────────────────
            Informant("wife", "Boss's Wife", ZoneResidence, 0.30f, startKnown: false,
                requires: new[] { "accountant" },
                evidence: "Safe password",
                reveals: null, revealZones: null,
                locked: "My husband's business is none of my concern.",
                reveal: "I'll give you the password. I'm done being kept in the dark."),

            Informant("bodyguard", "Bodyguard", ZoneOffice, 0.25f, startKnown: false,
                requires: new[] { "accountant" },
                evidence: "Bodyguard: time and place of the next deal",
                reveals: null, revealZones: null,
                locked: "Back off. I don't talk to cops.",
                reveal: "The next deal is tonight. The boss will be there in person."),

            // ── Tầng 6 ───────────────────────────────────────────────
            new MajorCaseData.Node
            {
                id = "safe", title = "Office Safe", kind = MajorNodeKind.WorldObject,
                requires = new List<string> { "wife" },
                zoneName = ZoneOffice,
                objectType = MajorObjectType.Building, anyBuilding = false, buildingSubType = BuildingSubType.Storage,
                evidenceName = "Financial ledgers (money laundering proof)", rewardReputation = 10
            },

            // ── Trùm ────────────────────────────────────────────────
            new MajorCaseData.Node
            {
                id = "boss", title = "The Boss", kind = MajorNodeKind.Boss,
                requires = new List<string> { "safe", "bodyguard" },
                startKnown = true,
                zoneName = ZoneOffice,
                npcName = "Mr. Kane",
                evidenceName = "Boss exposed",
                minions = new List<MajorCaseData.MinionEntry> { new MajorCaseData.MinionEntry { amount = 3 } },
                scaleMinionsWithPlayers = true,
                revealAnnouncement = "{name} has been exposed. He is at the next deal with his crew. Move in.",
                arrestReputation = 40
            }
        };

        if (isNew) AssetDatabase.CreateAsset(data, OutPath);
        EditorUtility.SetDirty(data);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        List<string> errors = data.Validate();
        if (errors.Count == 0)
            Debug.Log($"[MajorCase] Đã {(isNew ? "tạo" : "cập nhật")} vụ mẫu hợp lệ: {OutPath}", data);
        else
            foreach (string e in errors) Debug.LogError($"[MajorCase] Vụ mẫu có lỗi: {e}", data);

        Selection.activeObject = data;
        EditorGUIUtility.PingObject(data);
    }

    private static MajorCaseData.Node Informant(string id, string npcName, string zone, float askChance, bool startKnown,
        string[] requires, string evidence, string[] reveals, string[] revealZones, string locked, string reveal)
    {
        return new MajorCaseData.Node
        {
            id = id,
            title = npcName,
            kind = MajorNodeKind.Informant,
            requires = requires != null ? new List<string>(requires) : new List<string>(),
            startKnown = startKnown,
            reveals = reveals != null ? new List<string>(reveals) : new List<string>(),
            revealZones = revealZones != null ? new List<string>(revealZones) : new List<string>(),
            evidenceName = evidence,
            rewardReputation = 5,
            zoneName = zone,
            npcName = npcName,
            methods = Talk,
            askChance = askChance,
            lockedLine = locked,
            revealLine = reveal
        };
    }
}
