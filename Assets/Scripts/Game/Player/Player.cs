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

    public Transform HandItem;

    private Rigidbody2D rb;
    private Camera cam;
    private Vector2 movement;
    private float targetVision;

    private SpriteRenderer skin;
    public float lookDir;

    private float cellSize = 1f;

    private GameObject main_hand;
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

    [HideInInspector] private Transform model;

    private bool isMoving = false;
    private float legProgresion = 0f;

    private Transform leg_R;
    private Transform leg_L;
    private Transform body;

    private float leg_R_swing = 0f;
    private float leg_L_swing = 0f;
    private float body_swing = 0f;

    private PlayerInventory inventory;
    private Collider2D player_collider;

    // Networked property that replaces InstantiationData[0]
    [Networked] public int ClassIndex { get; set; }

    public Vector3 mousePosition;

    public Transform onTopDisplay;
    private UnityEngine.UI.Slider healthBar;

    public HealthSystem health;

    public PlayerClass _class;

    public Transform model_Head;
    public Transform model_Hat;
    public Transform model_Hair;
    public Transform model_Body;
    public Transform model_Pant_L;
    public Transform model_Pant_R;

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
    }

    // ---------------------------------------------------------------------------
    // Shared initialisation (called from Spawned so the class is ready)
    // ---------------------------------------------------------------------------
    private void InitPlayer()
    {
        if (Object.HasInputAuthority)
            Destroy(transform.Find("Minimap").gameObject);

        // Resolve the owner's nick name from the shared registry
        string ownerNick = "Player";
        if (LobbyNetworkManager.PlayerNickNames.TryGetValue(Object.InputAuthority, out string nick))
            ownerNick = nick;

        gameObject.name = ownerNick;

        rb = GetComponent<Rigidbody2D>();
        skin = GetComponent<SpriteRenderer>();
        player_collider = GetComponent<BoxCollider2D>();
        inventory = GetComponent<PlayerInventory>();

        main_hand = transform.Find("Main").gameObject;
        HandItem = main_hand.transform.Find("Item").transform;
        model = transform.Find("Model").transform;

        leg_L = model.Find("LegL").transform;
        leg_R = model.Find("LegR").transform;
        model_Pant_L = leg_L;
        model_Pant_R = leg_R;

        model_Body = model.Find("Body").transform;
        model_Head = model.Find("Head").transform;
        model_Hat = model_Head.Find("Hat").transform;
        model_Hair = model_Head.Find("Hair").transform;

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
        onTopDisplay = transform.Find("Canvas");
        healthBar = onTopDisplay.Find("HealthBar").GetComponent<UnityEngine.UI.Slider>();

        if (Object.HasInputAuthority)
        {
            transform.name = LobbyNetworkManager.LocalPlayerNickName;
            Debug.Log(LobbyNetworkManager.LocalPlayerNickName);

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

    void Update()
    {
        // Chờ Spawned() chạy xong mới có health, healthBar, rb
        if (health == null || healthBar == null || rb == null) return;

        stunTimer += Time.fixedDeltaTime;

        if (stunTimer <= 0)
            rb.linearVelocity = Vector2.zero;

        if (Object.HasInputAuthority && !fallen)
        {
            dashCooldownTimer += Time.fixedDeltaTime;

            if (stunTimer > 0f)
            {
                if (!PlayerUI.isChatting)
                {
                    movement.x = Input.GetAxis("Horizontal");
                    movement.y = Input.GetAxis("Vertical");

                    if (Input.GetKeyDown(KeyCode.Q) && !isDashing && dashCooldownTimer > 0f)
                    {
                        if (ConsumeMana(dashManaConsume))
                        {
                            if (rb.linearVelocity.magnitude > 0)
                                moveDirrection = rb.linearVelocity.normalized;

                            isDashing = true;
                            dashCooldownTimer = -dashCooldown;
                            dashTime = 0;
                        }
                    }
                }
            }

            if (Input.GetMouseButtonDown(0))
            {
                Vector2 fireDirection = (Camera.main.ScreenToWorldPoint(Input.mousePosition) - transform.position).normalized;
            }

            if (movement.magnitude > 1)
                movement.Normalize();

            if (movement.magnitude > 0.1f)
                targetVision = Mathf.Max(range + minVision, range + maxVision - moveZoomDecrease);
            else
                targetVision = range + maxVision;

            vision = Mathf.Lerp(vision, targetVision * cellSize, Time.deltaTime * zoomSpeed);

            if (cam.orthographic)
                cam.orthographicSize = Mathf.Lerp(cam.orthographicSize, vision, Time.deltaTime * zoomSpeed);
            else
                cam.fieldOfView = Mathf.Lerp(cam.fieldOfView, vision * zoomSpeed, Time.deltaTime * zoomSpeed);

            Vector3 targetCamPos = new Vector3(rb.position.x, rb.position.y, -10);
            cam.transform.position = Vector3.Lerp(cam.transform.position, targetCamPos, Time.deltaTime * 3f);

            mousePosition = cam.ScreenToWorldPoint(Input.mousePosition);
        }

        healthBar.value = (float)health.CurrentHealth / (float)health.MaxHealth;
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
    void FixedUpdate()
    {
        if (health == null || rb == null) return;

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

        if (fallen)
        {
            model.localRotation = Quaternion.Euler(0f, 0f, 90f);
            rb.linearVelocity = moveDirrection * 0;
            return;
        }
        else
        {
            model.localRotation = Quaternion.identity;
        }

        if (Object.HasInputAuthority)
        {
            if (stunTimer < 0)
                rb.linearVelocity = Vector2.zero;

            if (isDashing)
            {
                rb.linearVelocity = moveDirrection * dashSpeed;
                Physics2D.IgnoreLayerCollision(LayerMask.NameToLayer("Player"), LayerMask.NameToLayer("Enemy"), true);
                dashTime += Time.fixedDeltaTime;
                if (dashTime >= dashDuration)
                {
                    Physics2D.IgnoreLayerCollision(LayerMask.NameToLayer("Player"), LayerMask.NameToLayer("Enemy"), false);
                    isDashing = false;
                }
            }

            if (fallen)
            {
                if (_audioSource.isPlaying) _audioSource.Stop();
            }
            else
            {
                if (movement.magnitude > 0 && stunTimer > 0)
                {
                    rb.linearVelocity = Vector2.Lerp(rb.linearVelocity, movement * maxSpeed, Time.fixedDeltaTime * acceleration);
                    if (!_audioSource.isPlaying) _audioSource.Play();
                }
                else
                {
                    rb.linearVelocity = Vector2.Lerp(rb.linearVelocity, Vector2.zero, Time.fixedDeltaTime * deceleration);
                    if (_audioSource.isPlaying) _audioSource.Stop();
                }
            }

            Boolean lastMovingState = isMoving;
            isMoving = (rb.linearVelocity.magnitude > 0.2f);
            float forward = 1f;
            if (rb.linearVelocity.x < 0) forward = -1f;

            if (isMoving)
            {
                if (lastMovingState == false) { legProgresion = 0f; body_swing = 0f; }
                legProgresion += rb.linearVelocity.magnitude * forward * inverse * 0.04f;
                body_swing = 0.05f * Mathf.Sin(legProgresion);
                leg_L_swing = Mathf.MoveTowards(leg_L_swing, 60 * Mathf.Cos(legProgresion), Time.fixedDeltaTime * 1000);
                leg_R_swing = Mathf.MoveTowards(leg_R_swing, 60 * Mathf.Cos(legProgresion + Mathf.PI), Time.fixedDeltaTime * 1000);
            }
            else
            {
                body_swing = Mathf.MoveTowards(body_swing, 0, Time.fixedDeltaTime * 100);
                leg_L_swing = Mathf.MoveTowards(leg_L_swing, 0, Time.fixedDeltaTime * 250);
                leg_R_swing = Mathf.MoveTowards(leg_R_swing, 0, Time.fixedDeltaTime * 250);
            }

            leg_L.localRotation = Quaternion.Euler(new Vector3(0, 0, leg_L_swing));
            leg_R.localRotation = Quaternion.Euler(new Vector3(0, 0, leg_R_swing));
            model.localPosition = new Vector3(0, body_swing, 0);

            rb.position = new Vector2(
                Mathf.Clamp(rb.position.x, minBounds.x, maxBounds.x),
                Mathf.Clamp(rb.position.y, minBounds.y, maxBounds.y));

            Vector3 localScale = main_hand.transform.localScale;
            Vector3 scale = model.localScale;

            if (mousePosition.x > transform.position.x)
            {
                scale.x = Math.Abs(scale.x);
                inverse = 1f;
                localScale.y = Mathf.Abs(localScale.y);
            }
            else
            {
                scale.x = -Math.Abs(scale.x);
                inverse = -1f;
                localScale.y = -Mathf.Abs(localScale.y);
            }

            model.localScale = scale;
            main_hand.transform.localScale = localScale;

            recoilOffset = Mathf.SmoothDamp(recoilOffset, 0f, ref recoilVelocity, recoilRecoverySpeed * Time.deltaTime);
            currentSwing = Mathf.MoveTowards(currentSwing, targetSwing, swingSpeed * Time.deltaTime);
            if (currentSwing == targetSwing) targetSwing = 0f;

            Vector3 direction = mousePosition - main_hand.transform.position;
            float angle = Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg;
            lookDir = angle;

            main_hand.transform.rotation = Quaternion.Lerp(
                main_hand.transform.rotation,
                Quaternion.Euler(new Vector3(0, 0, angle + (currentSwing + swingOffset) * inverse)),
                rotationSpeed * Time.deltaTime);

            main_hand.transform.position =
                new Vector2(model.position.x, model.position.y) +
                new Vector2(mousePosition.x - rb.position.x, mousePosition.y - rb.position.y).normalized *
                (1 + recoilOffset) * Hand_Radius;
        }
    }
}
