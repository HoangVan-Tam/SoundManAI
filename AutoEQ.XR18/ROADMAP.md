# SoundMan AI — kế hoạch sau M51

M51 đã đóng gói trên macOS, 323 kiểm thử đạt.

## M51.1 — Windows

- [x] Windows với SDK 11.0.101, đích net10.0. Restore và build Debug thành công, 0 lỗi, 0 cảnh báo. Đạt 323/323 kiểm thử.
- [x] Avalonia.Desktop tự chọn nền tảng, SQLite dùng winsqlite3 trên Windows. Chặn CoreAudio ngoài macOS.
- [x] Kiểm tra bằng UI Automation trên Windows. Chuyển bốn mục, chỉnh giá trị 8 fader đầu trước khi chạy, chạy AI Live mô phỏng, dừng và xác minh hoàn tác qua nhật ký.
- [ ] Thử kéo fader bằng chuột và kiểm tra lại M51.1 trên macOS. Chưa xác minh XR18 thật.

Trong AutoEQ.XR18 chạy lần lượt
```powershell
dotnet restore AutoEQ.slnx
dotnet build AutoEQ.slnx --no-restore
dotnet test AutoEQ.slnx --no-build
```

## Tiếp theo

1. Đã thêm đường thu Windows ASIO, giữ Capture.m cho Mac. Cần thử driver và XR18 thật. Xác minh 48 kHz, đủ 18 đầu vào đồng bộ, đúng ánh xạ mic RTA, Main và USB, xử lý mất thiết bị. Chặn chức năng chưa hỗ trợ và báo rõ trên UI.
2. Kiểm tra độc lập OSC chỉ đọc, sau đó thử ghi có phê duyệt trên bàn thử đã tắt loa, đọc lại, kiểm tra mất kết nối và khôi phục. Không dùng kết quả mô phỏng để xác nhận phần cứng.

## Thứ tự đề xuất

Giữ bốn mục AI Live, Phân tích, Hồ sơ, Cài đặt. Giao diện tiếng Việt, mặc định người mới, ưu tiên giọng hát trong ban nhạc live, FX Send dùng chung. Từ M44 chỉ triển khai, không tạo thêm tài liệu hướng dẫn nếu chưa được yêu cầu.

### 1. M52–56 · Bàn trộn chuyên nghiệp

- [x] M52 — Mô phỏng trên Windows. 16 kênh Fader, Mute, Solo, Pan, Main LR, 6 Monitor Bus sau fader và 4 FX Return. Chỉnh fader LR khóa AI trên thông số đó, hoàn tác giữ mức chỉnh tay.
  - Build Debug đạt, 328/328 kiểm thử. UI Automation đã thử Mute, Solo, fader, Pan, chuyển Monitor 1 về Main LR và dừng AI Live.
  - Mức hiển thị là ước tính, không phát âm. Chưa kiểm tra macOS. Chưa bật điều khiển mới trên XR18 thật, chờ M67.
- [x] M53 — Chọn CH 01–16 trong AI Live mô phỏng, mở Chỉnh kênh để chỉnh đồ thị EQ 4 dải, Compressor, Gate và 4 FX Send. Chỉnh tay khóa thông số AI tương ứng.
  - Windows Debug đạt 334/334 kiểm thử. UI Automation đã thử thanh trượt cả bốn nhóm, chuyển kênh và đặt lại. Chưa thử kéo đồ thị bằng chuột hoặc chạy macOS.
  - Mô phỏng dùng đường đặc tính tĩnh, ước tính EQ tại tần số mục tiêu của nguồn. Không phát âm, không ghi thông số mới lên XR18 thật.
- [x] M54 — Đồng bộ OSC hai chiều theo thông số trong Cài đặt → Kết nối bàn trộn. Nhận /xremote, nạp và đọc luân phiên 16 fader. Không gửi lại khi nhận thay đổi. AI Live ở chế độ XR18 hiển thị fader chỉ đọc.
  - Chỉ gửi từng lệnh khi người dùng xác nhận bàn thử đã tắt loa. Kiểm tra thiết bị và giá trị, lưu bản gốc, đọc lại, giữ hoặc khôi phục có kiểm tra xung đột. Không bật ghi tự động từ giao diện M52–53.
  - Windows Debug 342/342 kiểm thử đạt. Đã thử UDP loopback và nhận thay đổi trên giao diện Windows. Chưa xác minh với XR18 thật, X AIR Edit thật hoặc macOS. M67 vẫn cần cho vận hành live.
- [x] M55 — Tên riêng CH 01–16, biểu tượng và màu theo nhóm nhạc cụ, chọn nhanh kênh trong nhóm. Hiện nhận diện AI, cho sửa vai trò hoặc trả về AI tự nhận trước lần quét kế tiếp. Lưu tên trong hồ sơ Soundcheck, đọc được hồ sơ cũ.
  - Windows Debug 346/346 kiểm thử đạt. UI Automation đã thử đổi tên, sửa vai trò, chọn nhóm qua hai dãy kênh và giữ nhãn kênh khác sau hoàn tác trong mô phỏng. Tên, màu và biểu tượng chỉ hiển thị trong ứng dụng. Chưa thử macOS hoặc XR18 thật.
- [x] M56 — AI Live → Nhật ký AI. Xem từng thông số trước và sau, lý do chỉnh và khóa hiện tại theo kênh hoặc toàn bàn, gồm Bus và FX chung. Mục tiêu chưa xác minh được đánh dấu riêng. Lịch sử trong phiên giữ mức AI trước khi chỉnh fader bằng tay, xóa khi giữ bản phối hoặc hoàn tác xong.
  - Windows Debug 351/351 kiểm thử đạt. UI Automation đã kiểm tra mô phỏng CH 02, toàn bàn, khóa fader và hoàn tác. Chưa thử macOS hoặc XR18 thật.

### 2. M67–68 · An toàn và luyện tập

- [x] M67 — Chặn ghi OSC khi mất phiên, quá hạn phản hồi, đổi thiết bị hoặc phát hiện bất thường. Nút Dừng ghi XR18 khóa phiên hiện tại, vẫn cho đọc. Kiểm tra bàn trộn rồi ngắt và kết nối lại để mở phiên mới.
  - Mốc triển khai là 7 giây không có xác nhận /xinfo, bật tiếng ngoài dự kiến hoặc tăng từ 6 dB giữa hai giá trị quan sát được trên cùng đường mức được theo dõi. Không thu hồi được gói đã gửi.
  - So sánh các giá trị cần hoàn tác trước khi ghi, kiểm tra đủ thông số FX, đối chiếu bản lưu đồng bộ với thiết bị và kiểm tra checksum trên bản lưu mới. Giữ yêu cầu duyệt từng thay đổi M54. Chưa bật thêm ghi tự động ở M52–56.
  - Windows Debug 363/363 kiểm thử đạt. Mô phỏng UDP trên Windows xác nhận CH 01 tăng từ −10 lên 0 dB làm khóa ghi và vẫn đọc được. Chưa xác minh trên XR18 thật, X AIR Edit thật hoặc macOS.
- [x] M68 — AI Live mô phỏng → Virtual Soundcheck. Mở WAV 48 kHz PCM 16/24/32 hoặc float 32, một tệp đa kênh hoặc nhiều tệp đồng bộ từ đầu, xếp theo tên. Tối đa 18 đầu vào, phát CH 01–16, bỏ qua 17–18. Tua, tạm dừng và A/B giữ fader, pan, mute, solo. B áp dụng EQ, nén, Gate và FX cục bộ. Không gửi OSC từ trình phát.
  - Windows Debug 376/376 kiểm thử đạt. Đã kiểm tra giao diện phát WAV im lặng, tua, A/B và đóng bản thu. Đã kiểm tra dữ liệu mẫu DSP tự động. Chưa nghe đánh giá bản thu thực tế hoặc thử trên macOS.

### 3. M57–62 · Phối âm thích ứng

- [x] M57 — Đề xuất Gain, cảnh báo quá tải.
  - Giữ đỉnh và đo RMS từng kênh, đề xuất chỉnh Gain thủ công, chuyển tới kênh cảnh báo và đo lại. Đo Main LR trước âm lượng nghe trên máy.
  - Windows Debug build thành công, 390/390 test đạt. Đã thử AI Live mô phỏng và Virtual Soundcheck với đầu ra ảo. Một mẫu sát 0 dBFS trên CH 02 kích hoạt cảnh báo, đề xuất giảm 15 dB và đo lại xóa cảnh báo. Chưa kiểm tra XR18 thật hoặc macOS.
- [x] M58 — Điều chỉnh theo đoạn bài hát, chuyển mức mượt.
  - So năng lượng đầu vào với đoạn đầu có tín hiệu, xác nhận qua hai lượt. Khi cao trào, AI Live hạ ngưỡng giảm nhạc đệm từng bước 0,5 dB. Virtual Soundcheck B giảm tối đa 1,5 dB với tốc độ 1 dB/giây rồi trả mức khi hết cao trào. A giữ nguyên.
  - Windows Debug build thành công, 394/394 test đạt. WAV mô phỏng trên đầu ra ảo hiển thị ổn định → cao trào → đoạn nhẹ (0 → −1,5 → 0 dB). Chưa thử XR18 thật hoặc macOS.
- [x] M59 — Phát hiện nhạc cụ che lấp nhau theo dải tần.
  - USB và Virtual Soundcheck phân tích 8 dải từ 40 Hz đến 16 kHz trước fader và EQ. Sau 3 lần đo liên tiếp, hiển thị cặp kênh có nguy cơ che lấp, dải tần và độ chênh mức. Chỉ cảnh báo.
  - Windows Debug build thành công, 401/401 test đạt. WAV trên đầu ra ảo báo CH 01 có thể che CH 02 ở 500–1000 Hz, chênh 6 dB. Cảnh báo tự tắt khi tách dải. Chưa thử XR18 thật hoặc macOS.
- [x] M60 — Ưu tiên giọng hát, trả mức nhạc cụ khi ngừng hát.
  - AI Live tích hợp giảm 0,5 dB sau hai lượt hát và trả đúng fader khi đủ dự phòng, tôn trọng khóa. Virtual Soundcheck B giảm đệm tối đa khoảng 1,5 dB theo mức kênh hát.
- [x] M61 — Nhận diện thể loại và gợi ý phong cách phối.
  - Gợi ý theo tổ hợp nhạc cụ và BPM, giữ nguyên phong cách người dùng chọn.
- [x] M62 — Điều chỉnh FX theo giọng nói, cách hát, khoảng nghỉ và BPM.
  - FX Rack giảm Send theo chênh lệch đỉnh và RMS, nhịp nhanh và trạng thái nói. Tạm đóng Send sau hai lượt có nửa giây cuối yên lặng.

### 4. M63–66 · Âm thanh tại phòng

- [x] M63 — Đối chiếu USB với mic RTA để đánh giá cộng hưởng và độ vang.
  - Phân tích đáp tuyến Main USB so với RTA ở các dải đủ tin cậy, hiển thị đỉnh nghi cộng hưởng và đuôi vang khi đo được.
- [x] M64 — Theo dõi thay đổi âm học khi có khán giả.
  - Lưu mốc phòng trống trong phiên. So sánh trầm, trung, cao và thời gian vang với mốc này.
- [x] M65 — Cân Monitor theo nhu cầu từng thành viên.
  - Chọn thành viên, kênh và ưu tiên nghe mình, giọng hát hoặc bộ nhịp. Cân và hoàn tác riêng từng Bus 1–6 trên bàn mô phỏng, chưa ghi Monitor lên XR18 thật.

M60–65 • Windows Debug build thành công, 418/418 kiểm thử đạt. Đã thử giao diện AI Live mô phỏng, lưu mốc phòng trống, so sánh khi có khán giả và cân, hoàn tác Bus 1. Chưa kiểm chứng XR18 thật, phòng thực tế hoặc macOS.
- [x] M66 — Chấm điểm theo chỉ số đo được, hiển thị độ tin cậy và đo lại sau chỉnh.
  - Điểm kỹ thuật 0–100 dựa trên đỉnh, chênh mức đã bù vai trò và lệch phổ. Độ tin cậy phản ánh số ô phổ và độ phủ kênh. Hiển thị và ghi báo cáo so sánh với lượt đo mới sau chỉnh. Windows mô phỏng đã hiển thị 65 → 47 điểm.

### 5. M69–70 · Cá nhân hóa và điều khiển từ xa

- [x] M69 — Học sở thích qua các phiên đã được người dùng duyệt.
  - Chọn Học khi giữ bản phối và Giữ bản phối để lưu thể loại thường dùng và fader trung bình theo nhạc cụ. Tách theo ban nhạc, địa điểm, mô phỏng và XR18. Xem gợi ý và chủ động chọn dùng thể loại đã học.
- [x] M70 — Điều khiển từ iPad, điện thoại và trình duyệt với phân quyền.
  - Bảng điều khiển → Điều khiển từ xa. HTTPS mặc định tắt, chọn IP LAN riêng, xác minh vân tay chứng chỉ tự ký và nhập mã phiên. Một quyền mỗi phiên 30 phút. Chỉ xem, chỉnh một Monitor Bus hoặc chỉnh fader LR mô phỏng. XR18 thật chỉ xem. Bản chạy phụ thuộc framework cần ASP.NET Core Runtime 10.
  - Windows Debug build thành công, 426/426 test đạt gồm hồi quy M67–68. Đã thử AI Live mô phỏng, mở và đóng phiên trên Windows, kiểm tra HTTPS và quyền qua loopback. Chưa kiểm chứng iPad, điện thoại qua LAN, macOS hoặc XR18 thật.

### 6. M71–75 · Hoàn thiện vận hành thực tế

- [x] M71 — Hoàn thiện đường thu ASIO trên Windows cho 18 kênh XR18 ở 48 kHz.
  - Quét driver X AIR / XR18, xác minh cấu hình khi mở, chỉ thu, dừng khi tràn, mất khung 2 giây hoặc driver yêu cầu đặt lại. Thử dữ liệu ASIO Int32 giả lập đủ 18 kênh và đúng thứ tự. Chưa xác minh thiết bị thật. Phát tín hiệu đo vẫn chỉ có trên macOS.
- [ ] M72 — Kiểm thử toàn bộ chức năng với XR18 thật.
  - Windows không tìm thấy driver ASIO hoặc XR18. Chạy `AutoEQ.App.exe --bench-read` để thu USB 4 giây, thêm IPv4 XR18 để kiểm tra OSC chỉ đọc. Còn kiểm chứng định tuyến từng nguồn, Main, RTA, Monitor, chống hú, mất kết nối, ghi có phê duyệt, đọc lại và hoàn tác trên bàn thật.
- [x] M73 — Tối ưu mức sử dụng CPU, RAM và độ trễ xử lý âm thanh.
  - Tái sử dụng bộ đệm ASIO, hai khối âm thanh phòng và mảng mono. FFT cố định cho phân tích che lấp. Windows Release, hai lần chạy mô phỏng 15 giây, 1.500 khối mỗi lần. CPU tiến trình 1,19 → 0,45 giây, RAM cuối lượt 56,6 → 42,4 MB, khối chậm nhất 96,86 → 5,53 ms. Số đo ngắn phụ thuộc tải máy, chưa đo độ trễ phần cứng.
- [ ] M74 — Kiểm thử chạy liên tục 8–12 giờ, bao gồm mất mạng và kết nối lại.
  - Dùng `AutoEQ.App.exe --soak smoke`, `--soak 8` hoặc `--soak 12`. Âm thanh giả lập 48 kHz, UDP loopback ngắt phản hồi định kỳ, kiểm tra khóa phiên cũ và kết nối lại. Lượt ngắn đạt. Lượt 8 giờ bắt đầu 09:56 UTC ngày 28/12/2026, xem dòng cuối `bin/M74-8h.jsonl` và lỗi trong `bin/M74-8h.err`. Chưa kết luận độ ổn định 8 giờ.
- [ ] M75 — Đóng gói bộ cài cho Windows và macOS, hỗ trợ cập nhật phiên bản.
  - Windows x64 chạy `dotnet msbuild packaging/windows.proj`. Bộ cài 0.75.0 kèm runtime, cài theo người dùng, giữ thư mục phiên bản cũ và cập nhật shortcut Start. Đã thử giải nén, xác minh SHA-256 từng tệp và chạy giao diện Virtual Soundcheck từ thư mục publish. Chưa cài đè trên máy người dùng. Bộ cài chưa ký.
  - macOS chạy `bash packaging/macos.sh` trên máy Mac có SDK và Xcode CLI. Tạo .pkg theo kiến trúc máy, giữ mã định danh khi nâng cấp. Đã kiểm tra cú pháp, chưa tạo, ký phân phối hoặc thử cài trên macOS.

Windows Debug và Release • 430/430 test đạt ở mỗi cấu hình, build không lỗi hoặc cảnh báo.

### 7. M76–83 · Kỹ thuật âm thanh nâng cao với AI

- [x] M76 — Tự động soundcheck từng nhạc cụ, hướng dẫn nhạc công chơi thử theo lượt.
  - AI Live → Soundcheck từng kênh → Thử lần lượt. Quét USB, đếm ngược, đo từng kênh và mời cả ban chơi. Esc để dừng.
- [x] M77 — Nhận diện từng ca sĩ và lưu cấu hình giọng hát riêng.
  - AI Vocal Engineer → Tìm giọng đã lưu. So cao độ, thân giọng, độ rõ và hệ số đỉnh với hồ sơ cục bộ. Người dùng xác nhận qua Nạp giọng. Không chọn khi nhiều mẫu tương tự.
- [x] M78 — Phân biệt hát chính, hát bè, song ca và MC.
  - Gợi ý theo vai trò mic, nhận diện nói/hát và chênh mức hai giọng đang hát. Song ca là ước lượng khi chênh không quá 3 dB.
- [x] M79 — Phát hiện sớm dấu hiệu hú micro trước khi tiếng hú tăng mạnh.
  - Cảnh báo RTA sớm khi đỉnh hẹp tăng ≥3 dB qua nhiều khung, loại tín hiệu có họa âm. Không tự ghi EQ từ cảnh báo sớm.
- [x] M80 — Tự động phát hiện và xử lý tiếng rè, ù, nhiễu và tình trạng mất tín hiệu.
  - USB cảnh báo và giữ chỉnh tự động khi nguồn lỗi. Virtual Soundcheck B lọc ù 50/60 Hz, giảm nhiễu cao tần nhỏ và hạ mức khi chạm đỉnh. Không phục hồi mẫu đã vỡ hoặc bị mất.
- [x] M81 — Tự động cân bằng âm lượng cảm nhận giữa các bài hát.
  - Virtual Soundcheck B dùng ước tính LUFS trong 3 giây, chỉ giảm tối đa 6 dB về mục tiêu −18 LUFS và đặt lại sau khoảng lặng. Chưa tự ghi Main LR thật.
- [x] M82 — Điều chỉnh Reverb và Delay theo không gian và cảm xúc bài hát.
  - FX phối hợp dựa trên đuôi vang, BPM và sắc thái nhẹ nhàng, sôi động hoặc trung tính. Người dùng chọn hoặc suy ra theo nhịp.
- [x] M83 — Phát hiện và xử lý lệch pha giữa các micro.
  - USB hiển thị độ trễ tương đối và ngược cực. Virtual Soundcheck B bù tối đa 96 mẫu và đảo cực khi hai lượt đo tương quan rõ và ổn định giữa các kênh đã gán mic. Không thay đổi pha trên XR18 thật.

M76–83 • Windows Debug và Release 443/443 test đạt ở mỗi cấu hình, không lỗi hoặc cảnh báo. Đã thử giao diện lần lượt CH 01–02, WAV 50 Hz, hiển thị LUFS và xác minh bộ cài Windows 0.83.0. Chưa kiểm chứng âm thanh trên thiết bị thật hoặc macOS.

### 8. M84–90 · AI học từ chuyên gia âm thanh

- [ ] M84 — Ghi lại thao tác chỉnh âm thanh của chuyên gia khi được cho phép.
- [ ] M85 — Học cách chỉnh EQ, Compressor và Fader từ dữ liệu đã duyệt.
- [ ] M86 — So sánh bản phối của AI với bản phối của chuyên gia.
- [ ] M87 — Huấn luyện mô hình AI bằng các bản thu đa kênh thực tế được phép sử dụng.
- [ ] M88 — Xây dựng thư viện phong cách phối âm.
- [ ] M89 — Cá nhân hóa bản phối theo ban nhạc, ca sĩ và địa điểm.
- [ ] M90 — Đánh giá và cải thiện mô hình sau mỗi chương trình dựa trên dữ liệu đã duyệt.

### 9. M91–100 · Vận hành chương trình thông minh

- [ ] M91 — Quản lý danh sách bài hát (Setlist).
- [ ] M92 — Tự động chuyển Scene theo bài hát.
- [ ] M93 — Điều khiển bằng giọng nói tiếng Việt.
- [ ] M94 — Vận hành tự động trong giới hạn an toàn, cho phép người dùng khóa thông số hoặc dừng AI bất kỳ lúc nào.
- [ ] M95 — Tích hợp trợ lý AI giải thích và tư vấn kỹ thuật âm thanh.
- [ ] M96 — Ghi âm đa kênh và xuất bản phối sau chương trình.
- [ ] M97 — Cho phép từng nhạc công điều khiển Monitor cá nhân.
- [ ] M98 — Mở rộng hỗ trợ sang X32, M32 và các bàn trộn khác.
- [ ] M99 — Đồng bộ hồ sơ và sao lưu cấu hình.
- [ ] M100 — Phát hành SoundMan AI 1.0.

### 10. M101–110 · AI đánh giá âm thanh theo cảm nhận người nghe

- [ ] M101 — Đánh giá chất lượng tổng thể bản phối.
- [ ] M102 — Phát hiện âm thanh đục, chói, mỏng hoặc thiếu lực.
- [ ] M103 — Đánh giá độ rõ lời của ca sĩ.
- [ ] M104 — Phân tích chiều sâu và không gian stereo.
- [ ] M105 — Đánh giá độ cân bằng giữa các nhạc cụ theo cảm nhận người nghe.
- [ ] M106 — Phát hiện các đặc điểm âm thanh có thể gây mệt tai khi nghe lâu.
- [ ] M107 — So sánh với bản phối tham chiếu do người dùng cung cấp.
- [ ] M108 — Đề xuất nhiều phương án phối âm để người dùng nghe thử.
- [ ] M109 — Đánh giá hiệu quả bằng cách so sánh bản phối trước và sau khi chỉnh.
- [ ] M110 — Tự động cải thiện bản phối trong giới hạn an toàn.

### 11. M111–120 · AI tối ưu hệ thống loa

- [ ] M111 — Tự động đo đáp tuyến tần số của hệ thống loa.
- [ ] M112 — Cân chỉnh EQ cho loa Main.
- [ ] M113 — Căn chỉnh Delay giữa loa Main và Sub.
- [ ] M114 — Căn chỉnh pha giữa các cụm loa.
- [ ] M115 — Tối ưu phân tần (Crossover) trên thiết bị tương thích.
- [ ] M116 — Đo âm thanh tại nhiều vị trí trong khu vực khán giả.
- [ ] M117 — Lập bản đồ phủ âm.
- [ ] M118 — Giám sát mức áp suất âm thanh (SPL) và mức phơi nhiễm âm thanh.
- [ ] M119 — Tối ưu loa Delay và Front Fill.
- [ ] M120 — Tự động hiệu chỉnh hệ thống PA sau khi người dùng phê duyệt.

### 12. M121–130 · AI điều khiển sân khấu

- [ ] M121 — Nhận diện cấu trúc bài hát theo thời gian thực.
- [ ] M122 — Dự đoán thời điểm chuyển đoạn.
- [ ] M123 — Nhận diện nhạc cụ đang chơi solo.
- [ ] M124 — Nhận diện ca sĩ đang hát bằng âm thanh và hình ảnh từ camera.
- [ ] M125 — Theo dõi vị trí ca sĩ trên sân khấu.
- [ ] M126 — Đồng bộ âm thanh với hệ thống ánh sáng DMX.
- [ ] M127 — Đồng bộ âm thanh với nội dung trên màn hình LED.
- [ ] M128 — Điều khiển chương trình qua MIDI và Timecode.
- [ ] M129 — Xử lý tình huống phát sinh ngoài Setlist.
- [ ] M130 — Điều phối chương trình bằng AI.

### 13. M131–140 · AI thu âm và hậu kỳ

- [ ] M131 — Tự động làm sạch bản thu đa kênh.
- [ ] M132 — Giảm âm thanh lọt giữa các micro.
- [ ] M133 — Cho phép người dùng chọn chỉnh cao độ giọng hát.
- [ ] M134 — Căn chỉnh thời điểm chơi của các nhạc cụ.
- [ ] M135 — Tự động trộn các kênh thành bản phối (Mixdown).
- [ ] M136 — Hoàn thiện bản phối bằng AI (Mastering).
- [ ] M137 — Tạo bản phối riêng cho livestream.
- [ ] M138 — Tạo bản phối riêng cho khán giả tại sân khấu.
- [ ] M139 — Xuất bản thu tối ưu cho từng nền tảng.
- [ ] M140 — Hoàn thiện quy trình hậu kỳ tự động.

### 14. M141–150 · Hệ sinh thái SoundMan AI 2.0

- [ ] M141 — Hỗ trợ nhiều bàn trộn hoạt động đồng thời.
- [ ] M142 — Hỗ trợ mạng âm thanh Dante và AES67.
- [ ] M143 — Thiết lập hệ thống máy chủ dự phòng.
- [ ] M144 — Tự động chuyển sang máy dự phòng khi máy chính gặp sự cố.
- [ ] M145 — Xây dựng nền tảng plugin DSP mở rộng.
- [ ] M146 — Xây dựng thư viện preset cộng đồng.
- [ ] M147 — Quản lý nhiều sân khấu từ một trung tâm.
- [ ] M148 — Phát triển thiết bị SoundMan AI Box xử lý tại chỗ, hoạt động ngoại tuyến và cho phép điều khiển bằng điện thoại hoặc máy tính bảng.
- [ ] M149 — Kiểm thử và đánh giá trong môi trường biểu diễn chuyên nghiệp.
- [ ] M150 — Phát hành SoundMan AI 2.0.

Cập nhật trạng thái sau mỗi milestone, ghi rõ hệ điều hành, kiểm thử mô phỏng và phần đã xác minh bằng thiết bị thật.
