# Đo đáp tuyến tần số

Sao lưu cảnh, tắt tiếng ampli và giữ nút ngắt âm trong tầm tay. Kiểm tra phân tần, giới hạn bảo vệ và độ lợi trước khi phát. Mức số không xác định độ lớn âm thanh tại vị trí nghe. Không thử khi đang biểu diễn.

1. [Kiểm tra USB](AUDIO.md) rồi dừng thu RTA. Trong X AIR Edit, định tuyến một kênh phát USB chỉ đến loa chính LR và một kênh khác chỉ đến Bus 1 của loa siêu trầm có bảo vệ. Tắt các đường gửi chéo. Không đưa mic hoặc tín hiệu thu trở lại đường phát.
2. Trong **Đáp tuyến**, chọn XR18 18×18 ở 48 kHz. Cổng vào và ra được đánh số từ 1 theo phía máy Mac. Chọn cổng mic và cổng tham chiếu riêng. Tham chiếu phải là bản sao cùng cực, chưa xử lý, lấy trước bộ xử lý loa. Khi đo cả hai loa hoặc dùng trình hiệu chuẩn, dùng [đường tham chiếu cố định](ALIGNMENT.md).
3. Khi ampli còn tắt tiếng, thử đưa hai bản sao giống nhau vào hai cổng thu, bỏ hiệu chuẩn mic và bắt đầu ở −54 dBFS đỉnh. Kỳ vọng gần 0 dB, 0° và độ kết hợp gần 1. Thử nút dừng và Escape. Kiểm tra từng đường bằng đồng hồ bàn trộn.
4. Trả cổng thu về mic. Giữ nguyên vị trí mic, độ lợi và độ trễ tham chiếu. Chỉ bật loa sau khi kiểm tra cách ly. Xác nhận phát nhiễu hồng từng lượt cho loa chính và loa siêu trầm. Nếu không dùng đường cố định, lấy tham chiếu từ nguồn đang phát.
5. Hai tín hiệu thu đồng bộ dùng để ước lượng hàm truyền H1 từ phổ chéo và phổ công suất tham chiếu. Xem biên độ, pha và độ kết hợp. Điểm thiếu có thể do tín hiệu kém hoặc ngoài phạm vi hiệu chuẩn. Khi hủy hay lỗi, biểu đồ vẫn giữ lượt thành công gần nhất.

## Tệp hiệu chuẩn mic

Dùng văn bản hai cột Hz và dB, tần số dương tăng dần, phân cách bằng khoảng trắng hoặc dấu phẩy. Trong tệp dùng dấu chấm thập phân. Bỏ qua dòng trống và dòng bắt đầu bằng #, ; hoặc *. Cộng nếu tệp chứa mức bù, trừ nếu chứa sai lệch đo của mic. Nội suy dB theo logarit tần số. Tệp ba cột cần bỏ cột pha. Không áp dụng độ nhạy tuyệt đối hay hiệu chuẩn pha.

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
