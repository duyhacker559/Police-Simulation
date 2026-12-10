using System.Collections.Generic;
using UnityEngine;
using Fusion;
using UnityEngine.UI;
using System.Linq;
using TMPro;

public class PlayerInventory : NetworkBehaviour
{

    [SerializeField] public List<ItemInstance> Items;

    [SerializeField] public float pickUpRange = 2f;

    [SerializeField] public ItemInstance holdingItem;

    [SerializeField] public List<ItemInstance> Armor;
    [SerializeField] public List<string> currentWearing;


    private int shopOwner = 0;
    private int blackSmithOwner = 0;

    private float scanTime = 0.2f;
    private float scanTimer = -2f;

    private string currentWeaponModel = "";
    private Transform weaponMuzzle;
    private Transform particleEmitter;

    private HealthSystem healthSystem;
    private Player player;

    private GameObject usingShop;

    // Attack

    private int _itemIndex = 0;

    private float timer = 0f;
    private float atkCooldown = 0f;

    private float reloadCheckTimer = 0f;

    private void Awake()
    {
        player = GetComponent<Player>();
        healthSystem = GetComponent<HealthSystem>();

        for (int i = 0; i < 3; i++)
        {
            Armor.Add(null);
            currentWearing.Add("");
        }

        for (int i = 0; i < Items.Count; i++)
        {
            Items[i].itemID = i;
            _itemIndex = i + 1;
        }
    }

    void Start()
    {
    }

    // ===================== Inventory helpers =====================

    private void RefreshInventoryUI()
    {
        if (Object.HasInputAuthority && PlayerUI.UI != null)
        {
            PlayerUI.UI.transform.GetComponent<PlayerUI>().UpdateInventory();
        }
    }

    private void RemoveItemLocal(ItemInstance item)
    {
        int index = Items.IndexOf(item);
        if (index < 0) return;

        // Gỡ khỏi ô trang bị (UI) để không còn tham chiếu tới item đã bị xoá/drop
        if (Object.HasInputAuthority && item.holder != null)
        {
            ItemHolder slot = item.holder.GetComponent<ItemHolder>();
            if (slot != null) slot.Unequip(true);
        }

        if (item.storage != null) item.storage.gameObject.SetActive(false);
        if (holdingItem == item) holdingItem = null;

        for (int i = 0; i < Armor.Count; i++)
        {
            if (Armor[i] == item) Armor[i] = null;
        }

        Items.RemoveAt(index);
        healthSystem.calculateArmor(Armor, holdingItem);
    }

    // Chỉ gọi trên StateAuthority: đồng bộ item cho client, xóa nếu đã hết
    private void SyncItem(ItemInstance item)
    {
        Rpc_UpdateItem(item.itemID, (new ItemInstanceSender(item)).ToJson());
        if (item.amount <= 0 && item.RemoveWhenEmpty)
        {
            RemoveItemLocal(item);
        }
        RefreshInventoryUI();
    }

    /// <summary>Tổng số `item` đang có (stack: cộng amount; không stack: mỗi cái 1).</summary>
    public int CountOf(Item item)
    {
        int n = 0;
        if (item == null || Items == null) return 0;
        foreach (ItemInstance it in Items)
            if (it != null && it.itemRef == item) n += it.IsStackable ? it.amount : 1;
        return n;
    }

    /// <summary>Host: lấy đi `amount` món `item` khỏi túi (ví dụ đưa cho NPC). false nếu không đủ — khi đó không lấy gì.</summary>
    public bool TakeItem(Item item, int amount)
    {
        if (!Object.HasStateAuthority || item == null || amount <= 0 || CountOf(item) < amount) return false;

        int need = amount;
        foreach (ItemInstance it in Items.ToArray())
        {
            if (need <= 0) break;
            if (it == null || it.itemRef != item) continue;

            if (it.IsStackable)
            {
                int take = Mathf.Min(need, it.amount);
                it.amount -= take;
                need -= take;
                SyncItem(it);
            }
            else
            {
                need--;
                Rpc_RemoveItem(it.itemID);
            }
        }
        return true;
    }

    // ===================== Holding / Wearing =====================

    [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
    private void Rpc_RequestHolding(int itemIndex)
    {
        ItemInstance item = null;
        if (itemIndex != -1)
        {
            item = GetItemInstanceFromID(itemIndex);
            if (item == null) return;
        }

        holdingItem = item;
        healthSystem.calculateArmor(Armor, holdingItem);
        Rpc_Holding(itemIndex);
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void Rpc_Holding(int itemIndex)
    {
        if (Object.HasStateAuthority) return;
        if (itemIndex == -1)
        {
            holdingItem = null;
        }
        else
        {
            ItemInstance item = GetItemInstanceFromID(itemIndex);
            if (item != null)
            {
                holdingItem = item;
            }
        }
        healthSystem.calculateArmor(Armor, holdingItem);
    }

    public void Holding(ItemInstance item)
    {
        // Item đã bị drop/xoá khỏi inventory thì không được giữ lại trên tay (vũ khí ma)
        if (item != null && !Items.Contains(item)) item = null;

        holdingItem = item;
        healthSystem.calculateArmor(Armor, holdingItem);

        int id = item != null ? item.itemID : -1;

        if (Object.HasStateAuthority) Rpc_Holding(id);
        else Rpc_RequestHolding(id);
    }

    [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
    private void Rpc_RequestWearing(int itemIndex, int slot)
    {
        if (slot < 0 || slot >= Armor.Count) return;

        ItemInstance item = null;
        if (itemIndex != -1)
        {
            item = GetItemInstanceFromID(itemIndex);
            if (item == null) return;
        }

        Armor[slot] = item;
        healthSystem.calculateArmor(Armor, holdingItem);
        Rpc_Wearing(itemIndex, slot);
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void Rpc_Wearing(int itemIndex, int slot)
    {
        if (Object.HasStateAuthority) return;
        if (itemIndex == -1)
        {
            Armor[slot] = null;
        }
        else
        {
            ItemInstance item = GetItemInstanceFromID(itemIndex);
            if (item != null)
            {
                Armor[slot] = item;
            }
        }
        healthSystem.calculateArmor(Armor, holdingItem);
    }

    public void Wearing(ItemInstance item, int slot)
    {
        Armor[slot] = item;
        healthSystem.calculateArmor(Armor, holdingItem);

        if (item != null && !Items.Contains(item)) return;
        int id = item != null ? item.itemID : -1;

        if (Object.HasStateAuthority) Rpc_Wearing(id, slot);
        else Rpc_RequestWearing(id, slot);
    }

    // ===================== Item lookup =====================

    public int FindItem(ItemInstance item)
    {
        int index = 0;
        for (index = 0; index < Items.Count; index++)
        {
            if (Items[index] != null)
            {
                if (item.itemRef.itemName == Items[index].itemRef.itemName)
                {
                    return index;
                }
            }
        }
        return -1;
    }

    public ItemInstance GetItemInstanceFromID(int id)
    {
        int index = GetItemIndexFromID(id);
        return index >= 0 ? Items[index] : null;
    }

    public int GetItemIndexFromID(int id)
    {
        int index = 0;
        for (index = 0; index < Items.Count; index++)
        {
            if (Items[index] != null)
            {
                if (Items[index].itemID == id)
                {
                    return index;
                }
            }
        }
        return -1;
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    private void Rpc_UpdateItem(int id, string json)
    {
        if (Object.HasStateAuthority) return;
        ItemInstance item = GetItemInstanceFromID(id);
        if (item == null) return;

        ItemInstance data = new ItemInstance(JsonUtility.FromJson<ItemInstanceSender>(json));
        item.amount = data.amount;
        if (data.attachments != null && data.attachments.Count > 0) item.attachments = data.attachments;

        if (item.amount <= 0 && item.RemoveWhenEmpty)
        {
            RemoveItemLocal(item);
        }
        RefreshInventoryUI();
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    private void Rpc_RemoveItem(int id)
    {
        ItemInstance item = GetItemInstanceFromID(id);
        if (item == null) return;

        RemoveItemLocal(item);
        RefreshInventoryUI();
    }

    // ===================== Drop =====================

    [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
    private void Rpc_DropItem(int id, int amount, bool placed = false)
    {
        ItemInstance item = GetItemInstanceFromID(id);
        if (item == null) return;
        if (item.IsStackable && amount <= 0) return;
        if (placed && item.itemRef._itemType == ItemType.Building) HostPlayItemSound(item.itemRef);

        if (item.IsStackable)
        {
            int DropAmount = (int)Mathf.Min(amount, item.amount);
            GameManager.Instance.SpawnItem(item.itemRef, DropAmount, transform.position, new Quaternion(0, 0, 0, 0));

            item.amount -= DropAmount;
            SyncItem(item);
        }
        else
        {
            // Không sửa amount của item gốc vì vật phẩm vừa rơi ra có thể đang dùng chung dữ liệu này
            GameManager.SpawnItem(item, transform.position, new Quaternion(0, 0, 0, 0));
            Rpc_RemoveItem(id);
        }
    }

    /// <summary>
    /// Host: rải toàn bộ đồ trong túi xuống đất quanh người chơi (dùng khi người chơi thoát phòng,
    /// để đồ/bằng chứng không biến mất theo). Client gọi sẽ bị bỏ qua.
    /// </summary>
    public void DropEverything()
    {
        if (Object == null || !Object.HasStateAuthority || GameManager.Instance == null) return;

        foreach (ItemInstance it in Items.ToArray())
        {
            if (it == null || it.itemRef == null) continue;

            Vector3 pos = transform.position + (Vector3)(Random.insideUnitCircle * 0.8f);

            if (it.IsStackable)
            {
                if (it.amount > 0)
                    GameManager.Instance.SpawnItem(it.itemRef, it.amount, pos, Quaternion.identity);
            }
            else
            {
                GameManager.SpawnItem(it, pos, Quaternion.identity);
            }
        }
        Items.Clear();
    }

    public void DropItem(ItemInstance item, int amount, bool placed = false)
    {
        if (item == null || !Items.Contains(item)) return;

        if (item.IsStackable)
        {
            Rpc_DropItem(item.itemID, (int)Mathf.Min(amount, item.amount), placed);
        }
        else
        {
            // Không stack: luôn drop nguyên cái (amount của vũ khí là độ bền, có thể = 0 khi hỏng)
            Rpc_DropItem(item.itemID, 1, placed);
        }
    }

    // ===================== Use =====================

    [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
    private void Rpc_RequestUseItem(int id, Vector3 pos, float look)
    {
        ItemInstance item = GetItemInstanceFromID(id);
        if (item == null || !item.itemRef.isConsumable || item.amount <= 0) return;
        if (player.HandsBusy) return;
        if (item.itemRef.isPetrolCan) return;   // không tự tiêu hao: chỉ dùng qua Vehicle (Refuel)

        Rpc_UseItem(id, pos, look);
    }

    /// <summary>Host: báo mọi peer phát useSound của item (Building đặt, Petrol Can đổ xăng).</summary>
    public void HostPlayItemSound(Item it)
    {
        if (it == null || it.useSound == null || Object == null || !Object.HasStateAuthority) return;
        Rpc_PlayItemSound(it.name);
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    private void Rpc_PlayItemSound(string itemName)
    {
        if (Game.items == null) return;
        foreach (Item it in Game.items)
            if (it != null && it.name == itemName) { if (it.useSound != null) StartCoroutine(PlayUseSound(it)); return; }
    }

    // Phát âm thanh dùng item sau delay; chạy trên mọi peer, 3D tại vị trí người chơi.
    private System.Collections.IEnumerator PlayUseSound(Item it)
    {
        if (it.useSoundDelay > 0f) yield return new WaitForSeconds(it.useSoundDelay);

        GameObject go = new GameObject("UseSound_" + it.name);
        go.transform.position = new Vector3(transform.position.x, transform.position.y, 0f);
        AudioSource src = go.AddComponent<AudioSource>();
        src.clip = it.useSound;
        src.volume = it.useSoundVolume;
        src.pitch = 1f + Random.Range(-it.useSoundPitchJitter, it.useSoundPitchJitter);
        src.spatialBlend = 1f;
        src.rolloffMode = AudioRolloffMode.Linear;
        src.minDistance = 1f;
        src.maxDistance = it.useSoundMaxDistance;
        src.dopplerLevel = 0f;
        src.Play();
        Destroy(go, it.useSound.length / Mathf.Max(0.1f, src.pitch) + 0.1f);
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    private void Rpc_UseItem(int id, Vector3 pos, float look)
    {
        ItemInstance item = GetItemInstanceFromID(id);
        if (item == null) return;

        if (item.itemRef.useSound != null)
            StartCoroutine(PlayUseSound(item.itemRef));

        if (item.itemRef.canShoot)
        {
            for (int i = 0; i < item.itemRef.fireAmount; i++)
            {
                GameManager.SummonProjectile(transform.gameObject,
                    pos,
                    Quaternion.Euler(0, 0, look + UnityEngine.Random.Range(-item.itemRef.spread, item.itemRef.spread)),
                    new ProjectileData(
                        item.itemRef.bulletSpeed,
                        item.itemRef.damage,
                        item.itemRef.knockBack,
                        item.itemRef.EffectiveStun,
                        item.itemRef.bulletLifetime,
                        item.itemRef.effects,
                        item.itemRef.projectileDat,
                        player.HostileTo
                    ) { moraleDamage = item.itemRef.moraleDamage },
                    item.itemRef.projectile
                );
            }
        }

        if (!Object.HasStateAuthority) return;

        // Trừ số lượng ngay (chống spam trong lúc chờ), hiệu ứng có thể trễ theo useSoundDelay
        Item itRef = item.itemRef;
        if (itRef.delayEffectWithSound && itRef.useSoundDelay > 0f)
            StartCoroutine(ApplyUseEffectsDelayed(itRef, itRef.useSoundDelay));
        else
            ApplyUseEffects(itRef);

        item.amount -= 1;
        SyncItem(item);
    }

    private System.Collections.IEnumerator ApplyUseEffectsDelayed(Item it, float delay)
    {
        yield return new WaitForSeconds(delay);
        if (player == null || player.health == null) yield break;
        ApplyUseEffects(it);
    }

    private void ApplyUseEffects(Item it)
    {
        foreach (Modify mod in it.consumeEffect)
        {
            switch (mod.modify_ID)
            {
                case "HP":
                    player.health.Heal(mod.modify_IntValue);
                    break;
                case "MP":
                    player.GainMana((float)mod.modify_IntValue);
                    break;
                case "AP":
                    player.health.AddArmor((int)mod.modify_IntValue);
                    break;
                default:
                    break;
            }
        }

        foreach (DamageEffect effect in it.effects.ToList<DamageEffect>())
        {
            player.health.addEffect(effect);
        }

    }

    public void UseItem(ItemInstance item)
    {
        if (item == null || !Items.Contains(item)) return;
        if (player.HandsBusy) return;

        if (item.itemRef.isPetrolCan)
        {
            // Bình xăng không tự dùng: nó chỉ mở prompt đổ xăng ở xe (Vehicle.RefuelPrompt) khi cầm trên tay
            return;
        }

        if (item.itemRef.isConsumable && item.amount > 0)
        {
            Vector2 fireDirection = (Camera.main.ScreenToWorldPoint(Input.mousePosition) - transform.position).normalized;
            float angle = Mathf.Atan2(fireDirection.y, fireDirection.x) * Mathf.Rad2Deg;

            Rpc_RequestUseItem(item.itemID, transform.position, angle);
        }
    }

    // ===================== Pick up / Sell =====================

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    private void Rpc_WIN()
    {
        PlayerUI.UI.transform.GetComponent<PlayerUI>().WIN_Game();
    }

    // ===================== Hành động do PromptSystem gọi =====================

    public bool HasMedkit() { return CheckForMedkit() >= 0; }

    /// <summary>Bình xăng đầu tiên còn trong túi (mọi máy đọc được), null nếu không có.</summary>
    public ItemInstance FindPetrolCan()
    {
        foreach (ItemInstance it in Items)
            if (it != null && it.itemRef != null && it.itemRef.isPetrolCan && it.amount > 0) return it;
        return null;
    }

    /// <summary>Bình xăng ĐANG CẦM trên tay (null nếu tay không cầm bình xăng).</summary>
    public ItemInstance HeldPetrolCan()
    {
        ItemInstance h = holdingItem;
        return h != null && h.itemRef != null && h.itemRef.isPetrolCan && h.amount > 0 ? h : null;
    }

    /// <summary>CHỈ host: trừ 1 bình xăng, trả về Item đã trừ (null nếu không có). heldOnly = chỉ lấy bình đang cầm.</summary>
    public Item ConsumePetrolCan(bool heldOnly = false)
    {
        ItemInstance can = heldOnly ? HeldPetrolCan() : FindPetrolCan();
        if (can == null) return null;
        Item data = can.itemRef;
        can.amount--;
        SyncItem(can);
        HostPlayItemSound(data);
        return data;
    }

    /// <summary>Hồi sinh người chơi đã ngã (giữ đủ phím; cần Medkit).</summary>
    public void TryRevive(Player target)
    {
        if (target == null || target == player || !target.fallen || player.fallen) return;
        if (CheckForMedkit() >= 0) Rpc_RevivePlayer(target.Object.Id);
    }

    /// <summary>Nhặt đầu mối (ClueObject.OnPromptTriggered).</summary>
    public void CollectClue(ClueObject clue)
    {
        if (clue == null || clue.Object == null || !clue.Object.IsValid || player.fallen) return;
        PlayerUI.Instance.audio_grab.Play();
        Rpc_CollectClue(clue.Object.Id);
    }

    // Chỉ số của con trực tiếp của `root` chứa `t` (Game.g_shops / g_blackSmiths dùng chỉ số con làm id); -1 nếu không nằm trong root
    private static int ChildIndexUnder(Transform root, Transform t)
    {
        if (root == null || t == null) return -1;
        for (int i = 0; i < root.childCount; i++)
        {
            Transform c = root.GetChild(i);
            if (c == t || t.IsChildOf(c)) return i;
        }
        return -1;
    }

    /// <summary>Mở shop / giao diện bán (Shop.OnPromptTriggered).</summary>
    public void UseShop(Shop shop)
    {
        if (shop == null || shop.data == null) return;
        int index = ChildIndexUnder(Game.g_shops != null ? Game.g_shops.transform : null, shop.transform);
        if (index < 0) return;

        PlayerUI playerUI = PlayerUI.UI.transform.GetComponent<PlayerUI>();
        shopOwner = index;
        if (shop.data.canSell)
        {
            if (!playerUI.Iventory_UI.activeSelf)
            {
                usingShop = shop.gameObject;
                playerUI.OpenSell();
            }
        }
        else
        {
            if (!playerUI.Shop_UI.gameObject.activeSelf)
            {
                usingShop = shop.gameObject;
                playerUI.OpenShop(index);
            }
        }
    }

    /// <summary>Thợ rèn: đổi tiền lấy uy tín / nâng máu / nâng cấp vũ khí (BlackSmith.OnPromptTriggered).</summary>
    public void UseBlackSmith(BlackSmith blackSmith)
    {
        if (blackSmith == null || blackSmith.data == null) return;
        int index = ChildIndexUnder(Game.g_blackSmiths != null ? Game.g_blackSmiths.transform : null, blackSmith.transform);
        if (index < 0) return;
        blackSmithOwner = index;

        if (player.cash < blackSmith.data.cost) return;

        if (blackSmith.data.canExchangeCashForRep)
        {
            PlayerUI.Instance.audio_boost.Play();
            Rpc_ExchangeCashForRep(blackSmithOwner);
        }
        else if (blackSmith.data.addHP)
        {
            PlayerUI.Instance.audio_boost.Play();
            Rpc_Upgrade(blackSmithOwner);
        }
        else if (holdingItem != null && holdingItem.itemRef && holdingItem.itemRef.canAttack)
        {
            PlayerUI.Instance.audio_upgrade.Play();
            Rpc_Upgrade(blackSmithOwner);
        }
    }

    /// <summary>Nhặt item đang ở gần (PromptSystem gọi qua ItemObject.OnPromptTriggered).</summary>
    public void PickUpItem(ItemObject item)
    {
        if (item == null || player.fallen) return;
        PlayerUI.Instance.audio_grab.Play();
        Rpc_AddItem(item.name);
    }

    [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
    private void Rpc_AddItem(string id)
    {
        if (Object.HasStateAuthority)
        {
            foreach (Transform item in Game.g_items.transform)
            {
                if (item.name == id && (item.position - transform.position).magnitude < pickUpRange)
                {
                    ItemObject itemObject = item.GetComponent<ItemObject>();
                    ItemInstance itemData = itemObject.Data;

                    if (itemData.itemRef.useOnDelete)
                    {
                        int amount = itemData.amount;
                        foreach (Modify mod in itemData.itemRef.consumeEffect)
                        {
                            switch (mod.modify_ID)
                            {
                                case "HP":
                                    player.health.Heal(mod.modify_IntValue * amount);
                                    break;
                                case "MP":
                                    player.GainMana((float)mod.modify_IntValue * amount);
                                    break;
                                case "AP":
                                    player.health.AddArmor((int)mod.modify_IntValue * amount);
                                    break;
                                case "Cash":
                                    player.cash += (int)mod.modify_IntValue * amount;
                                    break;
                                default:
                                    break;
                            }
                        }

                        foreach (DamageEffect effect in itemData.itemRef.effects.ToList<DamageEffect>())
                        {
                            player.health.addEffect(effect);
                        }

                        Runner.Despawn(item.gameObject.GetComponent<NetworkObject>());
                        healthSystem.UpdateStats();
                        player.UpdateCash(player.cash);
                    }
                    else
                    {
                        if (itemData.itemRef.itemID == "TheCure")
                        {
                            Rpc_WIN();
                            DayNightCycle2D.timeScale = 0f;
                            foreach (Transform enemy in Game.g_enemies.transform)
                            {
                                try
                                {
                                    enemy.GetComponent<HealthSystem>().TakeDamage(999999999);
                                }
                                catch (System.Exception e)
                                {
                                    Debug.LogException(e);
                                }
                            }
                        }

                        // Vật chứng vụ án: lần nhặt ĐẦU TIÊN cộng điểm đầu mối cho NPC (như ClueObject); các lần sau (nhặt lại, mua bán) không cộng
                        string toast = null;
                        if (itemData.IsCaseEvidence && !itemData.clueClaimed)
                        {
                            itemData.clueClaimed = true;
                            bool linked = Npc.ClaimClueItem(item.GetComponent<NetworkObject>().Id, player);
                            toast = linked ? $"{itemData.itemRef.itemName} collected — it points to a suspect." : null;
                        }
                        if (toast != null) player.Rpc_Toast(toast);

                        // Minor Case (Contraband): nhặt hàng cấm = tịch thu, cộng vào tiến độ vụ án
                        MinorCaseSystem.OnItemCollected(item.GetComponent<NetworkObject>().Id, player);
                        MajorCaseSystem.OnItemCollected(item.GetComponent<NetworkObject>().Id, player);   // Major Case: item đầu mối trên đất

                        string json = new ItemInstanceSender(itemData).ToJson();
                        AddItem(itemData);
                        Runner.Despawn(item.gameObject.GetComponent<NetworkObject>());
                        Rpc_ClientAddItem(json);
                    }
                    return;
                }
            }
        }
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    private void Rpc_ClientAddItem(string json)
    {
        // StateAuthority đã gọi AddItem() trực tiếp rồi — chỉ chạy trên client khác
        if (Object.HasStateAuthority) return;
        AddItem(new ItemInstance(JsonUtility.FromJson<ItemInstanceSender>(json)));
    }

    public void AddItem(ItemInstance item)
    {
        int index = FindItem(item);
        if (index >= 0 && (item.itemRef.isConsumable || item.itemRef._itemType == ItemType.QuestItem))
        {
            Items[index].amount += item.amount;
        }
        else
        {
            Items.Add(new ItemInstance(_itemIndex++, item));
        }

        if (Object.HasInputAuthority)
        {
            PlayerUI.Instance.PrintNotif("Picked up " + item.amount + " " + item.itemRef.itemName);
        }
        RefreshInventoryUI();
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    private void Rpc_Cash(int cash)
    {
        if (Object.HasStateAuthority) return;
        player.cash = cash;
    }

    [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
    private void Rpc_Sell(int id)
    {
        ItemInstance item = GetItemInstanceFromID(id);
        if (item == null || !item.itemRef.canSell) return;

        int earn = (int)(item.itemRef.value * (item.amount / item.itemRef.amountThreshold));
        player.cash += earn;
        Rpc_Cash(player.cash);

        item.amount = 0;
        SyncItem(item);
    }

    public void SellItem(ItemInstance item)
    {
        int index = FindItem(item);
        if (index >= 0 && item.itemRef.canSell)
        {
            PlayerUI.Instance.audio_sell.Play();
            Rpc_Sell(item.itemID);
        }
    }

    // ===================== Scan =====================

    // ===================== NPC interaction (chat / carry / drop) =====================
    // Giống revive fallen player: canvas gợi ý nằm trên đầu NPC (onTopDisplay), giữ phím để thực thi.

    [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
    private void Rpc_CollectClue(NetworkId id)
    {
        if (player.fallen || !Runner.TryFindObject(id, out NetworkObject no)) return;
        ClueObject clue = no.GetComponent<ClueObject>();
        if (clue != null) clue.Collect(player);
    }

    private Transform FindNearShop()
    {
        Transform nearest = null;
        float nearestDis = pickUpRange;
        float dis;
        if (Game.items != null)
        {
            for (int i = 0; i < Game.g_shops.transform.childCount; i++)
            {
                Transform item = Game.g_shops.transform.GetChild(i);
                dis = (item.position - transform.position).sqrMagnitude;
                if (dis < pickUpRange)
                {
                    if (nearest == null || (dis < nearestDis))
                    {
                        shopOwner = i;
                        nearest = item;
                        nearestDis = dis;
                    }
                }
            }
        }

        return nearest;
    }

    // ===================== Models =====================

    void GetWeaponModel(string model)
    {
        if (model != currentWeaponModel)
        {
            currentWeaponModel = model;

            // Player vẽ item vào ItemR/ItemL; không cầm gì (null) → Player tự dùng emptyHand
            Item held = (!player.HandsBusy && holdingItem != null && holdingItem.itemRef != null) ? holdingItem.itemRef : null;   // mang NPC / lái xe → tay không
            player.SetHeldItem(held);

            Transform main = player.HeldModelR;
            weaponMuzzle = main != null ? main.Find("Muzzle") : null;
            particleEmitter = main != null ? main.Find("Particle") : null;
        }
    }

    private void GetWearModel(ItemInstance wearing, Transform model, Sprite oldSprite)
    {
        foreach (Transform item in model)
        {
            Destroy(item.gameObject);
        }

        if (wearing != null)
        {
            if (wearing.itemRef.armor_modelType == ArmorModelType.Model)
            {
                GameObject wp_model = Instantiate(wearing.itemRef.armor_Model, model);
                wp_model.transform.localPosition = new Vector3(0, 0, 0);

                Vector3 scale = wp_model.transform.localScale;
                scale.x = Mathf.Abs(scale.x);
                scale.y = Mathf.Abs(scale.y);
                wp_model.transform.localScale = scale;
            }
            else
            {
                model.GetComponent<SpriteRenderer>().sprite = wearing.itemRef.armor_Sprite;
            }
        }
        else
        {
            model.GetComponent<SpriteRenderer>().sprite = oldSprite;
        }
    }

    int CheckForMedkit()
    {
        int index = -1;

        foreach (ItemInstance item in Items)
        {
            if (item.itemRef.itemID == "Medkit")
            {
                return Items.IndexOf(item);
            }
        }

        return index;
    }

    void GetArmorModel(int slot, string model)
    {
        if (currentWearing[slot] != model)
        {
            currentWearing[slot] = model;

            if (Armor[slot] != null && Armor[slot].itemRef != null)
            {

                switch (slot)
                {
                    case 0:
                        player.model_Hair.gameObject.SetActive(!Armor[slot].itemRef.hide_Hair);
                        GetWearModel(Armor[slot], player.model_Hat, null);
                        break;
                    case 1:
                        GetWearModel(Armor[slot], player.model_Body, null);   // overlay Armor: tháo ra thì để trống, skin Body do Animator vẽ
                        break;
                    case 2:
                        GetWearModel(Armor[slot], player.model_Pant_L, null);
                        GetWearModel(Armor[slot], player.model_Pant_R, null);
                        break;
                    default:
                        break;
                }
            }
            else
            {
                switch (slot)
                {
                    case 0:
                        player.model_Hair.gameObject.SetActive(true);
                        GetWearModel(null, player.model_Hat, null);
                        break;
                    case 1:
                        GetWearModel(null, player.model_Body, null);
                        break;
                    case 2:
                        GetWearModel(null, player.model_Pant_L, null);
                        GetWearModel(null, player.model_Pant_R, null);
                        break;
                    default:
                        break;
                }
            }
        }
    }

    // ===================== Revive =====================

    [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
    private void Rpc_RevivePlayer(NetworkId targetId)
    {
        // Tìm người bị gục theo NetworkId (tên người chơi có thể trùng nhau)
        if (!Runner.TryFindObject(targetId, out NetworkObject targetObject)) return;
        Player target = targetObject.GetComponent<Player>();

        if (target == null || target == player || !target.fallen) return;

        int index = CheckForMedkit();
        if (index < 0) return;

        ItemInstance medkit = Items[index];
        if (medkit.amount <= 0) return;

        medkit.amount--;
        target.Revive();
        SyncItem(medkit);
    }

    // ===================== Update =====================

    void Update()
    {
        if (Runner == null) return;
        if (Object.HasInputAuthority)
        {
            scanTimer += Time.deltaTime;
            reloadCheckTimer += Time.deltaTime;

            if (!PlayerUI.isChatting)
            {
                if (Input.GetKeyDown(KeyCode.F))
                {
                    PlayerUI.useMainWP = !(PlayerUI.useMainWP);
                    PlayerUI.UI.transform.GetComponent<PlayerUI>().UpdateWP();
                }

                if (Input.GetKeyDown(KeyCode.B))
                {
                    PlayerUI.UI.transform.GetComponent<PlayerUI>().ToggleInventory();
                }

                // R (nạp đạn) do PromptSystem xử lý qua ReloadPrompt: phím hiện trên PromptHUD khi cầm súng còn đạn dự trữ
            }

            if (scanTimer > 0f)
            {
                scanTimer -= scanTime;

                // Đi ra xa shop thì đóng giao diện shop / bán (việc mở shop do PromptSystem → UseShop lo)
                if (FindNearShop() == null)
                {
                    PlayerUI.UI.transform.GetComponent<PlayerUI>().CloseShop();
                    PlayerUI.UI.transform.GetComponent<PlayerUI>().HideSell();
                }
            }

            // Item / NPC / xe / clue / người ngã / shop / blacksmith / building...: vòng sáng + dòng phím trên PromptHUD + xử lý bấm / giữ phím đều do PromptSystem lo
            EnsureReloadPrompt();
            PromptSystem.Tick(player);
        }

        timer += Time.deltaTime;
        atkCooldown -= Time.deltaTime;

        if (holdingItem != null && holdingItem.itemRef && !player.HandsBusy)
        {
            player.swingOffset = holdingItem.itemRef.swingOffset;
            GetWeaponModel(holdingItem.itemRef.itemID);
            if (holdingItem.itemRef.canShoot && holdingItem.reloading && reloadCheckTimer >= 0)
            {
                if (Object.HasInputAuthority)
                {
                    CheckReload();
                }
                reloadCheckTimer = -0.5f;
            }
        }
        else
        {
            player.swingOffset = 0f;
            GetWeaponModel("");   // tay không: hiển thị emptyHand
        }

        for (int i = 0; i < 3; i++)
        {
            if (Armor[i] != null && Armor[i].itemRef)
            {
                GetArmorModel(i, Armor[i].itemRef.itemID);
            }
            else
            {
                GetArmorModel(i, "");
            }
        }
    }

    // ===================== Shop / BlackSmith =====================

    [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
    public void Rpc_Upgrade(int shopID)
    {
        Transform shopKeeper = Game.g_blackSmiths.transform.GetChild(shopID);

        BlackSmith blackSmith = shopKeeper.GetComponent<BlackSmith>();

        if (blackSmith == null || player.cash < blackSmith.data.cost) return;

        if (blackSmith.data.addHP)
        {
            player.cash -= blackSmith.data.cost;
            Rpc_Cash(player.cash);

            healthSystem.AddMaxHP((float)blackSmith.data.health);
            return;
        }

        if (holdingItem != null && holdingItem.itemRef && holdingItem.itemRef.canAttack)
        {
            if (blackSmith.data.canUpgrade)
            {
                holdingItem.attachments.Add(blackSmith.data.upgrade);
            }

            if (blackSmith.data.canRepair && holdingItem.itemRef.canShoot)
            {
                holdingItem.amount = Mathf.Min(holdingItem.itemRef.durability,
                    holdingItem.amount + (int)(holdingItem.itemRef.durability * blackSmith.data.repartAmount));
            }

            player.cash -= blackSmith.data.cost;
            Rpc_Cash(player.cash);

            SyncItem(holdingItem);
        }
    }

    /// <summary>
    /// BlackSmith có canExchangeCashForRep: trả data.cost tiền để đổi lấy uy tín
    /// (lượng uy tín lấy từ ReputationConfig.donationReputationPerStep). Chạy trên host.
    /// </summary>
    [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
    public void Rpc_ExchangeCashForRep(int shopID)
    {
        if (Game.g_blackSmiths == null || shopID < 0 || shopID >= Game.g_blackSmiths.transform.childCount) return;

        BlackSmith blackSmith = Game.g_blackSmiths.transform.GetChild(shopID).GetComponent<BlackSmith>();
        if (blackSmith == null || blackSmith.data == null || !blackSmith.data.canExchangeCashForRep) return;

        int cost = blackSmith.data.cost;
        if (player.cash < cost)
        {
            player.Rpc_Toast("Not enough cash.");
            return;
        }

        int rep = ReputationSystem.Config.donationReputationPerStep;

        player.cash -= cost;
        Rpc_Cash(player.cash);

        ReputationSystem.Add(rep, "Donation", player);
        player.Rpc_Toast($"Thank you! +{rep} reputation.");
    }

    [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
    public void Rpc_Purchase(string item, int amount, int shopID)
    {
        if (amount <= 0) return;

        Transform shopKeeper = Game.g_shops.transform.GetChild(shopID);

        Shop shop = shopKeeper.GetComponent<Shop>();

        foreach (Trade trade in shop.data.shop)
        {
            if (trade.item.itemID == item)
            {
                if (player.cash >= amount * trade.cost)
                {
                    player.cash -= amount * trade.cost;

                    if (trade.item.isWeapon)
                    {
                        for (int i = 0; i < amount; i++)
                        {
                            ItemInstance weapon;
                            if (trade.item.weaponType == WeaponType.Melee)
                            {
                                weapon = new ItemInstance(trade.item, 0, 1);
                            }
                            else
                            {
                                weapon = new ItemInstance(trade.item, trade.item.clipSize, trade.item.durability);
                            }
                            AddItem(weapon);
                            Rpc_ClientAddItem(new ItemInstanceSender(weapon).ToJson());
                        }
                    }
                    else
                    {
                        ItemInstance newItem = new ItemInstance(trade.item, 0, amount);
                        string json = new ItemInstanceSender(newItem).ToJson();
                        AddItem(newItem);
                        Rpc_ClientAddItem(json);
                    }
                }

                // Luôn gửi lại số tiền thật, kể cả khi giao dịch bị từ chối
                Rpc_Cash(player.cash);
                return;
            }
        }
    }

    public void Purchase(string item, int amount, int shopID)
    {
        Transform shopKeeper = Game.g_shops.transform.GetChild(shopID);

        Shop shop = shopKeeper.GetComponent<Shop>();

        foreach (Trade trade in shop.data.shop)
        {
            if (trade.item.itemID == item)
            {
                if (player.cash >= amount * trade.cost)
                {
                    if (!Object.HasStateAuthority)
                    {
                        player.cash -= amount * trade.cost;
                    }

                    PlayerUI.Instance.audio_purchase.Play();
                    Rpc_Purchase(item, amount, shopID);
                }
                return;
            }
        }
    }

    // ===================== Attack =====================

    private bool CanAttack()
    {
        if (player.HandsBusy) return false;
        if (holdingItem == null || !holdingItem.itemRef) return false;
        if (atkCooldown > 0f || holdingItem.amount <= 0) return false;

        bool canFire = holdingItem.itemRef.canShoot && holdingItem.ammo > 0;
        return canFire || holdingItem.itemRef.canMelee;
    }

    [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
    private void Rpc_RequestAttack(Vector3 pos, float look)
    {
        // Chỉ StateAuthority kiểm tra cooldown / đạn
        if (CanAttack()) Rpc_Attack(pos, look);
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    private void Rpc_Attack(Vector3 pos, float look)
    {
        if (holdingItem == null || !holdingItem.itemRef) return;

        bool shooting = holdingItem.itemRef.canShoot && holdingItem.ammo > 0;
        float nextCooldown = 0f;

        if (shooting)
        {
            player.TriggerRecoil(holdingItem.itemRef.recoil);
            player.TriggerSwing(holdingItem.itemRef.swing);

            if (weaponMuzzle != null)
            {
                AudioSource audioSource = weaponMuzzle.GetComponent<AudioSource>();
                if (audioSource != null) audioSource.Play();
            }

            float damageDealt = GetWeaponDamage();

            for (int i = 0; i < holdingItem.itemRef.fireAmount; i++)
            {
                GameManager.SummonProjectile(transform.gameObject,
                    pos,
                    Quaternion.Euler(0, 0, look + UnityEngine.Random.Range(-holdingItem.itemRef.spread, holdingItem.itemRef.spread)),
                    new ProjectileData(
                        holdingItem.itemRef.bulletSpeed,
                        damageDealt,
                        holdingItem.itemRef.knockBack,
                        holdingItem.itemRef.EffectiveStun,
                        holdingItem.itemRef.bulletLifetime,
                        holdingItem.itemRef.effects,
                        holdingItem.itemRef.projectileDat,
                        player.HostileTo
                    ) { moraleDamage = holdingItem.itemRef.moraleDamage },
                    holdingItem.itemRef.projectile
                );
            }

            if (particleEmitter != null)
            {
                ParticleSystem particle = particleEmitter.GetComponent<ParticleSystem>();
                if (particle != null) particle.Emit(holdingItem.itemRef.emit);
            }

            holdingItem.amount -= 1;
            holdingItem.ammo -= 1;
            player.ConsumeMana(holdingItem.itemRef.shooting_manaConsume);

            if (holdingItem.ammo <= 0)
            {
                holdingItem.ammo = 0;
                holdingItem.reloading = true;
                nextCooldown = holdingItem.itemRef.reload;
            }
        }
        else
        {
            player.ConsumeMana(holdingItem.itemRef.mele_manaConsume);
        }

        if (holdingItem.itemRef.canMelee)
        {
            player.TriggerRecoil(holdingItem.itemRef.recoil);
            player.TriggerSwing(holdingItem.itemRef.swing);

            Vector3 CurrentPos = pos;

            if (weaponMuzzle != null) CurrentPos = weaponMuzzle.transform.position;

            GameManager.SummonAttackArea(
                 CurrentPos,
                 Quaternion.Euler(0, 0, look),
                 new AreaInstance(
                     GetWeaponDamage(),
                     holdingItem.itemRef.knockBack,
                     holdingItem.itemRef.EffectiveStun,
                     holdingItem.itemRef.effects,
                     holdingItem.itemRef.hitbox,
                     player.HostileTo,
                     holdingItem.itemRef.hitboxData,
                     transform
                     ) { moraleDamage = holdingItem.itemRef.moraleDamage }
                );
        }

        if (usingShop != null)
        {
            float dis = (usingShop.transform.position - transform.position).sqrMagnitude;
            if (dis > 4 * pickUpRange)
            {
                usingShop = null;
                PlayerUI.Instance.CloseShop();
            }
        }

        // Gán lại (không cộng dồn) vì atkCooldown giảm xuống âm khi không tấn công
        atkCooldown = nextCooldown + holdingItem.itemRef.cooldown;

        // Chỉ StateAuthority được xóa vũ khí đã hỏng
        if (Object.HasStateAuthority && holdingItem.amount <= 0)
        {
            SyncItem(holdingItem);
        }
    }

    private float GetWeaponDamage()
    {
        float damage = holdingItem.itemRef.damage;

        if (holdingItem.attachments != null)
        {
            foreach (string modify in holdingItem.attachments)
            {
                if (modify == "Damage")
                {
                    damage += holdingItem.itemRef.damage * 0.25f;
                }
            }
        }

        // AttackPowerBoost (passive item / buff / debuff)
        return Mathf.Max(0f, healthSystem.GetValue(ModifyKeys.AttackPowerBoost, damage));
    }

    public void Attack()
    {
        if (player.HandsBusy) return;   // mang NPC / lái xe: không dùng item
        // Item không phải vũ khí tấn công: click = đặt (Building) / đổ xăng (Petrol Can) / dùng (Consumable)
        ItemInstance held = holdingItem;
        if (held != null && held.itemRef != null && held.itemRef.IsClickUse && held.amount > 0)
        {
            if (held.itemRef._itemType == ItemType.Building) DropItem(held, 1, true);   // Building: đặt = thả đúng item đó xuống tại vị trí người chơi
            else UseItem(held);   // consumable → dùng; Petrol Can / quest item → không làm gì (Petrol Can chỉ mở prompt ở xe)
            return;
        }

        if (CanAttack())
        {
            Vector2 fireDirection = (Camera.main.ScreenToWorldPoint(Input.mousePosition) - transform.position).normalized;
            float angle = Mathf.Atan2(fireDirection.y, fireDirection.x) * Mathf.Rad2Deg;

            Vector3 CurrentPos = transform.position;
            if (weaponMuzzle != null)
            {
                CurrentPos = weaponMuzzle.transform.position;
            }

            Rpc_RequestAttack(CurrentPos, angle);
        }
    }

    // ===================== Reload =====================

    private bool CanStartReload()
    {
        return !player.HandsBusy && holdingItem != null && holdingItem.itemRef
            && holdingItem.itemRef.canShoot && !holdingItem.itemRef.isConsumable && holdingItem.amount > 0   // item tiêu hao (ném...) không có băng đạn để nạp
            && !holdingItem.reloading && holdingItem.ammo < holdingItem.itemRef.clipSize;
    }

    private bool CanFinishReload()
    {
        return holdingItem != null && holdingItem.itemRef
            && holdingItem.itemRef.canShoot && !holdingItem.itemRef.isConsumable && holdingItem.amount > 0
            && holdingItem.reloading && atkCooldown <= 0f
            && player.CurrentMana >= holdingItem.itemRef.reload_manaConsume;
    }

    [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
    private void Rpc_RequestReload()
    {
        if (CanStartReload()) Rpc_Reload();
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    private void Rpc_Reload()
    {
        if (holdingItem == null || !holdingItem.itemRef) return;

        holdingItem.ammo = 0;
        atkCooldown = holdingItem.itemRef.reload;
        holdingItem.reloading = true;
        player.PlayHandReload();
    }

    [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
    private void Rpc_RequestCheckReload()
    {
        if (CanFinishReload()) Rpc_CheckReload();
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    private void Rpc_CheckReload()
    {
        if (holdingItem == null || !holdingItem.itemRef) return;

        player.ConsumeMana(holdingItem.itemRef.reload_manaConsume);
        holdingItem.reloading = false;
        holdingItem.ammo = (int)Mathf.Min(holdingItem.itemRef.clipSize, holdingItem.amount);
    }

    public void CheckReload()
    {
        if (CanFinishReload())
        {
            Rpc_RequestCheckReload();
        }
    }

    // ── Prompt "R – Reload" (PromptHUD): hiện khi vũ khí đang cầm có thể nạp ──
    public bool CanReloadNow() { return CanStartReload(); }
    public string ReloadText()
    {
        return holdingItem != null && holdingItem.itemRef
            ? $"Reload ({holdingItem.ammo}/{holdingItem.itemRef.clipSize} · {holdingItem.amount})"
            : "Reload";
    }

    private ReloadPrompt _reloadPrompt;

    private void EnsureReloadPrompt()
    {
        if (_reloadPrompt != null || !Object.HasInputAuthority) return;
        _reloadPrompt = new ReloadPrompt(this, player);
        PromptSystem.Register(_reloadPrompt);
    }

    private void OnDisable()
    {
        if (_reloadPrompt != null) { PromptSystem.Unregister(_reloadPrompt); _reloadPrompt = null; }
    }

    public void Reload()
    {
        if (CanStartReload())
        {
            Rpc_RequestReload();
        }
    }
}

/// <summary>Prompt cá nhân "R – Reload": gắn vào chính người chơi local, luôn "ở gần" (range lớn), không vòng sáng.</summary>
public class ReloadPrompt : IPromptSource
{
    private readonly PlayerInventory _inv;
    private readonly Player _player;
    public ReloadPrompt(PlayerInventory inv, Player player) { _inv = inv; _player = player; }

    public Transform PromptPoint => _player != null ? _player.transform : null;
    public float PromptRange => 1000f;
    public string PromptGroup => "reload";

    public bool TryGetPrompt(Player player, out PromptInfo info)
    {
        info = default;
        if (_inv == null || !_inv.CanReloadNow()) return false;
        info = new PromptInfo { key = KeyCode.R, text = _inv.ReloadText(), holdTime = 0f };
        return true;
    }

    public void OnPromptTriggered(Player player) { if (_inv != null) _inv.Reload(); }
    public void OnPromptNear(bool near) { }
    public void OnPromptHighlight(bool on) { }
}
