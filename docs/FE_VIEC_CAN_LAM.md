# Danh sách việc FE cần làm sau các thay đổi BE

> Tổng hợp ngày 25/11/2026. Mỗi mục ghi màn hình, API và việc cần sửa. Chi tiết API xem các file hướng dẫn riêng ở cuối tài liệu.
> Mức ưu tiên: **Cao** = đang lỗi / chặn test; **Vừa** = tính năng mới cần có; **Thấp** = cải thiện hiển thị.

## 1. Bảng tổng hợp

| # | Màn hình | Việc FE | Ưu tiên |
|---|---|---|---|
| 1 | Đặt sân chia tiền | Gửi `participantIds` (id tài khoản) + `isSplitPayment: true` khi tạo đơn; hiện đơn chờ góp cho người được mời | Cao |
| 2 | Chấm Fair Play | Gọi đúng URL, lấy `contextId` từ pending-ratings, hiện message lỗi | Cao |
| 3 | Vé QR giải đấu | Hiện mã QR từ API vé; làm mờ khi `isCheckedIn` | Cao |
| 4 | Đăng ký giải | Làm mờ nút khi `isFull` hoặc `!isRegistrationOpen` | Cao |
| 5 | Ghi điểm trận | Ẩn / hiện nút theo `canScore`; trọng tài chỉ ghi trận được phân công | Cao |
| 6 | Form tạo giải | Chọn từng ca trống, gửi `courtSlotIds` | Vừa |
| 7 | Admin duyệt giải | Hiện `courtReservation.conflicts` sau khi duyệt | Vừa |
| 8 | Quản lý giải (BTC) | Bỏ màn giữ ca thủ công; giữ màn xem lịch sân của giải | Vừa |
| 9 | Sơ đồ / lịch thi đấu | Hiện tên trọng tài (`officials`) | Vừa |
| 10 | Điểm danh giải | Cho trọng tài vào màn điểm danh | Vừa |
| 11 | Dashboard chủ sân, Admin | Thêm biểu đồ doanh thu theo sân, so sánh quý | Vừa |
| 12 | Cơ sở bị tạm ngưng | Hiện nhãn `isSuspended`, hiện message khi bị chặn | Vừa |
| 13 | Toàn app | Đổi chữ "đ / VNĐ / tiền ảo" thành "Điểm" ở phần FE tự viết | Thấp |
| 14 | AI chatbot | Không cần sửa; AI chỉ đọc, không sửa thông tin | Thấp |
| 15 | Test | Dùng API lấp người demo khi cần giải đủ người | Công cụ |

## 2. Chi tiết từng việc

### 1. Đặt sân chia tiền (Cao)

Lỗi đã gặp: thêm bạn để chia tiền nhưng bạn không thấy gì, vì đơn bị tạo thành đơn thường.

- Tìm bạn: `GET /api/accounts/lookup?phone=...` lấy `id`.
- Tạo đơn: `POST /api/v1/bookings` với `participantIds: [id]` và `isSplitPayment: true`. Kiểm tra response `data.isSplitPayment = true`.
- Không thêm bạn sau khi đơn đã thanh toán đủ (BE trả 400); phải chọn bạn ngay lúc tạo đơn.
- Người được mời: lấy đơn từ `my-bookings` / `upcoming`. Hiện nút "Góp tiền" khi `myRole = Participant`, `bookingStatus = PENDING`, `myPaymentStatus = PENDING`; nút gọi `POST /bookings/{id}/join`.
- Chi tiết đơn: hiện hạn góp, ai đã góp / chưa góp (`participants[].paymentStatus`).
- Host: nút "Trả thay phần còn thiếu" gọi `POST /bookings/{id}/pay-remaining`.

### 2. Chấm Fair Play (Cao)

Lỗi đã gặp: hết ca bấm chấm không có phản ứng. BE chạy đúng, nhiều khả năng FE không hiện lỗi.

- Danh sách cần chấm: `GET /api/v1/fair-play/pending-ratings` (lấy `contextId`, `players[]`).
- Chấm: `POST /api/v1/reviews/fair-play` (không phải `/fair-play/...`).
- Hiện toast theo `message` cho mọi response khác 201. Lỗi hay gặp: 403 vì một trong hai người chưa check-in.
- Chấm 1-2 sao bắt buộc chọn lý do (`GET /api/v1/reviews/fair-play/reasons`).

### 3. Vé QR giải đấu (Cao)

- Lấy vé: `GET /api/v1/tournaments/{id}/qr-ticket` hoặc `qrCode` trong `GET /api/v1/tournaments/my-registrations`; vẽ QR từ `qrCode` (dạng `TN-...`).
- Làm mờ mã + nhãn "Đã điểm danh" khi `isCheckedIn = true`.
- Khi nhận thông báo "Đã điểm danh giải đấu" (SignalR) thì tải lại vé.

### 4. Đăng ký giải (Cao)

- Làm mờ / ẩn nút "Đăng ký" khi `isFull = true` hoặc `isRegistrationOpen = false`; hiện nhãn "Đã đủ người".
- Giải đội: hiện "x / y đội" bằng `registeredCount` / `maxParticipants` (không dùng `currentParticipants`, vì trường này đếm từng người).

### 5. Ghi điểm trận (Cao)

- Chi tiết trận `GET /api/v1/matches/{id}` có `canScore`: chỉ hiện nút ghi điểm khi `true`.
- `PUT /api/v1/matches/{id}/score` nay chỉ cho BTC, Admin và trọng tài được phân công đúng trận; người khác 403 (hiện message).
- Màn "Trận của tôi" của trọng tài (`GET /api/v1/tournaments/my-staff-matches`): API vẫn trả mọi trận của giải; **chỉ hiện nút ghi điểm cho trận `isAssignedOfficial = true`**.

### 6. Form tạo giải (Vừa)

- Chọn ngày + buổi, gọi `GET /api/v1/facilities/{facilityId}/availability?date=...&categoryId=...`.
- Cho tick các ca có `slot.isBookable = true`, nằm trong buổi đã chọn.
- Gửi trong mỗi dòng `requestedSchedule`: `courtSlotIds: [...]` (không cần `courtCount`).
- Bắt lỗi 400 (ca không còn trống, ngoài buổi...) và tải lại lịch.

### 7. Admin duyệt giải (Vừa)

- `PATCH /api/v1/admin/tournaments/{id}/approve`: response có `courtReservation`.
- Hiện toast theo `message` ("Đã khóa X ca...").
- Nếu `courtReservation.conflicts` khác rỗng: hiện bảng ca bị khách đặt trong lúc chờ duyệt (sân, giờ, lý do, `bookingId`) để Admin báo BTC / chủ sân.

### 8. Quản lý giải của BTC (Vừa)

- Bỏ màn giữ ca / đặt sân riêng cho giải (ca đã chọn trong form và tự khóa khi Admin duyệt).
- Giữ màn xem lịch sân của giải: `GET /api/v1/tournaments/{id}/court-schedule`.
- API `court-blocks` vẫn còn: chỉ dùng khi cần giữ thêm ca hoặc đổi ca bị trùng (có thể để trong menu nâng cao).

### 9. Sơ đồ / lịch thi đấu (Vừa)

- Mỗi trận có `officials: [{ staffId, fullName, accountId }]` ở `bracket`, `court-schedule`, chi tiết trận. Hiện tên trọng tài dưới mỗi trận.
- Xếp lịch tự động (`POST /tournaments/{id}/auto-schedule`) đã tự chia trọng tài; hiện message trả về (số trận chưa có trọng tài).

### 10. Điểm danh giải (Vừa)

- `POST /api/v1/tournaments/{id}/check-in` nay cho trọng tài và Admin gọi (trước chỉ BTC). Hiện màn điểm danh cho trọng tài trong tab giải đấu.
  **Đã thay (01/12/2026):** trọng tài không còn điểm danh; nhân sự `CHECKIN` điểm danh theo từng trận. Xem `docs/FE_DIEM_DANH_THEO_TRAN.md`.
- Điểm danh thủ công: gửi `participantId`; quét mã: gửi `qrCode`. Sau khi thành công, cập nhật `isCheckedIn` trong danh sách.

### 11. Dashboard (Vừa)

- Chủ sân: `GET /api/v1/owner/dashboard/revenue-by-court` trả `[{ courtName, revenue }]` cho biểu đồ cột doanh thu theo sân (query giống dashboard chủ sân hiện tại).
- Admin: `GET /api/v1/admin/dashboard/quarter-comparison` trả `currentQuarter`, `previousQuarter` (mỗi quý: `label`, `from`, `to`, `revenue`, `bookings`) và `growthPercent`. So sánh cùng số ngày của hai quý.

### 12. Cơ sở bị tạm ngưng (Vừa)

- Cơ sở có báo cáo khách quá 48h chưa xử lý sẽ bị tạm ngưng tự động; Admin xử lý báo cáo thì mở lại.
- Response cơ sở có `isSuspended`: hiện nhãn "Tạm ngưng" ở trang cơ sở, danh sách cơ sở (Admin, chủ sân).
- Khi tạm ngưng: người chơi đặt sân và chủ sân rút tiền bị 400 kèm message; FE hiện message, có thể làm mờ nút đặt sân khi `isSuspended = true`.

### 13. Đổi đơn vị sang "Điểm" (Thấp)

- Thông báo / message từ BE đã đổi sang "Điểm" (vd "Bạn đã nạp thành công 100,000 Điểm").
- FE rà các chữ tự viết: "đ", "VNĐ", "tiền ảo" đổi thành "Điểm".

### 14. AI chatbot (Thấp)

- AI chỉ tìm sân, tìm kèo, tìm giải, gợi ý tạo kèo và hướng dẫn; không sửa thông tin người dùng (cố ý, để an toàn).
- Nếu muốn: khi AI trả lời hướng dẫn sửa thông tin, FE thêm nút dẫn tới trang hồ sơ.

### 15. Lấp người demo khi test (Công cụ)

- `POST /api/v1/seeder/tournaments/{id}/fill-participants?count=N` (token Admin), gọi từ Swagger / Postman, không cần UI.
- Trên Render cần biến môi trường `Seed__TournamentFillEnabled=true`, nếu không API trả 404.

## 3. Thứ tự đề xuất

- **Đợt 1 (sửa lỗi đang gặp):** mục 1, 2, 3, 4, 5.
- **Đợt 2 (luồng giải đấu mới):** mục 6, 7, 8, 9, 10.
- **Đợt 3:** mục 11, 12, 13.

## 4. Lưu ý chung

- Mọi response lỗi (400 / 403 / 404 / 409) đều có `message` tiếng Việt: FE nên hiện toast theo `message` thay vì im lặng.
- Các thay đổi BE chỉ có hiệu lực sau khi BE deploy bản mới lên Render.
- Dữ liệu tạo sai trước đó (vd đơn chia tiền bị tạo thành đơn thường) không tự sửa, cần tạo lại để test.

## 5. Tài liệu chi tiết đi kèm

| File | Nội dung |
|---|---|
| `FE_CHON_CA_GIAI_DAU.docx` | Chọn ca khi tạo giải, khóa ca khi Admin duyệt (mục 6, 7) |
| `FE_TRONG_TAI_FAIRPLAY.docx` | Trọng tài, quyền ghi điểm, Fair Play (mục 2, 5, 9) |
| `FE_CHIA_TIEN_DAT_SAN.docx` | Đặt sân chia tiền (mục 1) |
| `FE_GIAI_DU_NGUOI_CHECKIN.docx` | Giải đủ người, điểm danh, vé QR, lấp người demo (mục 3, 4, 10, 15) |
