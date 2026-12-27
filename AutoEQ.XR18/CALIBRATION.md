# Hiệu chuẩn và quản lý hồ sơ

1. Sao lưu cảnh trong X AIR Edit, kiểm tra đúng bàn trộn trên LAN và USB. [Đối chiếu OSC](COMMISSIONING.md) trên cả hai đầu ra. Bắt đầu với PEQ gốc và Bus 1 độc lập.
2. Trong **Hiệu chuẩn**, kiểm tra mic, dừng thu RTA rồi chọn thiết bị, cổng, mức phát thấp nhất và tệp hiệu chuẩn. Dùng [tham chiếu cố định](ALIGNMENT.md). Kiểm tra cách ly khi ampli tắt tiếng. Đặt mục tiêu riêng cho hai đường loa và tạo hồ sơ.
3. Xác nhận riêng lượt phát ban đầu. Trình hướng dẫn đo loa chính, siêu trầm và cả hai. Giữ nguyên mic và độ lợi. Xem [đề xuất PEQ](EQUALIZATION.md) từng đường.
4. Tắt tiếng loa, đọc kỹ thay đổi và xác nhận từng lần ghi. Nếu bị ngắt, làm theo [hướng dẫn phục hồi](XR18-EQ.md) trước khi tiếp tục.
5. Kiểm tra lại đường phát trước khi cho phép đo kiểm. So sánh sai số đo trước và sau trên các ô hợp lệ, xem đáp tuyến tổng và lưu hồ sơ. Có thể mở hồ sơ khác để so sánh. Việc mở hồ sơ không tự phát âm hay ghi EQ. Nạp lại EQ hoặc khôi phục bản gốc cần xem trước và xác nhận.

Dùng nút dừng khi cần hủy. Mở lại bản nháp và kiểm tra trạng thái thực tế trước khi tiếp tục. Khi thay đổi cấu hình hoặc vị trí mic, bắt đầu lượt đo mới. Đóng ứng dụng trước khi sao lưu cả profiles.sqlite3 và thư mục XR18 trong ~/Library/Application Support/AutoEQ. Hồ sơ chứa dữ liệu đo và định danh thiết bị, không chứa bản ghi âm mic thô.

## Biên dịch và kiểm thử

```sh
dotnet restore AutoEQ.slnx --source https://api.nuget.org/v3/index.json
dotnet build AutoEQ.slnx --no-restore
dotnet test AutoEQ.slnx --no-build
mkdir -p bin
xcrun clang -Wall -Werror -fobjc-arc tests/AutoEQ.Audio.Tests/NativeRing.m \
  -framework Foundation -framework AVFoundation -framework AudioToolbox \
  -framework CoreAudio -o bin/native-test
bin/native-test
./run-macos.sh
```
