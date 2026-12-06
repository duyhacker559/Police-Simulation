using JetBrains.Annotations;
using System.Collections.Generic;
using Unity.VisualScripting.Antlr3.Runtime;
using UnityEngine;

[System.Serializable]
public class Trade
{
    [SerializeField] public int cost = 0;
    [SerializeField] public Item item;
}

[System.Serializable]
public class ItemInstanceSender
{
    // Basic Stats
    public int itemID = 0;
    public int amount = 0;
    public int holder = -1;
    public int storage = -1;
    public string itemRef = "";

    // Firearm
    public int ammo = 0;
    public bool reloading = false;
    // Modify
    public List<string> attachments;

    // Vật chứng vụ án (đầu mối dạng item)
    public string clueId = "";
    public string caseInfo = "";
    public bool clueClaimed = false;

    public ItemInstanceSender(int amount, int holder, int storage, string itemRef, int ammo, bool reloading, List<string> attachments)
    {
        this.amount = amount;
        this.holder = holder;
        this.storage = storage;
        this.itemRef = itemRef;
        this.ammo = ammo;
        this.reloading = reloading;
        this.attachments = attachments;
    }

    public ItemInstanceSender(ItemInstance item)
    {
        this.itemID = item.itemID;
        this.amount = item.amount;
        this.holder = -1;

        if (item.holder != null) this.holder = PlayerUI.Holder.IndexOf(item.holder);

        this.storage = -1;

        if (item.holder != null) this.holder = PlayerUI.Holder.IndexOf(item.holder);

        this.itemRef = item.itemRef.itemID;
        this.ammo = item.ammo;
        this.reloading = item.reloading;
        this.attachments = item.attachments;
        this.clueId = item.clueId ?? "";
        this.caseInfo = item.caseInfo ?? "";
        this.clueClaimed = item.clueClaimed;
    }

    public ItemInstanceSender(int id, ItemInstance item)
    {
        this.itemID = id;
        this.amount = item.amount;
        this.holder = -1;

        if (item.holder != null) this.holder = PlayerUI.Holder.IndexOf(item.holder);

        this.storage = -1;

        if (item.holder != null) this.holder = PlayerUI.Holder.IndexOf(item.holder);

        this.itemRef = item.itemRef.itemID;
        this.ammo = item.ammo;
        this.reloading = item.reloading;
        this.attachments = item.attachments;
        this.clueId = item.clueId ?? "";
        this.caseInfo = item.caseInfo ?? "";
        this.clueClaimed = item.clueClaimed;
    }

    public string ToJson()
    {
        return JsonUtility.ToJson(this);
    }

    public static ItemInstanceSender FromJson(string json)
    {
        return JsonUtility.FromJson<ItemInstanceSender>(json);
    }
}

[System.Serializable]
public class ItemInstance
{
    // Basic Stats
    public int itemID = 0;
    public int amount = 0;
    [HideInInspector] public Transform holder = null;
    [HideInInspector] public Transform storage = null;
    public Item itemRef;

    // Firearm
    public int ammo = 0;
    public bool reloading = false;
    // Modify
    public List<string> attachments;

    // Vật chứng vụ án: clueId != "" = item này là đầu mối của một vụ án (ClueData.ID).
    // clueClaimed = đã cộng điểm đầu mối cho NPC rồi → nhặt lại / mua bán không cộng thêm (chỉ tính một lần).
    public string clueId = "";
    public string caseInfo = "";
    public bool clueClaimed = false;

    /// <summary>Item này là vật chứng của một vụ án.</summary>
    public bool IsCaseEvidence => !string.IsNullOrEmpty(clueId);

    /// <summary>Stack được (consumable / quest item): amount = số lượng.</summary>
    public bool IsStackable =>
        itemRef != null && (itemRef.isConsumable || itemRef._itemType == ItemType.QuestItem);

    /// <summary>
    /// Với vũ khí không stack, amount = độ bền. Hết độ bền = hỏng (broken): vẫn nằm trong
    /// inventory/tay cho tới khi sửa ở blacksmith; drop thì rơi ra thế giới bình thường (không bị xoá).
    /// </summary>
    public bool IsBroken =>
        itemRef != null && itemRef.isWeapon && !IsStackable && amount <= 0;

    /// <summary>amount &lt;= 0 thì xoá khỏi inventory (trừ vũ khí hỏng).</summary>
    public bool RemoveWhenEmpty => !(itemRef != null && itemRef.isWeapon && !IsStackable);

    public ItemInstance(ItemInstance other)
    {
        this.itemID = other.itemID;
        this.amount = other.amount;
        this.holder = other.holder;
        this.storage = other.storage;
        this.itemRef = other.itemRef;
        this.ammo = other.ammo;
        this.reloading = other.reloading;
        this.clueId = other.clueId;
        this.caseInfo = other.caseInfo;
        this.clueClaimed = other.clueClaimed;

        if (other.attachments != null) this.attachments = new List<string>(other.attachments);
    }

    public ItemInstance(Item itemRef)
    {
        this.itemRef = itemRef;
    }

    public ItemInstance(int id, ItemInstance other)
    {
        this.itemID = id;
        this.amount = other.amount;
        // holder/storage là ô UI riêng của từng máy: item mới vào inventory chưa nằm trong ô trang bị / nút nào
        this.holder = null;
        this.storage = null;
        this.itemRef = other.itemRef;
        this.ammo = other.ammo;
        this.reloading = other.reloading;
        this.clueId = other.clueId;
        this.caseInfo = other.caseInfo;
        this.clueClaimed = other.clueClaimed;


        if (other.attachments != null) this.attachments = new List<string>(other.attachments);
    }

    public ItemInstance(ItemInstanceSender other)
    {
        this.itemID = other.itemID;
        this.amount = other.amount;
        this.holder = null;

        if (other.holder >= 0) this.holder = PlayerUI.Holder[other.holder];

        this.storage = null;

        if (other.holder >= 0) this.holder = PlayerUI.Holder[other.holder];

        this.itemRef = Game.GetItemDataFromName(other.itemRef);
        this.ammo = other.ammo;
        this.reloading = other.reloading;
        this.clueId = other.clueId ?? "";
        this.caseInfo = other.caseInfo ?? "";
        this.clueClaimed = other.clueClaimed;
        this.attachments = new List<string>(other.attachments);
    }

    public ItemInstance(Item itemRef, int ammo, int amount)
    {
        this.amount = amount;
        this.ammo = ammo;
        this.itemRef = itemRef;

        if (this.ammo == 0)
        {
            this.reloading = true;
        }
    }

    public string ToJson()
    {
        return JsonUtility.ToJson(this);
    }

    public static ItemInstance FromJson(string json)
    {
        return JsonUtility.FromJson<ItemInstance>(json);
    }
}