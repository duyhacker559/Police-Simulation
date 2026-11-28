using System;
using UnityEngine;
using UnityEngine.Tilemaps;
using UnityEngine.UIElements;
using UnityEngine.UI;
using Fusion;
using TMPro;
using Unity.Mathematics;
using System.Linq;

public class Player : NetworkBehaviour
{
    // Basic stats
    public float _currentMana = 100f;
    public float MaxMana = 100f;
    public int cash = 0;
    public bool fallen = false;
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

    private Vector3 moveDirrection;

    public Vector2 minBounds = new Vector2(-999999, 999999);
    public Vector2 maxBounds = new Vector2(-999999, 999999);

    public float dashSpeed = 10f;
    public float dashDuration = 0.2f;
    private bool isDashing = false;
    private float dashTime;

    private float dashCooldownTimer = 0f;
    public float dashCooldown = 1f;
    public float dashManaConsume = 5f;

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

    public PlayerClass _class;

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

    public float stunTimer = 0f;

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

        health.SetMaxHealth((int)_class.health);
        health.SetHealth((int)_class.health);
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
        rb.linearDamping = linearDrag;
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

    // Fusion gọi Render() mỗi frame (không phải mỗi tick)
    // Dùng để smooth camera và visual — không xử lý gameplay logic ở đây
    public override void Render()
    {
        if (health == null || healthBar == null || rb == null) return;

        healthBar.value = (float)health.CurrentHealth / (float)health.MaxHealth;

        if (!Object.HasInputAuthority || fallen) return;

        // Camera follow mượt theo frame rate thay vì tick rate
        if (cam != null)
        {
            Vector3 mouseWorld = cam.ScreenToWorldPoint(Input.mousePosition);
            Vector2 toMouse = (Vector2)mouseWorld - rb.position;

            // Giới hạn độ lệch tối đa để camera không chạy quá xa khi đưa chuột ra rìa màn hình
            Vector2 desiredOffset = Vector2.ClampMagnitude(toMouse * 0.35f, lookAheadDistance);
            currentLookOffset = Vector2.Lerp(currentLookOffset, desiredOffset, Time.deltaTime * lookSmooth);

            Vector3 targetCamPos = new Vector3(
                rb.position.x + currentLookOffset.x,
                rb.position.y + currentLookOffset.y,
                -10f
            );

            cam.transform.position = Vector3.Lerp(cam.transform.position, targetCamPos, Time.deltaTime * 10f);

            // Zoom
            if (cam.orthographic)
                cam.orthographicSize = Mathf.Lerp(cam.orthographicSize, vision, Time.deltaTime * zoomSpeed);
            else
                cam.fieldOfView = Mathf.Lerp(cam.fieldOfView, vision * zoomSpeed, Time.deltaTime * zoomSpeed);
        }
    }

    void Update()
    {
        if (health == null || healthBar == null || rb == null) return;

        stunTimer += Time.fixedDeltaTime;

        if (stunTimer <= 0)
            rb.linearVelocity = Vector2.zero;

        if (!Object.HasInputAuthority || fallen) return;

        dashCooldownTimer += Time.fixedDeltaTime;

        // Vision zoom target (tính trong Update để smooth)
        if (movement.magnitude > 0.1f)
            targetVision = Mathf.Max(range + minVision, range + maxVision - moveZoomDecrease);
        else
            targetVision = range + maxVision;

        vision = Mathf.Lerp(vision, targetVision * cellSize, Time.deltaTime * zoomSpeed);

        // Mouse world position
        if (cam != null)
            mousePosition = cam.ScreenToWorldPoint(Input.mousePosition);
    }

    // Fusion gọi FixedUpdateNetwork mỗi network tick — dùng thay FixedUpdate để xử lý movement
    public override void FixedUpdateNetwork()
    {
        if (health == null || rb == null) return;

        // Lấy input từ Fusion (server nhận từ client, client dùng local)
        if (GetInput(out PlayerNetworkInput input))
        {
            movement = input.Movement;
            mousePosition = input.MouseWorldPos;

            // Dash
            if (input.Dash && !isDashing && dashCooldownTimer > dashCooldown)
            {
                if (ConsumeMana(dashManaConsume))
                {
                    if (rb.linearVelocity.magnitude > 0)
                        moveDirrection = rb.linearVelocity.normalized;
                    isDashing = true;
                    dashCooldownTimer = 0f;
                    dashTime = 0;
                }
            }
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

        if (fallen)
        {
            model.localRotation = Quaternion.Euler(0f, 0f, 90f);
            rb.linearVelocity   = Vector2.zero;
            return;
        }
        else
        {
            model.localRotation = Quaternion.identity;
        }

        if (stunTimer < 0)
            rb.linearVelocity = Vector2.zero;

        if (isDashing)
        {
            rb.linearVelocity = moveDirrection * dashSpeed;
            Physics2D.IgnoreLayerCollision(LayerMask.NameToLayer("Player"), LayerMask.NameToLayer("Enemy"), true);
            dashTime += Runner.DeltaTime;
            if (dashTime >= dashDuration)
            {
                Physics2D.IgnoreLayerCollision(LayerMask.NameToLayer("Player"), LayerMask.NameToLayer("Enemy"), false);
                isDashing = false;
            }
        }
        else if (movement.magnitude > 0 && stunTimer > 0)
        {
            rb.linearVelocity = Vector2.Lerp(rb.linearVelocity, movement.normalized * maxSpeed, Runner.DeltaTime * acceleration);
            if (Object.HasInputAuthority && !_audioSource.isPlaying) _audioSource.Play();
        }
        else
        {
            rb.linearVelocity = Vector2.Lerp(rb.linearVelocity, Vector2.zero, Runner.DeltaTime * deceleration);
            if (Object.HasInputAuthority && _audioSource.isPlaying) _audioSource.Stop();
        }

        // Animation
        Boolean lastMovingState = isMoving;
        isMoving = (rb.linearVelocity.magnitude > 0.2f);
        float forward = rb.linearVelocity.x < 0 ? -1f : 1f;

        if (isMoving)
        {
            if (!lastMovingState) { legProgresion = 0f; body_swing = 0f; }
            legProgresion += rb.linearVelocity.magnitude * forward * inverse * 0.04f;
            body_swing     = 0.05f * Mathf.Sin(legProgresion);
            leg_L_swing    = Mathf.MoveTowards(leg_L_swing, 60 * Mathf.Cos(legProgresion),              Runner.DeltaTime * 1000);
            leg_R_swing    = Mathf.MoveTowards(leg_R_swing, 60 * Mathf.Cos(legProgresion + Mathf.PI),   Runner.DeltaTime * 1000);
        }
        else
        {
            body_swing  = Mathf.MoveTowards(body_swing,  0, Runner.DeltaTime * 100);
            leg_L_swing = Mathf.MoveTowards(leg_L_swing, 0, Runner.DeltaTime * 250);
            leg_R_swing = Mathf.MoveTowards(leg_R_swing, 0, Runner.DeltaTime * 250);
        }

        leg_L.localRotation = Quaternion.Euler(0, 0, leg_L_swing);
        leg_R.localRotation = Quaternion.Euler(0, 0, leg_R_swing);
        model.localPosition = new Vector3(0, body_swing, 0);

        rb.position = new Vector2(
            Mathf.Clamp(rb.position.x, minBounds.x, maxBounds.x),
            Mathf.Clamp(rb.position.y, minBounds.y, maxBounds.y));

        // Flip model và tay theo hướng chuột
        Vector3 localScale = main_hand.transform.localScale;
        Vector3 scale      = model.localScale;

        if (mousePosition.x > transform.position.x)
        { scale.x = Math.Abs(scale.x); inverse = 1f;  localScale.y =  Mathf.Abs(localScale.y); }
        else
        { scale.x = -Math.Abs(scale.x); inverse = -1f; localScale.y = -Mathf.Abs(localScale.y); }

        model.localScale              = scale;
        main_hand.transform.localScale = localScale;

        recoilOffset = Mathf.SmoothDamp(recoilOffset, 0f, ref recoilVelocity, recoilRecoverySpeed * Runner.DeltaTime);
        currentSwing = Mathf.MoveTowards(currentSwing, targetSwing, swingSpeed * Runner.DeltaTime);
        if (currentSwing == targetSwing) targetSwing = 0f;

        Vector3 direction = mousePosition - main_hand.transform.position;
        float angle = Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg;
        lookDir = angle;

        main_hand.transform.rotation = Quaternion.Lerp(
            main_hand.transform.rotation,
            Quaternion.Euler(0, 0, angle + (currentSwing + swingOffset) * inverse),
            rotationSpeed * Runner.DeltaTime);

        main_hand.transform.position =
            new Vector2(model.position.x, model.position.y) +
            new Vector2(mousePosition.x - rb.position.x, mousePosition.y - rb.position.y).normalized *
            (1 + recoilOffset) * Hand_Radius;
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

    [Rpc(RpcSources.All, RpcTargets.All)]
    private void Rpc_Stunned(float time)
    {
        stunTimer = -time;
    }

    public void Stunned(float time)
    {
        Rpc_Stunned(time);
    }

    [Rpc(RpcSources.All, RpcTargets.All)]
    private void Rpc_Knockback(float kb, Vector3 dir, float stun)
    {
        if (Object.HasInputAuthority)
        {
            if (rb == null) return;
            Stunned(stun);
            Vector2 direction = dir.normalized;
            rb.linearVelocity = Vector2.zero;
            rb.AddForce(direction * kb, ForceMode2D.Impulse);
        }
    }

    public void Knockback(float kb, Vector3 dir, float stun)
    {
        Rpc_Knockback(kb, dir, stun);
    }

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
