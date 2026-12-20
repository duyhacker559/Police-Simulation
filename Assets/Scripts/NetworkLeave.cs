using System.Collections;
using System.Threading.Tasks;
using Fusion;
using UnityEngine;

/// <summary>
/// Rời phòng sạch sẽ: đóng MỌI NetworkRunner còn sống (runner nằm trên GameObject DontDestroyOnLoad nên
/// đổi scene không tự đóng). Nếu để sót runner multiplayer cũ thì lúc chơi solo các script dùng
/// FindObjectOfType&lt;NetworkRunner&gt;() (SpawnPlayers, GameManager...) có thể bắt nhầm runner phòng cũ.
/// </summary>
public static class NetworkLeave
{
    /// <summary>Xoá dữ liệu phiên cũ còn nằm trong static: danh sách nick/avatar của phòng, cash của người đã thoát.</summary>
    public static void ClearSessionData()
    {
        LobbyNetworkManager.PlayerNickNames.Clear();
        LobbyNetworkManager.PlayerAvatars.Clear();
        SpawnPlayers.ClearSession();
    }

    public static async Task ShutdownAll()
    {
        ClearSessionData();
        NetworkRunner[] runners = Object.FindObjectsByType<NetworkRunner>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        foreach (NetworkRunner r in runners)
        {
            if (r == null) continue;
            if (!r.IsShutdown) await r.Shutdown();
            if (r != null) Object.Destroy(r.gameObject);   // Shutdown mặc định đã huỷ; đây chỉ chắc chắn không sót
        }
    }

    /// <summary>Dùng trong coroutine: yield return NetworkLeave.ShutdownAllRoutine();</summary>
    public static IEnumerator ShutdownAllRoutine()
    {
        Task t = ShutdownAll();
        while (!t.IsCompleted) yield return null;
    }
}
