# Hướng dẫn FE: Thay đổi luồng Vận hành của chủ sân (Lịch, Đơn đặt sân, Check-in)

> BE cập nhật ngày 26/11/2026, nhánh `feature/SCRUM-40-Fix-LFG-Cancel-Booking`. **Không có migration mới. Không đổi URL API, không đổi kiểu dữ liệu của trường cũ.**
> Phân tích đầy đủ (HappyCase / UnHappyCase, mã vấn đề CI-1, BK-4...): `docs/VAN_HANH_CHU_SAN.md`.
> Thay đổi check-in đợt trước (QR động, body JSON cho API quét): `docs/FE_CHECKIN_CHECKOUT.md`, vẫn áp dụng.

## 1. Tóm tắt

**Bắt buộc rà soát (đổi hành vi / số liệu):**

1. **Điểm danh tay được người chơi kèo LFG** qua API điểm danh thủ công có sẵn (mục 2.1). FE cần thêm nút.
2. **Walk-in "Check-in ngay" chỉ check-in ca đang trong khung giờ check-in.** Ca tương lai giữ `PAID` (mục 2.2).
3. **Danh sách người tham gia của đơn không còn chứa người chơi kèo LFG.** `participantCount`, `checkedInCount`, `participants[]` chỉ tính người có vé đơn. Người chơi kèo xem ở `lfg` (mục 2.3).
4. **Các ô đếm của danh sách đơn không còn bị lọc theo `status`** (để làm số trên tab). `totalCount`, `totalPages` vẫn theo bộ lọc (mục 2.4).
5. **`GET bookings/owner/{id}` luôn trả `myRole = "CourtOwner"`** cho chủ cơ sở (mục 2.5).

**Nên làm (trường / thông báo mới, giúp giao diện tốt hơn):**

6. Chi tiết đơn: giờ check-in / check-out từng người, nhãn trễ, giờ mở check-in, giờ kết thúc ca, cờ bật / tắt nút (mục 3.1).
7. Danh sách đơn: `pendingCount`, số người chơi kèo của từng đơn (mục 3.2).
8. Lịch: `pendingSlots`, `lfgCardId` trên từng ca (mục 3.3).
9. Thông báo mới **"Đã check-in"** cho người chơi (mục 3.4).

---

## 2. Thay đổi bắt buộc rà soát

### 2.1 Điểm danh tay người chơi kèo LFG

Trước: người chơi kèo mất mạng / hết pin thì không check-in được (API điểm danh tay bỏ qua họ, trả 404). Bây giờ:

```http
POST /api/v1/bookings/owner/{bookingId}/check-in
Content-Type: application/json

{ "participantUserId": "<userId của người chơi kèo>" }
```

- Điều kiện giống hệt quét vé kèo: người chơi `ACCEPTED`, kèo chưa hủy, trong khung check-in, ca chưa bị chủ sân kết thúc. Trễ > 15 phút bị trừ Fair Play. Tiền tạm giữ của người chơi được tính vào tiền sân.
- `checkInAllParticipants = true` (nút "Điểm danh tất cả") **không** điểm danh người chơi kèo. Chủ sân phải bấm từng người (tránh điểm danh người vắng mặt).

Response 200 (cùng khung với điểm danh tay cũ, thêm 2 trường):

```json
{
  "statusCode": 200,
  "message": "Điểm danh thủ công thành công cho 1 người chơi kèo LFG! 50,000 Điểm tạm giữ đã được tính vào tiền sân.",
  "data": {
    "bookingId": "…",
    "bookingStatus": "PAID",
    "ticketType": "LFG",
    "lfgCardId": "…",
    "newlyCheckedInCount": 1,
    "totalCheckedInCount": 3,
    "totalParticipants": 4
  }
}
```

Với vé kèo, `totalCheckedInCount` / `totalParticipants` là số người chơi kèo (ACCEPTED) đã check-in / tổng. `bookingStatus` của đơn **không đổi** khi check-in vé kèo (giống quét QR).

| Khi nào | Mã | Message |
|---|---|---|
| Điểm danh lại người đã check-in | 200 | Người chơi kèo này đã được điểm danh trước đó. (`newlyCheckedInCount = 0`) |
| Chưa tới giờ | 400 | Chưa tới giờ check-in. Chỉ được check-in từ HH:mm dd/MM/yyyy (trước giờ chơi 30 phút). |
| Hết ca | 400 | Ca chơi đã kết thúc, không thể check-in. |
| Chủ sân đã kết thúc ca | 400 | Chủ sân đã kết thúc ca chơi này, không thể check-in thêm. |
| Người chơi đã rời kèo / kèo đã hủy | 400 | Vé LFG không còn hiệu lực (kèo đã hủy hoặc người chơi đã rời kèo)! |
| Đơn đã hủy | 400 | Đơn đặt sân đã bị hủy, không thể điểm danh |
| Đơn của cơ sở khác | 403 | Bạn không có quyền điểm danh đơn đặt sân của cơ sở khác |

**FE cần làm** (màn chi tiết đơn của chủ sân, khối "Kèo LFG" = `data.lfg.participants[]`):

- Người có `status = "ACCEPTED"` và `isCheckedIn = false`: hiện nút **"Điểm danh"** → gọi API trên với `participantUserId = userId` của dòng đó.
- Thành công: hiện `message` (toast), tải lại chi tiết đơn. Lỗi 400: hiện `message`.
- Ẩn nút khi `data.canCheckIn = false` (mục 3.1).

### 2.2 Walk-in: "Check-in ngay" chỉ áp dụng ca đang trong khung giờ

`POST /api/v1/bookings/owner/walk-in` với `autoCheckIn = true`:

- Trước: check-in **mọi** ca, kể cả ca tuần sau.
- Bây giờ: chỉ check-in ca đang trong khung check-in (từ 30 phút trước giờ chơi tới hết ca). Ca khác vẫn `PAID`, chủ sân check-in khi khách tới.

Response 201: request không đổi. Trong response, `data.autoCheckedIn` nay là `true` khi **có ít nhất 1 ca** được check-in, và có thêm `data.autoCheckedInSlots` (số ca đã check-in). Trạng thái từng ca ở `data.bookings[].status` (`CHECKED_IN` hoặc `PAID`). `message` nối thêm:

- Tất cả ca được check-in: "… Đã check-in khách."
- Một phần / không ca nào: "… Đã check-in 1/3 ca; các ca chưa tới giờ check-in khi khách tới (mở từ 30 phút trước giờ chơi)."

**FE cần làm:**

- Đổi nhãn checkbox thành **"Check-in ngay (chỉ ca đang diễn ra / sắp bắt đầu)"**.
- Có thể tắt (disable) checkbox khi mọi ca đã chọn bắt đầu sau hơn 30 phút nữa.
- Sau khi tạo: hiện `message`; trong bảng kết quả, mỗi ca hiện nhãn theo `data.bookings[].status`.

### 2.3 Người chơi kèo LFG không còn nằm trong danh sách người tham gia đơn

Áp dụng cho `GET /api/v1/bookings/owner`, `GET /api/v1/bookings/owner/{id}` và `GET /api/v1/bookings/{id}` (người chơi xem).

- Khi người chơi kèo check-in, BE thêm một dòng góp tiền (không có vé) của họ vào đơn. Trước đây dòng này hiện trong `participants[]` với `isCheckedIn = false`, làm chủ sân tưởng họ chưa tới, và `participantCount` bị cộng thêm.
- Bây giờ `participants[]`, `participantCount`, `checkedInCount` **chỉ** gồm người có vé đơn (người đặt + bạn bè chia tiền).
- Người chơi kèo **chỉ** xem ở `data.lfg.participants[]` (chi tiết) và `lfgAcceptedCount` / `lfgCheckedInCount` (danh sách, mục 3.2).
- `paidAmount`, `pendingAmount` không đổi (vẫn tính đủ tiền).

**FE cần làm:** nếu đang tự gộp hai danh sách hoặc tự lọc dòng "không vé" thì bỏ đi. Tổng người tới sân = `checkedInCount` + `lfgCheckedInCount` (danh sách) hoặc đếm `participants[].isCheckedIn` + `lfg.participants[].isCheckedIn` (chi tiết).

### 2.4 Ô đếm của danh sách đơn dùng làm số trên tab

`GET /api/v1/bookings/owner?…&status=…`

| Trường | Trước | Bây giờ |
|---|---|---|
| `totalCount`, `totalPages`, `items` | Theo mọi bộ lọc | **Không đổi** |
| `paidCount`, `checkedInCount`, `cancelledCount`, `totalActiveRevenue` | Theo mọi bộ lọc, **gồm `status`** | Theo mọi bộ lọc **trừ `status`** |
| `pendingCount` | Không có | **Mới**, cùng cách tính |

Ví dụ: lọc `status=CANCELLED` mà không có đơn hủy → `totalCount = 0`, nhưng `paidCount`, `pendingCount` vẫn ra số thật.

**FE cần làm:** nếu FE đang hiển thị các ô này như "số đơn trong kết quả lọc" thì đổi sang `totalCount`. Gợi ý tab: `Tất cả (pending+paid+checkedIn+cancelled)` · `Chờ góp (pendingCount)` · `Đã thanh toán (paidCount)` · `Đã check-in (checkedInCount)` · `Đã hủy (cancelledCount)`.

### 2.5 `myRole` trên màn chủ sân

`GET /api/v1/bookings/owner/{id}` luôn trả `myRole = "CourtOwner"` khi người gọi là chủ cơ sở. Trước đây đơn walk-in của khách không có tài khoản (BE gắn `hostId = chủ sân`) trả `"Host"`, làm FE có thể hiện nút của người chơi.

**FE cần làm:** màn chủ sân hiện bộ nút của chủ sân, không phụ thuộc `myRole`. `GET /api/v1/bookings/{id}` (màn người chơi) không đổi.

---

## 3. Trường / thông báo mới (nên dùng để giao diện tốt hơn)

### 3.1 Chi tiết đơn: `GET /api/v1/bookings/owner/{bookingId}`

Trường mới ở `data` (thời gian là giờ Việt Nam, dạng `2026-11-26T19:00:00+07:00`):

| Trường | Kiểu | Ý nghĩa |
|---|---|---|
| `checkInOpensAt` | datetime | Giờ mở check-in = giờ chơi − 30 phút (Admin chỉnh được) |
| `sessionEndedAt` | datetime \| null | Giờ chủ sân bấm "Kết thúc ca". null = chưa kết thúc sớm |
| `canCheckIn` | bool | Đang trong khung check-in, ca chưa bị kết thúc, còn người (vé đơn hoặc vé kèo) chưa check-in |
| `canEndSession` | bool | Đang trong giờ chơi và có người đang check-in |
| `canCancel` | bool | Chủ sân còn hủy được đơn (đơn app: trước giờ chơi, chưa check-in, chưa chốt tiền; đơn walk-in: trước khi hết ca) |

`canCheckIn`, `canEndSession`, `canCancel` chỉ có nghĩa với chủ sân; ở màn người chơi luôn là `false`.

Trường mới ở mỗi `data.participants[]` (vé đơn):

| Trường | Kiểu | Ý nghĩa |
|---|---|---|
| `checkedInAt` | datetime \| null | Giờ check-in |
| `isLate` | bool | Check-in sau giờ bắt đầu quá 15 phút |
| `checkedOutAt` | datetime \| null | Giờ check-out |
| `checkOutType` | string \| null | `AUTO` (hết ca) · `OWNER` (chủ sân kết thúc ca sớm) |

Trường mới ở mỗi `data.lfg.participants[]` (vé kèo): `checkedInAt`, `isLate`, `checkedOutAt`.

Ví dụ rút gọn:

```json
{
  "bookingId": "…", "bookingStatus": "CHECKED_IN", "myRole": "CourtOwner",
  "startTime": "2026-11-26T19:00:00+00:00", "endTime": "2026-11-26T21:00:00+00:00",
  "checkInOpensAt": "2026-11-27T01:30:00+07:00",
  "sessionEndedAt": null,
  "canCheckIn": true, "canEndSession": true, "canCancel": false,
  "participants": [
    { "userId": "…", "fullName": "Nguyễn Văn A", "isHost": true, "isCheckedIn": true,
      "checkedInAt": "2026-11-27T01:50:00+07:00", "isLate": false, "checkedOutAt": null, "checkOutType": null }
  ],
  "lfg": {
    "lfgCardId": "…", "status": "FILLED", "acceptedCount": 2, "checkedInCount": 1,
    "participants": [
      { "userId": "…", "fullName": "Trần B", "status": "ACCEPTED", "isCheckedIn": true,
        "checkedInAt": "2026-11-27T02:20:00+07:00", "isLate": true, "checkedOutAt": null },
      { "userId": "…", "fullName": "Lê C", "status": "ACCEPTED", "isCheckedIn": false,
        "checkedInAt": null, "isLate": false, "checkedOutAt": null }
    ]
  }
}
```

**Gợi ý giao diện:**

- **Thanh hành động** cuối màn: nút "Điểm danh tất cả" (`canCheckIn`), "Kết thúc ca" (`canEndSession`), "Hủy đơn" (`canCancel`). Cờ `false` thì ẩn hoặc làm mờ, kèm chú thích:
  - `canCheckIn = false` và hiện tại < `checkInOpensAt` → "Mở check-in lúc HH:mm"
  - `sessionEndedAt != null` → "Ca đã kết thúc lúc HH:mm"
  - Đơn app, `canCancel = false` → "Ca đã bắt đầu / đã check-in, khách cần gửi khiếu nại"
- **Từng người chơi**: chip trạng thái
  - Chưa check-in: xám "Chưa tới"
  - Đã check-in: xanh "Đã vào · HH:mm"; thêm chip cam "Trễ" khi `isLate`
  - Đã check-out: xám đậm "Đã ra · HH:mm" (`checkOutType = OWNER` → "Chủ sân kết thúc ca")
- **Khối Kèo LFG** tách riêng dưới danh sách người tham gia, tiêu đề "Người chơi kèo (checkedInCount/acceptedCount)", mỗi dòng có nút "Điểm danh" (mục 2.1) và nút gọi điện (`phone`).
- **Tổng quan đầu màn**: "Đã tới X/Y người" với X = số người `isCheckedIn` ở cả 2 danh sách, Y = số người vé đơn + `lfg.acceptedCount`.

Sau khi bấm "Điểm danh", "Kết thúc ca" hay "Hủy đơn", tải lại chi tiết đơn để cập nhật cờ.

### 3.2 Danh sách đơn: `GET /api/v1/bookings/owner`

| Trường | Vị trí | Ý nghĩa |
|---|---|---|
| `pendingCount` | `data` | Số đơn chia tiền đang chờ góp (cách tính ở mục 2.4) |
| `lfgCardId` | `data.items[]` | Kèo LFG của đơn, null = không có kèo |
| `lfgAcceptedCount` | `data.items[]` | Số người chơi đã vào kèo |
| `lfgCheckedInCount` | `data.items[]` | Số người chơi kèo đã check-in |

**Gợi ý giao diện:** mỗi dòng đơn hiện chip **"Kèo LFG"** khi `lfgCardId != null`, và cột "Đã tới" = `checkedInCount + lfgCheckedInCount` / `participantCount + lfgAcceptedCount`. Chip màu theo `bookingStatus`: `PENDING` vàng · `PAID` xanh dương · `CHECKED_IN` xanh lá · `CANCELLED` xám; thêm chip đỏ "Vắng" khi `isNoShow`.

### 3.3 Lịch: `GET /api/v1/facilities/{id}/slots` và `/slots/range`

| Trường | Vị trí | Ý nghĩa |
|---|---|---|
| `pendingSlots` | Thống kê ngày và cả khoảng | Số ca `Locking` (đơn chia tiền đang chờ góp, giữ tối đa 30 phút) |
| `lfgCardId` | Từng ca (`courts[].slots[]`) | Kèo LFG (chưa hủy) của đơn trên ca, null = không có |

Nay `totalSlots = bookedSlots + availableSlots + lockedSlots + reservedSlots + pendingSlots`.

**Gợi ý giao diện:**

| `status` của ca | Màu gợi ý | Nội dung ô |
|---|---|---|
| `Available` | Trắng / viền | Giá ca |
| `Locking` | Vàng nhạt | "Chờ góp tiền" + tên khách |
| `Booked` | Xanh dương | Tên khách; icon "Kèo" khi `lfgCardId`; icon "Quầy" khi `isWalkIn`; viền xanh lá khi `bookingStatus = CHECKED_IN` |
| `Maintenance` | Xám sọc | "Bảo trì" |
| `Reserved` | Tím | `matchName` hoặc `tournamentName` |

Ca có `isPast = true` làm mờ. Bấm ca có `bookingId` → mở chi tiết đơn (mục 3.1). Thêm ô thống kê "Chờ góp" (`pendingSlots`) cạnh các ô cũ.

### 3.4 Thông báo mới "Đã check-in"

| Khi nào | Người nhận | Tiêu đề | `type` / `referenceType` | `referenceId` |
|---|---|---|---|---|
| Chủ sân quét vé đơn, hoặc điểm danh tay người có vé đơn | Người được check-in | Đã check-in | `BOOKING` / `BOOKING` | bookingId |
| Chủ sân quét vé kèo, hoặc điểm danh tay người chơi kèo | Người chơi kèo | Đã check-in | `LFG` / `LFG_CARD` | lfgCardId |

Nội dung: "Bạn đã được check-in lúc HH:mm. Mã QR vé không còn dùng được cho ca này." Đơn walk-in của khách không có tài khoản không gửi.

**FE (app người chơi):** bấm thông báo mở chi tiết đơn / kèo như các thông báo cùng loại. Nếu màn vé QR đang mở và nhận thông báo này (qua SignalR / push) với đúng `referenceId` thì **làm mờ QR, dừng gọi lại API vé**, hiện "Đã check-in lúc HH:mm" (giống vé giải đấu).

---

## 4. BE tự xử lý, FE không cần sửa

- Walk-in tự check-in nay ghi người thao tác (`ScannedById`) như quét QR.
- Quét vé kèo và điểm danh tay vé kèo dùng chung một luồng BE (cùng điều kiện, khóa dòng, phạt trễ).

## 5. Checklist FE

**Bắt buộc:**

- [ ] Chi tiết đơn (chủ sân): nút "Điểm danh" cho từng người chơi kèo `ACCEPTED` chưa check-in (2.1)
- [ ] Tạo walk-in: đổi nhãn "Check-in ngay", đọc `data.bookings[].status` từng ca, hiện `message` (2.2)
- [ ] Bỏ mọi chỗ gộp / lọc người chơi kèo trong `participants[]`; người chơi kèo lấy từ `lfg.participants[]` (2.3)
- [ ] Danh sách đơn: số trong kết quả lọc dùng `totalCount`; các ô đếm dùng làm số trên tab (2.4)
- [ ] Màn chủ sân không phụ thuộc `myRole` (2.5)

**Nên làm:**

- [ ] Chi tiết đơn: thanh nút theo `canCheckIn` / `canEndSession` / `canCancel`, chú thích theo `checkInOpensAt` / `sessionEndedAt` (3.1)
- [ ] Chi tiết đơn: chip giờ vào / giờ ra / "Trễ" cho từng người (3.1)
- [ ] Danh sách đơn: tab "Chờ góp" (`pendingCount`), chip "Kèo LFG", cột "Đã tới" (3.2)
- [ ] Lịch: màu ca `Locking`, ô thống kê "Chờ góp", icon kèo theo `lfgCardId` (3.3)
- [ ] App người chơi: xử lý thông báo "Đã check-in", làm mờ QR màn vé đơn / vé kèo (3.4)

## 6. Kiểm thử nhanh trên FE

1. Kèo LFG có người chơi `ACCEPTED`, ca bắt đầu trong 30 phút → chủ sân bấm "Điểm danh" người chơi đó → 200, dòng người chơi chuyển "Đã vào", người chơi nhận thông báo "Đã check-in".
2. Bấm "Điểm danh" lần nữa → 200 "đã được điểm danh trước đó".
3. Bấm "Điểm danh tất cả" trên đơn kèo → chỉ chủ kèo được điểm danh.
4. Ca kèo bắt đầu sau 3 giờ → bấm "Điểm danh" người chơi kèo → 400 "Chưa tới giờ check-in", nút bị ẩn vì `canCheckIn = false`.
5. Tạo walk-in 1 ca ngày mai, bật "Check-in ngay" → message "Đã check-in 0/1 ca…", ca hiện `PAID`.
6. Tạo walk-in ca đang diễn ra, bật "Check-in ngay" → `CHECKED_IN`.
7. Người chơi kèo quét vé kèo → danh sách đơn: `participantCount` không đổi, `lfgCheckedInCount` tăng 1.
8. Danh sách đơn chọn tab "Đã hủy" → số trên các tab khác không đổi.
9. Đơn walk-in khách không tài khoản → chi tiết hiện nút của chủ sân.
10. Ca đã check-in, bấm "Kết thúc ca" → `sessionEndedAt` có giá trị, nút "Kết thúc ca" và "Điểm danh" ẩn, mỗi người hiện "Chủ sân kết thúc ca".
11. Lịch có đơn chia tiền đang chờ góp → ca màu vàng, ô "Chờ góp" = 1.
