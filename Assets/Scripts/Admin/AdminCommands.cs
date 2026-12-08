using Fusion;
using System;
using System.Collections.Generic;
using UnityEngine;

public enum AdminCmd
{
    AddReputation, SetReputation, PayDailyIncome,
    SpawnNpc, SpawnCriminalNpc, NpcSetState, NpcSetCriminal, NpcAddGuilt, NpcSetBravery, NpcMoraleDamage, ClearNpcs,
    EnemySurrender, EnemyMoraleDamage,
    SpawnBuilding, DamageBuilding, UpgradeBuilding, DestroyAllBuildings,
    TeleportZone,
    AddCash,
    SpawnVehicle, ClearVehicles,   // thêm CUỐI enum: Admin prefab lưu AdminCmd theo số, chèn giữa sẽ lệch lệnh
    SpawnInterrogationNpcs,
    SpawnCaseEvidence
}

/// <summary>Lệnh test cho các tính năng Police Simulation. Chỉ chạy trên host (Admin chỉ mở được ở host).</summary>
public static class AdminCommands
{
    public static void Run(AdminCmd cmd, string arg = "", float value = 0f)
    {
        if (cmd == AdminCmd.AddCash) { AddCash(value); return; }

        var gm = GameManager.Instance;
        if (gm == null || gm.Runner == null || Game.localPlayer == null) return;

        if (!gm.Runner.IsServer)
        {
            InteractionHUD.ShowToast("[Admin] Commands require the host.");
            return;
        }

        Player caller = Game.localPlayer.GetComponent<Player>();
        string msg;
        try { msg = Execute(gm.Runner, caller, cmd, arg, value); }
        catch (Exception e) { msg = "Error: " + e.Message; Debug.LogException(e); }

        if (!string.IsNullOrEmpty(msg)) InteractionHUD.ShowToast("[Admin] " + msg);
    }

    /// <summary>Thêm tiền cho người chơi local (Player.UpdateCash tự đồng bộ).</summary>
    public static void AddCash(float amount)
    {
        if (Game.localPlayer == null) return;
        Player p = Game.localPlayer.GetComponent<Player>();
        if (p == null) return;
        p.UpdateCash(p.cash + (int)amount);
        InteractionHUD.ShowToast($"[Admin] Cash {(amount >= 0 ? "+" : "")}{(int)amount}");
    }

    private static T Nearest<T>(IEnumerable<T> list, Vector2 from) where T : Component
    {
        T best = null;
        float bestDist = float.MaxValue;
        foreach (T t in list)
        {
            if (t == null) continue;
            float d = Vector2.Distance(from, t.transform.position);
            if (d < bestDist) { bestDist = d; best = t; }
        }
        return best;
    }

    private static Enemy NearestEnemy(Vector2 from)
    {
        var list = new List<Enemy>();
        if (Game.g_enemies != null)
            foreach (Transform t in Game.g_enemies.transform)
            {
                Enemy e = t.GetComponent<Enemy>();
                if (e != null) list.Add(e);
            }
        return Nearest(list, from);
    }

    private static string Execute(NetworkRunner runner, Player caller, AdminCmd cmd, string arg, float value)
    {
        Vector2 me = caller.transform.position;
        int count = Mathf.Clamp(Mathf.RoundToInt(value), 1, 20);

        switch (cmd)
        {
            // ── Uy tín ──────────────────────────────────────────────
            case AdminCmd.AddReputation:
                ReputationSystem.Add((int)value, "Admin");
                return $"Reputation {(int)value:+#;-#;0} → {ReputationSystem.Value}";

            case AdminCmd.SetReputation:
                ReputationSystem.Add((int)value - ReputationSystem.Value, "Admin");
                return $"Reputation set to {ReputationSystem.Value}";

            case AdminCmd.PayDailyIncome:
                ReputationSystem.PayDailyIncome(DayNightCycle2D.currentDay);
                return "Daily income paid";

            // ── NPC ─────────────────────────────────────────────────
            case AdminCmd.SpawnNpc:
            case AdminCmd.SpawnCriminalNpc:
                if (Game.GetNpcData(arg) == null) return "No NpcData selected";
            {
                int ok = 0;
                for (int i = 0; i < count; i++)
                {
                    Vector3 p = me + UnityEngine.Random.insideUnitCircle * 3f + Vector2.up;

                    // NavMeshAgent của NPC cần đứng trên NavMesh, nếu không NPC không di chuyển / không hoạt động
                    if (UnityEngine.AI.NavMesh.SamplePosition(p, out UnityEngine.AI.NavMeshHit nh, 4f, UnityEngine.AI.NavMesh.AllAreas))
                        p = new Vector3(nh.position.x, nh.position.y, 0f);
                    else
                        Debug.LogWarning("[Admin] Không có NavMesh gần " + p + " — NPC có thể không hoạt động.");

                    if (GameManager.SpawnNpc(arg, p, cmd == AdminCmd.SpawnCriminalNpc ? true : (bool?)false, null)) ok++;
                }
                if (ok == 0) return $"Spawn FAILED for {arg} — xem Console";
                return $"Spawned {ok}/{count}x {arg}{(cmd == AdminCmd.SpawnCriminalNpc ? " (criminal)" : "")}";
            }

            case AdminCmd.SpawnInterrogationNpcs:
            {
                if (InterrogationGameBridge.Instance == null) return "InterrogationSystem prefab not found in scene.";
                int spawned = InterrogationGameBridge.Instance.SpawnAllInterrogationNpcs();
                return $"Spawned {spawned} interrogation NPCs.";
            }

            case AdminCmd.SpawnCaseEvidence:
            {
                if (InterrogationGameBridge.Instance == null) return "InterrogationSystem prefab not found in scene.";
                int spawned = InterrogationGameBridge.Instance.SpawnAllCaseEvidence();
                return $"Spawned {spawned} case evidence items.";
            }

            // ── Xe ──────────────────────────────────────────────────
            case AdminCmd.SpawnVehicle:
            {
                GameObject vehiclePrefab = Admin.FindVehiclePrefab(arg);
                if (vehiclePrefab == null) return "No vehicle prefab selected (kéo vào Admin.vehiclePrefabs hoặc đặt trong Resources/Add/Vehicle)";
                int ok = 0;
                for (int i = 0; i < count; i++)
                {
                    // Xe không cần NavMesh; đặt lệch sang bên cạnh người gọi, mỗi xe cách nhau 2.5
                    Vector2 p = me + new Vector2(2.5f * (i + 1), 0f);
                    if (GameManager.SpawnVehicle(vehiclePrefab, p) != null) ok++;
                }
                return ok == 0 ? $"Spawn FAILED for {arg} — xem Console" : $"Spawned {ok}/{count}x {arg}";
            }

            case AdminCmd.ClearVehicles:
            {
                int removed = 0;
                foreach (Vehicle v in Vehicle.All.ToArray())
                    if (v != null && v.Object != null && v.Object.IsValid) { runner.Despawn(v.Object); removed++; }
                return $"Removed {removed} vehicle(s)";
            }

            case AdminCmd.ClearNpcs:
                int n = 0;
                foreach (Npc npc in Npc.All.ToArray())
                    if (npc != null) { runner.Despawn(npc.Object); n++; }
                return $"Removed {n} NPC";

            case AdminCmd.NpcSetState:
            {
                Npc npc = Nearest(Npc.All, me);
                if (npc == null) return "No NPC nearby";
                if (!Enum.TryParse(arg, out NpcState st)) return "Bad state";
                npc.AdminForceState(st, caller);
                return $"{npc.DisplayName} → {st}";
            }
            case AdminCmd.NpcSetCriminal:
            {
                Npc npc = Nearest(Npc.All, me);
                if (npc == null) return "No NPC nearby";
                npc.AdminSetCriminal(value > 0f);
                return $"{npc.DisplayName} criminal = {npc.IsCriminal}";
            }
            case AdminCmd.NpcAddGuilt:
            {
                Npc npc = Nearest(Npc.All, me);
                if (npc == null) return "No NPC nearby";
                npc.AddGuilt((int)value);
                return $"{npc.DisplayName} guilt = {npc.Guilt}";
            }
            case AdminCmd.NpcSetBravery:
            {
                Npc npc = Nearest(Npc.All, me);
                if (npc == null) return "No NPC nearby";
                npc.AdminSetBravery(value);
                return $"{npc.DisplayName} bravery = {npc.Bravery:0.00}";
            }
            case AdminCmd.NpcMoraleDamage:
            {
                Npc npc = Nearest(Npc.All, me);
                if (npc == null) return "No NPC nearby";
                npc.AdminMoraleDamage(value);
                return $"{npc.DisplayName} bravery → {npc.Bravery:0.00}";
            }

            // ── Enemy ───────────────────────────────────────────────
            case AdminCmd.EnemySurrender:
            {
                Enemy e = NearestEnemy(me);
                if (e == null) return "No enemy nearby";
                e.Surrender();
                return "Enemy surrenders";
            }
            case AdminCmd.EnemyMoraleDamage:
            {
                Enemy e = NearestEnemy(me);
                if (e == null) return "No enemy nearby";
                e.AdminMoraleDamage(value);
                return $"Enemy morale → {e.Morale:0.00}";
            }

            // ── Building ────────────────────────────────────────────
            case AdminCmd.SpawnBuilding:
            {
                BuildingSpawner spawner = UnityEngine.Object.FindObjectOfType<BuildingSpawner>();
                GameObject prefab = spawner != null ? spawner.buildingPrefabs.Find(g => g != null && g.name == arg) : null;
                if (prefab == null) return "No building prefab (add BuildingSpawner to the scene)";
                runner.Spawn(prefab, me + Vector2.up * 3f, Quaternion.identity);
                return $"Spawned {arg}";
            }
            case AdminCmd.DamageBuilding:
            {
                Building b = Nearest(Building.All, me);
                if (b == null) return "No building";
                b.GetComponent<HealthSystem>().TakeDamage((int)value);
                return $"{b.displayName} -{(int)value} HP";
            }
            case AdminCmd.UpgradeBuilding:
            {
                Building b = Nearest(Building.All, me);
                if (b == null) return "No building";
                b.AdminUpgrade();
                return $"{b.displayName} → Lv{b.Level}";
            }
            case AdminCmd.DestroyAllBuildings:
                foreach (Building b in Building.All.ToArray())
                    if (b != null) b.GetComponent<HealthSystem>().TakeDamage(1000000);
                return "All buildings destroyed";

            // ── Teleport ────────────────────────────────────────────
            case AdminCmd.TeleportZone:
            {
                if (!Enum.TryParse(arg, out DropOffZone.ZoneType zt)) return "Bad zone";
                DropOffZone z = DropOffZone.FindByType(zt);
                if (z == null) return $"No {zt} zone in scene";
                caller.AdminTeleport(z.transform.position);
                return $"Teleported to {zt}";
            }
        }
        return null;
    }
}
