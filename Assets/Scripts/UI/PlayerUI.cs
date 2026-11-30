using Fusion;
using System.Collections.Generic;
using TMPro;
using Unity.VisualScripting;
using UnityEngine;

public class PlayerUI : NetworkBehaviour
{
    public static PlayerUI Instance;

    public static bool isChatting = false;
    public static bool inInventory = false;
    public static bool inShop = false;

    [SerializeField] public static Transform UI = null;
    [SerializeField] public GameObject Current_Player = null;

    [Header("UI Bar")]

    [SerializeField] GameObject HP_UI = null;
    [SerializeField] GameObject MP_UI = null;
    [SerializeField] GameObject AP_UI = null;

    [Header("UI Display")]

    [SerializeField] GameObject Cash_UI = null;
    [SerializeField] GameObject Selected_UI = null;

    [Header("UI Inventory")]

    [SerializeField] GameObject Storage = null;
    [SerializeField] GameObject Button = null;

    [Header("UI Inventory")]
    [SerializeField] GameObject ShopStorage = null;
    [SerializeField] GameObject ShopButton = null;

    [Header("UI Chat")]
    [SerializeField] GameObject Chat_UI = null;
    [SerializeField] GameObject ChatText = null;
    [SerializeField] GameObject Chats = null;
    [SerializeField] GameObject Notification = null;
    [SerializeField] GameObject ChatTextSample = null;

    [Header("UI Notif")]
    [SerializeField] Transform Notif_UI = null;
    [SerializeField] Transform Notif_Prefab = null;

    [Header("Police UI")]
    [Tooltip("Hiển thị Reputation + Daily income (góc màn hình)")]
    [SerializeField] TMP_Text Reputation_Text = null;
    [Tooltip("Gợi ý tương tác, ví dụ: [G] Interrogate ...")]
    [SerializeField] TMP_Text InteractPrompt_Text = null;
    [Tooltip("Panel thẩm vấn (bật/tắt theo trạng thái thẩm vấn)")]
    [SerializeField] GameObject Interrogation_UI = null;
    [SerializeField] TMP_Text Interrogation_Title = null;
    [SerializeField] TMP_Text Interrogation_Log = null;
    [Tooltip("Ô nhập chat với NPC (cần ít nhất 2 từ). Có thể để trống nếu chưa dùng chat")]
    [SerializeField] TMPro.TMP_InputField Interrogation_Input = null;
    [SerializeField] UnityEngine.UI.Button Interrogation_SendButton = null;
    [Tooltip("Nút lựa chọn, theo thứ tự index gửi lên server (0..n-1)")]
    [SerializeField] List<UnityEngine.UI.Button> Interrogation_Buttons = new List<UnityEngine.UI.Button>();
    [Tooltip("Nhãn nút (tuỳ chọn). Để trống thì giữ nguyên chữ đã đặt trên nút trong prefab")]
    [SerializeField] List<string> Interrogation_ButtonLabels = new List<string>
    {
        "Ask about the crime",
        "Confront with evidence",
        "Demand surrender",
        "End conversation"
    };
    [Header("LLM Interrogation UI (Optional)")]
    [SerializeField] TMP_Text Interrogation_StatusText = null;
    [SerializeField] TMP_Text Interrogation_StatementsText = null;
    [SerializeField] TMP_Text Interrogation_DebugText = null;
    [SerializeField] UnityEngine.UI.Button Interrogation_CloseButton = null;
    [SerializeField] List<UnityEngine.UI.Button> Interrogation_EvidenceButtons = new List<UnityEngine.UI.Button>();

    [Header("Sounds")]
    [SerializeField] public AudioSource audio_purchase;
    [SerializeField] public AudioSource audio_sell;
    [SerializeField] public AudioSource audio_grab;
    [SerializeField] public AudioSource audio_boost;
    [SerializeField] public AudioSource audio_upgrade;
    [SerializeField] public AudioSource audio_shop;
    [SerializeField] public AudioSource audio_equip;
    [SerializeField] public AudioSource audio_unequip;
    [SerializeField] public AudioSource audio_drop;

    [Header("Other UI")]

    [SerializeField] GameObject Loadout_UI = null;
    [SerializeField] public GameObject Iventory_UI = null;
    [SerializeField] GameObject ItemStats_UI = null;
    [SerializeField] GameObject Admin_UI = null;
    [SerializeField] Transform Fallen_UI = null;
    [SerializeField] Transform Win_UI = null;
    [SerializeField] Transform Admin_Button = null;
    [SerializeField] Transform Pause_UI = null;
    [SerializeField] public Transform Shop_UI = null;

    [SerializeField] public Transform Shop_Cash = null;

    [SerializeField] public Transform SellSlot = null;
    [SerializeField] public Transform SellUI = null;

    [SerializeField] public List<GameObject> Weapon_Slot = new List<GameObject>();
    [SerializeField] public List<GameObject> Consumer_Slot = new List<GameObject>();
    [SerializeField] public List<GameObject> Armor_Slot = new List<GameObject>();

    [SerializeField] public static List<Transform> Holder = new List<Transform>();

    [SerializeField] public List<GameObject> Loadout_Consumer = new List<GameObject>();

    [SerializeField] private PlayerInventory Inventory = null;

    public static bool useMainWP = true;

    private GameObject wp_loadout;
    private ItemInstance usingWP = null;

    HealthSystem health = null;
    public Player player = null;

    // Item Interaction

    private float timer = 0f;
    private float atkCooldown = 0f;

    public void PrintNotif(string text)
    {
        if (Notif_Prefab == null || Notif_UI == null)
        {
            Debug.Log("[Toast] " + text);
            return;
        }
        GameObject newNotif = Instantiate(Notif_Prefab.gameObject);
        newNotif.transform.SetParent(Notif_UI, false);

        TextMeshProUGUI textMeshProUGUI = newNotif.transform.GetComponent<TextMeshProUGUI>();
        textMeshProUGUI.SetText(text);
        newNotif.gameObject.SetActive(true);
    }

    private void Awake()
    {
        if (Instance == null)
        {
            Instance = this;
        }
        else
        {
            Destroy(gameObject);
        }
    }

    void Start()
    {
        if (!Application.isEditor && Admin_Button != null)
        {
            Admin_Button.gameObject.SetActive(false);
        }

        SetupPoliceUI();

        foreach (GameObject item in Weapon_Slot) Holder.Add(item.transform);
        foreach (GameObject item in Consumer_Slot) Holder.Add(item.transform);
        foreach (GameObject item in Armor_Slot) Holder.Add(item.transform);

        UI = transform;

        Loadout_UI   = transform.parent != null && transform.parent.Find("Loadout") != null ? transform.parent.Find("Loadout").gameObject : null;
        ItemStats_UI = transform.parent != null && transform.parent.Find("ItemStats") != null ? transform.parent.Find("ItemStats").gameObject : null;
        Admin_UI     = transform.parent != null && transform.parent.Find("AdminPanel") != null && transform.parent.Find("AdminPanel").Find("UI") != null
            ? transform.parent.Find("AdminPanel").Find("UI").gameObject : null;
        Fallen_UI    = transform.parent != null ? transform.parent.Find("FallenScreen") : null;
        Shop_UI      = transform.parent != null ? transform.parent.Find("ShopUI") : null;
        wp_loadout   = Loadout_UI != null && Loadout_UI.transform.Find("Weapon") != null && Loadout_UI.transform.Find("Weapon").Find("Icon") != null
            ? Loadout_UI.transform.Find("Weapon").Find("Icon").gameObject : null;

        // Current_Player được gán bởi Player.Spawned() sau khi Fusion spawn xong.
        // Nếu đã có sẵn (ví dụ set trong Inspector lúc test), init ngay.
        if (Current_Player != null)
            InitPlayer(Current_Player);
    }

    // ===================== Police UI =====================

    private string _lastRep, _lastPrompt, _lastTitle, _lastLog;

    private void SetupPoliceUI()
    {
        if (Interrogation_UI != null) Interrogation_UI.SetActive(false);
        if (InteractPrompt_Text != null) InteractPrompt_Text.gameObject.SetActive(false);

        if (Interrogation_Log != null)
            Interrogation_Log.richText = false;

        if (Interrogation_Input != null)
        {
            Interrogation_Input.characterLimit = Npc.MaxChatLength;
            Interrogation_Input.richText = false;
            if (Interrogation_Input.textComponent != null)
                Interrogation_Input.textComponent.richText = false;
            // Đang gõ thì không kích hoạt phím điều khiển game
            Interrogation_Input.onSelect.AddListener(_ => ToggleIsChatting(true));
            Interrogation_Input.onDeselect.AddListener(_ => ToggleIsChatting(false));
            Interrogation_Input.onSubmit.AddListener(_ => SendInterrogationChat());
        }
        if (Interrogation_SendButton != null) Interrogation_SendButton.onClick.AddListener(SendInterrogationChat);
        if (Interrogation_CloseButton != null) Interrogation_CloseButton.onClick.AddListener(() => InteractionHUD.Close());

        for (int i = 0; i < Interrogation_Buttons.Count; i++)
        {
            var btn = Interrogation_Buttons[i];
            if (btn == null) continue;

            int choice = i;
            btn.onClick.AddListener(() => InteractionHUD.Choose(choice));

            if (i < Interrogation_ButtonLabels.Count && !string.IsNullOrEmpty(Interrogation_ButtonLabels[i]))
            {
                TMP_Text label = btn.GetComponentInChildren<TMP_Text>(true);
                if (label != null) label.text = Interrogation_ButtonLabels[i];
            }
        }

        for (int i = 0; i < Interrogation_EvidenceButtons.Count; i++)
        {
            var btn = Interrogation_EvidenceButtons[i];
            if (btn == null) continue;
            int idx = i;
            btn.onClick.AddListener(() => PresentEvidenceByIndex(idx));
            btn.gameObject.SetActive(false);
        }
    }

    private void PresentEvidenceByIndex(int index)
    {
        if (index < 0 || index >= InteractionHUD.AvailableEvidence.Count) return;
        string evId = InteractionHUD.AvailableEvidence[index].id;
        string custom = Interrogation_Input != null ? Interrogation_Input.text : "";
        if (InteractionHUD.PresentEvidence(evId, custom) && Interrogation_Input != null)
        {
            Interrogation_Input.SetTextWithoutNotify("");
            Interrogation_Input.ActivateInputField();
        }
    }

    /// <summary>Gửi nội dung ô chat tới NPC đang thẩm vấn.</summary>
    public void SendInterrogationChat()
    {
        if (Interrogation_Input == null) return;
        if (InteractionHUD.IsLlmMode && InteractionHUD.IsLlmBusy) return;

        string text = Interrogation_Input.text;
        if (string.IsNullOrWhiteSpace(text)) return;

        if (InteractionHUD.SendChat(text))
        {
            Interrogation_Input.SetTextWithoutNotify("");
            Interrogation_Input.ActivateInputField();   // gõ tiếp được ngay
        }
    }

    /// <summary>Được InteractionHUD.Tick gọi mỗi frame; chỉ ghi lại UI khi giá trị đổi.</summary>
    public void SetPoliceHUD(string reputation, string prompt, bool interrogationOpen, string title, string log)
    {
        if (Reputation_Text != null && reputation != _lastRep)
        {
            _lastRep = reputation;
            Reputation_Text.text = reputation;
        }

        if (InteractPrompt_Text != null && prompt != _lastPrompt)
        {
            _lastPrompt = prompt;
            bool show = !string.IsNullOrEmpty(prompt);
            if (show) InteractPrompt_Text.text = prompt;
            InteractPrompt_Text.gameObject.SetActive(show);
        }

        if (Interrogation_UI != null && Interrogation_UI.activeSelf != interrogationOpen)
        {
            Interrogation_UI.SetActive(interrogationOpen);
            if (!interrogationOpen && Interrogation_Input != null)
            {
                Interrogation_Input.SetTextWithoutNotify("");
                ToggleIsChatting(false);
            }
        }

        if (!interrogationOpen) return;

        if (Interrogation_Title != null && title != _lastTitle)
        {
            _lastTitle = title;
            Interrogation_Title.text = title;
        }
        if (Interrogation_Log != null && log != _lastLog)
        {
            _lastLog = log;
            Interrogation_Log.text = log;
        }

        bool llm = InteractionHUD.IsLlmMode;
        bool busy = llm && InteractionHUD.IsLlmBusy;

        if (Interrogation_SendButton != null)
            Interrogation_SendButton.interactable = !busy;

        for (int i = 0; i < Interrogation_Buttons.Count; i++)
        {
            var btn = Interrogation_Buttons[i];
            if (btn == null) continue;
            bool showBtn = !llm || i >= 3; // Ẩn choice cũ (0..2) ở phiên LLM, giữ nút Kết thúc (3+)
            if (btn.gameObject.activeSelf != showBtn) btn.gameObject.SetActive(showBtn);
        }

        if (Interrogation_StatusText != null)
        {
            string status = llm ? InteractionHUD.LlmStatus : "";
            if (Interrogation_StatusText.text != status) Interrogation_StatusText.text = status;
        }

        if (Interrogation_StatementsText != null)
        {
            string stmts = llm ? (string.IsNullOrEmpty(InteractionHUD.StatementLogText) ? "(Chưa có lời khai nào được ghi nhận)" : InteractionHUD.StatementLogText) : "";
            if (Interrogation_StatementsText.text != stmts) Interrogation_StatementsText.text = stmts;
        }

        if (Interrogation_DebugText != null)
        {
            bool showDbg = llm && Debug.isDebugBuild;
            if (Interrogation_DebugText.gameObject.activeSelf != showDbg)
                Interrogation_DebugText.gameObject.SetActive(showDbg);
            if (showDbg && Interrogation_DebugText.text != InteractionHUD.DebugSummary)
                Interrogation_DebugText.text = InteractionHUD.DebugSummary;
        }

        for (int i = 0; i < Interrogation_EvidenceButtons.Count; i++)
        {
            var btn = Interrogation_EvidenceButtons[i];
            if (btn == null) continue;
            bool showEv = llm && i < InteractionHUD.AvailableEvidence.Count;
            if (btn.gameObject.activeSelf != showEv) btn.gameObject.SetActive(showEv);
            if (showEv)
            {
                btn.interactable = !busy;
                var ev = InteractionHUD.AvailableEvidence[i];
                TMP_Text label = btn.GetComponentInChildren<TMP_Text>(true);
                string txt = $"Trình [{ev.id}]: {ev.displayName}";
                if (label != null && label.text != txt) label.text = txt;
            }
        }
    }

    private void OnDestroy()
    {
        InteractionHUD.Close();
    }

    /// <summary>
    /// Gọi từ Player.Spawned() sau khi local player được spawn.
    /// </summary>
    public void InitPlayer(GameObject playerGO)
    {
        Current_Player = playerGO;
        Game.localPlayer = playerGO;

        health    = Current_Player.GetComponent<HealthSystem>();
        player    = Current_Player.GetComponent<Player>();
        Inventory = Current_Player.GetComponent<PlayerInventory>();

        LoadInventory();
        UpdateLoadOut();
    }

    void Update()
    {
        // Chờ đến khi InitPlayer() được gọi từ Player.Spawned()
        if (player == null || health == null) return;

        InteractionHUD.Tick(this);

        if (HP_UI != null)
        {
            Transform bar = HP_UI.transform.Find("Hider");
            RectTransform hider = bar.GetComponent<RectTransform>();
            float scale = Mathf.Clamp01((float)health.CurrentHealth / (float)health.MaxHealth);
            hider.localScale = new Vector3(1f - scale, 1, 1);

            Transform display = HP_UI.transform.Find("Text");
            TMP_Text text = display.GetComponent<TMP_Text>();
            text.text = $"{health.CurrentHealth}/{health.MaxHealth}";
        }

        if (AP_UI != null)
        {
            Transform bar = AP_UI.transform.Find("Hider");
            RectTransform hider = bar.GetComponent<RectTransform>();
            float scale = 0f;
            if (health.MaxArmor > 0)
            {
                scale = Mathf.Clamp01((float)health.CurrentArmor / (float)health.MaxArmor);
            }
            hider.localScale = new Vector3(1f - scale, 1, 1);

            Transform display = AP_UI.transform.Find("Text");
            TMP_Text text = display.GetComponent<TMP_Text>();
            text.text = $"{health.CurrentArmor}/{health.MaxArmor}";
        }

        if (MP_UI != null)
        {
            Transform bar = MP_UI.transform.Find("Hider");
            RectTransform hider = bar.GetComponent<RectTransform>();
            float scale = Mathf.Clamp01((float)player.CurrentMana / (float)player.MaxMana);
            hider.localScale = new Vector3(1f - scale, 1, 1);

            Transform display = MP_UI.transform.Find("Text");
            TMP_Text text = display.GetComponent<TMP_Text>();
            text.text = $"{player.CurrentMana}/{player.MaxMana}";
        }

        if (Cash_UI != null)
        {
            TMP_Text text = Cash_UI.GetComponent<TMP_Text>();
            text.text = "$" + player.cash;
        }

        if (usingWP != null && usingWP.itemRef)
        {
            try
            {
                Transform mainWeapon = Loadout_UI.transform.Find("Weapon");
                GameObject icon = mainWeapon.Find("Icon").gameObject;
                GameObject amount = mainWeapon.Find("Amount").gameObject;
                if (usingWP.amount <= 0)
                {
                    icon.transform.GetComponent<UnityEngine.UI.Image>().sprite = usingWP.itemRef.icon;
                    amount.transform.GetComponent<TextMeshProUGUI>().SetText("Broken");
                    amount.SetActive(true);
                }
                else
                {
                    if (usingWP.amount > 1)
                    {
                        icon.transform.GetComponent<UnityEngine.UI.Image>().sprite = usingWP.itemRef.icon;
                        amount.transform.GetComponent<TextMeshProUGUI>().SetText("x" + usingWP.amount);
                        amount.SetActive(true);
                    }
                    else
                    {
                        amount.SetActive(false);
                    }
                }
            }
            catch
            {
            }

            UnityEngine.UI.Image Icon = ItemStats_UI.transform.Find("Icon").Find("Image").GetComponent<UnityEngine.UI.Image>();
            Icon.sprite = usingWP.itemRef.icon;

            TextMeshProUGUI itemName = ItemStats_UI.transform.Find("Name").Find("Text").GetComponent<TextMeshProUGUI>();
            itemName.SetText(usingWP.itemRef.itemName);

            RectTransform scale = ItemStats_UI.transform.Find("Amount").Find("Scale").GetComponent<RectTransform>();

            TextMeshProUGUI reserve = ItemStats_UI.transform.Find("Amount").Find("Text").GetComponent<TextMeshProUGUI>();

            if (usingWP.itemRef.canShoot && !usingWP.itemRef.isConsumable)
            {
                reserve.SetText($"{usingWP.ammo}/{usingWP.itemRef.clipSize}");
                scale.localScale = new Vector3(Mathf.Lerp(scale.localScale.x, (float)usingWP.ammo / (float)usingWP.itemRef.clipSize, Time.deltaTime * 10), 1f, 1f);
            }
            else
            {
                scale.localScale = new Vector3(1f, 1f, 1f);
                reserve.SetText("N/A");
            }

            ItemStats_UI.SetActive(true);
        }
        else
        {
            try
            {
                Transform mainWeapon = Loadout_UI.transform.Find("Weapon");
                GameObject icon = mainWeapon.Find("Icon").gameObject;
                GameObject amount = mainWeapon.Find("Amount").gameObject;

                icon.transform.GetComponent<UnityEngine.UI.Image>().sprite = null;
                amount.SetActive(false);
            }
            catch
            {
            }

            ItemStats_UI.SetActive(false);
        }

        if (SelectedItem.ItemData != null && SelectedItem.ItemData.itemRef)
        {
            Selected_UI.SetActive(true);
        }
        else
        {
            Selected_UI.SetActive(false);
        }

        if (player != null)
        {
            if (player.fallen)
            {
                Fallen_UI.gameObject.SetActive(true);
            }
            else
            {
                Fallen_UI.gameObject.SetActive(false);
            }
        }

        timer += Time.deltaTime;
        atkCooldown -= Time.deltaTime;

        if (player != null)
        {
            if (player.fallen)
            {
                return;
            }
        }

        if (usingWP != null && usingWP.itemRef)
        {
            if (Input.GetMouseButton(0) && !Iventory_UI.activeSelf && !Admin_UI.activeSelf && !Shop_UI.gameObject.activeSelf && !Pause_UI.gameObject.activeSelf)
            {
                if (atkCooldown <= 0f)
                {
                    atkCooldown = usingWP.itemRef.cooldown;
                    Inventory.Attack();
                }
            }
        }

        if (!PlayerUI.isChatting)
        {
            if (Input.GetKeyDown(KeyCode.Alpha1))
            {
                UseItem(Consumer_Slot[0].GetComponent<ItemHolder>());
            }

            if (Input.GetKeyDown(KeyCode.Alpha2))
            {
                UseItem(Consumer_Slot[1].GetComponent<ItemHolder>());
            }

            if (Input.GetKeyDown(KeyCode.Alpha3))
            {
                UseItem(Consumer_Slot[2].GetComponent<ItemHolder>());
            }

            if (Input.GetKeyDown(KeyCode.Escape))
            {
                HideInventory();
                CloseShop();
            }

            if (Object.HasStateAuthority && Input.GetKeyDown(KeyCode.Keypad9))
            {
                Admin_UI.gameObject.SetActive(true);
            }
        }
        else
        {
            if (Input.GetKeyDown(KeyCode.KeypadEnter) || Input.GetKeyDown(KeyCode.Return))
            {
                Chat();
            }
        }
    }

    // -------------------------------------------------------------------------
    // Sound helpers
    // -------------------------------------------------------------------------
    public static void PlayRandomSound(List<AudioSource> sources)
    {
        if (Instance == null) return;
        Instance.PlayRandomSoundInternal(sources);
    }

    private void PlayRandomSoundInternal(List<AudioSource> sources)
    {
        if (sources == null || sources.Count == 0) return;

        // Đếm trước để không tạo rác bộ nhớ (GC Alloc) mỗi lần trúng đòn
        int availableCount = 0;
        int validCount = 0;

        for (int i = 0; i < sources.Count; i++)
        {
            if (sources[i] == null) continue;
            validCount++;
            if (!sources[i].isPlaying) availableCount++;
        }

        if (availableCount > 0)
        {
            UnityEngine.Random.InitState((int)Time.time);
            int target = UnityEngine.Random.Range(0, availableCount);
            int current = 0;
            for (int i = 0; i < sources.Count; i++)
            {
                if (sources[i] != null && !sources[i].isPlaying)
                {
                    if (current == target)
                    {
                        sources[i].Play();
                        return;
                    }
                    current++;
                }
            }
        }
        else if (validCount > 0)
        {
            UnityEngine.Random.InitState((int)Time.time);
            int target = UnityEngine.Random.Range(0, validCount);
            int current = 0;
            for (int i = 0; i < sources.Count; i++)
            {
                if (sources[i] != null)
                {
                    if (current == target)
                    {
                        sources[i].Play();
                        return;
                    }
                    current++;
                }
            }
        }
    }

    // Chat

    [Rpc(RpcSources.All, RpcTargets.All)]
    private void Rpc_ChatText(string playerName, string chat)
    {
        if (chat != "")
        {
            GameObject newChat = Instantiate(ChatTextSample, Chats.transform);

            TextMeshProUGUI textMeshProUGUI = newChat.GetComponent<TextMeshProUGUI>();

            textMeshProUGUI.SetText(playerName + ": " + chat);
            newChat.transform.SetAsLastSibling();
            newChat.SetActive(true);

            if (playerName == LobbyNetworkManager.LocalPlayerNickName)
            {
                textMeshProUGUI.color = Color.yellow;
            }

            if (!Chat_UI.activeSelf)
            {
                Notification.SetActive(true);
            }

            if (Chats.transform.childCount > 20)
            {
                Transform deleteChat = Chats.transform.GetChild(0);
                deleteChat.gameObject.SetActive(false);

                Destroy(deleteChat.gameObject);
            }
        }
    }

    public void ToggleIsChatting(bool value)
    {
        isChatting = value;
    }

    public void ToggleChatUI()
    {
        Chat_UI.SetActive(!Chat_UI.activeSelf);
        if (Chat_UI.activeSelf)
        {
            Notification.SetActive(false);
        }
    }

    public void Chat()
    {
        string text = "";

        TMP_InputField textMeshProUGUI = ChatText.GetComponent<TMP_InputField>();
        text = textMeshProUGUI.text;

        textMeshProUGUI.SetTextWithoutNotify("");
        if (text != "")
        {
            Rpc_ChatText(LobbyNetworkManager.LocalPlayerNickName, text);
        }
    }

    // Inventory

    public void DropItem(int amount)
    {
        if (SelectedItem.ItemData != null && SelectedItem.ItemData.itemRef)
        {
            bool removed = false;
            Transform holder = SelectedItem.ItemData.holder;
            // Item không stack (vũ khí: amount = độ bền) luôn bị drop nguyên cái
            if (!SelectedItem.ItemData.IsStackable || SelectedItem.ItemData.amount - amount <= 0)
            {
                if (holder != null)
                {
                    ItemHolder itemholder = holder.GetComponent<ItemHolder>();
                    itemholder.Unequip(true);
                }
                removed = true;
            }

            PlayerUI.Instance.audio_drop.Play();
            Inventory.DropItem(SelectedItem.ItemData, amount);
            UpdateInventory();

            if (removed)
            {
                SelectedItem.ItemData = null;
            }
        }
    }

    public void OpenShop(int shopIndex)
    {
        inShop = true;
        PlayerUI.Instance.audio_shop.Play();

        SelectedShopItem.ShopID = shopIndex;
        Iventory_UI.SetActive(false);
        Shop shop = Game.g_shops.transform.GetChild(shopIndex).GetComponent<Shop>();

        foreach (Transform item in ShopStorage.transform)
        {
            item.gameObject.SetActive(false);
        }

        foreach (Trade trade in shop.data.shop)
        {
            Transform item = ShopStorage.transform.Find(trade.item.itemID);
            if (item != null)
            {
                item.gameObject.SetActive(true);
            }
            else
            {
                item = Instantiate(ShopButton.transform, Vector3.zero, Quaternion.Euler(0f, 0f, 0f), ShopStorage.transform);
                item.SetAsLastSibling();

                item.name = trade.item.itemID;

                ItemInstanceButton itemButton = item.GetComponent<ItemInstanceButton>();
                itemButton.cost = trade.cost;
                itemButton.item = new ItemInstance(trade.item);
                itemButton.itemReference = trade.item;

                item.gameObject.SetActive(true);
            }
        }

        foreach (Transform item in ShopStorage.transform)
        {
            if (item != null && !item.gameObject.activeSelf)
            {
                Destroy(item.gameObject);
            }
        }

        Shop_UI.gameObject.SetActive(true);
    }

    public void CloseShop()
    {
        if (Shop_UI.gameObject.activeSelf)
        {
            inShop = false;

            Shop_UI.gameObject.SetActive(false);
            SelectedShopItem.ItemData = null;
        }
    }

    public void HideSell()
    {
        if (SellUI.gameObject.activeSelf)
        {
            SellUI.gameObject.SetActive(false);
        }
    }

    public void WIN_Game()
    {
        Win_UI.gameObject.SetActive(true);
    }

    public void BuyItem(int amount)
    {
        Inventory.Purchase(SelectedShopItem.ItemData.itemRef.itemID, amount, SelectedShopItem.ShopID);
    }

    public void ToggleInventory()
    {
        Iventory_UI.SetActive(!Iventory_UI.activeSelf);
        SellUI.gameObject.SetActive(false);
        Shop_UI.gameObject.SetActive(false);
        inInventory = Iventory_UI.activeSelf;
        if (Iventory_UI.activeSelf)
        {
            Admin_UI.SetActive(false);
        }
    }

    public void OpenInventory()
    {
        inInventory = true;
        Iventory_UI.SetActive(true);
    }

    public void HideInventory()
    {
        inInventory = false;
        Iventory_UI.SetActive(false);
    }

    public void OpenSell()
    {
        Iventory_UI.SetActive(true);
        SellUI.gameObject.SetActive(true);
        Shop_UI.gameObject.SetActive(false);
        inInventory = true;
        if (Iventory_UI.activeSelf)
        {
            Admin_UI.SetActive(false);
        }
    }

    public void UpdateInventory()
    {
        LoadInventory();
    }

    public void SellItem(ItemInstance item)
    {
        Inventory.SellItem(item);
    }

    public void UseSelectItem()
    {
        if (SelectedItem.ItemData != null && SelectedItem.ItemData.itemRef)
        {
            if (SelectedItem.action == "Use")
            {
                bool ranOut = false;
                Transform holder = SelectedItem.ItemData.holder;
                if (SelectedItem.ItemData.amount <= 1)
                {
                    ranOut = true;
                }
                Inventory.UseItem(SelectedItem.ItemData);
                if (ranOut)
                {
                    if (holder != null) holder.GetComponent<ItemHolder>().Unequip(true);
                }
            }
            else
            {
                Transform holder = SelectedItem.ItemData.holder;
                if (holder != null) holder.GetComponent<ItemHolder>().Unequip(true);
            }
        }
    }

    public void ToggleArmor(ItemHolder holder)
    {
        Inventory.Wearing(holder.item, holder.SlotType);
    }

    public void UseItem(ItemHolder holder)
    {
        if (holder.item != null && holder.item.itemRef)
        {
            bool ranOut = false;
            if (holder.item.amount <= 1)
            {
                ranOut = true;
            }
            Inventory.UseItem(holder.item);

            if (ranOut) holder.Unequip(true);
        }
    }

    void LoadInventory()
    {
        // Chưa InitPlayer() xong thì Storage/Inventory chưa có
        if (Storage == null || Inventory == null) return;

        foreach (Transform item in Storage.transform)
        {
            item.gameObject.SetActive(false);
        }

        for (int index = 0; index < Inventory.Items.Count; index++)
        {
            ItemInstance item = Inventory.Items[index];

            if (item.amount > 0)
            {
                Transform storageItem = null;
                if (index < Storage.transform.childCount)
                {
                    storageItem = Storage.transform.GetChild(index);
                }
                if (storageItem == null)
                {
                    AddInventoryButton(item);
                }
                else
                {
                    item.storage = storageItem;
                }

                ItemInstanceButton itemButton = item.storage.GetComponent<ItemInstanceButton>();
                itemButton.item = item;
                itemButton.itemReference = item.itemRef;

                item.storage.gameObject.SetActive(true);
            }
        }

        foreach (Transform item in Storage.transform)
        {
            if (item != null && !item.gameObject.activeSelf)
            {
                Destroy(item.gameObject);
            }
        }

        UpdateLoadOut();
    }

    public void AddInventoryButton(ItemInstance item)
    {
        if (item.storage == null)
        {
            item.storage = Instantiate(Button.transform, Vector3.zero, Quaternion.Euler(0f, 0f, 0f), Storage.transform);
            item.storage.gameObject.transform.SetAsLastSibling();

            ItemInstanceButton itemButton = item.storage.GetComponent<ItemInstanceButton>();
            itemButton.item = item;
            itemButton.itemReference = item.itemRef;

            item.storage.gameObject.SetActive(true);
        }
    }

    public void UpdateWP()
    {
        try
        {
            ItemHolder wp = null;
            if (useMainWP) wp = Weapon_Slot[0].GetComponent<ItemHolder>();
            else wp = Weapon_Slot[1].GetComponent<ItemHolder>();

            if (wp.item != null && wp.item.itemRef)
            {
                usingWP = wp.item;
                PlayerUI.Instance.audio_equip.Play();
                wp_loadout.transform.GetComponent<UnityEngine.UI.Image>().sprite = wp.item.itemRef.icon;
                wp_loadout.SetActive(true);
            }
            else
            {
                usingWP = null;
                wp_loadout.SetActive(false);
            }

            Inventory.Holding(usingWP);
        }
        catch
        {
        }
    }

    public void UpdateLoadOut()
    {
        for (int i = 0; i < Consumer_Slot.Count; i++)
        {
            try
            {
                ItemHolder dat = Consumer_Slot[i].GetComponent<ItemHolder>();
                Transform loadout = Loadout_Consumer[i].transform;
                GameObject icon = loadout.Find("Icon").gameObject;
                GameObject amount = loadout.Find("Amount").gameObject;
                if (dat.item != null && dat.item.itemRef != null)
                {
                    icon.transform.GetComponent<UnityEngine.UI.Image>().sprite = dat.item.itemRef.icon;
                    amount.transform.GetComponent<TextMeshProUGUI>().SetText("x" + dat.item.amount);
                    icon.SetActive(true);
                    amount.SetActive(true);
                }
                else
                {
                    icon.SetActive(false);
                    amount.SetActive(false);
                }
            }
            catch
            {
            }
        }

        UpdateWP();
    }
}
