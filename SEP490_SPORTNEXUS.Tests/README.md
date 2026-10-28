# SEP490_SPORTNEXUS.Tests

Unit test tầng Service + Helper của backend SportNexus (xUnit, .NET 10), dùng làm dữ liệu cho Report 5 – Unit Test.

- 361 hàm, 1.538 test case. Mỗi method test là 1 UTCID, gắn `[UT(function, N/A/B, tiền điều kiện, đầu vào, kết quả, thông báo, exception)]`.
- Phủ 317/317 hàm của các interface service, 41 hàm Helper và 2 lớp đẩy thông báo SignalR / FCM.
- Chạy trên PostgreSQL thật. Mỗi lớp test có database riêng, sao chép từ DB mẫu `ut_template`.
- Dịch vụ ngoài (PayOS, Firebase, FCM, Gemini, Cloudinary, SMTP, SignalR) dùng bản giả, không gọi mạng thật.

## Chuẩn bị (1 lần)

Cần PostgreSQL có PostGIS, **không dùng DB dùng chung (Neon)**. Mặc định: `Host=localhost;Port=5440;Username=postgres`.

```bash
psql -h localhost -p 5440 -U postgres -c "CREATE DATABASE ut_template"
dotnet ef database update --project SEP490_SPORTNEXUS.Repositories --startup-project SEP490_SPORTNEXUS_BE --connection "Host=localhost;Port=5440;Username=postgres;Database=ut_template"
```

Khi có migration mới, chạy lại lệnh `dotnet ef database update` cho `ut_template`.

Biến môi trường (tùy chọn):

| Biến | Mặc định | Ý nghĩa |
|---|---|---|
| `UT_PG` | `Host=localhost;Port=5440;Username=postgres` | Máy chủ PostgreSQL để test |
| `UT_TEMPLATE` | `ut_template` | DB mẫu đã chạy đủ migration |

## Chạy test

```bash
cd SEP490_SPORTNEXUS.Tests
dotnet test
```

Hai case đang Failed là lỗi thật của BE (xem `report/defects.json`):

- `AccountServiceTests.GetAllAsync_02`: danh sách tài khoản của Admin vẫn có tài khoản đã xóa.
- `TeamServiceTests.GetTeamTournamentsAsync_01`: lịch sử giải của đội bị lặp theo số thành viên.

## Sinh lại file Excel Report 5

```bash
bash report/run.sh
```

Kết quả ở `TestResults/report/Report5_Unit Test.xlsx` (mở bằng Excel rồi lưu dạng `.xls` nếu cần).

- `report/template.xlsx`: mẫu FPT. `report/modules.json`: nhóm module, mô tả, tiền điều kiện từng hàm.
- Thêm hàm mới thì sinh lại `modules.json`: `python report/gen_modules.py <meta.json> report/modules.json SEP490_SPORTNEXUS.Services SEP490_SPORTNEXUS_BE/Hubs` rồi `python report/fn_desc.py report/modules.json` (bổ sung mô tả trong `fn_desc.py`).
- `HelperTests.cs` sinh từ `report/gen_helper_tests.py`.
