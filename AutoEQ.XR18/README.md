# AutoEQ XR18 trên macOS

[Milestone 43 • AI Vocal Engineer](AI-LIVE-43.html) · Bản 0.45.0. Chạy `./run-macos.sh --ai`, chọn **Mô phỏng → AI Vocal Engineer**. Quét và thử từng nguồn, lưu giọng, đo cả ban rồi kiểm tra khóa trước khi duyệt. Chọn tự dừng hoặc tiếp tục Live sau báo cáo. [Báo cáo mô phỏng](BAO-CAO-GIONG-43.txt). Cao độ và đặc điểm phổ là ước tính. Chưa nghiệm thu XR18 thật. Nghe rít cần hạ đường gây hú tại bàn, Esc không tắt loa.

[Milestone 42 • Auto Soundcheck](AI-LIVE-42.html) · Bản 0.44.0. Chạy `./run-macos.sh --ai`, chọn **Mô phỏng → Auto Soundcheck**. Quét nguồn, thử từng kênh, đo cả ban, kiểm tra khóa và xác nhận trước khi cân. Gain đầu vào chỉ được gợi ý. Phiên tự kết thúc sau bốn lượt chỉnh có giới hạn, một lượt chờ và một lượt đo lại nếu không có sự cố. [Xem báo cáo mẫu](BAO-CAO-MAU-42.txt). Chưa nghiệm thu XR18 thật. Esc dừng điều khiển, không tắt loa hay hoàn tác.

[Milestone 41 • Bảng điều khiển kỹ sư âm thanh](AI-LIVE-41.html) · Bản 0.43.0. Dùng `./run-macos.sh --ai`, chọn **Mô phỏng → Chống hú thích ứng → Đo thử 4 giây → Bảng điều khiển**. Bấm CH để xem lý do và chọn khóa. Mỗi CH có 18 khóa phối âm và một khóa chống hú. Mỗi Bus có khóa cắt riêng. Khóa trước khi xác nhận hoặc thêm khi máy rảnh giữa các lượt. Dừng và xử lý lịch sử trước khi mở khóa. Chưa nghiệm thu XR18 thật. Esc dừng phiên, không tắt loa hay hoàn tác.

[Milestone 40 • Chống hú thích ứng](AI-LIVE-40.html) · Bản 0.42.0. Chạy `./run-macos.sh --ai`, chọn **Mô phỏng → Chống hú thích ứng → Sân khấu 01**. Bộ dò phân tích đỉnh phổ và lịch sử theo đường, cảnh báo sớm, giữ EQ khi nghi tiếng nhạc và chọn mức cắt 0,5 hoặc 1 dB, Q 6,5 hoặc 7,5. Hồ sơ tách theo IP và tám ô sân khấu. Mô phỏng lưu riêng. Chưa nghiệm thu trên XR18 thật. Nếu nghe rít, hạ ngay đường gây hú trên bàn. Esc không tắt loa.

[Milestone 39 • Chống hú đa tần và tự tiếp tục](AI-LIVE-39.html) · Bản 0.41.0. Chạy `./run-macos.sh --ai`, chọn **Mô phỏng → Đa tần + tự tiếp tục**. Mỗi EQ mic hoặc Monitor Bus 1–6 có tối đa hai lần cắt riêng. Sau 10 giây tín hiệu ổn định và kiểm tra EQ, máy thu lượt mới và khóa tăng đến hết phiên. Chưa nghiệm thu trên XR18 thật. Nếu nghe rít, hạ đường gây hú tại bàn ngay. Esc không tắt loa.

[Milestone 38 • Phối âm và chống hú](AI-LIVE-38.html) · Bản 0.40.0. Chạy `dotnet restore AutoEQ.slnx` rồi `./run-macos.sh --ai`. Chọn Toàn diện + chống hú trong mô phỏng. Đích thật phải chọn riêng từng mic hoặc Bus. Cảnh báo khóa phối âm đến hết phiên. Esc không tắt loa. Chưa nghiệm thu trên XR18 thật.

[Milestone 37 • AI Live toàn diện](AI-LIVE-37.html) · Bản 0.39.0. Chạy `dotnet restore AutoEQ.slnx` rồi `./run-macos.sh --ai`. Mặc định mô phỏng. Chọn Toàn diện • 18 thông số. Dùng chung lượt đo, xử lý theo từng kênh và hoàn tác chung. Giữ cấu hình định tuyến, Auto và bộ lọc sidechain. Chưa nghiệm thu trên XR18 thật.

[Milestone 36 • Nén và Gate nâng cao](AI-LIVE-36.html) · Bản 0.38.0. Chạy `dotnet restore AutoEQ.slnx` rồi `./run-macos.sh --ai`. Mặc định mô phỏng. Chọn Nén và Gate nâng cao để chỉnh thời gian riêng cho hai bộ, Ratio, Makeup Gain và Range. Giữ nguyên ngưỡng và bản phối. Chưa nghiệm thu trên XR18 thật.

[Milestone 35 • Phối hợp 5 chức năng](AI-LIVE-35.html) · Bản 0.37.0. Chạy `dotnet restore AutoEQ.slnx` rồi `./run-macos.sh --ai`. Mặc định mô phỏng. Chọn Phối hợp 5 chức năng để dùng chung lượt đo và lịch sử hoàn tác cho EQ, fader, FX Send, ngưỡng Compressor và Gate. Chưa nghiệm thu trên XR18 thật.

[Milestone 34 • Compressor và Noise Gate](AI-LIVE-34.html) · Bản 0.36.0. Chạy `dotnet restore AutoEQ.slnx` rồi `./run-macos.sh --ai`. Chọn Compressor + Gate ở AI Live. Ngưỡng theo vai trò và mức USB trước xử lý, chỉ dùng các bộ đang bật. Mặc định mô phỏng. Chưa nghiệm thu trên XR18 thật.

[Milestone 33 • AI Live tăng và giảm](AI-LIVE-33.html) · Bản 0.35.0. Chạy `dotnet restore AutoEQ.slnx` rồi `./run-macos.sh --ai`. Mặc định chỉ giảm. Chọn Tăng và giảm trước khi đo để cho phép bù tối đa +0,5 dB mỗi thông số mỗi kênh trong phiên. Kiểm tra bằng mô phỏng trước khi thử tại phòng. Chưa nghiệm thu trên XR18 thật.

[Milestone 32 • AI Live](AI-LIVE.html) · Bản 0.34.0. Sau khi chạy `dotnet restore AutoEQ.slnx`, mở `./run-macos.sh --ai`. YAMNet ONNX chạy cục bộ với Microsoft.ML.OnnxRuntime 1.23.2. Giữ nguyên thư mục src/AutoEQ.Audio/Yamnet và các giấy phép đi kèm. Mặc định mô phỏng. Khi chạy thật cần nguồn USB riêng trùng số CH, Main mono và mic RTA trên cùng XR18. Chỉ giảm có giới hạn sau duyệt, chưa xác minh trên mixer thật.

[Milestone 31 • Phối ban nhạc live](PHOI-AM.html) · Chạy `./run-macos.sh --band` sau khi thiết lập. Bản 0.33.0 đo 6 giây, ước đoán nguồn, ưu tiên hát chính, duyệt EQ, fader và FX Send chung rồi xác minh từng kênh. Phải chọn trước reverb trên bàn. Mặc định mô phỏng. Đường cong fader và thông số FX cần được kiểm tra trên đúng firmware XR18 trước khi dùng. Không thêm gói NuGet.

[Milestone 21–30 • Buổi diễn](BUOI-DIEN.html) · Chạy `./run-macos.sh --stage` sau khi thiết lập. Phiên bản 0.32.0 theo dõi 2–16 mic, kiểm tra nguồn và âm lọt, cảnh báo, lưu mức theo giây và xuất ZIP cục bộ. Thẻ này chỉ đọc, không phát âm hay ghi EQ. Không cần thêm gói NuGet. [Xem báo cáo mẫu](BUOI-DIEN-MAU.html). Chưa nghiệm thu trên XR18 thật.

[Milestone 19–20 • Thử cổng và so sánh phiên](THU-CONG-VA-SO-SANH.html) · Chạy `./run-macos.sh --multi` rồi cuộn xuống hàng M19 trong thẻ Nhiều mic. Bản 0.22.0 so sánh mức nói sau khi đo nền và đối chiếu hai nhật ký SQLite. [Xem báo cáo mẫu](SO-SANH-MAU.html). Không cần thêm gói NuGet cho ứng dụng. Chưa nghiệm thu USB trên XR18 thật.

[Milestone 17–18 • Cấu hình nhóm, thử chỉ nghe và báo cáo](THU-MIC-VA-BAO-CAO.html) · Chạy `./run-macos.sh --multi`, cuộn xuống phần Cấu hình nhóm trong thẻ Nhiều mic. Bản 0.20.0 gồm M16–18. Dùng SQLite sẵn có, không thêm gói NuGet cho ứng dụng. Đọc [báo cáo mô phỏng](BAO-CAO-MAU.html). Chưa nghiệm thu XR18 thật.

[Milestone 16 • Chống hú nhiều mic](NHIEU-MIC.html) · Chạy `./run-macos.sh --multi`. So sánh 2–16 nguồn trong cùng khung, yêu cầu chênh 6 dB qua ba lượt, giới hạn 1 dB mỗi đích, không ghi LR trực tiếp. Thực hành hai đỉnh và trùng âm trước khi kiểm tra với bàn thật.

[Milestone 15 • Chống hú từng mic và loa monitor](MIC-MONITOR.html) · Chạy `./run-macos.sh --anti`. Chọn **Ghi EQ vào** trong thẻ Tự chống hú. Mỗi phiên chỉ chỉnh một đích, gồm lựa chọn Loa chính LR, Kênh mic 01–16 hoặc Bus 1–6. Kiểm tra riêng nguồn Mic USB và đường loa. Bus 1 dùng chung lịch sử với Sub. Không ghi khi ghép stereo. Mặc định mô phỏng, chưa nghiệm thu thiết bị thật.

[Milestone 14 • Tự chống hú](TU-CHONG-HU.html) · Chạy `./run-macos.sh --anti` để thử mô phỏng. Sau khi duyệt, ứng dụng tự giảm 1 dB mỗi dải trên toàn bộ Main LR, mặc định một dải, tối đa hai. Nếu hú, xử lý ngay tại bàn. Esc không tắt loa hay hoàn nguyên. Chưa nghiệm thu phần cứng.

[Milestone 13 • Live Auto EQ](LIVE-AUTO-EQ.html) · Chạy `./run-macos.sh --auto` để thử mô phỏng. Chỉ cắt Main LR sau khi duyệt phiên, 0,5 dB mỗi lần, tối đa 2 dB/dải và 3 dB tổng. Esc không tắt loa hay trả EQ. Chưa nghiệm thu XR18 thật.

[Milestone 12 • Chống hú và thử bộ lọc có xác nhận](CHONG-HU.html) · Chạy `./run-macos.sh --feedback` sau khi thiết lập. Chọn **Thử mô phỏng** để thực hành không phát âm thanh. Nếu nghe hú, xử lý ngay tại bàn trộn. Dừng • Esc không tắt loa. Cắt thật chỉ tác động Main LR khi được duyệt. Chưa nghiệm thu phần cứng.

[Milestone 11 • Trợ lý EQ và giải thích từng vùng tần số](TRO-LY.html) · Chạy `./run-macos.sh --assistant` sau khi thiết lập. Chọn **Ví dụ • Hai đỉnh dư** để học không cần thiết bị, hoặc phân tích ba đoạn của phiên Nhạc. Trợ lý chỉ tư vấn, không ghi EQ. Chưa nghiệm thu trên phần cứng.

[Milestone 10 • Đáp tuyến bằng nhạc đang phát](NHAC.html) · Chạy `./run-macos.sh --music` sau khi thiết lập. Chọn **Thử mô phỏng** nếu chưa có XR18. Với thiết bị thật, cần hai đường thu riêng trên cùng XR18, một đường tham chiếu chương trình và một mic. Thẻ Nhạc không tự phát tín hiệu hoặc ghi EQ. Chưa nghiệm thu trên phần cứng.

[Milestone 9 • Giám sát Live bằng tiếng Việt](LIVE.html) · Chạy `./run-macos.sh --live` sau khi thiết lập bên dưới. Chọn **Thử mô phỏng** nếu chưa có XR18. Phiên Live chỉ thu, không phát âm hoặc gửi thay đổi EQ. Cần kiểm chứng với phần cứng trước khi vận hành.

[Âm thanh cho người mới](AM-THANH-CAN-BAN.html) · [PDF](AM-THANH-CAN-BAN.pdf) · [Word](AM-THANH-CAN-BAN.docx)

[Sổ tay chi tiết theo từng màn hình và phiếu ghi tại chỗ](HUONG-DAN.html) · Mở trong trình duyệt, nhấn ⌘P để in hoặc lưu PDF.

Ứng dụng khởi động với kết nối OSC và thu âm đều tắt. Chưa nghiệm thu trên XR18 thật. Xem [biên bản](BENCH-RESULTS.md) và [quy trình kiểm tra](COMMISSIONING.md) trước khi phát âm hoặc ghi EQ. Chạy `./run-macos.sh --commission` để mở thẻ **Kiểm tra**.

1. Mở **Kết nối bàn trộn**, nhập IPv4 của XR18 trên mạng nội bộ. Đối chiếu tên máy, mẫu và phiên bản phần mềm với X AIR Edit. Theo [giao thức X AIR](https://media.discopiu.com/files/2022/3/25/864756-original.pdf), ứng dụng dùng UDP 10024, truy vấn /xinfo và đăng ký /xremote. Kiểm tra quyền mạng nội bộ và tường lửa nếu không có phản hồi.
2. Xác nhận [đường thu USB](AUDIO.md) và quan sát [phổ thời gian thực](RTA.md).
3. Thiết lập [đo đáp tuyến](MEASUREMENT.md) và [căn chỉnh loa chính với loa siêu trầm](ALIGNMENT.md).
4. Xem [đề xuất EQ](EQUALIZATION.md), kiểm tra [ghi và phục hồi EQ](XR18-EQ.md) hoặc dùng [trình hiệu chuẩn và hồ sơ](CALIBRATION.md).

Ứng dụng không tự thay đổi định tuyến, nguồn ảo hay lưu toàn bộ cảnh. Sao lưu cảnh bằng X AIR Edit trước khi thử.

Máy này dùng .NET SDK 10.0.405 arm64 và Xcode Command Line Tools. Trên máy Mac khác, cài .NET 10 SDK phù hợp, mở thư mục chứa AutoEQ.slnx và chạy từ dòng dotnet --version. Bản ký cục bộ cần môi trường .NET. Khởi chạy bằng tập lệnh để tìm đúng thư viện.

## Biên dịch và kiểm thử

```sh
cd /Users/tamhoang/Projects/SoundMan
export DOTNET_ROOT="$PWD/.dotnet" DOTNET_CLI_HOME="$PWD/.dotnet"
export PATH="$DOTNET_ROOT:$PATH"
cd AutoEQ.XR18
dotnet --version
dotnet restore AutoEQ.slnx --source https://api.nuget.org/v3/index.json
dotnet build AutoEQ.slnx --no-restore
dotnet test AutoEQ.slnx --no-build
./run-macos.sh
```

## Tệp nguồn

```text
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/AutoEQ.slnx
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/Directory.Build.props
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/run-macos.sh
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/src/AutoEQ.App/AlignmentPanel.cs
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/src/AutoEQ.App/AnalyzerPanel.cs
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/src/AutoEQ.App/AudioPanel.cs
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/src/AutoEQ.App/AutoEQ.App.csproj
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/src/AutoEQ.App/BenchCheck.cs
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/src/AutoEQ.App/CalibrationPanel.cs
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/src/AutoEQ.App/CommissionPanel.cs
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/src/AutoEQ.App/EqualizerPanel.cs
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/src/AutoEQ.App/Info.plist
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/src/AutoEQ.App/MeasurementPanel.cs
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/src/AutoEQ.App/MixerEqPanel.cs
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/src/AutoEQ.App/ProfileChart.cs
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/src/AutoEQ.App/Program.cs
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/src/AutoEQ.App/VietnameseUi.cs
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/src/AutoEQ.Application/AlignmentSet.cs
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/src/AutoEQ.Application/AutoEQ.Application.csproj
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/src/AutoEQ.Application/IAudioCapture.cs
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/src/AutoEQ.Application/IMixerConnection.cs
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/src/AutoEQ.Audio/AutoEQ.Audio.csproj
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/src/AutoEQ.Audio/Capture.m
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/src/AutoEQ.Audio/CoreAudioCapture.cs
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/src/AutoEQ.Audio/LevelMeter.cs
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/src/AutoEQ.Audio/SpectrumAnalyzer.cs
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/src/AutoEQ.Calibration/AutoEQ.Calibration.csproj
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/src/AutoEQ.Calibration/CalibrationWorkflow.cs
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/src/AutoEQ.Calibration/Diagnostics.cs
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/src/AutoEQ.Calibration/Profile.cs
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/src/AutoEQ.Calibration/ProfileStore.cs
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/src/AutoEQ.Calibration/Vietnamese.cs
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/src/AutoEQ.DSP/AlignmentAnalyzer.cs
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/src/AutoEQ.DSP/AutoEQ.DSP.csproj
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/src/AutoEQ.DSP/MeasurementDsp.cs
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/src/AutoEQ.DSP/PeakingBiquad.cs
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/src/AutoEQ.DSP/PeqOptimizer.cs
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/src/AutoEQ.Domain/Alignment.cs
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/src/AutoEQ.Domain/AutoEQ.Domain.csproj
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/src/AutoEQ.Domain/Equalization.cs
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/src/AutoEQ.Domain/Measurement.cs
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/src/AutoEQ.Domain/Mixer.cs
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/src/AutoEQ.Domain/VietnameseNames.cs
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/src/AutoEQ.XR18/AutoEQ.XR18.csproj
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/src/AutoEQ.XR18/EqController.cs
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/src/AutoEQ.XR18/EqProtocol.cs
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/src/AutoEQ.XR18/Osc.cs
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/src/AutoEQ.XR18/VietnameseActions.cs
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/src/AutoEQ.XR18/Xr18Connection.cs
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/tests/AutoEQ.Audio.Tests/AlignmentSetTests.cs
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/tests/AutoEQ.Audio.Tests/AudioTests.cs
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/tests/AutoEQ.Audio.Tests/AutoEQ.Audio.Tests.csproj
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/tests/AutoEQ.Audio.Tests/NativeRing.m
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/tests/AutoEQ.Audio.Tests/SpectrumTests.cs
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/tests/AutoEQ.Calibration.Tests/AutoEQ.Calibration.Tests.csproj
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/tests/AutoEQ.Calibration.Tests/CommissionTests.cs
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/tests/AutoEQ.Calibration.Tests/WorkflowTests.cs
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/tests/AutoEQ.DSP.Tests/AlignmentTests.cs
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/tests/AutoEQ.DSP.Tests/AutoEQ.DSP.Tests.csproj
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/tests/AutoEQ.DSP.Tests/EqualizationTests.cs
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/tests/AutoEQ.DSP.Tests/MeasurementTests.cs
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/tests/AutoEQ.XR18.Tests/AutoEQ.XR18.Tests.csproj
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/tests/AutoEQ.XR18.Tests/ConnectionTests.cs
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/tests/AutoEQ.XR18.Tests/EqTests.cs
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/src/AutoEQ.Audio/MusicAnalyzer.cs
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/src/AutoEQ.App/MusicPanel.cs
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/tests/AutoEQ.Audio.Tests/MusicTests.cs
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/src/AutoEQ.App/AssistantPanel.cs
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/src/AutoEQ.DSP/EqAdvisor.cs
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/tests/AutoEQ.DSP.Tests/AdvisorTests.cs
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/src/AutoEQ.App/FeedbackPanel.cs
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/src/AutoEQ.Audio/FeedbackDetector.cs
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/src/AutoEQ.XR18/FeedbackEq.cs
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/tests/AutoEQ.Audio.Tests/FeedbackTests.cs
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/LIVE-AUTO-EQ.html
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/src/AutoEQ.App/AutoPanel.cs
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/src/AutoEQ.DSP/AutoDecision.cs
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/src/AutoEQ.XR18/AutoSession.cs
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/src/AutoEQ.XR18/PracticeMixer.cs
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/tests/AutoEQ.DSP.Tests/AutoDecisionTests.cs
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/TU-CHONG-HU.html
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/src/AutoEQ.App/AutoPanel.Anti.cs
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/src/AutoEQ.Audio/AntiFeedback.cs
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/MIC-MONITOR.html
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/NHIEU-MIC.html
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/src/AutoEQ.Audio/FeedbackArray.cs
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/src/AutoEQ.App/GroupPanel.cs
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/src/AutoEQ.XR18/GroupFeedback.cs
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/tests/AutoEQ.Audio.Tests/FeedbackArrayTests.cs
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/THU-MIC-VA-BAO-CAO.html
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/BAO-CAO-MAU.html
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/src/AutoEQ.App/GroupPanel.History.cs
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/src/AutoEQ.Calibration/GroupStore.cs
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/tests/AutoEQ.Calibration.Tests/GroupStoreTests.cs
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/THU-CONG-VA-SO-SANH.html
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/SO-SANH-MAU.html
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/src/AutoEQ.App/GroupPanel.Check.cs
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/src/AutoEQ.Audio/MicCheck.cs
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/src/AutoEQ.Calibration/GroupComparison.cs
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/tests/AutoEQ.Audio.Tests/MicCheckTests.cs
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/tests/AutoEQ.Calibration.Tests/GroupStoreTests.cs
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/BUOI-DIEN.html
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/BUOI-DIEN-MAU.html
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/BUOI-DIEN-MAU.zip
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/src/AutoEQ.App/StagePanel.cs
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/src/AutoEQ.Audio/StageSession.cs
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/src/AutoEQ.Audio/StageFiles.cs
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/tests/AutoEQ.Audio.Tests/StageTests.cs
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/PHOI-AM.html
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/src/AutoEQ.App/BandPanel.cs
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/src/AutoEQ.Domain/BandMix.cs
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/src/AutoEQ.Audio/InstrumentScan.cs
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/src/AutoEQ.XR18/BandDesk.cs
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/tests/AutoEQ.Audio.Tests/InstrumentTests.cs
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/tests/AutoEQ.XR18.Tests/BandTests.cs
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/AI-LIVE.html
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/src/AutoEQ.App/RoomPanel.cs
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/src/AutoEQ.Audio/RoomLive.cs
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/src/AutoEQ.XR18/LiveBand.cs
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/src/AutoEQ.Audio/YamnetModel.cs
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/tests/AutoEQ.Audio.Tests/RoomTests.cs
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/tests/AutoEQ.XR18.Tests/LiveBandTests.cs
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/tests/AutoEQ.Audio.Tests/YamnetTests.cs
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/AI-LIVE-33.html
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/tests/AutoEQ.XR18.Tests/TwoWayTests.cs
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/AI-LIVE-34.html
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/src/AutoEQ.Domain/Dynamics.cs
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/src/AutoEQ.XR18/LiveDynamics.cs
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/tests/AutoEQ.XR18.Tests/DynamicsTests.cs
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/AI-LIVE-35.html
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/tests/AutoEQ.XR18.Tests/FullLiveTests.cs
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/AI-LIVE-36.html
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/src/AutoEQ.XR18/Timing.cs
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/tests/AutoEQ.XR18.Tests/TimingTests.cs
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/AI-LIVE-37.html
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/tests/AutoEQ.XR18.Tests/CompleteLiveTests.cs
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/AI-LIVE-38.html
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/src/AutoEQ.Audio/RoomWatch.cs
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/src/AutoEQ.XR18/Shield.cs
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/tests/AutoEQ.Audio.Tests/RoomWatchTests.cs
/Users/tamhoang/Projects/SoundMan/AutoEQ.XR18/tests/AutoEQ.XR18.Tests/ShieldTests.cs
```
