#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

/// <summary>
/// Editor riêng cho Minor Case (DailyTask.Task.minorCase), được DailyTaskEditor gọi khi task có type = MinorCase.
/// Hiện: chọn SubType → khung mô tả → field chung (tên, thông báo, giờ, thưởng/phạt) → field RIÊNG của subType → cảnh báo thiếu dữ liệu.
/// Thêm subType mới: thêm case vào DrawSubTypeFields / Describe / ColorOf / Validate (và MinorCaseSubType, DayNightCycle2D.RunMinorCase, MinorCaseSystem).
/// </summary>
public static class MinorCaseEditor
{
    private static readonly Color PursuitColor    = new Color(0.95f, 0.55f, 0.35f);
    private static readonly Color ContrabandColor = new Color(0.55f, 0.85f, 0.55f);
    private static readonly Color BrawlColor      = new Color(0.90f, 0.40f, 0.60f);
    private static readonly Color VandalismColor  = new Color(0.55f, 0.65f, 0.95f);
    private static readonly Color AtmColor        = new Color(0.95f, 0.85f, 0.30f);
    private static readonly Color InvestigationColor = new Color(0.55f, 0.80f, 0.95f);

    public static Color ColorOf(MinorCaseSubType t)
    {
        switch (t)
        {
            case MinorCaseSubType.Pursuit:    return PursuitColor;
            case MinorCaseSubType.Contraband: return ContrabandColor;
            case MinorCaseSubType.Vandalism:  return VandalismColor;
            case MinorCaseSubType.AtmRobbery: return AtmColor;
            case MinorCaseSubType.Investigation: return InvestigationColor;
            default:                          return BrawlColor;
        }
    }

    /// <summary>Subtype hiện tại của một property minorCase (dùng cho tiêu đề thẻ task).</summary>
    public static MinorCaseSubType SubTypeOf(SerializedProperty minorCase)
    {
        return (MinorCaseSubType)minorCase.FindPropertyRelative("subType").enumValueIndex;
    }

    private static string Describe(MinorCaseSubType t)
    {
        switch (t)
        {
            case MinorCaseSubType.Pursuit:
                return "Truy bắt: spawn một hoặc nhiều NPC tội phạm bỏ chạy. Xong khi TẤT CẢ đã được bắt và nộp ở đồn cảnh sát. Hết giờ: số còn lại trốn thoát.";
            case MinorCaseSubType.Contraband:
                return "Tịch thu hàng cấm: bốc ngẫu nhiên theo weight từ Contraband Group và rải trong ItemZone của khu / zone group. Xong khi đội nhặt (tịch thu) đủ số lượng. Hết giờ: hàng bị tẩu tán.";
            case MinorCaseSubType.Obtain:
                return "Xin item: KHÔNG dùng trong DailyTask. Vụ này do NPC tự tạo khi người chơi hỏi \"Need any help?\" (cấu hình ở NpcData ▸ Side Quest).";
            case MinorCaseSubType.Vandalism:
                return "Phá hoại: spawn kẻ phá hoại cạnh một Building (lọc theo loại: Camera / Vendor / Storage...). Chúng đập building → mỗi sát thương làm mất uy tín (xem ReputationConfig). Xong khi TẤT CẢ bị khống chế. Inspect building (phím X) để lấy item trong Building Items. Hết giờ: chúng bỏ đi.";
            case MinorCaseSubType.AtmRobbery:
                return "Cướp ATM: băng cướp phá một Building loại ATM. Sau Rob Seconds mà chưa bị khống chế hết thì ATM bị cướp (trừ uy tín) và số còn lại bỏ chạy — phải bắt và nộp ở đồn. Inspect ATM để lấy item trong Building Items. Hết giờ: kẻ còn lại trốn thoát.";
            case MinorCaseSubType.Investigation:
                return "Điều tra: đầu mối nằm ở MỘT khu vực (Item Zone của District / zone group): item trên đất (nhặt), NPC gần đó (thẩm vấn: hỏi / nhờ vả / đe doạ tốn uy tín), Building (Inspect). HUD chỉ hiện \"Search for clues\". Đủ đầu mối → nghi phạm (Amount, chọn từ dân thường) lộ ra, đội phải bắt và nộp ở đồn. Hết nguồn đầu mối mà chưa đủ / hết giờ = thất bại.";
            default:
                return "Ẩu đả: spawn nhóm NPC đứng gần nhau và đánh nhau liên tục. Xong khi TẤT CẢ đã bị khống chế (bắt / hạ gục / đang bị mang). Hết giờ: nhóm giải tán.";
        }
    }

    private static string AmountLabel(MinorCaseSubType t)
    {
        switch (t)
        {
            case MinorCaseSubType.Pursuit:    return "Suspects";
            case MinorCaseSubType.Contraband: return "Contraband Amount";
            case MinorCaseSubType.Vandalism:  return "Vandals";
            case MinorCaseSubType.AtmRobbery: return "Robbers";
            case MinorCaseSubType.Investigation: return "Suspects (revealed)";
            default:                          return "Brawlers (min 2)";
        }
    }

    /// <summary>Vẽ toàn bộ nội dung Minor Case. `mc` = property của Task.minorCase.</summary>
    public static void Draw(SerializedProperty mc)
    {
        SerializedProperty subType = mc.FindPropertyRelative("subType");
        MinorCaseSubType st = (MinorCaseSubType)subType.enumValueIndex;

        // Khung màu theo subType
        Color old = GUI.backgroundColor;
        GUI.backgroundColor = ColorOf(st);
        EditorGUILayout.BeginVertical("box");
        GUI.backgroundColor = old;

        EditorGUILayout.LabelField("Minor Case", EditorStyles.boldLabel);
        EditorGUILayout.PropertyField(subType, new GUIContent("Sub Type"));
        st = (MinorCaseSubType)subType.enumValueIndex;
        EditorGUILayout.HelpBox(Describe(st), MessageType.None);

        EditorGUILayout.Space(2);
        EditorGUILayout.LabelField("Chung", EditorStyles.miniBoldLabel);
        EditorGUILayout.PropertyField(mc.FindPropertyRelative("caseName"), new GUIContent("Case Name"));
        EditorGUILayout.PropertyField(mc.FindPropertyRelative("announcement"), new GUIContent("Announcement"));
        EditorGUILayout.PropertyField(mc.FindPropertyRelative("district"), new GUIContent("District"));
        EditorGUILayout.PropertyField(mc.FindPropertyRelative("mapMarker"), new GUIContent("Minimap Marker"));
        EditorGUILayout.PropertyField(mc.FindPropertyRelative("timeLimitHours"), new GUIContent("Time Limit (game hours, 0 = none)"));
        EditorGUILayout.PropertyField(mc.FindPropertyRelative("rewardReputation"), new GUIContent("Reward Reputation"));
        EditorGUILayout.PropertyField(mc.FindPropertyRelative("failReputationPenalty"), new GUIContent("Fail Penalty (on timeout)"));

        EditorGUILayout.Space(2);
        EditorGUILayout.LabelField(st + " data", EditorStyles.miniBoldLabel);
        DrawSubTypeFields(mc, st);

        Validate(mc, st);

        EditorGUILayout.EndVertical();
    }

    private static void DrawSubTypeFields(SerializedProperty mc, MinorCaseSubType st)
    {
        EditorGUILayout.PropertyField(mc.FindPropertyRelative("amount"), new GUIContent(AmountLabel(st)));
        EditorGUILayout.PropertyField(mc.FindPropertyRelative("scaleWithPlayers"), new GUIContent("Scale with player amount", "Số lượng thực tế = Amount × số người chơi"));

        // Đã chọn khu → zone lấy từ District, không nhập chỉ số zone tay nữa
        bool byDistrict = (DistrictType)mc.FindPropertyRelative("district").enumValueIndex != DistrictType.Any;
        if (byDistrict)
            EditorGUILayout.HelpBox("Zone lấy từ District đã chọn (các zone đã thêm vào khu đó). Zone Group / NPC Zone nhập tay bị bỏ qua.", MessageType.None);

        switch (st)
        {
            case MinorCaseSubType.Pursuit:
                EditorGUILayout.PropertyField(mc.FindPropertyRelative("npcData"), new GUIContent("NPC Data (trống = random)"));
                if (!byDistrict) EditorGUILayout.PropertyField(mc.FindPropertyRelative("npcZone"), new GUIContent("NPC Zone (-1 = random)"));
                EditorGUILayout.PropertyField(mc.FindPropertyRelative("keepRunning"), new GUIContent("Keep Running"));
                break;

            case MinorCaseSubType.Contraband:
                EditorGUILayout.PropertyField(mc.FindPropertyRelative("contrabandGroup"), new GUIContent("Contraband Group (item + weight)"));
                EditorGUILayout.PropertyField(mc.FindPropertyRelative("spawnGuards"), new GUIContent("Spawn Guards (NPC canh)"));
                if (mc.FindPropertyRelative("spawnGuards").boolValue)
                {
                    EditorGUI.indentLevel++;
                    EditorGUILayout.PropertyField(mc.FindPropertyRelative("guardAmount"), new GUIContent("Guard Amount"));
                    EditorGUILayout.PropertyField(mc.FindPropertyRelative("guardNpcData"), new GUIContent("Guard NPC Data (trống = random)"));
                    EditorGUI.indentLevel--;
                }
                // Item cố định kiểu cũ: chỉ hiện khi asset cũ còn dữ liệu
                if (mc.FindPropertyRelative("contrabandItem").objectReferenceValue != null)
                    EditorGUILayout.PropertyField(mc.FindPropertyRelative("contrabandItem"), new GUIContent("Contraband Item (cũ, dùng khi Group trống)"));
                if (!byDistrict) EditorGUILayout.PropertyField(mc.FindPropertyRelative("zoneGroup"), new GUIContent("Zone Group (ItemZone)"));
                break;

            case MinorCaseSubType.Brawl:
                EditorGUILayout.PropertyField(mc.FindPropertyRelative("npcData"), new GUIContent("NPC Data (trống = random)"));
                if (!byDistrict) EditorGUILayout.PropertyField(mc.FindPropertyRelative("npcZone"), new GUIContent("NPC Zone (-1 = random)"));
                break;

            case MinorCaseSubType.Investigation:
                EditorGUILayout.PropertyField(mc.FindPropertyRelative("cluesNeeded"), new GUIContent("Clues Needed"));
                EditorGUILayout.PropertyField(mc.FindPropertyRelative("clueGroundAmount"), new GUIContent("Clues on Ground"));
                if (mc.FindPropertyRelative("clueGroundAmount").intValue > 0)
                    EditorGUILayout.PropertyField(mc.FindPropertyRelative("clueItems"), new GUIContent("Clue Items (item + weight)"));
                EditorGUILayout.PropertyField(mc.FindPropertyRelative("clueWitnesses"), new GUIContent("Witnesses (nearby NPCs)"));
                EditorGUILayout.PropertyField(mc.FindPropertyRelative("clueBuilding"), new GUIContent("Clue in Nearby Building"));
                EditorGUILayout.PropertyField(mc.FindPropertyRelative("keepRunning"), new GUIContent("Suspects Keep Running"));
                EditorGUILayout.PropertyField(mc.FindPropertyRelative("npcData"), new GUIContent("Extra Suspect NPC Data (trống = random)"));
                if (!byDistrict)
                {
                    EditorGUILayout.PropertyField(mc.FindPropertyRelative("zoneGroup"), new GUIContent("Zone Group (ItemZone = khu vực điều tra)"));
                    EditorGUILayout.PropertyField(mc.FindPropertyRelative("npcZone"), new GUIContent("NPC Zone (spawn thêm nghi phạm, -1 = random)"));
                }
                break;

            case MinorCaseSubType.Vandalism:
            case MinorCaseSubType.AtmRobbery:
                EditorGUILayout.PropertyField(mc.FindPropertyRelative("npcData"), new GUIContent("NPC Data (trống = random, cần weapon)"));
                if (!byDistrict) EditorGUILayout.PropertyField(mc.FindPropertyRelative("npcZone"), new GUIContent("NPC Zone (-1 = random)"));

                if (st == MinorCaseSubType.Vandalism)
                {
                    SerializedProperty any = mc.FindPropertyRelative("anyBuilding");
                    EditorGUILayout.PropertyField(any, new GUIContent("Any Building", "Tắt = chỉ phá loại building chọn bên dưới"));
                    if (!any.boolValue)
                    {
                        EditorGUI.indentLevel++;
                        EditorGUILayout.PropertyField(mc.FindPropertyRelative("buildingSubType"), new GUIContent("Building Sub Type"));
                        EditorGUI.indentLevel--;
                    }
                    EditorGUILayout.PropertyField(mc.FindPropertyRelative("keepAttacking"), new GUIContent("Keep Attacking"));
                }
                else
                {
                    EditorGUILayout.PropertyField(mc.FindPropertyRelative("robSeconds"), new GUIContent("Rob Seconds (real time)"));
                    EditorGUILayout.PropertyField(mc.FindPropertyRelative("robbedReputationPenalty"), new GUIContent("Robbed Reputation Penalty"));
                }

                EditorGUILayout.PropertyField(mc.FindPropertyRelative("buildingItems"), new GUIContent("Building Items (Inspect, item + weight)"));
                if (mc.FindPropertyRelative("buildingItems").objectReferenceValue != null)
                    EditorGUILayout.PropertyField(mc.FindPropertyRelative("buildingItemAmount"), new GUIContent("Items per Inspect"));
                break;
        }
    }

    private static void Validate(SerializedProperty mc, MinorCaseSubType st)
    {
        switch (st)
        {
            case MinorCaseSubType.Contraband:
                SerializedProperty grp = mc.FindPropertyRelative("contrabandGroup");
                SerializedProperty item = mc.FindPropertyRelative("contrabandItem");
                if (grp.objectReferenceValue is ItemGroup g)
                {
                    bool anyValid = false;
                    foreach (var w in g.Items) if (w != null && w.weight > 0 && w.item != null && w.item.itemRef != null) { anyValid = true; break; }
                    if (!anyValid)
                        EditorGUILayout.HelpBox("Contraband Group chưa có món nào hợp lệ (cần Item Ref và Weight > 0) — vụ án sẽ không spawn gì.", MessageType.Warning);
                }
                else if (item.objectReferenceValue == null)
                    EditorGUILayout.HelpBox("Chưa gán Contraband Group — vụ án sẽ không spawn gì.", MessageType.Warning);
                break;

            case MinorCaseSubType.Vandalism:
            case MinorCaseSubType.AtmRobbery:
                SerializedProperty vn = mc.FindPropertyRelative("npcData");
                if (vn.objectReferenceValue is NpcData vd && vd.weapon == null)
                    EditorGUILayout.HelpBox("NPC Data này không có weapon — NPC sẽ chạy tới building nhưng không gây sát thương (không mất uy tín).", MessageType.Warning);
                else if (vn.objectReferenceValue == null)
                    EditorGUILayout.HelpBox("Trống → NPC random theo weight; loại không có weapon sẽ không đập được building.", MessageType.Info);
                if (!(mc.FindPropertyRelative("buildingItems").objectReferenceValue is ItemGroup))
                    EditorGUILayout.HelpBox("Chưa gán Building Items — building của vụ án sẽ không cho Inspect.", MessageType.Info);
                EditorGUILayout.HelpBox(st == MinorCaseSubType.AtmRobbery
                    ? "Scene cần ít nhất một Building có Sub Type = ATM."
                    : "Scene cần Building đúng loại đã chọn (hoặc bất kỳ nếu bật Any Building).", MessageType.None);
                break;

            case MinorCaseSubType.Investigation:
                int ground = mc.FindPropertyRelative("clueGroundAmount").intValue;
                if (ground > 0 && !(mc.FindPropertyRelative("clueItems").objectReferenceValue is ItemGroup))
                    EditorGUILayout.HelpBox("Clues on Ground > 0 nhưng chưa gán Clue Items — sẽ không có item đầu mối trên đất.", MessageType.Warning);
                if (ground == 0 && mc.FindPropertyRelative("clueWitnesses").intValue == 0 && !mc.FindPropertyRelative("clueBuilding").boolValue)
                    EditorGUILayout.HelpBox("Chưa có nguồn đầu mối nào (đất / nhân chứng / building) — vụ án sẽ không bắt đầu.", MessageType.Warning);
                EditorGUILayout.HelpBox("Clues Needed tự giới hạn theo số nguồn thực sự tạo được. Cần Item Zone (District hoặc zone group) làm khu vực điều tra.", MessageType.None);
                break;

            case MinorCaseSubType.Brawl:
                SerializedProperty npc = mc.FindPropertyRelative("npcData");
                if (npc.objectReferenceValue is NpcData nd && nd.weapon == null)
                    EditorGUILayout.HelpBox("NPC Data này không có weapon — NPC sẽ lao vào nhau nhưng không gây sát thương.", MessageType.Warning);
                else if (npc.objectReferenceValue == null)
                    EditorGUILayout.HelpBox("Trống → NPC random theo weight; loại không có weapon sẽ không gây sát thương trong ẩu đả.", MessageType.Info);
                break;
        }
    }

    /// <summary>
    /// Đặt lại mọi field về mặc định. Phần tử mới thêm vào list nhân bản phần tử trước (hành vi của Unity),
    /// nên DailyTaskEditor.AddTask gọi hàm này để task mới không dính dữ liệu của task cũ.
    /// </summary>
    public static void Reset(SerializedProperty mc)
    {
        mc.FindPropertyRelative("subType").enumValueIndex = (int)MinorCaseSubType.Pursuit;
        mc.FindPropertyRelative("caseName").stringValue = "";
        mc.FindPropertyRelative("announcement").stringValue = "";
        mc.FindPropertyRelative("district").enumValueIndex = (int)DistrictType.Any;
        mc.FindPropertyRelative("mapMarker").enumValueIndex = (int)MapMarkerMode.Entity;
        mc.FindPropertyRelative("timeLimitHours").floatValue = 0f;
        mc.FindPropertyRelative("rewardReputation").intValue = 10;
        mc.FindPropertyRelative("failReputationPenalty").intValue = 5;
        mc.FindPropertyRelative("amount").intValue = 1;
        mc.FindPropertyRelative("npcZone").intValue = -1;
        mc.FindPropertyRelative("npcData").objectReferenceValue = null;
        mc.FindPropertyRelative("keepRunning").boolValue = true;
        mc.FindPropertyRelative("scaleWithPlayers").boolValue = false;
        mc.FindPropertyRelative("spawnGuards").boolValue = false;
        mc.FindPropertyRelative("guardAmount").intValue = 1;
        mc.FindPropertyRelative("guardNpcData").objectReferenceValue = null;
        mc.FindPropertyRelative("contrabandGroup").objectReferenceValue = null;
        mc.FindPropertyRelative("contrabandItem").objectReferenceValue = null;
        mc.FindPropertyRelative("zoneGroup").intValue = 0;
        mc.FindPropertyRelative("anyBuilding").boolValue = true;
        mc.FindPropertyRelative("buildingSubType").enumValueIndex = (int)BuildingSubType.Camera;
        mc.FindPropertyRelative("buildingItems").objectReferenceValue = null;
        mc.FindPropertyRelative("buildingItemAmount").intValue = 1;
        mc.FindPropertyRelative("keepAttacking").boolValue = true;
        mc.FindPropertyRelative("robSeconds").floatValue = 30f;
        mc.FindPropertyRelative("robbedReputationPenalty").intValue = 5;
        mc.FindPropertyRelative("cluesNeeded").intValue = 2;
        mc.FindPropertyRelative("clueGroundAmount").intValue = 2;
        mc.FindPropertyRelative("clueItems").objectReferenceValue = null;
        mc.FindPropertyRelative("clueWitnesses").intValue = 1;
        mc.FindPropertyRelative("clueBuilding").boolValue = false;
    }
}
#endif
