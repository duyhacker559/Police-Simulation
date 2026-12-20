using Fusion;
using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Tilemaps;
using UnityEngine.UI;
using UnityEngine.UIElements;
using UnityEngine.XR;

public class Player : NetworkBehaviour, IStunnable, IPromptSource
{
    // Basic stats
    // MaxMana = mana tối đa GỐC (của class). Dùng EffectiveMaxMana để lấy giá trị đã cộng modifier (MaxMP).
    public float MaxMana = 100f;
    public float EffectiveMaxMana => health != null ? Mathf.Max(1f, health.GetValue(ModifyKeys.MaxMP, MaxMana)) : MaxMana;

    // Mana do host quyết định và replicate sang mọi máy ([Networked]) → hồi/tiêu theo network tick,
    // client không tự trừ nên không lệch khi resim. Ghi chỉ có tác dụng trên state authority.
    [Networked] private float NetMana { get; set; }
    private float _manaFallback = 100f;   // dùng khi object chưa Spawned (editor, trước Spawned)
    private bool IsNetReady => Object != null && Object.IsValid;

    public float _currentMana
    {
        get => IsNetReady ? NetMana : _manaFallback;
        set
        {
            if (!IsNetReady) { _manaFallback = value; return; }
            if (Object.HasStateAuthority) NetMana = Mathf.Clamp(value, 0f, EffectiveMaxMana);
        }
    }
    public int cash = 0;
    public bool fallen = false;
    [HideInInspector] public Transform renderPart;

    [Header("Police Simulation")]
    [Networked] public NetworkBool IsCarrying { get; set; }
    public float carrySpeedMultiplier = 0.6f;

    [Header("Vehicle")]
    [Networked] public NetworkId VehicleId { get; set; }   // xe đang ngồi (host gán trong Vehicle.Enter/Exit)
    [Networked] public int VehicleSeat { get; set; }        // 0 = không ở xe, 1 = ghế lái, 2 = ghế khách
    [Tooltip("Transform mà NetworkRigidbody2D/NetworkTransform nội suy khi render (ô 'Interpolation Target'). " +
             "Trống = tự dò; không có = dùng transform gốc. Xe bám theo vị trí ĐÃ NỘI SUY này.")]
    [SerializeField] private Transform visualFollowTarget;
    private bool _visualTargetResolved;

    /// <summary>
    /// Vị trí hiển thị (đã nội suy) của Player, dùng cho xe / ghế khách bám theo.
    /// Nếu NetworkRigidbody2D có Interpolation Target là object con thì transform GỐC chỉ đứng theo tick (giật ở tốc độ cao),
    /// còn object con mới mượt → lấy từ object con, trừ offset local để ra đúng vị trí gốc.
    /// </summary>
    public Vector2 VisualPosition
    {
        get
        {
            if (!_visualTargetResolved) ResolveVisualTarget();
            if (visualFollowTarget == null || visualFollowTarget == transform) return transform.position;
            Vector3 p = visualFollowTarget.position;
            if (visualFollowTarget.parent == transform) p -= visualFollowTarget.localPosition;   // bỏ offset cố định của object con
            return p;
        }
    }

    private void ResolveVisualTarget()
    {
        _visualTargetResolved = true;
        if (visualFollowTarget != null) return;

        // Đọc "InterpolationTarget" bằng reflection để không phụ thuộc phiên bản / assembly của Fusion Physics Addon
        foreach (Component c in GetComponents<Component>())
        {
            if (c == null) continue;
            System.Type t = c.GetType();
            if (!t.Name.StartsWith("NetworkRigidbody") && !t.Name.StartsWith("NetworkTransform")) continue;
            System.Reflection.PropertyInfo prop = t.GetProperty("InterpolationTarget");
            if (prop != null && prop.GetValue(c) is Transform tr && tr != null && tr != transform) { visualFollowTarget = tr; break; }
        }
    }

    private Vehicle _vehicle;
    public Vehicle CurrentVehicle
    {
        get
        {
            if (!VehicleId.IsValid || Runner == null) { _vehicle = null; return null; }
            if (_vehicle == null || _vehicle.Object == null || _vehicle.Object.Id != VehicleId)
                _vehicle = Runner.TryFindObject(VehicleId, out NetworkObject vno) ? vno.GetComponent<Vehicle>() : null;
            return _vehicle;
        }
    }
    public bool IsDriving => VehicleSeat == 1 && CurrentVehicle != null;

    /// <summary>Đang mang NPC hoặc lái xe: không cầm / dùng item được (hiện tay không), tay không hướng theo chuột.</summary>
    public bool HandsBusy => IsCarrying || IsDriving;
    [Tooltip("Bán kính (đơn vị thế giới) quanh NPC: đi ra xa hơn mức này thì cuộc hội thoại / thẩm vấn tự kết thúc. Host kiểm tra mỗi frame.")]
    public float npcConversationEndRadius = 6f;
    public float CurrentMana => _currentMana;

    // Vision Stats
    public float range = 5f;
    private float vision = 5f;
    public float minVision = -2f;
    public float maxVision = 2f;
    public float zoomSpeed = 5f;
    public float moveZoomDecrease = 0.5f;

    // Movement Stats
    public float moveSpeed = 5f;
    public float maxSpeed = 10f;
    public float acceleration = 15f;
    public float deceleration = 10f;
    public float linearDrag = 4f;


    public Vector2 minBounds = new Vector2(-999999, 999999);
    public Vector2 maxBounds = new Vector2(-999999, 999999);

    [Tooltip("Quãng đường dash (đơn vị world). Tốc độ dash được tính = distance / duration.")]
    public float dashDistance = 2f;
    [Tooltip("Thời gian dash (giây).")]
    public float dashDuration = 0.2f;
    [Tooltip("Thời gian chờ giữa 2 lần dash (giây).")]
    public float dashCooldown = 1f;
    [Tooltip("Mana tiêu mỗi lần dash. Không đủ mana thì không dash được.")]
    public float dashManaConsume = 5f;

    /// <summary>Tốc độ dash suy ra từ dashDistance / dashDuration (chỉ đọc).</summary>
    public float dashSpeed => Mathf.Max(0f, dashDistance) / Mathf.Max(dashDuration, 0.01f);

    // ── Trạng thái di chuyển được replicate (resim-safe) ────────────────────
    // Mọi thứ ảnh hưởng tới vị trí đều nằm trong [Networked] để khi client
    // resimulate (rollback) thì chạy lại đúng y hệt host → hết giật/rubber-band.
    [Networked] private Vector2 NetVelocity { get; set; }
    [Networked] private Vector2 DashDir { get; set; }
    [Networked] private TickTimer DashTimer { get; set; }
    [Networked] private TickTimer DashCooldownTimer { get; set; }
    [Networked] private TickTimer StunTimer { get; set; }
    [Networked] private Vector2 AimPos { get; set; }   // để máy khác xoay tay theo chuột
    [Networked] private NetworkBool IsSprinting { get; set; }
    [Networked] public NetworkBool IsTalking { get; set; }   // đang thẩm vấn / chat với NPC

    private TickTimer _manaRegenTimer;   // chỉ host dùng: chờ bao lâu sau khi tiêu mana thì mới hồi
    private bool _talkingSent;           // máy có input authority: trạng thái Talking đã báo lên host
    private float _nextEmoteTime;

    public bool Sprinting => IsSprinting;
    private bool IsStunnedNow => IsNetReady && Runner != null && StunTimer.IsRunning && !StunTimer.Expired(Runner);

    [Header("Collision (tự quét thay cho physics)")]
    [SerializeField] private float collisionSkin = 0.02f;
    private readonly RaycastHit2D[] _hits = new RaycastHit2D[8];
    private ContactFilter2D _moveFilter;
    private Collider2D _col;
    private bool _warnedNoCollider;

    // Dữ liệu animation (chỉ để hiển thị, tính theo frame)
    private Vector2 _lastVisualPos;
    private Vector2 _visualVelocity;
    private bool _visualInit;

    private Rigidbody2D rb;
    private Camera cam;
    private Vector2 movement;
    private float targetVision;

    private SpriteRenderer skin;
    public float lookDir;

    private float cellSize = 1f;

    public float Hand_Radius = 0.5f;
    private float rotationSpeed = 10f;

    [HideInInspector] public float recoilForce = 2f;
    [HideInInspector] public float recoilRecoverySpeed = 5f;
    [HideInInspector] public float dampingFactor = 0.1f;
    [HideInInspector] private float recoilOffset = 0f;
    [HideInInspector] private float recoilVelocity = 0f;

    [HideInInspector] public float swingSpeed = 10f;
    [HideInInspector] public float swingOffset = 30f;
    [HideInInspector] public float swingRecoil = -90f;
    [HideInInspector] private float currentSwing = 0f;
    [HideInInspector] private bool isSwinging = false;

    [HideInInspector] private float targetSwing = 0f;
    [HideInInspector] private float inverse = 1f;

    private bool isMoving = false;

    private PlayerInventory inventory;
    private Collider2D player_collider;

    // Networked property that replaces InstantiationData[0]
    [Networked] public int ClassIndex { get; set; }

    // Host set khi spawn — Fusion replicate sang mọi client
    [Networked] public NetworkString<_32> PlayerNick { get; set; }

    public Vector3 mousePosition;

    private UnityEngine.UI.Slider healthBar;

    public HealthSystem health;

    /// <summary>Nhóm mà đòn đánh của người chơi nhắm tới mặc định (cấu hình ở HealthSystem).</summary>
    public TargetMask HostileTo => health != null ? health.HostileTo : TargetMask.Enemy;

    public PlayerClass _class;
    public PlayerClass Class => _class;

    [Header("Cam offset")]

    [SerializeField] private float lookAheadDistance = 2.5f; // Độ lệch tối đa về phía chuột
    [SerializeField] private float lookSmooth = 8f;        // Tốc độ dịch chuyển offset chuột
    [Tooltip("Khi mở inventory / shop / thẩm vấn: camera không bám chuột nữa. Bật = từ từ về giữa người chơi, tắt = giữ nguyên độ lệch hiện tại")]
    [SerializeField] private bool recenterLookWhenMenuOpen = false;

    [Tooltip("Camera dịch về hướng đang chạy: độ lệch = vận tốc × giá trị này (giây dẫn trước). Bù lại độ trễ khi camera làm mượt, để hướng chạy không bị che. 0 = tắt")]
    [SerializeField] private float moveLookAheadTime = 0.35f;
    [Tooltip("Độ lệch tối đa của camera theo hướng chạy (đơn vị thế giới)")]
    [SerializeField] private float moveLookAheadMax = 3f;
    [Tooltip("Tốc độ camera chuyển độ lệch theo hướng chạy (thấp = êm hơn khi bắt đầu / dừng chạy)")]
    [SerializeField] private float moveLookSmooth = 4f;

    private Vector2 currentLookOffset = Vector2.zero;
    private Vector2 currentMoveOffset = Vector2.zero;

    [Header("Animation Transforms")]
    [SerializeField] private Transform model;

    [Tooltip("Animator điều khiển Body / chân (đi, đứng, nằm...). Skin do Animation đảm nhiệm.")]
    [SerializeField] private Animator animator;

    [Header("Skin / Armor slots (Render/Model/BodyRoot/...)")]
    [Tooltip("Mũ giáp (SpriteRenderer) — con của Body")]
    [SerializeField] private Transform hat;
    [Tooltip("Tóc — tự ẩn khi mũ có hide_Hair")]
    [SerializeField] private Transform hair;
    [Tooltip("Skin thân người (do Animator điều khiển)")]
    [SerializeField] private Transform body;
    [Tooltip("Giáp thân (SpriteRenderer) — con của Body")]
    [SerializeField] private Transform armor;
    [Tooltip("Giày/quần giáp chân phải (SpriteRenderer) — thường là LegR/Square")]
    [SerializeField] private Transform bootR;
    [Tooltip("Giày/quần giáp chân trái (SpriteRenderer) — thường là LegL/Square")]
    [SerializeField] private Transform bootL;

    [Header("Hands (Render/Hand/HandRoot/...)")]
    [Tooltip("Render/Hand — flip")]
    [SerializeField] private Transform hand;
    [Tooltip("Render/Hand — xoay")]
    [SerializeField] private Transform hand_rotation;
    [Tooltip("Render/Hand — đặt vị trí: recoil + radius")]
    [SerializeField] private Transform hand_recoil;
    [Tooltip("Skin class cho tay phai")]
    [SerializeField] private Transform handR;
    [Tooltip("Skin class cho tay trai")]
    [SerializeField] private Transform handL;
    [Tooltip("Skin class cho chan phai")]
    [SerializeField] private Transform legR;
    [Tooltip("Skin class cho chan trai")]
    [SerializeField] private Transform legL;
    [Tooltip("Nơi hiển thị model tay phải (Item.model_R)")]
    [SerializeField] private Transform itemR;
    [Tooltip("Nơi hiển thị model tay trái (Item.model_L)")]
    [SerializeField] private Transform itemL;
    [Tooltip("Dữ liệu 'tay không' — dùng khi người chơi không cầm item nào")]
    [SerializeField] private Item emptyHand;

    [Tooltip("Animator của TAY — chỉ là nơi 'chạy' clip lấy từ Held Item Data (holding / attack / reload / equip). " +
             "KHÔNG cần AnimatorController (nếu có thì sẽ bị bỏ qua). Nên gắn ở Render/Hand")]
    [SerializeField] private Animator handAnimator;

    [Header("Hand Animator — layer 'Item' (Override Controller)")]
    [Tooltip("Controller của tay (layer Item). Trống = dùng controller đang gắn trên handAnimator")]
    [SerializeField] private RuntimeAnimatorController handBaseController;
    [Tooltip("4 clip base: phải đúng là clip đang dùng trong các state của layer Item. Item có clip riêng sẽ ghi đè các clip này")]
    [SerializeField] private AnimationClip holdBaseClip;
    [SerializeField] private AnimationClip attackBaseClip;
    [SerializeField] private AnimationClip reloadBaseClip;
    [SerializeField] private AnimationClip equipBaseClip;

    [Tooltip("Bool: true khi đang cầm item thật, false khi tay không (Empty Hand)")]
    [SerializeField] private string handHoldingParam = "IsHoldingItem";
    [SerializeField] private string handAttackTrigger = "ItemAttack";
    [SerializeField] private string handReloadTrigger = "ItemReload";
    [SerializeField] private string handEquipTrigger = "ItemEquip";

    [Header("Animator parameters — Body (bỏ trống / không tồn tại / sai kiểu trong controller thì bỏ qua)")]
    [SerializeField] private string animMoving = "Moving";    // bool
    [SerializeField] private string animSpeed = "Speed";      // float: tốc độ hiển thị
    [SerializeField] private string animWalkDir = "WalkDir";  // float: +1 đi về phía chuột, -1 đi lùi
    [SerializeField] private string animFallen = "Fallen";    // bool: nằm gục (giữ trạng thái)
    [SerializeField] private string animRunning = "Running";  // bool: đang sprint (Shift)
    [SerializeField] private string animStunned = "Stunned";  // bool: đang bị choáng
    [SerializeField] private string animTalking = "Talking";  // bool: đang thẩm vấn / chat NPC
    [SerializeField] private string animDeath = "Death";      // trigger: lúc ngã xuống
    [SerializeField] private string animSpawn = "Spawn";      // trigger: lúc xuất hiện / được hồi sinh
    [SerializeField] private string animHit = "Hit";          // trigger: bị trúng đòn

    [Header("Emotes — id = vị trí trong list, giá trị = tên Trigger trong Animator Body")]
    [SerializeField] private List<string> emoteTriggers = new List<string>();
    [SerializeField] private float emoteCooldown = 0.5f;
    public int EmoteCount => emoteTriggers.Count;

    /// <summary>
    /// Held Item Data — item đang được vẽ trên tay (item đang cầm, hoặc emptyHand nếu không cầm gì).
    /// Render model + animation tay đều đọc từ đây.
    /// </summary>
    public Item HeldItemData { get; private set; }

    /// <summary>Instance model tay phải đang hiển thị (chứa Muzzle / Particle của vũ khí).</summary>
    public Transform HeldModelR { get; private set; }
    public Transform HeldModelL { get; private set; }

    // Tên cũ — giữ lại để PlayerInventory (mặc áo giáp) tiếp tục dùng
    public Transform model_Hat => hat;
    public Transform model_Hair => hair;
    public Transform model_Body => armor;     // slot giáp thân = overlay Armor, không ghi đè skin Body
    public Transform model_Pant_L => bootL;
    public Transform model_Pant_R => bootR;
    public Transform HandItem => itemR;

    [SerializeField] public Transform minimapPart;

    [SerializeField] public Transform onTopDisplay;

    // ---------------------------------------------------------------------------
    // Fusion spawn callback — replaces IPunInstantiateMagicCallback.OnPhotonInstantiate
    // ---------------------------------------------------------------------------
    public override void Spawned()
    {
        PromptSystem.Register(this);   // gợi ý hồi sinh khi người chơi này ngã
        _class = Game.player_Class[ClassIndex];
        Debug.Log("Loaded Class " + _class.name);

        inventory = GetComponent<PlayerInventory>();
        health = GetComponent<HealthSystem>();
        health.HitVisual += OnHitVisual;

        // InitPlayer trước để PlayerUI sẵn sàng nhận UpdateInventory
        InitPlayer();

        foreach (ItemInstance item in _class.loadout)
            inventory.AddItem(item);

        PlaySpawn();

        // Stats theo class (HP/mana/giáp). Khi resume sau host migration thì giữ HP/mana đã copy từ snapshot.
        // Áp lại 1 lần nữa ở tick đầu tiên (FixedUpdateNetwork) để không bị Spawned của component khác
        // (HealthSystem) ghi đè về mặc định tuỳ thứ tự chạy.
        ApplyClassStats(!HostMigrationManager.IsResuming);
        _classStatsPending = true;

        fallen = false;

        // Nick + class lấy từ PlayerRegistry trên host (nguồn duy nhất). Client chỉ nhờ host xác nhận lại,
        // KHÔNG gửi giá trị từ PlayerPrefs: pref "PlayerNick" chưa từng được set (mọi người thành "Player"),
        // còn "SelectedClass" là của máy/instance này nên có thể trùng hoặc lệch với class đã chọn trong lobby.
        if (Object.HasInputAuthority) Rpc_MyInfo();
    }

    public override void Despawned(NetworkRunner runner, bool hasState)
    {
        PromptSystem.Unregister(this);
        if (health != null) health.HitVisual -= OnHitVisual;
    }

    private void OnDestroy() { PromptSystem.Unregister(this); }

    // ── IPromptSource: hồi sinh đồng đội đã ngã (người xem = người chơi local) ──
    private PromptGlow _reviveGlow;

    public Transform PromptPoint => transform;
    public float PromptRange => 1.5f;
    public string PromptGroup => "revive";

    public bool TryGetPrompt(Player viewer, out PromptInfo info)
    {
        info = default;
        if (viewer == null || viewer == this || !fallen) return false;

        PlayerInventory inv = viewer.GetComponent<PlayerInventory>();
        string nick = string.IsNullOrEmpty(PlayerNick.ToString()) ? "Player" : PlayerNick.ToString();

        info = inv != null && inv.HasMedkit()
            ? new PromptInfo { key = KeyCode.E, text = "Revive " + nick, holdTime = 5f }
            : new PromptInfo { key = KeyCode.None, text = "Need a Medkit to revive " + nick, holdTime = 0f };   // dòng thông tin: không phím
        return true;
    }

    public void OnPromptTriggered(Player viewer)
    {
        PlayerInventory inv = viewer != null ? viewer.GetComponent<PlayerInventory>() : null;
        if (inv != null) inv.TryRevive(this);
    }

    public void OnPromptNear(bool near) { }

    public void OnPromptHighlight(bool on)
    {
        if (_reviveGlow == null) _reviveGlow = PromptGlow.Ensure(gameObject);
        _reviveGlow.SetVisible(on);
    }

    // Được gọi khi ClassIndex/PlayerNick thay đổi SAU khi Spawned() đã chạy
    // (do Rpc_MyInfo từ client gửi lên host) — áp dụng lại visual của class
    public void ApplyClass() { ApplyClass(ClassIndex); }

    private bool _classStatsPending;

    /// <summary>
    /// Áp stats của _class. Thứ tự quan trọng: base armor/defense/regen phải set TRƯỚC calculateArmor
    /// (calculateArmor tính MaxArmor = baseArmor + giáp đang mặc), nếu không MaxArmor chỉ là default của HealthSystem (50).
    /// resetVitals = true: đặt lại HP / mana / giáp hiện tại về đầy (chỉ host ghi; client nhận qua replication).
    /// </summary>
    private void ApplyClassStats(bool resetVitals)
    {
        if (_class == null) return;

        moveSpeed = _class.speed;
        maxSpeed = _class.maxSpeed;
        range = _class.range;
        MaxMana = _class.mana;
        cash = _class.cash;

        if (health == null) return;

        health.SetBaseDefense((int)_class.defense);
        health.SetBaseArmor(_class.armor);
        health.SetBaseRegenArmor(Mathf.RoundToInt(_class.regenArmor));
        if (inventory != null) health.calculateArmor(inventory.Armor, inventory.holdingItem);

        if (resetVitals)
        {
            _currentMana = EffectiveMaxMana;                 // chỉ ghi trên host (setter)
            health.SetMaxHealth((int)_class.health);         // chỉ có tác dụng trên state authority (đã gồm bonus MaxHP)
            health.SetHealth((int)health.MaxHealth);
            health.SetArmor((int)_class.armorStart);           // bắt đầu với giáp đầy
        }
    }

    /// <summary>
    /// Áp class theo index truyền vào (không đọc [Networked] ClassIndex vì có thể chưa replicate kịp).
    /// Áp đủ stats: HP / giáp / def (host ghi HP, client nhận qua replication), mana, tốc độ, cash.
    /// Loadout KHÔNG đổi ở đây (item của class cũ đã nằm trong inventory).
    /// </summary>
    public void ApplyClass(int index)
    {
        if (Game.player_Class == null || index < 0 || index >= Game.player_Class.Length) return;
        _class = Game.player_Class[index];

        // Visual model theo class (skin do Animator đảm nhiệm)
        ApplyClassVisual();

        ApplyClassStats(true);

        Debug.Log($"[Player] ApplyClass: {_class.name} (index {index})");
    }

    // Client → Host: nhờ host xác nhận lại nick + class của người chơi này.
    // Host lấy từ PlayerRegistry (nguồn duy nhất), không tin dữ liệu do client gửi.
    [Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority)]
    private void Rpc_MyInfo()
    {
        string nick = PlayerNick.ToString();
        int classIndex = ClassIndex;
        if (PlayerRegistry.Instance != null && PlayerRegistry.Instance.TryGet(Object.InputAuthority, out LobbyPlayerData data))
        {
            nick = data.Nick.ToString();
            classIndex = data.ClassIndex;
        }
        if (string.IsNullOrEmpty(nick)) nick = "Player";
        if (Game.player_Class != null && Game.player_Class.Length > 0)
            classIndex = Mathf.Clamp(classIndex, 0, Game.player_Class.Length - 1);

        // Ghi lại vào [Networked] — Fusion replicate sang mọi client
        PlayerNick = new NetworkString<_32>(nick);
        if (classIndex != ClassIndex)
            ClassIndex = classIndex;

        // Cập nhật dict tĩnh trên host để các hệ thống khác đọc được
        LobbyNetworkManager.PlayerNickNames[Object.InputAuthority] = nick;
        LobbyNetworkManager.PlayerAvatars[Object.InputAuthority] = classIndex;

        Debug.Log($"[Player] Rpc_MyInfo host received: {nick} class={classIndex}");

        // Thông báo cho mọi client cập nhật
        Rpc_ApplyMyInfo(nick, classIndex);
    }

    // Host → All: nick/class chính thức đã được host xác nhận
    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    private void Rpc_ApplyMyInfo(string nick, int classIndex)
    {
        gameObject.name = nick;
        LobbyNetworkManager.PlayerNickNames[Object.InputAuthority] = nick;
        LobbyNetworkManager.PlayerAvatars[Object.InputAuthority] = classIndex;

        // Áp lại class nếu khác class đang dùng. So theo _class (không so với ClassIndex): trên host
        // Rpc_MyInfo đã ghi ClassIndex trước đó nên so ClassIndex sẽ không bao giờ áp lại; trên client
        // ClassIndex có thể chưa replicate kịp. ClassIndex là [Networked] nên chỉ host được ghi.
        if (Game.player_Class != null && classIndex >= 0 && classIndex < Game.player_Class.Length
            && (_class == null || _class != Game.player_Class[classIndex]))
        {
            if (Object.HasStateAuthority) ClassIndex = classIndex;
            if (animator != null) ApplyClass(classIndex);
        }

        Debug.Log($"[Player] Applied info: {nick} class={classIndex}");
    }

    // ---------------------------------------------------------------------------
    // Shared initialisation (called from Spawned so the class is ready)
    // ---------------------------------------------------------------------------
    private void InitPlayer()
    {
        if (Object.HasInputAuthority)
            Destroy(minimapPart.gameObject);

        // Đọc nick từ [Networked] PlayerNick — được host set khi spawn,
        // Fusion replicate sang mọi client. Không phụ thuộc dict tĩnh.
        string ownerNick = PlayerNick.ToString();
        if (string.IsNullOrEmpty(ownerNick)) ownerNick = "Player";

        gameObject.name = ownerNick;

        rb = GetComponent<Rigidbody2D>();
        skin = GetComponent<SpriteRenderer>();
        player_collider = GetComponent<BoxCollider2D>();
        inventory = GetComponent<PlayerInventory>();

        ValidateRig();
        ApplyClassVisual();
        CacheAnimatorParams();
        SetHeldItem(null);   // chưa cầm gì → hiển thị tay không (emptyHand)

        Tilemap tilemap = GetComponent<Tilemap>();
        if (tilemap != null)
            cellSize = tilemap.layoutGrid.cellSize.x;

        rb.gravityScale = 0;
        rb.freezeRotation = true;
        // Di chuyển do code điều khiển theo network tick → kinematic, không để
        // physics tự cộng dồn velocity lệch với Fusion.
        rb.bodyType = RigidbodyType2D.Kinematic;
        rb.linearVelocity = Vector2.zero;
        rb.interpolation = RigidbodyInterpolation2D.None;

        // Lấy collider vật lý (không phải trigger) của Player, kể cả khi nằm ở object con
        _col = null;
        foreach (Collider2D c in GetComponentsInChildren<Collider2D>())
        {
            if (!c.isTrigger) { _col = c; break; }
        }
        if (_col == null)
            Debug.LogError("[Player] Không tìm thấy Collider2D (non-trigger) → player sẽ đi xuyên vật cản!", this);

        // Chỉ chặn bởi địa hình. Bỏ Player/Enemy để dự đoán trên client luôn
        // trùng host (vị trí enemy/người khác ở mỗi máy hơi khác nhau).
        int mask = Physics2D.GetLayerCollisionMask(gameObject.layer);
        int playerLayer = LayerMask.NameToLayer("Player");
        int enemyLayer = LayerMask.NameToLayer("Enemy");
        if (playerLayer >= 0) mask &= ~(1 << playerLayer);
        if (enemyLayer >= 0) mask &= ~(1 << enemyLayer);
        Debug.Log($"[Player] Move collision: playerLayer={LayerMask.LayerToName(gameObject.layer)} mask={mask} collider={(_col != null ? _col.GetType().Name : "NONE")}");
        _moveFilter = new ContactFilter2D { useTriggers = false };
        _moveFilter.SetLayerMask(mask);
        cam = Camera.main;
        targetVision = vision;

        transform.SetParent(Game.g_players.transform);
        healthBar = onTopDisplay.Find("HealthBar").GetComponent<UnityEngine.UI.Slider>();

        if (Object.HasInputAuthority)
        {
            // Dùng ownerNick đã đọc từ SessionProperty ở trên
            transform.name = ownerNick;
            Debug.Log($"[Player] Local player name: {ownerNick}");

            Transform UI = GameObject.Find("PlayerUI").transform;
            Transform UICam = GameObject.Find("UICam").transform;

            Transform Stats = UI.Find("PlayerStats");
            PlayerUI playerUI = Stats.GetComponent<PlayerUI>();
            playerUI.enabled = true;
            Stats.Find("UI").gameObject.SetActive(true);
            playerUI.InitPlayer(gameObject);   // thay thế Current_Player = gameObject

            UI.Find("Loadout").GetComponent<LoadOut>().gameObject.SetActive(true);

            renderPart = gameObject.transform.Find("Render").Find("Model");

            UICam.Find("MinimapCam").GetComponent<FollowObject>().TargetObject = renderPart.gameObject;
            UICam.Find("PlayerTrackerCam").GetComponent<FollowObject>().TargetObject = model.gameObject;

            Game.localPlayer = transform.gameObject;
        }
        else
        {
            onTopDisplay.Find("HealthBar").gameObject.SetActive(true);
        }

        onTopDisplay.Find("NameTag").GetComponent<TextMeshProUGUI>().SetText(ownerNick);
        onTopDisplay.Find("NameTag").gameObject.SetActive(true);

        health.calculateArmor(inventory.Armor, inventory.holdingItem);
    }

    private void Awake()
    {

    }

    // Start() is intentionally empty — setup is done in Spawned() → InitPlayer()
    void Start() { }

    // Fusion gọi Render() mỗi frame — chỉ cập nhật UI nhẹ
    public override void Render()
    {
        if (health == null || healthBar == null) return;
        healthBar.value = (float)health.CurrentHealth / (float)health.MaxHealth;
    }

    void Update()
    {
        if (health == null || healthBar == null || rb == null) return;
        if (!Object.HasInputAuthority) return;

        SyncTalking();
        if (fallen) return;

        InteractionSystem.Tick(this);

        // Zoom theo việc đang di chuyển hay không
        bool moving = new Vector2(Input.GetAxisRaw("Horizontal"), Input.GetAxisRaw("Vertical")).sqrMagnitude > 0.01f
                      && !PlayerUI.isChatting;
        if (moving)
            targetVision = Mathf.Max(range + minVision, range + maxVision - moveZoomDecrease);
        else
            targetVision = range + maxVision;

        vision = Mathf.Lerp(vision, targetVision * cellSize, 1f - Mathf.Exp(-zoomSpeed * Time.deltaTime));
    }

    // Camera + animation chạy ở LateUpdate: lúc này NetworkTransform đã nội suy xong
    // vị trí hiển thị, nên camera/chân/tay bám theo vị trí mượt thay vì vị trí tick.
    void LateUpdate()
    {
        if (health == null || healthBar == null || rb == null || _class == null) return;

        Vector2 pos = transform.position;
        float dt = Time.deltaTime;

        // Vận tốc hiển thị = đạo hàm vị trí đã nội suy (đúng cho cả máy khác)
        if (!_visualInit) { _lastVisualPos = pos; _visualInit = true; }
        if (dt > 0.0001f)
        {
            Vector2 raw = (pos - _lastVisualPos) / dt;
            _visualVelocity = Vector2.Lerp(_visualVelocity, raw, 1f - Mathf.Exp(-25f * dt));
        }
        _lastVisualPos = pos;

        // Chuột: máy mình lấy trực tiếp, máy khác lấy AimPos từ mạng
        if (Object.HasInputAuthority && cam != null)
            mousePosition = cam.ScreenToWorldPoint(Input.mousePosition);
        else
            mousePosition = AimPos;

        AnimateVisual(pos, dt);

        if (Object.HasInputAuthority && !fallen)
            UpdateCamera(pos, dt);

        // Xe bám người lái NGAY trong LateUpdate này, cùng `pos` (đã nội suy) với camera/animation → không trễ / lệch frame
        if (IsDriving) CurrentVehicle.SnapToDriver(VisualPosition);
    }

    private Vector3 _camShakeOffset;

    private void UpdateCamera(Vector2 pos, float dt)
    {
        if (cam == null) return;

        cam.transform.position -= _camShakeOffset;   // gỡ độ rung frame trước để nội suy camera không bị nhiễm rung

        Vector3 mouseWorld = cam.ScreenToWorldPoint(Input.mousePosition);
        Vector2 toMouse = (Vector2)mouseWorld - pos;

        // Menu đang mở: chuột dùng để thao tác UI nên camera không được trượt theo chuột (vẫn bám người chơi)
        bool menuOpen = PlayerUI.inInventory || PlayerUI.inShop || InteractionHUD.InterrogationOpen;
        if (!menuOpen)
        {
            Vector2 desiredOffset = Vector2.ClampMagnitude(toMouse * 0.35f, lookAheadDistance);
            currentLookOffset = Vector2.Lerp(currentLookOffset, desiredOffset, 1f - Mathf.Exp(-lookSmooth * dt));
        }
        else if (recenterLookWhenMenuOpen)
        {
            currentLookOffset = Vector2.Lerp(currentLookOffset, Vector2.zero, 1f - Mathf.Exp(-lookSmooth * dt));
        }

        // Dịch camera về hướng đang chạy (cộng với lệch theo chuột). Dùng vận tốc hiển thị đã nội suy nên mượt cả khi lag mạng.
        Vector2 moveTarget = moveLookAheadTime > 0f
            ? Vector2.ClampMagnitude(_visualVelocity * moveLookAheadTime, moveLookAheadMax)
            : Vector2.zero;
        currentMoveOffset = Vector2.Lerp(currentMoveOffset, moveTarget, 1f - Mathf.Exp(-moveLookSmooth * dt));

        Vector2 totalOffset = Vector2.ClampMagnitude(currentLookOffset + currentMoveOffset, lookAheadDistance + moveLookAheadMax);
        Vector3 targetCamPos = new Vector3(pos.x + totalOffset.x, pos.y + totalOffset.y, -10f);
        cam.transform.position = Vector3.Lerp(cam.transform.position, targetCamPos, 1f - Mathf.Exp(-10f * dt));

        // Rung camera (vụ nổ của AreaAttack...): cộng sau nội suy, frame sau gỡ ra ở đầu hàm
        _camShakeOffset = (Vector3)CameraShake.Sample(dt);
        cam.transform.position += _camShakeOffset;

        if (cam.orthographic)
            cam.orthographicSize = Mathf.Lerp(cam.orthographicSize, vision, 1f - Mathf.Exp(-zoomSpeed * dt));
        else
            cam.fieldOfView = Mathf.Lerp(cam.fieldOfView, vision * zoomSpeed, 1f - Mathf.Exp(-zoomSpeed * dt));
    }

    private void AnimateVisual(Vector2 pos, float dt)
    {
        Vector3 mousePos = mousePosition;
        if (fallen)
        {
            //model.localRotation = Quaternion.Euler(0f, 0f, 90f);
            SetAnimatorState(false, 0f, 1f, true, false, false, false);
            return;
        }
        //model.localRotation = Quaternion.identity;

        // Ngồi trên xe (lái / khách): luôn "đứng yên" với Animator → không phát animation đi bộ / tiếng bước chân
        bool inVehicle = VehicleSeat != 0 && CurrentVehicle != null;
        isMoving = !inVehicle && _visualVelocity.magnitude > 0.2f;
        float forward = _visualVelocity.x < 0 ? -1f : 1f;

        // Chân / thân do Animator điều khiển: +1 = đi về phía chuột, -1 = đi lùi
        SetAnimatorState(isMoving, inVehicle ? 0f : _visualVelocity.magnitude, (forward * inverse) * (moveSpeed / Mathf.Max(_class.feetStep, 0.01f)), false,
                         isMoving && IsSprinting, IsStunnedNow, IsTalking);

        // Flip model và tay theo hướng chuột
        Vector3 localScale = hand.localScale;
        Vector3 scale = model.localScale;

        if (mousePosition.x > pos.x)
        { scale.x = 1f; inverse = 1f; localScale.y = Mathf.Abs(localScale.y); }
        else
        { scale.x = -1f; inverse = -1f; localScale.y = -Mathf.Abs(localScale.y); }

        model.localScale = scale;
        hand.localScale = localScale;

        recoilOffset = Mathf.Lerp(recoilOffset, 0f, 1f - Mathf.Exp(-recoilRecoverySpeed * dt));
        currentSwing = Mathf.MoveTowards(currentSwing, targetSwing, swingSpeed * dt);
        if (currentSwing == targetSwing) targetSwing = 0f;

        Vector3 direction = mousePos - (Vector3)pos;

        float angle = Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg;
        lookDir = angle;

        // Mang NPC / lái xe: tay thả xuôi theo hướng người nhìn (trái / phải), không xoay theo chuột
        float handAngle = HandsBusy ? (inverse > 0f ? 0f : 180f) : angle + (currentSwing + swingOffset) * -1f * inverse;

        Quaternion handPre_Rotation = Quaternion.Lerp(
            hand_rotation.rotation,
            Quaternion.Euler(
                0f,
                0f,
                handAngle
            ),
            1f - Mathf.Exp(-rotationSpeed * 1.1f * dt)
        );

        float offset_X = 0f;
        float offset_Y = 0f;

        if (inventory.holdingItem != null && !HandsBusy)
        {
            offset_X = inventory.holdingItem.itemRef.handOffset_X;
            offset_Y = inventory.holdingItem.itemRef.handOffset_Y;
        }

        hand_recoil.localPosition = new Vector2(recoilOffset + offset_X, offset_Y);
        hand_rotation.rotation = handPre_Rotation;
    }

    // ---------------------------------------------------------------------------
    // Animator / skin
    // ---------------------------------------------------------------------------

    // model + hand bắt buộc (AnimateVisual dùng mỗi frame); phần còn lại chỉ cảnh báo
    private void ValidateRig()
    {
        if (model == null) Debug.LogError("[Player] Thiếu reference 'Model' (Render/Model).", this);
        if (hand == null) Debug.LogError("[Player] Thiếu reference 'Hand' (Render/Hand).", this);
        if (animator == null) Debug.LogWarning("[Player] Chưa gán Animator — chân/thân sẽ không animate.", this);
        if (hat == null || hair == null || armor == null || bootR == null || bootL == null)
            Debug.LogWarning("[Player] Thiếu Hat/Hair/Armor/BootR/BootL — đồ giáp sẽ lỗi khi mặc.", this);
        if (itemR == null && itemL == null) Debug.LogWarning("[Player] Chưa gán ItemR/ItemL — không hiển thị item cầm tay.", this);
        if (emptyHand == null) Debug.LogWarning("[Player] Chưa gán emptyHand — tay không sẽ không có model.", this);
    }

    /// <summary>
    /// Cache tên + kiểu parameter của một Animator. Parameter không có / sai kiểu thì bỏ qua,
    /// nên controller thiếu trigger nào cũng không lỗi.
    /// </summary>
    private sealed class AnimParams
    {
        private Animator _a;
        private readonly Dictionary<int, AnimatorControllerParameterType> _types = new Dictionary<int, AnimatorControllerParameterType>();

        public void Bind(Animator a)
        {
            _a = a;
            _types.Clear();
            if (a == null || a.runtimeAnimatorController == null) return;
            foreach (AnimatorControllerParameter p in a.parameters) _types[p.nameHash] = p.type;
        }

        private bool Has(string name, AnimatorControllerParameterType type)
        {
            return _a != null && !string.IsNullOrEmpty(name)
                && _types.TryGetValue(Animator.StringToHash(name), out AnimatorControllerParameterType t) && t == type;
        }

        public void Bool(string name, bool v) { if (Has(name, AnimatorControllerParameterType.Bool)) _a.SetBool(name, v); }
        public void Float(string name, float v) { if (Has(name, AnimatorControllerParameterType.Float)) _a.SetFloat(name, v); }
        public void Trigger(string name) { if (Has(name, AnimatorControllerParameterType.Trigger)) _a.SetTrigger(name); }
        public void ResetTrigger(string name) { if (Has(name, AnimatorControllerParameterType.Trigger)) _a.ResetTrigger(name); }
    }

    private readonly AnimParams _bodyAnim = new AnimParams();

    private void CacheAnimatorParams()
    {
        _bodyAnim.Bind(animator);
    }

    private void SetAnimatorState(bool moving, float speed, float walkDir, bool isFallen,
                                  bool running, bool stunned, bool talking)
    {
        if (animator == null) return;
        _bodyAnim.Bool(animMoving, moving);
        _bodyAnim.Float(animSpeed, speed);
        _bodyAnim.Float(animWalkDir, walkDir);
        _bodyAnim.Bool(animFallen, isFallen);
        _bodyAnim.Bool(animRunning, running);
        _bodyAnim.Bool(animStunned, stunned);
        _bodyAnim.Bool(animTalking, talking);
    }

    // ── Trigger body ────────────────────────────────────────────────────────
    private void PlaySpawn()
    {
        _bodyAnim.ResetTrigger(animDeath);
        _bodyAnim.Trigger(animSpawn);
    }

    private void PlayDeath()
    {
        _bodyAnim.ResetTrigger(animHit);
        _bodyAnim.ResetTrigger(animSpawn);
        _bodyAnim.Trigger(animDeath);
    }

    private void OnHitVisual()
    {
        if (fallen) return;
        _bodyAnim.Trigger(animHit);
    }

    // ── Animation tay: AnimatorOverrideController, layer "Item" ─────────────
    // Controller của tay có layer Item với 4 state (Hold / Attack / Reload / Equip) dùng 4 clip base.
    // Khi đổi item, clip của Held Item Data (Item.holdAnimation / attackAnimation / ...) ghi đè clip base.
    // Parameter: IsHoldingItem (bool) + ItemAttack / ItemReload / ItemEquip (trigger).
    private readonly AnimParams _handAnim = new AnimParams();
    private AnimatorOverrideController _handOverride;
    private readonly List<KeyValuePair<AnimationClip, AnimationClip>> _overrideBuf =
        new List<KeyValuePair<AnimationClip, AnimationClip>>();

    public void PlayHandAttack() { PlayHandTrigger(HeldItemData != null ? HeldItemData.attackAnimation : null, handAttackTrigger); }
    public void PlayHandReload() { PlayHandTrigger(HeldItemData != null ? HeldItemData.reloadAnimation : null, handReloadTrigger); }

    private void EnsureHandOverride()
    {
        if (_handOverride != null || handAnimator == null) return;

        RuntimeAnimatorController baseCtrl = handBaseController != null
            ? handBaseController : handAnimator.runtimeAnimatorController;
        if (baseCtrl == null)
        {
            Debug.LogWarning("[Player] handAnimator chưa có Animator Controller (layer Item) — tay sẽ không animate.", this);
            return;
        }

        _handOverride = new AnimatorOverrideController(baseCtrl) { name = baseCtrl.name + "_ItemOverride" };
        handAnimator.runtimeAnimatorController = _handOverride;
        _handAnim.Bind(handAnimator);
    }

    /// <summary>Ghi đè 4 clip base bằng clip của item. Item thiếu clip nào thì giữ clip base của state đó.</summary>
    private void ApplyHandClips(Item data)
    {
        if (_handOverride == null) return;

        AnimationClip hold = data != null ? data.holdAnimation : null;
        if (hold == null && emptyHand != null) hold = emptyHand.holdAnimation;   // thiếu hold → dùng của Empty Hand
        AnimationClip attack = data != null ? data.attackAnimation : null;
        AnimationClip reload = data != null ? data.reloadAnimation : null;
        AnimationClip equip = data != null ? data.equipAnimation : null;

        _overrideBuf.Clear();
        _handOverride.GetOverrides(_overrideBuf);
        for (int i = 0; i < _overrideBuf.Count; i++)
        {
            AnimationClip src = _overrideBuf[i].Key;
            AnimationClip rep = null;
            if (src == holdBaseClip) rep = hold;
            else if (src == attackBaseClip) rep = attack;
            else if (src == reloadBaseClip) rep = reload;
            else if (src == equipBaseClip) rep = equip;

            _overrideBuf[i] = new KeyValuePair<AnimationClip, AnimationClip>(src, rep != null ? rep : src);
        }
        _handOverride.ApplyOverrides(_overrideBuf);
    }

    private void ResetHandTriggers()
    {
        _handAnim.ResetTrigger(handAttackTrigger);
        _handAnim.ResetTrigger(handReloadTrigger);
        _handAnim.ResetTrigger(handEquipTrigger);
    }

    /// <summary>Item không có clip cho hành động này thì không phát gì.</summary>
    private void PlayHandTrigger(AnimationClip clip, string trigger)
    {
        if (clip == null || handAnimator == null || _handOverride == null) return;
        ResetHandTriggers();
        _handAnim.Trigger(trigger);
    }

    // ── Emote ───────────────────────────────────────────────────────────────
    /// <summary>
    /// Gọi từ UI / phím: gửi id emote (vị trí trong list emoteTriggers). Chỉ máy có input authority gọi được;
    /// mọi máy sẽ phát Trigger tương ứng trên Animator Body. Trả về false nếu bị chặn (cooldown, choáng, nằm gục, id sai).
    /// </summary>
    public bool RequestEmote(int id)
    {
        if (!IsNetReady || !Object.HasInputAuthority) return false;
        if (id < 0 || id >= emoteTriggers.Count) return false;
        if (fallen || IsStunnedNow) return false;
        if (Time.time < _nextEmoteTime) return false;

        _nextEmoteTime = Time.time + emoteCooldown;
        Rpc_Emote(id);
        return true;
    }

    [Rpc(RpcSources.InputAuthority, RpcTargets.All)]
    private void Rpc_Emote(int id)
    {
        if (id < 0 || id >= emoteTriggers.Count || fallen) return;
        _bodyAnim.Trigger(emoteTriggers[id]);
    }

    // ── Talking (thẩm vấn) ──────────────────────────────────────────────────
    // InteractionHUD.InterrogationOpen chỉ có trên máy người chơi → báo lên host để replicate cho mọi máy.
    private void SyncTalking()
    {
        bool talking = InteractionHUD.InterrogationOpen && !fallen;
        if (talking == _talkingSent) return;
        _talkingSent = talking;

        if (Object.HasStateAuthority) IsTalking = talking;
        else Rpc_SetTalking(talking);
    }

    [Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority)]
    private void Rpc_SetTalking(bool talking) { IsTalking = talking; }

    /// <summary>Skin theo class: sprite luôn áp; đổi AnimatorController nếu class có cấu hình (không thì giữ controller của prefab).</summary>
    private void ApplyClassVisual()
    {
        if (_class == null) return;

        // Sprite luôn áp, không phụ thuộc controller
        SetSprite(body, _class.Body);
        SetSprite(hair, _class.Hair);
        SetSprite(legL, _class.Leg);
        SetSprite(legR, _class.Leg);
        SetSprite(handL, _class.Hand);
        SetSprite(handR, _class.Hand);

        if (animator == null) return;
        if (_class.animatorController != null && animator.runtimeAnimatorController != _class.animatorController)
        {
            animator.runtimeAnimatorController = _class.animatorController;
            CacheAnimatorParams();
            if (!fallen) PlaySpawn();   // đổi controller reset state → phát lại Spawn
        }
    }

    private static void SetSprite(Transform t, Sprite s)
    {
        if (t == null || s == null) return;   // field trống hoặc class không có sprite → giữ sprite của prefab
        SpriteRenderer sr = t.GetComponent<SpriteRenderer>();
        if (sr != null) sr.sprite = s;
    }

    // ---------------------------------------------------------------------------
    // Held hand: vẽ item cầm tay (hoặc emptyHand) vào ItemR / ItemL
    // ---------------------------------------------------------------------------

    /// <summary>
    /// Đặt item hiển thị trên tay. `item == null` (không cầm gì) → dùng emptyHand để tay không vẫn có model.
    /// Gọi lại với cùng item thì không dựng lại.
    /// </summary>
    public void SetHeldItem(Item item)
    {
        Item data = item != null ? item : emptyHand;   // null (bỏ cầm / unequip) → Empty Hand
        if (data == HeldItemData && _heldBuilt) return;
        bool changed = HeldItemData != null;   // lần dựng đầu tiên (lúc spawn) thì không phát Equip
        HeldItemData = data;
        _heldBuilt = true;

        // Render: model trên tay đọc từ Held Item Data
        HeldModelR = BuildHeldModel(itemR, data != null ? data.HeldModelR : null, data != null ? data.heldModelOffset : Vector2.zero, data);
        HeldModelL = BuildHeldModel(itemL, data != null ? data.model_L : null, data != null ? data.heldModelOffset_L : Vector2.zero, data);

        // Animation: clip của Held Item Data ghi đè clip base trong layer Item.
        // Item thiếu holdAnimation thì dùng holdAnimation của Empty Hand để tay không bị đứng yên.
        EnsureHandOverride();
        ApplyHandClips(data);
        if (handAnimator != null && _handOverride != null && handAnimator.isActiveAndEnabled)
            handAnimator.Update(0f);   // áp clip mới ngay, tránh giật pose 1 frame

        ResetHandTriggers();
        _handAnim.Bool(handHoldingParam, item != null);   // true = đang cầm item thật, false = tay không
        if (changed && data != null) PlayHandTrigger(data.equipAnimation, handEquipTrigger);
    }

    private bool _heldBuilt;

    private static Transform BuildHeldModel(Transform slot, GameObject prefab, Vector2 offset, Item owner)
    {
        if (slot == null) return null;

        foreach (Transform child in slot) Destroy(child.gameObject);
        if (prefab == null) return null;

        GameObject go = Instantiate(prefab, slot);
        go.name = "Model";
        ItemIconModel.Apply(go, owner);                  // model thuần icon: sprite lấy từ Item.icon
        go.transform.localPosition += (Vector3)offset;   // Item.heldModelOffset: dịch model khi root prefab không ở giữa

        // Vẽ sau (dưới) bàn tay nếu HandR/HandL có SpriteRenderer, như cách cũ
        SpriteRenderer handSr = slot.parent != null ? slot.parent.GetComponent<SpriteRenderer>() : null;
        SpriteRenderer sr = go.GetComponent<SpriteRenderer>();
        if (handSr != null && sr != null) sr.sortingOrder = handSr.sortingOrder - 1;

        return go.transform;
    }

    // Fusion gọi FixedUpdateNetwork mỗi network tick — logic di chuyển nằm ở đây.
    // Chỉ dùng state [Networked] + Runner.DeltaTime nên chạy lại (resim) luôn cho cùng kết quả.
    public override void FixedUpdateNetwork()
    {
        if (health == null || rb == null || _class == null) return;

        // Tick đầu tiên: mọi Spawned() đã chạy xong → áp lại stats class (chống bị HealthSystem.Spawned ghi đè)
        if (_classStatsPending)
        {
            _classStatsPending = false;
            if (Object.HasStateAuthority) ApplyClassStats(!HostMigrationManager.IsResuming);
        }

        if (Object.HasStateAuthority)
        {
            if (health.CurrentHealth <= 0 && !fallen)
            {
                fallen = true;
                Rpc_Fallen(true);
            }
        }

        if (inventory.holdingItem != null && inventory.holdingItem.itemRef != null)
        {
            range = _class.range + inventory.holdingItem.itemRef.range;
            moveSpeed = _class.speed + inventory.holdingItem.itemRef.speed;
            maxSpeed = _class.maxSpeed + inventory.holdingItem.itemRef.speed;
        }
        else
        {
            range = _class.range;
            moveSpeed = _class.speed;
            maxSpeed = _class.maxSpeed;
        }

        // SpeedBoost (passive item / buff / debuff): (tốc độ + flat) × (1 + %), không âm
        moveSpeed = Mathf.Max(0f, health.GetValue(ModifyKeys.SpeedBoost, moveSpeed));
        maxSpeed  = Mathf.Max(0f, health.GetValue(ModifyKeys.SpeedBoost, maxSpeed));

        // Lái xe: nhanh hơn, không bị chậm vì mang NPC (NPC ngồi ghế khách)
        // Đang lái: tốc độ do XE quyết định (độc lập class / item / buff của Player)
        Vehicle veh = IsDriving ? CurrentVehicle : null;
        bool driving = veh != null;
        float accel = acceleration, decel = deceleration;
        if (driving) { maxSpeed = veh.CurrentMaxSpeed; accel = veh.acceleration; decel = veh.deceleration; }
        else if (IsCarrying) maxSpeed *= carrySpeedMultiplier;   // mang NPC thì chậm lại

        float dt = Runner.DeltaTime;

        if (fallen)
        {
            NetVelocity = Vector2.zero;
            IsSprinting = false;
            return;
        }

        // Ngồi ghế khách: đứng yên theo xe, không nhận input di chuyển
        if (VehicleSeat == 2 && CurrentVehicle != null)
        {
            Vector2 seat = CurrentVehicle.PassengerTickPosition;   // logic tick: dùng vị trí tick, không dùng vị trí nội suy
            NetVelocity = Vector2.zero;
            IsSprinting = false;
            TickMana(Runner.DeltaTime, false);
            transform.position = new Vector3(seat.x, seat.y, transform.position.z);
            rb.position = seat;
            return;
        }

        // ── Input ───────────────────────────────────────────────────────────
        Vector2 move = Vector2.zero;
        bool wantDash = false;
        bool wantSprint = false;
        if (GetInput(out PlayerNetworkInput input))
        {
            move = Vector2.ClampMagnitude(input.Movement, 1f);
            AimPos = input.MouseWorldPos;
            wantDash = input.Dash;
            wantSprint = input.Sprint;
        }
        movement = move;

        Vector2 pos = transform.position;
        bool stunned = StunTimer.IsRunning && !StunTimer.Expired(Runner);
        bool dashing = DashTimer.IsRunning && !DashTimer.Expired(Runner);

        // ── Dash ────────────────────────────────────────────────────────────
        if (wantDash && !IsCarrying && !driving && !dashing && !stunned
            && DashCooldownTimer.ExpiredOrNotRunning(Runner)
            && _currentMana >= dashManaConsume)
        {
            Vector2 dir;
            if (move.sqrMagnitude > 0.01f) dir = move.normalized;
            else if (NetVelocity.sqrMagnitude > 0.25f) dir = NetVelocity.normalized;
            else dir = ((Vector2)AimPos - pos).normalized;
            if (dir.sqrMagnitude < 0.0001f) dir = Vector2.right;

            // Mana chỉ trừ trên host (client nhận lại qua Rpc_UpdateMana) → không bị trừ 2 lần khi resim
            if (Object.HasStateAuthority) ConsumeMana(dashManaConsume);

            DashDir = dir;
            DashTimer = TickTimer.CreateFromSeconds(Runner, dashDuration);
            DashCooldownTimer = TickTimer.CreateFromSeconds(Runner, dashCooldown);
            dashing = true;
        }

        // ── Sprint (giữ Shift): tiêu mana mỗi tick; hết mana thì tự dừng ────
        // Đã sprint thì chạy tới khi mana = 0, chưa sprint thì cần >= sprintMinMana mới bắt đầu.
        bool sprinting = wantSprint && move.sqrMagnitude > 0.01f
                         && !IsCarrying && !driving && !stunned && !dashing
                         && (IsSprinting ? _currentMana > 0f : _currentMana >= _class.sprintMinMana);
        IsSprinting = sprinting;
        if (sprinting) maxSpeed *= _class.sprintSpeedMultiplier;

        TickMana(dt, sprinting);

        // ── Vận tốc (độc lập frame-rate/tick-rate) ──────────────────────────
        Vector2 vel = NetVelocity;
        if (dashing)
        {
            vel = DashDir * dashSpeed;
        }
        else if (!stunned && move.sqrMagnitude > 0.0001f)
        {
            vel = Vector2.Lerp(vel, move.normalized * maxSpeed, 1f - Mathf.Exp(-accel * dt));
        }
        else
        {
            vel = Vector2.Lerp(vel, Vector2.zero, 1f - Mathf.Exp(-decel * dt));
        }

        // ── Di chuyển + va chạm, tách từng trục để trượt dọc tường ──────────
        Vector2 delta = vel * dt;
        pos = SweepAxis(pos, new Vector2(delta.x, 0f), out bool blockedX);
        pos = SweepAxis(pos, new Vector2(0f, delta.y), out bool blockedY);
        if (blockedX) vel.x = 0f;
        if (blockedY) vel.y = 0f;

        if (maxBounds.x >= minBounds.x && maxBounds.y >= minBounds.y)
        {
            pos.x = Mathf.Clamp(pos.x, minBounds.x, maxBounds.x);
            pos.y = Mathf.Clamp(pos.y, minBounds.y, maxBounds.y);
        }

        NetVelocity = vel;
        transform.position = new Vector3(pos.x, pos.y, transform.position.z);
        rb.position = pos;
    }

    // Mana theo network tick — chỉ host ghi (client nhận NetMana qua replication).
    private void TickMana(float dt, bool sprinting)
    {
        if (!Object.HasStateAuthority) return;

        if (sprinting)
        {
            _currentMana -= _class.sprintManaPerSecond * dt;
            DelayManaRegen();
            return;
        }

        float maxMana = EffectiveMaxMana;
        if (_currentMana > maxMana) _currentMana = maxMana;   // MaxMP giảm (gỡ đồ / hết buff) thì cắt mana dư

        if (_currentMana < maxMana && _manaRegenTimer.ExpiredOrNotRunning(Runner))
            _currentMana += Mathf.Max(0f, health.GetValue(ModifyKeys.ManaRegenBoost, _class.manaRegenPerSecond)) * dt;
    }

    private void DelayManaRegen()
    {
        if (_class == null || Runner == null) return;
        _manaRegenTimer = TickTimer.CreateFromSeconds(Runner, _class.manaRegenDelay);
    }

    // Quét collider theo 1 trục, dừng sát vật cản (chừa collisionSkin)
    private Vector2 SweepAxis(Vector2 pos, Vector2 axisDelta, out bool blocked)
    {
        blocked = false;
        float dist = axisDelta.magnitude;
        if (dist < 1e-5f) return pos;

        // Đang lái xe: quét va chạm theo hình dạng THÂN XE (Vehicle.BodyCollider), không phải collider của Player
        Vehicle veh = IsDriving ? CurrentVehicle : null;
        Collider2D col = _col;
        Transform origin = transform;
        if (veh != null && veh.BodyCollider != null) { col = veh.BodyCollider; origin = veh.transform; }

        if (col == null)
        {
            if (!_warnedNoCollider) { _warnedNoCollider = true; Debug.LogError("[Player] Không có collider để quét va chạm", this); }
            return pos + axisDelta;
        }

        Vector2 dir = axisDelta / dist;
        int count = CastShape(col, origin, pos, dir, dist + collisionSkin);

        float allowed = dist;
        for (int i = 0; i < count; i++)
        {
            RaycastHit2D h = _hits[i];
            if (h.collider == null) continue;
            if (h.collider.transform.IsChildOf(transform)) continue;   // collider của chính mình
            if (veh != null && h.collider.transform.IsChildOf(veh.transform)) continue;   // thân xe đang lái
            // Đang kẹt sẵn trong collider mà đi ra xa thì cho đi
            if (h.distance <= 0f && Vector2.Dot(h.normal, dir) >= 0f) continue;

            allowed = Mathf.Min(allowed, Mathf.Max(0f, h.distance - collisionSkin));
            blocked = true;
        }

        return pos + dir * allowed;
    }

    // Cast đúng hình dạng collider tại vị trí `pos` (không phụ thuộc pose physics đã cũ)
    // `origin` = object mà `pos` mô tả vị trí (Player, hoặc xe khi đang lái) → shift là offset cố định của collider so với origin
    private int CastShape(Collider2D col, Transform origin, Vector2 pos, Vector2 dir, float distance)
    {
        Transform ct = col.transform;
        Vector3 ls = ct.lossyScale;
        Vector2 abs = new Vector2(Mathf.Abs(ls.x), Mathf.Abs(ls.y));
        Vector2 shift = (Vector2)ct.position - (Vector2)origin.position;
        Vector2 center = pos + shift + Vector2.Scale(col.offset, new Vector2(ls.x, ls.y));
        float angle = ct.eulerAngles.z;

        switch (col)
        {
            case BoxCollider2D b:
                return Physics2D.BoxCast(center, Vector2.Scale(b.size, abs), angle, dir, _moveFilter, _hits, distance);
            case CircleCollider2D c:
                return Physics2D.CircleCast(center, c.radius * Mathf.Max(abs.x, abs.y), dir, _moveFilter, _hits, distance);
            case CapsuleCollider2D cp:
                return Physics2D.CapsuleCast(center, Vector2.Scale(cp.size, abs), cp.direction, angle, dir, _moveFilter, _hits, distance);
            default:
                return Physics2D.BoxCast(center, col.bounds.size, 0f, dir, _moveFilter, _hits, distance);
        }
    }

    public void TriggerSwing(float angle) { targetSwing = angle; PlayHandAttack(); }
    public void TriggerRecoil(float intensity) { recoilOffset = recoilForce * intensity; }

    // ---------------------------------------------------------------------------
    // RPCs
    // ---------------------------------------------------------------------------

    [Rpc(RpcSources.All, RpcTargets.All)]
    public void Rpc_UpdateCash(int amount)
    {
        cash = amount;
    }

    // Stun/Knockback do host quyết định và ghi vào state [Networked];
    // client chỉ việc nhận + dự đoán, không còn tự AddForce trên máy mình.
    public void Stunned(float time)
    {
        if (Object.HasStateAuthority)
            StunTimer = TickTimer.CreateFromSeconds(Runner, time);
    }

    public void Knockback(float kb, Vector3 dir, float stun)
    {
        if (Object.HasStateAuthority) ApplyKnockback(kb, dir, stun);
        else Rpc_Knockback(kb, dir, stun);
    }

    [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
    private void Rpc_Knockback(float kb, Vector3 dir, float stun)
    {
        ApplyKnockback(kb, dir, stun);
    }

    private void ApplyKnockback(float kb, Vector3 dir, float stun)
    {
        Vector2 d = ((Vector2)dir).normalized;
        NetVelocity = d * kb;
        DashTimer = default;                       // knockback ngắt dash
        StunTimer = TickTimer.CreateFromSeconds(Runner, stun);
    }

    /// <summary>Admin/test (host): dịch chuyển người chơi.</summary>
    public void AdminTeleport(Vector2 pos)
    {
        if (!Object.HasStateAuthority) return;
        transform.position = new Vector3(pos.x, pos.y, transform.position.z);
        if (rb != null) rb.position = pos;
        NetVelocity = Vector2.zero;
    }

    /// <summary>Áp hệ số uy tín của class: cộng thì nhân gain, trừ thì nhân loss.</summary>
    public int ScaleReputation(int delta)
    {
        if (_class == null || delta == 0) return delta;
        float m = delta > 0 ? _class.reputationGainMultiplier : _class.reputationLossMultiplier;
        int r = Mathf.RoundToInt(delta * m);
        if (r == 0 && m > 0f) r = delta > 0 ? 1 : -1;   // không để mất hẳn tác động
        return r;
    }

    // ── Tương tác (NPC, building, quyên góp...) ──────────────────────────────
    public void RequestInteract(NetworkId id, InteractAction action)
    {
        if (Object.HasStateAuthority) HandleInteract(id, (int)action);
        else Rpc_Interact(id, (int)action);
    }

    [Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority)]
    private void Rpc_Interact(NetworkId id, int action) { HandleInteract(id, action); }

    private void HandleInteract(NetworkId id, int action)
    {
        if (fallen || !Runner.TryFindObject(id, out NetworkObject no)) return;

        IInteractable it = no.GetComponentInChildren<IInteractable>();
        if (it == null) return;

        InteractAction act = (InteractAction)action;
        if (Vector2.Distance(transform.position, it.InteractPoint.position) > it.InteractRange + 1.5f) return;
        if (!it.CanInteract(this, act)) return;

        it.Interact(this, act);
    }

    public void RequestInterrogationChoice(NetworkId npcId, int choice)
    {
        if (Object.HasStateAuthority) HandleInterrogationChoice(npcId, choice);
        else Rpc_InterrogationChoice(npcId, choice);
    }

    [Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority)]
    private void Rpc_InterrogationChoice(NetworkId npcId, int choice) { HandleInterrogationChoice(npcId, choice); }

    private void HandleInterrogationChoice(NetworkId npcId, int choice)
    {
        if (!Runner.TryFindObject(npcId, out NetworkObject no)) return;
        Npc npc = no.GetComponent<Npc>();
        if (npc != null) npc.HandleInterrogationChoice(this, choice);
    }

    public static event System.Action<string, float, float, int, string, string, string, string, bool> AiInterrogationSynced;
    public static event System.Action<string, string, string, int> AiMoneyDealOffered;
    public static event System.Action<Npc, Player, string> AiDealAcceptRequested;

    public void RequestAiInterrogationTurn(NetworkId npcId, string text, string activeEvidenceId, int proposedPrice)
    {
        if (Object.HasStateAuthority) HandleAiInterrogationTurn(npcId, text, activeEvidenceId, proposedPrice);
        else Rpc_AiInterrogationTurn(npcId, text, activeEvidenceId, proposedPrice);
    }

    public void RequestAcceptAiDeal(NetworkId npcId, string dealId)
    {
        if (Object == null || !Object.IsValid) return;
        if (Object.HasStateAuthority) HandleAcceptAiDeal(npcId, dealId);
        else Rpc_AcceptAiDeal(npcId, dealId);
    }

    [Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority)]
    private void Rpc_AcceptAiDeal(NetworkId npcId, string dealId)
    {
        HandleAcceptAiDeal(npcId, dealId);
    }

    private void HandleAcceptAiDeal(NetworkId npcId, string dealId)
    {
        if (!Runner.TryFindObject(npcId, out NetworkObject no)) return;
        Npc npc = no.GetComponent<Npc>();
        if (npc != null) AiDealAcceptRequested?.Invoke(npc, this, dealId);
    }

    [Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority)]
    private void Rpc_AiInterrogationTurn(NetworkId npcId, string text, string activeEvidenceId, int proposedPrice)
    {
        HandleAiInterrogationTurn(npcId, text, activeEvidenceId, proposedPrice);
    }

    private void HandleAiInterrogationTurn(NetworkId npcId, string text, string activeEvidenceId, int proposedPrice)
    {
        if (!Runner.TryFindObject(npcId, out NetworkObject no)) return;
        Npc npc = no.GetComponent<Npc>();
        if (npc != null) npc.HandleAiInterrogationTurn(this, text, activeEvidenceId, proposedPrice);
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.InputAuthority)]
    public void Rpc_SyncAiInterrogation(
        string profileId,
        float fear,
        float trust,
        int currency,
        string strategy,
        string emotion,
        string collectedEvidenceCsv,
        string dealSummary,
        bool isAiMode)
    {
        AiInterrogationSynced?.Invoke(profileId, fear, trust, currency, strategy, emotion, collectedEvidenceCsv, dealSummary, isAiMode);
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.InputAuthority)]
    public void Rpc_OfferAiMoneyDeal(string dealId, string dealTitle, string offerDescription, int price)
    {
        AiMoneyDealOffered?.Invoke(dealId, dealTitle, offerDescription, price);
    }

    // Chat thẩm vấn (offline: NPC lọc theo từ khoá đầu mối; sau này có thể thay bằng AI)
    public void RequestInterrogationChat(NetworkId npcId, string text)
    {
        if (Object.HasStateAuthority) HandleInterrogationChat(npcId, text);
        else Rpc_InterrogationChat(npcId, text);
    }

    [Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority)]
    private void Rpc_InterrogationChat(NetworkId npcId, string text) { HandleInterrogationChat(npcId, text); }

    private void HandleInterrogationChat(NetworkId npcId, string text)
    {
        if (!Runner.TryFindObject(npcId, out NetworkObject no)) return;
        Npc npc = no.GetComponent<Npc>();
        if (npc != null) npc.HandleInterrogationChat(this, text);
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.InputAuthority)]
    public void Rpc_OpenInterrogation(NetworkId npcId, string npcName) { InteractionHUD.OpenInterrogation(npcId, npcName); }

    [Rpc(RpcSources.StateAuthority, RpcTargets.InputAuthority)]
    public void Rpc_InterrogationMessage(string text, bool end) { InteractionHUD.InterrogationMessage(text, end); }

    [Rpc(RpcSources.StateAuthority, RpcTargets.InputAuthority)]
    public void Rpc_Toast(string text) { InteractionHUD.ShowToast(text); }

    public void UpdateCash(int amount)
    {
        cash = amount;
        Rpc_UpdateCash(cash);
    }

    // Gọi được trên mọi máy (Rpc_Attack chạy trên All) nhưng chỉ host thực sự trừ — client đọc lại qua replication.
    public bool ConsumeMana(float value)
    {
        if (_currentMana < value) return false;

        if (Object.HasStateAuthority)
        {
            _currentMana -= value;
            DelayManaRegen();
        }
        return true;
    }

    public void SetHealth(float amount)
    {
        transform.GetComponent<HealthSystem>().SetHealth((int)amount);
    }

    public void SetArmor(float amount)
    {
        transform.GetComponent<HealthSystem>().SetArmor((int)amount);
    }

    public void GainMana(float value)
    {
        _currentMana += value;   // setter chỉ ghi trên host và tự kẹp [0, MaxMana]
    }

    public void LoseMana(float value)
    {
        if (!IsNetReady || !Object.HasStateAuthority) return;
        _currentMana -= value;
        DelayManaRegen();
    }

    public void Revive()
    {
        health.SetHealth((int)health.MaxHealth / 2);
        fallen = false;
        Rpc_Fallen(false);
    }

    [Rpc(RpcSources.All, RpcTargets.All)]
    private void Rpc_Fallen(bool toggle)
    {
        fallen = toggle;
        if (fallen) PlayDeath();
        else PlaySpawn();

        if (fallen)
        {
            if (Object.HasInputAuthority)
            {
                Transform UI = GameObject.Find("PlayerUI").transform;
                UI.Find("PlayerStats").Find("UI").gameObject.SetActive(false);
            }
            onTopDisplay.Find("HealthBar").gameObject.SetActive(false);
        }
        else
        {
            if (Object.HasInputAuthority)
            {
                Transform UI = GameObject.Find("PlayerUI").transform;
                UI.Find("PlayerStats").Find("UI").gameObject.SetActive(true);
                onTopDisplay.Find("HealthBar").gameObject.SetActive(false);
            }
            else
            {
                onTopDisplay.Find("HealthBar").gameObject.SetActive(true);
            }
        }
    }
}