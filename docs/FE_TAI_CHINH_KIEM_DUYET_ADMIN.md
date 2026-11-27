# Hướng dẫn FE: Thay đổi luồng Tài chính & Kiểm duyệt của Admin

> BE cập nhật ngày 27/11/2026, nhánh `feature/SCRUM-40-Fix-LFG-Cancel-Booking`. **Có migration mới** `20261127040917_AdminFinanceModeration` (4 cột, chỉ thêm, không đổi cột cũ). **Không đổi URL API cũ, không xóa trường cũ.**
> Phạm vi: 4 menu **Quản lý thanh toán**, **Gói quảng bá**, **Mã giảm giá**, **Đánh giá & Báo cáo** (`src/Admin/Payments`, `Promotions`, `Vouchers`, `Reviews`, `src/api/admin/*`). Một ít thay đổi cho app chủ sân và app người chơi (thông báo mới).
> Phân tích đầy đủ (HappyCase / UnHappyCase, mã TT-x, PR-x, VC-x, RP-x, RV-x): `docs/TAI_CHINH_KIEM_DUYET_ADMIN.md`.
> FE đối chiếu theo `origin/main` của repo FE.

## 1. Tóm tắt

**A. Lỗi FE hiện tại, sửa được ngay (không phụ thuộc BE):** mục 2.

1. Duyệt rút tiền: mã giao dịch ngân hàng **bắt buộc**; hiện **phí / thực nhận**.
2. Gói quảng bá: nhãn `CANCELLED`, số tiền đã hoàn, kiểm tra form khớp BE.
3. Mã giảm giá: phân trang, bỏ lựa chọn "Đã dùng", ẩn Sửa / Xóa với mã đang gắn đơn.
4. Báo cáo: thêm quyết định `FORCE_MAJEURE`, loại `FACILITY_REVIEW`, ẩn lựa chọn không hợp lệ theo loại báo cáo.

**B. BE đổi số liệu / thêm chặn (bắt buộc rà soát):** mục 3.

5. Ví Nền Tảng không còn bị tính là "ví âm"; có cờ `isSystem`.
6. "Hoàn tiền" trong thống kê chỉ còn hoàn tiền **đặt sân**; tách thêm 3 trường.
7. Xác nhận rút tiền có thể bị 400 (tài khoản khóa / cơ sở tạm ngưng / mã CK trùng).
8. Phân xử báo cáo có thể bị 400 (khiếu nại trận chưa tới lượt Admin / khóa ca khi đơn còn hiệu lực / không còn gì để hoàn).
9. Danh sách báo cáo nay **có trả `pendingFairPlayDelta`** (trước đây BE không trả, khối "Cảnh báo Fair Play" luôn rỗng).

**C. API / trường mới (nên làm):** mục 4.

10. Gỡ 1 lượt đẩy tin: `PATCH /admin/promotions/{id}/end`.
11. `summary` cho danh sách lượt đẩy tin và voucher (KPI không còn phụ thuộc trang).
12. Bộ lọc mới: rút tiền theo ngày, lượt đẩy tin theo trạng thái / từ khóa, voucher theo từ khóa / người nhận / nguồn, báo cáo theo ticket Fair Play.
13. `openCount` / `openReports` khớp badge menu.
14. Thông báo mới cho app người chơi (voucher được tặng, đánh giá Fair Play bị ẩn) và app chủ sân (lượt đẩy tin bị gỡ).

---

## 2. Lỗi FE hiện tại (sửa ngay)

### 2.1 Quản lý thanh toán → tab Yêu cầu rút tiền

File: `src/Admin/Payments/WithdrawalsTab.jsx`, `src/api/admin/walletApi.js`.

| Hiện tại | Sửa |
|---|---|
| Ô mã giao dịch ghi "(không bắt buộc)"; bỏ trống → BE luôn trả 400 | Bắt buộc nhập, tối đa 100 ký tự; chặn nút "Xác nhận" khi trống |
| Chỉ hiện `amount`; hộp xác nhận ghi "chuyển {amount}" | Người chơi rút có phí 5.000. Admin phải chuyển **`netAmount`**. Thêm cột "Phí / Thực nhận"; hộp xác nhận: "Chuyển khoản **{netAmount}** (đã trừ phí {fee})" |
| `toWithdrawal` không đọc `fee`, `netAmount`, `phone` | Đọc thêm (BE đã trả từ trước) |

```js
// walletApi.js – toWithdrawal: thêm
fee: toNumber(raw?.fee) ?? 0,
netAmount: toNumber(raw?.netAmount) ?? toNumber(raw?.amount) ?? 0,
phone: raw?.phone || '',
```

### 2.2 Gói quảng bá

File: `src/Admin/Promotions/PromotionManagement.jsx`.

| Hiện tại | Sửa |
|---|---|
| `PROMOTION_STATUS` thiếu `CANCELLED` → hiện chữ thô | Thêm `CANCELLED: ['Cancelled', 'Đã gỡ / hoàn tiền']` |
| Không hiện `refundedAmount`, `targetStatus` | Cột Trạng thái: thêm "Đã hoàn {refundedAmount}" khi > 0; nhãn mục: `LOCKED` "Cơ sở bị khóa", `DELETED` "Đã xóa", `CANCELLED` "Giải đã hủy", `FINISHED` "Giải đã kết thúc" |
| Form: giá ≥ 0, tên 200, mô tả 1000, không giới hạn ngày | Khớp BE: giá **> 0** và ≤ 100.000.000; tên ≤ **100**; mô tả ≤ **500**; thời hạn **1–365** ngày |

### 2.3 Mã giảm giá

File: `src/Admin/Vouchers/VoucherManagement.jsx`, `src/api/admin/voucherApi.js`.

| Hiện tại | Sửa |
|---|---|
| Không truyền `page / pageSize` → chỉ thấy 20 mã mới nhất, KPI đếm trên 20 dòng | Truyền `page`, `pageSize`; đọc `totalItems`; thêm thanh phân trang. KPI dùng `data.summary` (mục 4.3) |
| Lựa chọn trạng thái "Đã dùng" (USED) khi tạo / sửa → BE 400 | Chỉ cho chọn `ACTIVE` / `EXPIRED` |
| Hiện nút Sửa / Xóa cho mã đang gắn đơn → BE 400 | Ẩn Sửa / Xóa khi `usedBookingId` có giá trị (tooltip "Mã đang gắn đơn đặt sân") |
| `toAdminVoucher` không đọc `usedBookingId`, `source`, `userEmail` | Đọc thêm; thêm cột **Nguồn**: `OWNER_CANCEL` "Chủ sân hủy đơn", `FORCE_MAJEURE` "Bất khả kháng", `ADMIN` "Admin tặng"; thêm `createdByName` (mục 4.3) |

### 2.4 Đánh giá & Báo cáo

File: `src/Admin/Reviews/reviewsData.js`, `ReviewsReportsPage.jsx`.

| Hiện tại | Sửa |
|---|---|
| `decisionOptions` thiếu `FORCE_MAJEURE` | Thêm `{ value: 'FORCE_MAJEURE', label: 'Bất khả kháng do thời tiết: không hoàn, tặng mã 5%' }`, **chỉ hiện khi `targetType = BOOKING`**; khi chọn thì ẩn ô % hoàn, ô trừ Fair Play, ô khóa ca |
| `targetTypeLabels` thiếu `FACILITY_REVIEW` | Thêm `FACILITY_REVIEW: 'Đánh giá cơ sở'` vào nhãn và bộ lọc loại |
| Hộp phân xử chung cho mọi loại | "Hoàn tiền" (`REFUND`) và "Bất khả kháng" chỉ khi `BOOKING`; "Ẩn bài / bình luận" (`deleteCommunityPost`) chỉ khi `COMMUNITY_POST` / `POST_COMMENT`; "Khóa ca bảo trì" chỉ khi `BOOKING` |
| Ô "X chờ xử lý" dùng `pendingReports` (chỉ `PENDING`) → khác badge menu | Dùng `openReports` (mục 4.5) |

---

## 3. Thay đổi BE cần rà soát

### 3.1 Ví Nền Tảng (TT-2)

Ví "Hệ thống SportNexus" trả tiền bù voucher cho chủ sân nên **âm là đúng thiết kế**. Trước đây ví này làm hiện banner "X ví đang âm" và đối soát báo lỗi.

| API | Thay đổi |
|---|---|
| `GET /admin/wallets` | Mỗi dòng thêm `isSystem` (bool). Lọc `negative=true` **không còn** trả ví hệ thống |
| `GET /admin/wallets/{userId}` | Thêm `isSystem` |
| `GET /admin/wallets/statistics` | `walletCount`, `totalBalance`, `negativeWallets`, `negativeAmount` **không tính** ví hệ thống |
| `GET /admin/wallets/reconciliation` | `wallets[].isSystem`; ví hệ thống âm chỉ có cảnh báo `SYSTEM_WALLET_SUBSIDY` (`WARNING`), không còn `NEGATIVE_BALANCE` (`ERROR`) |

FE: ở tab Ví và tab Đối soát, dòng `isSystem = true` gắn nhãn "Ví hệ thống", **ẩn nút Điều chỉnh số dư**. Thêm nhãn cho mã cảnh báo `SYSTEM_WALLET_SUBSIDY`: "Ví hệ thống âm do bù voucher (bình thường)".

### 3.2 Thống kê "Hoàn tiền" (TT-3)

`GET /admin/wallets/statistics`:

| Trường | Ý nghĩa |
|---|---|
| `bookingRefunds` | **Đổi**: chỉ hoàn tiền đơn đặt sân (hủy đơn, khiếu nại). Trước đây cộng nhầm cả các khoản dưới |
| `byDay[].refunds` | **Đổi**: cùng định nghĩa `bookingRefunds` |
| `withdrawalReturns` | **Mới**: tiền trả lại ví khi rút tiền bị từ chối / người rút tự hủy |
| `promotionRefunds` | **Mới**: hoàn phần ngày chưa dùng của gói đẩy tin |
| `tournamentRentalRefunds` | **Mới**: hoàn tiền thuê sân cho giải |
| `allowAdminCredit` | **Mới**: Admin có được **cộng** tiền tay vào ví không |

FE:
- KPI "Doanh thu nền tảng … hoàn tiền X" và đường "Hoàn tiền" của biểu đồ sẽ **giảm**. Đổi nhãn thành "Hoàn tiền đặt sân".
- Thêm `withdrawalReturns`, `promotionRefunds`, `tournamentRentalRefunds` vào khối phân bổ (`TransactionBreakdown`) và vào `STAT_KEYS` trong `walletApi.js`.
- Hộp "Điều chỉnh số dư": khi `allowAdminCredit = false` thì chỉ cho **trừ tiền** (ẩn lựa chọn cộng). Vẫn xử lý 403 nếu gửi số dương.

### 3.3 Xác nhận rút tiền (TT-5, TT-7)

`PATCH /admin/withdrawals/{id}/complete` trả **400** mới trong 3 trường hợp. Tiền vẫn bị giữ, yêu cầu vẫn `PENDING`:

| Trường hợp | `message` |
|---|---|
| Tài khoản người rút bị khóa | "Tài khoản người rút đang bị khóa, không thể xác nhận chuyển tiền. Vui lòng từ chối yêu cầu" |
| Người rút có cơ sở đang tạm ngưng (khiếu nại quá hạn) | "Người rút có cơ sở đang tạm ngưng do khiếu nại chưa xử lý, không thể xác nhận chuyển tiền. …" |
| Mã giao dịch ngân hàng đã dùng cho yêu cầu đã chuyển khác | "Mã giao dịch ngân hàng {mã} đã được dùng cho một yêu cầu rút tiền khác" |

`GET /admin/withdrawals` mỗi dòng thêm:

| Trường | Ý nghĩa | FE hiển thị |
|---|---|---|
| `roleName` | `Player` / `Owner` | Nhãn vai trò |
| `userIsActive` | `false` = tài khoản bị khóa | Nhãn đỏ "Tài khoản bị khóa"; **ẩn nút "Đã chuyển"**, chỉ để "Từ chối" |
| `facilitySuspended` | `true` = có cơ sở tạm ngưng | Nhãn cam "Cơ sở tạm ngưng"; ẩn nút "Đã chuyển" |
| `holderMatchesKyc` | `false` = tên chủ TK khác tên eKYC; `null` = chưa có eKYC | Nhãn vàng "Tên chủ TK khác eKYC" (vẫn cho chuyển, Admin tự quyết) |
| `processedByName` | Admin đã xử lý | Cột "Người xử lý" cho yêu cầu đã xử lý |

Luôn hiện `message` khi nhận 400.

### 3.4 Phân xử báo cáo (RP-2, RP-3, RP-5)

`POST /reports/admin/{id}/resolve` trả **400** mới:

| Trường hợp | `message` | FE nên làm |
|---|---|---|
| Khiếu nại trận (`MATCH`) chưa được chuyển Admin và Ban tổ chức còn hạn xử lý (24 giờ từ lúc tạo) | "Khiếu nại trận đang chờ Ban tổ chức xử lý (hạn tới …) và chưa được chuyển Admin." | FE đã chặn bằng `awaitingAdmin`. Giữ nguyên; nếu quá 24 giờ mà Ban tổ chức chưa xử lý thì Admin được phân xử (BE cho phép) |
| `lockSlotForMaintenance = true` với quyết định khác `REFUND`, đơn chưa hủy và chưa tới giờ chơi | "Đơn đặt sân vẫn còn hiệu lực, không thể khóa ca bảo trì. Hãy chọn hoàn tiền (REFUND) để hủy đơn trước khi khóa ca." | Ẩn / làm mờ ô "Khóa ca bảo trì" khi quyết định không phải "Hoàn tiền" |
| `REFUND` mà mức % không hoàn thêm được (đơn đã được hoàn bằng hoặc hơn) | "Đơn đã được hoàn X Điểm, mức Y% không hoàn thêm được. …" | Hiện `message`; nếu chi tiết đơn có `refundedAmount` thì gợi ý mức tối thiểu |

Thông báo gửi chủ sân sau phân xử nay dùng tiếng Việt ("Chấp thuận, hoàn tiền cho khách"…) thay cho `RESOLVED_REFUNDED`. FE không cần làm gì.

### 3.5 `pendingFairPlayDelta` trong báo cáo (lỗi BE đã sửa)

Trước đây `GET /reports/admin` và `GET /reports/admin/{id}` **không trả** `pendingFairPlayDelta`. Vì vậy `listFairPlayAlertReports` luôn lọc ra danh sách rỗng và khối "Cảnh báo Fair Play" không bao giờ hiện. Nay BE trả trường này (số âm, vd `-5`, hoặc `null`).

FE: không cần sửa `toReport` (đã đọc `pendingFairPlayDelta`). Kiểm tra lại khối cảnh báo hiện đúng. Nên đổi sang bộ lọc mới `FairPlayHold=true` (mục 4.5).

### 3.6 Ẩn đánh giá cơ sở tự đóng báo cáo (RV-1)

`PATCH /admin/facility-reviews/{id}/hide`: nếu chủ sân đang có báo cáo `FACILITY_REVIEW` (`PENDING` / `OWNER_RESPONDED`) về đánh giá đó, BE tự chuyển báo cáo sang `RESOLVED_NO_REFUND` và báo chủ sân.

FE: sau khi ẩn đánh giá ở tab "Đánh giá & Phản hồi", **tải lại số đếm báo cáo** (ô "chờ xử lý" và badge menu sẽ giảm).

### 3.7 Gói quảng bá: thay đổi hành vi

| Thay đổi | Ảnh hưởng FE |
|---|---|
| Cơ sở đang **tạm ngưng** không còn được đẩy lên đầu danh sách (thời gian tạm ngưng vẫn tính vào hạn gói) | App người chơi: không đổi code. Admin: không đổi |
| Sửa gói đã có lượt bán / đã gợi ý mà **đổi loại áp dụng** → 400 "Gói đã có lượt bán hoặc đã được gợi ý cho chủ sân, không thể đổi loại áp dụng. Hãy tạo gói mới" | Hộp sửa gói: khóa ô "Áp dụng cho" khi sửa (hoặc hiện `message`) |
| App chủ sân: mua gói **giải đấu** mà gói kéo dài quá ngày kết thúc giải hơn 1 ngày → 400 "Gói N ngày kéo dài quá ngày kết thúc giải (…). Vui lòng chọn gói ngắn hơn" | App chủ sân: hiện `message`; nên ẩn / làm mờ gói dài hơn số ngày còn lại của giải |

---

## 4. API / trường mới (nên làm)

### 4.1 Gỡ 1 lượt đẩy tin (PR-1)

```http
PATCH /api/v1/admin/promotions/{id}/end
Content-Type: application/json

{ "reason": "Ảnh quảng cáo sai sự thật" }
```

- Kết thúc ngay, **hoàn phần ngày chưa dùng** về ví chủ sân, ghi AuditLog, báo chủ sân (thông báo `referenceType = "PROMOTION"`, `referenceId` = id lượt).
- 400: thiếu lý do / > 500 ký tự; lượt đã hết hạn hoặc đã gỡ. 404: không tìm thấy.
- Response 200: `data` là 1 dòng lượt đẩy tin (`status = "CANCELLED"`, `refundedAmount`).

```json
{ "statusCode": 200, "message": "Đã gỡ lượt đẩy tin, hoàn 69,500 Điểm cho chủ sân",
  "data": { "id": "…", "packageName": "Nổi bật 7 ngày", "targetName": "Sân ABC", "price": 70000,
            "status": "CANCELLED", "refundedAmount": 69500, "startAt": "…", "endAt": "…" } }
```

FE: bảng "Lượt đã bán", dòng `ACTIVE` / `SCHEDULED` có nút **"Gỡ đẩy tin"** → hộp nhập lý do → gọi API → tải lại.

### 4.2 Danh sách lượt đẩy tin: lọc + summary (PR-6)

`GET /api/v1/admin/promotions?targetType&activeOnly&status&keyword&page&pageSize`

- `status`: `ACTIVE` | `SCHEDULED` | `EXPIRED` | `CANCELLED` (sai → 400).
- `keyword`: tên chủ sân, tên gói, tên cơ sở / giải.
- `data.summary` (theo `targetType` + `keyword`, **không** theo `status` / `activeOnly` / trang):

```json
"summary": { "active": 3, "scheduled": 1, "expired": 12, "cancelled": 2, "netRevenue": 1250000, "refundedAmount": 90000 }
```

FE: KPI "Lượt đang chạy" dùng `summary.active` (bỏ chữ "(trang này)"); thêm KPI "Doanh thu gói (ròng)" = `netRevenue`; thêm select trạng thái và ô tìm kiếm. App chủ sân (`GET /promotions/mine`) cũng có `summary` (theo chủ sân đó).

### 4.3 Voucher: lọc + summary + người tạo (VC-1, VC-2, VC-4)

`GET /api/v1/admin/vouchers?status&keyword&userId&source&page&pageSize`

- `keyword`: tên / email / SĐT người nhận. `source`: `OWNER_CANCEL` | `FORCE_MAJEURE` | `ADMIN` (sai → 400).
- `data.summary` (theo `keyword` / `userId` / `source`, không theo `status` / trang): `{ "active": 10, "used": 4, "expired": 7 }`.
- Mỗi dòng thêm `createdById`, `createdByName` (Admin tạo mã; mã tạo trước đợt này là `null`).

`POST /api/v1/admin/vouchers`:

- 400 mới: "Chỉ tặng voucher cho tài khoản người chơi"; "Tài khoản người nhận đang bị khóa, không thể tặng voucher". FE: khi tìm người nhận theo SĐT, chỉ cho chọn tài khoản người chơi đang hoạt động (nếu `findAccountsByPhone` trả vai trò / trạng thái).
- Người nhận được **thông báo** (`type = "WALLET"`, `referenceType = "VOUCHER"`, `referenceId` = id voucher). Mã tạo với trạng thái `EXPIRED` thì không báo.

### 4.4 Rút tiền: lọc theo ngày (TT-8)

`GET /api/v1/admin/withdrawals?...&fromDate=2026-11-01&toDate=2026-11-27` (ngày gửi yêu cầu, giờ Việt Nam, gồm cả ngày cuối). `fromDate > toDate` → 400. FE: thêm 2 ô ngày ở tab Yêu cầu rút tiền.

### 4.5 Báo cáo: `openCount`, `openReports`, lọc ticket Fair Play (RP-7, RP-8)

| API | Trường / tham số mới |
|---|---|
| `GET /reports/admin` | Tham số `FairPlayHold` (`true` = chỉ ticket Fair Play đang treo điểm, `false` = loại chúng ra). `data.openCount` = `PENDING + OWNER_RESPONDED`. Mỗi dòng có `pendingFairPlayDelta` |
| `GET /reports/admin/statistics` | `openReports` = `PENDING + OWNER_RESPONDED` (cùng số với badge `pending.openReports`) |

FE:
- Ô "X chờ xử lý" và nút "Xử lý ngay" dùng `openReports`.
- `listFairPlayAlertReports` đổi thành 1 lệnh gọi `listAdminReports({ FairPlayHold: true, Status: 'PENDING', PageSize: 100 })`, bỏ vòng quét 5 trang.

### 4.6 Đánh giá Fair Play: người ẩn, trận đã chốt điểm (RV-2, RV-3)

| API | Thay đổi |
|---|---|
| `GET /admin/fair-play/ratings` | Mỗi dòng thêm `hiddenAt`, `hiddenByName` |
| `PATCH /admin/fair-play/ratings/{id}/hide` và `/unhide` | `data.contextSettled` (bool): `true` = trận đã chốt điểm Fair Play nên ẩn / hiện **không tự đổi điểm**. Người viết đánh giá nhận thông báo (`type = "REVIEW"`, không có `referenceId`) |

FE: khi `contextSettled = true`, sau khi ẩn tự mở hộp **"Điều chỉnh điểm Fair Play"** cho người bị đánh giá (`POST /admin/fair-play/users/{revieweeId}/adjust`, API đã có), điền sẵn lý do "Gỡ đánh giá ác ý: …". Cột "Đã ẩn bởi {hiddenByName} lúc {hiddenAt}".

### 4.7 Thông báo mới cho app người chơi / chủ sân

| App | `type` | `referenceType` | `referenceId` | Bấm vào mở |
|---|---|---|---|---|
| Người chơi | `WALLET` | `VOUCHER` | Id voucher | Ví voucher |
| Người chơi | `REVIEW` | (null) | (null) | Không điều hướng (chỉ đọc) |
| Chủ sân | `WALLET` | `PROMOTION` | Id lượt đẩy tin | Lịch sử gói đẩy tin |
| Chủ sân | `REPORT` | `REPORT` | Id báo cáo | Chi tiết báo cáo (khi Admin ẩn đánh giá chủ sân đã báo cáo) |

---

## 5. Checklist FE

**Sửa ngay (mục 2):**
- [ ] Rút tiền: mã CK bắt buộc; cột Phí / Thực nhận; hộp xác nhận dùng `netAmount`
- [ ] Gói quảng bá: nhãn `CANCELLED`, đã hoàn, trạng thái mục; form khớp giới hạn BE
- [ ] Voucher: phân trang; bỏ USED; ẩn Sửa / Xóa khi `usedBookingId`; cột Nguồn
- [ ] Báo cáo: `FORCE_MAJEURE`, `FACILITY_REVIEW`, ẩn lựa chọn theo loại báo cáo

**Bắt buộc rà soát (mục 3):**
- [ ] Ví hệ thống: nhãn, ẩn Điều chỉnh, nhãn cảnh báo `SYSTEM_WALLET_SUBSIDY`
- [ ] Thống kê: đổi nhãn "Hoàn tiền đặt sân", thêm 3 khoản mới, dùng `allowAdminCredit`
- [ ] Rút tiền: nhãn cảnh báo `userIsActive` / `facilitySuspended` / `holderMatchesKyc`, ẩn "Đã chuyển" khi bị chặn, hiện `message` 400
- [ ] Phân xử: ẩn "Khóa ca bảo trì" khi không hoàn tiền; hiện `message` 400
- [ ] Kiểm tra khối "Cảnh báo Fair Play" đã có dữ liệu
- [ ] Sau khi ẩn đánh giá cơ sở: tải lại số đếm báo cáo
- [ ] Sửa gói: khóa ô "Áp dụng cho"; app chủ sân: xử lý 400 mua gói giải quá dài

**Nên làm (mục 4):**
- [ ] Nút "Gỡ đẩy tin"
- [ ] KPI dùng `summary` (lượt đẩy tin, voucher); lọc trạng thái / từ khóa / nguồn
- [ ] Lọc ngày ở tab Yêu cầu rút tiền; cột "Người xử lý"
- [ ] Ô chờ xử lý dùng `openReports`; cảnh báo Fair Play dùng `FairPlayHold=true`
- [ ] Đánh giá Fair Play: cột người ẩn; mở hộp điều chỉnh điểm khi `contextSettled`
- [ ] App người chơi / chủ sân: xử lý 4 loại thông báo mới

## 6. Kiểm thử nhanh trên FE

1. Người chơi rút 200.000 → tab Yêu cầu rút hiện "Thực nhận 195.000"; bấm "Đã chuyển" không nhập mã → FE chặn; nhập mã → badge giảm.
2. Dùng lại đúng mã CK đó cho yêu cầu khác → hiện `message` "đã được dùng…".
3. Khóa tài khoản 1 chủ sân đang có yêu cầu rút → dòng có nhãn "Tài khoản bị khóa", không còn nút "Đã chuyển".
4. Đặt sân có voucher, chờ chuyển tiền → banner "ví đang âm" không xuất hiện vì ví hệ thống; tab Đối soát ví hệ thống chỉ có cảnh báo.
5. Từ chối 1 yêu cầu rút → "Hoàn tiền đặt sân" không tăng, "Trả lại rút tiền" tăng.
6. Gỡ 1 lượt đẩy tin đang chạy → dòng chuyển "Đã gỡ / hoàn tiền", chủ sân nhận thông báo, ví chủ sân tăng.
7. Có > 20 voucher → phân trang đủ; KPI khớp `summary`; voucher đang gắn đơn không có Sửa / Xóa.
8. Tặng voucher → người chơi nhận thông báo, bấm mở ví voucher.
9. Khiếu nại đơn do mưa → chọn "Bất khả kháng" → khách nhận mã 5%.
10. Khiếu nại đơn sắp diễn ra → chọn "Chấp nhận, không hoàn tiền" → không có ô "Khóa ca bảo trì".
11. Số "chờ xử lý" ở tab Báo cáo bằng số trên badge menu.
12. Ẩn đánh giá cơ sở mà chủ sân đã báo cáo → số báo cáo chờ giảm 1.
