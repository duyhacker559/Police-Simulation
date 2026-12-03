using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

public static class SelectedItem
{
    public static ItemInstance ItemData;
    public static string action = "Unequip";
}

public static class SelectedShopItem
{
    public static ItemInstance ItemData;
    public static int ShopID = 0;
}

public class ItemInstanceButton : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler
{
    // Start is called once before the first execution of Update after the MonoBehaviour is created

    [Header("UI")]

    [SerializeField] public Transform UI;
    [SerializeField] public bool ShopButton = false;
    public int cost = 0;

    [Header("Basic Info")]

    [SerializeReference] public ItemInstance item = null;
    [SerializeReference] public string itemType;

    [SerializeReference] public Item itemReference = null;

    [SerializeField] Image itemIcon;
    [SerializeField] TMPro.TextMeshProUGUI itemPriceText;
    [SerializeField] TMPro.TextMeshProUGUI itemAmmoText;
    [SerializeField] TMPro.TextMeshProUGUI itemTotalAmmoText;
    [SerializeField] TMPro.TextMeshProUGUI itemTypeText;

    [SerializeReference] GameObject itemIsUsing;

    GameObject dragger;

    // Update is called once per frame
    public void UpdateUI()
    {
        if (ShopButton)
        {

            if (itemReference.canShoot && !itemReference.isConsumable)
            {
                itemTotalAmmoText.SetText($"x{itemReference.durability}");
            }
        }
        else
        {
            if (item != null)
            {
                if (itemReference.canSell)
                {
                    int earn = (int)(itemReference.value * (item.amount / itemReference.amountThreshold));
                    itemPriceText.SetText($"${earn}");
                }

                if (item.amount > 1)
                {
                    itemTotalAmmoText.SetText("x" + item.amount.ToString());
                    itemTotalAmmoText.gameObject.SetActive(true);
                }
                else
                {
                    itemTotalAmmoText.SetText("");
                }

                if (item.holder != null) itemIsUsing.SetActive(true);
                else itemIsUsing.SetActive(false);

                if (itemReference.canShoot && !itemReference.isConsumable)
                {
                    itemAmmoText.SetText("Ammo:" + item.ammo + "/" + itemReference.clipSize);
                    itemAmmoText.gameObject.SetActive(true);
                }
            }
        }
        
        if (itemReference != null)
        {
            // Display Type
            itemTypeText.SetText(itemReference.itemType);

            // Display Icon
            itemIcon.sprite = itemReference.icon;
        }
    }

    public void Init(ItemInstance item, Item itemData, int cost)
    {
        if (item != null)
        {
            this.item = item;
            itemReference = item.itemRef;
        }

        if (itemData != null)
        {
            this.itemReference = itemData;
        }

        if (ShopButton)
        {
            // Sell price display
            itemPriceText.SetText($"${cost}");
        }

        UpdateUI();
    }

    public void OnBeginDrag(PointerEventData eventData)
    {
        if (!ShopButton)
        {
            Select();
            GameObject icon = itemIcon.gameObject;

            dragger = Instantiate(icon, UI.transform);

            DragPayload.dragger = dragger;
            DragPayload.ItemData = item;
            DragPayload.icon = icon.transform.GetComponent<Image>().sprite;
            DragPayload.dragType = itemReference.itemType;

            dragger.transform.GetComponent<Image>().raycastTarget = false;
            dragger.transform.SetAsLastSibling();
            DragPayload.FollowPointer(dragger.transform as RectTransform, eventData.position);   // đặt ngay tại con trỏ
        }
    }

    public void OnDrag(PointerEventData eventData)
    {
        if (!ShopButton)
        {
            if (dragger)
            {
                // Không gán thẳng toạ độ màn hình vào position: với Canvas Screen Space - Camera, position là toạ độ world
                DragPayload.FollowPointer(dragger.transform as RectTransform, eventData.position);
            }
        }
    }

    public void OnEndDrag(PointerEventData eventData)
    {
        if (!ShopButton)
        {
            if (dragger)
            {
                Destroy(dragger.transform.GetComponent<Image>());
                Destroy(dragger);
                dragger = null;
            }
            UpdateUI();
        }

        if (dragger)
        {
            Destroy(dragger.transform.GetComponent<Image>());
            Destroy(dragger);
        }
    }

    public void Select()
    {
        if (ShopButton)
        {
            SelectedShopItem.ItemData = item;
        }
        else
        {
            SelectedItem.ItemData = item;
            if (item.itemRef.isConsumable)
            {
                SelectedItem.action = "Use";
            }
            else
            {
                SelectedItem.action = "Unequip";
            }
        }
    }

    void Update()
    {

    }
}