using Fusion;
using Fusion.Sockets;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public class LobbyNetworkManager : MonoBehaviour, INetworkRunnerCallbacks
{
    [SerializeField] public TMP_InputField playerNameInput;
    [SerializeField] public TMP_InputField roomNameInput;
    [SerializeField] public RoomEntryUI _roomEntryUIPrefab;
    [SerializeField] public Transform _roomListParent;
    [SerializeField] public RoomEntryUI _playerEntryUIPrefab;
    [SerializeField] public Transform _playerListParent;
    [SerializeField] public TMP_Text _currentLocationText;
    [SerializeField] public GameObject _roomListWindow;
    [SerializeField] public GameObject _playerListWindow;
    [SerializeField] public GameObject _createRoomWindow;
    [SerializeField] public GameObject LobbyPanel;
    [SerializeField] public GameObject RoomPanel;

    [SerializeField] public TMP_Text statusText;
    [SerializeField] public Button _leaveRoomBtn;
    [SerializeField] public Button _startGameBtn;

    [SerializeField] private NetworkObject _playerRegistryPrefab;

    [Header("Solo Class Select Containter")]
    [SerializeField] public Transform soloClassContainer;
    [SerializeField] public Button _startSoloBtn;

    [Header("Loading Lobby")]
    [SerializeField] public Animator loadingScreen;

    private readonly List<RoomEntryUI> _roomList = new List<RoomEntryUI>();
    private readonly List<RoomEntryUI> _playerList = new List<RoomEntryUI>();

    public static Dictionary<PlayerRef, string> PlayerNickNames = new Dictionary<PlayerRef, string>();
    public static Dictionary<PlayerRef, int> PlayerAvatars = new Dictionary<PlayerRef, int>();

    public static string LocalPlayerNickName => _pendingNickName ?? "Player";
    private static string _pendingNickName;

    private NetworkRunner _runner;
    private NetworkSceneManagerDefault _sceneManager;
    private bool _inRoom = false;
    private bool _isTransitioning = false;
    private bool _isSoloPanel = false; // true: entry được tạo trong soloClassContainer
    private bool _isStartingSolo = false;

    // Chờ màn hình loading che kín rồi mới làm việc nặng
    private const int SCENE_LOAD_DELAY_MS = 1000;

    private void Initialize()
    {
        Debug.Log("[Lobby] Initialize()");
        if (_leaveRoomBtn != null) _leaveRoomBtn.interactable = false;
        if (_startGameBtn != null) _startGameBtn.interactable = false;
        if (_startSoloBtn != null) _startSoloBtn.interactable = false;
        ShowWindow(true);
    }

    private void OnEnable()
    {
        PlayerRegistry.Changed += UpdatePlayerList;
        HostMigrationManager.Migrated += OnHostMigrated;
    }

    private void OnDisable()
    {
        PlayerRegistry.Changed -= UpdatePlayerList;
        HostMigrationManager.Migrated -= OnHostMigrated;
    }

    // HostMigrationManager đã dựng runner mới: bám lại để lobby tiếp tục chạy
    private void OnHostMigrated(NetworkRunner newRunner)
    {
        if (this == null || newRunner == null) return;

        _runner = newRunner;
        _runner.AddCallbacks(this);
        _sceneManager = newRunner.GetComponent<NetworkSceneManagerDefault>();
        _inRoom = true;
        _isTransitioning = false;

        if (_leaveRoomBtn != null) _leaveRoomBtn.interactable = true;
        if (_startGameBtn != null) _startGameBtn.interactable = _runner.IsServer;
        UpdatePlayerList();
        Debug.Log("[Lobby] Rebound to migrated runner. IsServer=" + _runner.IsServer);
    }

    private void OnDestroy()
    {
        if (_runner != null) _runner.RemoveCallbacks(this);
    }

    private void Start()
    {
        Debug.Log("[Lobby] Start() on object: " + gameObject.name);
        Initialize();
        PlayerEntryUI.LoadClasses(); // tải sẵn để lúc mở panel không phải đọc asset
        _ = Connect();
    }

    private async Task PrepareRunnerAsync(bool provideInput)
    {
        Debug.Log($"[Runner] PrepareRunnerAsync(provideInput={provideInput}) start.");

        // Shutdown và destroy runner + GameObject cũ
        if (_runner != null)
        {
            var oldRunner = _runner;
            _runner = null;
            oldRunner.RemoveCallbacks(this);

            if (!oldRunner.IsShutdown)
            {
                Debug.Log("[Runner] Shutting down old runner...");
                await oldRunner.Shutdown();
                Debug.Log("[Runner] Old runner shutdown complete.");
            }

            // Destroy cả GameObject chứa runner cũ (không phải gameObject của Lobby)
            if (oldRunner != null)
            {
                Debug.Log("[Runner] Destroying old runner GameObject.");
                Destroy(oldRunner.gameObject);
            }

            await Task.Yield();
        }

        if (this == null) return;

        // Tạo GameObject mới, độc lập với LobbyNetworkManager
        var runnerGO = new GameObject("NetworkRunner");
        DontDestroyOnLoad(runnerGO);

        _sceneManager = runnerGO.AddComponent<NetworkSceneManagerDefault>();
        _runner = runnerGO.AddComponent<NetworkRunner>();
        _runner.ProvideInput = provideInput;
        _runner.AddCallbacks(this);
        HostMigrationManager.Attach(_runner);

        Debug.Log($"[Runner] Created new NetworkRunner on separate GameObject (ProvideInput={provideInput}).");
    }

    private async Task Connect()
    {
        if (_isTransitioning)
        {
            Debug.LogWarning("[Lobby] Connect() skipped because _isTransitioning is true.");
            return;
        }

        _isTransitioning = true;
        Debug.Log("[Lobby] Connecting to session lobby...");

        try
        {
            await PrepareRunnerAsync(provideInput: false);
            if (_runner == null || this == null) return;

            var result = await _runner.JoinSessionLobby(SessionLobby.ClientServer);
            if (this == null) return;

            if (result.Ok)
            {
                Debug.Log("[Lobby] Joined SessionLobby.ClientServer successfully.");
            }
            else
            {
                if (statusText != null)
                    statusText.text = "Lobby connection failed: " + result.ShutdownReason;
                Debug.LogError("[Lobby] Fusion JoinSessionLobby failed: " + result.ShutdownReason);
            }
        }
        finally
        {
            _isTransitioning = false;
        }
    }

    public void OnConnectedToServer(NetworkRunner runner)
    {
        Debug.Log("[Callback] OnConnectedToServer");
        if (statusText != null)
            statusText.text = "Connected to master server";
    }

    public void OnSessionListUpdated(NetworkRunner runner, List<SessionInfo> sessionList)
    {
        Debug.Log($"[Callback] OnSessionListUpdated: received {sessionList.Count} sessions.");
        UpdateRoomList(sessionList);
        if (_currentLocationText != null) _currentLocationText.text = "Rooms";
        if (statusText != null && !_inRoom) statusText.text = "Lobby";
    }

    public void OnPlayerJoined(NetworkRunner runner, PlayerRef player)
    {
        Debug.Log($"[Callback] OnPlayerJoined: player={player}, isLocal={player == runner.LocalPlayer}, _inRoom={_inRoom}");

        if (_inRoom)
            UpdatePlayerList();
    }

    public void OnPlayerLeft(NetworkRunner runner, PlayerRef player)
    {
        Debug.Log($"[Callback] OnPlayerLeft: player={player}, _inRoom={_inRoom}");
        PlayerNickNames.Remove(player);
        PlayerAvatars.Remove(player);
        if (_inRoom)
            UpdatePlayerList();
    }

    public void OnDisconnectedFromServer(NetworkRunner runner, NetDisconnectReason reason)
    {
        Debug.LogWarning("[Callback] OnDisconnectedFromServer: " + reason);
    }

    public void OnShutdown(NetworkRunner runner, ShutdownReason shutdownReason)
    {
        Debug.Log($"[Callback] OnShutdown: reason={shutdownReason}, _isTransitioning={_isTransitioning}");
        // Host migration: HostMigrationManager lo việc dựng runner mới, không reset UI
        if (shutdownReason == ShutdownReason.HostMigration) return;
        if (_isTransitioning || this == null) return;

        // Panel solo không phụ thuộc mạng: lobby rớt thì vẫn giữ nguyên
        if (_isSoloPanel && !_inRoom) return;

        // Chỉ reset trạng thái UI.
        _inRoom = false;
        _isSoloPanel = false;
        if (_startSoloBtn != null) _startSoloBtn.interactable = false;

        if (statusText != null) statusText.text = "Lobby";
        if (_currentLocationText != null) _currentLocationText.text = "Rooms";
        if (_leaveRoomBtn != null) _leaveRoomBtn.interactable = false;
        if (_startGameBtn != null) _startGameBtn.interactable = false;

        ShowWindow(true);
        UpdatePlayerList();
    }

    public void OnSceneLoadDone(NetworkRunner runner)
    {
        Debug.Log("[Callback] OnSceneLoadDone");
    }

    public void OnSceneLoadStart(NetworkRunner runner)
    {
        Debug.Log("[Callback] OnSceneLoadStart");
    }

    public void OnObjectExitAOI(NetworkRunner runner, NetworkObject obj, PlayerRef player) { }
    public void OnObjectEnterAOI(NetworkRunner runner, NetworkObject obj, PlayerRef player) { }
    public void OnInput(NetworkRunner runner, NetworkInput input) { }
    public void OnInputMissing(NetworkRunner runner, PlayerRef player, NetworkInput input) { }
    public void OnConnectRequest(NetworkRunner runner, NetworkRunnerCallbackArgs.ConnectRequest request, byte[] token) { }
    public void OnConnectFailed(NetworkRunner runner, NetAddress remoteAddress, NetConnectFailedReason reason)
    {
        Debug.LogError($"[Callback] OnConnectFailed: address={remoteAddress}, reason={reason}");
    }
    public void OnReliableDataReceived(NetworkRunner runner, PlayerRef player, ReliableKey key, ReadOnlySpan<byte> data) { }
    public void OnReliableDataProgress(NetworkRunner runner, PlayerRef player, ReliableKey key, float progress) { }

    // Host migration do HostMigrationManager xử lý (dùng chung cho lobby + scene Game)
    public void OnHostMigration(NetworkRunner runner, HostMigrationToken hostMigrationToken) { }

    public void OnCustomAuthenticationResponse(NetworkRunner runner, Dictionary<string, object> data) { }

    private void UpdateRoomList(List<SessionInfo> list)
    {
        for (int i = 0; i < _roomList.Count; i++)
        {
            if (_roomList[i] != null) Destroy(_roomList[i].gameObject);
        }
        _roomList.Clear();

        int visibleCount = 0;
        for (int i = 0; i < list.Count; i++)
        {
            if (list[i].PlayerCount == 0 || !list[i].IsVisible || !list[i].IsOpen) continue;
            RoomEntryUI newRoomEntry = Instantiate(_roomEntryUIPrefab, _roomListParent);
            newRoomEntry.LobbyNetworkParent = this;
            newRoomEntry.setName(list[i].Name);
            newRoomEntry.SetPlayerCount(list[i].PlayerCount);
            _roomList.Add(newRoomEntry);
            visibleCount++;
        }

        Debug.Log($"[Lobby] UpdateRoomList: displayed {visibleCount}/{list.Count} rooms.");
    }

    private void ClearPlayerList()
    {
        for (int i = 0; i < _playerList.Count; i++)
        {
            if (_playerList[i] != null) Destroy(_playerList[i].gameObject);
        }
        _playerList.Clear();
    }

    private PlayerEntryUI CreatePlayerEntry(Transform parent, string nick)
    {
        RoomEntryUI newPlayerEntry = Instantiate(_playerEntryUIPrefab, parent, false);
        newPlayerEntry.transform.SetAsLastSibling();
        newPlayerEntry.setName(nick);
        newPlayerEntry.gameObject.name = nick;
        _playerList.Add(newPlayerEntry);
        return newPlayerEntry.GetComponent<PlayerEntryUI>();
    }

    private void UpdatePlayerList()
    {
        ClearPlayerList();

        if (_runner == null || !_inRoom)
        {
            Debug.Log("[Room] UpdatePlayerList skipped (_runner null or not in room).");
            return;
        }

        var activeList = _runner.ActivePlayers.Distinct().ToList();
        var orderedPlayers = new List<PlayerRef>(activeList.Count);

        // 1. Host luôn ở vị trí đầu tiên
        PlayerRef hostRef = activeList.FirstOrDefault(p => p.IsMasterClient);
        if (hostRef != PlayerRef.None)
        {
            orderedPlayers.Add(hostRef);
        }

        var remaining = activeList.Where(p => p != hostRef).ToList();

        // 2. Nếu máy hiện tại là Client (không phải Host), đưa mình lên vị trí thứ 2
        PlayerRef localRef = _runner.LocalPlayer;
        if (localRef != PlayerRef.None && localRef != hostRef && remaining.Contains(localRef))
        {
            orderedPlayers.Add(localRef);
            remaining.Remove(localRef);
        }

        // 3. Các người chơi khác còn lại (không cần sắp xếp thêm)
        orderedPlayers.AddRange(remaining);

        // Solo chỉ có 1 người, vẽ vào panel solo; còn lại vẽ vào danh sách phòng
        Transform entryParent = _isSoloPanel ? soloClassContainer : _playerListParent;

        int count = 0;
        foreach (PlayerRef playerRef in orderedPlayers)
        {
            string nick = "Connecting...";
            int classIndex = 0;
            if (PlayerRegistry.Instance != null && PlayerRegistry.Instance.TryGet(playerRef, out var data))
            {
                nick = data.Nick.ToString();
                classIndex = data.ClassIndex;
            }

            PlayerEntryUI entryUI = CreatePlayerEntry(entryParent, nick);
            if (entryUI != null) entryUI.SetPlayerInfo(playerRef, _runner, classIndex);

            count++;
        }

        Debug.Log($"[Room] UpdatePlayerList: displayed {count} active players.");
    }

    private void ShowWindow(bool isRoomList)
    {
        Debug.Log($"[UI] ShowWindow(isRoomList={isRoomList})");
        if (LobbyPanel != null) LobbyPanel.SetActive(isRoomList);
        if (RoomPanel != null) RoomPanel.SetActive(!isRoomList);
    }

    private string ResolveNickName(string fallbackPrefix)
    {
        return string.IsNullOrWhiteSpace(playerNameInput != null ? playerNameInput.text : null)
            ? fallbackPrefix
            : playerNameInput.text.Trim();
    }

    private int GetBuildIndexBySceneName(string sceneName)
    {
        int count = SceneManager.sceneCountInBuildSettings;
        for (int i = 0; i < count; i++)
        {
            string path = SceneUtility.GetScenePathByBuildIndex(i);
            if (Path.GetFileNameWithoutExtension(path) == sceneName)
                return i;
        }
        return -1;
    }

    public async void JoinRoom(string roomName)
    {
        loadingScreen.SetBool("Loading", true);

        Debug.Log($"[Action] JoinRoom('{roomName}'), _isTransitioning={_isTransitioning}");
        if (_isTransitioning || string.IsNullOrEmpty(roomName)) return;
        _isTransitioning = true;
        CloseSoloPanel();

        try
        {
            _pendingNickName = ResolveNickName("Player " + UnityEngine.Random.Range(0, 5000));
            await PrepareRunnerAsync(provideInput: true);
            if (_runner == null || this == null) return;

            var result = await _runner.StartGame(new StartGameArgs
            {
                GameMode = GameMode.Client,
                SessionName = roomName,
                SceneManager = _sceneManager
            });

            if (this == null) return;

            if (result.Ok)
            {
                _inRoom = true;
                Debug.Log($"[Room] Joined room '{_runner.SessionInfo.Name}' as local player {_runner.LocalPlayer}.");
                if (statusText != null) statusText.text = "Joined " + _runner.SessionInfo.Name;
                if (_currentLocationText != null) _currentLocationText.text = _runner.SessionInfo.Name;
                if (_leaveRoomBtn != null) _leaveRoomBtn.interactable = true;
                if (_startGameBtn != null) _startGameBtn.interactable = _runner.IsServer;

                ShowWindow(false);
                UpdatePlayerList();
            }
            else
            {
                Debug.LogError("[Room] JoinRoom failed: " + result.ShutdownReason);
                _isTransitioning = false;
                await Connect();
            }
        }
        finally
        {
            _isTransitioning = false;
        }

        loadingScreen.SetBool("Loading", false);
    }

    // ── Solo / Offline ───────────────────────────────────────────────────────

    // Gắn vào nút "Solo": chỉ tạo UI, chưa đụng tới mạng nên animation không bị khựng
    public void PlayOffline()
    {
        Debug.Log("[Action] PlayOffline()");
        if (_isStartingSolo || _inRoom) return;

        _isSoloPanel = true;
        ShowSoloEntry();
    }

    private void ShowSoloEntry()
    {
        ClearPlayerList();

        PlayerEntryUI entryUI = CreatePlayerEntry(soloClassContainer, ResolveNickName("Player"));
        if (entryUI != null) entryUI.SetOfflineInfo();

        if (_startSoloBtn != null) _startSoloBtn.interactable = true;
    }

    private void CloseSoloPanel()
    {
        if (!_isSoloPanel) return;

        _isSoloPanel = false;
        ClearPlayerList();
        if (_startSoloBtn != null) _startSoloBtn.interactable = false;
    }

    // Gắn vào nút "Start" của solo panel
    public async void OnStartGameOfflinePressed()
    {
        Debug.Log($"[Action] OnStartGameOfflinePressed(), _isTransitioning={_isTransitioning}");
        if (!_isSoloPanel || _isStartingSolo) return;

        _isStartingSolo = true;
        if (_startSoloBtn != null) _startSoloBtn.interactable = false;

        // Có thể lobby đang kết nối dở: chờ xong rồi mới chuyển
        while (_isTransitioning)
        {
            await Task.Yield();
            if (this == null) return;
        }

        _isTransitioning = true;
        bool ok = false;

        try
        {
            _pendingNickName = ResolveNickName("Player");

            await Task.Delay(SCENE_LOAD_DELAY_MS);
            if (this == null) return;

            ok = await StartSingleAsync();
            if (ok) LoadGameScene();
        }
        finally
        {
            _isTransitioning = false;
            _isStartingSolo = false;
        }

        // Thất bại: kết nối lại lobby và cho bấm lại
        if (!ok && this != null)
        {
            await Connect();
            if (this != null && _isSoloPanel) ShowSoloEntry();
        }
    }

    // Dùng chung cho Start solo và trường hợp phòng chỉ có 1 người
    private async Task<bool> StartSingleAsync()
    {
        _inRoom = false;
        PlayerNickNames.Clear();
        PlayerAvatars.Clear();

        await PrepareRunnerAsync(provideInput: true);
        if (_runner == null || this == null) return false;

        var result = await _runner.StartGame(new StartGameArgs
        {
            GameMode = GameMode.Single,
            SceneManager = _sceneManager
        });

        if (this == null) return false;

        if (!result.Ok)
        {
            Debug.LogError("[Offline] Start failed: " + result.ShutdownReason);
            return false;
        }

        _inRoom = true;
        _runner.Spawn(_playerRegistryPrefab); // đọc nick + class đã chọn trên panel
        return true;
    }

    private void LoadGameScene()
    {
        if (_runner == null || _runner.IsShutdown) return;

        int buildIndex = GetBuildIndexBySceneName("Game");
        if (buildIndex < 0)
        {
            Debug.LogError("[Room] Scene 'Game' not found in Build Settings.");
            return;
        }

        Debug.Log($"[Room] Loading scene 'Game' (buildIndex={buildIndex}).");
        _runner.LoadScene(SceneRef.FromIndex(buildIndex));
    }

    // ── Multiplayer ──────────────────────────────────────────────────────────

    public async void CreateRoom()
    {
        loadingScreen.SetBool("Loading", true);

        string rawName = roomNameInput != null ? roomNameInput.text : null;
        Debug.Log($"[Action] CreateRoom(), input='{rawName}', _isTransitioning={_isTransitioning}");

        if (_isTransitioning) return;
        if (string.IsNullOrWhiteSpace(rawName))
        {
            Debug.LogWarning("[Room] CreateRoom aborted: room name is empty.");
            loadingScreen.SetBool("Loading", false);

            return;
        }
        
        _isTransitioning = true;
        CloseSoloPanel();
        try
        {
            _pendingNickName = ResolveNickName("Player " + UnityEngine.Random.Range(0, 5000));
            await PrepareRunnerAsync(provideInput: true);
            if (_runner == null || this == null) return;

            string targetSessionName = "Room " + rawName.Trim();
            Debug.Log($"[Room] Starting Host session '{targetSessionName}'...");

            var result = await _runner.StartGame(new StartGameArgs
            {
                GameMode = GameMode.Host,
                SessionName = targetSessionName,
                PlayerCount = 4,
                SceneManager = _sceneManager
            });

            if (this == null) return;

            if (result.Ok)
            {
                _inRoom = true;
                _runner.Spawn(_playerRegistryPrefab);

                Debug.Log($"[Room] Created and joined '{_runner.SessionInfo.Name}' as Host.");
                if (statusText != null) statusText.text = "Joined " + _runner.SessionInfo.Name;
                if (_currentLocationText != null) _currentLocationText.text = _runner.SessionInfo.Name;
                if (_leaveRoomBtn != null) _leaveRoomBtn.interactable = true;
                if (_startGameBtn != null) _startGameBtn.interactable = true;

                ShowWindow(false);
                UpdatePlayerList();
            }
            else
            {
                Debug.LogError("[Room] CreateRoom failed: " + result.ShutdownReason);
                _isTransitioning = false;
                await Connect();
            }
        }
        finally
        {
            _isTransitioning = false;
        }

        loadingScreen.SetBool("Loading", false);
    }

    public async void LeaveRoom()
    {
        Debug.Log($"[Action] LeaveRoom(), _isTransitioning={_isTransitioning}");

        // Thoát panel solo: chỉ dọn UI, không cần kết nối lại lobby
        if (_isSoloPanel && !_inRoom && !_isStartingSolo)
        {
            CloseSoloPanel();
            return;
        }

        if (_isTransitioning) return;
        _isTransitioning = true;

        try
        {
            _inRoom = false;
            // Clear dict khi thực sự thoát phòng
            PlayerNickNames.Clear();
            PlayerAvatars.Clear();

            UpdatePlayerList(); // xóa entry (cả room lẫn solo)
            _isSoloPanel = false;
            if (_startSoloBtn != null) _startSoloBtn.interactable = false;
            if (_leaveRoomBtn != null) _leaveRoomBtn.interactable = false;
            if (_startGameBtn != null) _startGameBtn.interactable = false;
            ShowWindow(true);

            await PrepareRunnerAsync(provideInput: false);
            if (_runner == null || this == null) return;

            Debug.Log("[Room] Rejoining session lobby after leaving room...");
            if (statusText != null) statusText.text = "Connecting to lobby...";
            await _runner.JoinSessionLobby(SessionLobby.ClientServer);
        }
        finally
        {
            _isTransitioning = false;
        }
    }

    /// <summary>Bật loading screen (animator loadingScreen, bool "Loading"). Chạy trên mọi máy khi host bấm Start.</summary>
    public void ShowStartGameLoading()
    {
        if (loadingScreen != null) loadingScreen.SetBool("Loading", true);
    }

    public async void OnStartGamePressed()
    {
        Debug.Log($"[Action] OnStartGamePressed(), _runner={(_runner != null)}, IsServer={(_runner != null && _runner.IsServer)}");
        if (_isTransitioning || !_inRoom || _runner == null || !_runner.IsServer) return;

        _isTransitioning = true;
        if (_startGameBtn != null) _startGameBtn.interactable = false;

        try
        {
            // Đóng phòng trước rồi mới đếm, để không ai vào thêm giữa chừng

            // Host + mọi client cùng hiện loading (qua PlayerRegistry vì class này không phải NetworkBehaviour)
            ShowStartGameLoading();
            if (PlayerRegistry.Instance != null) PlayerRegistry.Instance.BroadcastStartGameLoading();

            _runner.SessionInfo.IsOpen = false;
            _runner.SessionInfo.IsVisible = false;

            await Task.Delay(SCENE_LOAD_DELAY_MS);
            if (this == null || _runner == null || _runner.IsShutdown) return;

            // Chỉ có host: tắt session online và chạy solo (giữ nguyên nick + class)
            if (_runner.ActivePlayers.Count() <= 1)
            {
                Debug.Log("[Room] Only 1 player, switching to Single mode.");
                if (!await StartSingleAsync())
                {
                    if (loadingScreen != null) loadingScreen.SetBool("Loading", false);
                    return;
                }
            }

            LoadGameScene();
        }
        finally
        {
            _isTransitioning = false;
            // Chuyển sang solo thất bại: quay về lobby
            if (this != null && !_inRoom) LeaveRoom();
        }
    }

    public void OnPressBackMenu()
    {
        Debug.Log("[Action] OnPressBackMenu() -> loading 'Start'.");
        SceneManager.LoadScene("Menu");
    }
}