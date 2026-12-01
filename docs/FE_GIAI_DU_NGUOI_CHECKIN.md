# Hướng dẫn FE: Giải đủ người, điểm danh giải, lấp người demo

> **Cập nhật 01/12/2026:** phần điểm danh (mục 3, 4) đã đổi sang điểm danh theo từng trận, trọng tài không còn điểm danh (thay bằng nhân sự `CHECKIN`). Xem `docs/FE_DIEM_DANH_THEO_TRAN.md`.

> Cập nhật BE ngày 25/11/2026. Không đổi URL cũ, chỉ thêm trường và 1 API demo.

## 1. Tóm tắt các việc

| # | Việc | BE đã làm | FE cần làm |
|---|---|---|---|
| 1 | Giải đủ người thì làm mờ nút đăng ký | Thêm `isFull`, `isRegistrationOpen` = false khi đủ, lọc giải đủ khỏi tìm "còn nhận đăng ký" | Làm mờ nút khi `isFull` hoặc `!isRegistrationOpen` |
| 2 | Trọng tài điểm danh thủ công | Mở quyền điểm danh cho trọng tài, Admin | Hiện màn điểm danh cho trọng tài |
| 3 | QR người chơi chưa bị làm mờ sau điểm danh | Thêm `isCheckedIn` vào vé + gửi thông báo cho người chơi | Làm mờ QR khi `isCheckedIn`, tải lại vé khi nhận thông báo |
| 4 | API sinh người chơi cho giải (demo) | `POST /api/v1/seeder/tournaments/{id}/fill-participants` | Gọi từ công cụ test (Swagger / Postman), không cần UI |
| 5 | QR check-in ở mục Giải đấu không thấy mã | Đã có sẵn từ trước | Gọi API vé và vẽ QR (mục 4) |

## 2. Giải đủ người

### Trường mới

| Trường | Có ở | Mô tả |
|---|---|---|
| `isFull` | Danh sách giải, tìm giải, chi tiết giải, giải của tôi (BTC), giải tôi đã đăng ký | `true` khi số suất đã đăng ký đạt `maxParticipants` |
| `isRegistrationOpen` | Như trên | Nay là `false` cả khi giải đã đủ người (trước chỉ xét trạng thái và hạn đăng ký) |
| `registeredCount` | Chi tiết giải | Số suất đã đăng ký, cùng đơn vị với `maxParticipants` |

**Lưu ý giải đội (PREMADE_TEAMS):** `maxParticipants` là số **đội**. `currentParticipants` ở chi tiết giải vẫn đếm **từng người** (để không đổi nghĩa cũ). Muốn so với `maxParticipants` hoặc hiện "x / y đội" thì dùng `registeredCount`.

### Tìm giải còn nhận đăng ký

`GET /api/v1/tournaments/search?registrationOpen=true`: nay không trả giải đã đủ người.

### FE nên

- Làm mờ / ẩn nút "Đăng ký" khi `isFull = true` hoặc `isRegistrationOpen = false`.
- Hiện nhãn "Đã đủ người" khi `isFull = true`.
- Vẫn hiện toast theo `message` nếu đăng ký trả 400 "Bảng đấu đã đủ số lượng ... đăng ký tối đa!" (trường hợp 2 người bấm cùng lúc).

## 3. Điểm danh giải: POST /api/v1/tournaments/{id}/check-in

Body (1 trong 2): `{ "participantId": "..." }` (thủ công) hoặc `{ "qrCode": "TN-..." }` (quét mã).

**Người được điểm danh (đã đổi):**

- Ban tổ chức của giải.
- Admin (trước đây bị chặn, nay đã mở).
- **Trọng tài** có tài khoản trong danh sách nhân sự của giải (mới). Không cần được phân công trận. Hết quyền khi giải kết thúc / bị hủy.

Người khác: 403 "Chỉ Ban tổ chức, Quản trị viên hoặc trọng tài của giải mới được điểm danh."

Các lỗi khác giữ như cũ: 400 "Người tham gia này đã được điểm danh trước đó.", 400 chưa thanh toán, 404 không tìm thấy.

Danh sách người để điểm danh thủ công: lấy từ chi tiết giải (`participants`), mỗi người có `isCheckedIn`.

## 4. Vé QR của người chơi

| API | Trường |
|---|---|
| `GET /api/v1/tournaments/{id}/qr-ticket` | `qrCode`, **`isCheckedIn` (mới)**, `paymentStatus` |
| `GET /api/v1/tournaments/my-registrations` | `qrCode`, **`isCheckedIn` (mới)** cho từng giải |

- Vẽ mã QR từ `qrCode` (dạng `TN-xxxx`). Trên DB, tất cả lượt đăng ký đều đã có mã.
- **Làm mờ mã + hiện "Đã điểm danh"** khi `isCheckedIn = true` (cũ: `paymentStatus = CHECKED_IN`, vẫn dùng được).
- Khi điểm danh xong, BE gửi thông báo cho người chơi (SignalR + trong app): tiêu đề "Đã điểm danh giải đấu", `referenceId` là id giải. FE nhận thông báo này thì tải lại vé để làm mờ ngay; nếu không, tải lại khi mở màn vé.

## 5. Lấp người demo: POST /api/v1/seeder/tournaments/{id}/fill-participants?count=N

Dùng để test sinh nhánh đấu, xếp lịch, ghi điểm khi giải thiếu người.

- Chỉ Admin gọi được (token Admin).
- Chỉ chạy khi BE ở môi trường Development, hoặc server bật cấu hình `Seed:TournamentFillEnabled = true` (trên Render: biến môi trường `Seed__TournamentFillEnabled=true`). Chưa bật thì trả 404.
- Giải phải đã duyệt, đang mở đăng ký, không bị khóa.
- `count` bỏ trống = lấp đủ suất còn trống (tối đa 128 mỗi lần).
- Giải đơn: lấy tài khoản người chơi có sẵn chưa đăng ký giải (không lấy BTC, nhân sự giải).
- Giải đội: lấy đội có sẵn cùng môn, đủ số thành viên tối thiểu, chưa đăng ký; thêm cả đội.
- Không tạo tài khoản mới, **không trừ ví**, bỏ qua điều kiện Elo. Hủy giải không hoàn tiền cho các suất demo này (vì không có giao dịch).

Response `data`: `added` (số người / đội đã thêm), `addedUsers`, `requested`, `registeredBefore`, `maxParticipants`.

| Status | Message |
|---|---|
| 200 | Đã thêm N người / đội vào giải (có thể kèm "còn thiếu ..." nếu không đủ tài khoản / đội) |
| 400 | Giải đã đủ suất. / Chỉ lấp người cho giải đã duyệt... / Không còn người / đội nào phù hợp... |
| 404 | Giải không tồn tại hoặc tính năng chưa bật |

## 6. Việc FE còn lại (đã nêu trước)

- Bỏ màn quản lý giữ ca / đặt sân riêng cho giải; form tạo giải đã chọn ca (`courtSlotIds`), Admin duyệt là ca tự khóa. Chỉ giữ màn xem lịch sân của giải (`GET /tournaments/{id}/court-schedule`).
- Màn Admin duyệt giải: hiện `courtReservation.conflicts` (ca bị khách đặt trong lúc chờ duyệt).
- AI chatbot chỉ đọc, không sửa thông tin người dùng: nếu người dùng hỏi sửa thông tin thì hướng dẫn / dẫn tới trang hồ sơ.
