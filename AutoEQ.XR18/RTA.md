# Phân tích phổ thời gian thực

Trong **USB và RTA**, [chọn cổng mic](AUDIO.md), đặt kích thước FFT, thời gian lấy trung bình và độ làm mượt trước khi thu. Dừng thu để đổi cấu hình. Cuộn xuống để xem đồ thị ScottPlot.

MathNet.Numerics tính FFT với cửa sổ Hann, bước dịch nửa cửa sổ. Mặc định dùng 8192 điểm, 500 ms và 1/12 quãng tám. Ở 48 kHz, khoảng cách giữa hai ô là 48000/N Hz. Cửa sổ 1024 điểm cần khoảng 21 ms, 8192 điểm cần 171 ms và 32768 điểm cần 683 ms. Chọn cửa sổ dài cho âm trầm. Màn hình cập nhật tối đa khoảng 20 lần mỗi giây.

Làm mượt 1/3 hoặc 1/12 quãng tám lấy trung bình công suất trong dải tương ứng. Dải hẹp có thể chỉ chứa một ô. Phần mềm tìm tối đa ba đỉnh trên −100 dBFS trong khoảng 20 Hz đến 20 kHz từ phổ trung bình chưa làm mượt, rồi nội suy parabol trên thang logarit. Vì vậy đỉnh báo cáo có thể cao hơn đường hiển thị.

Để kiểm tra bằng tín hiệu điện đã cách ly, tắt làm mượt và lấy trung bình, chọn 8192 điểm. Sóng sin 1500 Hz có biên độ đỉnh bằng nửa toàn thang tại USB sẽ cho khoảng −6,02 dBFS ở đỉnh và −9,03 dBFS RMS.

## Biên dịch và kiểm thử

```sh
dotnet build AutoEQ.slnx --no-restore
dotnet test tests/AutoEQ.Audio.Tests --no-build
dotnet test tests/AutoEQ.XR18.Tests --no-build
./run-macos.sh
```
