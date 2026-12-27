# Căn chỉnh loa chính và loa siêu trầm

Trong **Đáp tuyến**, đặt ba cổng phát USB riêng. Cổng loa chính chỉ cấp LR, cổng siêu trầm chỉ cấp Bus 1, cổng thứ ba chỉ cấp kênh tham chiếu. Kênh tham chiếu không được gửi đến loa, tai nghe kiểm âm, hiệu ứng hoặc bus. Thu bản sao chưa xử lý, không đảo cực của kênh này vào một cổng cố định. Không cộng hai đường loa làm tham chiếu. Cổng mic phải độc lập.

1. Khi ampli tắt tiếng, kiểm tra trên bàn trộn từng tổ hợp loa với tham chiếu. Thử dừng và Escape. Mức tham chiếu phải ổn định. Dành thêm khoảng dự phòng khi hai loa cùng phát.
2. Theo [quy trình đo](MEASUREMENT.md), đo loa chính, loa siêu trầm rồi cả hai. Giữ nguyên vị trí mic, cấu hình, mức và đường tham chiếu.
3. Trong **Căn chỉnh**, nhập tần số phân tần và xem vùng giao nhau, tổng đo thực tế, pha tương đối và độ trễ nhóm trong dải. Nếu dữ liệu yếu hoặc kết quả không rõ, đo lại trước khi thay đổi. Kiểm tra thêm ở nhiều vị trí nghe.

Độ trễ tương đối không cho biết độ trễ tuyệt đối hay cực tính dây loa. [Bảng lệnh X AIR](https://schwiftything.com/blogs/code-tips-tricks/x-air-m-air-osc-commands) chưa xác nhận các lệnh căn chỉnh đầu ra cần thiết. Ứng dụng chỉ đề xuất. Nếu cần chỉnh trễ, cực tính hay phân tần, dùng DSP loa ngoài đã kiểm chứng và đo lại cả ba lượt.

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
