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

    [Header("Animation Transforms (giống Player) — trống = tự tìm theo tên")]
    [Tooltip("Transform bị lật scale.x theo hướng nhìn (body, chân, skin). Hand KHÔNG nằm dưới đây. Tên tìm: Model")]
    [SerializeField] private Transform model;
    [Tooltip("Mũ giáp (SpriteRenderer). Tên tìm: Hat")]
    [SerializeField] private Transform hat;
    [Tooltip("Đầu (NPC tắt sprite này vì Body đã có đầu). Tên tìm: Head")]
    [SerializeField] private Transform head;
    [Tooltip("Tóc. Tên tìm: Hair")]
    [SerializeField] private Transform hair;
    [Tooltip("Skin thân người. Tên tìm: Body")]
    [SerializeField] private Transform body;
    [Tooltip("Giáp thân (overlay). Tên tìm: Armor")]
    [SerializeField] private Transform armor;
    [Tooltip("Chân trái (skin / giày). Tên tìm: LegL")]
    [SerializeField] private Transform legL;
    [Tooltip("Chân phải (skin / giày). Tên tìm: LegR")]
    [SerializeField] private Transform legR;
    [Tooltip("Skin tay trái. Tên tìm: HandL")]
    [SerializeField] private Transform handL;
    [Tooltip("Skin tay phải. Tên tìm: HandR")]
    [SerializeField] private Transform handR;

    [Header("Hands (Render/Hand/HandRoot/...)")]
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

    [Header("Hand rig — Hand (flip) → Hand Rotation (xoay) → Hand Recoil (vị trí), y hệt Player")]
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
    [Tooltip("Mặc định TẮT = công thức y hệt Player. Chỉ bật nếu Hand nằm dưới object bị lật scale.x (Model) mà tay bị ngược")]
    [SerializeField] private bool compensateMirroredParent = false;

    [Header("Hand Animator — layer 'Item' (Override Controller)")]
    [SerializeField] private string handHoldingParam = "IsHoldingItem";
    [SerializeField] private string handAttackTrigger = "ItemAttack";
    [SerializeField] private string handReloadTrigger = "ItemReload";
    [SerializeField] private string handEquipTrigger = "ItemEquip";

    [Header("Animator parameters — Body")]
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

    private bool _partsResolved;

    private void ResolvePart(ref Transform t, string n, Transform root = null)
    {
        if (t == null) t = FindDeep(root != null ? root : transform, n);
    }

    /// <summary>Tự tìm các phần render còn trống theo tên (chạy 1 lần, an toàn gọi từ script khác trước Awake).</summary>
    private void ResolveParts()
    {
        if (_partsResolved) return;
        _partsResolved = true;
        ResolvePart(ref model, "Model");
        Transform under = model != null ? model : transform;
        ResolvePart(ref hat, "Hat", under);
        ResolvePart(ref head, "Head", under);
        ResolvePart(ref hair, "Hair", under);
        ResolvePart(ref body, "Body", under);
        ResolvePart(ref armor, "Armor", under);
        ResolvePart(ref legL, "LegL", under);
        ResolvePart(ref legR, "LegR", under);
        ResolvePart(ref handL, "HandL");
        ResolvePart(ref handR, "HandR");
    }

    /// <summary>Transform Hand (flip scale.y) — để script ngoài kiểm tra cấu trúc.</summary>
    public Transform HandTransform => hand;
    public Transform Model { get { ResolveParts(); return model; } }
    public Transform Hat { get { ResolveParts(); return hat; } }
    public Transform Head { get { ResolveParts(); return head; } }
    public Transform Hair { get { ResolveParts(); return hair; } }
    public Transform Body { get { ResolveParts(); return body; } }
    public Transform Armor { get { ResolveParts(); return armor; } }
    public Transform LegL { get { ResolveParts(); return legL; } }
    public Transform LegR { get { ResolveParts(); return legR; } }
    public Transform HandL { get { ResolveParts(); return handL; } }
    public Transform HandR { get { ResolveParts(); return handR; } }

    private void Awake()
    {
        ResolveParts();
        _body.Bind(animator);

        if (hand == null) hand = FindDeep(transform, "Hand");
        if (handRecoil == null && hand != null) handRecoil = FindDeep(hand, "Recoil");
        if (handRotation == null) handRotation = hand;

        // Slot cầm vũ khí / animator tay: tự tìm theo tên nếu chưa gán (model tối giản hay quên gán)
        Transform handRoot = hand != null ? hand : transform;
        if (itemR == null) itemR = FindDeep(handRoot, "ItemR");
        if (itemL == null) itemL = FindDeep(handRoot, "ItemL");
        if (handAnimator == null && hand != null) handAnimator = hand.GetComponent<Animator>();

        ValidateHandRig();
    }

    /// <summary>Cảnh báo cấu trúc tay lệch so với Player (nguyên nhân thường gặp khiến tay chạy khác Player dù công thức giống hệt).</summary>
    private void ValidateHandRig()
    {
        if (hand == null || handRotation == null || handRecoil == null)
        {
            Debug.LogWarning("[CharacterAnimDriver] Thiếu Hand / Hand Rotation / Hand Recoil — tay không được điều khiển. Gán trong Inspector giống Player.", this);
            return;
        }
        if (model != null && hand.IsChildOf(model))
            Debug.LogWarning("[CharacterAnimDriver] Hand đang nằm DƯỚI Model (bị lật scale.x). Player đặt Hand ngang hàng với Model — kéo Hand ra ngoài Model, hoặc bật 'Compensate Mirrored Parent'.", this);
        if (!handRecoil.IsChildOf(handRotation) && handRecoil != handRotation)
            Debug.LogWarning("[CharacterAnimDriver] Hand Recoil không phải con của Hand Rotation — recoil / handOffset sẽ không xoay theo hướng nhắm như Player.", this);
        if (handRotation != hand && !handRotation.IsChildOf(hand) && !hand.IsChildOf(handRotation))
            Debug.LogWarning("[CharacterAnimDriver] Hand và Hand Rotation là hai nhánh khác nhau — flip (scale.y) và xoay sẽ không đi cùng nhau. Player dùng cùng một object Render/Hand.", this);
        if (hand.name != "Hand")
            Debug.LogWarning("[CharacterAnimDriver] Ô Hand đang là '" + hand.name + "' — kiểm tra có tự tìm nhầm object (ví dụ 'Hand' nằm trong model vũ khí). Hãy gán tay trong Inspector.", hand);
    }

    private static Transform FindDeep(Transform root, string name)
    {
        foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            if (t != root && t.name == name) return t;
        return null;
    }

    // ── Hand rig (flip / xoay / recoil / handOffset) — cùng công thức với Player.AnimateVisual ──
    private float _recoilOffset, _currentSwing, _targetSwing, _angle;
    private bool _angleInit;

    /// <summary>Vị trí trục xoay của tay (gốc để tính hướng nhắm tới mục tiêu).</summary>
    public Vector3 HandPosition => handRotation != null ? handRotation.position : transform.position;

    public bool HasHandRig => hand != null && handRotation != null && handRecoil != null;

    /// <summary>Item đang cầm (hoặc Empty Hand nếu tay không) — tay không vẫn có swing / offset / recoil riêng để phản công.</summary>
    public Item EmptyHand => emptyHand;

    /// <summary>Giống Player.TriggerRecoil: giật tay theo cường độ (Item.recoil).</summary>
    public void TriggerRecoil(float intensity) { _recoilOffset = recoilForce * intensity; }

    /// <summary>Giống Player.TriggerSwing: vung tay (Item.swing) + phát clip attack của item.</summary>
    public void TriggerSwing(float angle) { _targetSwing = angle; PlayHandAttack(); }

    /// <summary>Bắn / đánh: recoil + swing của item (như PlayerInventory.Rpc_Attack). `item` null → HeldItemData (vũ khí hoặc Empty Hand).</summary>
    public void KickHand(Item item = null)
    {
        if (item == null) item = HeldItemData;
        if (item == null) return;
        TriggerRecoil(item.recoil);
        TriggerSwing(item.swing);
    }

    /// <summary>
    /// Mỗi frame: lật Hand theo hướng nhìn, xoay theo `aimAngle` (độ) + swing, đặt Recoil = recoil + handOffset.
    /// Swing offset / handOffset lấy từ item đang cầm (HeldItemData): vũ khí khi cầm, Empty Hand khi tay không.
    /// snap = true: xoay ngay tới góc đích không nội suy (dùng ngay trước khi bắn để Muzzle đúng hướng).
    /// </summary>
    public void AimHand(float aimAngle, bool facingRight, float dt, bool snap = false, bool handsBusy = false)
    {
        Item held = HeldItemData;
        if (!HasHandRig) return;
        if (!hand.gameObject.activeSelf) hand.gameObject.SetActive(true);

        _recoilOffset = Mathf.Lerp(_recoilOffset, 0f, 1f - Mathf.Exp(-recoilRecoverySpeed * dt));
        _currentSwing = Mathf.MoveTowards(_currentSwing, _targetSwing, swingSpeed * dt);
        if (_currentSwing == _targetSwing) _targetSwing = 0f;

        // Y HỆT Player.AnimateVisual: Hand lật bằng scale.y theo hướng nhìn, góc = aim + (swing + swingOffset) * -1 * inverse.
        // Hand nên là con của Render (anh em với Model), KHÔNG nằm dưới Model bị lật scale.x — giống prefab Player.
        float inverse = facingRight ? 1f : -1f;

        Vector3 ls = hand.localScale;
        ls.y = Mathf.Abs(ls.y) * inverse;
        hand.localScale = ls;

        // Mang người / lái xe (handsBusy): tay thả xuôi theo hướng nhìn, không xoay theo mục tiêu, không offset item — giống Player.HandsBusy
        float angle = handsBusy ? (inverse > 0f ? 0f : 180f)
                                : aimAngle + (_currentSwing + (held != null ? held.swingOffset : 0f)) * -1f * inverse;

        // Tuỳ chọn: chỉ bật khi prefab đặt Hand dưới Model bị lật scale.x (bù lật cho tay chỉ đúng hướng nhắm)
        if (compensateMirroredParent && hand.parent != null)
        {
            Vector3 pl = hand.parent.lossyScale;
            if (Mathf.Sign(pl.x * pl.y) < 0f) { ls.y = -ls.y; hand.localScale = ls; }
            if (handRotation.parent != null && handRotation.parent.lossyScale.x < 0f) angle = 180f - angle;
        }

        // Góc tay giữ trong biến riêng (KHÔNG đọc ngược từ transform): Animator của Hand (clip hold / attack, write defaults)
        // ghi đè rotation trước LateUpdate, nếu Lerp từ giá trị đọc lại thì tay bị kéo về góc clip, swing mất tác dụng và tay trôi ngược.
        // LerpAngle cũng đi đường ngắn nhất, không bị kẹt khi đích lệch 180°.
        if (!_angleInit || snap) { _angle = angle; _angleInit = true; }
        else _angle = Mathf.LerpAngle(_angle, angle, 1f - Mathf.Exp(-rotationSpeed * 1.1f * dt));
        handRotation.rotation = Quaternion.Euler(0f, 0f, _angle);

        float offsetX = held != null && !handsBusy ? held.handOffset_X : 0f;
        float offsetY = held != null && !handsBusy ? held.handOffset_Y : 0f;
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
