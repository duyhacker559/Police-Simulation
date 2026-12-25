using System;
using System.Collections.Generic;
using Fusion;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

// GameManager is a NetworkBehaviour so it can send RPCs and use Runner.
// A NetworkObject component must be present on the same GameObject in the scene.
public class GameManager : NetworkBehaviour
{
    public static GameManager Instance;

    public GameObject gameOverUI;

    [Header("Close transition (sau vote thua: đóng màn hình rồi mới Restart / về Menu)")]
    [Tooltip("Animator của UI đóng (fade/iris...). Trống = không có hiệu ứng, chuyển ngay")]
    [SerializeField] private Animator closeUIAnimator;
    [Tooltip("Tên Trigger trong Animator để chạy animation đóng")]
    [SerializeField] private string closeTrigger = "slow";
    [Tooltip("Thời gian chờ (giây) cho animation đóng chạy xong rồi mới Restart / về Menu")]
    [SerializeField] private float closeDelay = 2f;
    [Tooltip("Bật: tất cả Building sụp = thua (luật cũ). Tắt (mặc định): chỉ thua khi uy tín xuống ngưỡng gameOverReputation hoặc cả đội gục")]
    public bool buildingsCollapseEndsGame = false;
    public GameObject damageIndicator;
    public GameObject healIndicator;

    [Tooltip("Prefab NPC dùng chung cho mọi NpcData (phải nằm trong Network Prefab Table). Mọi NPC dùng prefab này; ngoại hình theo NpcGenderProfile.")]
    public GameObject npcPrefab;

    public static int item_Index = 0;
    public static int bossCount = 0;

    // -------------------------------------------------------------------------
    // Unity lifecycle
    // -------------------------------------------------------------------------

    void Awake()
    {
        if (Instance == null) Instance = this;
        else Destroy(gameObject);
    }

    public override void Spawned()
    {
        if (gameOverUI != null)
            gameOverUI.SetActive(false);

        // Ván mới: reset uy tín/building. Sau host migration thì giữ nguyên giá trị đã đồng bộ.
        if (!HostMigrationManager.IsResuming)
        {
            ReputationSystem.Reset();
            Building.ResetStatics();
            _gameOver = false;
        }
    }

    // -------------------------------------------------------------------------
    // Police Simulation: uy tín, thông báo, game over, spawn NPC
    // -------------------------------------------------------------------------

    private bool _gameOver;

    public void BroadcastReputation(int value, int delta, string reason)
    {
        if (Runner != null && Runner.IsServer) Rpc_SyncReputation(value, delta, reason);
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    private void Rpc_SyncReputation(int value, int delta, string reason)
    {
        if (Runner != null && Runner.IsServer) return;   // host đã tự cập nhật trong ReputationSystem.Add
        ReputationSystem.ApplyFromHost(value, delta, reason);
    }

    public void NotifyAll(string text)
    {
        if (Runner != null && Runner.IsServer) Rpc_Notify(text);
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    private void Rpc_Notify(string text) { InteractionHUD.ShowToast(text); }

    /// <summary>Host: đẩy tiến độ vụ án nhỏ xuống mọi máy cho MinorCaseHUD.</summary>
    public void SyncCaseHud(string payload)
    {
        if (Runner != null && Runner.IsServer) Rpc_CaseHud(payload);
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    private void Rpc_CaseHud(string payload) { MinorCaseHUD.Apply(payload); }

    // ── HUD vụ án lớn (MajorCaseHUD) ─────────────────────────────────────
    // RPC có giới hạn kích thước → cắt payload thành các mảnh ≤ MajorHudChunkBytes, client ghép lại rồi mới áp dụng.
    private const int MajorHudChunkBytes = 300;

    /// <summary>Host: đẩy bảng vụ án lớn xuống mọi máy cho MajorCaseHUD (payload rỗng = không có vụ án).</summary>
    public void SyncMajorHud(string payload)
    {
        if (Runner == null || !Runner.IsServer) return;

        var chunks = new System.Collections.Generic.List<string>();
        if (!string.IsNullOrEmpty(payload))
        {
            // Cắt theo số byte (kể cả giữa dòng) để một dòng dài không vượt giới hạn RPC
            int start = 0, bytes = 0;
            for (int i = 0; i < payload.Length; )
            {
                int len = char.IsSurrogatePair(payload, i) ? 2 : 1;   // không cắt đôi một ký tự
                int add = System.Text.Encoding.UTF8.GetByteCount(payload.Substring(i, len));
                if (bytes + add > MajorHudChunkBytes) { chunks.Add(payload.Substring(start, i - start)); start = i; bytes = 0; }
                bytes += add;
                i += len;
            }
            chunks.Add(payload.Substring(start));
        }
        if (chunks.Count == 0) chunks.Add("");

        for (int i = 0; i < chunks.Count; i++) Rpc_MajorHud(i, chunks.Count, chunks[i]);
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    private void Rpc_MajorHud(int part, int parts, string chunk) { MajorCaseHUD.ApplyChunk(part, parts, chunk); }

    // Host: thua khi TẤT CẢ player đều nằm gục (fallen). Revive (medkit) trước khi người cuối gục thì ván tiếp tục.
    private const float AllDownCheckInterval = 0.5f;
    private float _nextAllDownCheck;

    public override void FixedUpdateNetwork()
    {
        if (!Object.HasStateAuthority) return;
        if (_winVoteActive) { UpdateWinVote(); return; }
        if (_loseVoteActive) { UpdateLoseVote(); return; }
        if (_gameOver) return;
        if (Time.time < _nextAllDownCheck) return;
        _nextAllDownCheck = Time.time + AllDownCheckInterval;

        if (AreAllPlayersDown()) { TriggerGameOver(); return; }

        // Dự phòng: uy tín đã xuống ngưỡng thua nhưng chưa kích hoạt (đổi config, host migration, giá trị đặt trực tiếp...)
        ReputationSystem.CheckGameOver();
    }

    private static bool AreAllPlayersDown()
    {
        Player[] players = FindObjectsByType<Player>(FindObjectsSortMode.None);
        int alive = 0, total = 0;
        foreach (Player p in players)
        {
            if (p == null || p.Object == null || !p.Object.IsValid) continue;
            total++;
            if (!p.fallen) alive++;
        }
        return total > 0 && alive == 0;
    }

    public void TriggerGameOver(string message = null)
    {
        if (Runner == null || !Runner.IsServer || _gameOver || _winVoteActive) return;   // đã thắng và đang vote thì không thua nữa
        _gameOver = true;
        if (!string.IsNullOrEmpty(message)) NotifyAll(message);
        MajorCaseSystem.EndSession();
        BeginLoseVote(message);
    }

    // ── Thua: vote chơi lại (nạp lại scene Game) hay về menu ─────────────────────────────────
    private const float LoseVoteSeconds = 30f;
    private bool _loseVoteActive;
    private float _loseVoteEnd;
    private float _nextLoseSync;
    private readonly Dictionary<PlayerRef, bool> _loseVotes = new Dictionary<PlayerRef, bool>();   // true = chơi lại

    private void BeginLoseVote(string reason)
    {
        _loseVoteActive = true;
        _loseVotes.Clear();
        _loseVoteEnd = Time.time + LoseVoteSeconds;
        _nextLoseSync = 0f;
        Rpc_ShowGameOver(reason ?? "", (int)LoseVoteSeconds);
    }

    /// <summary>Máy nào cũng gọi được (nút trên màn thua): gửi phiếu của mình lên host. Đổi ý được cho tới khi vote chốt.</summary>
    public void CastLoseVote(bool restart) { Rpc_CastLoseVote(restart); }

    [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
    private void Rpc_CastLoseVote(bool restart, RpcInfo info = default)
    {
        if (!_loseVoteActive) return;
        _loseVotes[info.Source] = restart;
        _nextLoseSync = 0f;
    }

    private void UpdateLoseVote()
    {
        int total = 0, restart = 0, menu = 0;
        foreach (PlayerRef p in Runner.ActivePlayers)
        {
            total++;
            if (_loseVotes.TryGetValue(p, out bool v)) { if (v) restart++; else menu++; }
        }

        float left = _loseVoteEnd - Time.time;
        bool allVoted = total > 0 && restart + menu >= total;
        bool majorityRestart = restart * 2 > total;
        bool majorityMenu = menu * 2 > total;

        if (majorityRestart || majorityMenu || allVoted || left <= 0f || total == 0)
        {
            // Hoà / không ai vote khi hết giờ → về menu. Chỉ chơi lại khi số phiếu chơi lại nhiều hơn
            ResolveLoseVote(restart > menu);
            return;
        }

        if (Time.time >= _nextLoseSync)
        {
            _nextLoseSync = Time.time + 1f;
            Rpc_LoseVoteState(restart, menu, total, Mathf.Max(0, Mathf.CeilToInt(left)));
        }
    }

    private void ResolveLoseVote(bool restart)
    {
        _loseVoteActive = false;
        _loseVotes.Clear();
        Rpc_HideGameOver();
        StartCoroutine(CloseThenResolveLose(restart));
    }

    private System.Collections.IEnumerator CloseThenResolveLose(bool restart)
    {
        if (closeUIAnimator != null)
        {
            Rpc_PlayCloseUI();                                   // mọi máy cùng chạy animation đóng
            yield return new WaitForSeconds(closeDelay);
        }
        if (restart) RestartMatch();
        else Rpc_EndSession();
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    private void Rpc_PlayCloseUI()
    {
        if (closeUIAnimator == null || string.IsNullOrEmpty(closeTrigger)) return;
        closeUIAnimator.gameObject.SetActive(true);
        closeUIAnimator.SetTrigger(closeTrigger);
    }

    /// <summary>Host: dọn mọi object runtime (Fusion không tự huỷ khi đổi scene) rồi nạp lại scene Game cho mọi máy.
    /// GameManager mới ở scene mới sẽ tự reset uy tín / Building / ngày giờ trong Spawned.</summary>
    private void RestartMatch()
    {
        DespawnRuntimeObjects();
        Runner.LoadScene(SceneRef.FromIndex(SceneManager.GetActiveScene().buildIndex));
    }

    private void DespawnRuntimeObjects()
    {
        var targets = new List<NetworkObject>();
        void Collect<T>() where T : Component
        {
            foreach (T c in FindObjectsByType<T>(FindObjectsSortMode.None))
            {
                NetworkObject no = c != null ? c.GetComponent<NetworkObject>() : null;
                if (no != null && no.IsValid && !targets.Contains(no)) targets.Add(no);
            }
        }
        Collect<Player>(); Collect<Npc>(); Collect<Enemy>(); Collect<Vehicle>();
        Collect<ItemObject>(); Collect<Building>(); Collect<ClueObject>(); Collect<EvidenceItem>();

        foreach (NetworkObject no in targets)
        {
            try { Runner.Despawn(no); }
            catch (Exception e) { Debug.LogWarning($"[GameManager] Không despawn được '{no.name}' khi chơi lại: {e.Message}"); }
        }
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    private void Rpc_ShowGameOver(string reason, int seconds) { GameOverUI.Show(reason, seconds); }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    private void Rpc_LoseVoteState(int restart, int menu, int total, int secondsLeft) { GameOverUI.UpdateVotes(restart, menu, total, secondsLeft); }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    private void Rpc_HideGameOver() { GameOverUI.Hide(); }

    // ── Thắng: giải xong vụ án lớn → vote tiếp tục (vụ mới random) hay thôi ──────────────────
    private const float WinVoteSeconds = 45f;
    private bool _winVoteActive;
    private float _winVoteEnd;
    private float _nextVoteSync;
    private readonly Dictionary<PlayerRef, bool> _winVotes = new Dictionary<PlayerRef, bool>();   // true = tiếp tục

    /// <summary>Host (MajorCaseSystem gọi khi vụ án lớn được giải): mở màn thắng cho mọi máy và bắt đầu vote.</summary>
    public void BeginWinVote(string caseTitle, string colorHex)
    {
        if (Runner == null || !Runner.IsServer || _gameOver || _winVoteActive) return;
        _winVoteActive = true;
        _winVotes.Clear();
        _winVoteEnd = Time.time + WinVoteSeconds;
        _nextVoteSync = 0f;
        Rpc_ShowWin(caseTitle, colorHex, (int)WinVoteSeconds);
    }

    /// <summary>Máy nào cũng gọi được (nút trên màn thắng): gửi phiếu của mình lên host. Đổi ý được cho tới khi vote chốt.</summary>
    public void CastWinVote(bool continuePlaying) { Rpc_CastWinVote(continuePlaying); }

    [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
    private void Rpc_CastWinVote(bool continuePlaying, RpcInfo info = default)
    {
        if (!_winVoteActive) return;
        _winVotes[info.Source] = continuePlaying;
        _nextVoteSync = 0f;   // đẩy kết quả mới ngay
    }

    private void UpdateWinVote()
    {
        // Người đã thoát thì bỏ phiếu của họ; số cử tri = người đang trong phòng
        int total = 0, cont = 0, leave = 0;
        foreach (PlayerRef p in Runner.ActivePlayers)
        {
            total++;
            if (_winVotes.TryGetValue(p, out bool v)) { if (v) cont++; else leave++; }
        }

        float left = _winVoteEnd - Time.time;
        bool allVoted = total > 0 && cont + leave >= total;
        bool majorityContinue = cont * 2 > total;
        bool majorityLeave = leave * 2 > total;
        bool timeUp = left <= 0f;

        if (majorityContinue || majorityLeave || allVoted || timeUp || total == 0)
        {
            // Hoà / không ai vote khi hết giờ → tiếp tục. Chỉ "thôi" khi số phiếu thôi nhiều hơn
            bool goOn = leave <= cont;
            if (majorityLeave) goOn = false;
            ResolveWinVote(goOn);
            return;
        }

        if (Time.time >= _nextVoteSync)
        {
            _nextVoteSync = Time.time + 1f;
            Rpc_WinVoteState(cont, leave, total, Mathf.Max(0, Mathf.CeilToInt(left)));
        }
    }

    private void ResolveWinVote(bool continuePlaying)
    {
        _winVoteActive = false;
        _winVotes.Clear();
        Rpc_HideWin();

        if (continuePlaying)
        {
            NotifyAll("Continuing — a new major case is coming.");
            MajorCaseSystem.ContinueAfterVote();
        }
        else
        {
            MajorCaseSystem.EndSession();
            Rpc_EndSession();
        }
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    private void Rpc_ShowWin(string caseTitle, string colorHex, int seconds) { MajorCaseWinUI.Show(caseTitle, colorHex, seconds); }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    private void Rpc_WinVoteState(int cont, int leave, int total, int secondsLeft) { MajorCaseWinUI.UpdateVotes(cont, leave, total, secondsLeft); }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    private void Rpc_HideWin() { MajorCaseWinUI.Hide(); }

    /// <summary>Vote "thôi": mọi máy rời phòng và về menu (host rời sau cùng nhờ Shutdown chạy độc lập từng máy).</summary>
    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    private void Rpc_EndSession() { StartCoroutine(ShutdownAndReturnToMenu()); }

    private System.Collections.IEnumerator ShutdownAndReturnToMenu()
    {
        yield return new WaitForSeconds(0.5f);   // để RPC tới đủ mọi máy trước khi host đóng phòng
        NetworkRunner runner = Runner;
        if (runner != null)
        {
            var task = runner.Shutdown();
            while (!task.IsCompleted) yield return null;
        }
        SceneManager.LoadScene("Menu");
    }

    /// <summary>Npc vừa được SpawnNpc tạo gần nhất (host). Dùng ngay sau khi gọi SpawnNpc để lấy tham chiếu.</summary>
    public static Npc LastSpawnedNpc;

    /// <summary>Trả về true nếu Runner.Spawn thực sự tạo được NPC.</summary>
    public static bool SpawnNpc(string id, Vector3 pos, bool? criminal = null, List<string> evidenceIds = null, CriminalPackage package = null)
    {
        return Instance != null && Instance.SpawnNpcInternal(id, pos, criminal, evidenceIds, package);
    }

    // -------------------------------------------------------------------------
    // Vehicle spawning — server only
    // -------------------------------------------------------------------------

    /// <summary>Spawn xe theo tên prefab trong Resources/Add/Vehicle. Chỉ host. Trả về Vehicle đã spawn (null nếu thất bại).</summary>
    public static Vehicle SpawnVehicle(string name, Vector3 pos)
    {
        return Instance != null ? Instance.SpawnVehicleInternal(name, pos) : null;
    }

    /// <summary>Spawn xe từ prefab truyền thẳng vào (ví dụ prefab kéo thả trong Inspector của Admin). Chỉ host.</summary>
    public static Vehicle SpawnVehicle(GameObject prefab, Vector3 pos)
    {
        return Instance != null ? Instance.SpawnVehicleInternal(prefab, pos) : null;
    }

    private Vehicle SpawnVehicleInternal(string name, Vector3 pos)
    {
        GameObject prefab = Game.GetVehiclePrefab(name);
        if (prefab == null) { Debug.LogError($"[GameManager] SpawnVehicle: không có prefab xe '{name}' (phải nằm trong Resources/Add/Vehicle và có component Vehicle)."); return null; }
        return SpawnVehicleInternal(prefab, pos);
    }

    private Vehicle SpawnVehicleInternal(GameObject prefab, Vector3 pos)
    {
        if (Runner == null || !Runner.IsServer) { Debug.LogWarning("[GameManager] SpawnVehicle: chỉ host mới spawn được."); return null; }
        if (prefab == null) return null;

        if (prefab.GetComponent<NetworkObject>() == null)
        {
            Debug.LogError($"[GameManager] Prefab xe '{prefab.name}' thiếu NetworkObject!");
            return null;
        }

        NetworkObject spawned = Runner.Spawn(prefab, pos, Quaternion.identity, inputAuthority: null);
        if (spawned == null) { Debug.LogError($"[GameManager] Runner.Spawn trả về null cho xe '{prefab.name}' (prefab đã có trong Network Prefab Table chưa?)."); return null; }
        return spawned.GetComponent<Vehicle>();
    }

    private bool SpawnNpcInternal(string id, Vector3 pos, bool? criminal, List<string> evidenceIds, CriminalPackage package = null)
    {
        if (Runner == null || !Runner.IsServer) { Debug.LogWarning("[GameManager] SpawnNpc: chỉ host mới spawn được."); return false; }

        NpcData dat = Game.GetNpcData(id);
        if (dat == null) { Debug.LogError($"[GameManager] SpawnNpc: không có NpcData '{id}' (asset phải nằm trong Resources/Add/Npc)."); return false; }

        // Một prefab chung cho mọi NPC; ngoại hình do NpcGenderProfile (NpcSpawner.AssignIdentity) quyết định
        GameObject prefab = npcPrefab;

        if (prefab == null)
        {
            Debug.LogError("[GameManager] Chưa gán npcPrefab (prefab NPC dùng chung) trên GameManager.");
            return false;
        }

        if (prefab.GetComponent<NetworkObject>() == null)
        {
            Debug.LogError($"[GameManager] NPC prefab '{prefab.name}' is missing a NetworkObject component!");
            return false;
        }

        NetworkObject spawnedNpc = Runner.Spawn(
            prefab,
            pos,
            Quaternion.identity,
            inputAuthority: null,
            (runner, networkObject) =>
            {
                Npc npc = networkObject.GetComponent<Npc>();
                if (npc != null) { LastSpawnedNpc = npc; npc.InitOnSpawn(id, criminal, evidenceIds, package); }
            });

        if (spawnedNpc == null) Debug.LogError($"[GameManager] Runner.Spawn trả về null cho NPC '{id}' (prefab đã có trong Network Prefab Table chưa?).");
        return spawnedNpc != null;
    }

    // -------------------------------------------------------------------------
    // UI helpers
    // -------------------------------------------------------------------------

    public void ShowGameOver()
    {
        if (gameOverUI != null)
            gameOverUI.SetActive(true);
    }

    public void RestartGame()
    {
        PlayerPrefs.DeleteAll();
        SceneManager.LoadScene("Game");
    }

    public void ReturnToMenu()
    {
        SceneManager.LoadScene("Menu");
    }

    // -------------------------------------------------------------------------
    // Damage / heal indicators — broadcast from server to all peers
    // -------------------------------------------------------------------------

    // Called by game-play code on any peer; forwards the request to the server
    // which then fans out the visual to everyone.
    public void ShowDamage(Vector3 pos, int damage)
    {
        if (Runner == null || !Runner.IsServer) return;
        Rpc_ShowDamage(pos, damage);
    }

    public void ShowHeal(Vector3 pos, int amount)
    {
        if (Runner == null || !Runner.IsServer) return;
        Rpc_Heal(pos, amount);
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    private void Rpc_ShowDamage(Vector3 pos, int damage)
    {
        Vector3 offset = new Vector3(
            UnityEngine.Random.Range(-1f, 1f),
            UnityEngine.Random.Range(-1f, 1f),
            0f
        );
        GameObject showDamage = Instantiate(
            damageIndicator,
            pos + offset,
            Quaternion.identity,
            Game.g_projectiles.transform
        );
        showDamage.GetComponent<DamageIndicator>().damage = damage;
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    private void Rpc_Heal(Vector3 pos, int amount)
    {
        Vector3 offset = new Vector3(
            UnityEngine.Random.Range(-1f, 1f),
            UnityEngine.Random.Range(-1f, 1f),
            0f
        );
        GameObject showHeal = Instantiate(
            healIndicator,
            pos + offset,
            Quaternion.identity,
            Game.g_projectiles.transform
        );
        showHeal.GetComponent<DamageIndicator>().damage = amount;
    }

    // -------------------------------------------------------------------------
    // Local-only visuals (no network instantiation needed)
    // -------------------------------------------------------------------------

    public static void SummonAttackArea(Vector3 pos, Quaternion dir, AreaInstance data, Transform owner = null)
    {
        if (owner != null && data.owner == null) data.owner = owner;
        GameObject area = Instantiate(Game.AreaAtkSample, pos, dir, Game.g_projectiles.transform);
        AreaAttack areaAttack = area.GetComponent<AreaAttack>();
        areaAttack.Initiate(data);
        area.SetActive(true);
        areaAttack.Attack();
    }

    public static void SummonProjectile(
        GameObject player,
        Vector3 pos,
        Quaternion dir,
        ProjectileData data,
        GameObject model)
    {
        // Người bắn không tự trúng đạn của mình
        if (data.owner == null && player != null) data.owner = player.transform;

        GameObject bullet = Instantiate(model, pos, dir, Game.g_projectiles.transform);
        Projectile bullet_Projectile = bullet.GetComponent<Projectile>();
        bullet_Projectile.Initialize(data);
        bullet_Projectile.enabled = true;
    }

    // -------------------------------------------------------------------------
    // Player state helpers (local only — called on the authoritative peer)
    // -------------------------------------------------------------------------

    public static void SetHealth(GameObject target, float health)
    {
        target.GetComponent<Player>().SetHealth(health);
    }

    public static void SetMana(GameObject target, float mana)
    {
        Player player = target.GetComponent<Player>();
        player._currentMana = Mathf.Min(player.EffectiveMaxMana, mana);
    }

    // -------------------------------------------------------------------------
    // Enemy spawning — server only
    // -------------------------------------------------------------------------

    // Static overload used by DayNightCycle2D and other callers that hold a
    // reference to the singleton.
    public static void SpawnEnemy(string id, Vector3 pos)
    {
        if (Instance != null)
            Instance.SpawnEnemyInternal(id, pos);
    }

    private void SpawnEnemyInternal(string id, Vector3 pos)
    {
        if (Runner == null || !Runner.IsServer)
        {
            Debug.LogWarning("[GameManager] SpawnEnemy bị bỏ qua: chỉ host mới spawn được enemy.");
            return;
        }

        EnemyData dat = Game.GetEnemyData(id);
        if (dat == null)
        {
            Debug.LogError($"[GameManager] SpawnEnemy: không có EnemyData '{id}' (asset phải nằm trong Resources/Add/Enemy).");
            return;
        }

        GameObject prefab = Resources.Load<GameObject>(dat.path);
        if (prefab == null)
        {
            Debug.LogError($"[GameManager] Could not load enemy prefab at Resources path: {dat.path}");
            return;
        }

        if (prefab.GetComponent<NetworkObject>() == null)
        {
            Debug.LogError($"[GameManager] Enemy prefab '{prefab.name}' thiếu NetworkObject (hoặc chưa có trong Network Prefab Table).");
            return;
        }

        // Capture id for the spawn callback.
        string capturedId = id;
        Runner.Spawn(
            prefab,
            pos,
            Quaternion.identity,
            inputAuthority: null,
            (runner, networkObject) =>
            {
                Enemy enemy = networkObject.GetComponent<Enemy>();
                if (enemy != null)
                    enemy.EnemyID = capturedId;
            }
        );
    }

    public void TrySpawnEnemy(EnemyData dat, Vector3 pos)
    {
        if (dat == null) return;

        if (Runner == null || !Runner.IsServer) return;

        const float checkDistance = 6f;
        const float spawnOffset = 0.5f;

        int barrierLayer = LayerMask.NameToLayer("Barrier");
        if (barrierLayer < 0) Debug.LogWarning("[GameManager] Không có layer 'Barrier' — bỏ qua kiểm tra vật cản.");
        LayerMask obstacleMask = barrierLayer >= 0 ? (1 << barrierLayer) : 0;

        for (int angle = 0; angle < 360; angle += 10)
        {
            float rad = angle * Mathf.Deg2Rad;
            Vector2 dir = new Vector2(Mathf.Cos(rad), Mathf.Sin(rad));

            bool blocked = barrierLayer >= 0 && Physics2D.Raycast(pos, dir, checkDistance, obstacleMask).collider != null;
            if (blocked) continue;

            Vector3 pointToCheck = pos + (Vector3)(dir * (checkDistance - spawnOffset));
            pointToCheck.z = 0f;

            if (NavMesh.SamplePosition(pointToCheck, out NavMeshHit navHit, 2f, NavMesh.AllAreas))
            {
                SpawnEnemyInternal(dat.ID, navHit.position);
                return;
            }
        }

        // Không có hướng nào thông thoáng (đứng trong nhà / sát tường): spawn ở điểm NavMesh gần người chơi nhất
        if (NavMesh.SamplePosition(pos, out NavMeshHit near, 8f, NavMesh.AllAreas))
        {
            Debug.LogWarning("[GameManager] TrySpawnEnemy: mọi hướng đều bị chặn, spawn ở điểm NavMesh gần nhất.");
            SpawnEnemyInternal(dat.ID, near.position);
            return;
        }

        Debug.LogError("[GameManager] TrySpawnEnemy: không tìm được điểm NavMesh nào quanh " + pos + " (đã bake NavMesh chưa?).");
    }

    // -------------------------------------------------------------------------
    // Effect RPC — broadcast from server to all peers
    // -------------------------------------------------------------------------

    /// <summary>Máy nào cũng gọi được: host phát thẳng cho mọi máy, client gửi yêu cầu lên host rồi host phát.</summary>
    public void SummonEffect(string id, Vector3 pos)
    {
        if (Runner == null || string.IsNullOrEmpty(id)) return;
        if (Runner.IsServer) Rpc_SummonEffect(id, pos);
        else Rpc_RequestEffect(id, pos);
    }

    [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
    private void Rpc_RequestEffect(string id, Vector3 pos) { Rpc_SummonEffect(id, pos); }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void Rpc_SummonEffect(string id, Vector3 pos)
    {
        // Effect tìm theo TÊN prefab trong Resources/Add/Effect (Game.effects). Không thấy thì thử nạp trực tiếp rồi mới báo lỗi.
        GameObject prefab = null;
        if (Game.effects != null)
            foreach (GameObject effect in Game.effects)
                if (effect != null && effect.name == id) { prefab = effect; break; }
        if (prefab == null) prefab = Resources.Load<GameObject>("Add/Effect/" + id);

        if (prefab == null)
        {
            Debug.LogWarning($"[Effect] Không tìm thấy effect '{id}'. Prefab phải nằm trong Resources/Add/Effect (tên khớp với Anim Effect).");
            return;
        }
        Transform parent = Game.g_projectiles != null ? Game.g_projectiles.transform : null;
        Instantiate(prefab, pos, Quaternion.identity, parent);
    }

    // -------------------------------------------------------------------------
    // Item spawning — server only
    // -------------------------------------------------------------------------

    public void SpawnItem(Item itemRef, int amount, Vector3 pos, Quaternion rot)
    {
        if (itemRef == null) return;

        if (itemRef.isWeapon)
        {
            if (itemRef.weaponType == WeaponType.Melee)
                SpawnItemInternal(new ItemInstance(itemRef, 0, 1), pos, rot);
            else
                SpawnItemInternal(new ItemInstance(itemRef, itemRef.clipSize, itemRef.durability), pos, rot);
        }
        else
        {
            SpawnItemInternal(new ItemInstance(itemRef, 0, amount), pos, rot);
        }
    }

    public void SpawnItem(string itemName, int amount, Vector3 pos, Quaternion rot)
    {
        Item itemRef = Game.GetItemDataFromName(itemName);
        if (itemRef) SpawnItem(itemRef, amount, pos, rot);
    }

    // Static overload called by DayNightCycle2D and other systems.
    public static void SpawnItem(ItemInstance dat, Vector3 pos, Quaternion rot)
    {
        if (Instance != null)
            Instance.SpawnItemInternal(dat, pos, rot);
    }

    private NetworkObject SpawnItemInternal(ItemInstance dat, Vector3 pos, Quaternion rot)
    {
        if (dat == null) return null;
        if (!Runner.IsServer) return null;

        // Ô UI (holder/storage) là dữ liệu riêng của từng máy, không gửi theo item
        ItemInstance copy = new ItemInstance(dat);
        copy.holder = null;
        copy.storage = null;

        string json = new ItemInstanceSender(copy).ToJson();
        int capturedIndex = item_Index++;
        string capturedJson = json;

        Debug.Log(json);

        GameObject prefab = Resources.Load<GameObject>("ItemObject");
        if (prefab == null)
        {
            Debug.LogError("[GameManager] Could not load 'ItemObject' prefab from Resources.");
            return null;
        }

        return Runner.Spawn(
            prefab,
            pos,
            rot,
            inputAuthority: null,
            (runner, networkObject) =>
            {
                ItemObject itemObject = networkObject.GetComponent<ItemObject>();
                if (itemObject != null)
                    itemObject.InitNetworkData(capturedJson, capturedIndex, pos);
            }
        );
    }

    /// <summary>Host: spawn item đầu mối (vật chứng vụ án) và trả về NetworkObject để Npc theo dõi / xoá khi bị phát hiện.</summary>
    public static NetworkObject SpawnClueItem(ItemInstance dat, Vector3 pos)
    {
        return Instance != null ? Instance.SpawnItemInternal(dat, pos, Quaternion.identity) : null;
    }

    // RequestSpawnItem: any peer can call this; execution is guarded to server only.
    public void RequestSpawnItem(ItemInstance dat, Vector3 pos, Quaternion rot)
    {
        if (Runner.IsServer)
            SpawnItemInternal(dat, pos, rot);
    }
}