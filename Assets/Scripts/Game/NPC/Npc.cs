using Fusion;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using Random = UnityEngine.Random;

public enum NpcState { Idle, Talking, Fleeing, Aggro, Surrender, Down }

/// <summary>
/// NPC dân thường / tội phạm. Host quyết định toàn bộ hành vi; các máy khác chỉ nhận state
/// [Networked] + vị trí (NetworkTransform) và vẽ animation.
///
/// Prefab cần: NetworkObject, NetworkTransform, Rigidbody2D, NavMeshAgent, HealthSystem, Npc.
/// Con (tuỳ chọn, tìm theo tên): "Model" (có "LegL","LegR"), "Main" (tay) chứa "Item".
/// </summary>
[RequireComponent(typeof(NavMeshAgent), typeof(HealthSystem), typeof(Rigidbody2D))]
public class Npc : NetworkBehaviour, IInteractable, IStunnable
{
    public static readonly List<Npc> All = new List<Npc>();

    public NpcData data;
    public LayerMask obstacleMask;       // tường/vật cản chắn tầm nhìn
    public float interactRange = 2f;
    public float handRadius = 0.5f;
    public Vector2 carriedOffset = new Vector2(0.3f, 0.2f);

    //  State được replicate 
    [Networked] public NetworkString<_32> NpcID { get; set; }
    [Networked] public NpcState State { get; set; }
    [Networked] public NetworkBool IsCriminal { get; set; }
    /// <summary>Đang aggro với một Building (đồng bộ để mọi máy tính cùng một faction).</summary>
    [Networked] public NetworkBool TargetsBuilding { get; set; }
    [Networked] public float Bravery { get; set; }
    [Networked] public int Guilt { get; set; }          // điểm tội phạm (tăng khi nhặt vật chứng)
    [Networked] public int Ammo { get; set; }
    [Networked] public NetworkBool WeaponDrawn { get; set; }
    [Networked] public Vector2 AimPos { get; set; }
    [Networked] public NetworkId CarrierId { get; set; }

    //  Host-only 
    public List<string> evidenceIds = new List<string>();   // id vật chứng liên quan tới NPC này
    private HealthSystem aggroTarget;
    private Player talker;
    private Player carrierPlayer;
    private bool pendingReaction;
    private float reactionAggro = 1f;
    private float startBravery = -1f;
    private HealthSystem reactionAttacker;
    private Vector2 reactionFrom, threatPos, dest;
    private bool hasDest, lootDropped;
    private Transform lastNode;                      // node đã chọn gần nhất (đi dạo / chạy trốn)
    private Vector2 handDir = Vector2.right;         // hướng tay (visual)
    private bool facingRight = true;
    private bool fleeingToNode;
    private float stateTimer, stunTimer, attackTimer, reloadTimer, lostTimer, wanderWait, repathTimer, witnessTimer, vandalTimer;

    //  Components / visual
    private NavMeshAgent agent;
    private Rigidbody2D rb;
    private HealthSystem health;
    private Transform model, mainHand, handItem, legL, legR;
    private Vector2 lastVisualPos, visualVel;
    private bool visualInit, weaponBuilt;
    private float legProgress, legLSwing, legRSwing;

    // 
    private void Awake()
    {
        rb = GetComponent<Rigidbody2D>();
        agent = GetComponent<NavMeshAgent>();
        health = GetComponent<HealthSystem>();

        agent.updateRotation = false;
        agent.updateUpAxis = false;
        agent.updatePosition = false;      // rb di chuyển, agent chỉ dò đường
        rb.gravityScale = 0;
        rb.freezeRotation = true;

        health.SetFaction(TargetMask.Civilian);

        model = FindChild("Model");
        mainHand = FindChild("Main");
        if (mainHand != null) handItem = FindChildOf(mainHand, "Item");
        if (model != null) { legL = FindChildOf(model, "LegL"); legR = FindChildOf(model, "LegR"); }
    }

    private Transform FindChild(string n) => FindChildOf(transform, n);
    private static Transform FindChildOf(Transform root, string n)
    {
        foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            if (t != root && t.name == n) return t;
        return null;
    }

    /// <summary>Host gọi trong onBeforeSpawned (GameManager.SpawnNpc).</summary>
    public void InitOnSpawn(string id, bool? criminal, List<string> evidence)
    {
        NpcID = id;
        NpcData d = Game.GetNpcData(id);
        if (d == null) return;

        IsCriminal = criminal ?? (Random.value < d.criminalChance);
        Bravery = Mathf.Clamp01(d.bravery + Random.Range(-d.braveryBonusRange, d.braveryBonusRange));
        Ammo = d.weapon != null ? Mathf.Max(0, d.weapon.clipSize) : 0;
        if (IsCriminal && evidence != null) evidenceIds = new List<string>(evidence);
    }

    public override void Spawned()
    {
        data = Game.GetNpcData(NpcID.ToString());
        if (data == null) { Debug.LogError("[Npc] Unknown NpcID: " + NpcID); return; }

        if (!All.Contains(this)) All.Add(this);
        InteractionSystem.Register(this);
        BuildWeaponModel();

        if (Object.HasStateAuthority) health.Damaged += OnDamaged;
    }

    public override void Despawned(NetworkRunner runner, bool hasState)
    {
        All.Remove(this);
        InteractionSystem.Unregister(this);
        if (health != null) health.Damaged -= OnDamaged;
    }

    private void OnDestroy()
    {
        All.Remove(this);
        InteractionSystem.Unregister(this);
    }

    private void Start()
    {
        if (Game.g_npcs != null) transform.SetParent(Game.g_npcs.transform);
        if (data == null) return;

        agent.speed = data.speed;
        if (Object.HasStateAuthority)
        {
            if (agent.enabled) agent.Warp(transform.position);

            if (!HostMigrationManager.IsResuming)
            {
                health.SetMaxHealth((int)data.health);
                health.SetBaseDefense(data.defense);
                health.SetBaseArmor(data.armor);
                health.calculateArmor(new List<ItemInstance>(), null);
            }
            wanderWait = Random.Range(data.wanderWait.x, data.wanderWait.y);
        }
    }

    /// <summary>
    /// NPC đang là mối đe doạ: tội phạm đang aggro, hoặc đang tấn công building.
    /// Trụ súng / vũ khí nhắm TargetMask.Enemy sẽ coi NPC này là Enemy.
    /// </summary>
    public bool IsThreat => State == NpcState.Aggro && (IsCriminal || TargetsBuilding);

    private TargetMask _appliedFaction = TargetMask.Civilian;

    // Mọi máy: faction suy ra từ dữ liệu [Networked] nên host và client nhìn thấy cùng một kết quả
    // (đạn của trụ súng cũng trúng/bị huỷ giống nhau trên mọi máy)
    private void Update()
    {
        if (Object == null || !Object.IsValid || health == null) return;

        TargetMask f = IsThreat ? (TargetMask.Civilian | TargetMask.Enemy) : TargetMask.Civilian;
        if (f == _appliedFaction) return;

        _appliedFaction = f;
        health.SetFaction(f);
    }

    public string DisplayName => data != null ? data.displayName : "NPC";
    public bool HasEvidence(string id) => !string.IsNullOrEmpty(id) && evidenceIds.Contains(id);
    public void AddGuilt(int v) { if (Object.HasStateAuthority) Guilt += v; }

    // HOST: vòng lặp hành vi
    public override void FixedUpdateNetwork()
    {
        if (!Object.HasStateAuthority || data == null) return;

        float dt = Runner.DeltaTime;
        stunTimer -= dt;
        attackTimer -= dt;
        stateTimer += dt;
        vandalTimer -= dt;

        if (agent.enabled && agent.isOnNavMesh) agent.nextPosition = rb.position;

        // Đang được người chơi mang theo
        if (CarrierId.IsValid) { TickCarried(); return; }

        // Bị hạ gục
        if (health.CurrentHealth <= 0f)
        {
            if (State != NpcState.Down) SetState(NpcState.Down);
            TickDown(dt);
            return;
        }

        // Máu thấp → tội phạm không gan sẽ đầu hàng
        if (IsCriminal && State != NpcState.Surrender && State != NpcState.Down)
        {
            float ratio = health.CurrentHealth / Mathf.Max(1f, health.MaxHealth);

            // Càng mất gan (so với lúc đầu) thì càng đầu hàng sớm dù máu còn nhiều
            float lost = startBravery >= 0f ? Mathf.Clamp01(startBravery - Bravery) : 0f;
            float threshold = data.surrenderHealthRatio + lost * data.moraleSurrenderBonus;

            if ((ratio <= threshold || Bravery <= data.breakBravery) && Bravery < data.surrenderBraveryLimit)
            {
                SetState(NpcState.Surrender);
                return;
            }
        }

        if (pendingReaction) { pendingReaction = false; React(); }

        // Nạp đạn
        if (reloadTimer > 0f)
        {
            reloadTimer -= dt;
            if (reloadTimer <= 0f && data.weapon != null) Ammo = Mathf.Max(0, data.weapon.clipSize);
        }

        switch (State)
        {
            case NpcState.Idle:      TickIdle(dt); break;
            case NpcState.Talking:   TickTalking(); break;
            case NpcState.Fleeing:   TickFleeing(dt); break;
            case NpcState.Aggro:     TickAggro(dt); break;
            case NpcState.Surrender: Stop(); break;
        }
    }

    //  Idle: đi dạo 
    private void TickIdle(float dt)
    {
        if (WeaponDrawn && stateTimer > 2f) WeaponDrawn = false;

        // Tội phạm hay phá hoại có thể nhắm building
        if (IsCriminal && data.targetBuildings && data.weapon != null && vandalTimer <= 0f)
        {
            vandalTimer = 5f;
            Building b = Building.FindNearestTarget(rb.position, 40f);
            if (b != null && Random.value < 0.35f)
            {
                StartAggro(b.GetComponent<HealthSystem>());
                return;
            }
        }

        if (!hasDest)
        {
            Stop();
            wanderWait -= dt;
            if (wanderWait <= 0f && PickWanderDestination(out dest))
            {
                hasDest = true;
                wanderWait = Random.Range(data.wanderWait.x, data.wanderWait.y);
            }
            return;
        }

        MoveToward(dest, data.speed, 0.4f);
        if (Vector2.Distance(rb.position, dest) <= 0.5f) hasDest = false;
    }

    //  Talking: đứng yên cho tới khi thẩm vấn xong 
    private void TickTalking()
    {
        Stop();
        if (talker == null || talker.fallen ||
            Vector2.Distance(talker.transform.position, rb.position) > interactRange * 3f)
        {
            EndTalking("");
            return;
        }
        AimPos = talker.transform.position;
    }

    //  Fleeing 
    private void TickFleeing(float dt)
    {
        repathTimer -= dt;
        bool reached = hasDest && Vector2.Distance(rb.position, dest) < 1f;
        if (!hasDest || reached || (!fleeingToNode && repathTimer <= 0f))
        {
            repathTimer = 1.5f;
            fleeingToNode = false;

            // Ưu tiên chạy tới node xa mối đe doạ (NpcSpawner.Instance.nodes)
            NpcSpawner spawner = NpcSpawner.Instance;
            Transform node = (spawner != null && spawner.HasNodes)
                ? spawner.PickFleeNode(rb.position, threatPos, data.fleeDistance * 1.5f, lastNode)
                : null;

            if (node != null)
            {
                lastNode = node;
                fleeingToNode = true;
                SnapToNavMesh(node.position, out dest);
                hasDest = true;
            }
            else
            {
                // Không có node phù hợp: chạy ngược hướng mối đe doạ như cũ
                Vector2 away = (rb.position - threatPos);
                if (away.sqrMagnitude < 0.01f) away = Random.insideUnitCircle;
                Vector2 want = rb.position + away.normalized * data.fleeDistance + Random.insideUnitCircle * 3f;
                hasDest = TryRandomPoint(want, 3f, out dest);
            }
        }

        MoveToward(dest, data.runSpeed, 0.5f);

        if (stateTimer >= data.fleeDuration &&
            Vector2.Distance(rb.position, threatPos) >= data.fleeDistance * 0.75f)
            SetState(NpcState.Idle);
    }

    //  Aggro: truy sát mục tiêu, mất dấu sau một lúc 
    private void TickAggro(float dt)
    {
        if (aggroTarget == null || aggroTarget.CurrentHealth <= 0f) { SetState(NpcState.Idle); return; }

        Vector2 tp = aggroTarget.transform.position;
        float dist = Vector2.Distance(rb.position, tp);
        bool los = !Physics2D.Linecast(rb.position, tp, obstacleMask);

        AimPos = tp;

        if (los && dist <= data.attackRange)
        {
            Stop();
            if (attackTimer <= 0f && stunTimer <= 0f) Attack(tp);
        }
        else
        {
            MoveToward(tp, data.runSpeed, data.attackRange * 0.5f);
        }

        if (!los || dist > data.loseSightRange) lostTimer += dt; else lostTimer = 0f;
        if (lostTimer >= data.aggroLoseTime)
        {
            aggroTarget = null;
            SetState(NpcState.Idle);
        }
    }

    //  Down: nằm im, nhân chứng trừ uy tín 
    private void TickDown(float dt)
    {
        Stop();
        witnessTimer -= dt;
        if (witnessTimer > 0f) return;

        var cfg = ReputationSystem.Config;
        witnessTimer = cfg.witnessInterval;

        if (IsPoliceNear(cfg.policeSafeRadius)) return;
        if (!HasWitness(cfg.witnessRadius)) return;

        ReputationSystem.Add(-cfg.witnessPenalty, "Someone saw an injured citizen");
    }

    private bool IsPoliceNear(float radius)
    {
        if (Game.g_players == null) return false;
        foreach (Transform t in Game.g_players.transform)
        {
            Player p = t.GetComponent<Player>();
            if (p != null && !p.fallen && Vector2.Distance(p.transform.position, rb.position) <= radius) return true;
        }
        return false;
    }

    private bool HasWitness(float radius)
    {
        foreach (Npc n in All)
        {
            if (n == null || n == this) continue;
            if (n.State == NpcState.Down || n.State == NpcState.Surrender) continue;
            if (Vector2.Distance(n.rb.position, rb.position) > radius) continue;
            if (Physics2D.Linecast(n.rb.position, rb.position, obstacleMask)) continue;
            return true;
        }
        return false;
    }

    // Chuyển state 
    private void SetState(NpcState s)
    {
        if (State == s) return;
        NpcState old = State;

        if (old == NpcState.Talking && talker != null)
        {
            talker.Rpc_InterrogationMessage("", true);
            talker = null;
        }

        State = s;
        stateTimer = 0f;
        hasDest = false;
        lostTimer = 0f;
        Stop();

        if (s != NpcState.Aggro) { aggroTarget = null; TargetsBuilding = false; }
        if (s != NpcState.Aggro) WeaponDrawn = false;

        if (s == NpcState.Down) OnEnterDown();
    }

    private void OnEnterDown()
    {
        var cfg = ReputationSystem.Config;
        HealthSystem by = health.LastAttacker;
        bool byPlayers = by != null && by.Faction.Overlaps(TargetMask.Player);

        // Dân thường bị đội hạ gục → mất uy tín. Tội phạm nguy hiểm bị hạ → được điểm.
        if (byPlayers)
        {
            if (!IsCriminal) ReputationSystem.Add(-data.downPenalty, "Civilian down", by);
            else if (data.isDangerous && data.dangerReputation != 0)
                ReputationSystem.Add(data.dangerReputation, "Dangerous criminal down", by);
        }

        // Loot giống enemy
        if (data.dropLootOnDown && !lootDropped && data.Loot != null && data.Loot.Count > 0)
        {
            lootDropped = true;
            LootPackage pack = PickLoot();
            if (pack != null)
                foreach (ItemInstance item in pack.Items)
                    GameManager.SpawnItem(item, transform.position, transform.rotation);
        }

        // Nhân chứng xung quanh hoảng sợ
        AlertNearby(rb.position, rb.position, cfg.witnessRadius, this);
        witnessTimer = 0f;
    }

    private LootPackage PickLoot()
    {
        int total = 0;
        foreach (var e in data.Loot) total += e.weight;
        if (total <= 0) return null;
        int r = Random.Range(0, total), cur = 0;
        foreach (var e in data.Loot) { cur += e.weight; if (r < cur) return e.item; }
        return null;
    }

    // Phản ứng khi bị đánh
    private void OnDamaged(HealthSystem victim, DamageInfo info)
    {
        if (State == NpcState.Down || State == NpcState.Surrender) return;
        if (info.attacker == null) return;

        if (!IsCriminal && info.attackerFaction.Overlaps(TargetMask.Player))
            ReputationSystem.Add(-data.hitPenalty, "Hit a civilian", info.attacker);

        // Vũ khí làm giảm độ gan dạ → dễ đầu hàng/bỏ chạy hơn
        if (startBravery < 0f) startBravery = Bravery;
        if (info.moraleDamage > 0f) Bravery = Mathf.Clamp01(Bravery - info.moraleDamage);

        reactionAttacker = info.attacker;
        reactionAggro = info.aggro;
        reactionFrom = info.attacker.transform.position;
        pendingReaction = true;

        // Người xung quanh thấy có người bị bắn → bỏ chạy
        AlertNearby(rb.position, reactionFrom, ReputationSystem.Config.witnessRadius, this);
    }

    private void React()
    {
        if (State == NpcState.Aggro)
        {
            if (reactionAttacker != null && reactionAttacker != aggroTarget && Random.value < 0.5f)
                aggroTarget = reactionAttacker;
            return;
        }

        if (State == NpcState.Talking) EndTalking("");

        // aggro của đòn đánh (vũ khí × class) nhân vào xác suất dám đánh trả
        bool fights = data.weapon != null && reactionAttacker != null
                      && Random.value < Mathf.Clamp01(Bravery * reactionAggro);
        if (fights) StartAggro(reactionAttacker);
        else Flee(reactionFrom);
    }

    private void StartAggro(HealthSystem target)
    {
        if (target == null) return;
        aggroTarget = target;
        SetState(NpcState.Aggro);
        aggroTarget = target;
        TargetsBuilding = target.GetComponent<Building>() != null;
        WeaponDrawn = data.weapon != null;
    }

    public void Flee(Vector2 from)
    {
        if (!Object.HasStateAuthority) return;
        if (State == NpcState.Down || State == NpcState.Surrender || State == NpcState.Aggro) return;
        if (State == NpcState.Talking) EndTalking("");
        threatPos = from;
        SetState(NpcState.Fleeing);
    }

    /// <summary>Host: NPC quanh `origin` thấy chuyện xảy ra thì chạy khỏi `threat`.</summary>
    public static void AlertNearby(Vector2 origin, Vector2 threat, float radius, Npc except)
    {
        foreach (Npc n in All.ToArray())
        {
            if (n == null || n == except) continue;
            if (Vector2.Distance(n.rb.position, origin) > radius) continue;
            if (n.IsCriminal && n.Bravery > 0.7f) continue;
            n.Flee(threat);
        }
    }

    // (main hand cố định)
    private void Attack(Vector2 aim)
    {
        Item item = data.weapon;
        if (item == null || aggroTarget == null) return;

        // Override target: chỉ đánh nhóm của mục tiêu đang truy sát, không ảnh hưởng nhóm khác
        int mask = (int)aggroTarget.Faction;
        Vector2 pos = rb.position;
        Vector2 dir = (aim - pos).normalized;
        float look = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg;

        if (item.canShoot && item.projectile != null)
        {
            if (item.clipSize > 0 && Ammo <= 0)
            {
                if (reloadTimer <= 0f) reloadTimer = Mathf.Max(0.5f, item.reload);
                return;
            }
            for (int i = 0; i < Mathf.Max(1, item.fireAmount); i++)
                Rpc_Shoot(pos + dir * 0.6f, look + Random.Range(-item.spread, item.spread), mask);
            if (item.clipSize > 0) Ammo--;
        }
        else if (item.canMelee && item.hitbox != null)
        {
            Rpc_Melee(pos + dir * 0.4f, look, mask);
        }

        attackTimer = Mathf.Max(0.15f, item.cooldown);
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    private void Rpc_Shoot(Vector3 pos, float look, int mask)
    {
        Item item = data != null ? data.weapon : null;
        if (item == null || item.projectile == null) return;

        GameManager.SummonProjectile(gameObject, pos, Quaternion.Euler(0, 0, look),
            new ProjectileData(item.bulletSpeed, item.damage, item.knockBack, item.knockBack_Duration,
                               item.bulletLifetime, item.effects, item.projectileDat, (TargetMask)mask, transform)
            { lockTargets = true },
            item.projectile);
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    private void Rpc_Melee(Vector3 pos, float look, int mask)
    {
        Item item = data != null ? data.weapon : null;
        if (item == null || item.hitbox == null) return;

        GameManager.SummonAttackArea(pos, Quaternion.Euler(0, 0, look),
            new AreaInstance(item.damage, item.knockBack, item.knockBack_Duration, item.effects,
                             item.hitbox, (TargetMask)mask, item.hitboxData, transform)
            { lockTargets = true },
            transform);
    }

    private void BuildWeaponModel()
    {
        if (weaponBuilt || handItem == null || data == null || data.weapon == null || data.weapon.model == null) return;
        weaponBuilt = true;
        foreach (Transform c in handItem) Destroy(c.gameObject);
        Instantiate(data.weapon.model, handItem);
    }

    // Di chuyển (NavMesh dò đường, rb di chuyển)
    private void Stop() { if (rb != null) rb.linearVelocity = Vector2.zero; }

    private void MoveToward(Vector2 target, float speed, float stopDistance)
    {
        if (stunTimer > 0f) { rb.linearVelocity *= 0.9f; return; }

        float remaining = Vector2.Distance(rb.position, target);
        if (remaining <= stopDistance) { Stop(); return; }

        Vector2 next = target;
        if (agent.enabled && agent.isOnNavMesh)
        {
            repathTimer -= Runner.DeltaTime;
            if (!agent.hasPath || repathTimer <= 0f)
            {
                agent.SetDestination(target);
                repathTimer = 0.4f;
            }
            Vector2 steer = agent.steeringTarget;
            if ((steer - rb.position).sqrMagnitude > 0.0001f) next = steer;
        }

        rb.linearVelocity = (next - rb.position).normalized * speed;
    }

    /// <summary>Điểm đến khi đi dạo: node gần trong bán kính wander (hoặc node gần nhất), không có node thì điểm ngẫu nhiên.</summary>
    private bool PickWanderDestination(out Vector2 result)
    {
        NpcSpawner spawner = NpcSpawner.Instance;
        if (spawner != null && spawner.HasNodes)
        {
            Transform node = spawner.PickWanderNode(rb.position, data.wanderRadius, lastNode);
            if (node != null)
            {
                lastNode = node;
                SnapToNavMesh(node.position, out result);
                return true;
            }
        }
        return TryRandomPoint(rb.position, data.wanderRadius, out result);
    }

    private static bool SnapToNavMesh(Vector3 p, out Vector2 result)
    {
        if (NavMesh.SamplePosition(new Vector3(p.x, p.y, 0f), out NavMeshHit hit, 2f, NavMesh.AllAreas))
        {
            result = hit.position;
            return true;
        }
        result = p;
        return false;
    }

    private bool TryRandomPoint(Vector2 center, float radius, out Vector2 result)
    {
        for (int i = 0; i < 6; i++)
        {
            Vector2 p = center + Random.insideUnitCircle * radius;
            if (NavMesh.SamplePosition(new Vector3(p.x, p.y, 0f), out NavMeshHit hit, 2f, NavMesh.AllAreas))
            {
                result = hit.position;
                return true;
            }
        }
        result = center;
        return false;
    }

    public void Stunned(float duration)
    {
        if (!Object.HasStateAuthority || duration <= 0f) return;
        stunTimer = Mathf.Max(stunTimer, duration);
    }

    // Mang NPC (Surrender / Down)
    private void TickCarried()
    {
        if (carrierPlayer == null && Runner.TryFindObject(CarrierId, out NetworkObject no))
            carrierPlayer = no.GetComponent<Player>();

        if (carrierPlayer == null || carrierPlayer.fallen || carrierPlayer.Object == null)
        {
            Drop(carrierPlayer, false);
            return;
        }

        Vector2 p = (Vector2)carrierPlayer.transform.position + carriedOffset;
        rb.position = p;
        transform.position = new Vector3(p.x, p.y, transform.position.z);
        rb.linearVelocity = Vector2.zero;
    }

    private void PickUp(Player player)
    {
        carrierPlayer = player;
        CarrierId = player.Object.Id;
        player.IsCarrying = true;
        rb.simulated = false;
    }

    private void Drop(Player player, bool tryDeliver)
    {
        Player p = player != null ? player : carrierPlayer;
        CarrierId = default;
        carrierPlayer = null;
        rb.simulated = true;
        if (p != null && p.Object != null) p.IsCarrying = false;

        if (tryDeliver && p != null)
        {
            DropOffZone zone = DropOffZone.Find(rb.position);
            if (zone != null) Deliver(zone.zone, p);
        }
    }

    private void Deliver(DropOffZone.ZoneType zone, Player by)
    {
        if (zone == DropOffZone.ZoneType.PoliceStation)
        {
            if (IsCriminal)
            {
                ReputationSystem.Add(data.arrestReputation, "Arrested " + DisplayName, by);
                by.Rpc_Toast($"{DisplayName} arrested. +{data.arrestReputation} reputation.");
                Runner.Despawn(Object);
            }
            else
            {
                by.Rpc_Toast("Only criminals are taken to the police station.");
            }
        }
        else // Infirmary
        {
            if (State == NpcState.Down && !IsCriminal)
            {
                ReputationSystem.Add(data.rescueReputation, "Rescued " + DisplayName, by);
                health.SetHealth((int)(health.MaxHealth * 0.5f));
                SetState(NpcState.Idle);
                by.Rpc_Toast($"{DisplayName} is being treated. +{data.rescueReputation} reputation.");
            }
            else if (State == NpcState.Down && IsCriminal)
            {
                health.SetHealth((int)(health.MaxHealth * 0.3f));
                SetState(NpcState.Surrender);
                by.Rpc_Toast($"{DisplayName} treated — no reputation for criminals. Take them to the police station.");
            }
            else
            {
                by.Rpc_Toast("They don't need treatment.");
            }
        }
    }

    // Thẩm vấn
    private string Pick(string[] lines, string fallback) =>
        lines != null && lines.Length > 0 ? lines[Random.Range(0, lines.Length)] : fallback;

    private void Say(Player p, string text, bool end = false) { if (p != null) p.Rpc_InterrogationMessage(text, end); }

    private void StartTalking(Player p)
    {
        if (TryGetComponent<PoliceSimulation.Interrogation.Integration.NpcInterrogationAdapter>(out var adapter) &&
            adapter.ShouldUseLlm())
        {
            talker = p;
            SetState(NpcState.Talking);
            talker = p;
            if (!adapter.TryBeginSession(p, out string busyReason))
            {
                talker = null;
                SetState(NpcState.Idle);
                if (!string.IsNullOrEmpty(busyReason)) p.Rpc_Toast(busyReason);
            }
            return;
        }

        talker = p;
        SetState(NpcState.Talking);
        talker = p; // SetState từ state cũ không đụng talker mới
        p.Rpc_OpenInterrogation(Object.Id, DisplayName);
    }

    private void EndTalking(string finalText)
    {
        Player p = talker;
        talker = null;
        if (TryGetComponent<PoliceSimulation.Interrogation.Integration.NpcInterrogationAdapter>(out var adapter) &&
            adapter.ShouldUseLlm())
        {
            adapter.EndSessionFromLifecycle(finalText);
        }
        else if (p != null)
        {
            Say(p, finalText, true);
        }
        if (State == NpcState.Talking) SetState(NpcState.Idle);
    }

    public void EndLlmInterrogation()
    {
        if (Object.HasStateAuthority && State == NpcState.Talking)
            EndTalking(string.Empty);
    }

    public void HandleInterrogationChoice(Player p, int choice)
    {
        if (State != NpcState.Talking || p != talker) return;
        if (TryGetComponent<PoliceSimulation.Interrogation.Integration.NpcInterrogationAdapter>(out var adapter) &&
            adapter.ShouldUseLlm()) return;

        switch (choice)
        {
            case 0: // Hỏi về tội
                if (!IsCriminal) { Say(p, Pick(data.denyLines, "I haven't done anything wrong.")); break; }
                float chance = Mathf.Clamp01(data.revealChance + (Guilt / (float)Mathf.Max(1, data.guiltThreshold)) * 0.5f);
                if (Random.value < chance) Confess(p);
                else Say(p, Pick(data.denyLines, "I don't know what you mean."));
                break;

            case 1: // Đối chất bằng vật chứng
                if (!IsCriminal) { Say(p, "You've got the wrong person."); break; }
                if (Guilt >= data.guiltThreshold) Confess(p);
                else Say(p, "That doesn't prove anything.");
                break;

            case 2: // Yêu cầu đầu hàng / đe doạ
                if (IsCriminal)
                {
                    if (Random.value > Bravery) { Say(p, "Okay, okay, I give up!", true); SetState(NpcState.Surrender); }
                    else { Say(p, "You'll regret this!", true); StartAggro(p.health); }
                }
                else
                {
                    Say(p, Pick(data.refuseLines, "Leave me alone!"), true);
                    ReputationSystem.Add(-ReputationSystem.Config.civilianThreatPenalty, "Threatened a civilian", p);
                    Flee(p.transform.position);
                }
                break;

            default:
                EndTalking("Conversation ended.");
                break;
        }
    }

    // Lộ tội: gan thì đánh trả, nhát thì bỏ chạy hoặc đầu hàng
    private void Confess(Player p)
    {
        Say(p, Pick(data.confessLines, "...Alright. I did it."), true);

        float r = Random.value;
        float aggroChance = Bravery * data.aggroOnConfess;
        if (data.weapon != null && r < aggroChance)
        {
            StartAggro(p.health);
        }
        else if (Random.value < data.fleeChanceOnConfess)
        {
            threatPos = p.transform.position;
            SetState(NpcState.Fleeing);
        }
        else
        {
            SetState(NpcState.Surrender);
        }
    }

    // Admin / test (host)
    private void EnsureAlive()
    {
        if (health.CurrentHealth <= 0f) health.SetHealth((int)(health.MaxHealth * 0.5f));
    }

    public void AdminForceState(NpcState s, Player caller)
    {
        if (!Object.HasStateAuthority || data == null) return;
        if (CarrierId.IsValid) Drop(null, false);

        switch (s)
        {
            case NpcState.Idle:
                EnsureAlive();
                SetState(NpcState.Idle);
                break;
            case NpcState.Fleeing:
                EnsureAlive();
                threatPos = caller != null ? (Vector2)caller.transform.position : rb.position;
                SetState(NpcState.Fleeing);
                break;
            case NpcState.Aggro:
                EnsureAlive();
                if (caller != null) StartAggro(caller.health);
                break;
            case NpcState.Surrender:
                EnsureAlive();
                SetState(NpcState.Surrender);
                break;
            case NpcState.Down:
                health.SetHealth(0);   // vòng lặp host sẽ chuyển sang Down (loot, nhân chứng...)
                break;
        }
    }

    public void AdminSetBravery(float v)
    {
        if (!Object.HasStateAuthority) return;
        Bravery = Mathf.Clamp01(v);
        startBravery = Bravery;
    }

    public void AdminMoraleDamage(float v)
    {
        if (!Object.HasStateAuthority) return;
        if (startBravery < 0f) startBravery = Bravery;
        Bravery = Mathf.Clamp01(Bravery - v);
    }

    // IInteractable
    public NetworkId InteractId => Object.Id;
    public Transform InteractPoint => transform;
    public float InteractRange => interactRange;

    public bool CanInteract(Player player, InteractAction action)
    {
        if (data == null || player == null) return false;

        if (action == InteractAction.Primary)
            return State == NpcState.Idle && !CarrierId.IsValid;

        // Carry: chỉ Surrender/Down; đang bị mang thì chỉ người mang mới thả được
        bool carryable = State == NpcState.Surrender || State == NpcState.Down;
        if (!carryable) return false;
        if (CarrierId.IsValid) return player.Object != null && CarrierId == player.Object.Id;
        return !player.IsCarrying;
    }

    public string GetPrompt(Player player)
    {
        string kp = InteractionSystem.KeyPrimary.ToString(), kc = InteractionSystem.KeyCarry.ToString();
        switch (State)
        {
            case NpcState.Idle:      return $"[{kp}] Interrogate {DisplayName}";
            case NpcState.Surrender: return CarrierId.IsValid ? $"[{kc}] Drop {DisplayName}" : $"{DisplayName} surrenders — [{kc}] Pick up";
            case NpcState.Down:      return CarrierId.IsValid ? $"[{kc}] Drop {DisplayName}" : $"{DisplayName} is down — [{kc}] Pick up";
            default:                 return null;
        }
    }

    public void Interact(Player player, InteractAction action)
    {
        if (!Object.HasStateAuthority) return;

        if (action == InteractAction.Primary)
        {
            if (State == NpcState.Idle) StartTalking(player);
            return;
        }

        if (CarrierId.IsValid)
        {
            if (carrierPlayer == player) Drop(player, true);
        }
        else if (!player.IsCarrying)
        {
            PickUp(player);
        }
    }

    // Hiển thị (mọi máy)
    private bool Lying => State == NpcState.Surrender || State == NpcState.Down;

    private void LateUpdate()
    {
        if (data == null || model == null) return;

        Vector2 pos = transform.position;
        float dt = Time.deltaTime;

        if (!visualInit) { lastVisualPos = pos; visualInit = true; }
        if (dt > 0.0001f)
        {
            Vector2 raw = (pos - lastVisualPos) / dt;
            visualVel = Vector2.Lerp(visualVel, raw, 1f - Mathf.Exp(-20f * dt));
        }
        lastVisualPos = pos;

        // Nằm xuống giống player khi Surrender/Down
        if (Lying)
        {
            model.localRotation = Quaternion.Euler(0f, 0f, 90f);
            if (mainHand != null) mainHand.gameObject.SetActive(false);
            return;
        }
        model.localRotation = Quaternion.identity;

        // Chân
        bool moving = visualVel.magnitude > 0.2f;
        if (moving)
        {
            legProgress += visualVel.magnitude * (visualVel.x < 0 ? -1f : 1f) * 2f * dt;
            legLSwing = Mathf.MoveTowards(legLSwing, 60 * Mathf.Cos(legProgress), dt * 1000);
            legRSwing = Mathf.MoveTowards(legRSwing, 60 * Mathf.Cos(legProgress + Mathf.PI), dt * 1000);
        }
        else
        {
            legLSwing = Mathf.MoveTowards(legLSwing, 0, dt * 250);
            legRSwing = Mathf.MoveTowards(legRSwing, 0, dt * 250);
        }
        if (legL != null) legL.localRotation = Quaternion.Euler(0, 0, legLSwing);
        if (legR != null) legR.localRotation = Quaternion.Euler(0, 0, legRSwing);

        bool armed = WeaponDrawn && data.weapon != null;

        // Hướng nhìn: về phía mục tiêu khi cầm vũ khí, ngược lại theo hướng đi (đứng yên thì giữ hướng cũ)
        if (armed) facingRight = AimPos.x >= pos.x;
        else if (Mathf.Abs(visualVel.x) > 0.05f) facingRight = visualVel.x > 0f;

        Vector3 scale = model.localScale;
        scale.x = facingRight ? Mathf.Abs(scale.x) : -Mathf.Abs(scale.x);
        model.localScale = scale;

        // Main hand luôn bám theo một hướng như tay của Player: nhắm về AimPos khi rút vũ khí,
        // ngược lại theo hướng đi / hướng nhìn. Chỉ vũ khí (Item) mới ẩn khi không bị đe doạ.
        if (mainHand != null)
        {
            if (!mainHand.gameObject.activeSelf) mainHand.gameObject.SetActive(true);
            if (handItem != null && handItem.gameObject.activeSelf != armed) handItem.gameObject.SetActive(armed);

            Vector2 dir;
            if (armed) dir = AimPos - pos;
            else if (visualVel.sqrMagnitude > 0.04f) dir = visualVel;
            else dir = facingRight ? Vector2.right : Vector2.left;

            if (dir.sqrMagnitude > 0.0001f) handDir = dir.normalized;

            float angle = Mathf.Atan2(handDir.y, handDir.x) * Mathf.Rad2Deg;
            mainHand.rotation = Quaternion.Lerp(mainHand.rotation, Quaternion.Euler(0, 0, angle),
                                                1f - Mathf.Exp(-14f * dt));
            mainHand.position = (Vector2)model.position + handDir * handRadius;

            Vector3 hs = mainHand.localScale;
            hs.y = handDir.x >= 0f ? Mathf.Abs(hs.y) : -Mathf.Abs(hs.y);
            mainHand.localScale = hs;
        }
    }
}
