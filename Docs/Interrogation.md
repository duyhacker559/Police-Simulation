# Logic hoạt động của cơ chế thẩm vấn

Cơ chế hiện tại kết hợp **luật C# trên host** với **LLM local qua LM Studio**. C# quyết định trạng thái NPC và lời khai được phép nói; LLM phân tích câu của người chơi và tạo cách trả lời phù hợp.

## 1. Bắt đầu cuộc trò chuyện

Người chơi nhấn **G** để tương tác với NPC. Nếu NPC bật `NpcInterrogationAdapter` và có cấu hình phù hợp, game mở giao diện chat. NPC không dùng LLM tiếp tục sử dụng các lựa chọn thẩm vấn cũ.

Mỗi NPC chỉ có một người thẩm vấn tại một thời điểm. Khi kết thúc hoặc bị gián đoạn bởi vòng đời NPC/người chơi, hệ thống đóng phiên và hủy lượt đang chờ.

## 2. Xử lý một lượt

```mermaid
flowchart LR
    A[Chat hoặc hành động từ UI] --> B[Nhận diện ý định]
    B --> C[C# kiểm tra và tính phản ứng]
    C --> D[Chọn lời khai hoặc chiến lược]
    D --> E[Tạo và kiểm tra lời thoại]
    E --> F[Ghi trạng thái và trả lời]
```

1. **Nhận đầu vào:** host nhận câu chat hoặc hành động như trình bằng chứng, đề nghị thỏa thuận. Mỗi phiên xử lý một lượt tại một thời điểm.
2. **Hiểu câu nói:** với chat, LLM trả JSON mô tả ý định, chủ đề và thông tin được nhắc đến. Hành động rõ ràng từ nút UI bỏ qua bước này.
3. **Tính phản ứng:** C# xác thực bằng chứng/thỏa thuận, tính thay đổi tâm lý trên bản sao trạng thái. Câu không rõ ý được chuyển sang hỏi lại.
4. **Chọn nội dung:** Director lọc lời khai theo kiến thức NPC và điều kiện tiết lộ, rồi chọn tối đa một lời khai hoặc phản ứng như né tránh, thương lượng, yêu cầu bằng chứng.
5. **Tạo lời thoại:** dùng câu viết sẵn hoặc để LLM diễn đạt theo chính sách bên dưới.
6. **Ghi nhận:** sau khi kiểm tra kết quả và phiên bản trạng thái, hệ thống cập nhật bộ nhớ, chỉ số và gửi câu trả lời về UI. Nếu phiên bị hủy hoặc trạng thái xung đột, kết quả tạm không được ghi.

## 3. Tâm lý và lựa chọn lời khai

| Thành phần | Tác động hiện tại |
|---|---|
| **Fear** | Mức sợ hãi, thay đổi theo hành động và tham gia điều kiện tiết lộ |
| **Trust** | Niềm tin dành riêng cho từng người chơi; ảnh hưởng thương lượng và lời khai |
| **Anger** | Mức tức giận; có thể dẫn đến từ chối khi không chọn được lời khai |
| **Toughness** | Giảm mức tăng Fear |
| **Trait** | `Defiant` giảm sợ, tăng giận khi bị đe dọa; `Distrustful` giảm mức tăng Trust |

Đồng cảm, trấn an, đe dọa và buộc tội tạo tác động khác nhau. Các hành động xã hội lặp được giảm hiệu quả; đe dọa lặp không tiếp tục tăng Fear nhưng vẫn có thể tăng Anger.

Game phân biệt **Fact** — sự thật vụ án, **Claim** — lời NPC có thể nói, và **Testimony** — lời khai đã được ghi nhận. Claim có thể là sự thật, gợi ý hoặc lời nói dối được viết sẵn.

Director xét chủ đề, kiến thức NPC, chỉ số tâm lý, bằng chứng, thỏa thuận và lời khai trước đó. Trong các claim đủ điều kiện, hệ thống ưu tiên nội dung chưa nói và mức tiết lộ cao hơn. Fear cao không tự động mở mọi bí mật.

## 4. Bằng chứng và thỏa thuận

- **Bằng chứng:** được ghi vào ledger khi thu thập. Khi người chơi bấm trình, host kiểm tra quyền sở hữu và đối chiếu với lời khai cũ theo quan hệ đã cấu hình. Chỉ nhắc tên bằng chứng trong chat không được tính là đã trình.
- **Thỏa thuận:** NPC xét loại đề nghị, khả năng của đội và Trust để chấp nhận hoặc từ chối. Với thỏa thuận đã chấp nhận, lệnh hoàn tất chuyển sang `Fulfilled`, áp dụng tác động tâm lý và có thể đáp ứng điều kiện tiết lộ.

Trong bản demo hiện tại, hành động bảo vệ gia đình được hoàn tất bằng nút UI gửi `FulfillDeal`; chưa gắn với một nhiệm vụ bảo vệ thực tế.

## 5. Cách NPC trả lời

| Chế độ | Cách hoạt động |
|---|---|
| **Authored** | Dùng lời thoại đã viết sẵn. LLM có thể chọn một biến thể hợp lệ; nếu chỉ có một biến thể hoặc bỏ qua bước chọn, C# lấy trực tiếp. Dùng cho lời khai và các phản ứng cần kiểm soát. |
| **Guided** | LLM viết câu tự nhiên theo tính cách, tâm trạng, chiến lược, lời khai đã nói và lịch sử gần. Dùng cho xã giao, hỏi lại, né tránh hoặc phản ứng không tạo lời khai tiến trình. |

Guided được kiểm tra độ dài, ID nội bộ và giá trị cảm xúc/animation hợp lệ. Kiểm tra này **chưa bảo đảm mọi chi tiết trong câu đều đúng**. Khi model lỗi hoặc phản hồi không hợp lệ, hệ thống dùng câu dự phòng; lời khai tiến trình được ghi từ nội dung Authored do game chọn.

## 6. Bộ nhớ và lưu trạng thái

Sau mỗi lượt hợp lệ, hệ thống lưu thay đổi tâm lý, bằng chứng đã trình, thỏa thuận, mâu thuẫn, lời khai và lịch sử chat gần. Các dữ liệu này giúp lượt sau giữ được ngữ cảnh.

Hiện có bộ nhớ runtime và hàm save/load JSON. Việc lưu tự động theo vòng đời game, danh tính ổn định xuyên phiên và đồng bộ đầy đủ dữ liệu cho remote client vẫn cần hoàn thiện.
