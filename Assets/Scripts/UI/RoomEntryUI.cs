using UnityEngine;
using TMPro;

public class RoomEntryUI : MonoBehaviour
{
    [SerializeField] private TMP_Text roomNameText;
    [SerializeField] private TMP_Text playerClassText;

    public LobbyNetworkManager LobbyNetworkParent;

    private string roomName;

    public void setName(string name)
    {
        roomName = name;
        roomNameText.text = name;
    }

    public void SetPlayerCount(float number)
    {
        playerClassText.text = number.ToString() + " / 4";
    }

    public void OnJoinClicked()
    {
        LobbyNetworkParent.JoinRoom(roomName);
    }
}
