# Patrol Line · Kịch bản bảo vệ

Phân vai gợi ý: Nguyễn Sỹ Duy trình bày slide 1–6, Nguyễn Lê Anh Tú trình bày slide 7–16. Thời gian bao gồm chuyển slide và chỉ hình.

## 1. PATROL LINE · 0:00–0:25

Kính thưa Hội đồng, chúng em là Nguyễn Sỹ Duy và Nguyễn Lê Anh Tú. Đồ án của nhóm mang tên Phát triển game mô phỏng cảnh sát và điều tra hợp tác nhiều người chơi. Trong trò chơi Patrol Line, cả đội cùng đi tuần, tìm vật chứng rồi dùng những gì tìm được để hỏi nhân vật bằng tiếng Việt. Em xin bắt đầu từ lý do nhóm chọn kết hợp các hoạt động này.

## 2. Từ ý tưởng đến bản chơi thử · 0:25–0:45

Bài trình bày có bốn phần. Đầu tiên là ý tưởng và thiết kế một ca trực. Tiếp theo, nhóm giải thích cách lựa chọn công nghệ, sau đó đi vào thiết kế hệ thống. Cuối cùng là hình ảnh từ bản chạy thực tế, các kết quả đo và những vấn đề nhóm muốn giải quyết tiếp.

## 3. Vì sao kết hợp tuần tra với thẩm vấn tự do? · 0:45–1:30

Khi khảo sát, nhóm thấy hai trải nghiệm khá khác nhau. Trong Police Simulator: Patrol Officers, điều hấp dẫn nằm ở việc người chơi trực tiếp quan sát và xử lý tình huống trên đường phố. Với Uncover the Smoking Gun, trọng tâm lại là lựa chọn câu hỏi và suy luận từ lời đáp. Từ đó nhóm đặt ra một câu hỏi thiết kế: nếu đồng đội tìm được một vật chứng ngoài hiện trường, vật chứng ấy có thể thay đổi cuộc thẩm vấn tiếp theo như thế nào? Đây là điểm xuất phát của Patrol Line.

## 4. Storyboard của một ca trực · 1:30–2:10

Mời Hội đồng nhìn vào storyboard. Một ca bắt đầu khi người chơi vào sảnh và chọn nhân vật. Khi ra đường, cả đội phải cân nhắc giữa vụ việc đang có thời hạn và đầu mối của chuyên án dài hơn. Hoàn thành vụ việc giúp tăng uy tín, còn bỏ quá hạn có thể làm giảm uy tín. Hai nhịp chơi này tạo ra quyết định cho cả đội: xử lý việc trước mắt hay tiếp tục lần theo dấu vết đang có.

## 5. GDD: người chơi chuẩn bị gì trước ca trực? · 2:10–2:45

Hai hình minh họa hai quyết định đầu tiên của người chơi. Ở màn hình chọn lớp, mỗi người chuẩn bị nhân vật cho ca trực. Khi mở bản đồ, cả đội có thể định vị mình trong ba khu Hometown, Mall và Storage. Trong tài liệu thiết kế, nhóm dùng các màn hình này để xác định người chơi cần biết gì trước khi đi tuần và cần nhìn thấy gì để chọn điểm đến tiếp theo.

## 6. Engine và các công nghệ áp dụng · 2:45–3:35

Nhóm dùng Unity 6 để xây dựng thành phố pixel nhìn từ trên xuống. URP 2D phụ trách phần hiển thị, còn ScriptableObject cho phép nhóm cấu hình vật phẩm và vụ án trong Editor. Khi nhiều người cùng vào ca, Photon Fusion v2 đồng bộ trạng thái giữa các máy. Ví dụ, nếu hai người cùng nhặt một vật chứng, máy chủ phòng xác nhận một lần và cả đội thấy cùng một kết quả. Em xin chuyển lời cho bạn Tú trình bày cách nhóm xử lý câu hỏi tiếng Việt.

## 7. Áp dụng LLM vào cơ chế phỏng vấn · 3:35–4:30

Giả sử người chơi hỏi người bảo vệ: “Tối qua ai chuyển hàng ở kho?”. Qwen là mô hình ngôn ngữ nhóm dùng để hiểu ý câu hỏi và diễn đạt lời đáp tiếng Việt theo vai nhân vật. Nếu chỉ giao cho Qwen câu hỏi đó, mô hình có thể đưa ra một cái tên nghe rất hợp lý, dù hồ sơ chưa xác nhận danh tính. Vì vậy nhóm dùng RAG, tức là tìm dữ kiện liên quan trước khi tạo lời đáp. BGE-M3 giúp tìm theo nghĩa: câu hỏi “ai chuyển hàng” có thể dẫn đến mô tả camera ghi một người đang khuân thùng. Luật vụ án lọc những chi tiết nhân vật được phép tiết lộ, rồi Qwen mới diễn đạt câu trả lời. Trong ví dụ này, có căn cứ để nói về hành động khuân thùng; danh tính vẫn là một đầu mối cần điều tra.

## 8. Kiến trúc hệ thống tổng thể · 4:30–5:15

Đây là kiến trúc năm tầng của Patrol Line. Em xin đọc sơ đồ qua một thao tác cụ thể. Người chơi chọn vật chứng trên giao diện rồi gửi câu hỏi. Hệ thống phải xác định phiên thẩm vấn, đọc hồ sơ nhân vật và xét điều kiện của vụ án trước khi hiển thị lời đáp. Cách phân tầng giúp nhóm xác định nơi cần sửa: thay bố cục hộp thoại là việc của giao diện, còn thay điều kiện mở đầu mối là việc của phần xử lý nghiệp vụ.

## 9. Use Case tổng quát · 5:15–5:50

Nếu hình trước giải thích cách nhóm tổ chức mã nguồn, Use Case tổng quát cho thấy người chơi có thể làm gì. Ta có thể lần theo một ca từ sảnh chờ, qua tuần tra và xử lý vụ việc, rồi tới thẩm vấn và điều tra chuyên án. Em mời Hội đồng chú ý điểm nối giữa hiện trường và hồ sơ: một vật chứng được thu thập ở bước trước có thể trở thành điều kiện cho tương tác ở bước sau.

## 10. Trạng thái sảnh chờ, tuần tra và vụ án nhỏ · 5:50–6:35

Ba biểu đồ này mô tả trạng thái của sảnh chờ, tuần tra và vụ án nhỏ. Ở sảnh chờ, đội phải hoàn tất khâu chuẩn bị trước khi vào ca. Trong lúc tuần tra, người chơi có thể tương tác với nhân vật và tiếp cận vụ việc. Riêng vụ án nhỏ có thời điểm kết thúc rõ ràng, chẳng hạn khi bàn giao nghi phạm hoặc khi quá hạn. Tách ba vòng trạng thái giúp một vụ việc kết thúc mà ca tuần tra của cả đội vẫn tiếp diễn.

## 11. Trạng thái thẩm vấn và điều tra chuyên án · 6:35–7:15

Ở đây chúng ta chuyển từ một vụ việc ngắn sang chuyên án có nhiều đầu mối. Hình bên trái theo dõi một phiên thẩm vấn. Hình bên phải theo dõi tiến độ của cả vụ án. Hai phạm vi này khác nhau: người chơi có thể kết thúc cuộc nói chuyện, trở lại hiện trường tìm thêm chứng cứ rồi mới quay lại hỏi. Khi các điều kiện cần thiết được hoàn thành, đội mới tiến đến bước bắt giữ chủ mưu.

## 12. Thiết kế hệ thống thẩm vấn AI · 7:15–8:15

Em lấy ví dụ người chơi hỏi kế toán về mật khẩu két. Hệ thống có thể hiểu người chơi đang muốn biết gì, nhưng hiểu câu hỏi chưa đủ để cho phép tiết lộ. Trước khi sinh thoại, luật của vụ án kiểm tra những điều kiện như vật chứng hoặc thỏa thuận. Sau khi mô hình viết câu trả lời, hệ thống còn rà soát đầu ra. Trong ca thử mà nhóm trình bày ở báo cáo, kế toán đã từ chối khi người chơi hỏi mật khẩu quá sớm. Đây là cách nhóm giữ tiến độ điều tra nhất quán trong hội thoại tự do.

## 13. NPC di chuyển và phản ứng như thế nào? · 8:15–8:50

Ở ngoài đường phố, NPC cũng cần phản ứng theo trạng thái. Lưới điều hướng hai chiều giúp nhân vật chọn đường di chuyển. Máy trạng thái quyết định hành vi nào phù hợp, chẳng hạn đang đi lại, bị truy đuổi hay được đưa về đồn. Trong chế độ hợp tác, máy chủ phòng xác nhận hành vi rồi đồng bộ cho các máy còn lại, để cả đội cùng quan sát một diễn biến.

## 14. Từ hiện trường đến phòng thẩm vấn · 8:50–9:25

Đây là hai ảnh chụp từ bản chạy thực tế. Ở hình bên trái, mái công trình được ẩn khi nhân vật đi vào để người chơi tiếp tục nhìn thấy hành động bên trong. Ở hình bên phải, cuộc thẩm vấn dẫn tới một đề nghị thỏa thuận bằng tiền. Người chơi có thể cân nhắc và xác nhận trước khi giao dịch được ghi nhận. Hai ảnh thể hiện hai phần trải nghiệm mà nhóm muốn kết nối từ đầu đề tài.

## 15. Kết quả trên bản chạy thử · 9:25–10:15

Trong phạm vi 12 kịch bản của báo cáo, cả 12 đều đạt. Trên bản build, nhóm đo được 94 khung hình mỗi giây khi tuần tra với 41 NPC. Ở kịch bản cao điểm gồm 50 NPC và tám vụ việc đồng thời, kết quả là 80. Với thẩm vấn, ba lượt đo trên RTX 3060 12 GB mất trung bình 5,09 giây mỗi lượt. Điều đáng chú ý là game vẫn cần phản hồi trong lúc người chơi chờ nhân vật trả lời; độ trễ hội thoại vì vậy là một mục tiêu cải thiện riêng.

## 16. Kết luận và hướng phát triển · 10:15–10:50

Qua đồ án này, nhóm đã kết nối tuần tra, hợp tác và thẩm vấn tiếng Việt trong một chuyên án có thể chơi được. Ba hướng phát triển xuất phát từ những giới hạn của bản hiện tại: thử mô hình nhỏ hơn để giảm tải máy chủ phòng, nghiên cứu khôi phục phiên khi chủ phòng rời mạng và bổ sung chuyên án để tăng chiều sâu nội dung. Nhóm chúng em xin trân trọng cảm ơn cô hướng dẫn và Hội đồng. Chúng em xin tiếp nhận câu hỏi.


