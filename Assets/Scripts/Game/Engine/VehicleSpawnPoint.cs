using System.Collections;
using Fusion;
using UnityEngine;

/// <summary>
/// Điểm spawn xe đặt trong scene (GameObject rỗng, KHÔNG cần NetworkObject).
/// Host tự spawn xe `vehicleID` (tên prefab trong Resources/Add/Vehicle) tại vị trí của object này khi game bắt đầu.
/// respawnDelay &gt; 0: xe biến mất (despawn) thì spawn lại sau bấy nhiêu giây. 0 = không respawn.
/// </summary>
public class VehicleSpawnPoint : MonoBehaviour
{
    [Tooltip("Tên prefab xe trong Resources/Add/Vehicle")]
    public string vehicleID = "";
    [Tooltip("> 0: xe bị mất thì spawn lại sau bấy nhiêu giây. 0 = chỉ spawn 1 lần")]
    public float respawnDelay = 0f;

    private Vehicle _spawned;

    private IEnumerator Start()
    {
        // Chờ Game / GameManager / Runner sẵn sàng (Runner chỉ tồn tại sau khi vào phòng)
        while (GameManager.Instance == null || GameManager.Instance.Runner == null
               || !GameManager.Instance.Runner.IsRunning || Game.vehicles == null)
            yield return null;

        NetworkRunner runner = GameManager.Instance.Runner;
        if (!runner.IsServer) yield break;   // client không spawn, chỉ nhận xe từ host

        while (this != null && runner != null && runner.IsRunning)
        {
            if (_spawned == null || _spawned.Object == null || !_spawned.Object.IsValid)
            {
                if (_spawned != null && respawnDelay > 0f) yield return new WaitForSeconds(respawnDelay);
                else if (_spawned != null) yield break;   // đã từng spawn, không respawn

                _spawned = GameManager.SpawnVehicle(vehicleID, transform.position);
                if (_spawned == null) yield break;         // lỗi đã được log ở SpawnVehicle
            }
            yield return new WaitForSeconds(1f);
        }
    }

    private void OnDrawGizmos()
    {
        Gizmos.color = new Color(0.2f, 0.8f, 1f, 0.9f);
        Gizmos.DrawWireCube(transform.position, new Vector3(1.6f, 0.9f, 0f));
#if UNITY_EDITOR
        UnityEditor.Handles.Label(transform.position + Vector3.up * 0.7f, string.IsNullOrEmpty(vehicleID) ? "Vehicle (chưa đặt ID)" : $"Vehicle: {vehicleID}");
#endif
    }
}
