using System.Collections.Generic;
using System.Globalization;
using Fusion;
using UnityEngine;

/// <summary>
/// Xe 2D đơn giản: 1 ghế lái + 1 ghế khách. Người lái di chuyển bằng đúng code di chuyển của Player
/// (va chạm, đồng bộ mạng, camera...) nhưng dùng tốc độ riêng của xe (maxSpeed / acceleration / deceleration); xe chỉ "bám theo" người lái.
/// Ghế khách: NPC đang được người lái mang (phím H) hoặc 1 Player khác (phím G lên xe).
///
/// Prefab: NetworkObject + Vehicle (KHÔNG cần Rigidbody / NetworkTransform / Collider).
/// Gắn sprite xe vào `visual` (con của prefab) — xe tự lật trái/phải theo hướng chạy.
///
/// Gợi ý tương tác: dùng PromptSystem chung (vòng sáng dưới chân + dòng phím trên PromptHUD), phím = `interactKey`.
/// Muốn chỉnh vòng sáng: gắn sẵn PromptGlow vào prefab (không gắn thì tự thêm vòng mặc định).
/// </summary>
[DefaultExecutionOrder(100)]   // LateUpdate chạy SAU Player/NetworkTransform → xe bám đúng vị trí đã nội suy của frame này (không trễ 1 frame)
public class Vehicle : NetworkBehaviour, IInteractable, IPromptSource
{
    public static readonly List<Vehicle> All = new List<Vehicle>();

    [Header("Info")]
    public string displayName = "Vehicle";
    public float interactRange = 2.5f;
    [Tooltip("Phím lên / xuống xe (giữ holdTime giây; 0 = bấm 1 lần). Cùng phím với đối tượng khác thì đối tượng gần nhất được ưu tiên")]
    public KeyCode interactKey = KeyCode.V;
    public float holdTime = 0f;

    [Header("Movement")]
    [Tooltip("Tốc độ tối đa CỦA XE (đơn vị/giây) — độc lập với tốc độ / class / buff của Player")]
    public float maxSpeed = 12f;
    [Tooltip("Độ tăng tốc của xe (càng lớn càng nhanh đạt maxSpeed)")]
    public float acceleration = 8f;
    [Tooltip("Độ giảm tốc khi thả phím (càng nhỏ xe càng trượt lâu)")]
    public float deceleration = 6f;

    [Header("Fuel")]
    [Tooltip("Dung tích bình xăng (lít)")]
    [Min(0.1f)] public float tankCapacity = 4f;
    [Tooltip("Xăng ban đầu khi xe spawn, theo % dung tích (random trong khoảng min..max)")]
    public Vector2 startFuelPercent = new Vector2(0.3f, 0.6f);
    [Tooltip("Lít xăng tiêu hao cho mỗi đơn vị quãng đường người lái di chuyển")]
    [Min(0f)] public float litersPerUnit = 0.02f;
    [Tooltip("Lít/giây tiêu hao khi có người lái (kể cả đứng yên, máy nổ). 0 = chỉ tốn khi chạy")]
    [Min(0f)] public float idleLitersPerSecond = 0f;
    [Tooltip("Hết xăng: tốc độ tối đa = maxSpeed × hệ số này (0 = xe đứng yên)")]
    [Range(0f, 1f)] public float emptyTankSpeedMultiplier = 0f;
    [Tooltip("Phím đổ xăng (cần Petrol Can trong túi). Đừng trùng F / R / G / H / V")]
    public KeyCode refuelKey = KeyCode.T;
    [Tooltip("Giữ phím bao lâu (giây) để đổ xăng; 0 = bấm 1 lần")]
    public float refuelHoldTime = 0.8f;
    [Tooltip("Bật: chỉ đổ xăng được khi ĐANG CẦM Petrol Can trên tay (prompt chỉ hiện lúc đó). Tắt: chỉ cần có can trong túi")]
    public bool refuelRequiresHolding = true;
    [Tooltip("Dưới mức % này mà người chơi không có Petrol Can thì prompt nhắc 'need a Petrol Can'")]
    [Range(0f, 1f)] public float lowFuelWarning = 0.25f;

    [Header("Seats")]
    [Tooltip("Vị trí ghế khách so với người lái khi xe quay PHẢI (tự đảo X khi quay trái)")]
    public Vector2 passengerOffset = new Vector2(-0.6f, 0f);
    [Tooltip("Cho Player khác ngồi ghế khách (NPC bị mang luôn ngồi ghế khách khi người lái đang lái)")]
    public bool allowPlayerPassenger = true;

    [Header("Collision")]
    [Tooltip("Collider (KHÔNG phải trigger) mô tả thân xe. Khi lái, xe bị barrier chặn theo hình dạng này; khi đỗ, xe cũng chặn người / NPC. " +
             "Trống = tự lấy Collider2D non-trigger đầu tiên trong prefab. Nên đặt ngoài `Visual` hoặc đối xứng trái/phải.")]
    [SerializeField] private Collider2D bodyCollider;

    [Header("Audio")]
    [Tooltip("Xe có âm thanh di chuyển (động cơ)? Bật thì AudioSource bên dưới tự phát (loop) khi xe chạy và tắt khi đứng yên. " +
             "Player ngồi trên xe không phát tiếng bước chân (Animator bị ép đứng yên).")]
    public bool hasMoveSound = false;
    [SerializeField] private AudioSource moveSound;
    [Tooltip("Xe chạy nhanh hơn mức này (đơn vị/giây) thì coi là đang di chuyển")]
    [SerializeField] private float soundMinSpeed = 0.5f;
    [Tooltip("Pitch ở tốc độ 0 → maxSpeed (để trống hiệu ứng = cùng giá trị)")]
    [SerializeField] private Vector2 pitchRange = new Vector2(0.9f, 1.3f);

    [Header("Visual")]
    [Tooltip("Sprite xe — lật theo hướng chạy. Trống = lật cả object")]
    [SerializeField] private Transform visual;
    [Tooltip("Người lái đi ngang ít nhất bấy nhiêu mỗi tick thì mới đổi hướng xe")]
    [SerializeField] private float flipThreshold = 0.002f;

    [Header("Animation")]
    [Tooltip("Animator của xe (tuỳ chọn). Trống = không animate. Parameter nào controller không có thì bỏ qua. " +
             "Gợi ý: Parked (không ai ngồi) → Idle (có người, đứng yên) → Moving (đang chạy); trigger Start / Stop khi bắt đầu / dừng chạy")]
    [SerializeField] private Animator animator;
    [Tooltip("Bool: đang chạy")]
    [SerializeField] private string movingParam = "IsMoving";
    [Tooltip("Bool: có người ngồi trên xe (lái hoặc khách). Có người mà không chạy = idle trên xe")]
    [SerializeField] private string occupiedParam = "IsOccupied";
    [Tooltip("Bool: có người LÁI (xe nổ máy)")]
    [SerializeField] private string drivenParam = "IsDriven";
    [Tooltip("Float: tốc độ hiện tại (đơn vị / giây)")]
    [SerializeField] private string speedParam = "Speed";
    [Tooltip("Float 0..1: tốc độ / maxSpeed (để blend tree)")]
    [SerializeField] private string speedRatioParam = "SpeedRatio";
    [Tooltip("Trigger: vừa bắt đầu chạy")]
    [SerializeField] private string startTrigger = "Start";
    [Tooltip("Trigger: vừa dừng lại")]
    [SerializeField] private string stopTrigger = "Stop";
    [Tooltip("Tốc độ tối thiểu để tính là đang chạy; dừng khi xuống dưới một nửa mức này (tránh nhấp nháy)")]
    [SerializeField] private float animMoveSpeed = 0.5f;

    [Networked] public NetworkId DriverId { get; set; }
    [Networked] public NetworkId PassengerId { get; set; }
    [Networked] public NetworkBool FacingRight { get; set; }
    /// <summary>Xăng còn lại (lít). Host ghi, mọi máy đọc.</summary>
    [Networked] public float Fuel { get; set; }
    [Networked] private Vector2 ParkedPos { get; set; }

    private Player _driver, _passenger;
    private Quaternion _baseRotation;
    private Rigidbody2D _rb;
    private Vector2 _lastDriverPos;
    private bool _hasLastPos;

    // ── Xăng ────────────────────────────────────────────────────────────────
    public float TankCapacity => Mathf.Max(0.1f, tankCapacity);
    public float FuelRatio => Mathf.Clamp01(Fuel / TankCapacity);
    public bool HasFuel => Fuel > 0.001f;
    /// <summary>Tốc độ tối đa thực tế: hết xăng thì bị hạ theo emptyTankSpeedMultiplier. Player đọc giá trị này khi lái.</summary>
    public float CurrentMaxSpeed => HasFuel ? maxSpeed : maxSpeed * emptyTankSpeedMultiplier;

    private static string Liters(float v) => v.ToString("0.#", CultureInfo.InvariantCulture) + "L";
    /// <summary>"2.5L/4L"</summary>
    public string FuelText => Liters(Fuel) + "/" + Liters(TankCapacity);

    /// <summary>CHỈ host: thêm xăng, trả về số lít thực sự vào bình.</summary>
    public float AddFuel(float liters)
    {
        if (!Object.HasStateAuthority || liters <= 0f) return 0f;
        float added = Mathf.Min(liters, TankCapacity - Fuel);
        if (added <= 0f) return 0f;
        Fuel += added;
        return added;
    }

    /// <summary>Xe gần `pos` nhất trong tầm tương tác (null nếu không có).</summary>
    public static Vehicle NearestTo(Vector2 pos, float extraRange = 0f)
    {
        Vehicle best = null;
        float bestSqr = float.MaxValue;
        foreach (Vehicle v in All)
        {
            if (v == null) continue;
            float r = v.interactRange + extraRange;
            float d = ((Vector2)v.transform.position - pos).sqrMagnitude;
            if (d <= r * r && d < bestSqr) { bestSqr = d; best = v; }
        }
        return best;
    }

    public Player Driver => Resolve(DriverId, ref _driver);
    public Player Passenger => Resolve(PassengerId, ref _passenger);

    public Collider2D BodyCollider
    {
        get
        {
            if (bodyCollider == null)
                foreach (Collider2D c in GetComponentsInChildren<Collider2D>(true))
                    if (!c.isTrigger) { bodyCollider = c; break; }
            return bodyCollider;
        }
    }

    private Player Resolve(NetworkId id, ref Player cache)
    {
        if (!id.IsValid || Runner == null) { cache = null; return null; }
        if (cache == null || cache.Object == null || cache.Object.Id != id)
            cache = Runner.TryFindObject(id, out NetworkObject no) ? no.GetComponent<Player>() : null;
        return cache;
    }

    /// <summary>Vị trí ghế khách để HIỂN THỊ (dựa trên vị trí đã nội suy của người lái) — dùng trong LateUpdate.</summary>
    public Vector2 PassengerPosition => SeatPosition(true);

    /// <summary>Vị trí ghế khách theo TICK (dựa trên transform thật của người lái) — dùng trong FixedUpdateNetwork / logic host.</summary>
    public Vector2 PassengerTickPosition => SeatPosition(false);

    private Vector2 SeatPosition(bool visualPos)
    {
        Player d = Driver;
        Vector2 basePos = d != null ? (visualPos ? d.VisualPosition : (Vector2)d.transform.position) : (Vector2)transform.position;
        Vector2 off = passengerOffset;
        if (!FacingRight) off.x = -off.x;
        return basePos + off;
    }

    // ── Vòng đời ────────────────────────────────────────────────────────────
    private void Awake()
    {
        // Xe KHÔNG bao giờ xoay: nhớ góc ban đầu và ép về góc đó mỗi frame.
        // Nếu prefab lỡ có Rigidbody2D (dynamic) thì va chạm với barrier sẽ làm nó quay / bị đẩy → chuyển sang kinematic + khoá xoay.
        _baseRotation = transform.rotation;
        _rb = GetComponent<Rigidbody2D>();
        if (_rb != null)
        {
            _rb.bodyType = RigidbodyType2D.Kinematic;
            _rb.freezeRotation = true;
            _rb.interpolation = RigidbodyInterpolation2D.None;   // xe do script đặt vị trí; 'Interpolate' sẽ giành quyền với transform → giật
            _rb.angularVelocity = 0f;
            _rb.linearVelocity = Vector2.zero;
        }
    }

    public override void Spawned()
    {
        All.Add(this);
        PromptSystem.Register(this);
        _refuelPrompt = new RefuelPrompt(this);
        PromptSystem.Register(_refuelPrompt);
        if (Object.HasStateAuthority)
        {
            ParkedPos = transform.position;
            FacingRight = true;
            Fuel = TankCapacity * UnityEngine.Random.Range(Mathf.Min(startFuelPercent.x, startFuelPercent.y), Mathf.Max(startFuelPercent.x, startFuelPercent.y));
        }
        else transform.position = new Vector3(ParkedPos.x, ParkedPos.y, transform.position.z);
    }

    public override void Despawned(NetworkRunner runner, bool hasState) { All.Remove(this); PromptSystem.Unregister(this); PromptSystem.Unregister(_refuelPrompt); }
    private void OnDestroy() { All.Remove(this); PromptSystem.Unregister(this); PromptSystem.Unregister(_refuelPrompt); }

    // Host: xe bám theo người lái, dọn ghế khi người ngồi gục / thoát game
    public override void FixedUpdateNetwork()
    {
        if (!Object.HasStateAuthority) return;

        Player d = Driver;
        if (DriverId.IsValid && (d == null || d.fallen)) { if (d != null) Exit(d); else DriverId = default; d = Driver; }

        Player p = Passenger;
        if (PassengerId.IsValid && (p == null || p.fallen)) { if (p != null) Exit(p); else PassengerId = default; }

        if (d != null)
        {
            Vector2 pos = d.transform.position;
            if (_hasLastPos)
            {
                float dx = pos.x - _lastDriverPos.x;
                if (Mathf.Abs(dx) > flipThreshold) FacingRight = dx > 0f;

                // Tiêu hao xăng theo quãng đường đã chạy + (tuỳ chọn) máy nổ không tải
                float burn = Vector2.Distance(pos, _lastDriverPos) * litersPerUnit + idleLitersPerSecond * Runner.DeltaTime;
                if (burn > 0f && Fuel > 0f) Fuel = Mathf.Max(0f, Fuel - burn);
            }
            _lastDriverPos = pos;
            _hasLastPos = true;
            ParkedPos = pos;
        }
        else _hasLastPos = false;
    }

    // Mọi máy: xe bám người lái (sau khi Player đã được nội suy), không có người lái thì đứng ở ParkedPos
    private int _snapFrame = -1;
    private float _soundSpeed;

    /// <summary>
    /// Đặt xe đúng vị trí người lái. Player gọi hàm này ở cuối LateUpdate của chính nó với cùng `pos` đã dùng cho camera/animation
    /// → xe luôn cùng frame, cùng vị trí với người lái (không phụ thuộc thứ tự LateUpdate giữa các script).
    /// </summary>
    public void SnapToDriver(Vector2 pos)
    {
        //_snapFrame = Time.frameCount;
        transform.position = new Vector3(pos.x, pos.y, transform.position.z);
        transform.rotation = _baseRotation;   // chạm barrier cũng không xoay
        //if (_rb != null) { _rb.position = pos; _rb.angularVelocity = 0f; _rb.linearVelocity = Vector2.zero; }   // giữ collider khớp vị trí xe
    }

    // ── Animation (mọi máy): đọc tốc độ từ vị trí hiển thị của xe ────────────
    private Vector2 _speedLastPos;
    private bool _speedInit;
    private float _speed;
    private bool _animMoving;
    private readonly Dictionary<int, AnimatorControllerParameterType> _animParams = new Dictionary<int, AnimatorControllerParameterType>();

    private void BindAnimator()
    {
        _animParams.Clear();
        if (animator == null || animator.runtimeAnimatorController == null) return;
        foreach (AnimatorControllerParameter ap in animator.parameters) _animParams[ap.nameHash] = ap.type;
    }

    private bool HasParam(string name, AnimatorControllerParameterType type)
    {
        return !string.IsNullOrEmpty(name) && _animParams.TryGetValue(Animator.StringToHash(name), out var t) && t == type;
    }

    private void SetBool(string name, bool v) { if (HasParam(name, AnimatorControllerParameterType.Bool)) animator.SetBool(name, v); }
    private void SetFloat(string name, float v) { if (HasParam(name, AnimatorControllerParameterType.Float)) animator.SetFloat(name, v); }
    private void Fire(string name) { if (HasParam(name, AnimatorControllerParameterType.Trigger)) animator.SetTrigger(name); }

    private void UpdateSpeed(float dt)
    {
        Vector2 p = transform.position;
        if (!_speedInit) { _speedLastPos = p; _speedInit = true; }
        if (dt > 0.0001f)
        {
            float raw = (p - _speedLastPos).magnitude / dt;
            _speed = Mathf.Lerp(_speed, raw, 1f - Mathf.Exp(-15f * dt));
        }
        _speedLastPos = p;
    }

    private void UpdateAnimation(bool driven)
    {
        if (animator == null) return;
        if (_animParams.Count == 0) BindAnimator();

        // Có độ trễ: bắt đầu chạy khi >= ngưỡng, dừng khi < nửa ngưỡng
        bool moving = driven && (_animMoving ? _speed >= animMoveSpeed * 0.5f : _speed >= animMoveSpeed);
        if (moving != _animMoving)
        {
            _animMoving = moving;
            Fire(moving ? startTrigger : stopTrigger);
        }

        SetBool(movingParam, moving);
        SetBool(occupiedParam, driven || Passenger != null);
        SetBool(drivenParam, driven);
        SetFloat(speedParam, _speed);
        SetFloat(speedRatioParam, Mathf.Clamp01(_speed / Mathf.Max(maxSpeed, 0.01f)));
    }

    private void LateUpdate()
    {
        if (Runner == null) return;

        // Có người lái mà Player chưa snap trong frame này (Player.LateUpdate return sớm) → tự bám theo như dự phòng
        Player d = Driver;
        if (d != null) { SnapToDriver(d.renderPart.transform.position); }
        else
        {
            transform.position = new Vector3(ParkedPos.x, ParkedPos.y, transform.position.z);
            transform.rotation = _baseRotation;
            if (_rb != null) { _rb.position = ParkedPos; _rb.angularVelocity = 0f; _rb.linearVelocity = Vector2.zero; }
        }

        Transform flip = visual != null ? visual : transform;
        Vector3 ls = flip.localScale;
        ls.x = FacingRight ? Mathf.Abs(ls.x) : -Mathf.Abs(ls.x);
        flip.localScale = ls;

        UpdateSpeed(Time.deltaTime);
        UpdateMoveSound(d != null);
        UpdateAnimation(d != null);
    }

    // Âm thanh di chuyển (mọi máy): tốc độ lấy từ vị trí hiển thị của xe nên khớp với những gì người chơi nhìn thấy
    private void UpdateMoveSound(bool driven)
    {
        if (!hasMoveSound || moveSound == null) return;

        _soundSpeed = _speed;
        bool moving = driven && _soundSpeed > soundMinSpeed;
        if (moving)
        {
            moveSound.loop = true;
            moveSound.pitch = Mathf.Lerp(pitchRange.x, pitchRange.y, Mathf.Clamp01(_soundSpeed / Mathf.Max(maxSpeed, 0.01f)));
            if (!moveSound.isPlaying) moveSound.Play();
        }
        else if (moveSound.isPlaying) moveSound.Stop();
    }

    // ── Lên / xuống xe (host) ───────────────────────────────────────────────
    private void Enter(Player player, bool asDriver)
    {
        player.VehicleId = Object.Id;
        player.VehicleSeat = asDriver ? 1 : 2;
        if (asDriver) DriverId = player.Object.Id;
        else PassengerId = player.Object.Id;
    }

    private void Exit(Player player)
    {
        bool wasDriver = player.VehicleSeat == 1;
        player.VehicleId = default;
        player.VehicleSeat = 0;

        if (wasDriver)
        {
            DriverId = default;
            // Khách ngồi lại thì lên ghế lái
            Player p = Passenger;
            if (p != null)
            {
                PassengerId = default;
                p.VehicleSeat = 1;
                DriverId = p.Object.Id;
            }
        }
        else PassengerId = default;
    }

    // ── Gợi ý trên canvas (giống Npc.ShowPrompt) ────────────────────────────
    public enum PromptKind { None, Drive, Ride, Exit }

    public PromptKind GetPromptKind(Player player)
    {
        if (player == null || !CanInteract(player, InteractAction.Primary)) return PromptKind.None;
        if (player.VehicleId == Object.Id) return PromptKind.Exit;
        return DriverId.IsValid ? PromptKind.Ride : PromptKind.Drive;
    }

    private string PromptText(PromptKind k)
    {
        switch (k)
        {
            case PromptKind.Drive: return "Drive " + displayName + " (" + FuelText + ")";
            case PromptKind.Ride:  return "Ride " + displayName + " (" + FuelText + ")";
            case PromptKind.Exit:  return "Get off " + displayName + " (" + FuelText + ")";
            default:               return "";
        }
    }

    // ── IPromptSource (PromptSystem) ────────────────────────────────────────
    private PromptGlow _glow;

    public Transform PromptPoint => transform;   // = vị trí người lái khi đang chạy
    public float PromptRange => interactRange;

    public bool TryGetPrompt(Player player, out PromptInfo info)
    {
        PromptKind k = GetPromptKind(player);
        info = new PromptInfo { key = interactKey, text = PromptText(k), holdTime = holdTime };
        return k != PromptKind.None;
    }

    public void OnPromptTriggered(Player player)
    {
        if (GetPromptKind(player) == PromptKind.None) return;
        player.RequestInteract(InteractId, InteractAction.Primary);
    }

    public string PromptGroup => "vehicle";

    public void OnPromptNear(bool near) { }

    // Vòng sáng chỉ bật cho xe gần nhất trong các xe đang ở gần
    public void OnPromptHighlight(bool on)
    {
        if (_glow == null) _glow = PromptGlow.Ensure(gameObject);
        _glow.SetVisible(on);
    }

    // ── Đổ xăng (prompt riêng, cùng nhóm "vehicle") ─────────────────────────
    private RefuelPrompt _refuelPrompt;

    private bool CanRefuel(Player player)
    {
        if (player == null || player.fallen || Fuel >= TankCapacity - 0.01f) return false;
        if (player.VehicleId.IsValid && player.VehicleId != Object.Id) return false;
        PlayerInventory inv = player.GetComponent<PlayerInventory>();
        return inv != null && CanItem(inv) != null;
    }

    private ItemInstance CanItem(PlayerInventory inv) => refuelRequiresHolding ? inv.HeldPetrolCan() : inv.FindPetrolCan();

    private bool TryGetRefuelPrompt(Player player, out PromptInfo info)
    {
        info = default;
        if (player == null || player.fallen || Fuel >= TankCapacity - 0.01f) return false;
        if (player.VehicleId.IsValid && player.VehicleId != Object.Id) return false;

        PlayerInventory inv = player.GetComponent<PlayerInventory>();
        ItemInstance canInst = inv != null ? CanItem(inv) : null;
        if (canInst != null)
        {
            Item can = canInst.itemRef;
            float room = TankCapacity - Fuel;
            float add = can.fillsTank ? room : Mathf.Min(room, can.fuelAmount);
            info = new PromptInfo { key = refuelKey, text = "Refuel " + displayName + " +" + Liters(add) + " (" + FuelText + ")", holdTime = refuelHoldTime };
            return true;
        }

        if (FuelRatio < lowFuelWarning)
        {
            info = new PromptInfo { key = KeyCode.None, text = displayName + ": low fuel (" + FuelText + ") - " + (refuelRequiresHolding ? "hold a Petrol Can" : "need a Petrol Can"), holdTime = 0f };
            return true;
        }
        return false;
    }

    // Host: dùng 1 bình xăng trong túi người chơi để đổ vào xe
    private void TryRefuel(Player player)
    {
        if (!CanRefuel(player)) return;
        PlayerInventory inv = player.GetComponent<PlayerInventory>();
        float room = TankCapacity - Fuel;
        Item can = inv.ConsumePetrolCan(refuelRequiresHolding);
        if (can == null) return;

        float added = AddFuel(can.fillsTank ? room : can.fuelAmount);
        player.Rpc_Toast(displayName + " refueled +" + Liters(added) + " (" + FuelText + ")");
    }

    private class RefuelPrompt : IPromptSource
    {
        private readonly Vehicle _v;
        public RefuelPrompt(Vehicle v) { _v = v; }
        private bool Dead => _v == null;

        public Transform PromptPoint => Dead ? null : _v.transform;
        public float PromptRange => Dead ? 0f : _v.interactRange;
        public string PromptGroup => "vehicle";

        public bool TryGetPrompt(Player player, out PromptInfo info)
        {
            info = default;
            return !Dead && _v.TryGetRefuelPrompt(player, out info);
        }

        public void OnPromptTriggered(Player player)
        {
            if (!Dead && player != null) player.RequestInteract(_v.InteractId, InteractAction.Refuel);
        }

        public void OnPromptNear(bool near) { }
        public void OnPromptHighlight(bool on) { if (!Dead) _v.OnPromptHighlight(on); }
    }

    // ── IInteractable ───────────────────────────────────────────────────────
    public NetworkId InteractId => Object.Id;
    public Transform InteractPoint => transform;   // = vị trí người lái → khi đang ngồi trên xe, xe luôn là mục tiêu gần nhất để xuống
    public float InteractRange => interactRange;

    public bool CanInteract(Player player, InteractAction action)
    {
        if (player == null || player.fallen) return false;
        if (action == InteractAction.Refuel) return CanRefuel(player);
        if (action != InteractAction.Primary) return false;
        if (player.VehicleId.IsValid) return player.VehicleId == Object.Id;   // đang ở xe này → được xuống
        if (!DriverId.IsValid) return true;
        Player d = Driver;
        return allowPlayerPassenger && !PassengerId.IsValid && !player.IsCarrying && d != null && !d.IsCarrying;
    }

    // Xe không đăng ký InteractionSystem (phím G/H chung): gợi ý do PromptSystem lo, phím = interactKey
    public string GetPrompt(Player player) => null;

    public void Interact(Player player, InteractAction action)
    {
        if (!Object.HasStateAuthority) return;
        if (action == InteractAction.Refuel) { TryRefuel(player); return; }
        if (action != InteractAction.Primary) return;

        if (player.VehicleId.IsValid)
        {
            if (player.VehicleId == Object.Id) Exit(player);
            return;
        }

        if (!DriverId.IsValid) Enter(player, true);
        else if (!PassengerId.IsValid) Enter(player, false);
    }
}
