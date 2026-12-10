# Hướng dẫn FE: Thay đổi luồng Kinh doanh của chủ sân

> BE cập nhật ngày 26/11/2026, nhánh `feature/SCRUM-40-Fix-LFG-Cancel-Booking`. **Không có migration mới.**
> Phạm vi: Giải đấu (tiền thuê sân), Quảng bá (gói đẩy tin), Đánh giá, Khiếu nại, Doanh thu, Rút tiền.
> Shop tại sân đã sửa ở đợt trước, xem `docs/FE_PRO_SHOP.md`.
> Phân tích đầy đủ (HappyCase / UnHappyCase, mã vấn đề K1, T2...): `docs/PHAN_TICH_KINH_DOANH_CHU_SAN.md`.

## 1. Tóm tắt

**Bắt buộc rà soát (đổi hành vi):**

1. **Khiếu nại đã được xử lý trả 409** (trước là 400) ở `owner/{id}/accept-refund` và `admin/{id}/resolve`. FE phải tải lại chi tiết khi gặp 409 (mục 2.1).
2. **Chủ sân không tự trả được ca đã cho thuê** của giải người ngoài đã duyệt (`court-blocks/release` trả 400). Chỉ Admin trả được (mục 2.2).
3. **Đơn đã chơi được hoàn do khiếu nại giữ nguyên trạng thái** `CHECKED_IN` / `PAID`, không còn chuyển `CANCELLED` (mục 2.3).
4. **`/reports/owner/*` chỉ còn role `Owner`.** Admin dùng `/reports/admin/*` (mục 2.4).

**Nên làm (trường / API mới):**

5. Khiếu nại: `ownerResponseDeadline`, `isOwnerResponseOverdue`, `isWalkInBooking` (mục 3.1).
6. Chủ sân báo cáo đánh giá: `TargetType = FACILITY_REVIEW` (mục 3.2).
7. Dashboard: tách "Giá trị đơn" và "Thực nhận về ví", thêm tiền thuê sân giải và Shop (mục 3.3).
8. Thống kê doanh thu: nguồn mới `TOURNAMENT_RENT`, chi phí và lợi nhuận ròng (mục 3.4).
9. Gói đẩy tin: trạng thái `CANCELLED`, `refundedAmount`, `targetStatus` (mục 3.5).
10. Admin hủy giải: `rentRefundPercent` (mục 3.6).
11. Giải tại cơ sở của tôi: `courtRentHeld`, `courtRentEarned` (mục 3.7).
12. Rút tiền: `GET /wallet/withdrawals/config`, `holderMatchesKyc` (mục 3.8).
13. Nhãn lịch sử ví mới (mục 3.9).

BE tự xử lý, FE không cần sửa code: mục 4.

Không đổi: URL các API cũ, tên các trường response đang có. Chỉ **thêm** trường mới, trừ các mục ở phần 2.

---

## 2. Bắt buộc

### 2.1 Khiếu nại đã xử lý: 409 thay cho 400

| API | Trước | Nay |
|---|---|---|
| `POST /api/v1/reports/owner/{id}/accept-refund` | 400 "Đơn khiếu nại này đã được giải quyết hoặc đóng..." | **409**, message thêm "Vui lòng tải lại để xem kết quả." |
| `POST /api/v1/reports/admin/{id}/resolve` | 400 "...đã được giải quyết hoặc đã đóng trước đó..." | **409** |

Lý do: BE khóa dòng khiếu nại + đơn đặt sân khi xử lý. Chủ sân đồng ý hoàn đúng lúc Admin phân xử chỉ còn 1 lần hoàn tiền; request đến sau nhận 409.

**FE (chủ sân + Admin):**
- Khóa nút "Đồng ý hoàn tiền" / "Phân xử" trong lúc gọi API.
- Gặp 409: hiện `message`, gọi lại `GET /reports/owner/{id}` (hoặc `/reports/admin/{id}`) để thấy trạng thái mới.

### 2.2 `POST /api/v1/tournaments/{id}/court-blocks/release`

**Chủ sân** gọi cho giải **người ngoài tổ chức đã được duyệt**:
- Ca Ban tổ chức đã thuê (tiền thuê đang giữ) **không được trả**. Chỉ còn ca đó → **400**:
  *"Các ca này Ban tổ chức đã thuê cho giải đã được duyệt, chủ sân không tự trả được. Vui lòng liên hệ Quản trị viên nếu cần đổi ca."*
- Có cả ca thuê và ca không thuê → 200, chỉ trả ca không thuê; message thêm *"N ca Ban tổ chức đã thuê vẫn giữ (chỉ Quản trị viên trả được)"*. `data.matchedSlots` vẫn đếm cả ca bị giữ lại.

**Admin** gọi (role Admin): trả được mọi ca, hoàn 100% tiền thuê cho Ban tổ chức như cũ.

Giải đang chờ duyệt hoặc chủ sân tự tổ chức: như cũ.

Mỗi khi ca bị trả bởi người khác Ban tổ chức, Ban tổ chức nhận thông báo **"Ca sân của giải đã bị trả"** (type `TOURNAMENT`, referenceId = id giải).

**FE:**
- Màn lịch sân giải của chủ sân: với giải người ngoài đã duyệt (`isOrganizer = false`, `approvalStatus = APPROVED`), ẩn / disable nút "Trả ca" cho ca đã thuê, hoặc hiện cảnh báo *"Ca đã cho thuê, liên hệ Quản trị viên để đổi"*.
- Màn Admin: giữ nút "Trả ca".
- Màn Ban tổ chức: bấm thông báo mở lịch sân để phân lại sân.

### 2.3 Hoàn tiền khiếu nại cho đơn đã chơi

Đơn đã check-in hoặc đã qua giờ ca, bị khiếu nại và được hoàn (chủ sân đồng ý hoặc Admin REFUND):
- Trước: đơn chuyển `CANCELLED`, có bản ghi hủy; dashboard tính phần giữ lại là "phí hủy".
- Nay: **trạng thái đơn giữ nguyên** (`CHECKED_IN` / `PAID`), không có bản ghi hủy; `refundedAmount` của đơn tăng.

Đơn **chưa chơi** (chưa tới giờ) được hoàn: vẫn chuyển `CANCELLED` như cũ.

**FE (lịch sử đặt sân, chi tiết đơn của khách / chủ sân / Admin):**
- Không suy ra "đã hủy" từ việc có hoàn tiền. Khi `status` khác `CANCELLED` mà `refundedAmount > 0`: hiện *"Đã hoàn X Điểm do khiếu nại"*.
- Màn khiếu nại: `bookingStatus` trong chi tiết có thể vẫn là `CHECKED_IN` sau khi `RESOLVED_REFUNDED`.

### 2.4 `/api/v1/reports/owner/*` chỉ cho `Owner`

`GET /reports/owner`, `GET /reports/owner/{id}`, `POST /reports/owner/{id}/respond`, `POST /reports/owner/{id}/accept-refund` bỏ role `Admin` (trước đây Admin gọi luôn bị 403). Admin gọi giờ nhận 403 từ framework. **FE Admin dùng `/reports/admin/*`.**

---

## 3. Nên làm

### 3.1 Khiếu nại: hạn phản hồi và đơn vãng lai

Danh sách và chi tiết khiếu nại (`/reports/my-reports`, `/reports/{id}`, `/reports/owner...`, `/reports/admin...`) thêm:

| Trường | Kiểu | Ý nghĩa |
|---|---|---|
| `ownerResponseDeadline` | datetime? | `createdAt + 48 giờ`. Chỉ có với `targetType` BOOKING / FACILITY |
| `isOwnerResponseOverdue` | bool | Đơn còn mở, chủ sân chưa phản hồi, đã quá hạn |
| `isWalkInBooking` | bool | Đơn đặt sân vãng lai trả tại quầy |

**FE chủ sân:**
- Danh sách + chi tiết: đồng hồ đếm ngược *"Còn X giờ để phản hồi, quá hạn cơ sở sẽ bị tạm ngưng"*; quá hạn (`isOwnerResponseOverdue`) hiện nhãn đỏ.
- `isWalkInBooking = true`: **ẩn nút "Đồng ý hoàn tiền"**, ghi chú *"Đơn trả tại quầy, vui lòng hoàn trực tiếp cho khách"*. Gọi vẫn bị 400:
  *"Đơn đặt sân vãng lai trả tiền tại quầy, không hoàn tiền qua ví được..."*

**FE Admin:** với `isWalkInBooking = true`, ẩn lựa chọn `REFUND` (BE trả 400 cùng message).

**Hạn khiếu nại đơn đã hủy (khách):** trước đây đơn hủy khiếu nại được mãi. Nay hạn 24 giờ tính từ **lúc hủy hoặc giờ kết thúc ca, lấy mốc muộn hơn**. Quá hạn → 400 *"Đã quá hạn khiếu nại đơn đặt sân đã hủy (24 giờ sau khi hủy / hết giờ chơi)."* FE ẩn nút "Khiếu nại" ở đơn hủy đã quá hạn.

### 3.2 Chủ sân báo cáo đánh giá (`FACILITY_REVIEW`)

`POST /api/v1/reports`:

```json
{
  "targetType": "FACILITY_REVIEW",
  "targetObjectId": "<id đánh giá>",
  "reason": "FAKE_OR_ABUSIVE_REVIEW",
  "description": "Khách chưa từng đến sân",
  "evidenceImageUrls": []
}
```

- `GET /api/v1/reports/reasons?targetType=FACILITY_REVIEW` trả lý do mẫu `FAKE_OR_ABUSIVE_REVIEW`.
- Chỉ chủ của cơ sở được báo cáo. Lỗi: 400 thiếu `targetObjectId` / đánh giá đã bị ẩn / đã có báo cáo đang chờ; 403 không phải chủ cơ sở; 404 không thấy đánh giá.
- Báo cáo nằm trong "Báo cáo của tôi" của chủ sân (`GET /reports/my-reports`) và cả `GET /reports/owner`. Chủ sân **không gửi giải trình** cho báo cáo của chính mình (`respond` trả 400).
- Admin `resolve` với `decision = RESOLVE_NO_REFUND` → đánh giá tự bị ẩn, người viết nhận thông báo "Đánh giá của bạn đã bị ẩn". `REJECT` → giữ nguyên. `data.communityPostDeleted = true` khi đã ẩn.

**FE:**
- Màn quản lý đánh giá của chủ sân: nút **"Báo cáo"** trên mỗi đánh giá → form lý do + mô tả + ảnh.
- Màn Admin khiếu nại: thêm loại `FACILITY_REVIEW` vào bộ lọc, nhãn *"Báo cáo đánh giá"*, link sang đánh giá (`targetObjectId`).

**Đánh giá, thay đổi khác:**
- Chủ sân phản hồi / sửa phản hồi → người viết nhận thông báo *"Chủ sân đã phản hồi đánh giá của bạn"* / *"...đã sửa phản hồi..."* (type `REVIEW`, referenceType `FACILITY_REVIEW`, referenceId = id đánh giá). FE: bấm thông báo mở chi tiết đánh giá.
- Khách sửa đánh giá đã có phản hồi → chủ sân nhận *"Khách đã sửa đánh giá bạn đã phản hồi"*.
- Đã xóa đánh giá 1 cơ sở **2 lần** thì không đánh giá lại được: `POST /facility-reviews` trả 400, `GET eligibility/{facilityId}` trả `canReview = false` với lý do *"Bạn đã xóa đánh giá sân này 2 lần nên không thể đánh giá lại."* FE hiện `reason` như các lý do khác.

### 3.3 Dashboard chủ sân `GET /api/v1/owner/dashboard`

**Đổi cách tính `bookingRevenue`** (và `totalRevenue`, `onlineRevenue`, `revenueByDay/Court/Facility` dựa trên nó): giá trị đơn đã chơi = tiền khách trả **+ tiền hệ thống bù voucher − tiền đã hoàn do khiếu nại**. Trước đây không cộng voucher và không trừ hoàn tiền. Vẫn là số **gộp, chưa trừ phí nền tảng**.

Trường mới:

| Trường | Ý nghĩa |
|---|---|
| `ownerEarning` | Tiền đặt sân **đã thực về ví** (đã trừ phí) của các đơn trong kỳ, không gồm đơn vãng lai |
| `platformFee` | Phí nền tảng đã trừ của các đơn trong kỳ |
| `pendingSettlement` | Giá trị đơn online đã thanh toán nhưng **chưa quyết toán** (chưa chơi / đang trong 24h khiếu nại) |
| `tournamentRentRevenue` | Tiền thuê sân giải đã về ví (đã trừ phí), theo ngày của ca |
| `walletRevenue` | `ownerEarning + tournamentRentRevenue` |
| `shopRevenue`, `shopOrders` | Doanh thu và số đơn Shop tại sân `PICKED_UP` trong kỳ (tiền mặt tại quầy, không qua ví) |

**FE:**
- Đổi tên thẻ hiện `totalRevenue` thành **"Giá trị đơn (gộp)"**, tooltip *"Chưa trừ phí nền tảng, gồm cả đơn trả tại quầy"*.
- Thêm thẻ **"Thực nhận về ví"** = `walletRevenue`, dòng phụ *"Chờ quyết toán: `pendingSettlement`"* và *"Phí nền tảng: `platformFee`"*.
- Thêm thẻ **"Thuê sân giải"** = `tournamentRentRevenue` (ẩn khi 0) và **"Shop tại quầy"** = `shopRevenue` (`shopOrders` đơn).

### 3.4 Thống kê doanh thu `GET /api/v1/owner/dashboard/revenue-stats`

- `revenueBySource` có thêm nguồn **`TOURNAMENT_RENT`** (nhãn "Thuê sân giải"): tiền thuê ca sân giải người ngoài tổ chức, ghi nhận lúc chốt. Trước đây thiếu nên tổng thấp hơn tiền thực trong ví.
- Trường mới (chỉ phạm vi chủ sân):

```json
"expenses": { "promotion": 70000, "ownerCancelPenalty": 10000, "total": 80000 },
"netProfit": 1120000
```

`expenses.promotion` = mua gói đẩy tin trừ phần được hoàn; `ownerCancelPenalty` = phạt chủ sân hủy đơn; `netProfit = totalRevenue − expenses.total`.

**FE:** biểu đồ theo nguồn thêm màu / nhãn cho `TOURNAMENT_RENT` (nếu FE đang render theo danh sách BE trả thì chỉ cần thêm màu). Thêm thẻ **"Chi phí"** và **"Lợi nhuận ròng"**.

**Admin** (`/api/v1/admin/dashboard/revenue-stats`): nguồn `TOURNAMENT_RENT` = hoa hồng nền tảng trên tiền thuê sân giải; nguồn `PROMOTION` đã trừ tiền hoàn gói đẩy tin (có thể âm trong kỳ chỉ có hoàn).

### 3.5 Gói đẩy tin

**Kết thúc sớm + hoàn tiền:** khi **giải bị hủy / bị xóa / Admin chốt hoàn lệ phí**, hoặc **cơ sở bị Admin khóa / chủ sân đóng cơ sở**, các lượt đẩy tin còn hạn của mục tiêu đó kết thúc ngay và hoàn **phần thời gian chưa dùng** về ví chủ sân (giao dịch `REFUND` / `PROMOTION_REFUND`). Lượt chưa tới lượt (`SCHEDULED`) hoàn 100%.

`GET /api/v1/promotions/mine` và `GET /api/v1/admin/promotions` thêm:

| Trường | Ý nghĩa |
|---|---|
| `status` | Thêm giá trị **`CANCELLED`** (kết thúc sớm, đã hoàn) |
| `refundedAmount` | Số tiền đã hoàn |
| `targetStatus` | Cơ sở: `ACTIVE` / `LOCKED` / `DELETED`. Giải: `ACTIVE` / `LOCKED` / `CANCELLED` / `FINISHED` |

Response hủy giải (`PATCH /tournaments/{id}/cancel-tournament`, `PATCH /admin/tournaments/{id}/cancel`) có thêm `data.promotionRefunded`. Response khóa cơ sở của Admin có thêm `data.promotionRefunded`.

**Mua gói (`POST /api/v1/promotions`) chặn thêm:**
- Gói TOURNAMENT: giải **chưa được Admin duyệt hoặc đang bị khóa** → 400 *"Giải đấu chưa được Quản trị viên duyệt hoặc đang bị khóa, không thể đẩy tin"*; cơ sở của giải bị khóa / tạm ngưng → 400.
- Gói FACILITY: cơ sở **đang tạm ngưng** (khiếu nại quá 48h) → 400.
- `GET /admin/promotions?targetType=abc` → 400 (trước trả rỗng).

**FE:**
- "Lượt đẩy tin của tôi": nhãn `CANCELLED` + *"Đã hoàn X Điểm"*; hiện cảnh báo theo `targetStatus` (vd *"Cơ sở đang bị khóa"*).
- Ẩn nút "Đẩy tin" với giải chưa duyệt (`approvalStatus != APPROVED`) hoặc bị khóa.

### 3.6 Admin hủy giải: `PATCH /api/v1/admin/tournaments/{id}/cancel`

Body thêm `rentRefundPercent` (0–100, tùy chọn):

```json
{ "reason": "Cơ sở vi phạm, không tổ chức được", "rentRefundPercent": 100 }
```

- Bỏ trống = **100%**: tiền thuê các ca chưa đá hoàn đủ cho Ban tổ chức (trước đây hoàn theo mốc hủy đặt sân). Ca đã qua giờ vẫn về chủ sân.
- Ngoài 0–100 → 400 *"Phần trăm hoàn tiền thuê sân phải từ 0 đến 100."*
- Ban tổ chức tự hủy (`/tournaments/{id}/cancel-tournament`): **không đổi**, vẫn theo mốc hủy đặt sân.
- Hủy do thiếu người (BTC chọn `CANCEL` hoặc hệ thống tự hủy): theo mốc hủy đặt sân nhưng tối thiểu 50% (cập nhật 01/12/2026).

**FE Admin:** hộp xác nhận hủy giải thêm ô *"% hoàn tiền thuê sân cho Ban tổ chức"* (mặc định 100), chỉ hiện khi giải do người ngoài tổ chức.

### 3.7 Giải tại cơ sở của tôi: `GET /api/v1/tournaments/my-tournaments?scope=facility`

Mỗi giải thêm:

| Trường | Ý nghĩa |
|---|---|
| `courtRentHeld` | Tiền thuê sân Ban tổ chức đang bị tạm giữ cho các ca chưa chốt |
| `courtRentEarned` | Tiền thuê bạn đã nhận từ giải này (đã trừ phí) |

Cả hai = 0 khi chính chủ sân tổ chức. **FE:** cột / dòng "Tiền thuê sân: đã nhận X, đang giữ Y".

### 3.8 Rút tiền

**API mới `GET /api/v1/wallet/withdrawals/config`** (Owner, Player):

```json
{
  "minAmount": 50000, "fee": 0, "balance": 120000,
  "canWithdraw": false,
  "blockedCode": "PENDING_REQUEST",
  "blockedReason": "Bạn đang có 1 yêu cầu rút tiền chờ xử lý"
}
```

`blockedCode`: `KYC_REQUIRED` | `NO_BANK_ACCOUNT` | `FACILITY_SUSPENDED` | `PENDING_REQUEST` | `NEGATIVE_BALANCE` | `INSUFFICIENT_BALANCE` | `null` (rút được).

**FE:** màn rút tiền gọi API này khi mở; bỏ số tối thiểu / phí đang hard-code; `canWithdraw = false` thì disable nút và hiện `blockedReason` (`NO_BANK_ACCOUNT` → dẫn tới form ngân hàng, `FACILITY_SUSPENDED` → dẫn tới danh sách khiếu nại). Vẫn xử lý 400 khi gửi như cũ. Khóa nút "Rút tiền" trong lúc gửi.

**Tài khoản ngân hàng** (`GET` / `PUT /api/v1/wallet/bank-account`) thêm `holderMatchesKyc` (bool?, null = chưa eKYC). `PUT` vẫn lưu khi tên khác, message thêm cảnh báo *"Lưu ý: tên chủ tài khoản khác tên đã xác minh danh tính, Quản trị viên có thể từ chối chuyển tiền"*. Đổi số tài khoản / ngân hàng → chủ tài khoản nhận thông báo bảo mật *"Tài khoản ngân hàng nhận tiền đã thay đổi"*.

**FE:** `holderMatchesKyc = false` → cảnh báo vàng dưới ô "Chủ tài khoản". **FE Admin** (danh sách rút tiền) có thể hiện cảnh báo tương tự nếu cần (chưa có trường ở response Admin).

### 3.9 Nhãn lịch sử ví mới

| type | status | Nhãn |
|---|---|---|
| REFUND | `PROMOTION_REFUND` | Hoàn tiền gói đẩy tin (phần ngày chưa dùng) |
| FREEZE | `TOURNAMENT_RENT` | Tạm giữ tiền thuê sân giải đấu |
| RELEASE | `TOURNAMENT_RENT` | Tiền thuê sân giải đã chuyển cho chủ sân |
| REFUND | `TOURNAMENT_RENT_REFUND` | Hoàn tiền thuê sân giải đấu |
| DEPOSIT | `TOURNAMENT_RENT_EARNING` | Nhận tiền thuê sân giải đấu |

Nếu FE dùng `description` BE trả trong lịch sử ví thì không cần sửa.

---

## 4. BE tự xử lý (FE không cần sửa code)

| Mã | Thay đổi |
|---|---|
| T1 | Cơ sở bị Admin khóa: ca thuê giải qua giờ trong lúc khóa **hoàn 100% cho Ban tổ chức** (không chuyển cho chủ sân); Ban tổ chức nhận thông báo "Hoàn tiền thuê sân do cơ sở bị khóa" |
| T4 | Admin duyệt / từ chối giải khóa dòng giải. Duyệt trùng lúc Ban tổ chức rút form / quá hạn → **409** *"Trạng thái giải vừa thay đổi..."* (FE Admin: tải lại danh sách khi gặp 409) |
| T5 | Message thiếu hợp đồng thuê sân ghi rõ: tiền thuê chỉ thanh toán trong ứng dụng |
| T6 | Không tạo giải được ở cơ sở đang tạm ngưng (400) |
| T8 | Giải kết thúc sớm (nhập chung kết), cập nhật 10/12/2026: BTC không phải chủ sân **không được trả** ca thuê chưa đá - ca vẫn giữ cho giải, không hoàn tiền thuê, tiền về chủ sân khi ca qua giờ. Giải chủ sân tự tổ chức: ca chưa đá mở lại cho khách đặt |
| W1 | Rút tiền: kiểm tra "đang có yêu cầu chờ" sau khi khóa ví, 2 request cùng lúc không tạo được 2 yêu cầu |
| K1 | Khóa dòng khiếu nại + đơn: không hoàn tiền 2 lần |

---

## 5. Checklist FE

**Chủ sân (web / mobile):**
- [ ] Khiếu nại: xử lý 409 + tải lại; đếm ngược 48h; ẩn "Đồng ý hoàn tiền" khi `isWalkInBooking`.
- [ ] Đánh giá: nút "Báo cáo" (`FACILITY_REVIEW`); mở đánh giá từ thông báo.
- [ ] Lịch sân giải: chặn / cảnh báo "Trả ca" với ca đã cho thuê.
- [ ] Dashboard: thẻ "Giá trị đơn (gộp)", "Thực nhận về ví", "Thuê sân giải", "Shop tại quầy".
- [ ] Thống kê: nguồn `TOURNAMENT_RENT`, thẻ "Chi phí", "Lợi nhuận ròng".
- [ ] Gói đẩy tin: trạng thái `CANCELLED`, `refundedAmount`, `targetStatus`; ẩn "Đẩy tin" với giải chưa duyệt.
- [ ] Giải tại cơ sở: `courtRentHeld`, `courtRentEarned`.
- [ ] Rút tiền: dùng `withdrawals/config`; cảnh báo `holderMatchesKyc = false`.

**Người chơi / Ban tổ chức:**
- [ ] Chi tiết đơn: "Đã hoàn X Điểm do khiếu nại" khi đơn chưa hủy mà có `refundedAmount`.
- [ ] Ẩn "Khiếu nại" với đơn hủy quá hạn.
- [ ] Thông báo "Ca sân của giải đã bị trả" mở lịch sân giải.
- [ ] Đánh giá: hiện `reason` khi `canReview = false`.

**Admin:**
- [ ] Khiếu nại: xử lý 409; bộ lọc + nhãn `FACILITY_REVIEW`; ẩn `REFUND` khi `isWalkInBooking`; không gọi `/reports/owner/*` nữa.
- [ ] Hủy giải: ô `rentRefundPercent`.
- [ ] Duyệt giải: xử lý 409.
- [ ] Gói đẩy tin đã bán: trạng thái `CANCELLED`, `refundedAmount`.
