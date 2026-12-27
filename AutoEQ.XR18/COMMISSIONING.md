# Kiểm tra AutoEQ với XR18 trên macOS

Phiên bản này có thẻ **Kiểm tra**. Thẻ này không phát nhiễu hồng. Kiểm tra USB chỉ thu tín hiệu đầu vào. Đọc OSC và so sánh thông số không thay đổi EQ. Chỉ nút **Thử và hoàn tác** trong thẻ này mới gửi lệnh thay đổi EQ.

## Mở ứng dụng

Trên máy đã cài SDK trong thư mục dự án, chạy

```sh
cd /Users/tamhoang/Projects/SoundMan/AutoEQ.XR18
./run-macos.sh --commission
```

Nếu giải nén mã nguồn ở máy khác, cài .NET 10 SDK và Xcode Command Line Tools trước. Trong thư mục chứa AutoEQ.slnx, chạy

```sh
dotnet restore AutoEQ.slnx --source https://api.nuget.org/v3/index.json
./run-macos.sh --commission
```

Nếu chỉ muốn đọc thông tin qua dòng lệnh, thay phần địa chỉ trong ngoặc kép bằng IPv4 thực tế từ X AIR Edit.

```sh
./run-macos.sh --bench-read "IP_XR18"
```

Lệnh này liệt kê thiết bị USB, xác nhận danh tính XR18 và đọc toàn bộ EQ hai lần trên từng đường ra. Không có địa chỉ IP thì chỉ kiểm kê USB. Mã thoát 2 báo thiếu thiết bị hoặc có bước bị chặn. Mã 0 chỉ xác nhận cấu hình USB khả dụng và hai lần đọc OSC ổn định. Vẫn cần kiểm tra mic, đơn vị vật lý, trạng thái recovery và thử ghi có phê duyệt.

## A. Chuẩn bị khi có bàn trộn

1. Chọn thời điểm không có chương trình đang diễn ra. Lưu cảnh đầy đủ bằng X AIR Edit. Tắt tiếng tại ampli hoặc DSP phía sau bàn trộn và giữ nút tắt tiếng vật lý trong tầm tay. Không dựa vào tắt tiếng phần mềm. Dùng cảnh thử nghiệm riêng.
2. Nối USB trực tiếp. Đặt XR18 ở 48 kHz, 18 input và 18 output. Kết nối Mac vào cùng mạng riêng với XR18. Đối chiếu địa chỉ IP trong X AIR Edit. Kiểm tra thiết bị USB và bàn trộn trên LAN là cùng một máy.
3. Trong **Kết nối bàn trộn**, nhập IPv4 và nhấn **Kết nối**. Xác nhận tên, chế độl, phiên bản firmware. Thử USB và OSC độc lập được. Nếu chưa có bàn trộn, giữ trạng thái chưa kiểm tra.

## B. Kiểm tra XLR 16 và USB

1. Không gửi mic đo đến Main, Sub, monitor hoặc FX. Trong X AIR Edit kiểm tra USB Sends để xác định cổng ghi nhận tín hiệu từ XLR 16. Cổng này không nhất thiết là USB 16.
2. Trong **Kiểm tra**, chọn **Quét lại USB**, chọn XR18 và cổng **USB vào** dự kiến. Cấp quyền mic nếu macOS hỏi. Giữ yên các nguồn khác.
3. Nhấn **Thu nền • 3 giây** và giữ yên trong 3 giây. Sau đó chỉ nói gần mic XLR 16 khi nhấn **Thu nguồn riêng** trong 3 giây. Không gõ lên màng mic. Ứng dụng không phát âm thử.
4. Kiểm tra cổng mạnh nhất, RMS, đỉnh, độ tăng so với nền và chênh lệch với cổng mạnh thứ hai. Chỉ chấp nhận khi phần mềm báo **Đã xác nhận tín hiệu riêng** và bạn xác nhận đúng nguồn trong X AIR Edit. Lặp lại để loại trừ âm thanh ngẫu nhiên. Đổi USB vào và chạy lại cả hai bước để kiểm tra cổng tham chiếu bằng nguồn độc lập đã cách ly.
5. Mỗi lần thu cần 144.000 khung trên cả 18 cổng. Điều kiện chấp nhận là RMS nguồn mạnh nhất từ −70 dBFS, tăng ít nhất 12 dB, cách cổng thứ hai ít nhất 10 dB và đỉnh mọi cổng dưới −3 dBFS. Mất block, mẫu không hợp lệ, tín hiệu trùng cổng hoặc thiếu khoảng dự phòng đều cần kiểm tra lại. Đây là phép kiểm tra định tuyến với nguồn do người vận hành cách ly. Nó không chứng minh danh tính vật lý của mic hay hiệu chuẩn SPL.

## C. Đọc EQ và đối chiếu hệ số OSC

Thực hiện trọn quy trình cho **Loa chính LR**, sau đó cho **Bus 1**.

1. Trong **Kiểm tra**, chọn đường ra và nhấn **Đọc EQ hai lần**. Yêu cầu hai lượt đọc giống nhau. Đối chiếu chế độ, bật/tắt và sáu dải với X AIR Edit. Nếu có giao dịch dở dang, làm phần D trước.
2. Chỉ thử ghi khi PEQ đã bật, còn dải PEQ phẳng 0 dB, Bus 1 không liên kết và trạng thái ban đầu khớp với lịch sử. Ứng dụng không chuyển chế độ, không bật EQ đang bypass và không ghi đè bộ lọc đang hoạt động. Nếu đã áp dụng cấu hình khác, dùng quy trình khôi phục đã phê duyệt trước khi thử.
3. Nhập Hz, độ lợi dB và Q của dải được chỉ định từ X AIR Edit, dùng dấu phẩy hoặc dấu chấm thập phân. Chọn **Đối chiếu thông số**. Không sao chép số từ AutoEQ để tự xác nhận.
4. Nhấn **Xem phép thử**. Ứng dụng lưu bản gốc cho đường ra và hiển thị thay đổi. Xác nhận cảnh đã sao lưu, ampli vẫn tắt tiếng, đúng bàn trộn, đường ra và dải. Chỉ khi đủ điều kiện mới chọn ô xác nhận và nhấn **Thử và hoàn tác**.
5. Trong 20 giây, ghi lại ba giá trị thực tế đang hiển thị trên X AIR Edit. Không chỉnh EQ trong thời gian này. **Dừng / kết thúc chờ** hoặc Escape trong lúc giữ sẽ kết thúc sớm và bắt đầu hoàn tác đã phê duyệt. Giữ kết nối và không đóng ứng dụng cho tới khi kiểm tra xong.
6. Khi ứng dụng đã hoàn tác và đọc lại hai lần, đối chiếu toàn bộ trạng thái với ban đầu. Nhập ba giá trị đã ghi trong lúc thử để so sánh. Điểm thứ nhất dự kiến 200 Hz, −1 dB, Q 1. Điểm thứ hai 2.000 Hz, −2 dB, Q 4. Mỗi điểm phải được duyệt riêng. Có thể có sai số do nấc chỉnh. Dung sai đối chiếu là |ln(f nhập / f giải mã)| ≤ 0,025, độ lợi ±0,11 dB và Q ±giá trị lớn hơn giữa 0,055 và 4% Q.
7. Nếu lệch, dừng và giữ tắt tiếng. Không kết luận các hệ số đúng chỉ vì OSC đọc lại được số vừa gửi. Hai điểm là kiểm tra mẫu cho firmware và dải đã thử. Chưa thể suy ra độ chính xác mọi dải, mọi nấc và mọi firmware. Xem [bảng tham số](XR18-EQ.md).

## D. Phục hồi

- Không cố tình rút cáp để thử lỗi. Không có cam kết giao dịch nguyên tử qua UDP. Chờ xác nhận phục hồi trước khi bỏ tắt tiếng.
- Nếu mất kết nối, đóng app hoặc dừng giữa các lệnh ghi, giữ tắt tiếng và kết nối lại đúng bàn trộn. Mở **EQ XR18**, chọn đúng đường ra rồi **Đọc EQ**. Không có lệnh nào tự phát lại khi kết nối lại.
- Nếu còn giao dịch dở dang, chọn **Phục hồi**, **Xem trước** và xem kỹ đích trước khi xác nhận. Nếu phép thử đã ghi xong nhưng chưa hoàn tác, kiểm tra và dùng **Hoàn tác** nếu đích đúng bản gốc. Nếu giao dịch Hoàn tác bị ngắt, Phục hồi có thể đưa về trạng thái có bộ lọc thử. Đọc lại và kiểm tra có cần Hoàn tác thêm hay không.
- Nếu có thay đổi ngoài dự kiến, không ghi đè. Đối chiếu cảnh đã sao lưu và nhật ký theo [hướng dẫn phục hồi](XR18-EQ.md). Sau cùng đọc lại hai lần trong Kiểm tra và đối chiếu X AIR Edit. Chỉ khi cả hai đường ra đúng bản gốc mới xem xét bỏ tắt tiếng.

## Nhật ký và mã nguồn

Ứng dụng lưu nhật ký JSONL theo phiên trong thư mục Diagnostics của AutoEQ. Đường dẫn hiện ở cuối thẻ. Lệnh --bench-read lưu tại thư mục chạy. Nhật ký chứa thông tin thiết bị, địa chỉ IP, giá trị OSC, các mức âm và quan sát do người vận hành nhập. Không lưu âm thanh. Không chia sẻ công khai nhật ký có thông tin nhận dạng. Trạng thái “Đã phê duyệt” chỉ là phê duyệt. Cần có cả bản ghi “Đã áp dụng và khôi phục” và “Trùng khớp” cho từng điểm trước khi kết luận.

Không cần thêm gói NuGet. Diagnostics.cs phân tích block PCM, so sánh giá trị và điều phối phép thử có hoàn tác. CommissionPanel.cs hiển thị các bước. BenchCheck.cs cung cấp chế độ chỉ đọc. Program.cs quản lý việc dừng và loại trừ các tác vụ đồng thời. CommissionTests.cs dùng dữ liệu kiểm thử riêng. Danh sách đường dẫn đầy đủ trong [README](README.md).

```sh
dotnet build AutoEQ.slnx --no-restore
dotnet test AutoEQ.slnx --no-build -m:1
./run-macos.sh --build-only
codesign --verify 'bin/AutoEQ XR18 M13.app'
```
