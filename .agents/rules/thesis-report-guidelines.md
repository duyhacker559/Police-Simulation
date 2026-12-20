---
trigger: model_decision
description: >-
  Quy tắc bắt buộc khi đọc, viết, chỉnh sửa, rà soát, định dạng, vẽ/chèn sơ đồ,
  hoặc cập nhật mục lục cho báo cáo đồ án tốt nghiệp Patrol Line trên Google Docs
  (BaoCaoDoAnTuVaDuy, gdocs, Chương 1-4, Phụ lục, Visual Paradigm, draw.io, chuẩn PTIT).
---

# QUY TẮC CHỈNH SỬA VÀ BẢO TRÌ BÁO CÁO ĐỒ ÁN TỐT NGHIỆP (PATROL LINE)

Tài liệu quy tắc bắt buộc cho mọi agent khi biên tập nội dung, định dạng, vẽ sơ đồ hoặc đồng bộ danh mục cho báo cáo đồ án tốt nghiệp của nhóm.

---

## 1. Tài Liệu Nguồn & Thông Tin Hành Chính Chuẩn (PTIT)

- **Google Docs chính thức:** `BaoCaoDoAnTuVaDuy`
  - **Doc ID:** `1qr3fZ1fg6GtPLcbTjP54CdEtjs_8HO9CgzpurHTtPxQ`
  - **URL:** `https://docs.google.com/document/d/1qr3fZ1fg6GtPLcbTjP54CdEtjs_8HO9CgzpurHTtPxQ/edit`
- **Thông tin hành chính cố định (Mẫu 2, 3, 5, 7, 8, 9, 10, 11 PTIT):**
  - Cơ quan chủ quản: `BỘ KHOA HỌC VÀ CÔNG NGHỆ` — `HỌC VIỆN CÔNG NGHỆ BƯU CHÍNH VIỄN THÔNG`
  - Tên sản phẩm game: **`Patrol Line`** (thống nhất xuyên suốt toàn báo cáo, không dùng tên khác).
  - Giảng viên hướng dẫn: **`TS. Đỗ Thị Liên`**
  - Nhóm sinh viên thực hiện — Lớp **`E22CNPM03`**:
    - **`Nguyễn Lê Anh Tú`** — MSV: **`B21DCCN751`**
    - **`Nguyễn Sỹ Duy`** — MSV: **`B22DCAT059`**
- **Thư mục sơ đồ trong workspace:**
  - Class Diagrams (Mermaid & Visual Paradigm 18): `Docs/Class_Diagrams_PatrolLine/`
  - Sequence Diagrams (Visual Paradigm 18): `Docs/Sequence_Diagrams_PatrolLine/`
  - Plugin sinh sơ đồ Visual Paradigm 18: `Docs/VisualParadigm/`

---

## 2. Quy Chuẩn Định Dạng Học Thuật (Bắt Buộc 100%)

### 2.1. Màu sắc đen trắng tuyệt đối
- Toàn bộ tài liệu **chỉ dùng màu chữ đen `#000000` và nền trắng `#FFFFFF`**.
- **CẤM** tô màu xanh, màu xám nền, highlight hoặc màu nhấn cho tiêu đề, header bảng, ô bảng, khung ghi chú hay văn bản (`foregroundColor: #000000`, `backgroundColor: {}`, `shading: {}`).

### 2.2. Phông chữ, khổ giấy và Header/Footer
- **100% phông chữ `Times New Roman`** (áp dụng cho cả tiêu đề, văn bản, bảng biểu, chú thích hình, mục lục, header và footer).
- **Khổ giấy A4**, căn lề chuẩn PTIT: trên `2 cm`, dưới `2 cm`, phải `2 cm`, trái `3 cm`; header/footer `1 cm`.
- **Phân tách Section:**
  - **Section 0** (từ Trang bìa chính đến hết các danh mục đầu báo cáo và Lời mở đầu): **KHÔNG** có Header và Footer.
  - **Section 1** (bắt đầu bằng `NEXT_PAGE` Section Break ngay trước `CHƯƠNG 1`): có Header và bảng Footer 1×2 chuẩn (`GVHD: TS. Đỗ Thị Liên` | `SVTH: Nguyễn Lê Anh Tú – Nguyễn Sỹ Duy (E22CNPM03)`, 10pt Times New Roman, đường kẻ trên `0.5pt`). Không phá vỡ Section Break này.

### 2.3. Quy tắc chống vỡ trang (`pageBreakBefore`)
- **KHÔNG ĐỂ** `pageBreakBefore = true` trên các đoạn văn bản thường, chú thích hình hoặc heading con. Khi chèn văn bản ngay trước một `HEADING_1` có `pageBreakBefore=true`, Google Docs sẽ tự động kế thừa thuộc tính này cho mọi đoạn mới chèn và tạo ra hàng chục đến hàng trăm trang trống.
- Mọi lệnh `updateParagraphStyle` cho đoạn **ngoài bảng** phải đặt rõ `"pageBreakBefore": false`.
- **CẤM** gửi trường `pageBreakBefore` trong `updateParagraphStyle` khi vùng chọn nằm **trong bảng** (Google Docs API trả lỗi `400 Cannot update page-break-before when the range contains paragraphs in a table`).
- Sau khi chỉnh sửa, tổng số đoạn có `pageBreakBefore = true` toàn tài liệu phải bằng **`0`**.

---

## 3. Quy Tắc Văn Phong & Chặt Chẽ Nội Dung

### 3.1. Văn phong học thuật
- **Hạn chế tối đa dấu ngoặc đơn `(...)`:** Không mở ngoặc giải thích tiếng Anh hoặc diễn giải vụn vặt trong câu văn (ví dụ: không viết *"Phân khúc game mô phỏng cảnh sát (Police Simulation)"*). Chỉ dùng khi thực sự cần thiết theo quy ước kỹ thuật.
- **Tránh khẳng định tuyệt đối thiếu cơ sở đo kiểm:**
  - Không dùng các cụm: *"tuyệt đối không rò rỉ"*, *"giải quyết triệt để"*, *"bám sát tuyệt đối"*, *"giá trị chơi lại cao"* (khi chưa có bằng chứng), *"cấu hình phổ thông chạy tốt Local LLM"*.
  - Thay bằng diễn đạt có điều kiện và phạm vi rõ ràng: *"hướng tới..."*, *"hạn chế tiết lộ thông tin ngoài điều kiện thiết kế"*, *"trong phạm vi các tựa game được khảo sát..."*, *"không phát sinh phí gọi API cho phần suy luận cục bộ"*.
- **Trích dẫn tại chỗ:** Mọi nhận định lý thuyết, công nghệ và số liệu khảo sát phải gắn trích dẫn dạng `[n]` ngay tại đoạn sử dụng, khớp với `DANH MỤC TÀI LIỆU THAM KHẢO` theo Mẫu 11 PTIT (`[1]–[10]` Tiếng Anh A–Z, `[11]–[22]` Websites A–Z). Khi cập nhật chỉ số trích dẫn, **không** sửa nhầm ký hiệu phím tắt `[1], [2], [3]` ở mục `1.4.5`.

### 3.2. Sự thật dự án (Tuyệt đối không bịa hoặc thêm tính năng đã bỏ)
- **ĐÃ LOẠI BỎ `Host Migration`:** Dự án **không còn** tính năng Host Migration và không có lớp `HostMigrationManager`. **CẤM** nhắc tới trong văn bản, bảng biểu hoặc sơ đồ.
- **Số liệu thực nghiệm cố định ở Chương 4:** Không tự bịa số liệu kiểm thử hoặc thêm lại mục `4.6` (đã lược bỏ do không có khảo sát người dùng diện rộng). Chỉ giữ các chỉ số đo thực tế đã xác nhận (`24/27` ca kiểm thử thẩm vấn đạt, khởi tạo phiên `2,52 s`, khung hình trung bình `103,3 FPS`, độ trễ mạng `34,0 ms`, độ trễ lượt thẩm vấn `5,09 s/turn`, VRAM `9,64/12 GB`) và 7 ảnh chụp game thực tế (`Hình 4.1`–`Hình 4.7`).
- **Thống nhất kiến trúc 5 tầng:** Mọi mô tả ở Chương 2 và Chương 3 phải khớp đúng 5 tầng của Hình 3.5:
  1. Tầng 1: Giao diện và trình diễn
  2. Tầng 2: Gameplay và mô phỏng
  3. Tầng 3: Dịch vụ thẩm vấn AI
  4. Tầng 4: Mạng nhiều người chơi
  5. Tầng 5: Dữ liệu và lưu trữ
  *(Thành phần cầu nối giữa Gameplay và AI là thành phần tích hợp, không tách thành một tầng độc lập.)*

### 3.3. Ranh giới nội dung giữa các chương (Chống lặp ý)
- **Lời mở đầu:** Tóm tắt ngắn gọn `1–1,5 trang`, đủ 6 ý chính, không đưa số liệu thị trường chi tiết.
- **Chương 1 (Ý tưởng & GDD):**
  - `1.1.1`: Nguồn gốc & cơ sở hình thành ý tưởng (bối cảnh thế giới game để ở `1.2.2`).
  - `1.1.3`: Chỉ nêu giá trị nổi bật về trải nghiệm người chơi; không gọi Local LLM hay ScriptableObject là điểm khác biệt sản phẩm (chuyển sang công nghệ/kiến trúc).
  - `1.2.1`: Phân biệt rõ thể loại (hành động, mô phỏng, điều tra), cách thể hiện (`2D`, góc nhìn `Top-down`, phong cách mỹ thuật `Pixel art`), và chế độ chơi (`Solo`, `Co-op`).
  - `1.3`: Tập trung thông điệp giới thiệu và sức hấp dẫn đối với người chơi, không sa đà chi tiết kỹ thuật.
- **Chương 2 (Nghiên cứu kỹ thuật & công nghệ):**
  - Trình bày theo mạch: *Vấn đề → Nguyên lý kỹ thuật → Lý do lựa chọn → Đánh đổi và giới hạn → Ví dụ áp dụng ngắn*.
  - Không kể danh sách tên lớp hay chi tiết cài đặt cụ thể của `Patrol Line` (thuộc Chương 3).
  - Không đánh giá cực đoan lập trình có cấu trúc hay đồng nhất OOP với cây kế thừa sâu.
- **Chương 3 (Phân tích & Thiết kế):**
  - **KHÔNG dùng ký hiệu mã hóa kiểu `FR-xx`, `NFR-xx`, `UC-xx`** trong toàn bộ tài liệu (gọi trực tiếp theo tên nhóm yêu cầu và tên chức năng sử dụng).
  - **Use Case thuần người dùng cuối:** Tác nhân trong biểu đồ và bảng đặc tả Use Case **chỉ gồm hai tác nhân người dùng cuối** là **`Người chơi`** và **`Chủ phòng`** (kế thừa `Người chơi`). **CẤM** đưa *Nhà phát triển*, *Người kiểm thử*, *Dịch vụ AI cục bộ / LM Studio* hay công cụ Unity Editor vào biểu đồ hoặc bảng đặc tả Use Case.
  - Bố cục mục `3.1.3` tuân theo cấu trúc: `a. Biểu đồ Use Case tổng quan` (`Hình 3.1`) → `b. Biểu đồ Use Case chi tiết các phân hệ` (`Hình 3.2`–`Hình 3.6`, mỗi phân hệ kèm bảng đặc tả 6 hàng chuẩn `Use case | Actor | Tiền điều kiện | Hậu điều kiện | Kịch bản chính | Ngoại lệ` với ngoại lệ đánh theo đúng số bước xảy ra lỗi).
  - Tách rõ `3.1 Phân tích` (không đưa chi tiết cài đặt `BGE-M3`/`BM25`/`RRF`/`preTurnSnapshot` vào đặc tả Use Case) và `3.2 Thiết kế` (kiến trúc, lớp, dữ liệu, đồng bộ mạng, luồng xử lý chính và nhánh lỗi).
  - **Cấu trúc phân bố sơ đồ Chương 3 & Phụ lục C (Giữ nguyên tính đối xứng):**
    - `3.1.3`: 1 biểu đồ Use Case tổng quan (`Hình 3.1`) + 5 biểu đồ Use Case chi tiết phân hệ (`Hình 3.2` – `Hình 3.6`).
    - `3.1.4`: 1 biểu đồ lớp thực thể mức phân tích tổng quan gồm 18 lớp khớp code Unity không `id`/không kiểu dữ liệu/không phương thức (`Hình 3.7`) + 5 biểu đồ lớp phân tích phân hệ dùng **100% tên lớp UI và thực thể C# thật** (`MainMenuUI`, `LobbyNetworkManager`, `RoomEntryUI`, `MenuChat`, `PlayerUI`, `CityMapUI`, `PromptHUD`, `InventoryDragHandler`, `MinorCaseHUD`, `NotificationUI`, `InterrogationGameCanvasUI`, `MajorCaseHUD`, `MajorCaseWinUI`, `FallenScreen` — cấm tự bịa tên `GD...` không có trong code) (`Hình 3.8` – `Hình 3.12`).
    - `3.1.5`: 5 cặp biểu đồ trạng thái giao diện `GD...` và biểu đồ tuần tự mức phân tích dùng biểu tượng Actor/Boundary/Entity khớp 100% phương thức với `3.1.4` (`Hình 3.13` – `Hình 3.22`).
    - `3.2.1`: Kiến trúc 5 tầng & luồng qua các tầng (`Hình 3.23` – `Hình 3.24`).
    - `3.2.2`: Chỉ giữ duy nhất biểu đồ lớp thực thể mức thiết kế chuyển hóa 4 bước từ `Hình 3.7` sang C# tường minh (`Hình 3.25`).
    - `3.2.5` & `3.2.6`: Kiến trúc AI Hybrid RAG (`Hình 3.26`) và Wireframe (`Hình 3.27`).
    - `3.2.7`: 5 biểu đồ lớp thiết kế chi tiết phân hệ gắn đầy đủ stereotype `«boundary»`, `«control»`, `«entity»` khớp 100% mã nguồn Unity C# (`Hình 3.28` – `Hình 3.32`).
    - `3.2.8`: 5 biểu đồ tuần tự thiết kế chi tiết dùng đúng biểu tượng stereotype UML (`Actor`, `«boundary» |—◯`, `«control» ⟳`, `«entity» ◯/—`) khớp 100% tên lớp và chữ ký hàm với `3.2.7` (`Hình 3.33` – `Hình 3.37`).
    - `3.2.9`: Máy trạng thái NPC (`Hình 3.38`).
    - `Phụ lục C`: 3 biểu đồ lớp bổ trợ (`Hình PL.1` Player, `Hình PL.2` Inventory, `Hình PL.3` Combat) và 3 biểu đồ tuần tự bổ trợ (`Hình PL.4` PlayerInput, `Hình PL.5` Inventory_Shop, `Hình PL.6` Combat).
- **Chương 4 (Cài đặt & Kiểm thử):** Ngắn gọn, đi thẳng vào môi trường, ảnh sản phẩm thực tế và bảng kết quả đo đạc; không giải thích lại thiết kế của Chương 3.

---

## 4. Quy Tắc Vẽ, Chèn & Bảo Toàn Sơ Đồ / Hình Ảnh

### 4.1. Công cụ và thẩm mỹ sơ đồ
- **KHÔNG bo cong góc quá nhiều** (tránh kiểu hình vẽ mang dấu ấn AI). Dùng khung vuông sắc nét, chữ đủ lớn dễ đọc, bỏ các ghi chú dài dòng/nhãn đường nối thừa dễ gây rối.
- **Sơ đồ kiến trúc, luồng dữ liệu, wireframe:** dùng **draw.io** (nền trắng, viền đen).
- **Biểu đồ UML (Use Case, Class, Sequence, State):** dùng **Visual Paradigm 18.0** và **giữ nguyên bảng màu mặc định của Visual Paradigm** (không tự ý đổi màu nền/màu khung lòe loẹt).

### 4.2. Chuẩn UML bắt buộc (Kiểm tra trước khi xuất ảnh)
- **Kế thừa (`Generalization`) & Hiện thực (`Realization`):** mũi tên tam giác rỗng luôn hướng về **lớp cha / interface** (lưu ý trong VP18 OpenAPI: `from` = lớp cha/interface, `to` = lớp con).
- **Hợp thành (`Composition`, hình thoi đặc):** đặt hình thoi ở phía **đối tượng sở hữu** (ví dụ `CaseState` sở hữu `NPCState`/`DealState`; `InterrogationSessionRunner` sở hữu `InterrogationTurnCoordinator`).
- **Ranh giới hệ thống:** đặt `LMStudioChatClient` và `LMStudioEmbeddingProvider` ở phía ứng dụng Unity, tách khỏi khung máy chủ LM Studio; tách riêng lifeline `CaseState` và `LMStudioClient` trong biểu đồ tuần tự.
- **Biểu đồ tuần tự (`alt`/`opt`/`loop`):** đặt thông điệp đầu tiên trong mỗi operand đủ thấp (ít nhất `operand.y + 52` trong VP18) để nhãn điều kiện `[guard]` không đè lên mũi tên.

### 4.3. Bố cục hình trong báo cáo & Bảo toàn ảnh sạch của người dùng
- Mọi hình vẽ bắt buộc có: **(1) đoạn dẫn trước hình → (2) hình căn giữa → (3) chú thích ngay dưới hình theo mẫu `Hình X.Y: <Mô tả>` hoặc `Hình PL.Z: <Mô tả>` → (4) đoạn phân tích sau hình**.
- **TUYỆT ĐỐI KHÔNG** xóa hoặc ghi đè các ảnh sơ đồ sạch bản quyền mà người dùng đã tự dán vào Google Docs bằng ảnh xuất tự động có watermark.

---

## 5. Quy Trình Kỹ Thuật An Toàn Khi Sửa Google Docs (`gdocs`)

1. **Luôn dump mới trước khi tính chỉ số:** Lấy cấu trúc tài liệu mới nhất ngay trước khi dựng batch `insert`/`delete` vì người dùng có thể đang sửa song song trên trình duyệt.
2. **Sắp xếp batch theo chỉ số giảm dần:** Mọi thao tác chỉnh sửa nhiều vị trí trong cùng batch phải sắp xếp theo `startIndex` từ lớn đến nhỏ để không làm lệch chỉ số các đoạn phía trước.
3. **Tránh lỗi `403 RATE_LIMIT_EXCEEDED` của Drive API:**
   - Hạn chế `gdocs mutate insert-image-from-file` và `gdocs readonly export` vì dùng quota chung của `drive.googleapis.com`.
   - Khi di chuyển hoặc sắp xếp lại ảnh **đã tồn tại trong Google Doc**, lấy URI sống qua `gdocs readonly list-images <DOC_ID> --json` rồi chèn lại bằng raw Docs API `insertInlineImage` (chỉ gọi `docs.googleapis.com`).
4. **Giới hạn của CLI `gdocs`:**
   - Tránh `startIndex: 0` trong `Range` (Go `omitempty` có thể bỏ qua); tránh gửi trường read-only như `tabStops` hoặc `useCustomHeaderFooterMargins`.
5. **Danh sách kiểm tra bắt buộc (QA Checklist) trước khi kết thúc lượt sửa:**
   - [ ] Đánh số `Hình` và `Bảng` liên tục trong từng chương, không trùng, không nhảy cóc; mọi tham chiếu chéo trong văn bản đều khớp.
   - [ ] Đã cập nhật đồng bộ **`MỤC LỤC`**, **`DANH MỤC CÁC BẢNG`** và **`DANH MỤC CÁC HÌNH VẼ`** nếu có thay đổi tiêu đề, bảng hoặc hình.
   - [ ] Số đoạn có `pageBreakBefore = true` bằng **`0`**.
   - [ ] Không còn màu chữ/nền/shading ngoài đen trắng và 100% phông `Times New Roman`.
   - [ ] Số lần xuất hiện `Host Migration` / `HostMigrationManager` bằng **`0`**.
