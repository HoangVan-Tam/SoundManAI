# SoundMan AI — Lộ trình phát triển đến phiên bản 2.0

**Hiện tại · 1.1.0 · M107** — Đã đóng gói trên macOS Apple Silicon. Đạt 482/482 kiểm thử tự động. Đã thử luồng bắt đầu, tạm giữ, tiếp tục, dừng và hoàn tác bằng mô phỏng. Chưa xác minh bản 1.1 trên Windows hoặc XR18 thật.

**Mục tiêu** — Người mới có thể mở AI Auto, nhấn một nút và chơi nhạc. Ưu tiên giọng hát trong ban nhạc live. Dùng USB để phân tích từng nguồn và mic RTA để kiểm tra âm thanh trong phòng. Giữ Bàn trộn và Chuyên gia cho người cần can thiệp.

## Ưu tiên bản 1.2 · Smart Auto Mixing

Các nhóm bên dưới phân loại theo chủ đề. Thứ tự thực hiện theo bảng này. Những mốc làm sớm giữ nguyên số và chỉ được tính một lần.

| Thứ tự | Phạm vi dự kiến | Cách kiểm chứng |
|---|---|---|
| 1 | M108–115 · Thiết lập, nhận diện, soundcheck và đo phòng | Dùng WAV đa kênh có nhãn và OSC mô phỏng. Kiểm tra sai routing, mất nguồn, trùng cổng và nhạc cụ chưa rõ. |
| 2 | M120 · Ưu tiên giọng hát | So sánh trước và sau trên cùng đoạn thu. Kiểm tra cả lúc ca sĩ ngừng hát để tránh hạ nhạc kéo dài. |
| 3 | M131–134 · Một nút, bốn thanh chỉnh và mức can thiệp AI | Người mới chạy được mô phỏng, điều chỉnh, dừng và hoàn tác từ giao diện tiếng Việt. |
| 4 | M139–143 · Giám sát và bảo vệ | Thử tiếng hú, nốt ngân dài, rút USB và mất LAN. Kiểm tra cảnh báo, khóa ghi và hoàn tác. |

**Khi có XR18**, ưu tiên ngay các phép thử phần cứng của M147. Kiểm tra chỉ đọc trước, sau đó mới thử ghi có phê duyệt trên bàn thử đã tắt loa. Giữ gain và routing ở mức đề xuất cho đến khi xác minh giới hạn, đọc lại và khôi phục trên thiết bị thật.

## 1.1 · AI Auto · M101–107

Dấu [x] ghi nhận phần mềm đã triển khai. Việc kiểm chứng phần cứng được theo dõi riêng.

- [x] M101 — Mở AI Auto mặc định và khởi chạy quy trình bằng một nút.
- [x] M102 — Tìm XR18 qua LAN và chọn USB khi có một thiết bị phù hợp.
- [x] M103 — Kiểm tra cấu hình USB 18 vào/18 ra, 48 kHz, cổng tín hiệu và trạng thái khóa ghi.
- [x] M104 — Hiển thị mức tín hiệu, nguồn nhận diện, thay đổi gần nhất và nút tạm giữ phối âm.
- [x] M105 — Nhớ cấu hình gần nhất theo mixer, USB, ban nhạc và địa điểm.
- [x] M106 — Thử kết nối lại khi mất mạng. Dừng ghi và chờ người dùng chạy lại.
- [x] M107 — Tách AI Auto, Bàn trộn và công cụ Chuyên gia.

## 1.2 · Tự thiết lập và vận hành · M108–115

- [ ] M108 — Kiểm tra mixer, USB, đường tín hiệu và bốn bộ FX trước khi chạy.
- [ ] M109 — Phân tích gain đầu vào, đề xuất mức chỉnh và giới hạn bước thay đổi khi được phép.
- [ ] M110 — Phân biệt giọng hát và nhạc cụ, đánh dấu nguồn chưa đủ tin cậy.
- [ ] M111 — Tự đặt tên, màu và biểu tượng kênh, giữ tên người dùng đã đặt.
- [ ] M112 — Đề xuất đường tín hiệu và chỉ áp dụng sau khi xác nhận.
- [ ] M113 — Soundcheck cả ban cùng lúc, đo lại sau khi chỉnh.
- [ ] M114 — Đối chiếu mic RTA với tín hiệu USB để nhận diện đặc tính phòng.
- [ ] M115 — Báo mức sẵn sàng biểu diễn, nguyên nhân bị chặn và cách xử lý.

## 1.3 · Phối âm theo bài hát · M116–123

- [ ] M116 — Nhận biết thời điểm bắt đầu và kết thúc bài hát.
- [ ] M117 — Nhận diện thể loại nhạc và giữ cấu hình hiện tại khi chưa chắc chắn.
- [ ] M118 — Nhận diện đoạn mở đầu, phiên khúc, điệp khúc, solo và kết bài.
- [ ] M119 — Điều chỉnh bản phối theo từng đoạn với chuyển mức mượt.
- [ ] M120 — Ưu tiên giọng hát khi nhạc cụ lấn lời. Dự kiến làm sớm trong 1.2.
- [ ] M121 — Nhận diện và làm nổi bật nhạc cụ đang solo.
- [ ] M122 — Điều chỉnh vang và delay theo bài hát, nhịp độ và cách hát.
- [ ] M123 — Giữ cân bằng tổng thể và sắc thái mạnh nhẹ của ban nhạc.

## 1.4 · Cá nhân hóa · M124–130

- [ ] M124 — Học sở thích âm thanh cá nhân từ bản phối được chấp nhận.
- [ ] M125 — Lưu đặc điểm giọng và cách xử lý cho từng ca sĩ.
- [ ] M126 — Ghi nhớ nhạc cụ và nhạc công.
- [ ] M127 — Quản lý nhiều địa điểm và lịch sử đo phòng.
- [ ] M128 — Học từ thao tác chỉnh fader được người dùng giữ lại.
- [ ] M129 — Tiếp nhận đánh giá thích hoặc không thích.
- [ ] M130 — Đề xuất cấu hình cũ khi quay lại địa điểm đã lưu.

## 1.5 · Giao diện tối giản · M131–138

- [ ] M131 — Tự điền thiết lập ban đầu và chỉ hỏi khi còn thiếu dữ liệu.
- [ ] M132 — Thay đổi màn hình chính theo trạng thái kết nối, đo, chạy và phục hồi.
- [ ] M133 — Chọn chất âm bằng từ ngữ đời thường. Bốn thanh chỉnh gồm giọng hát, nhạc nền, độ vang và âm trầm.
- [ ] M134 — Dùng một núm để giới hạn mức can thiệp của AI.
- [ ] M135 — Hiểu lệnh giọng nói tiếng Việt tự nhiên hơn.
- [ ] M136 — Trò chuyện với AI để giải thích và yêu cầu thay đổi bản phối.
- [ ] M137 — Chỉ hiện thao tác phù hợp với tình huống, giữ nút dừng dễ thấy.
- [ ] M138 — Điều khiển đơn giản từ điện thoại.

## 1.6 · Ổn định và an toàn · M139–148

- [ ] M139 — Đánh giá chất lượng bản phối bằng chỉ số có thể kiểm tra.
- [ ] M140 — Phát hiện mất nguồn, lỗi micro và dấu hiệu lỗi dây.
- [ ] M141 — Phân biệt tiếng hú với nốt ngân của nhạc cụ.
- [ ] M142 — Cảnh báo sớm nguy cơ hú trước khi tăng mạnh.
- [ ] M143 — Phát hiện thay đổi bất lợi và hoàn tác trong giới hạn đã duyệt.
- [ ] M144 — Theo dõi CPU, RAM, USB và độ trễ.
- [ ] M145 — Phục hồi phiên sau sự cố ứng dụng, xác minh trạng thái mixer trước khi ghi.
- [ ] M146 — Kiểm thử biểu diễn liên tục nhiều giờ.
- [ ] M147 — Hiệu chuẩn và kiểm thử XR18 thật trên macOS và Windows.
- [ ] M148 — Đánh giá độ ổn định và điều kiện phát hành.

## 2.0 · Kỹ thuật viên âm thanh AI · M149–158

- [ ] M149 — Tách nguồn bằng AI để hỗ trợ phân tích.
- [ ] M150 — Huấn luyện mô hình nhận diện nhạc cụ chuyên biệt.
- [ ] M151 — Đánh giá độ rõ lời hát và cân bằng phổ.
- [ ] M152 — So sánh âm thanh trên mixer với âm thanh trong phòng theo thời gian thực.
- [ ] M153 — Phối Monitor riêng theo nhu cầu từng nhạc công.
- [ ] M154 — Cân chỉnh theo nhiều vị trí nghe.
- [ ] M155 — Thích ứng với số lượng khán giả và thay đổi âm học.
- [ ] M156 — Tạo bản phối riêng cho livestream và loa hội trường.
- [ ] M157 — Tổng hợp báo cáo sau buổi diễn.
- [ ] M158 — Đánh giá và phát hành SoundMan AI 2.0.

Cập nhật sau mỗi mốc, ghi rõ nền tảng, kết quả mô phỏng và kiểm chứng phần cứng. [Phương án cũ sau M100](ROADMAP-legacy-101-150.md) chỉ dùng để tham khảo.

---

## Lịch sử M51 và hỗ trợ đa nền tảng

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

## Kiểm chứng phần cứng còn lại

1. Đã thêm đường thu Windows ASIO, giữ Capture.m cho Mac. Cần thử driver và XR18 thật. Xác minh 48 kHz, đủ 18 đầu vào đồng bộ, đúng ánh xạ mic RTA, Main và USB, xử lý mất thiết bị. Chặn chức năng chưa hỗ trợ và báo rõ trên UI.
2. Kiểm tra độc lập OSC chỉ đọc, sau đó thử ghi có phê duyệt trên bàn thử đã tắt loa, đọc lại, kiểm tra mất kết nối và khôi phục. Không dùng kết quả mô phỏng để xác nhận phần cứng.

## Lịch sử M52–100

Trước bản 1.1, bốn mục chính là AI Live, Phân tích, Hồ sơ và Cài đặt. Giao diện tiếng Việt, mặc định người mới, ưu tiên giọng hát trong ban nhạc live, FX Send dùng chung. Từ M44 chỉ triển khai, không tạo thêm tài liệu hướng dẫn nếu chưa được yêu cầu.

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

- [x] M84 — Ghi lại thao tác chỉnh âm thanh của chuyên gia khi được cho phép.
- [x] M85 — Học cách chỉnh EQ, Compressor và Fader từ dữ liệu đã duyệt.
- [x] M86 — So sánh bản phối của AI với bản phối của chuyên gia.
- [ ] M87 — Huấn luyện mô hình AI bằng các bản thu đa kênh thực tế được phép sử dụng.
- [x] M88 — Xây dựng thư viện phong cách phối âm.
- [x] M89 — Cá nhân hóa bản phối theo ban nhạc, ca sĩ và địa điểm.
- [x] M90 — Đánh giá và cải thiện mô hình sau mỗi chương trình dựa trên dữ liệu đã duyệt.

M90 • AI Live → Học từ chuyên gia. Shadow chỉ đọc một kênh, lấy mẫu XR18 khoảng 4 giây/lần. Học cục bộ từ các phiên đã duyệt bằng hồi quy theo mẫu gần nhất, tách Mẫu, WAV và XR18. M87 đã có đường phân tích WAV và kiểm thử tín hiệu tổng hợp, chưa có bộ thu thực tế được duyệt để đánh giá. Chưa xác minh XR18 thật hoặc Windows cho M90.

### 9. M91–100 · Vận hành chương trình thông minh

- [x] M91 — Quản lý danh sách bài hát (Setlist).
- [x] M92 — Tự động chuyển Scene theo bài hát.
- [x] M93 — Điều khiển bằng giọng nói tiếng Việt.
- [x] M94 — Vận hành tự động trong giới hạn an toàn, cho phép người dùng khóa thông số hoặc dừng AI bất kỳ lúc nào.
- [x] M95 — Tích hợp trợ lý AI giải thích và tư vấn kỹ thuật âm thanh.

M91–95 • AI Live → Chương trình. Cảnh theo bài dùng thể loại, BPM và độ vang cho bộ xử lý FX hiện có. Không nạp toàn bộ scene phần cứng. Whisper nhận tiếng Việt cục bộ, cần tải mô hình lần đầu trên máy mới. Trợ lý dùng các quy tắc và kết quả phân tích trên máy. Chỉ chỉnh fader bằng lệnh trong mô phỏng. Đã thử giọng tổng hợp và AI Live mô phỏng trên Mac. Chưa thử mic thoại thật, XR18 thật hoặc Windows cho M95.

- [x] M96 — Ghi âm đa kênh và xuất bản phối sau chương trình.
- [x] M97 — Cho phép từng nhạc công điều khiển Monitor cá nhân.
- [x] M98 — Mở rộng hỗ trợ sang X32, M32 và các bàn trộn khác.
- [x] M99 — Đồng bộ hồ sơ và sao lưu cấu hình.
- [x] M100 — Phát hành SoundMan AI 1.0.

1.0.0 • Bản phân phối cục bộ macOS Apple Silicon (.pkg, ký ad hoc cho ứng dụng) và Windows x64 (.zip tự chứa). Chưa công bố lên dịch vụ bên ngoài. Đã kiểm thử trên Mac và với OSC mô phỏng. Windows và mixer thật cần kiểm chứng riêng.

- M96 thu 18 kênh USB liên tục theo phần 5 phút khi chạy AI Live hoặc chỉ thu. Xuất lại stereo từ CH 01–16 với bản phối hiện tại.
- M97 mỗi Bus có phiên HTTPS riêng, mã riêng và giới hạn Send. Không tự mở Send đang tắt trên XR18.
- M98 chỉ đọc fader và bật/tắt của dòng X32/M32, X AIR và M AIR. Chưa hỗ trợ tự ghi hoặc thu đa kênh cho các mixer ngoài XR18.
- M99 đồng bộ thủ công qua thư mục chung. Nhập hồ sơ hoàn tất và các tệp chưa có, giữ bản cục bộ khi xung đột. Không đồng bộ bản ghi âm, khóa truy cập hay nhật ký phục hồi mixer.
