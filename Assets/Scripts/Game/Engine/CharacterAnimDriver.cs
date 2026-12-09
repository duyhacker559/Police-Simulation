using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Điều khiển Animator của một "rig" nhân vật (Body + Hand layer Item) — cùng cách làm với Player,
/// tách ra thành component dùng chung để Npc (prefab chung cho mọi NpcData) dùng lại.
///
/// - Body: Animator Body (Moving / Speed / WalkDir / Fallen / Running / Stunned / Talking, trigger Death / Spawn / Hit).
///   Parameter nào không có hoặc sai kiểu trong controller thì bỏ qua.
/// - Hand: AnimatorOverrideController, layer "Item". Clip của Item (hold / attack / reload / equip)
///   ghi đè 4 clip base. Model cầm tay vẽ vào ItemR / ItemL (Item.model_R / model_L), null → Empty Hand.
/// </summary>
public class CharacterAnimDriver : MonoBehaviour
{
    [Header("Body")]
    [Tooltip("Animator điều khiển Body / chân (đi, đứng, nằm...). Skin do Animation đảm nhiệm.")]
    [SerializeField] private Animator animator;

    [Header("Hand")]
    [Tooltip("Animator của TAY — nơi chạy clip lấy từ Item (hold / attack / reload / equip). Nên gắn ở Render/Hand")]
    [SerializeField] private Animator handAnimator;
    [Tooltip("Controller của tay (layer Item). Trống = dùng controller đang gắn trên handAnimator")]
    [SerializeField] private RuntimeAnimatorController handBaseController;
    [Tooltip("4 clip base: phải đúng là clip đang dùng trong các state của layer Item")]
    [SerializeField] private AnimationClip holdBaseClip;
    [SerializeField] private AnimationClip attackBaseClip;
    [SerializeField] private AnimationClip reloadBaseClip;
    [SerializeField] private AnimationClip equipBaseClip;
    [Tooltip("Nơi hiển thị model tay phải (Item.model_R)")]
    [SerializeField] private Transform itemR;
    [Tooltip("Nơi hiển thị model tay trái (Item.model_L)")]
    [SerializeField] private Transform itemL;
    [Tooltip("Dữ liệu 'tay không' — dùng khi không cầm item nào")]
    [SerializeField] private Item emptyHand;

    [Header("Hand rig (cùng cấu trúc với Player: Render/Hand/Recoil/HandRoot)")]
    [Tooltip("Hand — lật theo hướng nhìn (scale.y). Trống = tìm con tên 'Hand'")]
    [SerializeField] private Transform hand;
    [Tooltip("Phần xoay theo hướng nhắm. Trống = dùng Hand")]
    [SerializeField] private Transform handRotation;
    [Tooltip("Recoil — đặt vị trí local: recoil + handOffset của vũ khí. Trống = tìm con tên 'Recoil' dưới Hand")]
    [SerializeField] private Transform handRecoil;
    [SerializeField] private float recoilForce = 2f;
    [SerializeField] private float recoilRecoverySpeed = 5f;
    [SerializeField] private float swingSpeed = 10f;
    [SerializeField] private float rotationSpeed = 10f;

    [Header("Hand parameters")]
    [SerializeField] private string handHoldingParam = "IsHoldingItem";
    [SerializeField] private string handAttackTrigger = "ItemAttack";
    [SerializeField] private string handReloadTrigger = "ItemReload";
    [SerializeField] private string handEquipTrigger = "ItemEquip";

    [Header("Body parameters")]
    [SerializeField] private string animMoving = "Moving";    // bool
    [SerializeField] private string animSpeed = "Speed";      // float
    [SerializeField] private string animWalkDir = "WalkDir";  // float: +đi về phía nhìn, -đi lùi
    [SerializeField] private string animFallen = "Fallen";    // bool
    [SerializeField] private string animRunning = "Running";  // bool
    [SerializeField] private string animStunned = "Stunned";  // bool
    [SerializeField] private string animTalking = "Talking";  // bool
    [SerializeField] private string animDeath = "Death";      // trigger
    [SerializeField] private string animSpawn = "Spawn";      // trigger
    [SerializeField] private string animHit = "Hit";          // trigger

    /// <summary>Item đang vẽ trên tay (item đang cầm, hoặc emptyHand).</summary>
    public Item HeldItemData { get; private set; }
    public Transform HeldModelR { get; private set; }
    public Transform HeldModelL { get; private set; }

    public bool HasBodyAnimator => animator != null && animator.runtimeAnimatorController != null;
    public bool HasHand => handAnimator != null || itemR != null || itemL != null;

    // ── Parameter helper: bỏ qua parameter không tồn tại / sai kiểu ─────────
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
            => _a != null && !string.IsNullOrEmpty(name)
               && _types.TryGetValue(Animator.StringToHash(name), out AnimatorControllerParameterType t) && t == type;

        public void Bool(string name, bool v) { if (Has(name, AnimatorControllerParameterType.Bool)) _a.SetBool(name, v); }
        public void Float(string name, float v) { if (Has(name, AnimatorControllerParameterType.Float)) _a.SetFloat(name, v); }
        public void Trigger(string name) { if (Has(name, AnimatorControllerParameterType.Trigger)) _a.SetTrigger(name); }
        public void ResetTrigger(string name) { if (Has(name, AnimatorControllerParameterType.Trigger)) _a.ResetTrigger(name); }
    }

    private readonly AnimParams _body = new AnimParams();
    private readonly AnimParams _hand = new AnimParams();
    private AnimatorOverrideController _handOverride;
    private readonly List<KeyValuePair<AnimationClip, AnimationClip>> _overrideBuf =
        new List<KeyValuePair<AnimationClip, AnimationClip>>();
    private bool _heldBuilt;

    private void Awake()
    {
        _body.Bind(animator);

        if (hand == null) hand = FindDeep(transform, "Hand");
        if (handRecoil == null && hand != null) handRecoil = FindDeep(hand, "Recoil");
        if (handRotation == null) handRotation = hand;

        // Slot cầm vũ khí / animator tay: tự tìm theo tên nếu chưa gán (model tối giản hay quên gán)
        Transform handRoot = hand != null ? hand : transform;
        if (itemR == null) itemR = FindDeep(handRoot, "ItemR");
        if (itemL == null) itemL = FindDeep(handRoot, "ItemL");
        if (handAnimator == null && hand != null) handAnimator = hand.GetComponent<Animator>();
    }

    private static Transform FindDeep(Transform root, string name)
    {
        foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            if (t != root && t.name == name) return t;
        return null;
    }

    // ── Hand rig (flip / xoay / recoil / handOffset) — cùng công thức với Player.AnimateVisual ──
    private float _recoilOffset, _currentSwing, _targetSwing;

    /// <summary>Vị trí trục xoay của tay (gốc để tính hướng nhắm tới mục tiêu).</summary>
    public Vector3 HandPosition => handRotation != null ? handRotation.position : transform.position;

    public bool HasHandRig => hand != null && handRotation != null && handRecoil != null;

    /// <summary>Item đang cầm (hoặc Empty Hand nếu tay không) — tay không vẫn có swing / offset / recoil riêng để phản công.</summary>
    public Item EmptyHand => emptyHand;

    /// <summary>Giật + vung tay khi bắn / đánh (giống Player.TriggerRecoil / TriggerSwing). `item` null → dùng HeldItemData (vũ khí hoặc Empty Hand).</summary>
    public void KickHand(Item item = null)
    {
        if (item == null) item = HeldItemData;
        if (item == null) return;
        _recoilOffset = recoilForce * item.recoil;
        _targetSwing = item.swing;
    }

    /// <summary>
    /// Mỗi frame: lật Hand theo hướng nhìn, xoay theo `aimAngle` (độ) + swing, đặt Recoil = recoil + handOffset.
    /// Swing offset / handOffset lấy từ item đang cầm (HeldItemData): vũ khí khi cầm, Empty Hand khi tay không.
    /// snap = true: xoay ngay tới góc đích không nội suy (dùng ngay trước khi bắn để Muzzle đúng hướng).
    /// </summary>
    public void AimHand(float aimAngle, bool facingRight, float dt, bool snap = false)
    {
        Item held = HeldItemData;
        if (!HasHandRig) return;
        if (!hand.gameObject.activeSelf) hand.gameObject.SetActive(true);

        _recoilOffset = Mathf.Lerp(_recoilOffset, 0f, 1f - Mathf.Exp(-recoilRecoverySpeed * dt));
        _currentSwing = Mathf.MoveTowards(_currentSwing, _targetSwing, swingSpeed * dt);
        if (_currentSwing == _targetSwing) _targetSwing = 0f;

        // Model (cha của Hand) bị lật bằng scale.x = -1 khi quay mặt: phép lật đó đảo luôn hướng trục X của Hand và chiều sprite.
        // Bù lại theo scale thực của cha để tay luôn chỉ đúng hướng nhắm và không bị ngược, dù cha lật hay không.
        // (Cha không lật → đúng bằng công thức của Player: scale.y = ±1 theo hướng nhìn, góc = aimAngle.)
        Transform flipParent = hand.parent;
        float parentDet = 1f;
        if (flipParent != null)
        {
            Vector3 pl = flipParent.lossyScale;
            parentDet = Mathf.Sign(pl.x * pl.y) < 0f ? -1f : 1f;
        }

        Vector3 ls = hand.localScale;
        ls.y = Mathf.Abs(ls.y) * (facingRight ? 1f : -1f) * parentDet;
        hand.localScale = ls;

        Transform rotParent = handRotation.parent;
        bool parentMirrorsX = rotParent != null && rotParent.lossyScale.x < 0f;

        float angle = aimAngle + (_currentSwing + (held != null ? held.swingOffset : 0f)) * -1f * (facingRight ? 1f : -1f);
        if (parentMirrorsX) angle = 180f - angle;   // phản chiếu qua trục dọc để bù cha bị lật

        handRotation.rotation = Quaternion.Lerp(
            handRotation.rotation,
            Quaternion.Euler(0f, 0f, angle),
            snap ? 1f : 1f - Mathf.Exp(-rotationSpeed * 1.1f * dt));

        float offsetX = held != null ? held.handOffset_X : 0f;
        float offsetY = held != null ? held.handOffset_Y : 0f;
        handRecoil.localPosition = new Vector2(_recoilOffset + offsetX, offsetY);
    }

    /// <summary>
    /// Đưa tay về tư thế gốc ngay lập tức (dùng khi nằm gục / đầu hàng): xoá recoil + swing, bỏ trigger đang chờ,
    /// xoay tay về hướng nhìn mặc định (góc 0, không nội suy từ góc nhắm cũ).
    /// </summary>
    public void ResetHand(bool facingRight)
    {
        if (!HasHandRig) return;
        _recoilOffset = 0f;
        _currentSwing = 0f;
        _targetSwing = 0f;
        ResetHandTriggers();
        AimHand(0f, facingRight, 0f, true);
    }

    // ── Body ────────────────────────────────────────────────────────────────

    /// <summary>Skin theo data: đổi AnimatorController của Body (null hoặc cùng controller → giữ nguyên).</summary>
    public void SetBodyController(RuntimeAnimatorController controller)
    {
        if (animator == null || controller == null || animator.runtimeAnimatorController == controller) return;
        animator.runtimeAnimatorController = controller;
        _body.Bind(animator);
        PlaySpawn();   // đổi controller reset state → phát lại Spawn
    }

    public void SetBody(bool moving, float speed, float walkDir, bool fallen, bool running, bool stunned, bool talking)
    {
        _body.Bool(animMoving, moving);
        _body.Float(animSpeed, speed);
        _body.Float(animWalkDir, walkDir);
        _body.Bool(animFallen, fallen);
        _body.Bool(animRunning, running);
        _body.Bool(animStunned, stunned);
        _body.Bool(animTalking, talking);
    }

    public void PlaySpawn() { _body.ResetTrigger(animDeath); _body.Trigger(animSpawn); }
    public void PlayDeath() { _body.ResetTrigger(animSpawn); _body.Trigger(animDeath); }
    public void PlayHit() { _body.Trigger(animHit); }

    // ── Hand ────────────────────────────────────────────────────────────────

    /// <summary>Đặt item hiển thị trên tay. null (không cầm gì) → dùng emptyHand. Cùng item thì không dựng lại.</summary>
    public void SetHeldItem(Item item)
    {
        Item data = item != null ? item : emptyHand;
        if (data == HeldItemData && _heldBuilt) return;
        bool changed = HeldItemData != null;   // lần dựng đầu tiên thì không phát Equip
        HeldItemData = data;
        _heldBuilt = true;

        HeldModelR = BuildHeldModel(itemR, data != null ? data.HeldModelR : null, data != null ? data.heldModelOffset : Vector2.zero, data);
        HeldModelL = BuildHeldModel(itemL, data != null ? data.model_L : null, data != null ? data.heldModelOffset_L : Vector2.zero, data);

        EnsureHandOverride();
        ApplyHandClips(data);
        if (handAnimator != null && _handOverride != null && handAnimator.isActiveAndEnabled)
            handAnimator.Update(0f);   // áp clip mới ngay, tránh giật pose 1 frame

        ResetHandTriggers();
        _hand.Bool(handHoldingParam, item != null);
        if (changed && data != null) PlayHandTrigger(data.equipAnimation, handEquipTrigger);
    }

    public void PlayHandAttack() { PlayHandTrigger(HeldItemData != null ? HeldItemData.attackAnimation : null, handAttackTrigger); }
    public void PlayHandReload() { PlayHandTrigger(HeldItemData != null ? HeldItemData.reloadAnimation : null, handReloadTrigger); }

    private static Transform BuildHeldModel(Transform slot, GameObject prefab, Vector2 offset, Item owner)
    {
        if (slot == null) return null;

        foreach (Transform child in slot) Destroy(child.gameObject);
        if (prefab == null) return null;

        GameObject go = Instantiate(prefab, slot);
        go.name = "Model";
        ItemIconModel.Apply(go, owner);                  // model thuần icon: sprite lấy từ Item.icon
        go.transform.localPosition += (Vector3)offset;   // Item.heldModelOffset: dịch model khi root prefab không ở giữa

        // Vẽ sau (dưới) bàn tay nếu HandR/HandL có SpriteRenderer
        SpriteRenderer handSr = slot.parent != null ? slot.parent.GetComponent<SpriteRenderer>() : null;
        SpriteRenderer sr = go.GetComponent<SpriteRenderer>();
        if (handSr != null && sr != null) sr.sortingOrder = handSr.sortingOrder - 1;

        return go.transform;
    }

    private void EnsureHandOverride()
    {
        if (_handOverride != null || handAnimator == null) return;

        RuntimeAnimatorController baseCtrl = handBaseController != null
            ? handBaseController : handAnimator.runtimeAnimatorController;
        if (baseCtrl == null)
        {
            Debug.LogWarning("[CharacterAnimDriver] handAnimator chưa có Animator Controller (layer Item) — tay sẽ không animate.", this);
            return;
        }

        _handOverride = new AnimatorOverrideController(baseCtrl) { name = baseCtrl.name + "_ItemOverride" };
        handAnimator.runtimeAnimatorController = _handOverride;
        _hand.Bind(handAnimator);
    }

    /// <summary>Ghi đè 4 clip base bằng clip của item. Item thiếu clip nào thì giữ clip base của state đó.</summary>
    private void ApplyHandClips(Item data)
    {
        if (_handOverride == null) return;

        AnimationClip hold = data != null ? data.holdAnimation : null;
        if (hold == null && emptyHand != null) hold = emptyHand.holdAnimation;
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
        _hand.ResetTrigger(handAttackTrigger);
        _hand.ResetTrigger(handReloadTrigger);
        _hand.ResetTrigger(handEquipTrigger);
    }

    /// <summary>Item không có clip cho hành động này thì không phát gì.</summary>
    private void PlayHandTrigger(AnimationClip clip, string trigger)
    {
        if (clip == null || handAnimator == null || _handOverride == null) return;
        ResetHandTriggers();
        _hand.Trigger(trigger);
    }
}
