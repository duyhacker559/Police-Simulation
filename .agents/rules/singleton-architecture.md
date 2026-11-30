# QUY TẮC THIẾT KẾ KIẾN TRÚC SINGLETON VÀ QUẢN LÝ POPUP

Tài liệu quy tắc bắt buộc cho toàn bộ hệ thống quản lý Game và hệ thống Popup trong dự án `Police_Sim_Multiplayer`.

## 1. Mô hình Phân Cấp 4 Tầng

```
[Tầng 0: Global GameManager] (PersistentSingleton, DontDestroyOnLoad - Duy nhất 1 instance toàn game)
       │ Quản lý vòng đời game, State toàn cục, chuyển Scene, Service dùng chung
       ▼
[Tầng 1: Scene Main Manager] (SceneSingleton - Tối đa 1 đến 2 Manager trong 1 Scene)
       │ Đóng vai trò Facade / Điều phối Scene (GameplayManager, LobbyManager, UIManager)
       ▼
[Tầng 2: Sub-Managers / Manager Nhỏ] (SubManagerBase - Được quản lý bởi Main Manager)
       │ Phụ trách 1 nghiệp vụ (BoxController, SpawnManager, WorldItemManager, CombatManager)
       ▼
[Tầng 3: GameObjects & Entities] (MonoBehaviour / NetworkBehaviour thông thường)
         Được spawn, theo dõi và quản lý bởi Sub-Manager tương ứng
         Ví dụ: Tất cả các Popup kế thừa BaseBox, Player, WorldItem, Combatant
```

---

## 2. Quy Tắc Chi Tiết Từng Tầng

### Tầng 0: 1 GameManager duy nhất (DontDestroyOnLoad)
- Toàn bộ game chỉ có **duy nhất 1 `GameManager`**.
- Kế thừa `PersistentSingleton<GameManager>`, gọi `DontDestroyOnLoad`.
- Chịu trách nhiệm:
  - Vòng đời game (Boot, Menu, Lobby, Gameplay, Kết thúc, Thoát).
  - Quản lý chuyển Scene an toàn (Scene Loading / Screen Transition).
  - Cung cấp các service toàn cục (Audio BGM, Save/Load Profile, Network Session Root).
- **CẤM**: Không để `GameManager` xử lý logic chi tiết trong gameplay (vị trí đạn, spawn enemy, thanh máu player,...).

### Tầng 1: Manager Tổng (Main Manager cấp Scene)
- **Giới hạn nghiêm ngặt**: **TỐI ĐA 1 ĐẾN 2 MANAGER TỔNG TRONG 1 SCENE**.
  - Ví dụ Scene Lobby: `LobbyManager` (+ `LobbyUIManager` nếu cần).
  - Ví dụ Scene Gameplay: `GameplayManager` (+ `UIManager` nếu cần).
- Kế thừa `SceneSingleton<T>`. Vòng đời theo Scene, bị giải phóng khi đổi Scene. CẤM dùng `DontDestroyOnLoad` cho tầng này.
- Là "Facade" điều phối tất cả `Sub-Manager` trong Scene.
- Giữ tham chiếu và điều khiển vòng đời khởi tạo (`Initialize()`), dọn dẹp (`CleanUp()`) của các Sub-Manager.

### Tầng 2: Sub-Manager (Manager Nhỏ)
- Mỗi Sub-Manager phụ trách một miền logic riêng biệt:
  - `BoxController`: Quản lý toàn bộ danh sách, ngăn xếp (Stack), thứ tự lớp (Sorting Layer) và phím Escape của Popup.
  - `WorldItemManager`: Quản lý vật phẩm rơi, nhặt đồ.
  - `SpawnManager`: Quản lý vị trí, lượt spawn người chơi hoặc NPC.
  - `CombatManager`: Quản lý sát thương, tương tác chiến đấu.
  - `NPCStateManager`: Quản lý danh sách và trạng thái các NPC.
- Kế thừa `SubManagerBase` và được đăng ký/nắm giữ bởi Main Manager.
- **Hạn chế Static Singleton tràn lan**: Sub-Manager không tự ý tạo thêm static Instance toàn cục độc lập trôi nổi.

---

## 3. Quy Tắc Bắt Buộc Cho Hệ Thống Popup (BaseBox & BoxController)

Hệ thống popup được kế thừa từ dự án CrossWord và chuẩn hóa theo kiến trúc phân cấp:

### 3.1. Tất cả Popup bắt buộc kế thừa `BaseBox`
- **QUY TẮC CỨNG**: **TẤT CẢ** các Popup, hộp thoại xác nhận, cài đặt, thông báo, túi đồ dạng modal, menu tạm dừng (Pause) trong game **BẮT BUỘC PHẢI KẾ THỪA TỪ `Core.UI.Popup.BaseBox`**.
- **CẤM LÀM SINGLETON CHO TỪNG POPUP**: Các Popup là Entity thuộc Tầng 3. Không được tạo `public static MyPopup Instance` độc lập trên từng Popup con.
- Tất cả Popup được quản lý vòng đời bởi `BoxController`:
  - `Show()`: Kích hoạt hiệu ứng xuất hiện (`DoAppear()` - DOTween Scale & Fade), đẩy vào Stack của `BoxController`.
  - `Close()`: Kích hoạt hiệu ứng đóng (`DoClose()`), tự động rút khỏi Stack và kích hoạt callback `OnCloseBox`.
  - `DoAppear()` và `DoClose()` sử dụng `mainPanel` (RectTransform) và `canvasGruop` (CanvasGroup) với tweening mềm mại.

### 3.2. Quản lý Stack và Sorting Layer bởi `BoxController`
- `BoxController` (Tầng 2 - SubManagerBase) chịu trách nhiệm:
  - Quản lý ngăn xếp `Stack<BaseBox>` để các popup mở sau tự động nằm đè lên các popup mở trước một cách chính xác.
  - Tự động gán `sortingOrder = BASE_INDEX_LAYER (20) + indexInStack * 40` cho Canvas của từng Popup.
  - Bắt phím `Escape` / `Back Button` trên điện thoại/bàn phím: Tự động đóng popup trên đỉnh (`boxStack.Peek().Close()`).
  - Hỗ trợ hàm dọn sạch `CloseAllPopups()` khi kết thúc Scene hoặc ngắt kết nối mạng.

---

## 4. Quản Lý Đường Dẫn & Dữ Liệu Lưu Trữ (PathPrefabs & PlayerProp)

- **Quản lý Path tập trung (`PathPrefabs`)**: Toàn bộ đường dẫn Prefab popup (`UI/Popups/...`) và tên Scene (`Lobby`, `GameplayScene`) phải được khai báo và quản lý tập trung trong `PathPrefabs` tại `Assets/Script/Utils/PlayerProp.cs`. Tuyệt đối không hardcode string rải rác.
- **Thuộc tính người chơi (`PlayerProp`)**: Các dữ liệu cài đặt (Bật/tắt nhạc `IsMusicOn`, âm thanh `IsSfxOn`), thông số level, bổ trợ được truy xuất và lưu trữ qua `PlayerProp` (`Assets/Script/Utils/PlayerProp.cs`).

---

## 5. Danh Sách Lớp Nền Tảng (Base Classes)

- `PersistentSingleton<T>`: `Assets/Script/Manager/Base/PersistentSingleton.cs` (Tầng 0 - GameManager).
- `SceneSingleton<T>`: `Assets/Script/Manager/Base/SceneSingleton.cs` (Tầng 1 - Main Manager).
- `SubManagerBase`: `Assets/Script/Manager/Base/SubManagerBase.cs` (Tầng 2 - Sub-Manager).
- `BaseBox`: `Assets/Script/UI/Popup/BaseBox.cs` (Tầng 3 - Lớp cơ sở cho toàn bộ Popup).
- `BoxController`: `Assets/Script/UI/Popup/BoxController.cs` (Tầng 2 - Sub-Manager quản lý Popup).
- `ConfirmBox`: `Assets/Script/UI/Popup/ConfirmBox.cs` (Tầng 3 - Popup mẫu chuẩn cho hộp thoại xác nhận/thông báo).
- `PathPrefabs` & `PlayerProp`: `Assets/Script/Utils/PlayerProp.cs` (Quản lý path và dữ liệu người chơi).
