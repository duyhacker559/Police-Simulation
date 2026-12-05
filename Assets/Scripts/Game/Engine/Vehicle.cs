using System.Collections.Generic;
using Fusion;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Xe 2D đơn giản: 1 ghế lái + 1 ghế khách. Người lái di chuyển bằng đúng code di chuyển của Player
/// (va chạm, đồng bộ mạng, camera...) nhưng dùng tốc độ riêng của xe (maxSpeed / acceleration / deceleration); xe chỉ "bám theo" người lái.
/// Ghế khách: NPC đang được người lái mang (phím H) hoặc 1 Player khác (phím G lên xe).
///
/// Prefab: NetworkObject + Vehicle (KHÔNG cần Rigidbody / NetworkTransform / Collider).
/// Gắn sprite xe vào `visual` (con của prefab) — xe tự lật trái/phải theo hướng chạy.
///
/// Gợi ý tương tác: canvas con tên "Prompt" (copy từ onTopDisplay/Prompt của NPC: Image fill + "Input" + "Des"),
/// đặt NGOÀI `visual` để chữ không bị lật. PlayerInventory bật/tắt canvas này và giữ phím `interactKey`
/// (không đăng ký vào InteractionSystem nên không dùng phím G/H chung).
/// </summary>
[DefaultExecutionOrder(100)]   // LateUpdate chạy SAU Player/NetworkTransform → xe bám đúng vị trí đã nội suy của frame này (không trễ 1 frame)
public class Vehicle : NetworkBehaviour, IInteractable
{
    public static readonly List<Vehicle> All = new List<Vehicle>();

    [Header("Info")]
    public string displayName = "Vehicle";
    public float interactRange = 2.5f;
    [Tooltip("Phím lên / xuống xe (giữ holdTime giây; 0 = bấm 1 lần). Khác phím của NPC (E) để không đè gợi ý nhau")]
    public KeyCode interactKey = KeyCode.V;
    public float holdTime = 0f;
    [Tooltip("Canvas gợi ý (con tên 'Prompt'). Trống = tự tìm theo tên")]
    [SerializeField] private Transform promptCanvas;

    [Header("Movement")]
    [Tooltip("Tốc độ tối đa CỦA XE (đơn vị/giây) — độc lập với tốc độ / class / buff của Player")]
    public float maxSpeed = 12f;
    [Tooltip("Độ tăng tốc của xe (càng lớn càng nhanh đạt maxSpeed)")]
    public float acceleration = 8f;
    [Tooltip("Độ giảm tốc khi thả phím (càng nhỏ xe càng trượt lâu)")]
    public float deceleration = 6f;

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

    [Networked] public NetworkId DriverId { get; set; }
    [Networked] public NetworkId PassengerId { get; set; }
    [Networked] public NetworkBool FacingRight { get; set; }
    [Networked] private Vector2 ParkedPos { get; set; }

    private Player _driver, _passenger;
    private Quaternion _baseRotation;
    private Rigidbody2D _rb;
    private Vector2 _lastDriverPos;
    private bool _hasLastPos;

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
        if (Object.HasStateAuthority) { ParkedPos = transform.position; FacingRight = true; }
        else transform.position = new Vector3(ParkedPos.x, ParkedPos.y, transform.position.z);
    }

    public override void Despawned(NetworkRunner runner, bool hasState) { All.Remove(this); }
    private void OnDestroy() { All.Remove(this); }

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
            }
            _lastDriverPos = pos;
            _hasLastPos = true;
            ParkedPos = pos;
        }
        else _hasLastPos = false;
    }

    // Mọi máy: xe bám người lái (sau khi Player đã được nội suy), không có người lái thì đứng ở ParkedPos
    private int _snapFrame = -1;
    private Vector2 _soundLastPos;
    private float _soundSpeed;
    private bool _soundInit;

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

        UpdateMoveSound(d != null);
    }

    // Âm thanh di chuyển (mọi máy): tốc độ lấy từ vị trí hiển thị của xe nên khớp với những gì người chơi nhìn thấy
    private void UpdateMoveSound(bool driven)
    {
        if (!hasMoveSound || moveSound == null) return;

        Vector2 p = transform.position;
        float dt = Time.deltaTime;
        if (!_soundInit) { _soundLastPos = p; _soundInit = true; }
        if (dt > 0.0001f)
        {
            float raw = (p - _soundLastPos).magnitude / dt;
            _soundSpeed = Mathf.Lerp(_soundSpeed, raw, 1f - Mathf.Exp(-15f * dt));
        }
        _soundLastPos = p;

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
            case PromptKind.Drive: return "Drive " + displayName;
            case PromptKind.Ride:  return "Ride " + displayName;
            case PromptKind.Exit:  return "Get off " + displayName;
            default:               return "";
        }
    }

    private Transform Prompt()
    {
        if (promptCanvas == null)
            foreach (Transform t in GetComponentsInChildren<Transform>(true))
                if (t.name == "Prompt") { promptCanvas = t; break; }
        return promptCanvas;
    }

    private static Transform FindChildOf(Transform root, string n)
    {
        foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            if (t != root && t.name == n) return t;
        return null;
    }

    /// <summary>Bật canvas Prompt (tắt nếu k == None) + cập nhật tên phím và mô tả (local, không đồng bộ).</summary>
    public void ShowPrompt(PromptKind k)
    {
        Transform c = Prompt();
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
    public void SetPromptFill(float fill)
    {
        Transform c = Prompt();
        Image img = c != null ? c.GetComponent<Image>() : null;
        if (img != null) img.fillAmount = Mathf.Clamp01(fill);
    }

    // ── IInteractable ───────────────────────────────────────────────────────
    public NetworkId InteractId => Object.Id;
    public Transform InteractPoint => transform;   // = vị trí người lái → khi đang ngồi trên xe, xe luôn là mục tiêu gần nhất để xuống
    public float InteractRange => interactRange;

    public bool CanInteract(Player player, InteractAction action)
    {
        if (action != InteractAction.Primary || player == null || player.fallen) return false;
        if (player.VehicleId.IsValid) return player.VehicleId == Object.Id;   // đang ở xe này → được xuống
        if (!DriverId.IsValid) return true;
        Player d = Driver;
        return allowPlayerPassenger && !PassengerId.IsValid && !player.IsCarrying && d != null && !d.IsCarrying;
    }

    // Xe không đăng ký InteractionSystem (phím G/H chung): gợi ý nằm ở canvas Prompt, phím = interactKey
    public string GetPrompt(Player player) => null;

    public void Interact(Player player, InteractAction action)
    {
        if (!Object.HasStateAuthority || action != InteractAction.Primary) return;

        if (player.VehicleId.IsValid)
        {
            if (player.VehicleId == Object.Id) Exit(player);
            return;
        }

        if (!DriverId.IsValid) Enter(player, true);
        else if (!PassengerId.IsValid) Enter(player, false);
    }
}
