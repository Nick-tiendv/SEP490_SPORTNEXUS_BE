# Hướng dẫn FE: Thay đổi luồng Check-in / Check-out

> BE cập nhật ngày 26/11/2026, nhánh `feature/SCRUM-40-Fix-LFG-Cancel-Booking`. Không có migration mới. Mô tả nghiệp vụ đầy đủ: `docs/SYSTEM_OVERVIEW.md`, mục 8.
>
> **Vé giải đấu đã đổi (01/12/2026):** điểm danh theo từng trận (mã `TM-...` của trận), chủ sân không quét được vé giải do người khác tổ chức. Phần vé giải trong file này xem lại theo `docs/FE_DIEM_DANH_THEO_TRAN.md`.

## 1. Tóm tắt

BE đã sửa luồng check-in / check-out. FE **bắt buộc** cập nhật 3 chỗ, nếu không người chơi sẽ không check-in được:

1. **Vé QR kèo LFG và vé giải đấu đổi thành mã động** (đổi mỗi 30 giây, giống vé đặt sân). Màn vé phải gọi lại API để làm mới mã.
2. **Mã tĩnh `BK-…`, `LFG-…`, `TN-…` không còn quét được.** FE không được vẽ QR từ các trường `qrCode` trong danh sách / response đăng ký. Chỉ vẽ QR từ 3 API `qr-ticket`.
3. **Người chơi kèo LFG phải dùng vé kèo**, không dùng vé của đơn đặt sân.

Nên cập nhật (không bắt buộc ngay):

4. `POST /api/v1/checkin/scan` gửi `facilityId`, `qrCode` trong **body JSON**. Cách cũ (query string) vẫn chạy tạm thời và sẽ bị bỏ.
5. Hiển thị các message lỗi mới (mục 4) và 2 loại thông báo mới (mục 5).

Không đổi: URL các API, tên trường response, API lịch sử check-in, API kết thúc ca, check-out tự động.

## 2. Vé QR động cho cả 3 loại vé

| Loại vé | API lấy vé | Trường chứa mã | Mã trả về (trước) | Mã trả về (bây giờ) |
|---|---|---|---|---|
| Đặt sân | `GET /api/v1/bookings/{bookingId}/qr-ticket` | `data` (string) | `TICKET_…` (động) | Không đổi |
| Kèo LFG | `GET /api/v1/lfgs/{cardId}/qr-ticket` | `data.qrCode` | `LFG-…` (tĩnh) | `TICKETL_…` (động) |
| Giải đấu | `GET /api/v1/tournaments/{id}/qr-ticket` | `data.qrCode` | `TN-…` (tĩnh) | `TICKETT_…` (động) |

Quy tắc mã động:

- Mã đổi mỗi **30 giây**. BE chấp nhận mã của khung hiện tại và khung liền trước, nên một mã dùng được tối đa khoảng **60 giây**.
- FE **không tự tạo** được mã (mã được ký bằng khóa trên máy chủ). FE chỉ gọi lại API rồi vẽ lại QR.

FE cần làm trên màn vé kèo LFG và màn vé giải đấu (làm giống màn vé đặt sân hiện có):

- Gọi lại API khoảng **mỗi 25 giây** khi màn vé đang mở, rồi vẽ lại QR. Dừng gọi khi rời màn.
- Có thể hiện đồng hồ đếm ngược hoặc chữ "Mã tự làm mới".
- Khi `isCheckedIn = true`: làm mờ QR và dừng làm mới.
- Không cache mã để dùng lúc mất mạng. Mã cũ quá 60 giây sẽ bị từ chối. Nếu người chơi mất mạng tại sân: vé đặt sân thì chủ sân dùng điểm danh thủ công; vé giải thì BTC điểm danh bằng `participantId`.

## 3. Các trường `qrCode` không còn dùng để vẽ QR

Các trường dưới đây vẫn có trong response (không xóa để tránh lỗi FE), nhưng là **mã tĩnh, quét sẽ báo lỗi**. FE **không vẽ QR** từ các trường này, chỉ dùng API `qr-ticket` ở mục 2:

| API | Trường |
|---|---|
| `POST /api/v1/tournaments/{id}/join` (kết quả đăng ký) | `data.qrCode` |
| `GET /api/v1/tournaments/{id}/participants` (BTC / chính người chơi) | `qrCode` của từng người |
| `GET /api/v1/tournaments/my-registrations` | `qrCode` của từng lượt đăng ký |

Email xác nhận đặt sân **không còn gửi mã vé**. Nếu FE có chỗ hướng dẫn "dùng mã trong email", cần bỏ.

## 4. Thay đổi theo từng API

### 4.1 `POST /api/v1/checkin/scan` (chủ sân quét vé)

Request mới (khuyến nghị):

```http
POST /api/v1/checkin/scan
Content-Type: application/json

{ "facilityId": "3fa85f64-...", "qrCode": "TICKETL_..." }
```

Cách cũ `POST /api/v1/checkin/scan?facilityId=...&qrCode=...` vẫn được nhận tạm thời. Nếu có cả hai, BE ưu tiên body. Response 200 giữ nguyên: `data = { ticketType, userId, fullName, avatarUrl }`.

Lỗi mới / đổi:

| Khi nào | Mã | Message |
|---|---|---|
| Quét mã tĩnh `BK-`, `LFG-`, `TN-` hoặc chuỗi lạ | 400 | Mã QR không hợp lệ. Vui lòng mở vé trên ứng dụng SportNexus (mã QR đổi mỗi 30 giây). |
| Mã động sai chữ ký hoặc quá khoảng 60 giây | 400 | Mã QR không hợp lệ hoặc đã hết hạn, vui lòng mở lại vé trên ứng dụng. |
| Vé giải: người tham gia chưa thanh toán / đã hoàn tiền | 400 | Trạng thái thanh toán của người tham gia là '...', chưa thể điểm danh thi đấu. |
| Vé giải: giải đã kết thúc hoặc đã bị hủy | 400 | Giải đấu đã kết thúc hoặc đã bị hủy, không thể điểm danh. |
| Vé giải: đã điểm danh | 400 | Người tham gia này đã được điểm danh trước đó. (trước đây: "Vé cá nhân này đã được điểm danh!") |
| Vé kèo LFG: chủ sân đã kết thúc ca | 400 | Chủ sân đã kết thúc ca chơi này, không thể check-in thêm. |
| Hai máy quét cùng 1 vé cùng lúc | 1 lần 200, 1 lần 400 | Vé cá nhân này đã được điểm danh! |

Mã 404 "Không tìm thấy mã QR hợp lệ." không còn xuất hiện; mã sai nay trả 400.

### 4.2 `GET /api/v1/bookings/{bookingId}/qr-ticket`

Lỗi mới:

| Khi nào | Mã | Message |
|---|---|---|
| Người chơi kèo LFG (không phải chủ kèo) lấy vé đơn của kèo | 400 | Bạn tham gia kèo LFG của đơn này, hãy dùng vé kèo: GET /api/v1/lfgs/{cardId}/qr-ticket |

FE: với kèo LFG, chủ kèo dùng vé đơn đặt sân, người chơi khác dùng vé kèo. Màn chi tiết kèo nên chọn đúng API theo vai trò thay vì để người dùng thử.

### 4.3 `POST /api/v1/bookings/owner/{bookingId}/check-in` (điểm danh thủ công)

Không đổi request / response shape. Khác biệt:

- Không điểm danh người đã bị bỏ khỏi đơn, người đã được hoàn tiền, và người chơi kèo LFG (họ check-in bằng vé kèo). Vì vậy `totalParticipants`, `totalCheckedInCount` có thể **nhỏ hơn** trước.
- Nếu chủ kèo LFG của đơn tới trễ quá 15 phút: bị trừ Fair Play giống khi quét QR, `message` có thêm câu "Người chơi đến trễ quá 15 phút nên bị trừ ... điểm Fair Play."

### 4.4 `POST /api/v1/tournaments/{id}/check-in` (BTC / Admin / trọng tài điểm danh)

Request không đổi: `{ participantId }` hoặc `{ qrCode }`.

- `qrCode` nhận mã động `TICKETT_…` (quét từ màn vé của VĐV). Mã tĩnh `TN-…` bị từ chối (400, message như dòng 1 ở mục 4.1).
- Quét nhầm vé đặt sân / vé kèo: 400 "Đây không phải vé giải đấu."
- Điều kiện nay giống hệt chủ sân quét QR. Lỗi mới: chưa tới 45 phút trước trận ("Chưa tới giờ check-in: mở từ 45 phút trước trận (...).") và giải đã kết thúc / hủy.
- Điểm danh tay bằng `participantId` vẫn dùng được.

### 4.5 `POST /api/v1/bookings/owner/{bookingId}/end` (kết thúc ca sớm)

Không đổi request / response. BE nay gửi thông báo cho từng người chơi đã được check-out (mục 5).

## 5. Thông báo mới

| Khi nào | Người nhận | Tiêu đề | `type` / `referenceType` | `referenceId` |
|---|---|---|---|---|
| Chủ sân kết thúc ca sớm | Người chơi đang check-in trong ca (vé đơn và vé kèo) | Ca chơi đã kết thúc | `BOOKING` / `BOOKING` | bookingId |
| Chủ sân quét vé giải (trước đây chỉ khi BTC điểm danh) | VĐV | Đã điểm danh giải đấu | `TOURNAMENT` / `TOURNAMENT` | tournamentId |

FE: bấm vào thông báo mở chi tiết đơn / giải như các thông báo cùng loại hiện có. Màn vé giải nhận thông báo "Đã điểm danh giải đấu" thì làm mờ QR (giống hiện tại).

## 6. Checklist FE

- [ ] Màn vé kèo LFG: gọi lại `GET /api/v1/lfgs/{cardId}/qr-ticket` mỗi ~25 giây, vẽ lại QR từ `data.qrCode`, dừng khi `isCheckedIn = true` hoặc rời màn.
- [ ] Màn vé giải đấu: gọi lại `GET /api/v1/tournaments/{id}/qr-ticket` mỗi ~25 giây, vẽ lại QR từ `data.qrCode`, dừng khi `isCheckedIn = true` hoặc rời màn.
- [ ] Bỏ mọi chỗ vẽ QR từ `qrCode` của response đăng ký giải / danh sách người tham gia / danh sách giải của tôi.
- [ ] Chi tiết kèo LFG: chủ kèo mở vé đơn (`bookings/{bookingId}/qr-ticket`), người chơi khác mở vé kèo (`lfgs/{cardId}/qr-ticket`).
- [ ] Màn chủ sân quét QR: gửi `{ facilityId, qrCode }` trong body JSON thay cho query string.
- [ ] Màn BTC / trọng tài quét vé giải: gửi chuỗi quét được vào `qrCode` (mã `TICKETT_…`), giữ ô nhập `participantId` để điểm danh tay.
- [ ] Hiển thị `message` của các lỗi 400 mới (mục 4). Nếu FE đang bắt riêng mã 404 của API scan, chuyển sang 400.
- [ ] Bỏ hướng dẫn "dùng mã trong email" (nếu có).
- [ ] Xử lý 2 thông báo mới (mục 5).

## 7. Kiểm thử nhanh trên FE

1. Đặt sân ca bắt đầu trong 30 phút tới → mở vé → chủ sân quét → 200.
2. Vào một kèo LFG → mở vé kèo → mã bắt đầu bằng `TICKETL_` và đổi sau ~30 giây → chủ sân quét → 200.
3. Chụp màn hình vé kèo, đợi hơn 1 phút rồi quét ảnh → 400 "đã hết hạn".
4. Người chơi kèo vừa check-in mở vé đơn của kèo → 400 "hãy dùng vé kèo".
5. Đăng ký giải → mở vé giải → mã bắt đầu bằng `TICKETT_` → BTC quét → 200, VĐV nhận thông báo, QR bị làm mờ.
6. Chủ sân bấm kết thúc ca khi đang có người check-in → người chơi nhận thông báo "Ca chơi đã kết thúc".
