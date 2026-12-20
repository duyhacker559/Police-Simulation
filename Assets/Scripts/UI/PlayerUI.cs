using Fusion;
using System.Collections.Generic;
using System.Threading.Tasks;
using TMPro;
using Unity.VisualScripting;
using UnityEngine;

public class PlayerUI : NetworkBehaviour
{
    public static PlayerUI Instance;

    public static bool isChatting = false;
    public static bool inInventory = false;
    public static bool inShop = false;

    /// <summary>Frame mà phím Esc đã được dùng để đóng kho đồ / shop. PauseMenu đọc để không mở menu tạm dừng
    /// trong cùng frame (thứ tự Update giữa PlayerUI và PauseMenu không cố định nên cờ inInventory / inShop một mình không đủ).</summary>
    public static int EscHandledFrame = -1;

    // Các cờ static này sống qua việc đổi scene: thoát trận khi đang mở kho / gõ chat thì ván sau bị kẹt, Esc và M không ăn
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() { ResetInputFlags(); }

    private static void ResetInputFlags()
    {
        isChatting = false;
        inInventory = false;
        inShop = false;
        EscHandledFrame = -1;
    }

    [SerializeField] public static Transform UI = null;
    [SerializeField] public GameObject Current_Player = null;

    [Header("UI Bar")]

    [SerializeField] RectTransform HP_Scale;
    [SerializeField] TMP_Text HP_Txt;

    [SerializeField] RectTransform MP_Scale;
    [SerializeField] TMP_Text MP_Txt;

    [SerializeField] RectTransform AP_Scale;
    [SerializeField] TMP_Text AP_Txt;

    [Header("UI Display")]

    [SerializeField] TMP_Text Cash_Txt = null;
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
    [SerializeField] GameObject ChatText_Other = null;
    [SerializeField] GameObject ChatText_Me = null;
    [SerializeField] GameObject ChatText_Notif = null;

    [Header("Animator UI")]
    [SerializeField] Animator Animator_Shop = null;
    [SerializeField] Animator Animator_Sell = null;
    [SerializeField] Animator Animator_Inventory = null;
    [SerializeField] Animator Animator_Chat = null;
    [SerializeField] Animator Animator_Pause = null;
    [SerializeField] Animator Animator_Win = null;
    [SerializeField] Animator Animator_Lose = null;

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
    [Tooltip("Các CanvasGroup bị ẩn (alpha = 0, không bấm được) trong lúc đang thẩm vấn, tự hiện lại khi đóng")]
    [SerializeField] List<CanvasGroup> HideWhileInterrogating = new List<CanvasGroup>();
    [Tooltip("Các CanvasGroup bị ẩn khi màn hình Win hoặc Fallen đang hiện, tự hiện lại khi đóng. Đừng đưa chính Win/Fallen UI vào đây")]
    [SerializeField] List<CanvasGroup> HideWhileEndScreen = new List<CanvasGroup>();
    [Tooltip("Các CanvasGroup chỉ bị ẩn khi màn hình Win đang hiện, tự hiện lại khi Win đóng")]
    [SerializeField] List<CanvasGroup> HideWhileWin = new List<CanvasGroup>();
    [Tooltip("Các CanvasGroup chỉ bị ẩn khi màn hình Fallen đang hiện, tự hiện lại khi Fallen đóng")]
    [SerializeField] List<CanvasGroup> HideWhileFallen = new List<CanvasGroup>();
    [Tooltip("Ô nhập chat với NPC (cần ít nhất 2 từ). Có thể để trống nếu chưa dùng chat")]
    [SerializeField] TMPro.TMP_InputField Interrogation_Input = null;
    [SerializeField] UnityEngine.UI.Button Interrogation_SendButton = null;
    [Tooltip("Nút lựa chọn, theo thứ tự index gửi lên server (0..n-1)")]
    [SerializeField] List<UnityEngine.UI.Button> Interrogation_Buttons = new List<UnityEngine.UI.Button>();
    [Tooltip("Nhãn nút (tuỳ chọn). Để trống thì giữ nguyên chữ đã đặt trên nút trong prefab")]
    [SerializeField]
    List<string> Interrogation_ButtonLabels = new List<string>
    {
        "Ask about the crime",
        "Confront with evidence",
        "Demand surrender",
        "End conversation",
        "Need any help?",
        "Do a favor for info",
        "Threaten (-{threatCost} rep)",
        "Threaten with prison (-{jailCost} rep)"
    };

    // Dùng khi danh sách nhãn đã serialize trong scene còn ngắn (thiếu 3 nút ép khai: 5, 6, 7)
    static readonly string[] DefaultInterrogationLabels =
    {
        "Ask about the crime", "Confront with evidence", "Demand surrender", "End conversation", "Need any help?",
        "Do a favor for info", "Threaten (-{threatCost} rep)", "Threaten with prison (-{jailCost} rep)"
    };
    const int InterrogationButtonCount = 8;

    [Tooltip("Thời gian chờ (giây) giữa 2 lần bấm nút lựa chọn khi thẩm vấn. Nút End conversation không bị chặn")]
    [SerializeField] float interrogationChoiceCooldown = 5f;
    const int InterrogationEndChoice = 3;

    TMP_Text[] _choiceLabels;
    string[] _choiceBaseText;
    int _lastCooldownSec = -1;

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

    [Header("Held Item UI")]
    [SerializeField] GameObject ItemStats_UI;
    [SerializeField] UnityEngine.UI.Image heldItem_Image;
    [SerializeField] TextMeshProUGUI heldItem_Name;
    [SerializeField] RectTransform heldItem_AmmoScale;
    [SerializeField] TextMeshProUGUI heldItem_AmmoReserve;

    [Header("Other UI")]

    [SerializeField] GameObject Loadout_UI = null;
    [SerializeField] public GameObject Iventory_UI = null;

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

    // Phím Tab: ép về tay không (Empty Hand) nhưng vẫn giữ loadout (usingWP) → tránh lỡ click đánh NPC.
    private bool handsEmpty = false;
    public bool HandsEmpty => handsEmpty;

    HealthSystem health = null;
    public Player player = null;

    // Item Interaction

    private float timer = 0f;
    private float atkCooldown = 0f;

    public void PrintNotif(string text)
    {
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
        if (!Application.isEditor)
        {
            Admin_Button.gameObject.SetActive(false);
        }

        SetupPoliceUI();

        foreach (GameObject item in Weapon_Slot) Holder.Add(item.transform);
        foreach (GameObject item in Consumer_Slot) Holder.Add(item.transform);
        foreach (GameObject item in Armor_Slot) Holder.Add(item.transform);

        UI = transform;

        Loadout_UI = transform.parent.Find("Loadout").gameObject;
        Admin_UI = transform.parent.Find("AdminPanel").Find("UI").gameObject;
        Fallen_UI = transform.parent.Find("FallenScreen");
        Shop_UI = transform.parent.Find("ShopUI");
        wp_loadout = Loadout_UI.transform.Find("Weapon").Find("Icon").gameObject;

        // Current_Player được gán bởi Player.Spawned() sau khi Fusion spawn xong.
        // Nếu đã có sẵn (ví dụ set trong Inspector lúc test), init ngay.
        if (Current_Player != null)
            InitPlayer(Current_Player);
    }

    // ===================== Police UI =====================

    private string _lastRep, _lastPrompt, _lastTitle, _lastLog;

    private void SetupPoliceUI()
    {
        InteractionHUD.ChoiceCooldown = interrogationChoiceCooldown;
        if (Interrogation_UI != null) Interrogation_UI.SetActive(false);
        if (InteractPrompt_Text != null) InteractPrompt_Text.gameObject.SetActive(false);

        if (Interrogation_Input != null)
        {
            Interrogation_Input.characterLimit = Npc.MaxChatLength;
            // Đang gõ thì không kích hoạt phím điều khiển game
            Interrogation_Input.onSelect.AddListener(_ => ToggleIsChatting(true));
            Interrogation_Input.onDeselect.AddListener(_ => ToggleIsChatting(false));
            Interrogation_Input.onSubmit.AddListener(_ => SendInterrogationChat());
        }
        if (Interrogation_SendButton != null) Interrogation_SendButton.onClick.AddListener(SendInterrogationChat);
        if (Interrogation_ExitButton != null) Interrogation_ExitButton.onClick.AddListener(ExitInterrogation);

        // Thiếu nút ép khai (5..7): nhân bản nút cuối cùng cùng chỗ cha, khỏi phải tạo tay trong prefab
        if (Interrogation_Buttons.Count > 0 && Interrogation_Buttons[Interrogation_Buttons.Count - 1] != null)
        {
            var template = Interrogation_Buttons[Interrogation_Buttons.Count - 1];
            while (Interrogation_Buttons.Count < InterrogationButtonCount)
            {
                var clone = Instantiate(template, template.transform.parent);
                clone.name = "Interrogation_Button_" + Interrogation_Buttons.Count;
                Interrogation_Buttons.Add(clone);
            }
        }

        _choiceLabels = new TMP_Text[Interrogation_Buttons.Count];
        _choiceBaseText = new string[Interrogation_Buttons.Count];

        ReputationConfig repCfg = ReputationSystem.Config;
        for (int i = 0; i < Interrogation_Buttons.Count; i++)
        {
            var btn = Interrogation_Buttons[i];
            if (btn == null) continue;

            int choice = i;
            btn.onClick.AddListener(() => InteractionHUD.Choose(choice));

            string text = i < Interrogation_ButtonLabels.Count && !string.IsNullOrEmpty(Interrogation_ButtonLabels[i])
                ? Interrogation_ButtonLabels[i]
                : (i < DefaultInterrogationLabels.Length ? DefaultInterrogationLabels[i] : null);
            TMP_Text label = btn.GetComponentInChildren<TMP_Text>(true);
            if (!string.IsNullOrEmpty(text) && label != null)
                label.text = text.Replace("{threatCost}", repCfg.threatCost.ToString())
                                 .Replace("{jailCost}", repCfg.jailThreatCost.ToString());

            _choiceLabels[i] = label;
            _choiceBaseText[i] = label != null ? label.text : null;
        }
    }

    /// <summary>Khoá các nút preset + hiện đếm ngược "(Ns)" trong lúc cooldown. Chỉ ghi UI khi số giây đổi.</summary>
    private void UpdateInterrogationCooldownUI()
    {
        int sec = Mathf.CeilToInt(InteractionHUD.ChoiceCooldownRemaining);
        if (sec == _lastCooldownSec) return;
        _lastCooldownSec = sec;

        for (int i = 0; i < Interrogation_Buttons.Count; i++)
        {
            var btn = Interrogation_Buttons[i];
            if (btn == null || i == InterrogationEndChoice) continue;

            btn.interactable = sec <= 0;

            if (_choiceLabels != null && i < _choiceLabels.Length && _choiceLabels[i] != null && _choiceBaseText[i] != null)
                _choiceLabels[i].text = sec > 0 ? $"{_choiceBaseText[i]} ({sec}s)" : _choiceBaseText[i];
        }
    }

    [Tooltip("Nút thoát thẩm vấn (tuỳ chọn). Phím Esc cũng thoát")]
    [SerializeField] UnityEngine.UI.Button Interrogation_ExitButton = null;

    /// <summary>
    /// Thoát thẩm vấn: báo host kết thúc hội thoại (NPC về Idle, không bị trừ uy tín) và đóng UI ngay trên máy này.
    /// Gắn được vào onClick của một nút trong Inspector.
    /// </summary>
    public void ExitInterrogation()
    {
        if (!InteractionHUD.InterrogationOpen) return;

        InteractionHUD.Choose(3);          // host: EndTalking → NPC thôi ở state Talking
        InteractionHUD.Close();            // đóng UI ngay, khỏi đợi phản hồi từ host
        if (Interrogation_Input != null)
        {
            Interrogation_Input.SetTextWithoutNotify("");
            Interrogation_Input.DeactivateInputField();
        }
        ToggleIsChatting(false);
    }

    /// <summary>Gửi nội dung ô chat tới NPC đang thẩm vấn.</summary>
    public void SendInterrogationChat()
    {
        if (Interrogation_Input == null) return;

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

        _interrogationOpen = interrogationOpen;
        RefreshHiddenGroups();

        if (Interrogation_UI != null && Interrogation_UI.activeSelf != interrogationOpen)
        {
            Interrogation_UI.SetActive(interrogationOpen);
            if (!interrogationOpen && Interrogation_Input != null)
            {
                Interrogation_Input.SetTextWithoutNotify("");
                ToggleIsChatting(false);
            }
        }

        if (!interrogationOpen)
        {
            _lastCooldownSec = -1; // mở lại lần sau thì làm mới nút
            return;
        }

        UpdateInterrogationCooldownUI();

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
    }

    private bool _interrogationOpen;

    // CanvasGroup đang bị ẩn + trạng thái gốc để trả lại. Dùng chung cho cả 2 list nên group nằm trong
    // cả hai list vẫn chỉ backup 1 lần (không lưu nhầm alpha = 0).
    private readonly Dictionary<CanvasGroup, (float alpha, bool interactable, bool blocks)> _hiddenBackup
        = new Dictionary<CanvasGroup, (float, bool, bool)>();
    private readonly HashSet<CanvasGroup> _wantHidden = new HashSet<CanvasGroup>();
    private readonly List<CanvasGroup> _restoreTmp = new List<CanvasGroup>();

    /// <summary>
    /// Ẩn / hiện CanvasGroup theo màn hình đang mở:
    ///  - đang thẩm vấn → ẩn HideWhileInterrogating
    ///  - Win hoặc Fallen đang hiện → ẩn HideWhileEndScreen
    /// Hết lý do ẩn thì trả lại đúng trạng thái trước khi ẩn.
    /// </summary>
    private void RefreshHiddenGroups()
    {
        bool winOpen = Win_UI != null && Win_UI.gameObject.activeSelf;
        bool fallenOpen = Fallen_UI != null && Fallen_UI.gameObject.activeSelf;

        _wantHidden.Clear();
        if (_interrogationOpen) AddGroups(HideWhileInterrogating);
        if (winOpen || fallenOpen) AddGroups(HideWhileEndScreen);
        if (winOpen) AddGroups(HideWhileWin);
        if (fallenOpen) AddGroups(HideWhileFallen);

        // Hiện lại những group không còn lý do bị ẩn
        _restoreTmp.Clear();
        foreach (var kv in _hiddenBackup)
            if (kv.Key == null || !_wantHidden.Contains(kv.Key)) _restoreTmp.Add(kv.Key);

        foreach (CanvasGroup g in _restoreTmp)
        {
            if (g != null)
            {
                var b = _hiddenBackup[g];
                g.alpha = b.alpha;
                g.interactable = b.interactable;
                g.blocksRaycasts = b.blocks;
            }
            _hiddenBackup.Remove(g);
        }

        // Ẩn những group mới
        foreach (CanvasGroup g in _wantHidden)
        {
            if (_hiddenBackup.ContainsKey(g)) continue;
            _hiddenBackup[g] = (g.alpha, g.interactable, g.blocksRaycasts);
            g.alpha = 0f;
            g.interactable = false;
            g.blocksRaycasts = false;
        }
    }

    private void AddGroups(List<CanvasGroup> list)
    {
        foreach (CanvasGroup g in list)
            if (g != null) _wantHidden.Add(g);
    }

    private void OnDestroy()
    {
        InteractionHUD.Close();
        ResetInputFlags();
    }

    /// <summary>
    /// Gọi từ Player.Spawned() sau khi local player được spawn.
    /// </summary>
    public void InitPlayer(GameObject playerGO)
    {
        Current_Player = playerGO;
        Game.localPlayer = playerGO;

        health = Current_Player.GetComponent<HealthSystem>();
        player = Current_Player.GetComponent<Player>();
        Inventory = Current_Player.GetComponent<PlayerInventory>();

        RebuildInventory();   // dựng ngay (đã có Inventory); RebuildInventory tự gọi UpdateLoadOut
    }

    void Update()
    {
        // Chờ đến khi InitPlayer() được gọi từ Player.Spawned()
        if (player == null || health == null) return;

        InteractionHUD.Tick(this);

        float scale = Mathf.Clamp01((float)health.CurrentHealth / (float)health.MaxHealth);
        HP_Scale.localScale = new Vector3(1f - scale, 1, 1);
        HP_Txt.text = $"{health.CurrentHealth}";

        scale = Mathf.Clamp01((float)player.CurrentMana / (float)player.EffectiveMaxMana);
        MP_Scale.localScale = new Vector3(1f - scale, 1, 1);
        MP_Txt.text = $"{Mathf.FloorToInt(player.CurrentMana)}";

        scale = 0f;
        if (health.MaxArmor > 0)
        {
            scale = Mathf.Clamp01((float)health.CurrentArmor / (float)health.MaxArmor);
        }
        AP_Scale.localScale = new Vector3(1f - scale, 1, 1);
        AP_Txt.text = $"{health.CurrentArmor}";

        Cash_Txt.text = "$" + player.cash;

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
                    amount.transform.GetComponent<TextMeshProUGUI>().SetText("No Ammo");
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

            heldItem_Image.sprite = usingWP.itemRef.icon;
            heldItem_Name.SetText(usingWP.itemRef.itemName);

            RectTransform ammoScale = ItemStats_UI.transform.Find("Amount").Find("Scale").GetComponent<RectTransform>();

            TextMeshProUGUI reserve = ItemStats_UI.transform.Find("Amount").Find("Text").GetComponent<TextMeshProUGUI>();

            if (usingWP.itemRef.canShoot && !usingWP.itemRef.isConsumable)
            {
                heldItem_AmmoReserve.SetText($"{usingWP.ammo}/{usingWP.itemRef.clipSize}");
                heldItem_AmmoScale.localScale = new Vector3(Mathf.Lerp(heldItem_AmmoScale.localScale.x, (float)usingWP.ammo / (float)usingWP.itemRef.clipSize, Time.deltaTime * 10), 1f, 1f);
            }
            else
            {
                heldItem_AmmoScale.localScale = new Vector3(1f, 1f, 1f);
                heldItem_AmmoReserve.SetText("N/A");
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
            // Cả đội gục / thua → màn Game Over (vote restart) thay cho màn Fallen
            Fallen_UI.gameObject.SetActive(player.fallen && !GameOverUI.IsShown);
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
            // Vũ khí tấn công: giữ chuột được; item dùng / đặt (consumable, building, can xăng): mỗi click 1 lần
            bool mouse = usingWP.itemRef.IsClickUse ? Input.GetMouseButtonDown(0) : Input.GetMouseButton(0);
            if (mouse && !handsEmpty && !AttackBlocker.IsAttackBlocked() && !Iventory_UI.activeSelf && !Admin_UI.activeSelf && !Shop_UI.gameObject.activeSelf && !Pause_UI.gameObject.activeSelf)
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
            if (Input.GetKeyDown(KeyCode.Tab))
            {
                ToggleEmptyHand();
            }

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
                if (inInventory || inShop) EscHandledFrame = Time.frameCount;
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
            GameObject newChat = null;
            if (playerName == LobbyNetworkManager.LocalPlayerNickName)
            {
                newChat = Instantiate(ChatText_Other, Chats.transform);
            }
            else if (playerName == "")
            {
                newChat = Instantiate(ChatText_Notif, Chats.transform);
            }
            else
            {
                newChat = Instantiate(ChatText_Me, Chats.transform);
            }

            TextMeshProUGUI textMeshProUGUI = newChat.GetComponent<TextMeshProUGUI>();

            textMeshProUGUI.SetText(playerName + ": " + chat);
            newChat.transform.SetAsLastSibling();
            newChat.SetActive(true);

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
                itemButton.Init(new ItemInstance(trade.item), trade.item, trade.cost);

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
            SelectedShopItem.ItemData = null;
            Shop_UI.gameObject.GetComponent<CanvasGroupControl>().Close();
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
        RefreshHiddenGroups();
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

        foreach (ItemInstanceButton itemButton in Storage.transform.GetComponentsInChildren<ItemInstanceButton>(true))
        {
            if (itemButton == null) continue;
            try
            {
                itemButton.UpdateUI();
            }
            catch
            {
            }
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

    /// <summary>Yêu cầu cập nhật inventory: chỉ đánh dấu, dựng lại 1 lần ở cuối frame (LateUpdate).</summary>
    public void UpdateInventory()
    {
        _inventoryDirty = true;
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

    // ===================== Inventory view (dựng lại theo dirty-flag, map theo ItemInstance) =====================
    // Trước đây: mỗi nơi (nhặt, drop, sync ammo, bán, mặc đồ...) gọi LoadInventory() ngay lập tức, có khi nhiều lần trong 1 frame,
    // và nút được ghép theo VỊ TRÍ (Storage.GetChild(index) <-> Items[index]) nên rất dễ lệch / dùng nhầm nút sắp bị Destroy.
    // Bây giờ: mọi yêu cầu chỉ đánh dấu dirty; cuối frame (LateUpdate) dựng lại đúng 1 lần, mỗi ItemInstance có đúng 1 nút (Dictionary).
    private bool _inventoryDirty;
    private readonly Dictionary<ItemInstance, ItemInstanceButton> _inventoryButtons = new Dictionary<ItemInstance, ItemInstanceButton>();
    private readonly List<ItemInstance> _visibleItems = new List<ItemInstance>();
    private readonly HashSet<ItemInstance> _visibleSet = new HashSet<ItemInstance>();
    private readonly List<ItemInstance> _staleItems = new List<ItemInstance>();
    private readonly HashSet<ItemInstanceButton> _trackedButtons = new HashSet<ItemInstanceButton>();
    private readonly Queue<ItemInstanceButton> _freeButtons = new Queue<ItemInstanceButton>();

    void LateUpdate()
    {
        if (_inventoryDirty) RebuildInventory();

        // Esc thoát thẩm vấn. Để ở LateUpdate: PauseMenu.Update (cùng frame) còn thấy InterrogationOpen = true nên không mở menu tạm dừng
        if (InteractionHUD.InterrogationOpen && Input.GetKeyDown(KeyCode.Escape)) ExitInterrogation();

        // Win / Fallen bật tắt ở nhiều chỗ khác nhau → kiểm tra mỗi frame (rẻ: chỉ so sánh bool)
        RefreshHiddenGroups();
    }

    /// <summary>Item nào được hiển thị trong inventory.</summary>
    private static bool ShouldShowInInventory(ItemInstance item)
    {
        if (item == null || item.itemRef == null) return false;
        // Vũ khí hỏng (độ bền = 0) vẫn nằm trong inventory/tay cho tới khi sửa, và item đang trang bị luôn phải thấy được
        // (trước đây chỉ lọc amount > 0 nên vũ khí hết độ bền đang cầm bị ẩn khỏi inventory)
        return item.amount > 0 || item.IsBroken || item.holder != null;
    }

    private void ReleaseInventoryButton(ItemInstance item)
    {
        if (item != null && _inventoryButtons.TryGetValue(item, out ItemInstanceButton btn))
        {
            _inventoryButtons.Remove(item);
            if (btn != null)
            {
                btn.gameObject.SetActive(false);
                Destroy(btn.gameObject);
            }
        }
        if (item != null) item.storage = null;
    }

    private ItemInstanceButton CreateInventoryButton()
    {
        Transform t = Instantiate(Button.transform, Storage.transform, false);
        return t.GetComponent<ItemInstanceButton>();
    }

    void RebuildInventory()
    {
        _inventoryDirty = false;

        // Chưa InitPlayer() xong thì Storage/Inventory chưa có
        if (Storage == null || Inventory == null) return;

        List<ItemInstance> items = Inventory.Items;

        _visibleItems.Clear();
        _visibleSet.Clear();
        for (int i = 0; i < items.Count; i++)
        {
            if (ShouldShowInInventory(items[i]))
            {
                _visibleItems.Add(items[i]);
                _visibleSet.Add(items[i]);
            }
        }

        // 1) Gỡ nút của item không còn hiển thị (đã xoá / drop / bán...)
        _staleItems.Clear();
        foreach (KeyValuePair<ItemInstance, ItemInstanceButton> kv in _inventoryButtons)
        {
            if (kv.Value == null || !_visibleSet.Contains(kv.Key)) _staleItems.Add(kv.Key);
        }
        foreach (ItemInstance stale in _staleItems) ReleaseInventoryButton(stale);

        // 2) Nút có sẵn trong Storage mà chưa gắn với item nào (đặt sẵn trong scene) → tái sử dụng
        _trackedButtons.Clear();
        foreach (ItemInstanceButton tracked in _inventoryButtons.Values) _trackedButtons.Add(tracked);
        _freeButtons.Clear();
        foreach (Transform child in Storage.transform)
        {
            ItemInstanceButton orphan = child.GetComponent<ItemInstanceButton>();
            if (orphan != null && !_trackedButtons.Contains(orphan)) _freeButtons.Enqueue(orphan);
        }

        // 3) Tạo / cập nhật nút theo đúng thứ tự của Items. Lỗi ở 1 item không được ảnh hưởng các item khác.
        for (int i = 0; i < _visibleItems.Count; i++)
        {
            ItemInstance item = _visibleItems[i];
            try
            {
                if (!_inventoryButtons.TryGetValue(item, out ItemInstanceButton btn) || btn == null)
                {
                    btn = _freeButtons.Count > 0 ? _freeButtons.Dequeue() : CreateInventoryButton();
                    _inventoryButtons[item] = btn;
                }

                item.storage = btn.transform;
                btn.Init(item, item.itemRef, 0);
                btn.gameObject.SetActive(true);
                btn.transform.SetSiblingIndex(i);
            }
            catch (System.Exception e)
            {
                Debug.LogError("[PlayerUI] RebuildInventory lỗi ở item #" + i + " (" + (item.itemRef != null ? item.itemRef.itemName : "null") + "): " + e);
            }
        }

        // 4) Nút thừa không dùng tới
        while (_freeButtons.Count > 0)
        {
            ItemInstanceButton extra = _freeButtons.Dequeue();
            if (extra == null) continue;
            extra.gameObject.SetActive(false);
            Destroy(extra.gameObject);
        }

        // 5) Item đang chọn đã bị xoá khỏi inventory
        if (SelectedItem.ItemData != null && !items.Contains(SelectedItem.ItemData)) SelectedItem.ItemData = null;

        UpdateLoadOut();
    }

    /// <summary>Tab: bật/tắt tay không. Bật → cầm Empty Hand và không thể tấn công; tắt → cầm lại vũ khí trong loadout.</summary>
    public void ToggleEmptyHand()
    {
        if (player != null && player.fallen) return;
        handsEmpty = !handsEmpty;
        UpdateWP();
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
                if (usingWP != wp.item) PlayerUI.Instance.audio_equip.Play();   // chỉ phát khi thật sự đổi vũ khí
                usingWP = wp.item;
                wp_loadout.transform.GetComponent<UnityEngine.UI.Image>().sprite = wp.item.itemRef.icon;
                wp_loadout.SetActive(true);
            }
            else
            {
                usingWP = null;
                wp_loadout.SetActive(false);
            }

            // Chỉ báo Holding khi thực sự khác (trước đây mỗi lần inventory refresh đều gửi RPC + phát tiếng)
            // Tay không (Tab): loadout vẫn giữ nguyên, chỉ item đang cầm thật sự là null
            ItemInstance effective = handsEmpty ? null : usingWP;
            if (Inventory.holdingItem != effective) Inventory.Holding(effective);

            if (wp_loadout != null)
            {
                var img = wp_loadout.GetComponent<UnityEngine.UI.Image>();
                if (img != null) { Color c = img.color; c.a = handsEmpty ? 0.35f : 1f; img.color = c; }   // mờ = đang tay không
            }
        }
        catch (System.Exception e)
        {
            Debug.LogError("[PlayerUI] UpdateWP lỗi (useMainWP=" + useMainWP + "): " + e);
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