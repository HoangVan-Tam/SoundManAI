# SoundMan AI — kế hoạch sau M51

M51 đã đóng gói trên macOS, 323 kiểm thử đạt. Chưa xác minh trên XR18 thật hoặc Windows. Các mục bên dưới là đề xuất, chưa triển khai.

## Tiếp tục từ Windows

Nếu dùng Git từ thư mục SoundMan, mở AutoEQ.XR18/AutoEQ.slnx với .NET SDK 10. Giữ src/AutoEQ.Audio/Yamnet cùng mô hình ONNX, bảng nhãn và giấy phép. Trong AutoEQ.XR18 chạy lần lượt

```powershell
dotnet restore AutoEQ.slnx
dotnet build AutoEQ.slnx --no-restore
dotnet test AutoEQ.slnx --no-build
```

Ghi nhận riêng các lỗi phụ thuộc nền tảng. Bắt đầu bằng kiểm thử logic DSP, AI, OSC và mixer mô phỏng. Không mặc định các kiểm thử macOS đều chạy trên Windows.

1. Trước khi thử UI trên PC, bổ sung Avalonia.Desktop và khởi tạo theo nền tảng thay cho UseAvaloniaNative trong src/AutoEQ.App/Program.cs. Kiểm tra mở AI Live mô phỏng, chuyển bốn mục, kéo fader, dừng và hoàn tác trên cả hai hệ điều hành.
2. Tách thu âm khỏi CoreAudioCapture. Giữ Capture.m cho Mac, thêm bộ thu Windows, ưu tiên kiểm tra ASIO với driver XR18. Xác minh 48 kHz, đủ 18 đầu vào đồng bộ, đúng ánh xạ mic RTA, Main và USB, xử lý mất thiết bị. Chặn chức năng chưa hỗ trợ và báo rõ trên UI.
3. Kiểm tra độc lập OSC chỉ đọc, sau đó thử ghi có phê duyệt trên bàn thử đã tắt loa, đọc lại, kiểm tra mất kết nối và khôi phục. Không dùng kết quả mô phỏng để xác nhận phần cứng.

## Thứ tự đề xuất

Giữ bốn mục AI Live, Phân tích, Hồ sơ, Cài đặt. Giao diện tiếng Việt, mặc định người mới, ưu tiên giọng hát trong ban nhạc live, FX Send dùng chung. Từ M44 chỉ triển khai, không tạo thêm tài liệu hướng dẫn nếu chưa được yêu cầu.

### 1. M52–56 · Bàn trộn chuyên nghiệp

- [ ] M52 — Fader, Mute, Solo, Pan, Main LR, Monitor Bus và FX Return. AI nhường quyền khi người dùng chỉnh tay.
- [ ] M53 — Chọn kênh để chỉnh đồ thị EQ, Compressor, Gate và FX.
- [ ] M54 — Đồng bộ hai chiều với XR18, nhận thay đổi từ X AIR Edit, tránh vòng lặp lệnh.
- [ ] M55 — Tên, biểu tượng, màu và nhóm kênh theo nhạc cụ. Cho phép sửa nhận diện.
- [ ] M56 — Hiển thị thông số trước và sau, lý do AI chỉnh và trạng thái khóa.

### 2. M67–68 · An toàn và luyện tập

- [ ] M67 — Dừng ghi khi mất kết nối, phát hiện thay đổi bất thường, kiểm tra và phục hồi từ bản lưu. Áp dụng các chốt an toàn trước khi bật ghi thật ở M52–56.
- [ ] M68 — Virtual Soundcheck bằng bản thu đa kênh, phát lại đồng bộ, nghe so sánh trước và sau xử lý khi không có XR18.

### 3. M57–62 · Phối âm thích ứng

- [ ] M57 — Đề xuất Gain, cảnh báo quá tải.
- [ ] M58 — Điều chỉnh theo đoạn bài hát, chuyển mức mượt.
- [ ] M59 — Phát hiện nhạc cụ che lấp nhau theo dải tần.
- [ ] M60 — Ưu tiên giọng hát, trả mức nhạc cụ khi ngừng hát.
- [ ] M61 — Nhận diện thể loại và gợi ý phong cách phối.
- [ ] M62 — Điều chỉnh FX theo giọng nói, cách hát, khoảng nghỉ và BPM.

### 4. M63–66 · Âm thanh tại phòng

- [ ] M63 — Đối chiếu USB với mic RTA để đánh giá cộng hưởng và độ vang.
- [ ] M64 — Theo dõi thay đổi âm học khi có khán giả.
- [ ] M65 — Cân Monitor theo nhu cầu từng thành viên.
- [ ] M66 — Chấm điểm theo chỉ số đo được, hiển thị độ tin cậy và đo lại sau chỉnh.

### 5. M69–70 · Cá nhân hóa và điều khiển từ xa

- [ ] M69 — Học sở thích qua các phiên đã được người dùng duyệt.
- [ ] M70 — Điều khiển từ iPad, điện thoại và trình duyệt với phân quyền.

Cập nhật trạng thái sau mỗi milestone, ghi rõ hệ điều hành, kiểm thử mô phỏng và phần đã xác minh bằng thiết bị thật.
