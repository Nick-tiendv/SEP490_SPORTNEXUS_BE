# Luồng Vận hành của chủ sân: Lịch đặt sân, Đơn đặt sân, Quét QR check-in

> Rà soát code nhánh `feature/SCRUM-40-Fix-LFG-Cancel-Booking` ngày 26/11/2026.
> **Cập nhật 26/11/2026: BE đã sửa CI-1, CI-2, BK-1 → BK-5, CAL-1, CAL-2** (test: `SEP490_SPORTNEXUS.Tests/OwnerOperationFixTests.cs`). Chưa làm: C10 (chờ chốt nghiệp vụ), CI-3 (không cần sau CI-2), CI-4 (chờ FE chuyển hẳn sang body JSON). Hướng dẫn FE: `docs/FE_VAN_HANH_CHU_SAN.md`.
> Các bảng case bên dưới mô tả hiện trạng **trước khi sửa**; cột trạng thái sau sửa ở mục 5.
> Code chính: `CourtSlotService.GetFacilityCalendarRangeAsync`, `BookingService` (phần 2 – ROLE COURTOWNER), `CheckInService`.
> Tài liệu liên quan: `docs/SYSTEM_OVERVIEW.md` mục 6–8, `docs/FE_CHECKIN_CHECKOUT.md` (thay đổi check-in đã làm hôm nay).

## Mục lục

1. [Tổng quan màn hình và API](#1-tổng-quan-màn-hình-và-api)
2. [Lịch đặt sân](#2-lịch-đặt-sân)
3. [Đơn đặt sân](#3-đơn-đặt-sân)
4. [Quét QR check-in, điểm danh thủ công, kết thúc ca](#4-quét-qr-check-in-điểm-danh-thủ-công-kết-thúc-ca)
5. [Tổng hợp vấn đề và đề xuất sửa](#5-tổng-hợp-vấn-đề-và-đề-xuất-sửa)
6. [Ảnh hưởng FE và việc FE cần làm sau khi BE sửa](#6-ảnh-hưởng-fe-và-việc-fe-cần-làm-sau-khi-be-sửa)

---

## 1. Tổng quan màn hình và API

| Màn hình chủ sân | API | Quyền |
|---|---|---|
| Lịch ngày | `GET /api/v1/facilities/{id}/slots?date=` | Owner (chủ cơ sở), Admin |
| Lịch tuần / khoảng ngày | `GET /api/v1/facilities/{id}/slots/range?from=&to=` (tối đa 31 ngày) | Owner, Admin |
| Khóa / mở / đổi giá ca | `PUT /api/v1/slots/{slotId}/status`, `PUT /api/v1/facilities/{id}/slots/bulk` | Owner, Admin |
| Danh sách đơn | `GET /api/v1/bookings/owner?facilityId&courtId&date&dateFrom&dateTo&status&search&page&pageSize` | Owner |
| Chi tiết đơn | `GET /api/v1/bookings/owner/{bookingId}` | Owner |
| Tạo đơn tại quầy | `POST /api/v1/bookings/owner/walk-in` | Owner |
| Lý do hủy | `GET /api/v1/bookings/owner/cancellation-reasons` | Owner |
| Hủy đơn | `POST /api/v1/bookings/owner/{bookingId}/cancel` | Owner |
| Quét QR | `POST /api/v1/checkin/scan` body `{ facilityId, qrCode }` | Owner |
| Điểm danh thủ công | `POST /api/v1/bookings/owner/{bookingId}/check-in` | Owner |
| Kết thúc ca sớm | `POST /api/v1/bookings/owner/{bookingId}/end` | Owner |

Vòng đời một đơn nhìn từ phía chủ sân:

```mermaid
flowchart LR
    A[Khách đặt qua app<br/>hoặc chủ sân tạo walk-in] --> B[Đơn PAID / PENDING<br/>hiện trên Lịch + Danh sách đơn]
    B -->|Chủ sân hủy trước giờ chơi| X[CANCELLED<br/>hoàn 100%, phạt chủ sân]
    B -->|Từ 30' trước giờ chơi| C[Quét QR / điểm danh tay]
    C --> D[CHECKED_IN]
    D -->|Khách về sớm| E[Kết thúc ca: check-out OWNER]
    D -->|Hết ca| F[Job check-out AUTO]
    B -->|Không ai tới, hết ca + 24h| G[Chốt tiền, IsNoShow = true]
    E --> H[Hết ca + 24h: chốt tiền cho chủ sân]
    F --> H
```

---

## 2. Lịch đặt sân

### 2.1 Đang xử lý như nào

`GetFacilityCalendarRangeAsync` (`CourtSlotService.cs:466`):

1. `from` mặc định hôm nay, `to` mặc định `from + 6`. Ngày theo giờ Việt Nam.
2. Kiểm tra cơ sở tồn tại, người gọi là chủ cơ sở hoặc Admin.
3. Lấy mọi sân con chưa xóa (kể cả sân con đang bảo trì), mọi ca chưa xóa trong khoảng ngày.
4. Gắn vào từng ca: đơn chưa hủy (`bookingId`, `bookingStatus`, `isWalkIn`, `customerName`, `customerPhone`), giải đang giữ khung giờ (`tournamentId`, `tournamentName`), trận đấu đang dùng ca (`matchId`, `matchName`), `isPast`.
5. Đơn walk-in: tên / SĐT lấy từ chuỗi `WALKIN|tên|sđt|ghi chú`; đơn app: lấy tên / SĐT người đặt.
6. Thống kê mỗi ngày và cả khoảng: `totalSlots`, `bookedSlots`, `availableSlots`, `lockedSlots` (Maintenance), `reservedSlots`.

### 2.2 Happy case

| # | Tình huống | Kết quả |
|---|---|---|
| L1 | Chủ sân mở lịch hôm nay | 200, đủ sân con, ca theo giờ, ca có đơn kèm tên / SĐT khách |
| L2 | Xem lịch tuần (`/slots/range`) | 200, `days[]` 7 ngày |
| L3 | Ca có đơn walk-in nhiều ca liền nhau | Hiện thành 1 ca dài (BE đã gộp lúc tạo đơn) |
| L4 | Ca giữ cho giải / trận | Có `tournamentName` / `matchName` |
| L5 | Bấm ca trống → khóa bảo trì / đổi giá | `PUT slots/{id}/status` 200 |

### 2.3 Unhappy case

| # | Tình huống | Đã xử lý | Kết quả |
|---|---|---|---|
| L6 | Xem lịch cơ sở của người khác | Có | 403 "Bạn không có quyền xem lịch của cơ sở này" |
| L7 | Cơ sở không tồn tại / đã xóa | Có | 404 |
| L8 | `from > to` | Có | 400 |
| L9 | Khoảng > 31 ngày | Có | 400 "Chỉ xem được tối đa 31 ngày mỗi lần" |
| L10 | Ngày chưa có ca | Có | 200, `slots = []` |
| L11 | Khóa ca đang có khách đặt / đang chờ góp tiền | Có | 400, hướng dẫn hủy đơn trước |
| L12 | Khóa ca đang giữ cho trận giải | Có | 400 |
| L13 | Sửa ca đã qua | Có | 400 "Ca sân đã qua" |
| L14 | Ca `Locking` (đơn chia tiền đang chờ góp) | **Một phần** | Ca có `status = Locking` và `bookingStatus = PENDING`, nhưng **không được đếm** vào bất kỳ ô thống kê nào → tổng `booked + available + locked + reserved < totalSlots` |
| L15 | Ca có kèo LFG | **Chưa** | Lịch không báo ca này là kèo LFG, chủ sân không biết sẽ có nhiều người lạ tới |

### 2.4 Đề xuất

- **CAL-1 (nhỏ)**: thêm `pendingSlots` (đếm ca `Locking`) vào thống kê ngày / khoảng. Thêm trường, không đổi trường cũ.
- **CAL-2 (nhỏ)**: thêm `lfgCardId` (nullable) cho ca có kèo LFG. Thêm trường.

---

## 3. Đơn đặt sân

### 3.1 Danh sách đơn – `GetOwnerBookingsAsync` (`BookingService.cs:1635`)

**Đang xử lý**: lọc theo cơ sở (kiểm tra quyền khi truyền `facilityId`), sân con, ngày (`date` ưu tiên hơn `dateFrom/dateTo`), trạng thái (`PENDING | PAID | CHECKED_IN | CANCELLED`), tìm kiếm (tên / SĐT người đặt, tên / SĐT khách walk-in, mã đơn). Sắp xếp giờ chơi mới nhất trước. `pageSize` tối đa 100. Trả kèm `totalActiveRevenue` (đơn PAID + CHECKED_IN, **gồm cả tiền mặt walk-in**), `paidCount`, `checkedInCount`, `cancelledCount`.

| # | Tình huống | Đã xử lý | Kết quả |
|---|---|---|---|
| D1 | Xem danh sách hôm nay của 1 cơ sở | Có | 200 |
| D2 | Tìm theo SĐT khách vãng lai | Có | Tìm trong chuỗi `WALKIN|...` |
| D3 | `facilityId` của người khác | Có | 403 |
| D4 | `status` sai | Có | 400 |
| D5 | Không có đơn | Có | 200, `items = []`, message "Không tìm thấy..." |
| D6 | Lọc `status=PAID` rồi xem các ô đếm | **Lưu ý** | Các ô `paidCount / checkedInCount / cancelledCount` cũng bị lọc theo `status` (VD lọc PAID thì `cancelledCount = 0`). Không có `pendingCount` |
| D7 | Đơn có kèo LFG đã có người check-in vé kèo | **Sai số** | `participantCount` bị cộng thêm các dòng góp tiền của người chơi kèo (BE thêm vào đơn khi họ check-in vé kèo), còn `checkedInCount` không tính họ → VD hiện "1/4 đã check-in" dù cả 4 người đã vào sân |

### 3.2 Chi tiết đơn – `GetBookingDetailAsync` (`BookingService.cs:1437`)

**Đang xử lý**: dùng chung với API chi tiết của người chơi. Cho xem nếu là người đặt, người tham gia, hoặc chủ cơ sở. Trả thông tin đơn, sân, tiền (`paidAmount`, `pendingAmount`, `paymentDeadline`), danh sách người tham gia (`isCheckedIn`), lý do hủy (nếu có), thông tin kèo LFG (`lfg`, có SĐT người chơi kèo khi người xem là chủ sân).

| # | Tình huống | Đã xử lý | Kết quả |
|---|---|---|---|
| D8 | Xem đơn của cơ sở mình | Có | 200, `myRole = "CourtOwner"` |
| D9 | Xem đơn cơ sở khác | Có | 403 |
| D10 | Đơn walk-in **khách không có tài khoản** (BE gắn `hostId = chủ sân`) | **Sai** | `myRole = "Host"` thay vì `"CourtOwner"`. Nếu FE dựa vào `myRole` để hiện nút thì sẽ hiện nút của người chơi |
| D11 | Đơn kèo LFG | **Sai số** | `participants[]` chứa cả dòng góp tiền của người chơi kèo, luôn `isCheckedIn = false` (họ check-in bằng vé kèo, trạng thái thật nằm ở `lfg.participants[].isCheckedIn`) → chủ sân thấy "chưa check-in" sai |
| D12 | Muốn biết giờ check-in, ai trễ, ca đã bị kết thúc sớm chưa | **Chưa có** | Không có `checkedInAt`, `isLate`, `checkedOutAt`, `sessionEndedAt`. FE không biết lúc nào ẩn nút "Điểm danh" / "Kết thúc ca" / "Hủy đơn" (phải bấm thử rồi nhận 400) |

### 3.3 Tạo đơn tại quầy (walk-in) – `CreateWalkInBookingAsync` (`BookingService.cs:1816`)

**Đang xử lý**: nhận 1 ca + `numberOfSlots`, hoặc danh sách `courtSlotIds`. Khóa từng ca (`FOR UPDATE`), kiểm tra ca thuộc cơ sở của chủ sân, `Available`, **chưa kết thúc** (được nhận ca đang diễn ra), sân đang nhận đặt, cơ sở không bị tạm ngưng. Gộp ca liền nhau cùng sân thành 1 đơn. Tìm tài khoản khách theo `customerAccountId` hoặc SĐT; không có thì `hostId = chủ sân`. Tiền không qua ví. `autoCheckIn = true` thì check-in luôn.

| # | Tình huống | Đã xử lý | Kết quả |
|---|---|---|---|
| W1 | Khách tới quầy, chọn ca trống đang diễn ra, `autoCheckIn` | Có | 201, đơn `CHECKED_IN` |
| W2 | Đặt trước nhiều ca liền nhau | Có | 1 đơn / 1 dãy ca liền nhau |
| W3 | SĐT trùng tài khoản app | Có | Đơn gắn vào tài khoản khách, khách xem được trong "Đơn của tôi" và lấy được vé QR |
| W4 | Ca không thuộc cơ sở mình | Có | 403 |
| W5 | Ca đã có người đặt / bảo trì | Có | 400 |
| W6 | Ca đã kết thúc | Có | 400 |
| W7 | Sân con / cơ sở bảo trì; cơ sở bị tạm ngưng do khiếu nại | Có | 400 |
| W8 | `customerAccountId` không tồn tại | Có | 404 |
| W9 | Hai quầy đặt cùng ca cùng lúc | Có | Khóa dòng ca, người sau nhận 400 |
| W10 | `autoCheckIn = true` cho **ca tuần sau** (hoặc nhiều ca trải nhiều ngày) | **Sai** | BE check-in luôn mọi ca, không kiểm tra khung giờ check-in. Đơn tương lai đã `CHECKED_IN` → không có lượt check-in thật, giờ check-in ghi sai, lịch sử check-in của khách (nếu có tài khoản) sai |
| W11 | Check-in walk-in không ghi người thao tác | Nhỏ | `CheckInLog.ScannedById = null` (quét QR và điểm danh tay đều ghi) |

### 3.4 Chủ sân hủy đơn – `OwnerCancelBookingAsync` (`BookingService.cs:2041`)

**Đang xử lý**:
- Bắt buộc `cancelReasonId` 1–8 (8 = "Khác", bắt buộc nhập `reason`). Lý do 1–4 là chính đáng, 5–8 không chính đáng.
- Đơn app: chỉ hủy được **trước giờ bắt đầu**, chưa check-in, chưa chốt tiền. Đơn walk-in: hủy được tới khi hết ca.
- Đơn app: hoàn 100% cho từng người đã trả; phạt chủ sân 10% giá trị đơn (20% nếu dưới 48 giờ trước giờ chơi) trừ ví (ví có thể âm); trừ Fair Play chủ sân (chính đáng: −10 nếu dưới 48 giờ; không chính đáng: −20 dưới 48 giờ, −10 từ 48 giờ); cộng `OwnerCancelCount`; mỗi người đã trả nhận 1 mã giảm giá đền bù.
- Đơn có kèo LFG: hủy kèo, hoàn 100% người trong kèo, họ cũng nhận mã đền bù.
- `lockSlotAfterCancel = true` thì ca → `Maintenance`, không thì `Available`.
- Thông báo người đặt, người được đền bù, người trong kèo.

| # | Tình huống | Đã xử lý | Kết quả |
|---|---|---|---|
| C1 | Mất điện, hủy trước 2 ngày, lý do 1 | Có | 200, hoàn 100%, phạt 10%, không trừ Fair Play |
| C2 | Hủy dưới 48 giờ, lý do "Sân có người khác đá" | Có | 200, phạt 20%, −20 Fair Play |
| C3 | Hủy đơn walk-in | Có | 200, không hoàn qua ví, không phạt |
| C4 | Hủy đơn có kèo LFG | Có | Kèo bị hủy, người trong kèo được hoàn 100% + mã đền bù |
| C5 | Không gửi `cancelReasonId` / chọn "Khác" mà không nhập lý do | Có | 400 |
| C6 | Đơn cơ sở khác | Có | 403 |
| C7 | Đơn đã hủy | Có | 400 |
| C8 | Đơn app đã tới giờ / đã check-in / đã chốt tiền | Có | 400, hướng dẫn khách gửi khiếu nại |
| C9 | Hai lần bấm hủy cùng lúc | Có | Khóa dòng đơn, lần sau nhận 400 "đã được hủy trước đó" |
| C10 | Hủy đơn chia tiền **đang chờ góp** (`PENDING`) | **Lưu ý** | Tiền phạt tính trên `totalAmount` cả đơn dù mới có vài người góp. Có thể coi là đúng (chủ sân hủy là lỗi chủ sân), cần nhóm chốt nghiệp vụ |

### 3.5 Đề xuất cho Đơn đặt sân

- **BK-1 (nên sửa)**: Danh sách + chi tiết đơn không tính dòng góp tiền của người chơi kèo LFG vào `participants[]`, `participantCount`, `checkedInCount` (trạng thái của họ đã có trong `lfg`). Hoặc giữ lại nhưng thêm cờ `isLfgShare = true` và lấy `isCheckedIn` từ vé kèo. Đề xuất cách 1 (đơn giản, đúng ý nghĩa).
- **BK-2 (nên sửa)**: API `GET bookings/owner/{id}` luôn trả `myRole = "CourtOwner"` khi người gọi là chủ cơ sở.
- **BK-3 (nên làm)**: Chi tiết đơn thêm (chỉ thêm trường):
  - `participants[].checkedInAt`, `isLate`, `checkedOutAt`, `checkOutType`
  - `checkInOpensAt` (giờ mở check-in), `sessionEndedAt` (nếu chủ sân đã kết thúc ca)
  - `canCheckIn`, `canEndSession`, `canCancel` (BE tính sẵn theo đúng luật hiện tại)
- **BK-4 (nên sửa)**: Walk-in `autoCheckIn` chỉ check-in ca **đang trong khung giờ check-in**; ca tương lai giữ `PAID`, chủ sân check-in sau. Ghi `ScannedById = chủ sân`. Message nêu rõ "đã check-in X/Y ca, các ca còn lại check-in khi tới giờ".
- **BK-5 (nhỏ)**: Danh sách đơn thêm `pendingCount`; các ô đếm tính **trước khi** lọc `status` để tab đếm không đổi khi chuyển tab. Lưu ý: đây là đổi ý nghĩa trường cũ, nếu FE đang dùng các ô này theo kiểu "đếm theo bộ lọc" thì giữ nguyên và chỉ thêm `pendingCount`.

---

## 4. Quét QR check-in, điểm danh thủ công, kết thúc ca

### 4.1 Đang xử lý như nào

Chi tiết đầy đủ ở `docs/FE_CHECKIN_CHECKOUT.md` và `SYSTEM_OVERVIEW.md` mục 8. Tóm tắt:

- **Quét QR** (`CheckInService.ScanQrCodeAsync`): chỉ chủ của đúng cơ sở. Chỉ nhận mã động `TICKET_` (đơn), `TICKETL_` (kèo LFG), `TICKETT_` (giải), đổi mỗi 30 giây, hợp lệ ~60 giây, ký HMAC. Mỗi lần quét khóa dòng (đơn / kèo / vé giải) nên 2 máy quét cùng lúc chỉ ra 1 lượt. Trả `{ ticketType, userId, fullName, avatarUrl }` để chủ sân đối chiếu mặt.
- **Khung giờ** vé đơn / kèo: từ 30 phút trước giờ chơi (Admin chỉnh `CheckInOpenBeforeMinutes`) tới hết ca. Vé giải: từ 45 phút trước trận sắp tới.
- **Điểm danh thủ công** (`OwnerManualCheckInAsync`): 1 người (`participantUserId`), cả đơn (`checkInAllParticipants = true`, mặc định), hoặc chỉ người đặt. Cùng điều kiện với quét QR vé đơn. Bỏ qua người đã bị bỏ khỏi đơn / đã hoàn tiền / người chơi kèo LFG.
- **Trễ > 15 phút**: chỉ phạt với kèo LFG (người chơi kèo, hoặc chủ kèo check-in bằng vé đơn): −10 Fair Play.
- **Kết thúc ca sớm** (`OwnerEndSessionAsync`): trong giờ chơi, check-out mọi lượt đang mở (vé đơn + vé kèo), `CheckOutType = OWNER`, báo người chơi. Không hoàn tiền, ca không mở bán lại. Sau đó không ai check-in thêm được.
- **Tự check-out**: job khi hết ca (`AUTO`).
- **Chốt tiền**: hết ca + 24 giờ, không ai check-in (cả vé đơn lẫn vé kèo) thì `isNoShow = true`.

### 4.2 Happy case

| # | Tình huống | Kết quả |
|---|---|---|
| Q1 | Khách mở vé, chủ sân quét trong khung giờ | 200 "Check-in Booking thành công!", đơn → `CHECKED_IN` |
| Q2 | Đơn chia tiền 4 người, mỗi người quét vé riêng | Mỗi người 1 lượt, chỉ người được quét mới `isCheckedIn` |
| Q3 | Người chơi kèo LFG quét vé kèo | 200, tiền tạm giữ của người chơi chuyển vào tiền sân, chủ kèo được hoàn phần đó |
| Q4 | VĐV quét vé giải | 200, VĐV nhận thông báo "Đã điểm danh giải đấu" |
| Q5 | Khách mất mạng / hết pin, chủ sân điểm danh tay | 200 "Điểm danh thủ công thành công cho N người chơi!" |
| Q6 | Khách về sớm, chủ sân bấm "Kết thúc ca" | 200, người chơi nhận thông báo "Ca chơi đã kết thúc" |
| Q7 | Hết ca không bấm gì | Job tự check-out |

### 4.3 Unhappy case

| # | Tình huống | Đã xử lý | Kết quả |
|---|---|---|---|
| Q8 | Quét ở cơ sở không phải của mình | Có | 403 |
| Q9 | Quét mã tĩnh `BK-/LFG-/TN-`, chuỗi lạ, mã trống | Có | 400 "Mã QR không hợp lệ..." |
| Q10 | Quét ảnh chụp màn hình cũ > 60 giây / mã giả | Có | 400 "...đã hết hạn..." |
| Q11 | Vé thuộc cơ sở khác của cùng chủ / cơ sở khác | Có | 400 "...không thuộc cụm sân hiện tại!" |
| Q12 | Đơn đã hủy / người bị bỏ khỏi đơn | Có | 400 |
| Q13 | Đơn chia tiền chưa góp đủ | Có | 400 |
| Q14 | Quét lại vé đã check-in / 2 máy quét cùng lúc | Có | 400 "Vé cá nhân này đã được điểm danh!" |
| Q15 | Tới sớm hơn khung mở | Có | 400 "Chưa tới giờ check-in. Chỉ được check-in từ HH:mm..." |
| Q16 | Tới sau khi hết ca | Có | 400 "Ca chơi đã kết thúc" |
| Q17 | Chủ sân đã kết thúc ca sớm, người tới sau quét | Có | 400 "Chủ sân đã kết thúc ca chơi này..." |
| Q18 | Vé kèo: kèo đã hủy / người chơi đã rời kèo | Có | 400 |
| Q19 | Vé giải: chưa thanh toán, giải kết thúc / hủy, chưa tới 45 phút trước trận | Có | 400 |
| Q20 | Người chơi kèo LFG mở vé của **đơn** (không phải vé kèo) | Có | 400 "hãy dùng vé kèo" |
| Q21 | Điểm danh tay `participantUserId` không thuộc đơn | Có | 404 |
| Q22 | Kết thúc ca trước giờ bắt đầu / sau khi hết giờ / chưa ai check-in | Có | 400 |
| Q23 | **Người chơi kèo LFG mất mạng / hết pin** | **Chưa** | Điểm danh tay bỏ qua người chơi kèo, quét QR thì cần mã động → **không có cách nào check-in họ**. Hệ quả: tiền tạm giữ của họ không chuyển vào tiền sân, có thể bị tính vắng mặt và trừ Fair Play dù có mặt. Điểm danh tay `participantUserId` = người chơi kèo trả 404 "không nằm trong danh sách" (dễ gây hiểu nhầm) |
| Q24 | Quét vé đơn / kèo thành công nhưng **người chơi không được báo** | **Chưa** | Chỉ vé giải có thông báo. API vé đơn `bookings/{id}/qr-ticket` trả chuỗi, không có `isCheckedIn`, nên màn vé đơn không biết để làm mờ QR; vé vẫn tiếp tục làm mới |
| Q25 | Điểm danh thủ công không báo người chơi | **Chưa** | Như Q24 |

### 4.4 Đề xuất

- **CI-1 (nên sửa, quan trọng nhất)**: Điểm danh tay cho người chơi kèo LFG. `POST bookings/owner/{bookingId}/check-in` với `participantUserId` là người chơi kèo `ACCEPTED` của đơn → chạy đúng luồng check-in vé kèo (khóa kèo + đơn, kiểm tra khung giờ / ca đã kết thúc, phạt trễ, chuyển tiền tạm giữ vào tiền sân, ghi `CheckInLog.LfgParticipantId`, `ScannedById`). `checkInAllParticipants = true` **không** tự điểm danh người chơi kèo (chủ sân phải chọn từng người, tránh điểm danh người vắng mặt). Không đổi request / response shape; `newlyCheckedInCount` tính cả người chơi kèo.
- **CI-2 (nên làm)**: Gửi thông báo "Đã check-in" (`type/referenceType = BOOKING`, `referenceId = bookingId`) khi quét vé đơn, quét vé kèo (`LFG`, `referenceId = cardId`) và điểm danh tay. Lỗi gửi không ảnh hưởng check-in (giống vé giải).
- **CI-3 (tùy chọn)**: `GET bookings/{id}/qr-ticket` khi người gọi đã check-in: vẫn trả 200 mã (không đổi shape), FE dựa vào thông báo CI-2 hoặc `isCheckedIn` trong chi tiết đơn để làm mờ. **Không** đổi `data` từ string sang object vì sẽ làm hỏng màn vé hiện có.
- **CI-4 (dọn dẹp, đã báo trong `FE_CHECKIN_CHECKOUT.md`)**: Bỏ nhận `facilityId / qrCode` qua query string sau khi FE chuyển hẳn sang body.

---

## 5. Tổng hợp vấn đề và đề xuất sửa

| Mã | Khu vực | Vấn đề | Mức | Đổi API? | FE ảnh hưởng | Trạng thái |
|---|---|---|---|---|---|---|
| CI-1 | Check-in | Không điểm danh tay được người chơi kèo LFG | Cao | Không (thêm hành vi) | Có – thêm nút | Đã sửa |
| BK-4 | Walk-in | `autoCheckIn` check-in cả ca tương lai | Cao | Không (đổi kết quả) | Có – hiển thị | Đã sửa |
| BK-1 | Đơn | Số người / trạng thái check-in sai với đơn kèo LFG | Trung bình | Đổi số liệu | Có – kiểm tra hiển thị | Đã sửa |
| CI-2 | Check-in | Không báo người chơi khi check-in vé đơn / kèo | Trung bình | Thêm thông báo | Có – xử lý thông báo | Đã sửa |
| BK-3 | Đơn | Chi tiết đơn thiếu giờ check-in, cờ hành động | Trung bình | Thêm trường | Có – dùng trường mới | Đã sửa |
| BK-2 | Đơn | `myRole` sai với đơn walk-in không tài khoản | Thấp | Đổi giá trị | Có nếu FE dùng `myRole` | Đã sửa |
| CAL-1 | Lịch | Không đếm ca đang chờ góp tiền | Thấp | Thêm trường | Tùy chọn | Đã sửa |
| CAL-2 | Lịch | Không đánh dấu ca có kèo LFG | Thấp | Thêm trường | Tùy chọn | Đã sửa |
| BK-5 | Đơn | Ô đếm bị lọc theo status, thiếu `pendingCount` | Thấp | Thêm trường (+ có thể đổi ý nghĩa) | Tùy chọn | Đã sửa |
| C10 | Hủy | Phạt chủ sân tính trên tổng đơn khi đơn đang chờ góp | Cần chốt nghiệp vụ | – | Không | Chưa (chờ chốt) |
| CI-4 | Check-in | Bỏ query string của API scan | Dọn dẹp | Có (bỏ cách cũ) | Có – đã có trong checklist cũ | Chưa (chờ FE) |

Không phát hiện lỗi về quyền (chủ sân không xem / thao tác được cơ sở người khác ở mọi API trên) và lỗi tranh chấp (quét / điểm danh / kết thúc ca / hủy đều khóa dòng).

Thứ tự đề xuất làm BE: CI-1 → BK-4 → BK-1 → CI-2 → BK-3 → BK-2 → phần còn lại. Mỗi mục kèm test trong `SEP490_SPORTNEXUS.Tests` (giống `CheckInFlowFixTests.cs`). Không cần migration.

---

## 6. Ảnh hưởng FE và việc FE cần làm sau khi BE sửa

> BE đã sửa. Hướng dẫn chi tiết cho FE (request / response, gợi ý giao diện): `docs/FE_VAN_HANH_CHU_SAN.md`. Mục dưới giữ lại bản tóm tắt.

### 6.1 Bắt buộc khi BE làm

| Đề xuất BE | FE cần làm |
|---|---|
| **CI-1** | Màn chi tiết đơn của chủ sân, khối "Kèo LFG" (`data.lfg.participants[]`): với người `status = ACCEPTED` và `isCheckedIn = false`, thêm nút **"Điểm danh"** gọi `POST /api/v1/bookings/owner/{bookingId}/check-in` body `{ "participantUserId": "<userId>" }`. Thành công: tải lại chi tiết đơn, hiện `message` (có thể kèm câu bị trừ Fair Play nếu trễ). Nút "Điểm danh tất cả" giữ nguyên, **không** điểm danh người chơi kèo. |
| **BK-4** | Màn tạo walk-in: sau khi tạo, đọc `data.bookings[].status` từng ca (ca tương lai sẽ là `PAID` dù bật `autoCheckIn`), hiện `message`. Nên đổi nhãn checkbox thành "Check-in ngay (chỉ áp dụng ca đang diễn ra / sắp bắt đầu)". |
| **BK-1** | Màn danh sách / chi tiết đơn: `participantCount`, `checkedInCount`, `participants[]` sẽ **không còn** người chơi kèo LFG. Hiển thị người chơi kèo **chỉ** từ `data.lfg.participants[]`. Nếu FE đang tự cộng hai danh sách hoặc tự lọc dòng không vé thì bỏ đi. Tổng người tới sân = `checkedInCount` (đơn) + `lfg.checkedInCount`. |
| **CI-2** | Xử lý 1 thông báo mới "Đã check-in" (`type BOOKING`/`referenceId = bookingId`, hoặc `type LFG`/`referenceId = cardId`). Bấm vào mở chi tiết đơn / kèo. Màn vé đang mở nhận thông báo này thì làm mờ QR và dừng làm mới (giống vé giải). |
| **BK-2** | Nếu FE dùng `myRole` để chọn nút trên màn chủ sân: sau sửa, đơn walk-in không tài khoản trả `"CourtOwner"` → hiện đúng nút chủ sân. Màn chủ sân nên luôn hiện bộ nút chủ sân bất kể `myRole`. |

### 6.2 Nên làm khi BE thêm trường (không làm cũng không lỗi)

| Đề xuất BE | FE nên làm |
|---|---|
| **BK-3** | Chi tiết đơn: hiện giờ check-in / check-out, nhãn "Trễ" (`isLate`), nhãn "Ca đã kết thúc lúc HH:mm" (`sessionEndedAt`). Ẩn / làm mờ nút theo `canCheckIn`, `canEndSession`, `canCancel` thay vì để chủ sân bấm rồi nhận 400. Trước giờ mở: hiện "Mở check-in lúc `checkInOpensAt`". |
| **CAL-1** | Lịch: thêm ô thống kê "Chờ góp tiền" (`pendingSlots`) và màu riêng cho ca `Locking`. |
| **CAL-2** | Lịch: icon "Kèo LFG" trên ca có `lfgCardId`. |
| **BK-5** | Tab trạng thái của danh sách đơn: dùng các ô đếm làm số trên tab, thêm tab "Chờ góp tiền" (`pendingCount`). |

### 6.3 Checklist FE (sau khi BE sửa)

- [ ] Nút "Điểm danh" cho từng người chơi kèo LFG trong chi tiết đơn (CI-1)
- [ ] Màn tạo walk-in đọc trạng thái từng ca, đổi nhãn "Check-in ngay" (BK-4)
- [ ] Bỏ người chơi kèo khỏi danh sách người tham gia đơn, lấy từ `lfg.participants` (BK-1)
- [ ] Xử lý thông báo "Đã check-in", làm mờ QR màn vé đơn / vé kèo (CI-2)
- [ ] Màn chủ sân không phụ thuộc `myRole` (BK-2)
- [ ] (Tùy chọn) Giờ check-in, nhãn trễ, cờ ẩn nút (BK-3); thống kê lịch (CAL-1, CAL-2); tab đếm (BK-5)

### 6.4 Kiểm thử nhanh trên FE (sau khi BE sửa)

1. Kèo LFG 4 người, 1 người chơi kèo không mở được vé → chủ sân bấm "Điểm danh" người đó trong chi tiết đơn → 200, khối kèo hiện người đó đã check-in.
2. Bấm "Điểm danh tất cả" trên đơn kèo → chỉ chủ kèo được điểm danh, người chơi kèo không bị điểm danh tự động.
3. Tạo walk-in 1 ca tuần sau, bật "Check-in ngay" → ca đó `PAID`, không `CHECKED_IN`.
4. Đơn kèo LFG, 3 người chơi kèo quét vé kèo → danh sách đơn không còn hiện "1/4 đã check-in".
5. Quét vé đơn → người chơi nhận thông báo "Đã check-in", màn vé làm mờ QR.
6. Mở chi tiết đơn walk-in khách không tài khoản → hiện nút của chủ sân (Hủy, Điểm danh, Kết thúc ca).
