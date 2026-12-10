#if UNITY_EDITOR
using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Inspector cho MajorCaseData: giữ list node mặc định, thêm (1) hộp kiểm tra kịch bản (requires / reveals / chu trình / node thừa)
/// và (2) bản xem trước: cây requires (Boss ở gốc) + "luồng thông tin" (node nào xong thì lộ ra gì) để designer soát kịch bản.
/// </summary>
[CustomEditor(typeof(MajorCaseData))]
public class MajorCaseEditor : Editor
{
    private bool _showTree = true;

    public override void OnInspectorGUI()
    {
        var data = (MajorCaseData)target;

        List<string> errors = data.Validate();
        if (errors.Count > 0)
            EditorGUILayout.HelpBox(string.Join("\n", errors), MessageType.Error);
        else if (data.nodes.Count > 0)
            EditorGUILayout.HelpBox("Kịch bản hợp lệ.", MessageType.Info);

        DrawDefaultInspector();

        EditorGUILayout.Space();
        _showTree = EditorGUILayout.Foldout(_showTree, "Xem trước kịch bản", true);
        if (!_showTree) return;

        var sb = new StringBuilder();
        sb.AppendLine(data.bossMode == MajorBossMode.Known
            ? "CHẾ ĐỘ KNOWN — cây điều kiện (Boss ở gốc):"
            : "CHẾ ĐỘ UNKNOWN — trùm lẫn trong nghi phạm; cây điều kiện của các đầu mối:");

        MajorCaseData.Node boss = data.Boss;
        if (data.bossMode == MajorBossMode.Known)
        {
            if (boss == null) sb.AppendLine("(chưa có node Boss)");
            else AppendTree(sb, data, boss, 0, 0);
        }
        else
        {
            // Unknown: liệt kê gốc = node không ai requires
            var required = new HashSet<string>();
            foreach (var n in data.nodes) if (n != null) foreach (string r in n.requires) required.Add(r);
            foreach (var n in data.nodes)
                if (n != null && n.kind != MajorNodeKind.Boss && n.kind != MajorNodeKind.Suspect && !required.Contains(n.id))
                    AppendTree(sb, data, n, 0, 0);
        }

        sb.AppendLine();
        sb.AppendLine("LUỒNG THÔNG TIN (xong node → lộ ra):");
        if (data.startLocations.Count > 0) sb.AppendLine("  [bắt đầu] địa điểm: " + string.Join(", ", data.startLocations));
        foreach (var n in data.nodes)
        {
            if (n == null) continue;
            if (n.startKnown) sb.AppendLine($"  [bắt đầu] {n.Title} ({n.id})");
            if (n.reveals.Count == 0 && n.revealZones.Count == 0) continue;
            var parts = new List<string>();
            if (n.reveals.Count > 0) parts.Add("node: " + string.Join(", ", n.reveals));
            if (n.revealZones.Count > 0) parts.Add("địa điểm: " + string.Join(", ", n.revealZones));
            sb.AppendLine($"  {n.Title} ({n.id}) → " + string.Join(" | ", parts));
        }

        sb.AppendLine();
        sb.AppendLine("NPC CHAT AI (node bật AI Chat):");
        sb.AppendLine("  AI Case: " + (data.aiCase != null ? data.aiCase.name : "(chưa gán)"));
        bool anyAi = false;
        foreach (var n in data.nodes)
        {
            if (n == null || !n.aiChat) continue;
            anyAi = true;
            string done = n.CompletesByAiFacts
                ? "xong khi khai thác: " + string.Join(", ", n.completeOnFactIds)
                : "xong theo Methods (Ask/Favor/...)";
            sb.AppendLine($"  {n.Title} ({n.id}, {n.kind}) → profile '{n.aiProfileId}' | {done}");
        }
        if (!anyAi) sb.AppendLine("  (chưa có node nào)");
        EditorGUILayout.HelpBox(sb.ToString(), MessageType.None);
    }

    private static void AppendTree(StringBuilder sb, MajorCaseData data, MajorCaseData.Node n, int depth, int guard)
    {
        string pad = new string(' ', depth * 4);
        if (guard > 32) { sb.AppendLine(pad + "…(quá sâu / chu trình)"); return; }

        string kind;
        switch (n.kind)
        {
            case MajorNodeKind.Boss: kind = "BOSS"; break;
            case MajorNodeKind.Informant: kind = "NPC"; break;
            case MajorNodeKind.Suspect: kind = "SUSPECT"; break;
            default: kind = "OBJ"; break;
        }
        string zone = string.IsNullOrWhiteSpace(n.zoneName) ? "" : $" @{n.zoneName}";
        string need = n.requires.Count == 0 ? "" : $"  [cần {n.NeededChildren}/{n.requires.Count}]";
        sb.AppendLine($"{pad}{(depth > 0 ? "└ " : "")}{kind}  {n.Title} ({n.id}){zone}{need}");

        foreach (string r in n.requires)
        {
            MajorCaseData.Node child = data.Find(r);
            if (child != null) AppendTree(sb, data, child, depth + 1, guard + 1);
            else sb.AppendLine($"{pad}    └ ??? '{r}'");
        }
    }
}
#endif
