# AutoEQ XR18 • Biên bản kiểm tra ngày 25/12/2026

**Trạng thái phần cứng — Chưa xác nhận.** Người vận hành cho biết hiện chưa có XR18 ở gần. Không có dữ liệu đo từ bàn trộn thật.

| Hạng mục | Kết quả |
|---|---|
| Kiểm kê macOS USB và âm thanh | Không thấy XR18 |
| Kiểm kê CoreAudio bằng công cụ dòng lệnh và giao diện | 0 thiết bị XR18 trong cả hai lượt |
| Tìm XR18 trên LAN | Broadcast chung báo không có route. Lượt /xinfo trên Wi-Fi hiện tại nhận 0 phản hồi trong 2 giây. Không có IPv4 để kiểm tra trực tiếp. |
| Đọc Main LR và Bus 1 thật | Chưa chạy |
| Hz, độ lợi, Q so với X AIR Edit | Chưa chạy |
| XLR 16, USB và thu tín hiệu mic | Chưa chạy |
| Áp dụng, hoàn tác và phục hồi phần cứng | Chưa chạy |
| Ghi lên bàn trộn, phát âm, thu mic thật | Không thực hiện |
| Build Debug và Release | 0 lỗi, 0 cảnh báo |
| xUnit | 76 đạt, gồm 20 Audio, 12 Calibration, 24 DSP và 20 XR18 |
| Thử callback native với bộ đệm kiểm thử | Đạt |
| Kiểm tra chữ ký cục bộ và khởi động app | Đạt |

Kết quả phần mềm bao gồm kiểm thử mất kết nối, lỗi ghi dở, hoàn tác và đối chiếu ánh xạ cổng trên dữ liệu kiểm thử. Không dùng các kết quả đó để thay cho nghiệm thu trên phần cứng. Thực hiện [quy trình Kiểm tra](COMMISSIONING.md) khi có thiết bị.
