using Fusion;
using UnityEngine;

/// <summary>
/// Struct gửi từ client lên server mỗi network tick.
/// </summary>
public struct PlayerNetworkInput : INetworkInput
{
    public Vector2 Movement;       // WASD
    public Vector2 MouseWorldPos;  // vị trí chuột trong world space
    public NetworkBool Dash;       // nhấn Q
    public NetworkBool Fire;       // giữ chuột trái
    public NetworkBool Reload;     // nhấn R
    public NetworkBool SwitchWP;   // nhấn F
    public NetworkBool Inventory;  // nhấn B
    public NetworkBool Interact;   // giữ E
}
