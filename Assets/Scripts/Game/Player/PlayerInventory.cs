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

    private Transform nearestItem = null;
    private Transform nearestFallen = null;
    private ClueObject nearestClue = null;               // đầu mối gần nhất (nhặt như item)
    private Npc nearestNpc = null;                       // NPC gần nhất có thể chat / nhấc / thả
    private Npc.PromptKind npcKind = Npc.PromptKind.None;
    private float npcPower = 0f;                         // tiến độ giữ phím
    private bool npcWaitRelease = false;                 // chặn lặp khi vẫn đang giữ phím sau khi thực thi
    private Vehicle nearestVehicle = null;               // xe gần nhất có thể lái / ngồi / xuống
    private Vehicle.PromptKind vehicleKind = Vehicle.PromptKind.None;
    private float vehiclePower = 0f;
    private bool vehicleWaitRelease = false;
    private Transform nearestShop = null;
    private Transform nearestBlackSmith = null;

    private float revivePower = 0f;
    private float shopPower = 0f;
    private float blackSmithPower = 0f;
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
    private void Rpc_DropItem(int id, int amount)
    {
        ItemInstance item = GetItemInstanceFromID(id);
        if (item == null) return;
        if (item.IsStackable && amount <= 0) return;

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

    public void DropItem(ItemInstance item, int amount)
    {
        if (item == null || !Items.Contains(item)) return;

        if (item.IsStackable)
        {
            Rpc_DropItem(item.itemID, (int)Mathf.Min(amount, item.amount));
        }
        else
        {
            // Không stack: luôn drop nguyên cái (amount của vũ khí là độ bền, có thể = 0 khi hỏng)
            Rpc_DropItem(item.itemID, 1);
        }
    }

    // ===================== Use =====================

    [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
    private void Rpc_RequestUseItem(int id, Vector3 pos, float look)
    {
        ItemInstance item = GetItemInstanceFromID(id);
        if (item == null || !item.itemRef.isConsumable || item.amount <= 0) return;

        Rpc_UseItem(id, pos, look);
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    private void Rpc_UseItem(int id, Vector3 pos, float look)
    {
        ItemInstance item = GetItemInstanceFromID(id);
        if (item == null) return;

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

        foreach (Modify mod in item.itemRef.consumeEffect)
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

        foreach (DamageEffect effect in item.itemRef.effects.ToList<DamageEffect>())
        {
            player.health.addEffect(effect);
        }

        item.amount -= 1;
        SyncItem(item);
    }

    public void UseItem(ItemInstance item)
    {
        if (item == null || !Items.Contains(item)) return;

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

    private Transform FindNearItem()
    {
        Transform nearest = null;
        float nearestDis = pickUpRange;
        float dis;
        if (Game.items != null)
        {
            foreach (Transform item in Game.g_items.transform)
            {
                dis = (item.position - transform.position).sqrMagnitude;
                if (dis < pickUpRange)
                {
                    if (nearest == null || (dis < nearestDis))
                    {
                        nearest = item;
                        nearestDis = dis;
                    }
                }
            }
        }

        return nearest;
    }

    // ===================== NPC interaction (chat / carry / drop) =====================
    // Giống revive fallen player: canvas gợi ý nằm trên đầu NPC (onTopDisplay), giữ phím để thực thi.

    private ClueObject FindNearClue()
    {
        if (Game.g_clues == null) return null;
        ClueObject nearest = null;
        float best = float.MaxValue;
        foreach (Transform t in Game.g_clues.transform)
        {
            ClueObject c = t.GetComponent<ClueObject>();
            if (c == null || c.Object == null || !c.Object.IsValid) continue;
            float d = Vector2.Distance(transform.position, t.position);
            if (d > c.interactRange || d >= best) continue;
            nearest = c;
            best = d;
        }
        return nearest;
    }

    [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
    private void Rpc_CollectClue(NetworkId id)
    {
        if (player.fallen || !Runner.TryFindObject(id, out NetworkObject no)) return;
        ClueObject clue = no.GetComponent<ClueObject>();
        if (clue != null) clue.Collect(player);
    }

    private Npc FindNearNpc()
    {
        Npc nearest = null;
        float best = float.MaxValue;
        foreach (Npc n in Npc.All)
        {
            if (n == null || n.Object == null || !n.Object.IsValid) continue;
            float d = Vector2.Distance(transform.position, n.InteractPoint.position);
            if (d > n.InteractRange || d >= best) continue;
            if (n.GetPromptKind(player) == Npc.PromptKind.None) continue;
            nearest = n;
            best = d;
        }
        return nearest;
    }

    // ===================== Vehicle interaction (drive / ride / get off) =====================

    private Vehicle FindNearVehicle()
    {
        Vehicle nearest = null;
        float best = float.MaxValue;
        foreach (Vehicle v in Vehicle.All)
        {
            if (v == null || v.Object == null || !v.Object.IsValid) continue;
            float d = Vector2.Distance(transform.position, v.InteractPoint.position);
            if (d > v.InteractRange || d >= best) continue;
            if (v.GetPromptKind(player) == Vehicle.PromptKind.None) continue;
            nearest = v;
            best = d;
        }
        return nearest;
    }

    private void ClearVehiclePrompt()
    {
        if (nearestVehicle != null) nearestVehicle.HideAllPrompts();
        nearestVehicle = null;
        vehicleKind = Vehicle.PromptKind.None;
        vehiclePower = 0f;
    }

    private void UpdateVehicleInteraction()
    {
        if (player.fallen) { ClearVehiclePrompt(); return; }

        if (nearestVehicle == null || nearestVehicle.Object == null || !nearestVehicle.Object.IsValid)
        { nearestVehicle = null; vehicleKind = Vehicle.PromptKind.None; vehiclePower = 0f; return; }

        Vehicle.PromptKind kind = nearestVehicle.GetPromptKind(player);
        if (kind != vehicleKind)
        {
            vehicleKind = kind;
            vehiclePower = 0f;
            nearestVehicle.ShowPrompt(kind);
        }
        if (kind == Vehicle.PromptKind.None) return;

        KeyCode key = nearestVehicle.interactKey;
        float hold = nearestVehicle.holdTime;
        bool blocked = PlayerUI.isChatting || InteractionHUD.InterrogationOpen;

        if (!Input.GetKey(key)) vehicleWaitRelease = false;

        if (!blocked && !vehicleWaitRelease && (hold <= 0f ? Input.GetKeyDown(key) : Input.GetKey(key)))
        {
            vehiclePower += Time.deltaTime;
            if (hold <= 0f || vehiclePower >= hold)
            {
                player.RequestInteract(nearestVehicle.InteractId, InteractAction.Primary);
                vehiclePower = 0f;
                vehicleWaitRelease = true;
            }
        }
        else
        {
            vehiclePower = 0f;
        }

        nearestVehicle.SetPromptFill(hold > 0f ? vehiclePower / hold : 0f);
    }

    private void ClearNpcPrompt()
    {
        if (nearestNpc != null) nearestNpc.HideAllPrompts();
        nearestNpc = null;
        npcKind = Npc.PromptKind.None;
        npcPower = 0f;
    }

    private void UpdateNpcInteraction()
    {
        if (player.fallen) { ClearNpcPrompt(); return; }

        if (nearestNpc == null || nearestNpc.Object == null || !nearestNpc.Object.IsValid) { nearestNpc = null; npcKind = Npc.PromptKind.None; npcPower = 0f; return; }

        Npc.PromptKind kind = nearestNpc.GetPromptKind(player);
        if (kind != npcKind)
        {
            npcKind = kind;
            npcPower = 0f;
            nearestNpc.ShowPrompt(kind);
        }
        if (kind == Npc.PromptKind.None) return;

        KeyCode key = nearestNpc.KeyFor(kind);
        float hold = nearestNpc.HoldTimeFor(kind);
        bool blocked = PlayerUI.isChatting || InteractionHUD.InterrogationOpen;

        if (!Input.GetKey(key)) npcWaitRelease = false;

        if (!blocked && !npcWaitRelease && (hold <= 0f ? Input.GetKeyDown(key) : Input.GetKey(key)))
        {
            npcPower += Time.deltaTime;
            if (hold <= 0f || npcPower >= hold)
            {
                player.RequestInteract(nearestNpc.InteractId, nearestNpc.ActionFor(kind));
                npcPower = 0f;
                npcWaitRelease = true;
            }
        }
        else
        {
            npcPower = 0f;
        }

        nearestNpc.SetPromptFill(kind, hold > 0f ? npcPower / hold : 0f);
    }

    private Transform FindFallenAlly()
    {
        Transform nearest = null;
        float nearestDis = pickUpRange;
        float dis;
        if (Game.items != null)
        {
            foreach (Transform item in Game.g_players.transform)
            {
                dis = (item.position - transform.position).sqrMagnitude;
                Player nearby = item.GetComponent<Player>();
                // Không lọc theo tên: tên người chơi có thể trùng nhau, chỉ cần khác chính mình
                if (nearby != null && nearby != player && dis < pickUpRange && nearby.fallen)
                {
                    if (nearest == null || (dis < nearestDis))
                    {
                        nearest = item;
                        nearestDis = dis;
                    }
                }
            }
        }

        return nearest;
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

    private Transform FindNearBlackSmith()
    {
        Transform nearest = null;
        float nearestDis = pickUpRange;
        float dis;
        if (Game.items != null)
        {
            for (int i = 0; i < Game.g_blackSmiths.transform.childCount; i++)
            {
                Transform item = Game.g_blackSmiths.transform.GetChild(i);
                dis = (item.position - transform.position).sqrMagnitude;
                if (dis < pickUpRange)
                {
                    if (nearest == null || (dis < nearestDis))
                    {
                        blackSmithOwner = i;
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
            Item held = (holdingItem != null && holdingItem.itemRef != null) ? holdingItem.itemRef : null;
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

                if (Input.GetKeyDown(KeyCode.R))
                {
                    Reload();
                }
            }

            if (scanTimer > 0f)
            {
                scanTimer -= scanTime;

                if (nearestItem != null)
                {
                    GameObject canvas = nearestItem.transform.Find("Canvas").gameObject;
                    canvas.SetActive(false);
                }

                nearestItem = FindNearItem();

                if (nearestClue != null) nearestClue.ShowPrompt(false);
                nearestClue = FindNearClue();

                if (nearestFallen != null)
                {
                    Player fallenPlayer = nearestFallen.GetComponent<Player>();
                    GameObject canvas = fallenPlayer.onTopDisplay.Find("Revive").gameObject;
                    canvas.SetActive(false);
                }

                nearestFallen = FindFallenAlly();

                Vehicle newVehicle = FindNearVehicle();
                if (newVehicle != nearestVehicle)
                {
                    ClearVehiclePrompt();
                    nearestVehicle = newVehicle;
                }

                Npc newNpc = FindNearNpc();
                if (newNpc != nearestNpc)
                {
                    ClearNpcPrompt();
                    nearestNpc = newNpc;
                }

                if (nearestShop != null)
                {
                    GameObject canvas = nearestShop.transform.Find("Canvas").Find("Interact").gameObject;
                    canvas.SetActive(false);
                }

                nearestShop = FindNearShop();

                if (nearestShop == null)
                {
                    PlayerUI.UI.transform.GetComponent<PlayerUI>().CloseShop();
                    PlayerUI.UI.transform.GetComponent<PlayerUI>().HideSell();
                }

                if (nearestBlackSmith != null)
                {
                    GameObject canvas = nearestBlackSmith.transform.Find("Canvas").Find("Interact").gameObject;
                    canvas.SetActive(false);
                }
                nearestBlackSmith = FindNearBlackSmith();
            }

            if (nearestItem != null)
            {
                ItemObject item = nearestItem.GetComponent<ItemObject>();
                GameObject canvas = nearestItem.transform.Find("Canvas").gameObject;
                canvas.SetActive(true);
                canvas.transform.Find("Image").Find("Input").GetComponent<TextMeshProUGUI>().SetText(item.Data.itemRef.inputKey.ToString());
                canvas.transform.localPosition = new Vector3(0, 0.6f + 0.05f * Mathf.Cos(Time.time * 2), 0);

                if (!PlayerUI.isChatting && Input.GetKeyDown(item.Data.itemRef.inputKey))
                {
                    PlayerUI.Instance.audio_grab.Play();
                    Rpc_AddItem(nearestItem.name);
                    nearestItem = null;
                }
            }

            if (nearestClue != null && (nearestClue.Object == null || !nearestClue.Object.IsValid)) nearestClue = null;
            if (nearestClue != null && !player.fallen)
            {
                nearestClue.ShowPrompt(true);
                if (!PlayerUI.isChatting && !InteractionHUD.InterrogationOpen && Input.GetKeyDown(nearestClue.inputKey))
                {
                    PlayerUI.Instance.audio_grab.Play();
                    Rpc_CollectClue(nearestClue.Object.Id);
                    nearestClue = null;
                }
            }

            UpdateNpcInteraction();
            UpdateVehicleInteraction();

            if (nearestFallen != null)
            {
                try
                {
                    Player player = nearestFallen.GetComponent<Player>();
                    GameObject canvas = player.onTopDisplay.Find("Revive").gameObject;
                    canvas.SetActive(true);

                    if (!PlayerUI.isChatting && Input.GetKey(KeyCode.E))
                    {
                        revivePower += Time.deltaTime;
                        if (revivePower >= 5f)
                        {
                            int itemIndex = CheckForMedkit();
                            if (itemIndex >= 0)
                            {
                                Rpc_RevivePlayer(player.Object.Id);
                            }
                            revivePower = 0f;
                            canvas.SetActive(false);
                            nearestFallen = null;
                        }
                    }
                    else
                    {
                        revivePower = 0f;
                    }

                    canvas.GetComponent<Image>().fillAmount = Mathf.Clamp01(revivePower / 5f);
                }
                catch (System.Exception e)
                {
                    Debug.LogException(e);
                }
            }

            if (nearestShop != null)
            {
                GameObject canvas = nearestShop.transform.Find("Canvas").Find("Interact").gameObject;
                canvas.SetActive(true);

                if (!PlayerUI.isChatting && Input.GetKey(KeyCode.E))
                {
                    shopPower += Time.deltaTime;
                    if (shopPower >= 1f)
                    {
                        PlayerUI playerUI = PlayerUI.UI.transform.GetComponent<PlayerUI>();
                        Shop shop = Game.g_shops.transform.GetChild(shopOwner).GetComponent<Shop>();
                        if (shop.data.canSell)
                        {
                            if (!playerUI.Iventory_UI.activeSelf)
                            {
                                usingShop = nearestShop.gameObject;
                                playerUI.OpenSell();
                            }
                        }
                        else
                        {
                            if (!playerUI.Shop_UI.gameObject.activeSelf)
                            {
                                usingShop = nearestShop.gameObject;
                                playerUI.OpenShop(shopOwner);
                            }
                        }

                        shopPower = 0f;
                        nearestShop = null;
                    }
                }
                else
                {
                    shopPower = 0f;
                }

                canvas.GetComponent<Image>().fillAmount = Mathf.Clamp01(shopPower / 1f);
            }

            if (nearestBlackSmith != null)
            {
                GameObject canvas = nearestBlackSmith.transform.Find("Canvas").Find("Interact").gameObject;
                canvas.SetActive(true);

                if (!PlayerUI.isChatting && Input.GetKey(KeyCode.E))
                {
                    blackSmithPower += Time.deltaTime;
                    if (blackSmithPower >= 1f)
                    {

                        BlackSmith blackSmith = nearestBlackSmith.GetComponent<BlackSmith>();

                        if (blackSmith != null)
                        {
                            if (player.cash >= blackSmith.data.cost)
                            {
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
                                else
                                {
                                    if (holdingItem != null && holdingItem.itemRef)
                                    {
                                        if (holdingItem.itemRef.canAttack)
                                        {
                                            PlayerUI.Instance.audio_upgrade.Play();
                                            Rpc_Upgrade(blackSmithOwner);
                                        }
                                    }
                                }
                            }
                        }

                        blackSmithPower = 0f;
                        nearestBlackSmith = null;
                    }
                }
                else
                {
                    blackSmithPower = 0f;
                }

                canvas.GetComponent<Image>().fillAmount = Mathf.Clamp01(blackSmithPower / 1f);
            }
        }

        timer += Time.deltaTime;
        atkCooldown -= Time.deltaTime;

        if (holdingItem != null && holdingItem.itemRef)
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
        return holdingItem != null && holdingItem.itemRef
            && holdingItem.itemRef.canShoot && holdingItem.amount > 0
            && !holdingItem.reloading && holdingItem.ammo < holdingItem.itemRef.clipSize;
    }

    private bool CanFinishReload()
    {
        return holdingItem != null && holdingItem.itemRef
            && holdingItem.itemRef.canShoot && holdingItem.amount > 0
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

    public void Reload()
    {
        if (CanStartReload())
        {
            Rpc_RequestReload();
        }
    }
}