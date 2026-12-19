# Làm việc với AI

> **Bản nháp để chủ repo sửa và duyệt.** Sau khi duyệt, phần 1 đưa vào System Design Document, phần 2 đưa vào README, cả hai bằng tiếng Anh. Phần 3 là bản rút gọn để nói trong video.

Tôi dùng hai AI với hai vai trò. Claude Code trong VS Code viết phần lớn code, test và tài liệu. Một AI khác review chéo kế hoạch và kết quả để tìm điểm sai. Tôi đặt quy tắc, quyết định nhận góp ý nào, chọn phương án và chạy thử trước khi commit.

## 1. Dùng GenAI trong thiết kế

Tôi không yêu cầu AI "thiết kế hệ thống" trong một lần. Mỗi giai đoạn, AI phải trình bày việc cần làm, cách làm, và với mỗi vướng mắc phải đưa hai phương án kèm ưu, nhược điểm. Tôi chọn rồi AI mới viết code.

| Vấn đề | AI đưa ra | Tôi quyết định |
| --- | --- | --- |
| Chống đặt trùng | Advisory lock theo đại lý và xe, exclusion constraint làm lớp chặn cuối | Giữ cách khóa trước, yêu cầu test chứng minh cả hai lớp |
| Endpoint xem lịch trống | Có trong bản thiết kế đầu | Bỏ. Đề bài chỉ cần kiểm tra trước khi xác nhận, và `POST` đã làm việc đó |
| Mã lỗi | Thiết kế API ban đầu | Nhận góp ý của AI review chéo: tách `code` theo từng lý do, thêm `SERVICE_NOT_OFFERED`, cố định thứ tự 400 → 404 → 422 → 409 |
| Múi giờ | Thiết kế API ban đầu | Nhận góp ý của AI review chéo: bắt buộc `startTime` có offset, ghi rõ response luôn là UTC. UTC+7 chỉ khai báo ở một chỗ |
| Kiểu API | Minimal API | Đổi sang controller, quen thuộc và dễ review hơn |
| Nhiều dịch vụ trong một lịch | Tôi đề xuất, AI phân tích chi phí | Ghi là hướng mở rộng, vì quy tắc nghiệp vụ chưa rõ và đề chỉ cần một dịch vụ |
| Kiểm tra Testcontainers | SSH tunnel tới Docker trong máy ảo | GitHub Actions: máy sạch, chạy ở mỗi lần push |

## 2. AI Collaboration Narrative

### Cách tôi điều khiển AI

- **Quy tắc viết thành file.** `CLAUDE.md` và `docs/vi/coding_rule.md` được AI đọc ở mỗi phiên: đơn giản trước, chỉ sửa phần được yêu cầu, nêu giả định thay vì đoán.
- **Chia giai đoạn.** Mỗi giai đoạn có danh sách việc và tiêu chí "xong khi", trong `docs/vi/plan_implement.md`. AI không được làm trước giai đoạn sau.
- **Hai phương án cho mỗi vướng mắc.** AI đề xuất, tôi chọn.
- **Con người giữ quyền commit.** AI phải đưa tôi review trước mỗi commit và push. Chỉ tôi merge.

### Cách tôi kiểm tra kết quả

- Tự chạy API và test ở cuối mỗi giai đoạn, không chỉ dựa vào báo cáo của AI.
- Review chéo: đưa kết quả cho AI thứ hai tìm lỗi, rồi đưa các góp ý tôi thấy hợp lý cho AI viết code. AI viết code phải đối chiếu từng góp ý với code thật và nói rõ điểm nào không đúng. Ví dụ, có góp ý rằng ngày kiểm tra ghi sai, nhưng log cho thấy ngày đó đúng nên giữ nguyên.
- Unit test cho quy tắc nghiệp vụ, integration test trên PostgreSQL thật.
- GitHub Actions chạy format, build và toàn bộ test trên máy sạch.

### AI đã sai ở đâu và phát hiện bằng cách nào

| Vấn đề | Phát hiện nhờ | Cách sửa |
| --- | --- | --- |
| AI nói mọi request lỗi đều có log. Thực tế chỉ lỗi `500` có | Tôi chạy thử và không thấy log | Thêm log cho lượt đặt thành công và bị từ chối |
| Một số lỗi `400` trả sai `Content-Type` | Integration test ở giai đoạn 3 | Bỏ `[Produces]` trên controller |
| Mọi `POST` trả `500` vì đặt `[Required]` sai chỗ trên `record` | Gọi thử API thật | Chuyển attribute sang tham số constructor |
| Response `500` mất header `X-Correlation-Id` | Thử dừng database | Gắn header ngay trước khi gửi response |
| Kế hoạch test đồng thời chỉ dùng 4 xe mẫu, nên sẽ đo quy tắc xe thay vì tranh chấp technician và bay | AI thứ hai review chéo | Test tự tạo 100 xe |
| Chốt an toàn của test chạy sau khi API đã migrate database | Tôi hỏi về log lạ khi chạy thử | Kiểm tra tên database trước khi API khởi động |

### Một lỗi được chặn trước khi vào code

AI thứ hai review thiết kế API và nêu: nếu client gửi `startTime` không có offset, ví dụ `2026-12-20T09:00:00`, thì nên từ chối bằng `400` thay vì tự đoán múi giờ. Tôi đồng ý. AI viết code tìm ra nguyên nhân kỹ thuật: `System.Text.Json` không báo lỗi mà tự gán múi giờ của máy chạy. Khi viết code, nó dùng một chương trình thử nhỏ và thấy `DateTimeOffset.TryParseExact` cũng làm như vậy.

Lỗi này rất khó thấy: trên máy của tôi (UTC+7) kết quả trông đúng, nhưng trong container (UTC) mọi lịch sẽ lệch 7 tiếng. Vì vậy API từ chối chuỗi thiếu offset bằng `400`, có unit test và integration test cho trường hợp này.

### Một vòng tinh chỉnh từ đầu đến cuối

1. AI lập kế hoạch test đồng thời: 100 request cùng khung giờ, số lịch thành công bằng "số cặp bay và technician".
2. AI thứ hai review chéo và chỉ ra hai lỗi: 4 xe mẫu không đủ để đo tranh chấp, và cách tính số lịch mong đợi chưa rõ.
3. Tôi đồng ý, AI viết code sửa kế hoạch: mỗi request một xe riêng, số lịch mong đợi là số nhỏ hơn giữa technician và bay. Nó đề xuất thêm hai trường hợp: giới hạn do bay, và một xe đặt ở hai đại lý.
4. Test đạt, chạy lặp 10 lần vẫn đạt. Sau đó tắt từng lớp bảo vệ để xem test có trượt không.

### Cách tôi bảo đảm chất lượng cuối cùng

**Điều kiện trước mỗi commit:** build không có cảnh báo (cảnh báo được tính là lỗi), format đạt, test đạt, không có mật khẩu trong thay đổi, tài liệu khớp với code, và tôi đã review.

**Không nới lỏng test để code được đạt.** Khi integration test báo sai `Content-Type`, code được sửa, test giữ nguyên.

**Kiểm tra lại trên máy sạch.** GitHub Actions chạy format, build và 84 test ở mỗi lần push, không phụ thuộc máy của tôi.

**Chứng minh test sẽ trượt khi code sai.** Tắt lần lượt từng lớp bảo vệ rồi chạy lại 100 request đồng thời:

- Tắt advisory lock: dữ liệu vẫn đúng nhưng có lỗi `500`.
- Tắt cả hai lớp: một khung giờ chỉ còn 2 chỗ nhận tới 27 lịch.

Kết quả này cho thấy mỗi lớp có một vai trò riêng và test thật sự bắt được lỗi. Số liệu đầy đủ ở [architecture.md](architecture.md#5-chống-đặt-trùng-khi-đồng-thời).

### Bài học

- AI viết nhanh, nhưng báo cáo của AI cũng cần được kiểm tra như code.
- AI viết code khó tự thấy lỗi của mình. Một AI khác review thấy được nhiều hơn, nhưng góp ý của nó cũng có thể sai, nên quyết định cuối cùng vẫn là của tôi.
- Yêu cầu hai phương án buộc AI nêu nhược điểm, nên tôi ra quyết định có cơ sở.
- Quy tắc và quyết định viết thành file giúp AI làm nhất quán qua nhiều phiên.

## 3. Bản cho video (khoảng 90 giây)

Chỉ kể một câu chuyện: vòng tinh chỉnh test đồng thời. Các lỗi khác đã có trong README, không đọc lại.

| Thời gian | Nói gì | Màn hình |
| --- | --- | --- |
| 0–15 giây | Tôi dùng hai AI: một AI viết code, một AI review chéo. Tôi là người quyết định | Sơ đồ ba vai trò |
| 15–40 giây | AI viết kế hoạch test 100 request cùng lúc, nhưng chỉ với 4 xe mẫu. Test có thể đạt mà không chứng minh được gì: request bị từ chối vì trùng xe, không phải vì hết technician hay bay | Dòng kế hoạch cũ |
| 40–55 giây | AI thứ hai phát hiện điều đó. Tôi đồng ý, và test được sửa thành 100 xe riêng. Kết quả: đúng 2 lịch, 98 lần `409` | `ConcurrencyTests.cs`, kết quả test |
| 55–80 giây | Test đạt vẫn chưa đủ, tôi muốn thấy nó trượt khi code sai. Tắt khóa: dữ liệu đúng nhưng có lỗi `500`. Tắt cả hai lớp: 2 chỗ nhận tới 27 lịch | Bảng thí nghiệm, tô đậm "2" và "27" |
| 80–90 giây | Bài học: đừng chỉ hỏi test có đạt không, hãy hỏi nó có trượt khi code sai không | Câu kết trên màn hình |
