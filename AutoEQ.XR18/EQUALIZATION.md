# Tối ưu EQ tham số

Sau khi [đo đáp tuyến](MEASUREMENT.md), mở **EQ tự động**, chọn từng đường loa và giới hạn dải cần xử lý. Bắt đầu với mức tăng tối đa 0 dB. Xem đường dự đoán, sai số trước và sau cùng các vùng triệt tiêu trước khi [ghi EQ](XR18-EQ.md). Đo lại để kiểm chứng.

Độ nghiêng 0 và mức trầm 0 cho mục tiêu phẳng. Có thể thử −0,5 dB mỗi quãng tám, tăng trầm 2 dB với điểm chuyển 100 Hz. Giới hạn tương ứng là ±3 dB mỗi quãng tám, ±9 dB và 20–500 Hz. Đường mục tiêu neo theo trung vị chênh lệch nên không cân bằng mức tuyệt đối giữa hai loa.

- Bộ tối ưu lấy trung bình công suất theo 1/24 quãng tám, yêu cầu độ kết hợp từ 0,8 và tín hiệu cao hơn nền ít nhất 10 dB. Cần tối thiểu tám điểm tin cậy, tám ô có dữ liệu, phủ 65% dải logarit và khoảng trống không quá 1/4 quãng tám.
- Báo đỉnh và vùng lõm từ 1,5 dB. Điểm thấp hơn mục tiêu hoặc trung vị lân cận ít nhất 9 dB được bảo vệ. Nếu có vùng triệt tiêu được bảo vệ hoặc điểm bị loại trong dải, bộ tối ưu khóa tăng mức.
- Mỗi bước thử lưới Q và mức cách nhau 0,25 dB, ưu tiên ít dải, Q thấp và ít tăng. Tâm cách nhau ít nhất 1/8 quãng tám. Tối đa bốn dải, −6 đến +2 dB, Q từ 0,5 đến 8. Kiểm tra tổng mức tăng và độ cắt kết hợp. Mô phỏng chuỗi biquad có thể dừng sớm. Kiểm tra thêm ngoài dải vì bộ lọc ảnh hưởng cả tần số lân cận.

## Biên dịch và kiểm thử

```sh
dotnet restore AutoEQ.slnx --source https://api.nuget.org/v3/index.json
dotnet build AutoEQ.slnx --no-restore
dotnet test AutoEQ.slnx --no-build
./run-macos.sh
```
