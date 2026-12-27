# Thu âm USB 48 kHz

1. Cài công cụ theo [README](README.md). Cắm USB, chọn chế độ 18×18 và đặt 48 kHz trên XR18. Kiểm tra trong tiện ích Thiết lập MIDI âm thanh của macOS.
2. Trong **USB và RTA**, quét thiết bị, chọn XR18 và cổng thu. Cổng 16 là giá trị ban đầu. Trong X AIR Edit, xác nhận đường gửi USB thực sự của XLR 16 bằng [phép thử nguồn riêng](COMMISSIONING.md). Ngắt mọi đường đưa mic đo ra loa.
3. Bắt đầu thu và cấp [quyền micrô](https://developer.apple.com/documentation/bundleresources/information-property-list/nsmicrophoneusagedescription). Nếu đã từ chối, mở Cài đặt hệ thống → Quyền riêng tư & Bảo mật → Micrô. Sau khi ký lại ứng dụng, macOS có thể hỏi lại.
4. Theo dõi RMS, đỉnh và số khối bị mất. Đơn vị dBFS biểu diễn mức số. Khi tín hiệu quá nhỏ, quá tải, mất khối hoặc sai tần số lấy mẫu, dừng thu, kiểm tra độ lợi, dây USB và đồng hồ thiết bị rồi thử lại.

Capture.m dùng [AUHAL](https://developer.apple.com/library/archive/technotes/tn2091/_index.html) với Float32 xen kẽ. Khi giám sát, đầu phát bị tắt. Bộ đệm vòng chứa 16 khối, tối đa 8192 khung mỗi khối. Khi đầy, bộ thu đếm khối bỏ qua. Luồng xử lý chuyển dữ liệu sang .NET. Ứng dụng không đổi thiết bị mặc định hay đồng hồ hệ thống.

## Biên dịch và kiểm thử

```sh
dotnet test tests/AutoEQ.Audio.Tests --no-build
dotnet test tests/AutoEQ.XR18.Tests --no-build
mkdir -p bin
xcrun clang -Wall -Werror -fobjc-arc tests/AutoEQ.Audio.Tests/NativeRing.m \
  -framework Foundation -framework AVFoundation -framework AudioToolbox \
  -framework CoreAudio -o bin/native-test
bin/native-test
```
