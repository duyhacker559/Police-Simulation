using TMPro;
using UnityEngine;
using Fusion;
using System.Collections.Generic;

public class ItemObject : NetworkBehaviour, IPromptSource
{
    public ItemInstance Data;

    [Networked] public NetworkString<_512> InitJson { get; set; }
    [Networked] public int ItemID { get; set; }
    [Networked] public Vector3 SpawnPosition { get; set; }

    [SerializeField] private Transform inputText;
    [Tooltip("Bán kính 'ở gần' để hiện vòng sáng / tên / gợi ý nhặt. Nên nhỏ hơn PlayerInventory.pickUpRange (host kiểm tra lại khoảng cách khi nhặt)")]
    [SerializeField] private float promptRange = 1.5f;

    private Transform target;
    private float Timer = 0f;
    [SerializeField] private LayerMask obstacleMask;

    private Transform body;
    private Transform head;

    public List<AttackData> meleeAttacks = new List<AttackData>();
    public List<AttackData> rangedAttacks = new List<AttackData>();

    private Transform item;

    Transform muzzle;
    Transform particle;

    // ── Chế độ "rig": Item.model là model giống Player (có CharacterAnimDriver) ──
    // Tay (Hand/Recoil) hướng về mục tiêu, đạn bắn ra từ Muzzle của vũ khí nằm trong model.
    // Không có CharacterAnimDriver → giữ nguyên cách cũ (xoay "Main", súng ở Main/Item).
    private CharacterAnimDriver rig;
    private Transform rigFlip;   // "Model" trong rig: lật trái/phải theo hướng nhắm
    [Networked] public float AimAngle { get; set; }   // góc nhắm (độ) host cập nhật, mọi máy dùng để xoay tay
    private bool RigMode => rig != null && rig.HasHandRig;

    /// <summary>
    /// Called by GameManager in the onBeforeSpawned callback to initialise
    /// the [Networked] properties before remote peers see the object.
    /// </summary>
    public void InitNetworkData(string json, int itemID, Vector3 position)
    {
        InitJson = new NetworkString<_512>(json);
        ItemID = itemID;
        SpawnPosition = position;
    }

    bool CheckIfNear(UnityEngine.Vector3 pos, float radius)
    {
        if (UnityEngine.Vector3.Distance(transform.position, pos) <= radius)
        {
            return true;
        }
        return false;
    }

    public override void Spawned()
    {
        string json = InitJson.ToString();
        int itemID = ItemID;

        // Vị trí truyền vào Runner.Spawn chỉ áp dụng trên host,
        // nên mọi máy phải tự đặt lại từ dữ liệu networked
        transform.position = SpawnPosition;
        transform.SetParent(Game.g_items.transform);
        Data = new ItemInstance(JsonUtility.FromJson<ItemInstanceSender>(json));

        Transform model = transform.Find("Model");
        if (model.childCount == 0)
        {
            GameObject newModel = Instantiate(Data.itemRef.model, model);
            ItemIconModel.Apply(newModel, Data.itemRef);   // model thuần icon: sprite lấy từ Item.icon

            // Item.worldModelOffset: dịch model khi render trên ItemObject (cần cho item Building có pivot lệch)
            newModel.transform.localPosition = (Vector3)Data.itemRef.worldModelOffset;

            model = newModel.transform;

            rig = newModel.GetComponentInChildren<CharacterAnimDriver>(true);

            // Equip Held Item NGAY khi có rig — không phụ thuộc RigMode (HasHandRig).
            // Trước đây thiếu 'Recoil'/'Hand' trong model → RigMode=false → bỏ qua SetHeldItem và không báo gì.
            ItemAttack atk = Data.itemRef.attack;
            if (rig != null)
            {
                rig.SetHeldItem(atk != null ? atk.heldItem : null);
                {
                    // Chẩn đoán: cho biết CHÍNH XÁC item nào / prefab nào vừa được clone vào ItemR
                    Item built = rig.HeldItemData;
                    GameObject prefabR = built != null ? built.HeldModelR : null;
                    int rendererCount = rig.HeldModelR != null ? rig.HeldModelR.GetComponentsInChildren<Renderer>(true).Length : 0;
                    Debug.Log($"[ItemObject] '{Data.itemRef.itemName}': attack={(atk != null ? atk.name : "NULL")} " +
                              $"heldItem={(atk != null && atk.heldItem != null ? atk.heldItem.itemName : "NULL → dùng Empty Hand")} " +
                              $"built={(built != null ? built.itemName : "null")} prefabR={(prefabR != null ? prefabR.name : "null")} " +
                              $"renderers={rendererCount}", gameObject);
                }
                if (!rig.HasHandRig)
                    Debug.LogWarning($"[ItemObject] '{Data.itemRef.itemName}': rig thiếu Hand/Recoil nên không xoay tay/nhắm được " +
                                     "(cần con tên 'Hand' và 'Recoil' dưới Hand, hoặc gán trong CharacterAnimDriver).", gameObject);
                if (atk != null && atk.heldItem != null && rig.HeldModelR == null && rig.HeldModelL == null)
                    Debug.LogWarning($"[ItemObject] '{Data.itemRef.itemName}': Held Item '{atk.heldItem.itemName}' không hiện được — " +
                                     "model của rig thiếu slot 'ItemR'/'ItemL' (gán trong CharacterAnimDriver), " +
                                     "hoặc Held Item chưa có model / model_R / model_L.", gameObject);
            }
            else if (atk != null && atk.heldItem != null)
                Debug.LogWarning($"[ItemObject] '{Data.itemRef.itemName}': có Held Item nhưng Item.model không có CharacterAnimDriver.", gameObject);

            if (RigMode)
            {
                // Transform lật trái/phải = ô "Model" của CharacterAnimDriver (chỉ body, KHÔNG chứa Hand) — giống Player.
                // Chưa gán thì tự tìm con tên "Model" (có thể trúng object bao cả body lẫn tay → lật cả tay).
                rigFlip = rig.Model != null ? rig.Model : FindDeep(model, "Model");
                if (rigFlip != null && rig.Model == null)
                    Debug.LogWarning($"[ItemObject] '{Data.itemRef.itemName}': CharacterAnimDriver chưa gán ô Model — đang lật '{rigFlip.name}'. Gán Model (chỉ body, không chứa Hand) trong Inspector của prefab.", gameObject);
                if (rigFlip != null && rig.HasHandRig && rigFlip != null && rig.HandPosition != Vector3.zero && IsAncestorOfHand(rigFlip))
                    Debug.LogWarning($"[ItemObject] '{Data.itemRef.itemName}': '{rigFlip.name}' (đang lật scale.x) chứa luôn Hand → tay bị lật theo. Kéo Hand ra ngoài Model trong prefab.", gameObject);
                Attack();   // cache Muzzle / Particle của vũ khí trong model
            }

            // Model kiểu NPC cũ (Main/Item) hoặc rig không có slot ItemR/ItemL:
            // tự clone Held Item vào Main/Item (giống Npc.BuildWeaponModel) rồi cache Muzzle/Particle.
            bool heldDrawn = rig != null && (rig.HeldModelR != null || rig.HeldModelL != null);
            if (!heldDrawn)
            {
                head = FindDeep(model, "Main");
                Transform slot = head != null ? FindDeep(head, "Item") : null;
                if (slot != null)
                {
                    GameObject heldPrefab = atk != null && atk.heldItem != null ? atk.heldItem.HeldModelR : null;
                    if (heldPrefab != null)
                    {
                        foreach (Transform c in slot) Destroy(c.gameObject);
                        GameObject heldGo = Instantiate(heldPrefab, slot);
                        ItemIconModel.Apply(heldGo, atk.heldItem);
                        item = heldGo.transform;
                        item.localPosition = Vector3.zero;
                    }
                    else if (slot.childCount > 0) item = slot.GetChild(0);   // súng đặt sẵn trong model

                    if (!RigMode) Attack();
                }
                else if (atk != null && atk.heldItem != null)
                    Debug.LogWarning($"[ItemObject] '{Data.itemRef.itemName}': không có slot để cầm Held Item " +
                                     "(cần ItemR/ItemL trong CharacterAnimDriver hoặc Main/Item kiểu NPC).", gameObject);
            }
        }
        transform.Find("Canvas").Find("Name").GetComponent<TextMeshProUGUI>().SetText($"x{Data.amount} {Data.itemRef.itemName}");

        transform.gameObject.name = $"{itemID}";

        PromptSystem.Register(this);

        // Log tạm để so sánh host và client, xóa sau khi đã chạy đúng
        Debug.Log($"[ItemObject] server={Runner.IsServer} id={itemID} item={Data.itemRef.itemName} pos={transform.position}");

        // Chỉ kiểm tra vài item (cùng ID trên host và client) để Console không bị ngập
        if (itemID % 16 == 0) StartCoroutine(LogVisibility(itemID));
    }

    public override void Despawned(NetworkRunner runner, bool hasState) { PromptSystem.Unregister(this); }
    private void OnDestroy() { PromptSystem.Unregister(this); }

    // ── IPromptSource (PromptSystem) ────────────────────────────────────────
    private PromptGlow _glow;
    private Transform _nameCanvas;

    public Transform PromptPoint => transform;
    public float PromptRange => promptRange;

    public bool TryGetPrompt(Player player, out PromptInfo info)
    {
        info = default;
        if (Data == null || Data.itemRef == null) return false;
        info = new PromptInfo { key = Data.itemRef.inputKey, text = "Pick up " + Data.itemRef.itemName, holdTime = 0f };
        return true;
    }

    public void OnPromptTriggered(Player player)
    {
        PlayerInventory inv = player != null ? player.GetComponent<PlayerInventory>() : null;
        if (inv != null) inv.PickUpItem(this);
    }

    public string PromptGroup => "item";

    // Vòng sáng chỉ bật cho item gần nhất trong các item đang ở gần
    public void OnPromptHighlight(bool on)
    {
        if (_glow == null) _glow = PromptGlow.Ensure(gameObject);
        _glow.SetVisible(on);
    }

    // Ở gần (mọi item trong tầm): hiện TÊN item. Ô "Image/Input" (hint phím cũ trên đầu item) luôn ẩn: phím nay nằm ở PromptHUD.
    public void OnPromptNear(bool near)
    {
        if (_nameCanvas == null) _nameCanvas = transform.Find("Canvas");
        if (_nameCanvas == null) return;

        _nameCanvas.gameObject.SetActive(near);
        Transform hint = _nameCanvas.Find("Image");
        if (hint != null && hint.gameObject.activeSelf) hint.gameObject.SetActive(false);
    }

    // TẠM THỜI: ghi lại trạng thái hiển thị sau 1 giây, xóa khi đã sửa xong
    private System.Collections.IEnumerator LogVisibility(int itemID)
    {
        yield return new WaitForSeconds(1f);

        string path = transform.name;
        for (Transform t = transform.parent; t != null; t = t.parent) path = t.name + "/" + path;

        var log = new System.Text.StringBuilder();
        log.AppendLine($"[ItemDebug] server={Runner.IsServer} id={itemID} path={path} active={gameObject.activeInHierarchy}");
        log.AppendLine($"pos={transform.position} netPos={SpawnPosition} scale={transform.lossyScale}");

        log.Append("components:");
        foreach (Component c in GetComponents<Component>()) log.Append(" " + c.GetType().Name);
        log.AppendLine();

        Camera cam = Camera.main;
        log.AppendLine($"camera={(cam != null ? cam.name + " pos=" + cam.transform.position : "null")}");

        Renderer[] renderers = GetComponentsInChildren<Renderer>(true);
        log.AppendLine($"renderers={renderers.Length}");

        foreach (Renderer r in renderers)
        {
            bool cameraSeesLayer = cam != null && (cam.cullingMask & (1 << r.gameObject.layer)) != 0;
            log.Append($"- {r.name}: enabled={r.enabled} active={r.gameObject.activeInHierarchy} ");
            log.Append($"sortingLayer={r.sortingLayerName} order={r.sortingOrder} ");
            log.Append($"layer={LayerMask.LayerToName(r.gameObject.layer)} cameraSeesLayer={cameraSeesLayer} ");
            log.Append($"material={(r.sharedMaterial != null ? r.sharedMaterial.name : "null")} pos={r.transform.position}");

            if (r is SpriteRenderer sprite)
                log.Append($" sprite={(sprite.sprite != null ? sprite.sprite.name : "null")} alpha={sprite.color.a} mask={sprite.maskInteraction}");

            log.AppendLine();
        }

        Debug.Log(log.ToString());
    }

    // Tìm mục tiêu gần nhất thuộc nhóm `targets` (nhiều loại cùng lúc), không bị tường chắn
    private Transform FindPlayer(TargetMask targets)
    {
        HealthSystem h = HealthSystem.FindNearest(transform.position, targets, Mathf.Infinity, obstacleMask, transform);
        return h != null ? h.transform : null;
    }


    private void Start()
    {
        if (Data.itemRef.attack != null)
        {
            if (Data.itemRef.attack.meleeAttacks.Count > 0)
            {
                for (int i = 0; i < Data.itemRef.attack.meleeAttacks.Count; i++)
                {
                    meleeAttacks.Add(new AttackData(Data.itemRef.attack.meleeAttacks[i].delay, Data.itemRef.attack.meleeAttacks[i].clipSize));
                }
            }

            if (Data.itemRef.attack.rangedAttacks.Count > 0)
            {
                for (int i = 0; i < Data.itemRef.attack.rangedAttacks.Count; i++)
                {
                    rangedAttacks.Add(new AttackData(Data.itemRef.attack.rangedAttacks[i].delay, Data.itemRef.attack.rangedAttacks[i].clipSize));
                }
            }
        }
    }

    // Cache Muzzle / Particle của model vũ khí
    private void Attack()
    {
        if (RigMode)
        {
            // Ưu tiên vũ khí đang cầm (Item.model_R / model_L), không có thì tìm trong cả model
            Transform root = rig.HeldModelR != null ? rig.HeldModelR : rig.HeldModelL;
            muzzle = null; particle = null;
            if (root != null) { muzzle = FindDeep(root, "Muzzle"); particle = FindDeep(root, "Particle"); }
            if (muzzle == null) muzzle = FindDeep(rig.transform, "Muzzle");
            if (particle == null) particle = FindDeep(rig.transform, "Particle");
            return;
        }

        if (item == null) return;
        muzzle = item.Find("Muzzle");
        particle = item.Find("Particle");
    }

    private bool IsAncestorOfHand(Transform flip)
    {
        Transform hand = rig != null ? rig.HandTransform : null;
        return hand != null && hand.IsChildOf(flip);
    }

    private static Transform FindDeep(Transform root, string name)
    {
        if (root == null) return null;
        foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            if (t != root && t.name == name) return t;
        return null;
    }

    // Gốc để tính hướng nhắm: trục xoay của tay (rig) / trục "Main" (cũ) / chính object
    private Vector3 AimOrigin()
    {
        if (RigMode) return rig.HandPosition;
        return head != null ? head.position : transform.position;
    }

    private void SetAim(float angle, bool snap = false)
    {
        if (!RigMode) return;
        bool right = Mathf.Cos(angle * Mathf.Deg2Rad) >= 0f;
        if (rigFlip != null)
        {
            Vector3 ls = rigFlip.localScale;
            ls.x = right ? Mathf.Abs(ls.x) : -Mathf.Abs(ls.x);
            rigFlip.localScale = ls;
        }
        rig.AimHand(angle, right, Time.deltaTime, snap);
    }

    // Mọi máy: tay luôn hướng theo AimAngle (host cập nhật khi có mục tiêu)
    private void LateUpdate()
    {
        if (Runner == null || !RigMode) return;
        SetAim(AimAngle);
    }

    private void Update()
    {
        if (Runner == null) return;
        // Tính theo thời gian game (cùng đơn vị với DayDuration), không phụ thuộc FPS
        Timer += Time.deltaTime * DayNightCycle2D.timeScale;

        for (int i = 0; i < meleeAttacks.Count; i++)
        {
            meleeAttacks[i].timer += Time.deltaTime;
        }

        for (int i = 0; i < rangedAttacks.Count; i++)
        {
            rangedAttacks[i].timer += Time.deltaTime;
        }

        if (Object.HasStateAuthority)
        {

            if (meleeAttacks.Count > 0)
            {
                for (int i = 0; i < meleeAttacks.Count; i++)
                {
                    if (Data.itemRef._itemType.Equals(ItemType.Weapon) && Data.ammo <= 1)
                    {
                        Data.ammo = 1;
                        break;
                    }

                    EnemyMeleeAttack enemyMeleeAttack = Data.itemRef.attack.meleeAttacks[i];
                    if (meleeAttacks[i].timer >= 0)
                    {
                        Transform detected = FindPlayer(enemyMeleeAttack.GetTargets());
                        if (detected != null && (CheckIfNear(detected.position, enemyMeleeAttack.Range)))
                        {
                            target = detected;
                            TrackTarget(target);
                        }
                        else
                        {
                            meleeAttacks[i].timer = -enemyMeleeAttack.Detect_Rate;
                            continue;
                        }

                        if (CheckIfNear(target.position, enemyMeleeAttack.Range) && meleeAttacks[i].ammo > 0)
                        {
                            meleeAttacks[i].timer = -enemyMeleeAttack.Attack_Rate;
                            Vector3 pos = transform.position;
                            Vector3 direction = target.position - pos;
                            float lookDir = Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg;
                            GameManager.SummonAttackArea(
                                transform.position,
                                UnityEngine.Quaternion.Euler(0, 0, lookDir),
                                new AreaInstance(enemyMeleeAttack.Damage, enemyMeleeAttack.Attack_KB, enemyMeleeAttack.Attack_KBDuration, enemyMeleeAttack.Attack_Effect, enemyMeleeAttack.Attack_Hitbox, enemyMeleeAttack.GetTargets(), enemyMeleeAttack.areaAttackDat, transform)
                                );

                            if (RigMode) Rpc_MeleeVisual(lookDir);
                            else
                            {
                                if (head != null)
                                {
                                    head.localRotation = UnityEngine.Quaternion.Euler(0, 0, lookDir);
                                }

                                Attack();
                            }

                            meleeAttacks[i].ammo--;

                            if (Data.itemRef._itemType.Equals(ItemType.Weapon) && Data.ammo > 1)
                            {
                                Data.ammo--;
                            }
                        }

                        if (meleeAttacks[i].ammo <= 0)
                        {
                            meleeAttacks[i].timer -= enemyMeleeAttack.Attack_Reload;
                            meleeAttacks[i].ammo = enemyMeleeAttack.clipSize;
                        }
                    }
                }
            }

            if (rangedAttacks.Count > 0)
            {
                for (int i = 0; i < rangedAttacks.Count; i++)
                {
                    if (Data.itemRef._itemType.Equals(ItemType.Weapon) && Data.ammo <= 1)
                    {
                        Data.ammo = 1;
                        break;
                    }

                    EnemyRangedAttack enemyRangedAttack = Data.itemRef.attack.rangedAttacks[i];
                    if (rangedAttacks[i].timer >= 0)
                    {
                        Transform detected = FindPlayer(enemyRangedAttack.GetTargets());
                        if (detected != null && (CheckIfNear(detected.position, enemyRangedAttack.Range)))
                        {
                            target = detected;
                            TrackTarget(target);
                        }
                        else
                        {
                            rangedAttacks[i].timer = -enemyRangedAttack.Detect_Rate;
                            continue;
                        }

                        if (CheckIfNear(target.position, enemyRangedAttack.Range) && rangedAttacks[i].ammo > 0)
                        {
                            rangedAttacks[i].timer = -enemyRangedAttack.Attack_Rate;

                            for (int j = 0; j < enemyRangedAttack.Attack_Amount; j++)
                            {
                                // Hướng bắn tính từ trục xoay của nòng; vị trí đạn do từng máy lấy từ Muzzle sau khi nòng đã xoay
                                Vector3 origin = AimOrigin();
                                Vector3 direction = target.position - origin;
                                float aim = Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg;
                                float look = aim + UnityEngine.Random.Range(-enemyRangedAttack.ranged_spread, enemyRangedAttack.ranged_spread);

                                // RpcTargets.All chạy cả trên host: đạn, hiệu ứng, âm thanh chỉ sinh ra ở đây (một lần mỗi máy)
                                Rpc_RangedAttack(i, aim, look);

                            }

                            rangedAttacks[i].ammo--;

                            if (Data.itemRef._itemType.Equals(ItemType.Weapon) && Data.ammo > 1)
                            {
                                Data.ammo--;
                            }
                        }

                        if (rangedAttacks[i].ammo <= 0)
                        {
                            rangedAttacks[i].timer -= enemyRangedAttack.Attack_Reload;
                            rangedAttacks[i].ammo = enemyRangedAttack.clipSize;
                        }
                    }
                }
            }

            // Hàng cấm của Minor Case (caseInfo != "", không phải clue): không tự hết hạn — MinorCaseSystem tự despawn khi hết giờ
            bool isContraband = string.IsNullOrEmpty(Data.clueId) && !string.IsNullOrEmpty(Data.caseInfo);
            if (!isContraband && Timer > DayNightCycle2D.DayDuration * Data.itemRef.lifeTime && Data.itemRef.haveLifeTime)
            {
                Runner.Despawn(Object);
            }
        }
    }

    // Host: cập nhật góc nhắm để mọi máy xoay tay theo mục tiêu
    private void TrackTarget(Transform t)
    {
        if (!RigMode || t == null) return;
        Vector3 d = t.position - AimOrigin();
        AimAngle = Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg;
    }

    // Đánh gần ở chế độ rig: chỉ hiệu ứng tay (vùng sát thương do SummonAttackArea lo)
    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    private void Rpc_MeleeVisual(float lookDir)
    {
        if (!RigMode) return;
        SetAim(lookDir, true);
        rig.KickHand();
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    private void Rpc_RangedAttack(int i, float aim, float look)
    {
        EnemyRangedAttack enemyRangedAttack = Data.itemRef.attack.rangedAttacks[i];

        // 1) Xoay nòng / tay về phía mục tiêu trước (rig: xoay ngay, không nội suy, để Muzzle đúng hướng)
        if (RigMode)
        {
            SetAim(aim, true);
            rig.KickHand();
        }
        else if (head != null)
        {
            head.localRotation = UnityEngine.Quaternion.Euler(0, 0, aim);
        }

        // 2) Rồi mới lấy vị trí Muzzle (muzzle/particle được cache ở Spawned, không chờ phát bắn đầu tiên)
        Attack();
        Vector3 pos = transform.position;
        if (RigMode) pos = rig.HandPosition;
        else if (head != null) pos = head.position;
        if (muzzle != null) pos = muzzle.position;

        GameManager.SummonProjectile(transform.gameObject,
            pos,
            UnityEngine.Quaternion.Euler(0, 0, look),
            new ProjectileData(
                enemyRangedAttack.ranged_bulletSpeed,
                enemyRangedAttack.Damage,
                enemyRangedAttack.Attack_KB,
                enemyRangedAttack.Attack_KBDuration,
                enemyRangedAttack.ranged_bulletLifetime,
                enemyRangedAttack.Attack_Effect,
                enemyRangedAttack.ranged_projectileDat,
                enemyRangedAttack.GetTargets()
            ),
            enemyRangedAttack.ranged_projectile
        );

        if (particle)
        {
            ParticleSystem particleEmitter = particle.GetComponent<ParticleSystem>();
            particleEmitter.Emit(enemyRangedAttack.emit);
        }

        if (muzzle)
        {
            AudioSource audioSource = muzzle.GetComponent<AudioSource>();
            if (audioSource != null) audioSource.Play();
        }
    }
}