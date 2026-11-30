using System;
using UnityEngine;
using UnityEngine.Tilemaps;
using UnityEngine.UIElements;
using UnityEngine.UI;
using Fusion;
using TMPro;
using Unity.Mathematics;
using System.Linq;

public class Player : NetworkBehaviour, IStunnable
{
    // Basic stats
    public float _currentMana = 100f;
    public float MaxMana = 100f;
    public int cash = 0;
    public bool fallen = false;

    [Header("Police Simulation")]
    [Networked] public NetworkBool IsCarrying { get; set; }
    public float carrySpeedMultiplier = 0.6f;
    public float CurrentMana => _currentMana;

    [SerializeField] private AudioSource _audioSource;

    // Vision Stats
    public float range = 5f;
    private float vision = 5f;
    public float minVision = -2f;
    public float maxVision = 2f;
    public float zoomSpeed = 5f;
    public float moveZoomDecrease = 2f;

    // Movement Stats
    public float moveSpeed = 5f;
    public float maxSpeed = 10f;
    public float acceleration = 15f;
    public float deceleration = 10f;
    public float linearDrag = 4f;


    public Vector2 minBounds = new Vector2(-999999, 999999);
    public Vector2 maxBounds = new Vector2(-999999, 999999);

    public float dashSpeed = 10f;
    public float dashDuration = 0.2f;
    public float dashCooldown = 1f;
    public float dashManaConsume = 5f;

    // ── Trạng thái di chuyển được replicate (resim-safe) ────────────────────
    // Mọi thứ ảnh hưởng tới vị trí đều nằm trong [Networked] để khi client
    // resimulate (rollback) thì chạy lại đúng y hệt host → hết giật/rubber-band.
    [Networked] private Vector2 NetVelocity { get; set; }
    [Networked] private Vector2 DashDir { get; set; }
    [Networked] private TickTimer DashTimer { get; set; }
    [Networked] private TickTimer DashCooldownTimer { get; set; }
    [Networked] private TickTimer StunTimer { get; set; }
    [Networked] private Vector2 AimPos { get; set; }   // để máy khác xoay tay theo chuột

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
    private float legProgresion = 0f;

    private float leg_R_swing = 0f;
    private float leg_L_swing = 0f;
    private float body_swing = 0f;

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

    private Vector2 currentLookOffset = Vector2.zero;

    [Header("Animation Transforms")]
    [SerializeField] private Transform model;

    [SerializeField] private GameObject main_hand;
    [SerializeField] public Transform HandItem;
    [SerializeField] private Transform leg_R;
    [SerializeField] private Transform leg_L;
    [SerializeField] private Transform body;

    [SerializeField] public Transform model_Head;
    [SerializeField] public Transform model_Hat;
    [SerializeField] public Transform model_Hair;
    [SerializeField] public Transform model_Body;
    [SerializeField] public Transform model_Pant_L;
    [SerializeField] public Transform model_Pant_R;

    [SerializeField] public Transform minimapPart;

    [SerializeField] public Transform onTopDisplay;

    // ---------------------------------------------------------------------------
    // Fusion spawn callback — replaces IPunInstantiateMagicCallback.OnPhotonInstantiate
    // ---------------------------------------------------------------------------
    public override void Spawned()
    {
        _class = Game.player_Class[ClassIndex];
        Debug.Log("Loaded Class " + _class.name);

        inventory = GetComponent<PlayerInventory>();
        health    = GetComponent<HealthSystem>();

        // InitPlayer trước để PlayerUI sẵn sàng nhận UpdateInventory
        InitPlayer();

        foreach (ItemInstance item in _class.loadout)
            inventory.AddItem(item);

        moveSpeed = _class.speed;
        maxSpeed  = _class.maxSpeed;
        range     = _class.range;
        MaxMana   = _class.mana;
        _currentMana = MaxMana;

        // Khi resume sau host migration thì giữ máu đã copy từ snapshot
        if (!HostMigrationManager.IsResuming)
        {
            health.SetMaxHealth((int)_class.health);
            health.SetHealth((int)_class.health);
        }
        health.SetBaseDefense((int)_class.defense);
        health.SetBaseArmor(_class.armor);

        cash   = _class.cash;
        fallen = false;

        // Client tự khai báo nick + class đã chọn (lưu trong PlayerPrefs)
        // Host set ClassIndex ban đầu có thể là 0 nếu dict trống.
        if (Object.HasInputAuthority)
        {
            string myNick  = PlayerPrefs.GetString("PlayerNick", "Player");
            int    myClass = PlayerPrefs.GetInt("SelectedClass", 0);
            Rpc_MyInfo(myNick, myClass);
        }
    }

    // Được gọi khi ClassIndex/PlayerNick thay đổi SAU khi Spawned() đã chạy
    // (do Rpc_MyInfo từ client gửi lên host) — áp dụng lại visual của class
    public void ApplyClass()
    {
        _class = Game.player_Class[ClassIndex];

        // Visual model theo class
        model_Pant_L.GetComponent<SpriteRenderer>().sprite = _class.Leg;
        model_Pant_R.GetComponent<SpriteRenderer>().sprite = _class.Leg;
        model_Body.GetComponent<SpriteRenderer>().sprite    = _class.Body;
        model_Head.GetComponent<SpriteRenderer>().sprite   = _class.Head;
        model_Hair.GetComponent<SpriteRenderer>().sprite  = _class.Hair;
        main_hand.GetComponent<SpriteRenderer>().sprite    = _class.Hand;

        // Stats theo class
        moveSpeed = _class.speed;
        maxSpeed  = _class.maxSpeed;
        range     = _class.range;
        MaxMana   = _class.mana;
        _currentMana = MaxMana;

        cash = _class.cash;

        Debug.Log($"[Player] ApplyClass: {_class.name} (index {ClassIndex})");
    }

    // Client → Host: client tự báo nick + class đã chọn
    [Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority)]
    private void Rpc_MyInfo(string nick, int classIndex)
    {
        // Ghi lại vào [Networked] — Fusion replicate sang mọi client
        PlayerNick = new NetworkString<_32>(nick);
        if (classIndex != ClassIndex)
            ClassIndex = classIndex;

        // Cập nhật dict tĩnh trên host để các hệ thống khác đọc được
        LobbyNetworkManager.PlayerNickNames[Object.InputAuthority] = nick;
        LobbyNetworkManager.PlayerAvatars[Object.InputAuthority]   = classIndex;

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
        LobbyNetworkManager.PlayerAvatars[Object.InputAuthority]   = classIndex;

        // Áp dụng lại visual nếu class khác với class đã load ban đầu
        if (ClassIndex != classIndex || _class == null)
        {
            ClassIndex = classIndex;
            if (model_Pant_L != null) ApplyClass();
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

        model_Pant_L.GetComponent<SpriteRenderer>().sprite = _class.Leg;
        model_Pant_R.GetComponent<SpriteRenderer>().sprite = _class.Leg;
        model_Body.GetComponent<SpriteRenderer>().sprite = _class.Body;
        model_Head.GetComponent<SpriteRenderer>().sprite = _class.Head;
        model_Hair.GetComponent<SpriteRenderer>().sprite = _class.Hair;
        main_hand.GetComponent<SpriteRenderer>().sprite = _class.Hand;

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
        int enemyLayer  = LayerMask.NameToLayer("Enemy");
        if (playerLayer >= 0) mask &= ~(1 << playerLayer);
        if (enemyLayer  >= 0) mask &= ~(1 << enemyLayer);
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

            Transform UI    = GameObject.Find("PlayerUI").transform;
            Transform UICam = GameObject.Find("UICam").transform;

            Transform Stats  = UI.Find("PlayerStats");
            PlayerUI playerUI = Stats.GetComponent<PlayerUI>();
            playerUI.enabled = true;
            Stats.Find("UI").gameObject.SetActive(true);
            playerUI.InitPlayer(gameObject);   // thay thế Current_Player = gameObject

            UI.Find("Loadout").GetComponent<LoadOut>().gameObject.SetActive(true);

            UICam.Find("MinimapCam").GetComponent<FollowObject>().TargetObject        = gameObject;
            UICam.Find("PlayerTrackerCam").GetComponent<FollowObject>().TargetObject  = gameObject;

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
        _audioSource = transform.GetComponent<AudioSource>();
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
        if (!Object.HasInputAuthority || fallen) return;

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
    }

    private void UpdateCamera(Vector2 pos, float dt)
    {
        if (cam == null) return;

        Vector3 mouseWorld = cam.ScreenToWorldPoint(Input.mousePosition);
        Vector2 toMouse = (Vector2)mouseWorld - pos;

        Vector2 desiredOffset = Vector2.ClampMagnitude(toMouse * 0.35f, lookAheadDistance);
        currentLookOffset = Vector2.Lerp(currentLookOffset, desiredOffset, 1f - Mathf.Exp(-lookSmooth * dt));

        Vector3 targetCamPos = new Vector3(pos.x + currentLookOffset.x, pos.y + currentLookOffset.y, -10f);
        cam.transform.position = Vector3.Lerp(cam.transform.position, targetCamPos, 1f - Mathf.Exp(-10f * dt));

        if (cam.orthographic)
            cam.orthographicSize = Mathf.Lerp(cam.orthographicSize, vision, 1f - Mathf.Exp(-zoomSpeed * dt));
        else
            cam.fieldOfView = Mathf.Lerp(cam.fieldOfView, vision * zoomSpeed, 1f - Mathf.Exp(-zoomSpeed * dt));
    }

    private void AnimateVisual(Vector2 pos, float dt)
    {
        if (fallen)
        {
            model.localRotation = Quaternion.Euler(0f, 0f, 90f);
            if (Object.HasInputAuthority && _audioSource != null && _audioSource.isPlaying) _audioSource.Stop();
            return;
        }
        model.localRotation = Quaternion.identity;

        bool lastMovingState = isMoving;
        isMoving = _visualVelocity.magnitude > 0.2f;
        float forward = _visualVelocity.x < 0 ? -1f : 1f;

        if (Object.HasInputAuthority && _audioSource != null)
        {
            if (isMoving && !_audioSource.isPlaying) _audioSource.Play();
            else if (!isMoving && _audioSource.isPlaying) _audioSource.Stop();
        }

        if (isMoving)
        {
            if (!lastMovingState) { legProgresion = 0f; body_swing = 0f; }
            // 0.04 mỗi tick 50Hz cũ = 2.0 mỗi giây
            legProgresion += _visualVelocity.magnitude * forward * inverse * 2f * dt;
            body_swing  = 0.05f * Mathf.Sin(legProgresion);
            leg_L_swing = Mathf.MoveTowards(leg_L_swing, 60 * Mathf.Cos(legProgresion),            dt * 1000);
            leg_R_swing = Mathf.MoveTowards(leg_R_swing, 60 * Mathf.Cos(legProgresion + Mathf.PI), dt * 1000);
        }
        else
        {
            body_swing  = Mathf.MoveTowards(body_swing,  0, dt * 100);
            leg_L_swing = Mathf.MoveTowards(leg_L_swing, 0, dt * 250);
            leg_R_swing = Mathf.MoveTowards(leg_R_swing, 0, dt * 250);
        }

        leg_L.localRotation = Quaternion.Euler(0, 0, leg_L_swing);
        leg_R.localRotation = Quaternion.Euler(0, 0, leg_R_swing);
        model.localPosition = new Vector3(0, body_swing, 0);

        // Flip model và tay theo hướng chuột
        Vector3 localScale = main_hand.transform.localScale;
        Vector3 scale      = model.localScale;

        if (mousePosition.x > pos.x)
        { scale.x = Math.Abs(scale.x); inverse = 1f;  localScale.y =  Mathf.Abs(localScale.y); }
        else
        { scale.x = -Math.Abs(scale.x); inverse = -1f; localScale.y = -Mathf.Abs(localScale.y); }

        model.localScale               = scale;
        main_hand.transform.localScale = localScale;

        recoilOffset = Mathf.SmoothDamp(recoilOffset, 0f, ref recoilVelocity, recoilRecoverySpeed * 0.02f, Mathf.Infinity, dt);
        currentSwing = Mathf.MoveTowards(currentSwing, targetSwing, swingSpeed * dt);
        if (currentSwing == targetSwing) targetSwing = 0f;

        Vector3 direction = mousePosition - main_hand.transform.position;
        float angle = Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg;
        lookDir = angle;

        main_hand.transform.rotation = Quaternion.Lerp(
            main_hand.transform.rotation,
            Quaternion.Euler(0, 0, angle + (currentSwing + swingOffset) * inverse),
            1f - Mathf.Exp(-rotationSpeed * 1.1f * dt));

        main_hand.transform.position =
            new Vector2(model.position.x, model.position.y) +
            (new Vector2(mousePosition.x - pos.x, mousePosition.y - pos.y)).normalized *
            (1 + recoilOffset) * Hand_Radius;
    }

    // Fusion gọi FixedUpdateNetwork mỗi network tick — logic di chuyển nằm ở đây.
    // Chỉ dùng state [Networked] + Runner.DeltaTime nên chạy lại (resim) luôn cho cùng kết quả.
    public override void FixedUpdateNetwork()
    {
        if (health == null || rb == null || _class == null) return;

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
            range     = _class.range     + inventory.holdingItem.itemRef.range;
            moveSpeed = _class.speed     + inventory.holdingItem.itemRef.speed;
            maxSpeed  = _class.maxSpeed  + inventory.holdingItem.itemRef.speed;
        }
        else
        {
            range     = _class.range;
            moveSpeed = _class.speed;
            maxSpeed  = _class.maxSpeed;
        }

        if (IsCarrying) maxSpeed *= carrySpeedMultiplier;   // mang NPC thì chậm lại

        float dt = Runner.DeltaTime;

        if (fallen)
        {
            NetVelocity = Vector2.zero;
            return;
        }

        // ── Input ───────────────────────────────────────────────────────────
        Vector2 move = Vector2.zero;
        bool wantDash = false;
        if (GetInput(out PlayerNetworkInput input))
        {
            move = Vector2.ClampMagnitude(input.Movement, 1f);
            AimPos = input.MouseWorldPos;
            wantDash = input.Dash;
        }
        movement = move;

        Vector2 pos = transform.position;
        bool stunned  = StunTimer.IsRunning && !StunTimer.Expired(Runner);
        bool dashing  = DashTimer.IsRunning && !DashTimer.Expired(Runner);

        // ── Dash ────────────────────────────────────────────────────────────
        if (wantDash && !IsCarrying && !dashing && !stunned
            && DashCooldownTimer.ExpiredOrNotRunning(Runner)
            && _currentMana >= dashManaConsume)
        {
            Vector2 dir;
            if (move.sqrMagnitude > 0.01f)                 dir = move.normalized;
            else if (NetVelocity.sqrMagnitude > 0.25f)     dir = NetVelocity.normalized;
            else                                            dir = ((Vector2)AimPos - pos).normalized;
            if (dir.sqrMagnitude < 0.0001f) dir = Vector2.right;

            // Mana chỉ trừ trên host (client nhận lại qua Rpc_UpdateMana) → không bị trừ 2 lần khi resim
            if (Object.HasStateAuthority) ConsumeMana(dashManaConsume);

            DashDir = dir;
            DashTimer = TickTimer.CreateFromSeconds(Runner, dashDuration);
            DashCooldownTimer = TickTimer.CreateFromSeconds(Runner, dashCooldown);
            dashing = true;
        }

        // ── Vận tốc (độc lập frame-rate/tick-rate) ──────────────────────────
        Vector2 vel = NetVelocity;
        if (dashing)
        {
            vel = DashDir * dashSpeed;
        }
        else if (!stunned && move.sqrMagnitude > 0.0001f)
        {
            vel = Vector2.Lerp(vel, move.normalized * maxSpeed, 1f - Mathf.Exp(-acceleration * dt));
        }
        else
        {
            vel = Vector2.Lerp(vel, Vector2.zero, 1f - Mathf.Exp(-deceleration * dt));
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

    // Quét collider theo 1 trục, dừng sát vật cản (chừa collisionSkin)
    private Vector2 SweepAxis(Vector2 pos, Vector2 axisDelta, out bool blocked)
    {
        blocked = false;
        float dist = axisDelta.magnitude;
        if (dist < 1e-5f) return pos;

        if (_col == null)
        {
            if (!_warnedNoCollider) { _warnedNoCollider = true; Debug.LogError("[Player] Không có collider để quét va chạm", this); }
            return pos + axisDelta;
        }

        Vector2 dir = axisDelta / dist;
        int count = CastShape(pos, dir, dist + collisionSkin);

        float allowed = dist;
        for (int i = 0; i < count; i++)
        {
            RaycastHit2D h = _hits[i];
            if (h.collider == null) continue;
            if (h.collider.transform.IsChildOf(transform)) continue;   // collider của chính mình
            // Đang kẹt sẵn trong collider mà đi ra xa thì cho đi
            if (h.distance <= 0f && Vector2.Dot(h.normal, dir) >= 0f) continue;

            allowed = Mathf.Min(allowed, Mathf.Max(0f, h.distance - collisionSkin));
            blocked = true;
        }

        return pos + dir * allowed;
    }

    // Cast đúng hình dạng collider tại vị trí `pos` (không phụ thuộc pose physics đã cũ)
    private int CastShape(Vector2 pos, Vector2 dir, float distance)
    {
        Transform ct = _col.transform;
        Vector3 ls = ct.lossyScale;
        Vector2 abs = new Vector2(Mathf.Abs(ls.x), Mathf.Abs(ls.y));
        Vector2 shift = (Vector2)ct.position - (Vector2)transform.position;
        Vector2 center = pos + shift + Vector2.Scale(_col.offset, new Vector2(ls.x, ls.y));
        float angle = ct.eulerAngles.z;

        switch (_col)
        {
            case BoxCollider2D b:
                return Physics2D.BoxCast(center, Vector2.Scale(b.size, abs), angle, dir, _moveFilter, _hits, distance);
            case CircleCollider2D c:
                return Physics2D.CircleCast(center, c.radius * Mathf.Max(abs.x, abs.y), dir, _moveFilter, _hits, distance);
            case CapsuleCollider2D cp:
                return Physics2D.CapsuleCast(center, Vector2.Scale(cp.size, abs), cp.direction, angle, dir, _moveFilter, _hits, distance);
            default:
                return Physics2D.BoxCast(center, _col.bounds.size, 0f, dir, _moveFilter, _hits, distance);
        }
    }

    public void TriggerSwing(float angle) { targetSwing = angle; }
    public void TriggerRecoil(float intensity) { recoilOffset = recoilForce * intensity; }

    // ---------------------------------------------------------------------------
    // RPCs
    // ---------------------------------------------------------------------------

    [Rpc(RpcSources.All, RpcTargets.All)]
    public void Rpc_UpdateMana(float amount)
    {
        _currentMana = amount;
    }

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

    public void RequestPresentEvidence(NetworkId npcId, string evidenceId, string text)
    {
        if (Object == null || !Object.IsValid) return;
        if (Object.HasStateAuthority) HandlePresentEvidence(npcId, evidenceId, text);
        else Rpc_PresentEvidence(npcId, evidenceId, text);
    }

    [Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority)]
    private void Rpc_PresentEvidence(NetworkId npcId, string evidenceId, string text) { HandlePresentEvidence(npcId, evidenceId, text); }

    private void HandlePresentEvidence(NetworkId npcId, string evidenceId, string text)
    {
        if (!Runner.TryFindObject(npcId, out NetworkObject no)) return;
        Npc npc = no.GetComponent<Npc>();
        if (npc != null && GameInterrogation.InterrogationController.Instance != null)
            GameInterrogation.InterrogationController.Instance.SubmitChatTurn(this, npc, text, evidenceId);
    }

    public void RequestCloseInterrogation(NetworkId npcId)
    {
        if (Object == null || !Object.IsValid) return;
        if (Object.HasStateAuthority) HandleCloseInterrogation(npcId);
        else Rpc_CloseInterrogation(npcId);
    }

    [Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority)]
    private void Rpc_CloseInterrogation(NetworkId npcId) { HandleCloseInterrogation(npcId); }

    private void HandleCloseInterrogation(NetworkId npcId)
    {
        Npc npc = null;
        if (Runner != null && Runner.TryFindObject(npcId, out NetworkObject no))
            npc = no.GetComponent<Npc>();
        if (GameInterrogation.InterrogationController.Instance != null)
            GameInterrogation.InterrogationController.Instance.CloseSessionByPlayer(this, npc);
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.InputAuthority)]
    public void Rpc_OpenLlmInterrogation(NetworkId npcId, string npcName, string historyPayload, string statementsPayload, string evidencePayload, string debugPayload)
    {
        InteractionHUD.OpenLlmInterrogation(npcId, npcName, historyPayload, statementsPayload, evidencePayload, debugPayload);
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.InputAuthority)]
    public void Rpc_LlmInterrogationStatus(string statusText, bool isBusy)
    {
        InteractionHUD.SetLlmStatus(statusText, isBusy);
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.InputAuthority)]
    public void Rpc_LlmInterrogationTurnResult(string npcReply, string statementsPayload, string evidencePayload, string debugPayload, bool isError)
    {
        InteractionHUD.ApplyLlmTurnResult(npcReply, statementsPayload, evidencePayload, debugPayload, isError);
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.InputAuthority)]
    public void Rpc_SyncDemoEvidence(string evidencePayload)
    {
        InteractionHUD.SyncCollectedEvidence(evidencePayload);
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.InputAuthority)]
    public void Rpc_Toast(string text) { InteractionHUD.ShowToast(text); }

    public void UpdateCash(int amount)
    {
        cash = amount;
        Rpc_UpdateCash(cash);
    }

    public bool ConsumeMana(float value)
    {
        if (_currentMana >= value)
        {
            _currentMana -= value;
            if (Object.HasStateAuthority)
                Rpc_UpdateMana(_currentMana);
            return true;
        }
        return false;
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
        _currentMana = Mathf.Min(MaxMana, _currentMana + value);
        Rpc_UpdateMana(_currentMana);
    }

    public void LoseMana(float value)
    {
        _currentMana = Mathf.Max(0, _currentMana - value);
        Rpc_UpdateMana(_currentMana);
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
