using System.Collections.Generic;
using TMPro;
using UnityEngine;

/// <summary>
/// UI chat phòng chờ. Chỉ lo giao diện, việc gửi/nhận mạng nằm ở PlayerRegistry.
/// Gắn lên RoomPanel (object luôn bật khi đang ở trong phòng).
/// </summary>
public class MenuChat : MonoBehaviour
{
    private const int MAX_MESSAGES = 20;

    [Header("UI Chat")]
    [SerializeField] GameObject Chat_UI = null;
    [SerializeField] GameObject ChatText = null;
    [SerializeField] GameObject Chats = null;
    [SerializeField] GameObject Notification = null;
    [SerializeField] GameObject ChatTextSample = null;

    private readonly Queue<GameObject> _messages = new Queue<GameObject>();
    private TMP_InputField _input;

    void Awake()
    {
        _input = ChatText.GetComponent<TMP_InputField>();
        _input.characterLimit = PlayerRegistry.MAX_CHAT_LENGTH;
    }

    void OnEnable() => PlayerRegistry.ChatReceived += AddMessage;

    void OnDisable()
    {
        PlayerRegistry.ChatReceived -= AddMessage;
        ClearChat(); // rời phòng thì xóa lịch sử
    }

    void Update()
    {
        if (Input.GetKeyDown(KeyCode.KeypadEnter) || Input.GetKeyDown(KeyCode.Return))
        {
            Chat();
        }
    }

    // Gắn vào nút Send
    public void Chat()
    {
        string text = _input.text;
        if (string.IsNullOrWhiteSpace(text)) return;

        // Chưa vào phòng xong: giữ nguyên chữ để gửi lại sau
        if (PlayerRegistry.Instance == null) return;

        PlayerRegistry.Instance.SendChat(text);

        _input.SetTextWithoutNotify("");
        _input.ActivateInputField();
    }

    public void ToggleChatUI()
    {
        Chat_UI.SetActive(!Chat_UI.activeSelf);

        if (Chat_UI.activeSelf && Notification != null)
        {
            Notification.SetActive(false);
        }
    }

    private void AddMessage(string playerName, string chat, bool isLocal)
    {
        GameObject newChat = Instantiate(ChatTextSample, Chats.transform);
        GameObject textLabel = newChat.transform.Find("Text").gameObject;
        TextMeshProUGUI label = textLabel.GetComponent<TextMeshProUGUI>();
        label.richText = false; // không cho người chơi chèn thẻ <size>, <color>...
        label.SetText(playerName + ": " + chat);
        if (isLocal) label.color = Color.yellow;

        newChat.transform.SetAsLastSibling();
        newChat.SetActive(true);
        _messages.Enqueue(newChat);

        if (_messages.Count > MAX_MESSAGES)
        {
            Destroy(_messages.Dequeue());
        }

        if (!Chat_UI.activeSelf && Notification != null)
        {
            Notification.SetActive(true);
        }
    }

    private void ClearChat()
    {
        while (_messages.Count > 0)
        {
            GameObject message = _messages.Dequeue();
            if (message != null) Destroy(message);
        }

        if (Notification != null) Notification.SetActive(false);
    }
}