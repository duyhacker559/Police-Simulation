using Fusion;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.UI;
using TMPro;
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
public class Npc : NetworkBehaviour, IInteractable, IStunnable, IPromptSource
{
    public static readonly List<Npc> All = new List<Npc>();

    /// <summary>Host: bắn khi một tội phạm được nộp ở đồn cảnh sát (trước khi NPC bị despawn). MinorCaseSystem dùng để đếm tiến độ.</summary>
    public static event System.Action<Npc, Player> Arrested;

    /// <summary>Host: bắn khi mở hội thoại với một NPC để AI Bridge kiểm tra và đồng bộ state về client.</summary>
    public static event System.Action<Npc, Player> InterrogationStarted;

    /// <summary>Host: hook async xử lý lượt thẩm vấn AI. Trả về true nếu bridge đảm nhận trả lời async.</summary>
    public static System.Func<Npc, Player, string, string, int, bool> AsyncAiTurnHandler;

    public string InterrogationProfileId =>
        !string.IsNullOrWhiteSpace(data?.interrogationProfileId) ? data.interrogationProfileId.Trim() : NpcID.ToString();

    public bool IsTalkingTo(Player p) => State == NpcState.Talking && talker == p;

    public void SayToTalker(Player p, string text, bool end = false)
    {
        if (State == NpcState.Talking && talker == p) Say(p, text, end);
    }

    public void TriggerSurrenderFromInterrogation()
    {
        if (Object.HasStateAuthority) SetState(NpcState.Surrender);
    }

    public void TriggerAggroFromInterrogation(Player p)
    {
        if (Object.HasStateAuthority && p != null) StartAggro(p.health);
    }

    public void SetCustomName(string customName)
    {
        if (Object != null && Object.HasStateAuthority && !string.IsNullOrWhiteSpace(customName))
        {
            NpcName = customName.Length > 30 ? customName.Substring(0, 30) : customName;
        }
    }

    public NpcData data;
    public LayerMask obstacleMask;       // tường/vật cản chắn tầm nhìn

    [Tooltip("Số càng lớn → chân bước càng chậm so với tốc độ di chuyển (trước đây nằm trong NpcData)")]
    public float feetStep = 2f;

    [Header("Đi dạo (chọn hướng ngẫu nhiên + CircleCast tới barrier)")]
    [Tooltip("Layer barrier chặn đường đi dạo. Trống = dùng obstacleMask")]
    public LayerMask wanderBarrierMask;
    [Tooltip("Bán kính CircleCast ≈ nửa bề rộng NPC")]
    public float wanderProbeRadius = 0.35f;
    [Tooltip("Quãng đi dạo tối thiểu (hướng bị barrier chặn gần hơn mức này thì bỏ, chọn hướng khác)")]
    public float wanderMinDistance = 3f;
    [Tooltip("Số hướng ngẫu nhiên thử mỗi lần chọn điểm; chọn điểm xa NPC khác nhất")]
    [Min(1)] public int wanderAttempts = 8;
    [Tooltip("Điểm cách mọi NPC khác (và điểm đến của họ) từ mức này trở lên thì nhận luôn")]
    public float wanderSpacing = 4f;
    public float interactRange = 2f;

    [Header("On-top display (cấu trúc giống Player.onTopDisplay)")]
    [Tooltip("Con: NameTag (TMP), HealthBar (Slider), và canvas gợi ý 'Prompt' (Image fill; con 'Des' = mô tả, con 'Input' = tên phím). Bỏ trống = tự tìm object con tên 'onTopDisplay'.")]
    public Transform onTopDisplay;
    [Tooltip("Phím tương tác duy nhất: chat / nhấc / thả tuỳ trạng thái NPC")]
    public KeyCode interactKey = KeyCode.E;
    [Tooltip("Giữ phím bao lâu (giây) để mở chat; 0 = bấm một lần")]
    public float chatHoldTime = 0f;
    [Tooltip("Giữ phím bao lâu (giây) để nhấc / thả NPC")]
    public float carryHoldTime = 0.8f;
    [Tooltip("Phím ép NPC đầu hàng (bắt giữ) — khác interactKey vì NPC Idle đã dùng interactKey để chat")]
    public KeyCode detainKey = KeyCode.Q;
    [Tooltip("Giữ phím bao lâu (giây) để ép NPC đầu hàng")]
    public float detainHoldTime = 1.2f;
    public float handRadius = 0.5f;

    [Header("Rig dùng chung (1 prefab cho mọi NpcData — skin theo NpcData, giống Player)")]
    [Tooltip("Animator Body + tay (Override Controller) + ItemR/ItemL. Có component này và Animator Body thì NPC dùng Animator thay cho chân/tay code cũ. Trống = tự tìm trong con")]
    [SerializeField] private CharacterAnimDriver rig;
    [Tooltip("Transform bị lật scale.x theo hướng nhìn (body, chân, skin) — giống ô 'Model' của Player (Render/Model). Hand KHÔNG nằm dưới đây. Trống = tự tìm con tên 'Model'")]
    [SerializeField] private Transform modelRoot;
    [Tooltip("Slot skin (SpriteRenderer). Trống = tự tìm theo tên Head / Hair / Body")]
    [SerializeField] private Transform skinHead;   // chỉ để tắt Head sprite (body đã có đầu)
    [SerializeField] private Transform skinHair;
    [SerializeField] private Transform skinBody;
    [SerializeField] private Transform skinLegL;
    [SerializeField] private Transform skinLegR;
    [SerializeField] private Transform skinHandL;
    [SerializeField] private Transform skinHandR;
    [Tooltip("Gốc xoay tay theo hướng nhắm (như Render/Hand của Player). Trống = tìm con tên 'Main'")]
    [SerializeField] private Transform aimRoot;

    [Header("Carry offset (khi bị player mang) — so với vị trí người mang")]
    [Tooltip("Offset khi NPC đang Surrender. X lấy theo hướng người mang nhìn sang phải")]
    [UnityEngine.Serialization.FormerlySerializedAs("carriedOffset")]
    public Vector2 carriedOffsetSurrender = new Vector2(0.3f, 0.2f);
    [Tooltip("Offset khi NPC đang Down (nằm gục)")]
    public Vector2 carriedOffsetDown = new Vector2(0.3f, 0.2f);
    [Tooltip("Đảo dấu X của offset (và lật model NPC) khi người mang nhìn sang trái")]
    public bool mirrorCarryOffset = true;

    //  State được replicate 
    [Networked] public NetworkString<_32> NpcID { get; set; }
    [Networked] public NpcState State { get; set; }
    [Networked] public NetworkBool IsCriminal { get; set; }
    /// <summary>Đang aggro với một Building (đồng bộ để mọi máy tính cùng một faction).</summary>
    [Networked] public NetworkBool TargetsBuilding { get; set; }
    [Networked] public float Bravery { get; set; }
    [Networked] public int Guilt { get; set; }          // điểm đầu mối đã thu thập (đủ detectThreshold là bị phát hiện)
    [Networked] public NetworkString<_32> NpcName { get; set; }   // tên 2 chữ duy nhất, vd "Lee Brown"
    // Ngoại hình (host gán trong NpcSpawner.AssignIdentity, replicate để mọi máy vẽ giống nhau). -1 = giữ sprite prefab
    [Networked] public int Gender { get; set; }        // NpcGender
    [Networked] public int OutfitIndex { get; set; }   // NpcGenderProfile.outfits (body + tay)
    [Networked] public int LegIndex { get; set; }
    [Networked] public int HairIndex { get; set; }
    [Networked] public int Ammo { get; set; }
    [Networked] public NetworkBool WeaponDrawn { get; set; }
    /// <summary>Hướng nhắm LOCAL của NPC (vector chuẩn hoá từ NPC tới mục tiêu, không phải toạ độ thế giới) — mọi máy xoay tay theo hướng này.</summary>
    [Networked] public Vector2 AimDir { get; set; }
    [Networked] public NetworkId CarrierId { get; set; }
    /// <summary>true = NPC đang đầu hàng do người chơi ÉP (không tự đầu hàng). Hết đầu hàng khi bị thả ngoài vùng drop off.</summary>
    [Networked] public NetworkBool ForcedSurrender { get; set; }
    [Networked] public NetworkBool CarriedFacingRight { get; set; }   // người mang đang nhìn sang phải (để mọi máy lật NPC đúng hướng)
    [Networked] public NetworkBool IsStunned { get; set; }   // để mọi máy phát anim Stunned

    //  Host-only 
    /// <summary>Hệ số máu thêm lúc spawn (host đặt NGAY SAU khi spawn, trước Start). MajorCaseSystem dùng để trùm / tay sai trâu hơn theo loop, không đụng NpcData dùng chung.</summary>
    public float HealthScale = 1f;
    public int ZoneIndex = -1;                               // zone NPC thuộc về (NpcSpawner.zones)

    // Hệ thống đầu mối (host)
    private class ClueState
    {
        public ClueData data;
        public NetworkId worldObject;    // ClueObject ngoài thế giới (không hợp lệ nếu chỉ lấy được qua chat)
    }
    private readonly List<ClueState> clues = new List<ClueState>();
    private int detectThreshold = 100;   // điểm tối thiểu để bị phát hiện
    private int repThreshold;            // uy tín người chơi >= giá trị này thì đầu hàng ngay khi bị phát hiện
    private bool detected;
    private bool pendingCriminal;
    private CriminalPackage pendingPackage;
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
    private Transform mainHand, handItem, legL, legR;
    private Transform model => modelRoot;
    private float wanderTimeout, stuckTimer;

    [Header("Tối ưu hiệu năng")]
    [Tooltip("Animator chỉ cập nhật transform khi NPC nằm trong tầm nhìn camera (CullUpdateTransforms). State machine / animation event vẫn chạy bình thường")]
    [SerializeField] private bool cullOffscreenAnimators = true;
    private float _nextNameRefresh;      // làm tươi tên trên đầu không cần mỗi frame (NetworkString.ToString() cấp phát chuỗi)
    private Vector2 _pathTarget;         // đích đã gửi cho NavMeshAgent lần gần nhất
    private Vector2 stuckPos;
    private Slider healthBar;
    private TMP_Text nameTag;
    private string shownName;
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
        // Hướng đi lấy từ agent.steeringTarget (điểm quẹo của đường đi), không dùng velocity của agent → tính tránh va chạm của agent là phí
        agent.obstacleAvoidanceType = ObstacleAvoidanceType.NoObstacleAvoidance;
        rb.gravityScale = 0;
        rb.freezeRotation = true;

        health.SetFaction(TargetMask.Civilian);

        if (rig == null) rig = GetComponentInChildren<CharacterAnimDriver>(true);
        // Các phần render gán ở CharacterAnimDriver (giống Player); ô riêng trên Npc chỉ là override
        if (rig != null)
        {
            if (modelRoot == null) modelRoot = rig.Model;
            if (skinHead == null) skinHead = rig.Head;
            if (skinHair == null) skinHair = rig.Hair;
            if (skinBody == null) skinBody = rig.Body;
            if (skinLegL == null) skinLegL = rig.LegL;
            if (skinLegR == null) skinLegR = rig.LegR;
            if (skinHandL == null) skinHandL = rig.HandL;
            if (skinHandR == null) skinHandR = rig.HandR;
        }

        if (cullOffscreenAnimators)
            foreach (Animator a in GetComponentsInChildren<Animator>(true))
                a.cullingMode = AnimatorCullingMode.CullUpdateTransforms;

        if (onTopDisplay == null) onTopDisplay = FindChild("onTopDisplay") ?? FindChild("OnTopDisplay");
        if (onTopDisplay != null)
        {
            Transform hb = onTopDisplay.Find("HealthBar");
            if (hb != null) healthBar = hb.GetComponent<Slider>();
            Transform nt = onTopDisplay.Find("NameTag");
            if (nt != null) nameTag = nt.GetComponent<TMP_Text>();
            HideAllPrompts();
        }

        if (modelRoot == null) modelRoot = FindChild("Model");
        mainHand = aimRoot != null ? aimRoot : FindChild("Main");
        if (mainHand != null) handItem = FindChildOf(mainHand, "Item");
        if (model != null) { legL = FindChildOf(model, "LegL"); legR = FindChildOf(model, "LegR"); }
    }

    // Tay giống Player (Hand → Recoil → HandRoot) do CharacterAnimDriver điều khiển
    private bool UseHandRig => rig != null && rig.HasHandRig;

    private Transform FindChild(string n) => FindChildOf(transform, n);
    private static Transform FindChildOf(Transform root, string n)
    {
        foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            if (t != root && t.name == n) return t;
        return null;
    }

    /// <summary>Host gọi trong onBeforeSpawned (GameManager.SpawnNpc).</summary>
    public void InitOnSpawn(string id, bool? criminal, List<string> evidence, CriminalPackage package = null)
    {
        NpcID = id;
        NpcData d = Game.GetNpcData(id);
        if (d == null) return;

        // NPC spawn ra luôn vô tội. Tội phạm do server gán (CriminalSystem), hoặc admin yêu cầu criminal = true.
        // Đầu mối chính do CriminalPackage tạo; `evidence` chỉ giữ lại để EvidenceItem (vật chứng cũ) còn khớp được.
        evidenceIds.Clear();
        if (evidence != null) evidenceIds.AddRange(evidence);
        IsCriminal = false;
        Bravery = Mathf.Clamp01(d.bravery + Random.Range(-d.braveryBonusRange, d.braveryBonusRange));
        Ammo = d.weapon != null ? Mathf.Max(0, d.weapon.clipSize) : 0;

        NpcSpawner.Instance?.AssignIdentity(this);

        if (criminal == true)
        {
            pendingCriminal = true;     // xử lý ở tick đầu tiên, khi object đã spawn xong
            pendingPackage = package != null ? package : (CriminalSystem.Instance != null ? CriminalSystem.Instance.defaultPackage : null);
        }
    }

    public override void Spawned()
    {
        // Gắn vào folder ngay lúc spawn (như ItemObject / ClueObject), không đợi Start()
        transform.SetParent(Game.NpcGroup, true);

        data = Game.GetNpcData(NpcID.ToString());
        if (data == null) { Debug.LogError("[Npc] Unknown NpcID: " + NpcID); return; }

        if (!All.Contains(this)) All.Add(this);
        PromptSystem.Register(this);
        _detainPrompt = new DetainPrompt(this);
        PromptSystem.Register(_detainPrompt);
        ApplySkin();
        // Gợi ý tương tác do PromptSystem lo (vòng sáng dưới chân + dòng phím trên PromptHUD), không qua InteractionSystem chung.
        BuildWeaponModel();

        if (Object.HasStateAuthority) health.Damaged += OnDamaged;
    }

    public override void Despawned(NetworkRunner runner, bool hasState)
    {
        All.Remove(this);
        PromptSystem.Unregister(this);
        if (_detainPrompt != null) { PromptSystem.Unregister(_detainPrompt); _detainPrompt = null; }
        if (health != null) health.Damaged -= OnDamaged;
        if (hasState) RemoveClues(runner);
    }

    private void OnDestroy()
    {
        All.Remove(this);
        PromptSystem.Unregister(this);
        if (_detainPrompt != null) { PromptSystem.Unregister(_detainPrompt); _detainPrompt = null; }
    }

    private void Start()
    {
        if (transform.parent != Game.NpcGroup) transform.SetParent(Game.NpcGroup);
        if (data == null) return;

        agent.speed = data.speed;
        if (Object.HasStateAuthority)
        {
            if (agent.enabled) agent.Warp(transform.position);

            if (!HostMigrationManager.IsResuming)
            {
                // Scale theo LoopCount lúc spawn (NpcData.healthPerLoop / healthPercentPerLoop / armorPerLoop / defensePerLoop)
                int loop = DayNightCycle2D.LoopCount;
                health.SetMaxHealth(Mathf.Max(1, Mathf.RoundToInt(data.ScaledHealth(loop) * HealthScale)));
                health.SetBaseDefense(data.ScaledDefense(loop));
                health.SetBaseArmor(data.ScaledArmor(loop));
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

    public string DisplayName
    {
        get
        {
            string n = NpcName.ToString();
            if (!string.IsNullOrEmpty(n)) return n;
            return data != null ? data.displayName : "NPC";
        }
    }

    // ───────────────────────────── Tội phạm & đầu mối (host) ─────────────────────────────

    /// <summary>Host: biến NPC thành tội phạm theo `pkg` (null = giá trị mặc định) và tạo các đầu mối.</summary>
    public void BecomeCriminal(CriminalPackage pkg)
    {
        if (!Object.HasStateAuthority || data == null) return;

        // Giới hạn thời gian tìm ra tội phạm (giờ trong game)
        deadlinePkg = pkg;
        deadlineLeft = pkg != null && pkg.timeLimitHours > 0f ? pkg.timeLimitHours : -1f;
        if (deadlineLeft > 0f)
            GameManager.Instance.NotifyAll($"New case: {pkg.CaseName}. Find the suspect within {pkg.timeLimitHours:0.#} hours.");

        RemoveClues(Runner);
        IsCriminal = true;
        Guilt = 0;
        detected = false;

        Bravery = Mathf.Clamp01(pkg != null ? pkg.stubbornness : data.bravery);
        startBravery = Bravery;
        detectThreshold = pkg != null ? Mathf.Max(1, pkg.detectionPoints) : 100;
        repThreshold = pkg != null ? pkg.reputationThreshold : 0;

        if (pkg != null && CriminalSystem.Instance != null) CriminalSystem.Instance.SpawnClues(this, pkg);
    }

    /// <summary>Host: true = đứng canh tại HoldAnchor khi Idle (không đi dạo). Dùng cho NPC canh hàng cấm.</summary>
    public bool HoldPosition { get; private set; }
    public Vector2 HoldAnchor { get; private set; }

    public void Hold(Vector2 anchor) { HoldPosition = true; HoldAnchor = anchor; }
    public void Release() { HoldPosition = false; }

    /// <summary>Host (admin): trả NPC về vô tội và xoá đầu mối.</summary>
    public void ClearCriminal()
    {
        if (!Object.HasStateAuthority) return;
        deadlineLeft = -1f; deadlinePkg = null;
        RemoveClues(Runner);
        IsCriminal = false;
        Guilt = 0;
        detected = false;
    }

    public void AdminSetCriminal(bool value)
    {
        if (value) BecomeCriminal(CriminalSystem.Instance != null ? CriminalSystem.Instance.defaultPackage : null);
        else ClearCriminal();
    }

    /// <summary>CriminalSystem gọi sau khi tạo mỗi đầu mối (worldObject không hợp lệ = chỉ lấy được qua chat).</summary>
    public void AddClue(ClueData clue, NetworkId worldObject)
    {
        if (clue != null) clues.Add(new ClueState { data = clue, worldObject = worldObject });
    }

    /// <summary>
    /// Host: người chơi nhặt một item đầu mối (ItemObject). Tìm NPC đang giữ đầu mối đó và cộng điểm. Trả về true nếu khớp.
    /// Chỉ tính một lần: PlayerInventory đánh dấu ItemInstance.clueClaimed nên nhặt lại / bán rồi mua lại không cộng nữa.
    /// </summary>
    public static bool ClaimClueItem(NetworkId itemObject, Player by)
    {
        for (int i = 0; i < All.Count; i++)
        {
            Npc npc = All[i];
            if (npc == null || npc.Object == null || !npc.Object.IsValid || !npc.Object.HasStateAuthority) continue;
            if (npc.clues.Exists(x => x.worldObject == itemObject))
            {
                npc.CollectClue(itemObject, by);
                return true;
            }
        }
        return false;
    }

    // Đồng hồ giới hạn thời gian (host): giờ trong game còn lại, < 0 = không có
    private float deadlineLeft = -1f;
    private CriminalPackage deadlinePkg;

    private void TickDeadline(float dt)
    {
        if (deadlineLeft < 0f || !IsCriminal || CarrierId.IsValid) return;   // đang bị mang đi: tạm dừng

        deadlineLeft -= dt * DayNightCycle2D.timeScale * 24f / Mathf.Max(1f, DayNightCycle2D.DayDuration);
        if (deadlineLeft > 0f) return;

        deadlineLeft = -1f;
        CriminalPackage pkg = deadlinePkg;
        int penalty = pkg != null ? pkg.failReputationPenalty : 0;
        string caseName = pkg != null ? pkg.CaseName : "case";

        if (penalty > 0) ReputationSystem.Add(-penalty, "Case unsolved: " + caseName);
        GameManager.Instance.NotifyAll($"Case unsolved: {caseName}. The suspect got away. -{penalty} reputation.");

        if (pkg == null || pkg.escapeOnTimeout) Runner.Despawn(Object);   // Despawned → RemoveClues: đầu mối còn trên đất biến mất
    }

    /// <summary>ClueObject gọi khi người chơi nhặt đầu mối ngoài thế giới.</summary>
    public void CollectClue(NetworkId worldObject, Player by)
    {
        if (!Object.HasStateAuthority) return;

        ClueState c = clues.Find(x => x.worldObject == worldObject);
        if (c == null) return;

        clues.Remove(c);
        AddClueScore(c.data.points, by);
    }

    public void AddGuilt(int v) { AddClueScore(v, null); }

    // Id vật chứng (EvidenceItem) gắn với NPC này — host-only, truyền qua GameManager.SpawnNpc(..., evidenceIds)
    private readonly List<string> evidenceIds = new List<string>();

    /// <summary>EvidenceItem dùng: NPC này có chứa vật chứng id đó không (host).</summary>
    public bool HasEvidence(string id) => !string.IsNullOrEmpty(id) && evidenceIds.Contains(id);

    private void AddClueScore(int points, Player by)
    {
        if (!Object.HasStateAuthority || points == 0) return;
        Guilt += points;

        if (IsCriminal && !detected && Guilt >= detectThreshold && by != null) OnDetected(by);
    }

    /// <summary>Đủ điểm đầu mối: xoá các đầu mối còn lại, NPC sẵn sàng đầu hàng / chạy / đánh trả.</summary>
    private void OnDetected(Player by)
    {
        detected = true;
        if (deadlinePkg != null && deadlinePkg.deadlineEnd == CriminalPackage.DeadlineEnd.Detected) deadlineLeft = -1f;   // đã tìm ra
        RemoveClues(Runner);

        if (State == NpcState.Down || State == NpcState.Surrender) return;

        // Đang nói chuyện thì đóng hội thoại bằng câu thú nhận
        if (State == NpcState.Talking && talker == by)
            Say(by, Pick(data.confessLines, "...Alright. I did it."), true);

        ReactToDetection(by);
    }

    private void RemoveClues(NetworkRunner runner)
    {
        if (clues.Count == 0) return;

        if (runner != null)
        {
            foreach (ClueState c in clues)
                if (c.worldObject.IsValid && runner.TryFindObject(c.worldObject, out NetworkObject no))
                    runner.Despawn(no);
        }
        clues.Clear();
    }

    // HOST: vòng lặp hành vi
    public override void FixedUpdateNetwork()
    {
        if (!Object.HasStateAuthority || data == null) return;

        if (pendingCriminal)
        {
            pendingCriminal = false;
            BecomeCriminal(pendingPackage);
            pendingPackage = null;
        }

        float dt = Runner.DeltaTime;
        TickDeadline(dt);
        if (Object == null || !Object.IsValid) return;   // vừa trốn thoát (despawn)
        stunTimer -= dt;
        IsStunned = stunTimer > 0f;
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
        if (data != null && data.speed <= 0f) { Stop(); return; }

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

        // NPC canh (Minor Case Contraband): đứng yên quanh điểm canh, không đi dạo; bị đẩy ra xa thì quay lại
        if (HoldPosition)
        {
            hasDest = false;
            if (Vector2.Distance(rb.position, HoldAnchor) > 1.5f) MoveToward(HoldAnchor, data.speed, 0.4f);
            else Stop();
            return;
        }

        if (!hasDest)
        {
            Stop();
            wanderWait -= dt;
            if (wanderWait <= 0f)
            {
                if (!TryAcquireWanderBudget()) return;   // nhường các NPC khác ở tick này, thử lại ở tick sau
                if (PickWanderDestination(out dest))
                {
                    hasDest = true;
                    wanderWait = Random.Range(data.wanderWait.x, data.wanderWait.y);
                    wanderTimeout = Vector2.Distance(rb.position, dest) / Mathf.Max(0.1f, data.speed) * 2f + 3f;
                    stuckTimer = 0f;
                    stuckPos = rb.position;
                }
                else wanderWait = 1f;   // không tìm được điểm hợp lệ: thử lại sau 1s thay vì mỗi frame
            }
            return;
        }

        MoveToward(dest, data.speed, 0.4f);
        wanderTimeout -= dt;

        bool arrived = Vector2.Distance(rb.position, dest) <= 0.5f;

        // Kẹt (không nhích được ~1s) hoặc đi quá lâu: bỏ điểm này, chọn điểm khác
        stuckTimer += dt;
        bool stuck = false;
        if (stuckTimer >= 1f)
        {
            stuck = (rb.position - stuckPos).sqrMagnitude < 0.15f * 0.15f;
            stuckPos = rb.position;
            stuckTimer = 0f;
        }

        if (arrived || stuck || wanderTimeout <= 0f)
        {
            hasDest = false;
            if (!arrived) { wanderWait = Random.Range(0.2f, 0.8f); lastNode = null; }
        }
    }

    /// <summary>Hướng chuẩn hoá từ NPC tới điểm world (giữ hướng cũ nếu trùng vị trí).</summary>
    private Vector2 DirTo(Vector2 worldPoint)
    {
        Vector2 d = worldPoint - rb.position;
        return d.sqrMagnitude > 0.0001f ? d.normalized : AimDir;
    }

    //  Talking: đứng yên cho tới khi thẩm vấn xong 
    private void TickTalking()
    {
        Stop();
        if (talker == null || talker.fallen ||
            Vector2.Distance(talker.transform.position, rb.position) > talker.npcConversationEndRadius)
        {
            EndTalking("");
            return;
        }
        AimDir = DirTo(talker.transform.position);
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
        bool targetIsBuilding = aggroTarget.GetComponent<Building>() != null;
        if (targetIsBuilding)
        {
            // Building: tính khoảng cách tới điểm gần nhất trên collider (không phải tâm) — building lớn thì tâm nằm sau barrier / chính collider của nó
            Collider2D bc = aggroTarget.GetComponentInChildren<Collider2D>();
            if (bc != null) tp = bc.ClosestPoint(rb.position);
        }
        float dist = Vector2.Distance(rb.position, tp);
        // Building trong tầm là đập được: không để barrier / collider của chính building chặn tầm nhìn làm NPC đứng yên
        bool los = targetIsBuilding || !Physics2D.Linecast(rb.position, tp, obstacleMask);

        AimDir = DirTo(tp);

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

        // Đã bị phát hiện / đã báo sự cố rồi → KHÔNG trừ lặp lại (marker + nhiệm vụ đang theo dõi)
        if (IsCriminal ? _bodyPenalized : MinorCaseSystem.HasIncident(this)) return;

        if (IsPoliceNear(cfg.policeSafeRadius)) return;
        if (!HasWitness(cfg.witnessRadius)) return;

        ReputationSystem.Add(-cfg.witnessPenalty, "Someone saw an injured citizen");

        if (IsCriminal) { _bodyPenalized = true; return; }   // tội phạm đã có marker của vụ án
        MinorCaseSystem.ReportIncident(this, true,
            $"Someone saw an injured citizen! -{cfg.witnessPenalty} reputation. Marked on the map — take them to the infirmary.");
    }

    // Tội phạm gục bị phát hiện: chỉ trừ một lần (reset khi hết gục). Dân thường dùng MinorCaseSystem.HasIncident
    private bool _bodyPenalized;

    /// <summary>Có người chơi (còn đứng được) trong bán kính `radius` quanh NPC không.</summary>
    public bool HasPlayerNear(float radius) => IsPoliceNear(radius);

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
        if (s != NpcState.Surrender || !_forcing) ForcedSurrender = false;   // tự đầu hàng / đổi state khác → không còn là 'bị ép'
        stateTimer = 0f;
        hasDest = false;
        lostTimer = 0f;
        Stop();

        if (s != NpcState.Aggro) { aggroTarget = null; TargetsBuilding = false; }
        if (s != NpcState.Aggro) WeaponDrawn = false;

        if (old == NpcState.Down && s != NpcState.Down) _bodyPenalized = false;
        if (s == NpcState.Down) { MinorCaseSystem.MarkInjured(this); OnEnterDown(); }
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
        Rpc_Hit();
        if (info.attacker == null) return;

        if (!IsCriminal && info.attackerFaction.Overlaps(TargetMask.Player))
            ReputationSystem.Add(-data.hitPenalty, "Hit a civilian", info.attacker);

        // Bị tấn công (không phải do đội) mà không có ai của đội ở gần → trừ uy tín MỘT lần, hiện marker + nhiệm vụ
        if (!IsCriminal && !info.attackerFaction.Overlaps(TargetMask.Player) && !MinorCaseSystem.HasIncident(this))
        {
            var cfg = ReputationSystem.Config;
            if (!IsPoliceNear(cfg.attackedFarRadius))
            {
                ReputationSystem.Add(-cfg.attackedFarPenalty, "Citizen attacked out of reach");
                MinorCaseSystem.ReportIncident(this, false,
                    $"A citizen is being attacked and nobody is nearby! -{cfg.attackedFarPenalty} reputation. Marked on the map.");
            }
        }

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

    /// <summary>Host (MinorCaseSystem): NPC lao vào đánh `opponent` (ẩu đả NPC với NPC). Bỏ qua nếu NPC đang Surrender / Down / bị mang.</summary>
    public void StartBrawl(Npc opponent)
    {
        if (!Object.HasStateAuthority || data == null || opponent == null || opponent == this) return;
        if (State == NpcState.Down || State == NpcState.Surrender || CarrierId.IsValid) return;

        HealthSystem target = opponent.GetComponent<HealthSystem>();
        if (target == null || target.CurrentHealth <= 0f) return;

        if (State == NpcState.Talking) EndTalking("");
        StartAggro(target);
    }

    /// <summary>Host (MinorCaseSystem): NPC lao vào đập `b` (Vandalism / AtmRobbery). Bỏ qua nếu NPC đang Surrender / Down / bị mang.</summary>
    public void Vandalize(Building b)
    {
        if (!Object.HasStateAuthority || data == null || b == null) return;
        if (State == NpcState.Down || State == NpcState.Surrender || CarrierId.IsValid) return;

        HealthSystem target = b.GetComponent<HealthSystem>();
        if (target == null) return;

        if (State == NpcState.Talking) EndTalking("");
        StartAggro(target);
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
        for (int i = All.Count - 1; i >= 0; i--)   // duyệt ngược theo chỉ số: không cần sao chép list mỗi lần báo động
        {
            if (i >= All.Count) continue;
            Npc n = All[i];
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
                if (reloadTimer <= 0f) { reloadTimer = Mathf.Max(0.5f, item.reload); Rpc_Reload(); }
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
    private void Rpc_Hit() { if (rig != null) rig.PlayHit(); }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    private void Rpc_Reload() { if (rig != null) rig.PlayHandReload(); }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    private void Rpc_Shoot(Vector3 pos, float look, int mask)
    {
        Item item = data != null ? data.weapon : null;
        if (item == null || item.projectile == null) return;
        if (rig != null) rig.KickHand(item);   // recoil + swing + clip attack, như Player

        GameManager.SummonProjectile(gameObject, pos, Quaternion.Euler(0, 0, look),
            new ProjectileData(item.bulletSpeed, item.damage, item.knockBack, item.EffectiveStun,
                               item.bulletLifetime, item.effects, item.projectileDat, (TargetMask)mask, transform)
            { lockTargets = true, moraleDamage = item.moraleDamage },
            item.projectile);
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    private void Rpc_Melee(Vector3 pos, float look, int mask)
    {
        Item item = data != null ? data.weapon : null;
        if (item == null || item.hitbox == null) return;
        if (rig != null) rig.KickHand(item);   // recoil + swing + clip attack, như Player

        GameManager.SummonAttackArea(pos, Quaternion.Euler(0, 0, look),
            new AreaInstance(item.damage, item.knockBack, item.EffectiveStun, item.effects,
                             item.hitbox, (TargetMask)mask, item.hitboxData, transform)
            { lockTargets = true, moraleDamage = item.moraleDamage },
            transform);
    }

    // ── Skin theo giới tính + outfit (NpcGenderProfile). NpcData chỉ còn là thuộc tính. Sprite null = giữ của prefab ──
    private void ApplySkin()
    {
        if (data == null) return;

        // Body đã có đầu → tắt Head sprite của prefab
        Transform head = skinHead != null ? skinHead : FindChild("Head");
        if (head != null) { var hsr = head.GetComponent<SpriteRenderer>(); if (hsr != null) hsr.enabled = false; }

        NpcGender g = (NpcGender)(byte)Mathf.Clamp(Gender, 0, 255);
        NpcGenderProfile profile = NpcSpawner.Instance != null ? NpcSpawner.Instance.GetProfile(g) : Game.GetGenderProfile(g);
        NpcOutfit outfit = profile != null ? profile.GetOutfit(OutfitIndex) : null;

        ApplyHair(profile);

        // Body + tay luôn cùng một outfit
        SetSprite(outfit != null ? outfit.bodySprite : null, skinBody != null ? skinBody : FindChild("Body"));
        Sprite hand = outfit != null ? outfit.handSprite : null;
        if (skinHandL != null || skinHandR != null)
        {
            SetSprite(hand, skinHandL);
            SetSprite(hand, skinHandR);
        }
        else SetSprite(hand, mainHand);

        Sprite leg = profile != null ? profile.GetLeg(LegIndex) : null;
        SetSprite(leg, skinLegL != null ? skinLegL : legL);
        SetSprite(leg, skinLegR != null ? skinLegR : legR);

        // Controller Body theo outfit; outfit không có = giữ controller của prefab
        if (rig != null && outfit != null && outfit.animatorController != null) rig.SetBodyController(outfit.animatorController);
    }

    private void ApplyHair(NpcGenderProfile profile)
    {
        Transform hair = skinHair != null ? skinHair : FindChild("Hair");
        if (hair == null) { Debug.LogWarning("[Npc] Prefab NPC không có object con tên 'Hair' (hoặc chưa gán skinHair) — NPC sẽ không có tóc.", this); return; }

        Sprite sprite = profile != null ? profile.GetHair(HairIndex) : null;
        if (sprite == null)
        {
            if (profile == null) Debug.LogWarning("[Npc] Không tìm thấy NpcGenderProfile cho Gender=" + Gender + " — kiểm tra ô male/female trên NpcSpawner.", this);
            else if (profile.hairs.Count == 0) Debug.LogWarning("[Npc] NpcGenderProfile '" + profile.name + "' chưa có sprite tóc (hairs trống) — bấm Import trên profile.", this);
            return;
        }

        SpriteRenderer sr = hair.GetComponent<SpriteRenderer>();
        if (sr == null) sr = hair.GetComponentInChildren<SpriteRenderer>(true);
        if (sr == null) { Debug.LogWarning("[Npc] 'Hair' không có SpriteRenderer.", this); return; }

        sr.sprite = sprite;
        sr.enabled = true;                              // prefab có thể để tắt vì trước đây chưa có sprite
        sr.gameObject.SetActive(true);
        for (Transform t = sr.transform.parent; t != null && t != transform; t = t.parent) t.gameObject.SetActive(true);
    }

    private static void SetSprite(Sprite s, Transform t)
    {
        if (s == null || t == null) return;
        SpriteRenderer sr = t.GetComponent<SpriteRenderer>();
        if (sr != null) sr.sprite = s;
    }

    private void BuildWeaponModel()
    {
        if (UseRig) return;   // rig vẽ item qua CharacterAnimDriver.SetHeldItem
        if (weaponBuilt || handItem == null || data == null || data.weapon == null || data.weapon.model == null) return;
        weaponBuilt = true;
        foreach (Transform c in handItem) Destroy(c.gameObject);
        ItemIconModel.Apply(Instantiate(data.weapon.model, handItem), data.weapon);   // model thuần icon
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
            if (agent.pathPending) { rb.linearVelocity = Vector2.zero; return; }   // chờ tính đường xong rồi mới đi
            repathTimer -= Runner.DeltaTime;

            // Chỉ yêu cầu đường mới khi thật sự cần: chưa có đường (thử lại mỗi 0.4s), đích nhảy xa, hoặc đích (người bị đuổi) đã dịch đáng kể.
            // Điểm đi dạo đứng yên nên không còn bị SetDestination lại mỗi 0.4s.
            float moved = (target - _pathTarget).sqrMagnitude;
            bool repath = agent.hasPath
                ? (moved > 9f || (repathTimer <= 0f && moved > 0.36f))
                : repathTimer <= 0f;
            if (repath)
            {
                agent.SetDestination(target);
                _pathTarget = target;
                repathTimer = 0.4f;
            }
            Vector2 steer = agent.steeringTarget;
            if ((steer - rb.position).sqrMagnitude > 0.0001f) next = steer;
        }

        rb.linearVelocity = (next - rb.position).normalized * speed;
    }

    /// <summary>
    /// Điểm đến khi đi dạo: chọn hướng ngẫu nhiên, CircleCast (bán kính wanderProbeRadius) theo hướng đó tới tối đa
    /// wanderRadius; chạm barrier thì dừng ngay trước barrier. Lấy vài ứng viên rồi chọn điểm xa các NPC khác nhất
    /// để NPC tản ra thay vì dồn về cùng một node. Node của spawner chỉ còn dùng cho chạy trốn.
    /// </summary>
    private bool PickWanderDestination(out Vector2 result)
    {
        NpcSpawner spawner = NpcSpawner.Instance;
        LayerMask mask = wanderBarrierMask.value != 0 ? wanderBarrierMask : obstacleMask;
        float maxDist = Mathf.Max(1f, data.wanderRadius);
        float minDist = Mathf.Min(wanderMinDistance, maxDist);

        _wanderCands.Clear();

        for (int attempt = 0; attempt < wanderAttempts; attempt++)
        {
            Vector2 dir = Random.insideUnitCircle.normalized;
            if (dir.sqrMagnitude < 0.01f) continue;

            float dist = Random.Range(minDist, maxDist);
            RaycastHit2D hit = Physics2D.CircleCast(rb.position, wanderProbeRadius, dir, dist, mask);
            if (hit.collider != null) dist = Mathf.Max(0f, hit.distance - 0.05f);   // dừng sát barrier
            if (dist < minDist) continue;                                         // hướng bị chặn quá gần → thử hướng khác

            Vector2 p = rb.position + dir * dist;
            if (!SnapToNavMesh(p, out Vector2 cand)) continue;
            if (Vector2.Distance(rb.position, cand) < minDist * 0.5f) continue;
            if (spawner != null && !spawner.IsNearZone(cand, ZoneIndex, spawner.zoneWanderMargin)) continue;

            // Điểm càng xa NPC khác (vị trí + điểm đến của họ) càng tốt
            float score = NearestOtherNpcDistance(cand);
            _wanderCands.Add(new KeyValuePair<Vector2, float>(cand, score));
            if (score >= wanderSpacing) break;                                    // đã đủ thưa, không cần thử tiếp
        }

        // NavMesh.CalculatePath là phần tốn nhất: chỉ kiểm tra "đi tới được không" cho vài ứng viên tốt nhất thay vì mọi lần thử
        _wanderCands.Sort(WanderScoreDesc);
        int pathChecks = 0;
        foreach (KeyValuePair<Vector2, float> c in _wanderCands)
        {
            if (pathChecks++ >= 3) break;
            if (IsReachable(rb.position, c.Key)) { result = c.Key; return true; }
        }

        // Không hướng nào dùng được (kẹt giữa các barrier): điểm ngẫu nhiên trong zone
        if (spawner != null && spawner.TryGetZonePoint(ZoneIndex, out Vector2 zonePoint) &&
            SnapToNavMesh(zonePoint, out Vector2 zc) && Vector2.Distance(rb.position, zc) > 1f && IsReachable(rb.position, zc))
        { result = zc; return true; }

        result = rb.position;
        return false;
    }

    private static readonly List<KeyValuePair<Vector2, float>> _wanderCands = new List<KeyValuePair<Vector2, float>>();
    private static readonly System.Comparison<KeyValuePair<Vector2, float>> WanderScoreDesc = (a, b) => b.Value.CompareTo(a.Value);

    // Ngân sách chọn điểm đi dạo: tối đa vài NPC mỗi frame (tránh nhiều NPC cùng tính đường một lúc, ví dụ lúc vừa spawn hàng loạt)
    private const int MaxWanderPicksPerFrame = 2;
    private static int _wanderBudgetFrame = -1, _wanderBudgetUsed;

    private static bool TryAcquireWanderBudget()
    {
        if (_wanderBudgetFrame != Time.frameCount) { _wanderBudgetFrame = Time.frameCount; _wanderBudgetUsed = 0; }
        return _wanderBudgetUsed++ < MaxWanderPicksPerFrame;
    }

    private float NearestOtherNpcDistance(Vector2 p)
    {
        float best = float.MaxValue;
        for (int i = 0; i < All.Count; i++)
        {
            Npc n = All[i];
            if (n == null || n == this) continue;
            float d = Vector2.Distance(p, n.rb != null ? n.rb.position : (Vector2)n.transform.position);
            if (d < best) best = d;
            if (n.hasDest) { d = Vector2.Distance(p, n.dest); if (d < best) best = d; }
        }
        return best;
    }

    private NavMeshPath _wanderPath;
    private bool IsReachable(Vector2 from, Vector2 to)
    {
        if (!agent.enabled || !agent.isOnNavMesh) return true;   // không kiểm tra được thì tin tưởng
        if (_wanderPath == null) _wanderPath = new NavMeshPath();
        return NavMesh.CalculatePath(from, to, NavMesh.AllAreas, _wanderPath) &&
               _wanderPath.status == NavMeshPathStatus.PathComplete;
    }

    private static bool SnapToNavMesh(Vector3 p, out Vector2 result)
    {
        if (NavMesh.SamplePosition(new Vector3(p.x, p.y, 0f), out NavMeshHit hit, 3f, NavMesh.AllAreas))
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

        Vector2 p;
        Vehicle veh = carrierPlayer.IsDriving ? carrierPlayer.CurrentVehicle : null;
        if (veh != null)
        {
            // Người mang đang lái xe → NPC ngồi ghế khách, quay theo hướng xe
            CarriedFacingRight = veh.FacingRight;
            p = veh.PassengerTickPosition;   // logic tick (host)
        }
        else
        {
            // Offset riêng cho Surrender / Down; đảo X theo hướng người mang đang nhìn
            bool carrierRight = Mathf.Cos(carrierPlayer.lookDir * Mathf.Deg2Rad) >= 0f;
            CarriedFacingRight = carrierRight;

            Vector2 off = State == NpcState.Down ? carriedOffsetDown : carriedOffsetSurrender;
            if (mirrorCarryOffset && !carrierRight) off.x = -off.x;

            p = (Vector2)carrierPlayer.transform.position + off;
        }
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
            else if (State == NpcState.Surrender && ForcedSurrender) ReleaseDetained(p);   // thả ngoài vùng drop off → hết bị ép
        }
    }

    // ── Bắt giữ (ép đầu hàng) ──
    private bool _forcing;
    private DetainPrompt _detainPrompt;

    /// <summary>Host: ép NPC (Idle / Fleeing) vào trạng thái đầu hàng. Sau đó nhấc bằng prompt Carry như bình thường.</summary>
    public void Detain(Player by)
    {
        if (!Object.HasStateAuthority || !CanDetain(by)) return;
        if (State == NpcState.Talking) EndTalking("");
        _forcing = true;
        SetState(NpcState.Surrender);
        _forcing = false;
        ForcedSurrender = true;
        if (by != null) by.Rpc_Toast($"{DisplayName} detained. Carry them to the police station.");
    }

    public bool CanDetain(Player p)
    {
        if (data == null || p == null || p.fallen || CarrierId.IsValid) return false;
        if (State == NpcState.Aggro) return IsStunned;   // đang tấn công: chỉ ép được khi bị choáng
        return State == NpcState.Idle || State == NpcState.Fleeing;
    }

    // Host: thả ngoài vùng drop off → NPC không còn đầu hàng, bỏ chạy khỏi người chơi
    private void ReleaseDetained(Player by)
    {
        SetState(NpcState.Idle);   // ForcedSurrender tự về false trong SetState
        if (by != null)
        {
            by.Rpc_Toast($"{DisplayName} was released.");
            Flee(by.transform.position);
        }
    }

    /// <summary>Prompt "Detain" riêng của NPC (cùng PromptGroup "npc" để vòng sáng chỉ chọn NPC gần nhất).</summary>
    private class DetainPrompt : IPromptSource
    {
        private readonly Npc _n;
        public DetainPrompt(Npc n) { _n = n; }
        private bool Dead => _n == null;

        public Transform PromptPoint => Dead ? null : _n.InteractPoint;
        public float PromptRange => Dead ? 0f : _n.interactRange;
        public string PromptGroup => "npc";

        public bool TryGetPrompt(Player player, out PromptInfo info)
        {
            info = default;
            if (Dead || !_n.CanDetain(player)) return false;
            info = new PromptInfo { key = _n.detainKey, text = "Detain " + _n.DisplayName, holdTime = _n.detainHoldTime };
            return true;
        }

        public void OnPromptTriggered(Player player)
        {
            if (!Dead && player != null) player.RequestInteract(_n.InteractId, InteractAction.Detain);
        }

        public void OnPromptNear(bool near) { }
        public void OnPromptHighlight(bool on) { if (!Dead) _n.OnPromptHighlight(on); }
    }

    private void Deliver(DropOffZone.ZoneType zone, Player by)
    {
        if (zone == DropOffZone.ZoneType.PoliceStation)
        {
            if (IsCriminal)
            {
                ReputationSystem.Add(data.arrestReputation, "Arrested " + DisplayName, by);
                by.Rpc_Toast($"{DisplayName} arrested. +{data.arrestReputation} reputation.");
                Arrested?.Invoke(this, by);
                Runner.Despawn(Object);
            }
            else if (ForcedSurrender)
            {
                // Bắt nhầm người vô tội (bị ép đầu hàng) → trừ uy tín
                ReputationSystem.Add(-data.wrongArrestPenalty, "Wrongful arrest of " + DisplayName, by);
                by.Rpc_Toast($"{DisplayName} was innocent! -{data.wrongArrestPenalty} reputation. They were let go.");
                ReleaseDetained(null);   // không despawn: thả NPC ra (hết bị ép) để không bị trừ uy tín lặp lại
                Flee(by.transform.position);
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
        MajorCaseSystem.OnTalkStarted(this, p);   // đầu mối vụ án lớn: ghi "đã gặp" lên HUD

        talker = p;
        SetState(NpcState.Talking);
        talker = p; // SetState từ state cũ không đụng talker mới
        p.Rpc_OpenInterrogation(Object.Id, DisplayName);
        InterrogationStarted?.Invoke(this, p);
        Say(p, Fill(Pick(data.greetLines, "Hello, officer.")));
    }

    // ── Chat thường (mọi NPC, kể cả vô tội) ──
    /// <summary>Gắn AI sau này: trả về câu trả lời, hoặc null/rỗng để dùng preset trong NpcData.</summary>
    public static System.Func<Npc, string, string> AiChatProvider;

    private string Fill(string s) => string.IsNullOrEmpty(s) ? s : s.Replace("{name}", DisplayName);

    private string PresetReply(string folded, string raw)
    {
        if (AiChatProvider != null)
        {
            string ai = AiChatProvider(this, raw);
            if (!string.IsNullOrEmpty(ai)) return ai;
        }

        if (data.chatPresets != null)
            foreach (NpcChatPreset pr in data.chatPresets)
                if (pr != null && pr.replies != null && pr.replies.Length > 0 && ClueData.MatchesAny(folded, pr.keywords))
                    return Fill(Pick(pr.replies, "..."));

        return Fill(Pick(data.smallTalkLines, "Hmm, I see."));
    }

    private void EndTalking(string finalText)
    {
        Player p = talker;
        talker = null;
        if (p != null) Say(p, finalText, true);
        if (State == NpcState.Talking) SetState(NpcState.Idle);
    }

    public void HandleInterrogationChoice(Player p, int choice)
    {
        if (State != NpcState.Talking || p != talker) return;

        // Vụ án lớn (MajorCaseSystem): NPC đầu mối khai theo kịch bản cây (hỏi / nhờ vả / đe doạ / dọa tống ngục)
        if ((choice == 0 || choice == 5 || choice == 6 || choice == 7)
            && MajorCaseSystem.HandleInterrogation(this, p, choice, Bravery, out string majorReply))
        {
            Say(p, Fill(majorReply));
            return;
        }

        switch (choice)
        {
            case 0: // Hỏi về tội
                if (MinorCaseSystem.IsWitness(this))
                {
                    // Nhân chứng của vụ điều tra: ngại dính vào chuyện, ít khi tự khai (cần nhờ vả hoặc gây áp lực)
                    if (Random.value < Mathf.Clamp01(0.9f - Bravery * 0.6f) * 0.5f) { Say(p, Fill("...All right. I saw something.")); RevealClue(p); }
                    else Say(p, Fill("I don't want any trouble. Maybe if you made it worth my while... or leaned on me a bit."));
                    break;
                }
                if (!IsCriminal) { Say(p, Pick(data.denyLines, "I haven't done anything wrong.")); break; }
                float chance = Mathf.Clamp01(data.revealChance + (Guilt / (float)Mathf.Max(1, detectThreshold)) * 0.5f);
                if (Random.value < chance) Confess(p);
                else Say(p, Pick(data.denyLines, "I don't know what you mean."));
                break;

            case 1: // Đối chất bằng vật chứng
                if (!IsCriminal) { Say(p, "You've got the wrong person."); break; }
                if (Guilt >= detectThreshold) Confess(p);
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

            case 4: // Hỏi "Need any help?" / đưa item đã xin
                HandleHelp(p);
                break;

            case 5: // Làm việc giúp NPC để đổi lấy một đầu mối
                HandleFavorForInfo(p);
                break;

            case 6: // Đe doạ (tiêu uy tín)
                HandlePressure(p, false);
                break;

            case 7: // Dọa tống vào ngục (tiêu nhiều uy tín hơn, hiệu quả hơn)
                HandlePressure(p, true);
                break;

            default:
                EndTalking("Conversation ended.");
                break;
        }
    }

    // ── Nhiệm vụ phụ: xin item (Minor Case Obtain) ───────────────────────────
    private int _helpRoll;               // 0 chưa quyết, 1 có nhiệm vụ, 2 không
    private NpcItemRequest _request;     // yêu cầu hiện tại / gần nhất
    private bool _requestFulfilled;
    private static readonly string[] HelpKeywords = { "help", "need" };

    private string FormatRequest(string s, NpcItemRequest r)
    {
        if (string.IsNullOrEmpty(s)) return s;
        return Fill(s.Replace("{itemname}", r.item != null ? r.item.itemName : "something")
                     .Replace("{amount}", r.amount.ToString()));
    }

    /// <summary>Host: người chơi hỏi giúp gì không. Chưa có nhiệm vụ → NPC xin item và tạo Minor Case; đang có → nhận item nếu người chơi đủ.</summary>
    private void HandleHelp(Player p)
    {
        if (data.itemRequests == null || data.itemRequests.Count == 0)
        { Say(p, Fill(Pick(data.noRequestLines, "I'm fine, thank you."))); return; }

        // Đang có nhiệm vụ: đưa item nếu đủ
        if (MinorCaseSystem.TryGetObtain(this, out Item want, out int amount))
        {
            PlayerInventory inv = p.GetComponent<PlayerInventory>();
            if (inv != null && inv.TakeItem(want, amount))
            {
                string thanks = _request != null && _request.thanksLines != null && _request.thanksLines.Length > 0
                    ? FormatRequest(Pick(_request.thanksLines, ""), _request)
                    : Fill($"Thank you! Just what I needed — {amount}x {want.itemName}.");
                _requestFulfilled = true;
                MinorCaseSystem.CompleteObtain(this);
                Say(p, thanks);

                // Việc này là giá của thông tin: NPC khai ra một đầu mối
                if (_favorForInfo)
                {
                    _favorForInfo = false;
                    if (CanGiveInfo) RevealClue(p);
                }
            }
            else Say(p, Fill($"I'm still waiting for {amount}x {want.itemName}."));
            return;
        }

        if (_requestFulfilled) { Say(p, Fill(Pick(data.fulfilledLines, "Thanks again for the help!"))); return; }

        if (_helpRoll == 0) _helpRoll = Random.value <= data.requestChance ? 1 : 2;
        if (_helpRoll == 2) { Say(p, Fill(Pick(data.noRequestLines, "I'm fine, thank you."))); return; }

        var valid = data.itemRequests.FindAll(r => r != null && r.item != null);
        if (valid.Count == 0) { Say(p, Fill(Pick(data.noRequestLines, "I'm fine, thank you."))); return; }

        _request = valid[Random.Range(0, valid.Count)];
        _favorForInfo = false;   // quest xin item thường: không đổi thông tin
        if (!MinorCaseSystem.StartObtain(this, _request)) { Say(p, Fill(Pick(data.noRequestLines, "I'm fine, thank you."))); return; }
        Say(p, FormatRequest(Pick(_request.messages, "I need {itemname}..."), _request));
    }

    // ── Khai đầu mối bằng "giá": làm việc giúp NPC hoặc tiêu uy tín ─────────
    private bool _favorForInfo;   // quest Obtain hiện tại là giao dịch lấy thông tin: xong thì NPC khai một đầu mối

    /// <summary>Tội phạm còn đầu mối chưa lộ và chưa bị phát hiện → còn gì để khai.</summary>
    private bool CanGiveInfo => MinorCaseSystem.IsWitness(this) || (IsCriminal && !detected && clues.Count > 0);

    /// <summary>NPC khai ra một đầu mối (mặc định ngẫu nhiên): xoá đầu mối ngoài thế giới, nói câu khai, cộng điểm.</summary>
    private void RevealClue(Player p, ClueState hit = null)
    {
        // Nhân chứng của vụ Investigation: khai thì vụ án nhận một đầu mối
        if (MinorCaseSystem.IsWitness(this))
        {
            Say(p, Fill("I saw something suspicious around here..."));
            MinorCaseSystem.OnWitnessTalked(this, p);
            return;
        }

        if (clues.Count == 0) return;
        if (hit == null) hit = clues[Random.Range(0, clues.Count)];

        clues.Remove(hit);
        if (hit.worldObject.IsValid && Runner.TryFindObject(hit.worldObject, out NetworkObject no)) Runner.Despawn(no);

        Say(p, hit.data.GetAnswer(DisplayName));
        AddClueScore(hit.data.points, p);   // đủ điểm thì OnDetected lo phần thú nhận
    }

    /// <summary>Host: người chơi đề nghị "làm việc giúp để đổi lấy thông tin". NPC ra điều kiện (đưa item); đưa đủ thì khai một đầu mối.</summary>
    private void HandleFavorForInfo(Player p)
    {
        if (!IsCriminal && !MinorCaseSystem.IsWitness(this)) { Say(p, Pick(data.denyLines, "I don't know anything.")); return; }
        if (!CanGiveInfo) { Say(p, "I've already told you everything I know."); return; }

        // Đang có quest xin item (do "Need any help?" tạo): đổi nó thành giao dịch, đưa item luôn nếu đủ
        if (MinorCaseSystem.TryGetObtain(this, out Item _, out int _))
        {
            _favorForInfo = true;
            HandleHelp(p);
            return;
        }

        var valid = data.itemRequests != null ? data.itemRequests.FindAll(r => r != null && r.item != null) : null;
        if (valid == null || valid.Count == 0) { Say(p, Fill("I don't need anything from you, officer.")); return; }

        _requestFulfilled = false;   // mỗi đầu mối là một giao dịch mới
        _request = valid[Random.Range(0, valid.Count)];
        if (!MinorCaseSystem.StartObtain(this, _request)) { Say(p, "Not now. Come back later."); return; }

        _favorForInfo = true;
        _helpRoll = 1;
        Say(p, Fill("Maybe I'll remember something... if you do me a favor. ") +
               FormatRequest(Pick(_request.messages, "I need {itemname}..."), _request));
    }

    /// <summary>
    /// Host: ép khai bằng uy tín. jail = false: Đe doạ; jail = true: dọa tống vào ngục (đắt hơn, dễ khai hơn).
    /// Tội phạm còn đầu mối: trả uy tín (dù thành công hay không), tỉ lệ khai giảm theo độ lì lợm. Dân thường: không có gì để khai → bị trừ uy tín như đe doạ dân.
    /// </summary>
    private void HandlePressure(Player p, bool jail)
    {
        ReputationConfig cfg = ReputationSystem.Config;

        if (!IsCriminal && !MinorCaseSystem.IsWitness(this))
        {
            Say(p, Pick(data.refuseLines, "Leave me alone!"), true);
            ReputationSystem.Add(-cfg.civilianThreatPenalty * (jail ? 2 : 1),
                jail ? "Threatened a civilian with jail" : "Threatened a civilian", p);
            Flee(p.transform.position);
            return;
        }

        if (!CanGiveInfo) { Say(p, "I've already told you everything I know."); return; }

        int cost = Mathf.Max(0, jail ? cfg.jailThreatCost : cfg.threatCost);
        if (ReputationSystem.Value < cost)
        {
            Say(p, $"(You need at least {cost} reputation to do that.)");
            return;
        }

        ReputationSystem.Add(-cost, jail ? "Threatened a suspect with prison" : "Threatened a suspect", p);

        float chance = Mathf.Clamp01((jail ? cfg.jailThreatChance : cfg.threatChance) - Bravery * cfg.pressureBraveryResist);
        if (Random.value < chance)
        {
            Say(p, jail ? "Not prison, please! Okay, okay, I'll talk..." : "Alright, alright! I'll tell you what I know.");
            RevealClue(p);
        }
        else
        {
            Say(p, jail ? "You've got nothing on me. Lock me up, I'm not talking!" : Pick(data.refuseLines, "I'm not telling you anything."));
        }
    }

    // ── Chat offline (chưa có AI) ────────────────────────────────────────────
    public const int MaxChatLength = 120;

    /// <summary>
    /// Host: xử lý câu chat của người chơi. Câu phải có ít nhất 2 từ. Lọc theo tên / worldKeys của các
    /// đầu mối còn lại của NPC. Sau này có thể thay bằng AI: AI trả lời và chỉnh Bravery, cảm giác bị đe doạ,
    /// nói dối... (xem ComputeCooperation).
    /// </summary>
    public void HandleAiInterrogationTurn(Player p, string text, string activeEvidenceId, int proposedPrice)
    {
        if (State != NpcState.Talking || p != talker) return;

        if (AsyncAiTurnHandler != null && AsyncAiTurnHandler(this, p, text, activeEvidenceId, proposedPrice))
        {
            return;
        }

        HandleInterrogationChat(p, text);
    }

    public void HandleInterrogationChat(Player p, string text)
    {
        if (State != NpcState.Talking || p != talker) return;

        if (text == null) return;
        text = text.Trim();
        if (text.Length > MaxChatLength) text = text.Substring(0, MaxChatLength);

        string folded = ClueData.Fold(text);
        if (ClueData.WordCount(folded) < 2)
        {
            Say(p, "(Say a full sentence — one word is not enough.)");
            return;
        }

        // Nhắc tới "help" / "need" → như bấm "Need any help?"
        if (data.itemRequests != null && data.itemRequests.Count > 0 && ClueData.MatchesAny(folded, HelpKeywords))
        {
            HandleHelp(p);
            return;
        }

        // Vô tội, đã bị phát hiện, hoặc hết đầu mối: chỉ trò chuyện bình thường (preset / AI)
        if (!IsCriminal || detected || clues.Count == 0)
        {
            Say(p, PresetReply(folded, text));
            return;
        }

        ClueState hit = clues.Find(c => c.data.Matches(folded));
        if (hit == null)
        {
            Say(p, PresetReply(folded, text));   // không lộ việc mình có đầu mối
            return;
        }

        // NPC có chịu hợp tác không: lì lợm thì khó, uy tín cao thì dễ hơn (hook cho AI sau này)
        if (Random.value > ComputeCooperation())
        {
            Say(p, Pick(data.refuseLines, "I'm not telling you anything."));
            return;
        }

        clues.Remove(hit);
        if (hit.worldObject.IsValid && Runner.TryFindObject(hit.worldObject, out NetworkObject no)) Runner.Despawn(no);

        Say(p, hit.data.GetAnswer(DisplayName));
        AddClueScore(hit.data.points, p);
    }

    private float ComputeCooperation()
    {
        float repRef = repThreshold > 0 ? repThreshold : 100f;
        float repBonus = Mathf.Clamp01(ReputationSystem.Value / repRef) * 0.3f;
        return Mathf.Clamp01(0.9f - Bravery * 0.6f + repBonus);
    }

    // Lộ tội: gan thì đánh trả, nhát thì bỏ chạy hoặc đầu hàng
    private void Confess(Player p)
    {
        Say(p, Pick(data.confessLines, "...Alright. I did it."), true);
        detected = true;
        RemoveClues(Runner);
        ReactToDetection(p);
    }

    // Bị phát hiện: đủ uy tín thì đầu hàng ngay, còn lại tuỳ độ lì lợm (Bravery)
    private void ReactToDetection(Player p)
    {
        if (p == null) { SetState(NpcState.Surrender); return; }

        if (repThreshold > 0 && ReputationSystem.Value >= repThreshold)
        {
            SetState(NpcState.Surrender);
            return;
        }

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

        if (action == InteractAction.Detain) return CanDetain(player);

        // Carry: chỉ Surrender/Down; đang bị mang thì chỉ người mang mới thả được
        bool carryable = State == NpcState.Surrender || State == NpcState.Down;
        if (!carryable) return false;
        if (CarrierId.IsValid) return player.Object != null && CarrierId == player.Object.Id;
        // Đang lái xe mà ghế khách đã có Player ngồi thì không nhấc NPC lên được
        if (player.IsDriving && player.CurrentVehicle.PassengerId.IsValid) return false;
        return !player.IsCarrying;
    }

    // NPC không dùng gợi ý của InteractionSystem chung: gợi ý do PromptSystem lo (xem IPromptSource bên dưới)
    public string GetPrompt(Player player) => null;

    // ── IPromptSource (PromptSystem) ──
    private PromptGlow _glow;

    public Transform PromptPoint => InteractPoint;
    public float PromptRange => interactRange;

    public bool TryGetPrompt(Player player, out PromptInfo info)
    {
        PromptKind k = GetPromptKind(player);
        info = new PromptInfo { key = KeyFor(k), text = PromptText(k), holdTime = HoldTimeFor(k) };
        return k != PromptKind.None;
    }

    public void OnPromptTriggered(Player player)
    {
        PromptKind k = GetPromptKind(player);
        if (k == PromptKind.None) return;
        player.RequestInteract(InteractId, ActionFor(k));
    }

    public string PromptGroup => "npc";

    public void OnPromptNear(bool near) { }   // tên NPC đã hiện sẵn trên đầu (onTopDisplay)

    // Vòng sáng chỉ bật cho NPC gần nhất trong tất cả NPC đang ở gần
    public void OnPromptHighlight(bool on)
    {
        if (_glow == null) _glow = PromptGlow.Ensure(gameObject);
        _glow.SetVisible(on);
    }

    // ── Gợi ý trên đầu NPC (giống "Revive" của fallen player) ──
    public enum PromptKind { None, Chat, Carry, Drop }

    /// <summary>Gợi ý hiện tại cho `player`: Chat (Idle), Carry (Surrender/Down), Drop (đang mang NPC này).</summary>
    public PromptKind GetPromptKind(Player player)
    {
        if (data == null || player == null) return PromptKind.None;
        if (CanInteract(player, InteractAction.Primary)) return PromptKind.Chat;
        if (CanInteract(player, InteractAction.Carry)) return CarrierId.IsValid ? PromptKind.Drop : PromptKind.Carry;
        return PromptKind.None;
    }

    public KeyCode KeyFor(PromptKind k) => interactKey;
    public InteractAction ActionFor(PromptKind k) => k == PromptKind.Chat ? InteractAction.Primary : InteractAction.Carry;
    public float HoldTimeFor(PromptKind k) => k == PromptKind.Chat ? chatHoldTime : carryHoldTime;

    // Một canvas duy nhất "Prompt" (giống "Revive" của Player): bật/tắt + đổi mô tả theo trạng thái NPC
    private Transform PromptCanvas() => onTopDisplay != null ? onTopDisplay.Find("Prompt") : null;

    private string PromptText(PromptKind k)
    {
        switch (k)
        {
            case PromptKind.Chat:  return "Chat " + DisplayName;
            case PromptKind.Carry: return "Carry " + DisplayName;
            case PromptKind.Drop:  return "Drop " + DisplayName;
            default:               return "";
        }
    }

    /// <summary>Bật canvas Prompt (hoặc tắt nếu k == None) và cập nhật mô tả + tên phím (local, không đồng bộ).</summary>
    public void ShowPrompt(PromptKind k)
    {
        Transform c = PromptCanvas();
        if (c == null) return;

        bool on = k != PromptKind.None;
        if (c.gameObject.activeSelf != on) c.gameObject.SetActive(on);
        if (!on) return;

        Transform input = FindChildOf(c, "Input");
        TMP_Text keyText = input != null ? input.GetComponent<TMP_Text>() : null;
        if (keyText != null) keyText.SetText(interactKey.ToString());

        Transform des = FindChildOf(c, "Des") ?? FindChildOf(c, "Description");
        TMP_Text desText = des != null ? des.GetComponent<TMP_Text>() : null;
        if (desText == null)
            foreach (TMP_Text t in c.GetComponentsInChildren<TMP_Text>(true))
                if (t != keyText) { desText = t; break; }
        if (desText != null) desText.SetText(PromptText(k));
    }

    public void HideAllPrompts() { ShowPrompt(PromptKind.None); }

    /// <summary>Tiến độ giữ phím (0..1) lên Image của canvas.</summary>
    public void SetPromptFill(PromptKind k, float fill)
    {
        Transform c = PromptCanvas();
        Image img = c != null ? c.GetComponent<Image>() : null;
        if (img != null) img.fillAmount = Mathf.Clamp01(fill);
    }

    private void UpdateOnTopDisplay()
    {
        if (onTopDisplay == null) return;

        if (nameTag != null)
        {
            // DisplayName đọc NetworkString.ToString() (cấp phát chuỗi mới) nên chỉ làm tươi 2 lần/giây thay vì mỗi frame
            if (Time.unscaledTime >= _nextNameRefresh)
            {
                _nextNameRefresh = Time.unscaledTime + 0.5f;
                string n = DisplayName;
                if (n != shownName) { shownName = n; nameTag.SetText(n); }
            }
            if (!nameTag.gameObject.activeSelf) nameTag.gameObject.SetActive(true);
        }

        if (healthBar != null)
        {
            // Ẩn khi nằm xuống (như fallen player) và khi máu đầy
            bool show = !Lying && health != null && health.CurrentHealth > 0f
                        && health.CurrentHealth < health.MaxHealth - 0.01f;
            if (healthBar.gameObject.activeSelf != show) healthBar.gameObject.SetActive(show);
            if (show) healthBar.value = health.CurrentHealth / Mathf.Max(1f, health.MaxHealth);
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

        if (action == InteractAction.Detain) { Detain(player); return; }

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
    private bool UseRig => rig != null && rig.HasBodyAnimator;
    private bool _rigLying;
    private int _heldState = -1;   // -1 chưa dựng, 0 tay không, 1 cầm vũ khí

    /// <summary>Đẩy state NPC sang Animator Body + tay (cùng parameter với Player).</summary>
    private void DriveRig(bool moving, bool armed)
    {
        float speed = visualVel.magnitude;
        float dirSign = (visualVel.x >= 0f) == facingRight ? 1f : -1f;   // +1 đi về phía nhìn, -1 đi lùi
        float walkDir = dirSign * (speed / Mathf.Max(feetStep, 0.01f));
        bool running = State == NpcState.Fleeing || (State == NpcState.Aggro && moving);

        rig.SetBody(moving, speed, walkDir, Lying, running, IsStunned, State == NpcState.Talking);

        if (Lying != _rigLying)
        {
            _rigLying = Lying;
            if (Lying) { if (State == NpcState.Down) rig.PlayDeath(); }
            else rig.PlaySpawn();
        }

        int want = armed ? 1 : 0;
        if (_heldState != want)
        {
            _heldState = want;
            rig.SetHeldItem(armed ? data.weapon : null);   // null → Empty Hand
        }
    }

    private bool Lying => State == NpcState.Surrender || State == NpcState.Down;

    // NPC ngồi ghế khách: mọi máy bám thẳng vị trí ghế (cùng nguồn với xe) thay vì chờ NetworkTransform nội suy → không bị lệch / giật so với xe
    private void SnapToVehicleSeat()
    {
        if (!CarrierId.IsValid || Runner == null) return;

        Player carrier = carrierPlayer;
        if (carrier == null || carrier.Object == null || carrier.Object.Id != CarrierId)
            carrier = Runner.TryFindObject(CarrierId, out NetworkObject cno) ? cno.GetComponent<Player>() : null;
        if (carrier == null || !carrier.IsDriving) return;

        Vector2 seat = carrier.CurrentVehicle.PassengerPosition;
        transform.position = new Vector3(seat.x, seat.y, transform.position.z);
    }

    private void LateUpdate()
    {
        // NetworkTransform (Sync Parent) hoặc Fusion có thể trả NPC về root sau Spawned() → luôn ép lại vào folder Npcs.
        // worldPositionStays = true để không làm NPC nhảy vị trí.
        Transform group = Game.NpcGroup;
        if (group != null && transform.parent != group) transform.SetParent(group, true);

        SnapToVehicleSeat();
        UpdateOnTopDisplay();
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
        bool useRig = UseRig;
        // Đang bị mang (kể cả ngồi trên xe): không phát animation đi bộ / tiếng bước chân
        bool moving = !CarrierId.IsValid && visualVel.magnitude > 0.2f;

        if (Lying)
        {
            if (useRig)
            {
                // Đang bị mang: quay mặt cùng hướng người mang (khớp với offset đã đảo X)
                if (mirrorCarryOffset && CarrierId.IsValid)
                {
                    facingRight = CarriedFacingRight;
                    Vector3 ls = model.localScale;
                    ls.x = facingRight ? Mathf.Abs(ls.x) : -Mathf.Abs(ls.x);
                    model.localScale = ls;
                }
                DriveRig(moving, false);   // Animator (Fallen) lo tư thế nằm
                return;
            }
            model.localRotation = Quaternion.Euler(0f, 0f, 90f);
            if (mainHand != null) mainHand.gameObject.SetActive(false);
            return;
        }
        if (!useRig) model.localRotation = Quaternion.identity;

        // Chân (rig dùng Animator thì bỏ qua)
        if (useRig) { }
        else if (moving)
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
        if (!useRig && legL != null) legL.localRotation = Quaternion.Euler(0, 0, legLSwing);
        if (!useRig && legR != null) legR.localRotation = Quaternion.Euler(0, 0, legRSwing);

        bool armed = WeaponDrawn && data.weapon != null;

        // Hướng nhìn: về phía mục tiêu khi cầm vũ khí; đang chat thì luôn nhìn người chơi (AimDir = hướng tới người đang chat,
        // host cập nhật mỗi tick nên mọi máy giống nhau); ngược lại theo hướng đi (đứng yên thì giữ hướng cũ)
        bool talking = State == NpcState.Talking;
        if (armed || talking) facingRight = AimDir.x >= 0f;
        else if (Mathf.Abs(visualVel.x) > 0.05f) facingRight = visualVel.x > 0f;

        Vector3 scale = model.localScale;
        scale.x = facingRight ? Mathf.Abs(scale.x) : -Mathf.Abs(scale.x);
        model.localScale = scale;

        if (useRig) DriveRig(moving, armed);

        // Tay chỉ xoay (nhắm theo AimDir) khi rút vũ khí lúc aggro. Idle / đi / chạy / chat: tay ở tư thế gốc
        // (hướng theo mặt nhìn, KHÔNG xoay theo hướng đi) — hết aggro tay tự nội suy về tư thế gốc.
        Vector2 dir;
        if (armed) dir = AimDir;
        else dir = facingRight ? Vector2.right : Vector2.left;
        if (dir.sqrMagnitude > 0.0001f) handDir = dir.normalized;

        // Rig tay giống Player (Hand → Recoil → HandRoot): Hand lật + xoay, Recoil đặt vị trí
        if (UseHandRig)
        {
            AnimateHandRig(dt, armed);
        }
        else if (mainHand != null)
        {
            if (!mainHand.gameObject.activeSelf) mainHand.gameObject.SetActive(true);
            if (!useRig && handItem != null && handItem.gameObject.activeSelf != armed) handItem.gameObject.SetActive(armed);

            float angle = Mathf.Atan2(handDir.y, handDir.x) * Mathf.Rad2Deg;
            // Nằm gục / đầu hàng: về tư thế gốc ngay, không nội suy từ góc nhắm cũ
            mainHand.rotation = Lying
                ? Quaternion.Euler(0, 0, angle)
                : Quaternion.Lerp(mainHand.rotation, Quaternion.Euler(0, 0, angle), 1f - Mathf.Exp(-14f * dt));
            mainHand.position = (Vector2)model.position + handDir * handRadius;

            Vector3 hs = mainHand.localScale;
            hs.y = handDir.x >= 0f ? Mathf.Abs(hs.y) : -Mathf.Abs(hs.y);
            mainHand.localScale = hs;
        }
    }

    /// <summary>Tay giống Player: CharacterAnimDriver lật theo hướng nhìn, xoay theo hướng nhắm, đặt recoil + handOffset của vũ khí.</summary>
    private void AnimateHandRig(float dt, bool armed)
    {
        // Nằm gục / đầu hàng: tay về tư thế gốc ngay (không giữ góc nhắm, recoil, swing của lúc đang đánh / bắn)
        if (Lying) { rig.ResetHand(facingRight); return; }

        float angle = Mathf.Atan2(handDir.y, handDir.x) * Mathf.Rad2Deg;
        rig.AimHand(angle, facingRight, dt);
    }
}
