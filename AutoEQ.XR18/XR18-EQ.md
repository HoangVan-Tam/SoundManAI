# Đọc, ghi và phục hồi EQ XR18

Đã đối chiếu [giao thức X AIR](https://media.discopiu.com/files/2022/3/25/864756-original.pdf), [địa chỉ OSC](https://schwiftything.com/blogs/code-tips-tricks/x-air-m-air-osc-commands), [sơ đồ XR18](https://github.com/ramzed/xr18-mcp/blob/HEAD/src/xr18_mcp/xair.py) và [công thức quy đổi](https://github.com/ramzed/xr18-mcp/blob/HEAD/src/xr18_mcp/model.py). Chưa xác nhận trên bàn trộn thật. [Kiểm tra với X AIR Edit](COMMISSIONING.md) trước khi áp dụng, đặc biệt là Q trên Bus 1.

Dùng UDP 10024, truy vấn không đối số. /xinfo trả về thông tin nhận dạng. /config/buslink/1-2 phải bằng 0 khi ghi Bus 1. Ghép tiền tố /lr/eq/ hoặc /bus/1/eq/ với hậu tố bên dưới. n từ 1 đến 6 và u là giá trị chuẩn hóa từ 0 đến 1.

| Hậu tố | Kiểu | Ý nghĩa |
|---|---|---|
| mode | int32 | Chỉ đọc, 0 PEQ, 1 GEQ, 2 TEQ |
| on | int32 | 0 tắt, 1 bật |
| n/type | int32 | 0 LCut, 1 LShv, 2 PEQ, 3 VEQ, 4 HShv, 5 HCut |
| n/f | float32 | Hz = 20 × 1000^u |
| n/g | float32 | dB = 30u − 15 |
| n/q | float32 | Q = 10 × 0,03^u |

1. Tắt tiếng ampli, sao lưu cảnh và ngừng chỉnh từ các thiết bị khác. Trong **EQ XR18**, chọn đúng đầu ra, **Đọc EQ**, đối chiếu sáu dải rồi **Lưu bản gốc**. Bản sao chỉ bao gồm EQ đầu ra.
2. Chọn **Áp dụng**, **Xem trước**, kiểm tra từng thông số và xác nhận một lần. Ứng dụng kiểm tra lại thiết bị và trạng thái, đọc lại từng trường vừa ghi và đối chiếu toàn bộ khi kết thúc. Đọc lại OSC chỉ xác minh trạng thái số.
3. Khi mất mạng hoặc ghi dở, giữ loa tắt tiếng. Kết nối lại đúng thiết bị, đọc EQ và xem trước **Phục hồi**. Nếu có xung đột, kiểm tra thủ công trong X AIR Edit. Không xóa lịch sử để bỏ qua cảnh báo.
4. **Hoàn tác** quay lại trạng thái trước giao dịch đã xác minh. **Khôi phục bản gốc** dùng bản sao ban đầu. Xác nhận riêng và đối chiếu cả hai đầu ra trước khi mở loa.

## Biên dịch và kiểm thử

```sh
dotnet restore AutoEQ.slnx --source https://api.nuget.org/v3/index.json
dotnet build AutoEQ.slnx --no-restore
dotnet test AutoEQ.slnx --no-build
./run-macos.sh
```
