using Fusion;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// HUD tạm bằng IMGUI (không cần prefab): gợi ý tương tác, điểm uy tín, thông báo, cửa sổ thẩm vấn.
/// Tự tạo khi vào game. Có thể thay bằng UI Canvas sau này, chỉ cần giữ các hàm static.
/// </summary>
public class InteractionHUD : MonoBehaviour
{
    private class Toast { public string text; public float time; }

    private static InteractionHUD _inst;
    private static readonly List<Toast> _toasts = new List<Toast>();

    // Thẩm vấn
    public static bool InterrogationOpen { get; private set; }
    private static NetworkId _npcId;
    private static string _npcName;
    private static readonly List<string> _log = new List<string>();

    private static readonly string[] Choices =
    {
        "Ask about the crime",
        "Confront with evidence",
        "Demand surrender",
        "End conversation"
    };

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Boot()
    {
        if (_inst != null) return;
        var go = new GameObject("InteractionHUD");
        DontDestroyOnLoad(go);
        _inst = go.AddComponent<InteractionHUD>();
    }

    public static void ShowToast(string text)
    {
        if (string.IsNullOrEmpty(text)) return;
        _toasts.Add(new Toast { text = text, time = Time.unscaledTime });
        if (_toasts.Count > 5) _toasts.RemoveAt(0);
    }

    public static void OpenInterrogation(NetworkId npcId, string npcName)
    {
        _npcId = npcId;
        _npcName = npcName;
        _log.Clear();
        _log.Add($"You start questioning {npcName}.");
        InterrogationOpen = true;
    }

    public static void InterrogationMessage(string text, bool end)
    {
        if (!string.IsNullOrEmpty(text))
        {
            _log.Add(text);
            if (end) ShowToast(text);
        }
        if (end) InterrogationOpen = false;
    }

    private void OnGUI()
    {
        if (Game.g_players == null) return;

        float s = Screen.height / 720f;
        GUI.matrix = Matrix4x4.Scale(new Vector3(s, s, 1f));
        float W = Screen.width / s, H = Screen.height / s;

        var label = new GUIStyle(GUI.skin.label) { fontSize = 16, wordWrap = true };
        var right = new GUIStyle(label) { alignment = TextAnchor.UpperRight };
        var center = new GUIStyle(label) { alignment = TextAnchor.MiddleCenter, fontSize = 18 };

        // Uy tín + thu nhập mỗi ngày
        GUI.Label(new Rect(W - 330, 8, 320, 50),
            $"Reputation: {ReputationSystem.Value}\nDaily income: ${ReputationSystem.DailyIncome}", right);

        // Gợi ý tương tác
        if (!InterrogationOpen && !string.IsNullOrEmpty(InteractionSystem.CurrentPrompt))
            GUI.Label(new Rect(W / 2 - 300, H - 150, 600, 40), InteractionSystem.CurrentPrompt, center);

        // Thông báo
        float y = 70;
        for (int i = _toasts.Count - 1; i >= 0; i--)
        {
            if (Time.unscaledTime - _toasts[i].time > 5f) { _toasts.RemoveAt(i); continue; }
            GUI.Label(new Rect(W - 430, y, 420, 50), _toasts[i].text, right);
            y += 40;
        }

        if (InterrogationOpen) DrawInterrogation(W, H, label);
    }

    private void DrawInterrogation(float W, float H, GUIStyle label)
    {
        // Tự đóng nếu NPC biến mất
        var runner = FindObjectOfType<NetworkRunner>();
        if (runner == null || !runner.TryFindObject(_npcId, out NetworkObject _))
        {
            InterrogationOpen = false;
            return;
        }

        Rect box = new Rect(W / 2 - 280, H / 2 - 190, 560, 380);
        GUI.Box(box, $"Interrogation — {_npcName}");

        string text = string.Join("\n", _log.GetRange(Mathf.Max(0, _log.Count - 6), Mathf.Min(6, _log.Count)));
        GUI.Label(new Rect(box.x + 14, box.y + 30, box.width - 28, 170), text, label);

        Player me = Game.localPlayer != null ? Game.localPlayer.GetComponent<Player>() : null;
        for (int i = 0; i < Choices.Length; i++)
        {
            if (GUI.Button(new Rect(box.x + 14, box.y + 210 + i * 38, box.width - 28, 32), Choices[i]) && me != null)
                me.RequestInterrogationChoice(_npcId, i);
        }
    }
}
