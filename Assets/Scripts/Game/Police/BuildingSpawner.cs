using Fusion;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Đặt trong scene Game. Khi game bắt đầu, host spawn các Building ở các điểm đã chọn.
/// Prefab phải là NetworkObject đã đăng ký với Fusion.
/// </summary>
public class BuildingSpawner : MonoBehaviour
{
    public List<GameObject> buildingPrefabs = new List<GameObject>();
    public List<Transform> spawnPoints = new List<Transform>();
    [Min(1)] public int count = 3;

    private IEnumerator Start()
    {
        // Chờ runner sẵn sàng
        while (GameManager.Instance == null || GameManager.Instance.Runner == null) yield return null;
        yield return new WaitForSeconds(0.5f);

        NetworkRunner runner = GameManager.Instance.Runner;
        if (!runner.IsServer || HostMigrationManager.IsResuming || Building.All.Count > 0) yield break;
        if (buildingPrefabs.Count == 0 || spawnPoints.Count == 0) yield break;

        var points = new List<Transform>(spawnPoints);
        for (int i = 0; i < count && points.Count > 0; i++)
        {
            int pi = Random.Range(0, points.Count);
            Transform pt = points[pi];
            points.RemoveAt(pi);

            GameObject prefab = buildingPrefabs[Random.Range(0, buildingPrefabs.Count)];
            runner.Spawn(prefab, pt.position, Quaternion.identity);
        }
    }
}
