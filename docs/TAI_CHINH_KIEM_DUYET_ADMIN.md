# Luồng Tài chính & Kiểm duyệt của Admin

> Rà soát code nhánh `feature/SCRUM-40-Fix-LFG-Cancel-Booking` ngày 27/11/2026. Các mục 2–5 mô tả hiện trạng **trước khi sửa**.
> **Trạng thái (27/11/2026): đã sửa BE** TT-1 → TT-3, TT-5, TT-7 → TT-9, PR-1 → PR-3, PR-5, PR-6, VC-1, VC-2, VC-4, RP-1 → RP-3, RP-5 → RP-8, RV-1 → RV-3, và thêm RP-9 (BE không trả `pendingFairPlayDelta`, phát hiện khi viết test). Không làm: TT-4 (cấu hình lúc lên hệ thống thật, BE chỉ trả cờ `allowAdminCredit`), VC-3 (đã chốt không làm), TT-6 + lỗi FE ở 7.3 (việc của FE). Quyết định đã chốt: mục 6.1.
> Migration `20261127040917_AdminFinanceModeration`. Test: `SEP490_SPORTNEXUS.Tests/AdminFinanceFixTests.cs` (22 test); toàn bộ 2362 test pass. **Bàn giao FE: `docs/FE_TAI_CHINH_KIEM_DUYET_ADMIN.md` / `.docx`.**
> Phạm vi: 4 mục trong nhóm **TÀI CHÍNH & KIỂM DUYỆT** của menu Admin: Quản lý thanh toán, Gói quảng bá, Mã giảm giá, Đánh giá & Báo cáo.
> FE đối chiếu: repo `SEP490_SPORTNEXUS_FE` nhánh `origin/main` (`src/Admin/Payments/*`, `Promotions/*`, `Vouchers/*`, `Reviews/*`, `src/api/admin/*`). Nhánh FE đang checkout ở máy (`fix/facility-address-fields`) **chưa có** menu "Mã giảm giá".
> Tất cả API Admin ở đây yêu cầu `[Authorize(Roles = "Admin")]`: thiếu token → 401, sai role → 403.
> Tài liệu liên quan: `docs/PHAN_TICH_LUONG_VOUCHER.md` (voucher V1–V7 đã sửa), `docs/FE_VOUCHER.md`, `docs/PHAN_TICH_KINH_DOANH_CHU_SAN.md` (doanh thu, rút tiền phía chủ sân), `docs/TONG_QUAN_ADMIN.md` (badge `pending.*`).

## Mục lục

1. [Tổng quan menu và API](#1-tổng-quan-menu-và-api)
2. [Quản lý thanh toán](#2-quản-lý-thanh-toán)
3. [Gói quảng bá](#3-gói-quảng-bá)
4. [Mã giảm giá](#4-mã-giảm-giá)
5. [Đánh giá & Báo cáo](#5-đánh-giá--báo-cáo)
6. [Tổng hợp vấn đề và đề xuất sửa](#6-tổng-hợp-vấn-đề-và-đề-xuất-sửa)
7. [Ảnh hưởng FE và việc FE cần làm](#7-ảnh-hưởng-fe-và-việc-fe-cần-làm)

---

## 1. Tổng quan menu và API

| Menu (FE route) | Controller / Service | Base route | Badge |
|---|---|---|---|
| Quản lý thanh toán (`/admin/payments`) | `AdminWalletController` / `AdminWalletService`, `WalletReconciliationService`; `AdminWithdrawalController` / `WithdrawalService` | `api/v1/admin/wallets`, `api/v1/admin/withdrawals` | `pending.withdrawals` (số yêu cầu rút `PENDING`) |
| Gói quảng bá (`/admin/promotions`) | `AdminPromotionController` / `PromotionService` | `api/v1/admin/promotions` | Không |
| Mã giảm giá (`/admin/vouchers`) | `AdminVoucherController` / `VoucherService` | `api/v1/admin/vouchers` | Không |
| Đánh giá & Báo cáo (`/admin/reviews-reports`) | `ReportController` (phần admin) / `ReportService`; `AdminFacilityReviewController` / `AdminFacilityReviewService`; `AdminFairPlayController` (phần ratings) / `AdminFairPlayService`; `POST /match-complaints/{id}/resolve` (trong `TournamentController`) | `api/v1/reports/admin`, `api/v1/admin/facility-reviews`, `api/v1/admin/fair-play/ratings` | `pending.openReports` (báo cáo `PENDING` + `OWNER_RESPONDED`) |

Badge lấy từ `GET /api/v1/admin/dashboard` → `pending` (`AdminDashboardService`). Trên ảnh menu: "Quản lý thanh toán 3" = 3 yêu cầu rút chờ, "Đánh giá & Báo cáo 8" = 8 báo cáo đang mở.

Không phát hiện lỗi phân quyền. Các thao tác tiền (rút tiền, điều chỉnh ví, mua gói, hoàn tiền khiếu nại) đều khóa dòng (`FOR UPDATE`) và chạy trong transaction; lỗi gửi thông báo không làm hỏng thao tác.

---

## 2. Quản lý thanh toán

FE có 4 tab: **Giao dịch**, **Ví người dùng**, **Yêu cầu rút tiền**, **Đối soát ví**, cùng 4 ô KPI + biểu đồ dòng tiền ở đầu trang.

### 2.1 API

| Chức năng | API | FE dùng? |
|---|---|---|
| Thống kê dòng tiền | `GET /admin/wallets/statistics?from&to` (mặc định 30 ngày, tối đa 366) | Có (KPI, biểu đồ, phân bổ) |
| Danh sách ví | `GET /admin/wallets?keyword&role&negative&sortBy(balance_desc\|balance_asc\|frozen_desc\|recent)&page&pageSize` | Có |
| Chi tiết ví | `GET /admin/wallets/{userId}` (số dư, tổng nạp, tổng vào/ra, 20 giao dịch gần nhất) | Có |
| Điều chỉnh số dư | `POST /admin/wallets/{userId}/adjust` body `{ amount, reason }` | Có |
| Mọi giao dịch | `GET /admin/wallets/transactions?userId&referenceId&type&status&minAmount&from&to&page&pageSize` | Có |
| Đối soát ví | `GET /admin/wallets/reconciliation?userId&includeAll` | Có |
| Hoa hồng nền tảng | `GET / PUT /admin/wallets/settings/commission` body `{ bookingFeePercent }` (0–50) | Có, ở màn **Cài đặt hệ thống** |
| Chạy chuyển tiền đến hạn | `POST /admin/wallets/settlements/run` | Có, ở màn Cài đặt hệ thống |
| Danh sách yêu cầu rút | `GET /admin/withdrawals?status(PENDING\|COMPLETED\|REJECTED\|CANCELLED)&keyword&userId&page&pageSize` | Có |
| Xác nhận đã chuyển | `PATCH /admin/withdrawals/{id}/complete` body `{ bankTransactionRef }` (**bắt buộc**, ≤100 ký tự) | Có |
| Từ chối | `PATCH /admin/withdrawals/{id}/reject` body `{ reason }` (bắt buộc, ≤500 ký tự) | Có |

### 2.2 Đang xử lý như nào

- **Rút tiền (duyệt tay)**: chủ sân / người chơi đã eKYC gửi yêu cầu → tiền chuyển ngay từ `Balance` sang `FrozenBalance` (giao dịch `FREEZE WITHDRAW_HOLD`). Người chơi: tối thiểu 200.000, phí cố định 5.000/lần; chủ sân: tối thiểu `Wallet:MinWithdrawal` (mặc định 50.000), không phí. Mỗi người chỉ có 1 yêu cầu `PENDING`.
  - Admin **"Đã chuyển"**: khóa dòng, giảm `FrozenBalance`, ghi 2 giao dịch `RELEASE WITHDRAWN` (= `amount - fee`, kèm mã CK) và `RELEASE WITHDRAW_FEE` (= phí, doanh thu nền tảng). Báo người rút số **thực nhận**.
  - Admin **"Từ chối"**: trả toàn bộ `amount` (kể cả phí) về `Balance` (`REFUND WITHDRAW_REJECTED`), báo lý do.
  - Danh sách: yêu cầu `PENDING` lên trước, sau đó mới nhất trước. Response có `fee`, `netAmount`, `email`, `phone`.
- **Điều chỉnh ví**: `amount > 0` cộng (`DEPOSIT ADMIN_ADJUST`), `< 0` trừ (`PAYOUT ADMIN_ADJUST`), bắt buộc lý do, tối đa 100.000.000/lần. Không cho trừ quá số dư. **Cộng tiền chỉ được khi `Wallet:AllowAdminCredit = true`** (hiện đang `true` trong `appsettings.json`), nếu tắt → 403. Người dùng nhận thông báo.
- **Thống kê dòng tiền**: tổng số dư / tạm giữ, ví âm, tiền đặt sân đang giữ, quỹ thưởng đang giữ, nạp tiền, giá trị đặt sân online, hoàn tiền, tiền chủ sân nhận, doanh thu nền tảng (dùng chung `RevenueStats` với Dashboard), phí rút, rút đã chuyển / đang chờ, theo ngày và theo loại giao dịch.
- **Đối soát ví** (chỉ đọc): so `Balance` với tổng giao dịch; `FrozenBalance` với tiền đang giữ thật (đặt sân HELD, suất kèo HELD, lệ phí giải, quỹ thưởng, rút tiền PENDING); ví âm không do hoàn tiền là `ERROR`.
- **Hoa hồng**: lưu trong `SystemSettings`, đọc **tại thời điểm chuyển tiền cho chủ sân** (`BookingPayoutHelper.SyncOwnerAsync`), không lưu % theo đơn.

### 2.3 HappyCase

| # | Tình huống | Kết quả |
|---|---|---|
| TT-H1 | Chủ sân rút 500.000 → Admin chuyển khoản, nhập mã CK `FT2611...` → "Đã chuyển" | 200 "Đã xác nhận chuyển tiền"; `FrozenBalance` giảm 500.000; giao dịch `WITHDRAWN 500.000`; chủ sân nhận thông báo; badge giảm 1 |
| TT-H2 | Người chơi rút 200.000 → Admin chuyển **195.000** + nhập mã CK | 200; 2 giao dịch `WITHDRAWN 195.000` + `WITHDRAW_FEE 5.000`; "Phí rút tiền" ở thống kê +5.000 |
| TT-H3 | Admin từ chối kèm lý do "Tên chủ TK không khớp eKYC" | 200; 500.000 về lại `Balance`; người rút nhận lý do |
| TT-H4 | Admin trừ ví -50.000 kèm lý do | 200; số dư giảm, có giao dịch `ADMIN_ADJUST`, người dùng nhận thông báo |
| TT-H5 | Xem đối soát mặc định | Chỉ trả ví có vấn đề, ví lỗi `ERROR` lên đầu |
| TT-H6 | Lọc giao dịch theo `referenceId` = mã đơn | Thấy toàn bộ dòng tiền của đơn (giữ tiền, chuyển chủ sân, hoàn, trợ giá voucher) |

### 2.4 UnHappyCase

| # | Tình huống | Hiện tại | Đánh giá |
|---|---|---|---|
| TT-U1 | "Đã chuyển" không nhập mã CK | BE 400 "Vui lòng nhập mã giao dịch ngân hàng"; **FE ghi ô là "(không bắt buộc)"** | Lỗi FE (xem 7.3) |
| TT-U2 | 2 Admin bấm xử lý cùng 1 yêu cầu | Khóa dòng; người sau 400 "Yêu cầu đã được xử lý trước đó" | Đúng |
| TT-U3 | Người chơi tự hủy yêu cầu đúng lúc Admin bấm "Đã chuyển" | Khóa dòng; 1 trong 2 thắng, người kia 400 | Đúng. Nếu Admin đã chuyển khoản thật mà người chơi hủy trước → tiền ra 2 lần (Admin phải đối chiếu tay) |
| TT-U4 | Admin chuyển khoản theo `amount` thay vì `netAmount` (người chơi có phí) | FE chỉ hiện `amount`, **không hiện phí / thực nhận** → Admin dễ chuyển dư 5.000 | Lỗi FE (TT-6) |
| TT-U5 | Cơ sở bị tạm ngưng / tài khoản bị khóa **sau khi** đã gửi yêu cầu rút | BE vẫn cho "Đã chuyển"; danh sách không hiện trạng thái tài khoản / tạm ngưng / tên chủ TK khớp eKYC | Thiếu cảnh báo (TT-5) |
| TT-U6 | Nhập trùng mã CK đã dùng cho yêu cầu khác | BE chấp nhận | Thiếu kiểm tra (TT-7, thấp) |
| TT-U7 | Cộng tiền ví khi `AllowAdminCredit = false` | 403 | Đúng; **nhưng cờ đang bật cho cả server deploy** (TT-4) |
| TT-U8 | Trừ ví quá số dư | 400 "Số dư hiện tại ... không đủ" | Đúng |
| TT-U9 | `from > to` hoặc khoảng > 366 ngày ở thống kê | 400 | Đúng |
| TT-U10 | Dùng voucher → Ví Nền Tảng (`SystemAccount`) trả trợ giá, số dư âm dần | Ví này hiện trong danh sách ví âm, banner "X ví đang âm", `negativeWallets`; đối soát báo `ERROR NEGATIVE_BALANCE` | **Báo động giả** (TT-2) |
| TT-U11 | Admin đổi hoa hồng 5% → 10%, sau đó 1 đơn đã chuyển tiền bị hoàn 50% qua khiếu nại | Phần hoa hồng của **toàn bộ** đơn tính lại theo 10% → chủ sân bị trừ thêm phần chênh lệch | Lỗi tiền (TT-1) |
| TT-U12 | Thống kê "hoàn tiền" (`bookingRefunds`, `byDay.refunds`) | Cộng **mọi** `REFUND` trừ vài loại, gồm cả trả lại rút tiền bị từ chối / hủy, hoàn gói đẩy tin, hoàn thuê sân giải | Số bị thổi phồng (TT-3) |

### 2.5 Đề xuất

- **TT-1 (Cao)** Chốt % hoa hồng theo đơn: thêm cột `Booking.PlatformFeePercent` (lưu lúc chuyển tiền lần đầu); `SyncOwnerAsync` dùng % đã lưu nếu có, chỉ dùng % hiện tại cho đơn chưa chuyển. Cần migration. Phương án không migration: suy ra % từ `PlatformFee / gross` cũ khi `SettledAt != null`.
- **TT-2 (Trung bình)** Loại `SystemAccount` khỏi: danh sách ví (hoặc gắn nhãn `isSystem`), `negativeWallets / negativeAmount / totalBalance`, và đối soát (hoặc đổi thành `WARNING SYSTEM_SUBSIDY` khi ví âm do `SYSTEM_SUBSIDY`).
- **TT-3 (Trung bình)** `bookingRefunds` và `byDay.refunds` chỉ cộng hoàn tiền đặt sân (trạng thái hoàn của `BookingPayoutHelper` / khiếu nại); tách thêm trường `withdrawalReturns`, `promotionRefunds`, `tournamentRentalRefunds` nếu FE cần.
- **TT-4 (Trung bình, cấu hình)** Tắt `Wallet:AllowAdminCredit` trên server thật (env `Wallet__AllowAdminCredit=false`); giữ bật ở Development.
- **TT-5 (Trung bình)** Danh sách rút tiền trả thêm `roleName`, `userIsActive`, `facilitySuspended`, `holderMatchesKyc`; `complete` trả 400 khi tài khoản bị khóa hoặc có cơ sở đang tạm ngưng (Admin từ chối thay vì chuyển tiền).
- **TT-6 (FE)** Hiện `fee` và `netAmount` ("Chuyển khoản: 195.000") trong bảng và hộp xác nhận.
- **TT-7 (Thấp)** Cảnh báo / chặn `bankTransactionRef` trùng với yêu cầu `COMPLETED` khác.
- **TT-8 (Thấp)** Danh sách rút: thêm lọc `fromDate/toDate`; trả `processedByName`. Đổi hoa hồng: ghi `AuditLog`.
- **TT-9 (Thấp, hiệu năng)** `GetWalletDetailAsync` và đối soát tải toàn bộ giao dịch vào RAM; nên `GroupBy` trên DB (chi tiết ví) và cho phép giới hạn theo `role` (đối soát).

---

## 3. Gói quảng bá

### 3.1 API

| Chức năng | API |
|---|---|
| Danh mục gói (kể cả ngừng bán) | `GET /admin/promotions/packages?targetType(FACILITY\|TOURNAMENT)` |
| Tạo gói | `POST /admin/promotions/packages` body `{ name ≤100, description ≤500, targetType, durationDays 1–365, price 1–100.000.000, isActive }` |
| Sửa gói | `PUT /admin/promotions/packages/{id}` (lượt đã mua giữ giá / hạn cũ) |
| Xóa gói | `DELETE /admin/promotions/packages/{id}` (xóa mềm + ngừng bán; lượt đang chạy vẫn hiệu lực) |
| Lượt đã bán | `GET /admin/promotions?targetType&activeOnly&page&pageSize` |
| Gợi ý chủ sân mua gói | `POST /admin/facilities/{id}/recommend-promotion` (ở màn Cơ sở / Dashboard, xem `TONG_QUAN_ADMIN.md`) |

### 3.2 Đang xử lý như nào

- Chủ sân mua bằng ví (`PAYOUT PROMOTION`, doanh thu nền tảng). Mua tiếp khi đang chạy thì **nối hạn** sau lượt hiện tại. Chỉ mua cho cơ sở đã duyệt, không khóa, không tạm ngưng; giải đã duyệt, chưa kết thúc / hủy, không khóa.
- Kết thúc sớm + hoàn phần ngày chưa dùng (`PROMOTION_REFUND`) khi: Admin **khóa cơ sở**, chủ sân **đóng / xóa cơ sở**, giải **bị hủy** (Admin / chủ sân / không đủ đội).
- Lượt đã bán trả `status`: `SCHEDULED` / `ACTIVE` / `EXPIRED`, hoặc `CANCELLED` nếu đã được hoàn; kèm `refundedAmount`, `targetStatus` (`ACTIVE / LOCKED / DELETED / CANCELLED / FINISHED`).

### 3.3 HappyCase

| # | Tình huống | Kết quả |
|---|---|---|
| PR-H1 | Tạo gói "Nổi bật 7 ngày" FACILITY 7 ngày 99.000 | 201; chủ sân thấy gói ở màn mua |
| PR-H2 | Sửa giá gói từ 99.000 → 149.000 | 200; lượt đã bán giữ giá 99.000 |
| PR-H3 | Bỏ chọn "Đang bán" | Chủ sân không thấy / không mua được; lượt cũ vẫn chạy |
| PR-H4 | Admin khóa cơ sở đang được đẩy tin còn 3/7 ngày | Lượt kết thúc, chủ sân được hoàn ~3/7 giá; lượt đã bán hiện `CANCELLED`, `refundedAmount` > 0 |
| PR-H5 | Lọc `activeOnly=true` | Lượt có `endAt > now` (gồm cả `SCHEDULED`) |

### 3.4 UnHappyCase

| # | Tình huống | Hiện tại | Đánh giá |
|---|---|---|---|
| PR-U1 | Tạo gói giá 0, tên > 100 ký tự, mô tả > 500, thời hạn > 365 | BE 400; **FE cho nhập** (giá ≥ 0, tên 200, mô tả 1000, không giới hạn ngày) | Lệch kiểm tra FE (7.3) |
| PR-U2 | Lượt bị hoàn (`status = CANCELLED`) | FE không có nhãn `CANCELLED` → hiện chữ thô; không hiện `refundedAmount`, `targetStatus` | Lỗi FE (PR-4) |
| PR-U3 | Admin muốn gỡ đẩy tin 1 cơ sở vi phạm (không khóa cơ sở) | Không có API | Thiếu chức năng (PR-1) |
| PR-U4 | Cơ sở bị **tạm ngưng** do khiếu nại quá hạn trong lúc đang đẩy tin | Lượt vẫn chạy và trừ ngày; cơ sở vẫn được đẩy lên đầu danh sách nhưng người chơi **không đặt được** | Chủ sân trả tiền cho những ngày không thể có khách (PR-2, cần chốt nghiệp vụ) |
| PR-U5 | Giải **kết thúc** (FINISHED) khi gói còn hạn; hoặc mua gói 30 ngày cho giải còn 2 ngày | Không hoàn, không cảnh báo | PR-3 (thấp) |
| PR-U6 | Đổi `targetType` của gói đã có gợi ý FACILITY gửi chủ sân | Gợi ý mở ra gói TOURNAMENT | PR-5 (thấp) |
| PR-U7 | Ô "Lượt đang chạy" | FE đếm **trong trang hiện tại** | Sai số khi > 1 trang (PR-6) |

### 3.5 Đề xuất

- **PR-1 (Trung bình)** Thêm `PATCH /admin/promotions/{id}/end` body `{ reason, refund = true }`: dùng lại `EndAndRefundAsync` cho 1 lượt, báo chủ sân.
- **PR-2 (Trung bình, cần chốt)** Khi cơ sở bị tạm ngưng: hoặc không đẩy cơ sở tạm ngưng lên đầu (`ActiveTargetIds` bỏ cơ sở `IsSuspended`) và nối hạn, hoặc ghi rõ trong điều khoản là không hoàn. Đề xuất: bỏ khỏi danh sách đẩy tin trong lúc tạm ngưng, khi gỡ tạm ngưng thì cộng thêm số giờ bị tạm ngưng vào `EndAt`.
- **PR-3 (Thấp)** Gói TOURNAMENT: chặn mua khi `EndAt` vượt quá ngày kết thúc giải quá N ngày, hoặc hoàn phần dư khi giải FINISHED.
- **PR-5 (Thấp)** Không cho đổi `targetType` của gói đã có lượt bán / gợi ý (400).
- **PR-6 (Thấp)** `GET /admin/promotions` trả thêm `summary { active, scheduled, revenueInRange }` và lọc `status`, `keyword` (tên chủ sân / mục).

---

## 4. Mã giảm giá

Luồng nghiệp vụ voucher (nguồn cấp, trợ giá, trả lại voucher) đã phân tích và **sửa V1–V7** trong `docs/PHAN_TICH_LUONG_VOUCHER.md`. Mục này chỉ nói phần màn Admin.

### 4.1 API

| Chức năng | API |
|---|---|
| Danh sách | `GET /admin/vouchers?status(ACTIVE\|USED\|EXPIRED)&page&pageSize` (mặc định 20, tối đa 100) |
| Chi tiết | `GET /admin/vouchers/{id}` |
| Tạo | `POST /admin/vouchers` body `{ userId, discountPercent 1–100, status (ACTIVE\|EXPIRED), expiredDate }` |
| Sửa | `PUT /admin/vouchers/{id}` body `{ discountPercent, status, expiredDate }` |
| Xóa (mềm) | `DELETE /admin/vouchers/{id}` |

### 4.2 Đang xử lý như nào

- Response: `id, userId, userName, userEmail, discountPercent, status, source (OWNER_CANCEL \| FORCE_MAJEURE \| ADMIN), expiredDate, sourceBookingId, usedBookingId, createdAt`. `ACTIVE` mà quá hạn trả về `EXPIRED` (tính lúc đọc).
- Admin chỉ được đặt `ACTIVE` / `EXPIRED`; `ACTIVE` phải có hạn ở tương lai. Không sửa / xóa được voucher đang gắn với 1 đơn (`usedBookingId != null`) → 400 "Voucher đang gắn với đơn đặt sân...".
- Khi khách dùng voucher, Ví Nền Tảng bù phần giảm cho chủ sân lúc chuyển tiền (chủ sân nhận đủ như không có voucher).

### 4.3 HappyCase

| # | Tình huống | Kết quả |
|---|---|---|
| VC-H1 | Tìm người chơi theo SĐT, tặng voucher 10% hạn 30 ngày | 201 "Tạo voucher thành công"; người chơi thấy trong ví voucher |
| VC-H2 | Sửa voucher chưa dùng thành 15% | 200 |
| VC-H3 | Đặt voucher chưa dùng sang `EXPIRED` | 200; người chơi không dùng được |
| VC-H4 | Lọc `status=USED` | Voucher đã áp vào đơn, có `usedBookingId` |

### 4.4 UnHappyCase

| # | Tình huống | Hiện tại | Đánh giá |
|---|---|---|---|
| VC-U1 | Có > 20 voucher | FE gọi không truyền `page / pageSize`, **không phân trang** → chỉ thấy 20 voucher mới nhất; KPI đếm trên 20 dòng | Lỗi FE (7.3) |
| VC-U2 | Chọn trạng thái "Đã dùng" (USED) khi tạo / sửa | BE 400 "status chỉ nhận: ACTIVE, EXPIRED"; FE vẫn có lựa chọn này | Lỗi FE |
| VC-U3 | Sửa / xóa voucher đang gắn đơn | BE 400; FE vẫn hiện nút Sửa / Xóa (không đọc `usedBookingId`) | FE nên ẩn nút |
| VC-U4 | Tặng voucher | Người nhận **không được báo** | VC-1 |
| VC-U5 | Tặng voucher cho tài khoản chủ sân / Admin / tài khoản bị khóa | BE cho phép (chỉ kiểm tra chưa xóa) | VC-2 (thấp) |
| VC-U6 | Voucher 100% cho đơn 2.000.000 | Cho phép; Ví Nền Tảng bù toàn bộ | Theo thiết kế; cân nhắc trần (VC-3) |
| VC-U7 | Tìm voucher theo người nhận / nguồn | Không có lọc `keyword / userId / source` | VC-4 |

### 4.5 Đề xuất

- **VC-1 (Trung bình)** `CreateAsync` gửi thông báo cho người nhận ("Bạn được tặng mã giảm X%, hạn tới ..."). Hiện chưa có `ReferenceType` cho voucher: thêm hằng mới `VOUCHER` trong `NotificationReferenceTypes`.
- **VC-2 (Thấp)** Chỉ tặng cho tài khoản `Player` đang hoạt động (400 nếu không).
- **VC-3 (Cần chốt)** Thêm `maxDiscountAmount` (trần số tiền giảm) cho voucher Admin. Cần migration.
- **VC-4 (Thấp)** Danh sách: thêm lọc `keyword` (tên / email / SĐT), `userId`, `source`; trả `summary { active, used, expired }` để KPI không phụ thuộc trang. Thêm `createdById` (Admin nào tạo) – cần migration.

---

## 5. Đánh giá & Báo cáo

FE có 2 tab: **Báo cáo vi phạm** (mọi `SystemReport`) và **Đánh giá & Phản hồi** (đánh giá cơ sở + đánh giá Fair Play). Ngoài ra có khối "Cảnh báo Fair Play" (ticket nghi bị dìm điểm, `pendingFairPlayDelta != null`).

### 5.1 API

| Chức năng | API |
|---|---|
| Danh sách báo cáo | `GET /reports/admin?FacilityId&OwnerId&ReporterId&TargetUserId&Status&TargetType&HasOwnerResponded&FromDate&ToDate&SearchKeyword&PageIndex&PageSize` (kèm các ô đếm theo trạng thái) |
| Thống kê | `GET /reports/admin/statistics?FacilityId&FromDate&ToDate` |
| Chi tiết | `GET /reports/admin/{id}` |
| Phân xử | `POST /reports/admin/{id}/resolve` body `{ decision, adminNote (bắt buộc), refundPercentage, lockSlotForMaintenance, deductTargetUserFairPlayPoints, deleteCommunityPost }` |
| Khiếu nại trận: sửa tỉ số & đóng | `POST /match-complaints/{id}/resolve` body `{ action: KEEP_SCORE \| UPDATE_SCORE, score, note }` |
| Đánh giá cơ sở | `GET /admin/facility-reviews?...`, `GET /admin/facility-reviews/statistics`, `GET /admin/facility-reviews/{id}`, `PATCH .../{id}/hide` body `{ reason }`, `PATCH .../{id}/unhide` |
| Đánh giá Fair Play | `GET /admin/fair-play/ratings?userId&maxStars&hidden&page&pageSize`, `PATCH .../ratings/{id}/hide` body `{ reason }`, `PATCH .../ratings/{id}/unhide` |

### 5.2 Đang xử lý như nào

**Loại báo cáo** (`TargetType`): `BOOKING`, `FACILITY`, `USER`, `COMMUNITY_POST`, `POST_COMMENT`, `MATCH`, `FACILITY_REVIEW`. **Trạng thái**: `PENDING` → (chủ sân giải trình) `OWNER_RESPONDED` → Admin chốt `RESOLVED_REFUNDED` / `RESOLVED_NO_REFUND` / `REJECTED`; người báo cáo tự rút → `WITHDRAWN`.

**Phân xử** (`AdminResolveReportAsync`, 1 transaction, khóa dòng báo cáo + đơn):

| `decision` | Áp dụng | Tác dụng |
|---|---|---|
| `REFUND` | Chỉ `BOOKING`, không phải đơn vãng lai | Hoàn `refundPercentage` (mặc định = % khách yêu cầu, hoặc 100) của `TotalAmount`, chỉ hoàn phần chênh với số đã hoàn. Tiền còn giữ → hoàn từ tiền giữ; đã chuyển chủ sân → trừ lại ví chủ sân (có thể âm). Đơn chưa chơi → `CANCELLED`, nhả ca (hoặc khóa ca bảo trì). Đơn đã chơi → chỉ hoàn tiền, giữ trạng thái. → `RESOLVED_REFUNDED` |
| `RESOLVE_NO_REFUND` | Mọi loại | Xác nhận vi phạm. Tùy chọn: trừ Fair Play người bị báo cáo, ẩn bài / bình luận (`deleteCommunityPost`), khóa ca bảo trì. `FACILITY_REVIEW` → tự ẩn đánh giá. Ticket Fair Play → áp điểm đang treo. → `RESOLVED_NO_REFUND` |
| `FORCE_MAJEURE` | Chỉ `BOOKING` | Bất khả kháng thời tiết: không hoàn, không trừ Fair Play, tặng người khiếu nại voucher 5% (30 ngày). → `RESOLVED_NO_REFUND` |
| `REJECT` | Mọi loại | Bác bỏ; ticket Fair Play → bỏ điểm treo. → `REJECTED` |

Sau phân xử: báo người khiếu nại (ticket Fair Play thì báo người bị xem xét điểm) và chủ sân; ghi `AuditLog`; nếu cơ sở đang tạm ngưng và không còn khiếu nại quá hạn nào khác → **gỡ tạm ngưng**; khiếu nại trận đã chuyển Admin → đóng (`EscalationClosedAt`).

**Khiếu nại kết quả trận (`MATCH`)**: đấu thủ khiếu nại → trọng tài gửi biên bản → BTC quyết định → người khiếu nại chuyển Admin (trong 24 giờ) → Admin đóng bằng `resolve` (giữ kết quả) hoặc `/match-complaints/{id}/resolve` (`UPDATE_SCORE`).

**Đánh giá cơ sở**: ẩn (bắt buộc lý do ≤500) / hiện lại; báo người viết. Điểm trung bình cơ sở tính lúc đọc từ đánh giá đang hiện nên ẩn là cập nhật ngay.
**Đánh giá Fair Play**: ẩn / hiện; đánh giá bị ẩn không tính khi chốt điểm trận; nếu trận **đã chốt** thì chỉ có thông báo nhắc Admin tự điều chỉnh điểm.

### 5.3 HappyCase

| # | Tình huống | Kết quả |
|---|---|---|
| RP-H1 | Khiếu nại đơn "sân hỏng đèn", chủ sân giải trình, Admin `REFUND 50%` | 200; khách nhận 50% `TotalAmount` vào ví; báo cáo `RESOLVED_REFUNDED`, `refundedAmount`; chủ sân + khách nhận thông báo; badge giảm |
| RP-H2 | Khiếu nại đơn đã chơi xong, đã chuyển tiền cho chủ sân, Admin `REFUND 100%` | Hoàn từ ví chủ sân (có thể âm), đơn giữ trạng thái đã chơi |
| RP-H3 | Báo cáo bài viết cộng đồng, Admin `RESOLVE_NO_REFUND` + `deleteCommunityPost` | Bài bị ẩn kèm lý do, tác giả nhận thông báo |
| RP-H4 | Chủ sân báo cáo đánh giá sai sự thật (`FACILITY_REVIEW`), Admin `RESOLVE_NO_REFUND` | Đánh giá tự ẩn, người viết nhận thông báo |
| RP-H5 | Khiếu nại đơn do mưa, Admin `FORCE_MAJEURE` | Không hoàn; khách nhận voucher 5%; response `voucherIssuedPercent = 5` |
| RP-H6 | Ticket Fair Play (người chơi bị 4 người cho 1 sao), Admin `REJECT` | Điểm treo bị bỏ, người chơi nhận thông báo không bị trừ |
| RP-H7 | Cơ sở bị tạm ngưng vì 1 khiếu nại quá 48h, Admin phân xử khiếu nại đó | Cơ sở được gỡ tạm ngưng, chủ sân nhận thông báo; response `facilityUnsuspended = true` |
| RV-H1 | Admin ẩn đánh giá cơ sở chửi bậy kèm lý do | 200; điểm trung bình cơ sở cập nhật; người viết nhận thông báo |

### 5.4 UnHappyCase

| # | Tình huống | Hiện tại | Đánh giá |
|---|---|---|---|
| RP-U1 | Không nhập `adminNote` | 400 | Đúng |
| RP-U2 | `REFUND` / `FORCE_MAJEURE` cho báo cáo không phải `BOOKING` | 400 | Đúng |
| RP-U3 | `REFUND` cho đơn vãng lai (trả tại quầy) | 400 "Đơn đặt sân vãng lai ... hoàn trực tiếp" | Đúng |
| RP-U4 | 2 Admin phân xử cùng lúc / phân xử báo cáo đã đóng | Khóa dòng; người sau **409** | Đúng |
| RP-U5 | `REFUND` với % ≤ phần đã hoàn trước đó | Hoàn 0, báo cáo vẫn `RESOLVED_REFUNDED`, `refundedAmount = 0` | Gây hiểu nhầm (RP-5, thấp) |
| RP-U6 | Admin phân xử khiếu nại `MATCH` **chưa được chuyển Admin** (BTC còn đang xử lý) | BE **cho phép** (chỉ FE chặn bằng `awaitingAdmin`) → đóng khiếu nại khi BTC chưa quyết | Thiếu chặn BE (RP-2) |
| RP-U7 | Chọn `FORCE_MAJEURE` trên FE | FE **không có** lựa chọn này trong `decisionOptions` | Thiếu FE (7.3) |
| RP-U8 | Báo cáo loại `FACILITY_REVIEW` | FE không có nhãn → hiện chữ thô; bộ lọc loại không có | Thiếu FE |
| RP-U9 | Ô "X chờ xử lý" của tab so với badge menu | Tab dùng `pendingReports` (chỉ `PENDING`); badge dùng `PENDING + OWNER_RESPONDED` → 2 số khác nhau | Lệch số (FE dùng sai trường) |
| RP-U10 | `RESOLVE_NO_REFUND` + `lockSlotForMaintenance` cho đơn **sắp diễn ra** vẫn `PAID` | Ca chuyển `Maintenance` nhưng đơn vẫn hiệu lực, khách vẫn tới sân | RP-3 |
| RP-U11 | Thông báo cho chủ sân | Tiêu đề / nội dung chứa enum thô `RESOLVED_REFUNDED` | RP-6 (thấp) |
| RP-U12 | Danh sách / thống kê báo cáo khi dữ liệu lớn | Tải **toàn bộ** báo cáo khớp lọc (kèm 5 bảng Include) vào RAM rồi mới phân trang | Hiệu năng (RP-1) |
| RV-U1 | Admin ẩn đánh giá ở tab Đánh giá trong khi chủ sân đã có báo cáo `FACILITY_REVIEW` cho đánh giá đó | Báo cáo vẫn `PENDING`, badge vẫn đếm; chủ sân không được báo | RV-1 |
| RV-U2 | Ẩn đánh giá Fair Play của trận **đã chốt điểm** | Chỉ hiện nhắc "hãy điều chỉnh điểm thủ công"; điểm người bị đánh giá không đổi | RV-2 |
| RV-U3 | Ẩn / hiện đánh giá Fair Play | Không lưu ai ẩn, lúc nào; người viết không được báo | RV-3 (thấp) |

### 5.5 Đề xuất

- **RP-1 (Trung bình, hiệu năng)** `GetAdminReportsAsync`: đếm theo trạng thái bằng `GroupBy` trên DB, phân trang bằng `Skip/Take` trên DB trước khi `ToList`. `GetAdminReportStatisticsAsync`: tính trên DB (`GroupBy`), không tải toàn bộ. Không đổi shape.
- **RP-2 (Trung bình)** Trong `AdminResolveReportAsync`: `TargetType == MATCH && !IsEscalatedToAdmin` → 400 "Khiếu nại trận đang chờ Ban tổ chức xử lý, chưa được chuyển Admin".
- **RP-3 (Trung bình)** `RESOLVE_NO_REFUND` + `lockSlotForMaintenance` chỉ cho khi đơn đã hủy / đã chơi; nếu đơn sắp diễn ra còn hiệu lực → 400 "Hãy chọn hoàn tiền (REFUND) để hủy đơn trước khi khóa ca".
- **RP-5 (Thấp)** `REFUND` mà số hoàn thêm = 0 → 400 "Đơn đã được hoàn X%, chọn mức cao hơn hoặc xử lý không hoàn tiền".
- **RP-6 (Thấp)** Thông báo chủ sân dùng nhãn tiếng Việt ("Đã hoàn tiền", "Đã bác bỏ"...).
- **RP-7 (Thấp)** `statistics` trả thêm `openReports` (= `PENDING + OWNER_RESPONDED`) để FE dùng đúng 1 số với badge.
- **RP-8 (Thấp)** Thêm bộ lọc `FairPlayHold=true` (ticket có `pendingFairPlayDelta`) cho `GET /reports/admin`; FE bỏ việc quét 5 trang × 100 để lọc phía client.
- **RV-1 (Thấp)** `AdminFacilityReviewService.HideAsync`: đóng các báo cáo `FACILITY_REVIEW` đang mở về đánh giá đó (`RESOLVED_NO_REFUND`, ghi chú = lý do ẩn), báo chủ sân.
- **RV-2 (Trung bình, cần chốt)** Ẩn / hiện đánh giá Fair Play của trận đã chốt: tự tính lại và áp phần chênh điểm (`FairPlayRules.ApplyAsync`, nguồn `ADMIN`) thay vì nhắc Admin làm tay.
- **RV-3 (Thấp)** Lưu `HiddenById / HiddenAt` cho `FairPlayRating` (cần migration), báo người viết.

---

## 6. Tổng hợp vấn đề và đề xuất sửa

| Mã | Menu | Vấn đề | Mức | Đổi API? | FE ảnh hưởng |
|---|---|---|---|---|---|
| TT-1 | Thanh toán | Đổi % hoa hồng làm tính lại hoa hồng của đơn đã chuyển tiền khi hoàn sau đó | Cao | Không (migration nội bộ) | Không |
| TT-6 | Thanh toán | FE không hiện phí / thực nhận khi duyệt rút tiền người chơi | Cao (FE) | Không (BE đã có `fee`, `netAmount`) | Có – sửa FE |
| TT-2 | Thanh toán | Ví Nền Tảng âm do trợ giá voucher → báo ví âm / lỗi đối soát giả | Trung bình | Đổi số liệu (+ trường `isSystem`) | Có – kiểm tra banner ví âm |
| TT-3 | Thanh toán | "Hoàn tiền" cộng cả trả lại rút tiền, hoàn gói đẩy tin, thuê sân giải | Trung bình | Đổi số liệu (+ trường mới tùy chọn) | Có – kiểm tra nhãn |
| TT-4 | Thanh toán | `AllowAdminCredit` đang bật cho server thật | Trung bình | Cấu hình | Có – ẩn / xử lý 403 khi cộng tiền |
| TT-5 | Thanh toán | Duyệt rút tiền không cảnh báo tài khoản khóa / cơ sở tạm ngưng / tên không khớp eKYC | Trung bình | Thêm trường + 400 | Có – hiện cảnh báo |
| RP-2 | Báo cáo | Admin đóng được khiếu nại trận khi BTC chưa xử lý | Trung bình | Thêm 400 | Có – hiện `message` |
| RP-3 | Báo cáo | Khóa ca bảo trì khi đơn vẫn còn hiệu lực | Trung bình | Thêm 400 | Có – hiện `message` |
| RP-1 | Báo cáo | Danh sách / thống kê tải toàn bộ vào RAM | Trung bình | Không | Không |
| PR-1 | Gói quảng bá | Không có cách gỡ 1 lượt đẩy tin | Trung bình | Thêm API | Có – thêm nút (tùy chọn) |
| PR-2 | Gói quảng bá | Cơ sở tạm ngưng vẫn trừ ngày đẩy tin | Trung bình | Cần chốt nghiệp vụ | Không |
| VC-1 | Mã giảm giá | Tặng voucher không báo người nhận | Trung bình | Thêm thông báo | App người chơi xử lý thông báo mới |
| RV-2 | Đánh giá | Ẩn đánh giá Fair Play của trận đã chốt không cập nhật điểm | Trung bình | Cần chốt | Không (đổi `message`) |
| TT-7, TT-8, TT-9 | Thanh toán | Mã CK trùng, lọc ngày / người xử lý, hiệu năng chi tiết ví | Thấp | Thêm trường / 400 | Tùy chọn |
| PR-3, PR-5, PR-6 | Gói quảng bá | Gói giải sau khi giải xong, đổi loại gói, ô đếm theo trang | Thấp | Thêm 400 / trường | Tùy chọn |
| VC-2, VC-3, VC-4 | Mã giảm giá | Tặng sai đối tượng, trần giảm, lọc / tổng | Thấp / cần chốt | Thêm 400 / trường | Tùy chọn |
| RP-5 → RP-8, RV-1, RV-3 | Báo cáo / Đánh giá | Hoàn 0đ, nhãn thông báo, `openReports`, lọc ticket Fair Play, đóng báo cáo khi ẩn, truy vết ẩn | Thấp | Thêm trường / 400 | Có nếu làm RP-7, RP-8 |

Thứ tự đề xuất làm BE: TT-1 → TT-2 → TT-3 → TT-4 (cấu hình) → TT-5 → RP-2 → RP-3 → VC-1 → RP-1 → PR-1 → phần còn lại. Mỗi mục kèm test trong `SEP490_SPORTNEXUS.Tests` (gợi ý `AdminFinanceFixTests.cs`; test liên quan đang có: `WalletTests.cs`, `VoucherBookingTests.cs`, `ReviewReportTests.cs`, `Review3AdminTests.cs`, `LowRevenuePromotionTests.cs`). Chỉ TT-1 (phương án cột mới), VC-3, VC-4 (`createdById`), RV-3 cần migration.

**RP-9 (Trung bình, phát hiện khi viết test)**: `ReportDetailResponse` không có `pendingFairPlayDelta` nên khối "Cảnh báo Fair Play" trên FE luôn rỗng. Đã thêm trường.

### 6.1 Quyết định đã chốt và cách đã làm

| Mục | Quyết định | Đã làm |
|---|---|---|
| PR-2 | Ngừng đẩy cơ sở tạm ngưng, **không bù ngày** (tạm ngưng là lỗi chủ sân không phản hồi khiếu nại) | `ActiveTargetIds` bỏ cơ sở `IsSuspended` |
| VC-3 | **Không làm** trần số tiền giảm (rủi ro thấp, chi phí cao) | FE nên hỏi xác nhận khi Admin tạo mã ≥ 50% |
| RV-2 | **Không tự tính lại** điểm; giữ điều chỉnh thủ công | Ẩn / hiện trả `contextSettled`; FE mở sẵn hộp điều chỉnh điểm |
| TT-1 | **Thêm cột** `Booking.PlatformFeePercent`, chốt lần đầu chuyển tiền | Migration điền giá trị cho đơn cũ bằng `PlatformFee / gross` (đơn không suy được để null, dùng % hiện tại ở lần tính sau) |
| PR-1 | Gỡ lượt đẩy tin **luôn hoàn** phần ngày chưa dùng | `PATCH /admin/promotions/{id}/end` |
| PR-3 | Chặn mua gói giải kéo dài quá ngày kết thúc giải hơn 1 ngày | 400 khi mua |
| RP-2 | Admin phân xử khiếu nại trận khi đã được chuyển lên **hoặc** Ban tổ chức quá 24 giờ chưa xử lý | 400 trong 24 giờ đầu nếu chưa chuyển |

---

## 7. Ảnh hưởng FE và việc FE cần làm

### 7.1 Bắt buộc khi BE làm

| Đề xuất BE | FE cần làm |
|---|---|
| **TT-2** | Màn Thanh toán: banner "X ví đang âm" và lọc `negative` sẽ **không còn** Ví Nền Tảng. Nếu BE trả `isSystem`, gắn nhãn "Ví hệ thống" ở tab Ví và tab Đối soát, không hiện nút Điều chỉnh cho ví này. |
| **TT-3** | KPI "Doanh thu nền tảng … hoàn tiền X" và đường "Hoàn tiền" của biểu đồ sẽ **giảm** (chỉ còn hoàn đặt sân). Đổi nhãn thành "Hoàn tiền đặt sân". Nếu BE thêm `withdrawalReturns / promotionRefunds`, hiện ở khối phân bổ. |
| **TT-4** | Hộp "Điều chỉnh số dư": khi nhập số dương mà nhận 403 → hiện `message`. Tốt hơn: đọc cấu hình (nếu BE trả) để ẩn lựa chọn "Cộng tiền" trên server thật. |
| **TT-5** | Tab Yêu cầu rút: hiện nhãn cảnh báo khi `userIsActive = false`, `facilitySuspended = true`, `holderMatchesKyc = false`; nút "Đã chuyển" nhận 400 thì hiện `message` và gợi ý "Từ chối". |
| **RP-2** | Hộp phân xử khiếu nại trận: nhận 400 thì hiện `message`. FE đã chặn bằng `awaitingAdmin`, giữ nguyên. |
| **RP-3** | Hộp phân xử: khi chọn "Chấp nhận, không hoàn tiền" thì ẩn / làm mờ ô "Khóa ca bảo trì" nếu đơn chưa hủy và chưa tới giờ; nhận 400 thì hiện `message`. |
| **VC-1** | App người chơi: xử lý thông báo có `referenceType` mới cho voucher (BE chốt tên, đề xuất `VOUCHER`): bấm mở ví voucher. Admin: không đổi. |

### 7.2 Nên làm khi BE thêm API / trường (không làm cũng không lỗi)

| Đề xuất BE | FE nên làm |
|---|---|
| **PR-1** | Bảng "Lượt đã bán": nút "Gỡ đẩy tin" (lượt `ACTIVE / SCHEDULED`) mở hộp nhập lý do, gọi `PATCH /admin/promotions/{id}/end`. |
| **PR-6** | Ô "Lượt đang chạy" dùng `summary.active` thay vì đếm trong trang; thêm lọc trạng thái / từ khóa. |
| **VC-4** | Thêm ô tìm theo người nhận, lọc nguồn; KPI dùng `summary`. |
| **RP-7** | Ô "X chờ xử lý" của tab Báo cáo dùng `openReports` (khớp badge menu). |
| **RP-8** | Khối "Cảnh báo Fair Play" gọi `GET /reports/admin?FairPlayHold=true` thay cho `listFairPlayAlertReports` quét 5 trang. |
| **TT-7, TT-8** | Hiện cảnh báo mã CK trùng; thêm lọc ngày, cột "Người xử lý" ở tab Yêu cầu rút. |
| **RP-5, PR-3, PR-5, VC-2** | Hiện `message` khi nhận 400 (FE đã có sẵn chỗ hiện lỗi trong các hộp thoại). |

### 7.3 Lỗi FE hiện tại (không cần chờ BE)

| Màn | Lỗi | Cách sửa |
|---|---|---|
| Thanh toán – Yêu cầu rút | Ô mã giao dịch ghi "(không bắt buộc)" nhưng BE bắt buộc → luôn 400 nếu bỏ trống | Bắt buộc nhập, kiểm tra ≤100 ký tự trước khi gửi |
| Thanh toán – Yêu cầu rút | Không hiện `fee`, `netAmount`; hộp xác nhận ghi "chuyển {amount}" (**TT-6**) | Thêm cột "Phí / Thực nhận"; hộp xác nhận: "Chuyển khoản **{netAmount}** (đã trừ phí {fee})"; `toWithdrawal` đọc thêm `fee`, `netAmount`, `phone` |
| Gói quảng bá – Lượt đã bán | Không có nhãn `CANCELLED`; không hiện `refundedAmount`, `targetStatus` | Thêm `CANCELLED: ['Cancelled', 'Đã gỡ / hoàn tiền']`; hiện "Đã hoàn X Điểm" và nhãn trạng thái mục (Bị khóa / Đã xóa / Giải đã hủy) |
| Gói quảng bá – Tạo / sửa gói | Kiểm tra lệch BE (giá ≥ 0, tên 200, mô tả 1000, không giới hạn ngày) | Giá > 0 và ≤ 100.000.000; tên ≤ 100; mô tả ≤ 500; thời hạn 1–365 |
| Mã giảm giá | Không phân trang → chỉ thấy 20 voucher, KPI sai | Truyền `page / pageSize`, đọc `totalItems`, thêm thanh phân trang |
| Mã giảm giá | Lựa chọn trạng thái "Đã dùng" khi tạo / sửa → BE 400 | Chỉ cho chọn `ACTIVE` / `EXPIRED` |
| Mã giảm giá | Hiện nút Sửa / Xóa cho voucher đang gắn đơn → BE 400 | `toAdminVoucher` đọc `usedBookingId`, `source`, `userEmail`; ẩn Sửa / Xóa khi `usedBookingId` có giá trị; hiện cột Nguồn (Chủ sân hủy / Bất khả kháng / Admin tặng) |
| Đánh giá & Báo cáo | Thiếu quyết định `FORCE_MAJEURE` | Thêm vào `decisionOptions` (chỉ hiện khi `targetType = BOOKING`): "Bất khả kháng do thời tiết – không hoàn, tặng mã 5%"; ẩn ô % hoàn / trừ Fair Play khi chọn |
| Đánh giá & Báo cáo | Thiếu loại `FACILITY_REVIEW` | Thêm `FACILITY_REVIEW: 'Đánh giá cơ sở'` vào `targetTypeLabels` và bộ lọc loại |
| Đánh giá & Báo cáo | Hộp phân xử chung cho mọi loại: `REFUND` hiện cả với báo cáo không phải `BOOKING` (BE 400) | Chỉ hiện "Hoàn tiền" khi `targetType = BOOKING`; "Ẩn bài / bình luận" chỉ khi `COMMUNITY_POST / POST_COMMENT` |
| Đánh giá & Báo cáo | Ô "X chờ xử lý" chỉ đếm `PENDING`, badge đếm cả `OWNER_RESPONDED` | Tạm thời: `pendingReports + ownerRespondedReports` (trường đã có trong `statistics`) |

### 7.4 Checklist FE

- [ ] Rút tiền: mã CK bắt buộc; hiện phí / thực nhận (TT-6, 7.3)
- [ ] Rút tiền: nhãn cảnh báo tài khoản khóa / tạm ngưng / tên không khớp (TT-5)
- [ ] Thanh toán: kiểm tra banner ví âm và số "hoàn tiền" sau TT-2, TT-3; xử lý 403 cộng tiền (TT-4)
- [ ] Gói quảng bá: nhãn `CANCELLED`, số đã hoàn, kiểm tra form khớp BE (7.3)
- [ ] Mã giảm giá: phân trang, bỏ lựa chọn USED, ẩn Sửa / Xóa voucher đang gắn đơn, cột Nguồn (7.3)
- [ ] Báo cáo: thêm `FORCE_MAJEURE`, `FACILITY_REVIEW`, ẩn lựa chọn không hợp lệ theo loại, ô chờ xử lý khớp badge (7.3)
- [ ] Báo cáo: hiện `message` 400 cho RP-2, RP-3
- [ ] App người chơi: thông báo voucher được tặng (VC-1)
- [ ] (Tùy chọn) PR-1, PR-6, VC-4, RP-7, RP-8, TT-7, TT-8

### 7.5 Kiểm thử nhanh trên FE (sau khi sửa)

1. Người chơi rút 200.000 → tab Yêu cầu rút hiện "Thực nhận 195.000"; bấm "Đã chuyển" không nhập mã → FE chặn; nhập mã → badge giảm, thống kê "Phí rút tiền" +5.000.
2. Đặt sân có voucher, chờ chuyển tiền → banner ví âm không xuất hiện vì Ví Nền Tảng; đối soát không báo lỗi ví hệ thống.
3. Từ chối 1 yêu cầu rút → số "hoàn tiền" ở KPI không tăng.
4. Đổi hoa hồng 5% → 10%, hoàn 50% 1 đơn đã chuyển tiền trước đó → chủ sân bị trừ đúng 50% phần đã nhận theo 5%.
5. Khóa cơ sở đang đẩy tin → bảng Lượt đã bán hiện "Đã gỡ / hoàn tiền" và số tiền đã hoàn.
6. Tạo > 20 voucher → phân trang đủ; voucher đã dùng không có nút Sửa / Xóa.
7. Khiếu nại đơn do mưa → chọn "Bất khả kháng" → khách nhận voucher 5% trong ví.
8. Khiếu nại trận chưa chuyển Admin → gọi phân xử (Postman) nhận 400.
9. Số "chờ xử lý" ở tab Báo cáo bằng số trên badge menu.
