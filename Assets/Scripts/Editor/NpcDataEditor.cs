#if UNITY_EDITOR
using System.Text;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Inspector cho NpcData: giữ inspector mặc định, thêm cảnh báo cấu hình sai và bảng xem trước
/// chỉ số / weight theo LoopCount (health, armor, defense scale + weight spawn).
/// </summary>
[CustomEditor(typeof(NpcData))]
public class NpcDataEditor : Editor
{
    private int _previewLoops = 10;
    private bool _foldScale = true;

    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();
        var d = (NpcData)target;

        EditorGUILayout.Space();
        DrawWarnings(d);
        DrawLoopPreview(d);
    }

    private void DrawWarnings(NpcData d)
    {
        if (string.IsNullOrEmpty(d.displayName))
            EditorGUILayout.HelpBox("Display Name trống.", MessageType.Warning);
        if (d.health <= 0f)
            EditorGUILayout.HelpBox("Health ≤ 0: NPC sẽ chết ngay khi spawn.", MessageType.Error);
        if (d.baseWeight <= 0f && d.weightPerLoop <= 0f)
            EditorGUILayout.HelpBox("Weight luôn bằng 0: loại NPC này sẽ không bao giờ được spawn.", MessageType.Warning);
        if (d.maxWeight > 0f && d.baseWeight > d.maxWeight)
            EditorGUILayout.HelpBox("Base Weight lớn hơn Max Weight: bị chặn ngay từ loop đầu.", MessageType.Info);
        if (d.runSpeed < d.speed)
            EditorGUILayout.HelpBox("Run Speed nhỏ hơn Speed: NPC chạy chậm hơn đi dạo.", MessageType.Info);
        if (d.wanderWait.x > d.wanderWait.y)
            EditorGUILayout.HelpBox("Wander Wait: min lớn hơn max.", MessageType.Warning);
        if (d.isDangerous && d.weapon == null)
            EditorGUILayout.HelpBox("NPC nguy hiểm nhưng chưa có Weapon.", MessageType.Info);
        if (d.breakBravery > d.bravery + d.braveryBonusRange)
            EditorGUILayout.HelpBox("Break Bravery cao hơn Bravery tối đa có thể: NPC luôn đầu hàng khi bị doạ.", MessageType.Info);
        if (d.itemRequests != null)
            for (int i = 0; i < d.itemRequests.Count; i++)
                if (d.itemRequests[i] == null || d.itemRequests[i].item == null)
                    EditorGUILayout.HelpBox("Item Requests [" + i + "] chưa gán Item.", MessageType.Warning);
        if (d.requestChance > 0f && (d.itemRequests == null || d.itemRequests.Count == 0))
            EditorGUILayout.HelpBox("Request Chance > 0 nhưng Item Requests trống: NPC sẽ không có nhiệm vụ.", MessageType.Info);
    }

    private void DrawLoopPreview(NpcData d)
    {
        _foldScale = EditorGUILayout.Foldout(_foldScale, "Preview theo LoopCount", true);
        if (!_foldScale) return;

        _previewLoops = EditorGUILayout.IntSlider("Số loop hiển thị", _previewLoops, 2, 30);

        var sb = new StringBuilder();
        sb.AppendLine("Loop   Health   Armor   Def   Weight");
        for (int l = 1; l <= _previewLoops; l++)
        {
            sb.AppendLine(string.Format("{0,4}   {1,6}   {2,5:0.#}   {3,3}   {4}",
                l, d.ScaledHealth(l), d.ScaledArmor(l), d.ScaledDefense(l),
                l < d.minLoop ? "(khoá)" : d.GetWeight(l).ToString("0.#")));
        }
        EditorGUILayout.HelpBox(sb.ToString(), MessageType.None);
    }
}
#endif
