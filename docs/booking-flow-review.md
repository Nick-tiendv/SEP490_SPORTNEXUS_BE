# Rà soát luồng Booking sân (BE) – Happy / Unhappy case, đề xuất sửa, ảnh hưởng FE

> Phạm vi: `BookingController`, `BookingService`, `BookingPayoutHelper`, `BookingSettlementService` + `BookingSettlementWorker`, `CheckInService` (phần booking), `VoucherService` (phần booking), `CourtSlotService` (khóa ca).
> Rà soát trên nhánh `feature/SCRUM-40-Fix-LFG-Cancel-Booking` (commit `f13fc6e`).
>
> **Trạng thái (26/11/2026):** đã sửa B1, B2, B3, B4, B5, B6, B8.1, B8.2, B8.3, B8.6; B8.4 giữ nguyên chính sách, chỉ trả thêm thông tin voucher cho FE; B8.5 kiểm tra lại không phải lỗi; **B7 chưa sửa** (giữ ca đã gộp, FE render theo giờ thực tế). Test: `SEP490_SPORTNEXUS.Tests/BookingFlowFixTests.cs`. Bàn giao FE: `docs/booking-fe-handoff.md` / `.docx`.

---

## 1. Tổng quan mô hình

### 1.1 Trạng thái

| Thực thể | Trạng thái | Ý nghĩa |
|---|---|---|
| `Booking.Status` | `PENDING` | Đơn chia tiền đang chờ bạn bè góp (ca ở `Locking`) |
| | `PAID` | Đã đủ tiền, ca ở `Booked`, có vé QR |
| | `CHECKED_IN` | Có ít nhất 1 người check-in |
| | `CANCELLED` | Đã hủy (người đặt / chủ sân / admin / hệ thống) |
| `CourtSlot.Status` | `Available` / `Locking` / `Booked` / `Maintenance` / `Reserved` | Reserved = giữ cho giải đấu |
| `BookingParticipant.PaymentStatus` | `PENDING` → `HELD` → `RELEASED` / `REFUNDED` | `PAID` chỉ dùng cho walk-in |

### 1.2 Dòng tiền (escrow trong ví người chơi)

```
Trả tiền:          Balance ──► FrozenBalance (người trả)            [FREEZE / BOOKING_HOLD]
Chơi xong + 24h:   FrozenBalance ──► ví chủ sân (trừ phí nền tảng)  [RELEASE + BOOKING_EARNING]
Hủy trước giờ:     phần hoàn ──► Balance người trả; phần phí hủy ──► chủ sân
Hoàn sau khi chốt: trừ lại ví chủ sân (có thể âm) ──► người trả     [BOOKING_CLAWBACK]
Voucher:           Ví Nền Tảng bù phần giảm cho chủ sân             [SYSTEM_SUBSIDY]
```

### 1.3 Endpoint

| Vai trò | Endpoint | Hàm |
|---|---|---|
| Player | `POST /api/v1/bookings` | `CreateBookingAsync` |
| | `POST /{id}/join` | `JoinBookingAsync` (bạn bè góp tiền) |
| | `POST /{id}/pay-remaining` | `PayRemainingAsync` (host trả thay) |
| | `POST /{id}/participants` | `AddParticipantsAsync` (mời thêm, chia lại) |
| | `GET /{id}/cancel-preview`, `POST /{id}/cancel` | Xem trước / hủy |
| | `GET /{id}/qr-ticket`, `GET /my-bookings`, `GET /upcoming`, `GET /{id}` | Vé QR, danh sách, chi tiết |
| Owner | `POST /owner/walk-in`, `POST /owner/{id}/cancel`, `POST /owner/{id}/check-in`, `POST /owner/{id}/end`, `GET /owner` | Walk-in, hủy, check-in tay, kết thúc ca sớm, danh sách |
| Admin | `GET /admin`, `GET /admin/statistics`, `POST /admin/{id}/cancel` | Quản lý, thống kê, hủy kèm % hoàn |
| Worker (5 phút/lần) | `BookingSettlementWorker` | Nhắc / hủy đơn chia tiền, hủy kèo LFG thiếu người, chốt tiền, auto check-out |

---

## 2. Luồng chi tiết và các case

### 2.1 Tạo đơn – `CreateBookingAsync`

**Các bước:** kiểm tra bị cấm đặt → resolve danh sách ca (`CourtSlotId` / `CourtSlotIds` / `NumberOfSlots`) → mở transaction → khóa từng ca `FOR UPDATE` theo thứ tự GUID (tránh deadlock) → gộp ca liền nhau cùng sân thành 1 ca dài (1 đơn, 1 QR) → xác định gói định kỳ → tính giá từ DB (bỏ qua `TotalAmount` của client) → voucher → chia tiền → giữ tiền → tạo Booking + Participant → commit → thông báo + email vé.

**Happy case (đã có):**

| # | Case | Kết quả |
|---|---|---|
| H1 | Đặt 1 ca, đủ tiền | 201, `PAID`, ca `Booked`, tiền vào FrozenBalance, thông báo host + chủ sân, email vé |
| H2 | Đặt N ca liên tiếp (`NumberOfSlots`, tối đa 24) | Gộp thành 1 đơn dài |
| H3 | Nhiều ca rời / nhiều sân con cùng cơ sở, cùng môn | Mỗi cụm liền nhau = 1 đơn; trả `bookingIds[]` |
| H4 | Gói định kỳ (≥ 4 buổi, cùng sân, cùng thứ + giờ, tuần liên tiếp, dài bằng nhau) | Chung `RecurringGroupId`, giảm `Facility.RecurringDiscountPercent` (chủ sân chịu) |
| H5 | Voucher (chỉ khi tạo đúng 1 đơn, không chia tiền) | Giảm theo %, khóa voucher `FOR UPDATE`, hệ thống bù cho chủ sân |
| H6 | Chia tiền (có `ParticipantIds`, kể cả khi FE quên `IsSplitPayment`) | `PENDING`, ca `Locking`, host trả phần mình + phần lẻ, hạn 30 phút (không quá giờ bắt đầu) |

**Unhappy case (đã chặn):**

| # | Case | Phản hồi |
|---|---|---|
| U1 | Body null | 400 |
| U2 | Đang bị Auto-Ban hủy đơn | 403 + `bookingBannedUntil` |
| U3 | Không chọn ca / `NumberOfSlots` > 24 / không đủ N ca / ca ngắt quãng | 400 |
| U4 | Ca không tồn tại | 404 |
| U5 | Ca đã qua giờ bắt đầu | 400 |
| U6 | Ca không `Available` (đã đặt, đang khóa, bảo trì, giữ cho giải) | 400 |
| U7 | Sân con / cơ sở ngưng hoạt động, cơ sở bị đình chỉ | 400 |
| U8 | Khác cơ sở hoặc khác môn trong 1 lần đặt | 400 |
| U9 | `IsRecurring = true` nhưng không thành gói | 400 kèm lý do |
| U10 | Gói định kỳ + chia tiền | 400 |
| U11 | Voucher + nhiều đơn / voucher + chia tiền / voucher không hợp lệ, hết hạn, đã dùng, không phải của mình | 400 |
| U12 | Bạn được mời không tồn tại / bị khóa | 400 |
| U13 | Không đủ số dư | 400 |
| U14 | 2 người đặt cùng ca đồng thời | Người sau bị chặn nhờ khóa `FOR UPDATE` → 400 (U6) |
| U15 | Lỗi bất kỳ | Rollback toàn bộ, 500 |

### 2.2 Chia tiền – Join / PayRemaining / AddParticipants / Expire

| # | Case | Xử lý hiện tại |
|---|---|---|
| H7 | Bạn bè `join`, đủ người | Giữ tiền, chuyển `PAID`, ca `Booked`, thông báo mọi người + chủ sân, email vé |
| H8 | Host `pay-remaining` | Host trả nốt, người chưa góp bị xóa mềm, đơn `PAID` |
| H9 | Host mời thêm người (chưa ai góp) | Chia lại đều, hoàn chênh lệch cho host |
| H10 | Còn ≤ 15 phút trước hạn | Worker nhắc host trả bù (1 lần) |
| H11 | Quá hạn chưa đủ | Worker hủy đơn, hoàn 100% người đã trả, mở lại ca |
| U16 | Join đơn đã hủy / đã xác nhận / quá hạn / không được mời / đã trả / không đủ tiền | 400 |
| U17 | Người khác gọi pay-remaining | 403 |
| U18 | Mời thêm khi đã có bạn góp, hoặc mời người đã có | 400 |

### 2.3 Hủy đơn

**Người đặt – `CancelBookingAsync`** (bậc thang `BookingCancelPolicy`):

| Thời gian trước giờ chơi | Đơn lẻ | Gói định kỳ (tính theo buổi đầu, hủy cả gói) |
|---|---|---|
| ≥ 7 ngày | Hoàn 100% | Hoàn 100% |
| 3 – 7 ngày | 80% | 80% |
| 48h – 3 ngày | 50% | 50% |
| < 48h | 0% | **Không được hủy** |
| Đơn chia tiền `PENDING` | 100% | – |

Phần không hoàn chuyển cho chủ sân (trừ phí nền tảng). Auto-Ban: trong 30 ngày ≥ 3 lần hủy muộn hoặc ≥ 5 lần hủy bất kỳ → cấm đặt 7 ngày, trừ 15 Fair Play; tái phạm trong 90 ngày → tạo ticket cho Admin.

Đã chặn: không phải host (403), đã hủy, đã check-in, ca đã bắt đầu, đơn đang gắn kèo LFG còn hoạt động (phải hủy qua kèo).

**Chủ sân – `OwnerCancelBookingAsync`:** bắt buộc `CancelReasonId` (1–8, số 8 phải nhập lý do). Hoàn 100% cho khách, hủy kèo LFG gắn kèm, phạt chủ sân 10% (≥ 48h) / 20% (< 48h) giá trị đơn, trừ Fair Play theo lý do, cấp voucher đền bù cho mọi người đã trả. Tùy chọn khóa ca sang `Maintenance`.

**Admin – `AdminCancelBookingAsync`:** chọn `RefundPercentage` 0–100; tiền đã chốt thì trừ ngược ví chủ sân; người tham gia kèo LFG luôn được hoàn đủ.

### 2.4 Check-in, kết thúc ca, chốt tiền

- Quét QR động (đổi mỗi 30 giây, có ký) hoặc check-in tay; chỉ trong khung giờ cho phép; đơn `PENDING` / `CANCELLED` bị chặn; `PAID` → `CHECKED_IN`.
- Chủ sân "kết thúc sớm": check-out mọi người, không hoàn tiền, sau đó không check-in thêm được.
- Worker chốt tiền khi `EndTime + 24h` (hạn khiếu nại) và không có khiếu nại đang mở; không ai check-in thì đánh dấu `IsNoShow` (vẫn trả tiền cho chủ sân).

### 2.5 Walk-in – `CreateWalkInBookingAsync`

Chủ sân tạo đơn tại quầy; gắn vào tài khoản khách nếu có `CustomerAccountId` hoặc SĐT trùng, không thì `HostId = ownerId`. Thông tin khách lưu trong `DynamicQRCode = "WALKIN|tên|sđt|ghi chú"`. Không qua ví, không chốt tiền, hủy không hoàn qua app.

---

## 3. Vấn đề phát hiện và đề xuất sửa

Mức độ: 🔴 nên sửa trước khi demo/bảo vệ · 🟠 nên sửa · 🟡 nhỏ / cần chốt nghiệp vụ.

### 🔴 B1. Ba luồng hủy không khóa dòng Booking → có thể hoàn tiền 2 lần
- **Hiện tại:** `JoinBooking`, `PayRemaining`, `AddParticipants`, `ExpireUnpaidSplit`, `SettleDue` đều chạy `SELECT ... FOR UPDATE` trên `Bookings`. Nhưng `CancelBookingAsync`, `OwnerCancelBookingAsync`, `AdminCancelBookingAsync` thì không.
- **Kịch bản lỗi:** bấm hủy 2 lần liên tiếp (double-tap, mạng chập chờn) hoặc chủ sân và admin hủy cùng lúc. Cả 2 request đều đọc thấy `PAID` và participant `HELD`, nên cả 2 đều cộng tiền hoàn vào `Balance`. `FrozenBalance` bị kẹp `Math.Max(0, …)` nên lỗi không lộ ra ngay. Tương tự khi chủ sân hủy đúng lúc worker đang chốt tiền: người chơi có thể vừa được hoàn vừa trả tiền cho chủ sân.
- **Đề xuất:** đầu mỗi hàm hủy (sau khi mở transaction) thêm `SELECT 1 FROM "Bookings" WHERE "Id" = {id} FOR UPDATE`, rồi mới load booking. Với gói định kỳ thì khóa cả các đơn trong gói theo thứ tự Id. Thêm test chạy 2 lần hủy song song.
- **FE:** không phải sửa gì. Nên disable nút Hủy trong lúc request đang chạy (để tránh gửi 2 lần).

### 🔴 B2. Chủ sân hủy được cả đơn đã chơi / đã chốt tiền
- **Hiện tại:** `OwnerCancelBookingAsync` chỉ chặn đơn `CANCELLED`. Đơn `CHECKED_IN`, đơn đã hết giờ, đơn đã `SettledAt` vẫn hủy được. Khi đó BE hoàn 100% cho khách (trừ ngược ví chủ sân), phạt chủ sân, trừ Fair Play và cấp voucher, rồi mở lại một ca đã qua.
- **Đề xuất:** chặn khi `CourtSlot.StartTime <= now` (hoặc ít nhất khi `EndTime <= now` / `SettledAt != null` / `CHECKED_IN`). Hoàn tiền sau giờ chơi nên đi qua khiếu nại → Admin (`AdminCancelBookingAsync` đã hỗ trợ).
- **FE (Owner):** ẩn/disable nút "Hủy đơn" khi ca đã bắt đầu hoặc đơn đã `CHECKED_IN`; hiển thị message 400 mới.

### 🟠 B3. Đơn chia tiền nhiều Booking: bạn bè chỉ được dẫn tới đơn đầu tiên
- **Hiện tại:** chọn nhiều ca rời (hoặc nhiều sân) kèm `ParticipantIds` sẽ tạo N đơn `PENDING`. Bạn bè phải `join` **từng đơn**. Nhưng thông báo chỉ trỏ tới `firstBooking.Id`, và số tiền trong thông báo là tổng mọi đơn. Bạn bè chỉ góp đơn đầu thì các đơn còn lại tự hủy sau 30 phút, kết quả là đặt được một phần, mất một phần.
- **Đề xuất (đơn giản nhất):** giống voucher, chỉ cho chia tiền khi tạo ra đúng 1 Booking (`lockedSlots.Count == 1`), còn lại trả 400 "Chia tiền chỉ áp dụng cho 1 khung giờ liền nhau trên 1 sân". Cách khác (nhiều việc hơn): join theo nhóm (thêm `SplitGroupId`, 1 endpoint join trả cho tất cả đơn).
- **FE:** khi bật chia tiền thì chỉ cho chọn các ca liền nhau trên 1 sân con; nếu không, hiện lỗi từ BE.

### 🟠 B4. Người bị bỏ khỏi đơn (IsDeleted) vẫn hiện trong danh sách / chi tiết / check-in
- **Hiện tại:** `GetMyBookingsAsync`, `GetUpcomingBookingsAsync`, `GetBookingDetailAsync` (kiểm tra quyền + danh sách participant), `MapBookingSummaries` (`ParticipantCount`, `MyPaymentStatus`), danh sách Owner/Admin (`ParticipantCount`, `CheckedInCount`) và `OwnerManualCheckInAsync` (check-in cả người đã bị xóa) đều **không lọc `!p.IsDeleted`**. Sau khi host `pay-remaining`, người chưa góp vẫn thấy đơn trong "Lịch của tôi" với trạng thái `PENDING`, và chi tiết đơn vẫn liệt kê họ.
- **Đề xuất:** thêm `!p.IsDeleted` ở mọi chỗ trên.
- **FE:** người bị bỏ sẽ không còn thấy đơn. Bấm vào thông báo cũ "Bạn không cần góp tiền nữa" sẽ nhận **403**, nên FE cần xử lý 403 ở màn chi tiết (hiện "Bạn không còn trong đơn này" thay vì màn lỗi). Số người tham gia hiển thị sẽ giảm đúng.

### 🟠 B5. Khách tự hủy được đơn walk-in mà chủ sân gắn vào tài khoản của họ
- **Hiện tại:** walk-in có SĐT trùng tài khoản thì `HostId = khách`. Khách vào app bấm hủy → `CancelBookingAsync` cho qua (vì họ là host): không hoàn tiền, không Auto-Ban, mở lại ca, **không thông báo chủ sân**. Chủ sân đã thu tiền mặt nhưng ca bị nhả cho người khác đặt.
- **Đề xuất:** trong `CancelBookingAsync` (và `GetCancelPreviewAsync`) trả 400/403 với đơn walk-in: "Đơn đặt tại quầy, vui lòng liên hệ chủ sân để hủy".
- **FE:** `BookingSummaryResponse` hiện **chưa có `IsWalkIn`** (chỉ có ở detail). Đề xuất BE thêm `IsWalkIn` vào summary, FE ẩn nút Hủy cho đơn walk-in ở cả danh sách và chi tiết.

### 🟠 B6. FE không có hạn góp tiền để đếm ngược
- **Hiện tại:** `PaymentDeadline` chỉ trả trong response lúc tạo đơn. `BookingSummaryResponse` / `BookingDetailResponse` không có, nên người được mời (vào từ thông báo) không biết còn bao lâu. Ngoài ra worker chạy 5 phút/lần nên đơn có thể vẫn `PENDING` thêm tối đa 5 phút sau hạn (join đã bị chặn đúng).
- **Đề xuất:** thêm `PaymentDeadline` (giờ VN) vào summary + detail.
- **FE:** hiện đếm ngược; khi `now > paymentDeadline` mà vẫn `PENDING` thì hiện "Đang hủy do quá hạn" và ẩn nút Góp tiền / Trả thay / Mời thêm.

### 🟡 B7. Ca đã gộp không được tách lại khi hủy
- `MergeConsecutiveSlots` sửa thẳng ca đầu (kéo dài `EndTime`, cộng `Price`) và xóa mềm các ca sau. Khi hủy, ca dài trở về `Available` nhưng không tách lại. Ví dụ 8 ca 15 phút bị gộp thành 1 ca 2 giờ thì người sau chỉ đặt được nguyên 2 giờ đó.
- **Đề xuất:** chốt nghiệp vụ. Hoặc chấp nhận (ghi vào tài liệu), hoặc khi hủy thì tách lại theo `SlotMinutes` của sân (tương tự `CourtSlotMerger.UndoAsync` nhưng phải lưu thông tin gộp).
- **FE:** nếu giữ nguyên: lưới giờ có thể hiện 1 ca dài sau khi có người hủy, FE cần render theo `startTime/endTime` thực tế, không giả định độ dài cố định.

### 🟡 B8. Các điểm nhỏ khác

| # | Vấn đề | Đề xuất | FE |
|---|---|---|---|
| B8.1 | `PayRemainingAsync` không kiểm tra `PaymentDeadline` (trả thay được sau hạn nếu worker chưa chạy) | Chặn giống `JoinBooking`, hoặc cố ý cho phép (cứu đơn) thì ghi rõ | Ẩn nút khi quá hạn (đi cùng B6) |
| B8.2 | Hủy đơn chia tiền `PENDING`: người chưa góp không được báo; chủ sân lại nhận "Khách đã hủy" cho đơn họ chưa từng được báo | Báo người được mời; không báo chủ sân nếu đơn còn `PENDING` | Không |
| B8.3 | Walk-in không chặn ca đã qua giờ và không chặn cơ sở bị đình chỉ (`IsSuspended`) | Chốt nghiệp vụ: cho phép ca đang diễn ra nhưng chặn ca đã kết thúc; chặn cơ sở đình chỉ | Hiện message lỗi |
| B8.4 | Voucher: hủy hoàn 50%/80% vẫn trả voucher cho khách (và thu lại tiền bù của chủ sân) | Chốt nghiệp vụ: chỉ trả voucher khi hoàn 100%? | Text cancel-preview nên nói rõ voucher có được trả lại không (BE có thể thêm `voucherReturned` vào preview) |
| B8.5 | Admin hủy: `penaltyAmount` ban đầu tính trên `TotalAmount` (kể cả phần chưa góp của đơn `PENDING`); đã ghi đè đúng sau khi gọi `RefundAsync`, chỉ log sai nếu walk-in | Không cần sửa gấp | Không |
| B8.6 | `GetOwnerBookingsAsync` / `GetAdminBookingsAsync` load toàn bộ đơn vào RAM rồi mới phân trang | Đếm/tổng bằng query, `Skip/Take` trên DB | Không |

---

## 4. Thứ tự sửa đề xuất

1. **B1** (khóa Booking khi hủy) và **B2** (chặn chủ sân hủy đơn đã chơi): lỗi tiền, không đổi API.
2. **B4** (lọc IsDeleted) và **B5** (chặn khách hủy walk-in, thêm `IsWalkIn` vào summary).
3. **B3** (giới hạn chia tiền 1 đơn) và **B6** (thêm `PaymentDeadline`).
4. Chốt nghiệp vụ cho B7, B8.3, B8.4 với team.

Mỗi mục sửa nên kèm test trong `SEP490_SPORTNEXUS.Tests/BookingServiceTests.cs`. Các test hiện có chưa phủ: hủy song song, chủ sân hủy sau giờ chơi, chia tiền nhiều đơn, người bị bỏ khỏi đơn xem danh sách, khách hủy walk-in.

## 5. Checklist cho FE sau khi BE sửa

- [ ] Disable nút Hủy trong lúc request đang chạy (B1).
- [ ] Owner: ẩn nút Hủy khi ca đã bắt đầu / `CHECKED_IN`; hiện message 400 (B2).
- [ ] Màn đặt sân: khi bật chia tiền chỉ cho chọn ca liền nhau trên 1 sân; hiện lỗi 400 (B3).
- [ ] Màn chi tiết đơn: xử lý 403 cho người đã bị bỏ khỏi đơn (B4).
- [ ] Dùng trường mới `isWalkIn` ở danh sách "Lịch của tôi"; ẩn nút Hủy cho đơn walk-in (B5).
- [ ] Dùng trường mới `paymentDeadline`: đếm ngược, hết hạn thì ẩn Góp tiền / Trả thay / Mời thêm (B6, B8.1).
- [ ] Lưới giờ render theo `startTime/endTime` thực tế của ca (B7).
