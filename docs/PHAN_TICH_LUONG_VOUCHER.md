# Phân tích luồng Voucher (Mã giảm giá)

> Rà soát trên nhánh `feature/SCRUM-40-Fix-LFG-Cancel-Booking` (commit `d55d1c8`), ngày 26/11/2026.
> Phạm vi: `VoucherService`, `AdminVoucherController`, `WalletController` (phần voucher), `BookingService` (đặt / hủy), `BookingPayoutHelper` (trợ giá, trả voucher), `ReportService` (FORCE_MAJEURE), `AiAssistantService` (đặt sân qua AI).
> Test hiện có: `SEP490_SPORTNEXUS.Tests/VoucherBookingTests.cs` (13 test).
> **Trạng thái (26/11/2026): đã sửa V1–V7.** V6 chọn cách sửa code (dựa vào mức hoàn theo chính sách cho đơn 0đ), không giới hạn % voucher. Migration `20261126100014_VoucherSource`. Test mới trong `VoucherBookingTests.cs` (lớp `VoucherBookingTests` + `VoucherAdminTests`), toàn bộ 2256 test pass. Bàn giao FE: `docs/FE_VOUCHER.md` / `.docx`.
> Còn lại (chưa sửa, rất hiếm): đơn 0đ (voucher 100%) **đã quyết toán** rồi mới có khiếu nại hoàn 100% thì voucher chưa được trả lại (luồng hoàn sau quyết toán dừng sớm vì không có tiền để hoàn).

---

## 1. Tổng quan

### 1.1 Mô hình dữ liệu

Bảng `Vouchers` (`Entities/Finances/Voucher.cs`):

| Cột | Ý nghĩa |
|---|---|
| `Id` | Khóa chính; FE gửi `voucherId` này khi đặt sân |
| `UserId` | Chủ sở hữu (chỉ người này được dùng) |
| `DiscountPercent` | % giảm, 1–100 |
| `Status` | `ACTIVE` / `USED` / `EXPIRED` (chuỗi) |
| `ExpiredDate` | Hạn dùng. `ACTIVE` mà quá hạn **được coi là EXPIRED** (tính lúc đọc, không có job cập nhật DB) |
| `SourceBookingId` | Đơn gây ra việc cấp mã (null = Admin tạo tay) |
| `IsDeleted` | Xóa mềm (Admin xóa) |

Bảng `Bookings` có liên quan:

| Cột | Ý nghĩa |
|---|---|
| `VoucherId` | Voucher đơn đang dùng. **Về `null` khi voucher được trả lại khách** |
| `DiscountAmount` | Số tiền voucher giảm (giữ lại kể cả khi voucher đã trả, để biết khách đã trả ít hơn bao nhiêu) |
| `TotalAmount` | Số khách thực trả (đã trừ voucher) |

Index: `(UserId, Status, ExpiredDate)`.

### 1.2 Nguồn cấp voucher

| Nguồn | % | Hạn | Khi nào | Code |
|---|---|---|---|---|
| Chủ sân hủy đơn | 10% | 30 ngày | `OwnerCancelBookingAsync`, cấp cho **mỗi người đã trả tiền** (host, người góp chia tiền, người tham gia kèo LFG của đơn) | `IssueOwnerCancellationVouchersAsync` |
| Admin phân xử khiếu nại `FORCE_MAJEURE` (thời tiết) | 5% | 30 ngày | Không hoàn tiền, tặng người khiếu nại 1 mã | `ReportService` ~dòng 1407 |
| Admin tạo tay | 1–100% | Admin chọn | `POST /api/v1/admin/vouchers` | `VoucherService.CreateAsync` |

### 1.3 Dòng tiền khi dùng voucher (hệ thống chịu phần giảm)

```
Đặt sân 100.000đ + voucher 20%:
  Khách trả 80.000đ  ──► FrozenBalance của khách                 [BOOKING_HOLD]
  Voucher ACTIVE ──► USED, Booking.VoucherId = voucher, DiscountAmount = 20.000

Hết ca + quá hạn khiếu nại (job quyết toán, hoa hồng 5%):
  80.000đ khách ──► ví chủ sân (76.000 sau phí)                   [BOOKING_EARNING]
  Ví Nền Tảng ──► ví chủ sân 19.000đ (20.000 - 5%)                [SYSTEM_SUBSIDY: VOUCHER_SUBSIDY_OUT / VOUCHER_SUBSIDY]
  => Chủ sân nhận đủ 95.000đ như đơn không voucher

Voucher được trả lại khách (hủy có hoàn / hoàn hết):
  Booking.VoucherId = null; voucher USED ──► ACTIVE (còn hạn) / EXPIRED (hết hạn)
  Chủ sân bị trừ lại tiền bù (nếu đã nhận)                        [SYSTEM_SUBSIDY: VOUCHER_SUBSIDY_CLAWBACK / VOUCHER_SUBSIDY_RETURN]
```

Thống kê: `RevenueStats` trừ tiền trợ giá (SYSTEM_SUBSIDY) khi tính doanh thu thực thu (`NetRevenue`) của Admin.

### 1.4 Endpoint

| Method | Route | Role | Mô tả |
|---|---|---|---|
| GET | `/api/v1/wallet/vouchers?status=` | User đăng nhập | Ví voucher của tôi. `status`: `ACTIVE`/`USED`/`EXPIRED`/bỏ trống. Mới nhất trước |
| POST | `/api/v1/bookings` | User | Body có `voucherId` (optional) |
| POST | `/api/v1/ai/messages/{messageId}/book` | User | `AiConfirmBookingRequest.voucherId`, đi qua đúng luồng đặt sân chuẩn |
| GET | `/api/v1/bookings/{id}/cancel-preview` | Host | Trả `voucherWillBeReturned` |
| POST | `/api/v1/bookings/{id}/cancel` | Host | Trả `voucherReturned` |
| POST | `/api/v1/bookings/owner/{id}/cancel` | Owner | Trả `vouchersIssued` |
| GET | `/api/v1/admin/vouchers?status=` | Admin | Danh sách tất cả voucher |
| GET | `/api/v1/admin/vouchers/{id}` | Admin | Chi tiết |
| POST | `/api/v1/admin/vouchers` | Admin | Tạo `{ userId, discountPercent, status, expiredDate }` |
| PUT | `/api/v1/admin/vouchers/{id}` | Admin | Sửa `{ discountPercent, status, expiredDate }` |
| DELETE | `/api/v1/admin/vouchers/{id}` | Admin | Xóa mềm |

---

## 2. Luồng chi tiết

### 2.1 Áp voucher khi đặt sân (`CreateBookingAsync`)

Thứ tự kiểm tra (trong 1 transaction, sau khi đã khóa ca `FOR UPDATE`):

1. Gộp ca liền nhau → nếu có `voucherId` mà tạo ra **≠ 1 đơn** → 400.
2. Tính giá từ DB (gói định kỳ giảm `RecurringDiscountPercent` trước).
3. Có bạn góp tiền (chia tiền) + voucher → 400.
4. `ValidateAndUseVoucherAsync`: bắt buộc đang trong transaction; khóa dòng voucher `SELECT ... FOR UPDATE`; kiểm tra tồn tại / chưa xóa → đúng chủ → `Status == ACTIVE` → `ExpiredDate > now`; đánh dấu `USED` (chưa SaveChanges).
5. `voucherDiscount = round(giá * % / 100)`, không vượt giá; trừ vào `TotalAmount`.
6. Kiểm tra số dư theo số tiền **sau** giảm → giữ tiền → SaveChanges + Commit. Bất kỳ lỗi nào sau bước 4 đều rollback nên voucher vẫn `ACTIVE`.

Response 201 có: `voucherId`, `voucherDiscountAmount`, `recurringDiscountAmount`, `discountAmount` (tổng giảm), `originalAmount`, `totalAmount`. Message: *"Đặt sân thành công! Đã thanh toán X Điểm. Đã áp dụng voucher, tiết kiệm Y Điểm."*

### 2.2 Quyết toán (hết ca)

`BookingPayoutHelper.SettleAsync` → `SyncOwnerAsync`: chủ sân nhận `(đã trả + tiền bù - đã hoàn) - phí`; phần tiền bù (đã trừ phí) do Ví Nền Tảng chi qua `SYSTEM_SUBSIDY`. Voucher giữ `USED`.

### 2.3 Hủy đơn / hoàn tiền: khi nào trả voucher?

| Ai hủy / hoàn | Mức hoàn | Voucher | Tiền bù chủ sân |
|---|---|---|---|
| Khách hủy ≥ 7 ngày | 100% | Trả lại (ACTIVE/EXPIRED) | Không có |
| Khách hủy 3–7 ngày / 48h–3 ngày | 80% / 50% | **Trả lại** (vì có hoàn > 0) | Không có; chủ sân chỉ giữ phí hủy trên số khách thực trả |
| Khách hủy < 48h | 0% | **Giữ USED** | Chủ sân nhận phí hủy **gồm cả tiền bù** (VD 95.000đ) |
| Chủ sân hủy | 100% | Trả lại + cấp thêm mã 10% | Không có |
| Admin hủy đơn (`RefundPercentage` bất kỳ > 0) | x% | Trả lại | Không có |
| Khiếu nại hoàn một phần (sau quyết toán) | x% < 100% | **Giữ USED** (`releaseVoucher: false`) | Chủ sân giữ tiền bù |
| Khiếu nại hoàn hết | 100% | Trả lại | Thu hồi về Ví Nền Tảng |
| FORCE_MAJEURE | 0% | Giữ USED; tặng thêm mã 5% | Chủ sân giữ đủ |

Logic: `ReleaseVoucherIfReturnedAsync` trả voucher khi `RefundedAmount >= PaidAmount` (hoàn hết) **hoặc** (`releaseVoucher = true` và có hoàn > 0). Voucher trả về đã quá hạn thì thành `EXPIRED`, không về `ACTIVE`.

### 2.4 Xem ví voucher (`GetMyVouchersAsync`)

- `status=ACTIVE` → chỉ trả mã `ACTIVE` **còn hạn**.
- `status=EXPIRED` → `EXPIRED` + `ACTIVE` đã quá hạn.
- Trường `status` trong response đã được quy đổi (ACTIVE quá hạn → `EXPIRED`).
- Rỗng → 200, `data: []`, message *"Bạn chưa có mã giảm giá nào"*.

---

## 3. Happy case (đã có)

| # | Case | Kết quả | Test |
|---|---|---|---|
| H1 | Đặt 1 ca, voucher ACTIVE còn hạn của chính mình | 201; trả giá sau giảm; voucher USED; `DiscountAmount` lưu | `CreateBookingAsync_voucher_01` |
| H2 | Đặt nhiều ca **liền nhau cùng sân** (gộp thành 1 đơn) + voucher | 201, giảm trên tổng giá đơn gộp | (chưa có test riêng) |
| H3 | Đặt qua AI (`POST /ai/messages/{id}/book`) + voucher | Như H1 (dùng chung `CreateBookingAsync`) | (chưa có test riêng) |
| H4 | Hết ca → quyết toán | Chủ sân nhận đủ như không voucher, Ví Nền Tảng bù | `SettleDueAsync_voucherSubsidy` |
| H5 | Khách hủy sớm, hoàn tiền | Voucher về ACTIVE, đơn bỏ liên kết voucher | `CancelBookingAsync_voucherReleased` |
| H6 | Khách hủy khi voucher đã quá hạn | Voucher về EXPIRED | `CancelBookingAsync_voucherExpired` |
| H7 | Khách hủy < 48h | Không hoàn, voucher vẫn USED, chủ sân nhận cả tiền bù | `CancelBookingAsync_lateKeepsVoucherUsed` |
| H8 | Chủ sân hủy | Hoàn 100%, voucher cũ ACTIVE + mã đền bù 10% | `OwnerCancelBookingAsync_voucherReleased` |
| H9 | Chủ sân hủy đơn chia tiền / đơn kèo LFG | Mỗi người đã trả nhận 1 mã 10% + thông báo realtime | (logic có, chưa test riêng voucher) |
| H10 | Admin hủy 50% | Hoàn 50%, voucher ACTIVE, chủ sân không có tiền bù | `AdminCancelBookingAsync_voucherReleased` |
| H11 | Khiếu nại hoàn một phần sau quyết toán | Voucher vẫn USED, chủ sân giữ tiền bù | `RefundAfterSettlement_partialKeepsSubsidy` |
| H12 | Khiếu nại hoàn hết sau quyết toán | Voucher ACTIVE, tiền bù trả về Ví Nền Tảng | `RefundAfterSettlement_fullReturnsVoucher` |
| H13 | FORCE_MAJEURE | Tặng mã 5% 30 ngày + thông báo | (có trong ReviewReportTests) |
| H14 | Xem ví voucher theo trạng thái | Lọc đúng, ACTIVE quá hạn hiển thị EXPIRED | (chưa có test riêng) |
| H15 | Admin CRUD voucher | 200/201, xóa mềm | (chưa có test riêng) |

## 4. Unhappy case (đã chặn)

| # | Case | Kết quả | Message |
|---|---|---|---|
| U1 | Voucher của người khác | 400, không trừ ví, voucher giữ ACTIVE | *Voucher không thuộc quyền sở hữu của bạn* |
| U2 | Voucher hết hạn | 400 | *Voucher đã hết hạn* |
| U3 | Voucher USED / EXPIRED | 400 | *Voucher không còn khả dụng* |
| U4 | Voucher không tồn tại / đã bị Admin xóa | 400 | *Không tìm thấy voucher* |
| U5 | Voucher + chia tiền | 400, voucher giữ ACTIVE | *Hiện tại voucher không hỗ trợ đơn đặt sân chia tiền.* |
| U6 | Voucher + nhiều đơn (ca rời, nhiều sân, **gói định kỳ**) | 400 | *Voucher chỉ được sử dụng khi đặt một đơn sân duy nhất.* |
| U7 | 2 request cùng dùng 1 voucher đồng thời | Request sau đợi khóa `FOR UPDATE`, thấy USED → 400 (U3) | |
| U8 | Đủ điều kiện voucher nhưng thiếu số dư / ca đã có người đặt… | 400, rollback, voucher giữ ACTIVE | |
| U9 | `GET /wallet/vouchers?status=abc` | 400 | *status chỉ nhận: ACTIVE, USED, EXPIRED* |
| U10 | Admin tạo: `userId` rỗng / % ngoài 1–100 / status sai / `expiredDate` quá khứ / user không tồn tại | 400 / 404 | |
| U11 | Admin sửa/xóa/xem voucher không tồn tại | 404 | *Không tìm thấy voucher* |
| U12 | Không phải Admin gọi `/admin/vouchers` | 403 | |
| U13 | Kèo LFG: tạo kèo không nhận voucher (LfgService gọi đặt sân không truyền `voucherId`) | Không áp dụng | |

---

## 5. Vấn đề phát hiện & đề xuất sửa

Mức độ: 🔴 cao (sai tiền / lạm dụng được), 🟠 trung bình (sai nghiệp vụ / thiếu dữ liệu cho FE), 🟡 thấp.

### 🔴 V1. Admin sửa voucher đang gắn với đơn → khách dùng lại được nhiều lần

- **Hiện tại:** `UpdateAsync` cho đổi `Status` tùy ý. Admin đổi 1 voucher `USED` (đang gắn đơn A) về `ACTIVE` → khách dùng tiếp cho đơn B (2 đơn cùng `VoucherId`, Ví Nền Tảng bù 2 lần). Sau đó khách hủy đơn A → `ReleaseBookingVoucherAsync` thấy `USED` (của đơn B) lại đưa về `ACTIVE` trong khi đơn B vẫn giữ voucher → dùng tiếp lần 3.
- **Đề xuất:** trong `UpdateAsync` (và `DeleteAsync`), nếu voucher đang gắn với đơn chưa hủy (`Bookings.Any(b => b.VoucherId == id && b.Status != CANCELLED)`) thì trả 400 *"Voucher đang được dùng cho đơn đặt sân, không thể sửa"*. Đồng thời không cho Admin set `USED` bằng tay (chỉ `ACTIVE` / `EXPIRED`) ở cả Create và Update.
- **FE (Admin):** disable nút Sửa/Xóa khi voucher `USED` (hoặc khi có `usedBookingId`, xem V3); bỏ lựa chọn `USED` trong dropdown status; hiển thị message 400.

### 🟠 V2. Admin không thu hồi (cho hết hạn) được voucher

- **Hiện tại:** `UpdateAsync` luôn bắt `expiredDate` ở tương lai, kể cả khi Admin chọn `status = EXPIRED` → muốn thu hồi phải xóa hẳn.
- **Đề xuất:** chỉ kiểm tra `expiredDate > now` khi `status = ACTIVE`.
- **FE (Admin):** khi chọn EXPIRED cho phép để nguyên / bỏ trống ngày hạn (gửi ngày cũ).

### 🟠 V3. Danh sách voucher Admin lệch với phía User và thiếu thông tin

- **Hiện tại:** `GET /admin/vouchers?status=ACTIVE` vẫn trả voucher ACTIVE đã quá hạn (lọc thô theo cột), còn phía user quy đổi thành EXPIRED → 2 màn hình hiển thị khác nhau. Response chỉ có `userId` (FE Admin phải gọi thêm để lấy tên), không phân trang, không biết voucher đã dùng cho đơn nào.
- **Đề xuất:** dùng chung logic lọc/quy đổi trạng thái của `GetMyVouchersAsync`; thêm `userName`, `userEmail`, `usedBookingId` (đơn đang giữ voucher, lấy từ `Bookings.VoucherId`), và `page`/`pageSize`.
- **FE (Admin):** hiển thị tên/email chủ voucher, link tới đơn đã dùng; dùng phân trang theo `page`/`pageSize`/`totalCount` mới. Nếu FE đang tự gọi API user để lấy tên thì có thể bỏ.

### 🟠 V4. Không phân biệt được nguồn cấp voucher

- **Hiện tại:** mã đền bù chủ sân hủy (10%) và mã bất khả kháng (5%) đều có `SourceBookingId`; comment của entity còn ghi "đơn bị chủ sân hủy". FE không biết hiển thị "Đền bù do chủ sân hủy" hay "Bù đắp do thời tiết" hay "Quà tặng từ Admin".
- **Đề xuất:** thêm cột `Source` (`OWNER_CANCEL` / `FORCE_MAJEURE` / `ADMIN`) + migration; dữ liệu cũ: `SourceBookingId == null` → `ADMIN`, `DiscountPercent == 5` → `FORCE_MAJEURE`, còn lại → `OWNER_CANCEL`. Trả `source` trong `VoucherResponse` và `AdminVoucherResponse`.
- **FE (User + Admin):** hiển thị nhãn nguồn theo `source`; không suy đoán theo `sourceBookingId` nữa.

### 🟠 V5. Chi tiết đơn không cho biết có dùng voucher

- **Hiện tại:** `BookingDetailResponse` có `originalAmount`, `discountType` nhưng **không** có `voucherId` / số tiền voucher giảm. FE chỉ thấy `originalAmount - totalAmount` (lẫn cả giảm gói định kỳ), và không biết voucher đã được trả lại hay chưa.
- **Đề xuất:** thêm `voucherDiscountAmount` (= `DiscountAmount`), `voucherId`, `voucherReturned` (= `DiscountAmount > 0 && VoucherId == null`) vào chi tiết đơn (user, owner, admin).
- **FE:** trong chi tiết đơn hiển thị dòng "Voucher giảm: -Y Điểm"; nếu `voucherReturned` thì ghi chú "Voucher đã được trả lại ví". Chủ sân: ghi chú "Phần giảm do hệ thống bù".

### 🟡 V6. Voucher 100%: khách hủy sát giờ vẫn được trả voucher, chủ sân mất trắng

- **Hiện tại:** đơn giá 0đ (voucher 100% do Admin tạo) → `PaidAmount = 0` nên `RefundedAmount >= PaidAmount` luôn đúng → hủy < 48h vẫn trả voucher, chủ sân không nhận phí hủy (khác H7). Chỉ xảy ra với voucher Admin tạo 100%.
- **Đề xuất:** đơn giản nhất là giới hạn `DiscountPercent` Admin tạo tối đa (VD 1–50%); hoặc ở `ReleaseVoucherIfReturnedAsync` chỉ coi là "hoàn hết" khi `PaidAmount > 0`.
- **FE (Admin):** nếu chốt giới hạn %, đổi validate ô `discountPercent` cho khớp.

### 🟡 V7. Nhỏ, không ảnh hưởng FE

- Thông báo cho host khi **chủ sân hủy** chỉ ghi "hoàn 100%", không nói voucher cũ đã được trả lại (message API của khách hủy thì có). Đề xuất thêm câu *"Voucher đã được trả lại vào ví voucher của bạn."* khi đơn có voucher.
- Nhánh message gói định kỳ có đoạn "Voucher giảm thêm…" là code chết (gói ≥ 4 đơn nên luôn bị chặn ở U6). Chỉ ghi nhận, không cần xóa.
- Không có job đổi `ACTIVE` quá hạn → `EXPIRED` trong DB; hiện mọi chỗ đọc đều tự quy đổi nên chưa cần (trừ V3).
- Chính sách B8.4 (`booking-flow-review.md`): hủy hoàn 50%/80% vẫn trả voucher. Đây là chính sách đã chốt giữ nguyên; FE dùng `voucherWillBeReturned` để báo trước.

---

## 6. Ảnh hưởng FE

### 6.1 Việc FE cần làm với BE hiện tại (chưa sửa gì)

1. **Ví voucher** (`GET /api/v1/wallet/vouchers`): tab ACTIVE / USED / EXPIRED; hiển thị `discountPercent`, `expiredDate` (đếm ngược), tin vào trường `status` BE trả (đã quy đổi hết hạn).
2. **Màn đặt sân:**
   - Chỉ cho chọn voucher khi: không chia tiền, không đặt gói định kỳ, các ca chọn là ca **liền nhau trên 1 sân con** (thành 1 đơn). Tạo kèo LFG: ẩn chọn voucher.
   - Danh sách chọn: gọi `?status=ACTIVE`.
   - Giá dự kiến: `round(giá sau giảm gói * % / 100)`; số cuối cùng lấy từ response (`voucherDiscountAmount`, `totalAmount`).
   - Hiện message 400 của BE nguyên văn (U1–U6).
3. **Đặt qua AI:** truyền `voucherId` trong `POST /api/v1/ai/messages/{messageId}/book`, cùng quy tắc trên.
4. **Hủy đơn (khách):** dùng `voucherWillBeReturned` ở cancel-preview để báo trước; `voucherReturned` ở kết quả để báo sau; refetch ví voucher.
5. **Chủ sân hủy:** hiển thị `vouchersIssued` ("Hệ thống đã cấp mã 10% cho N khách").
6. **Ví tiền:** các giao dịch `SYSTEM_SUBSIDY` đã có text hiển thị sẵn từ BE (`WalletTransactionDisplay`).
7. **Admin:** CRUD voucher theo endpoint mục 1.4.

### 6.2 Việc FE cần làm sau khi BE sửa (theo từng đề xuất)

| Đề xuất | Đổi API? | FE cần làm |
|---|---|---|
| V1 | Thêm lỗi 400 khi sửa/xóa voucher đang dùng; bỏ status `USED` khi tạo/sửa | Admin: disable Sửa/Xóa voucher USED; bỏ `USED` khỏi dropdown; hiện message lỗi |
| V2 | Nới validate `expiredDate` khi `EXPIRED` | Admin: cho thu hồi voucher bằng chọn EXPIRED |
| V3 | **Breaking nhẹ:** list Admin thêm phân trang + trường mới; `status` được quy đổi như phía user | Admin: dùng `page/pageSize`, đọc dữ liệu theo dạng phân trang mới, hiển thị `userName/userEmail/usedBookingId` |
| V4 | Thêm trường `source` | User + Admin: hiển thị nhãn nguồn voucher |
| V5 | Thêm `voucherId`, `voucherDiscountAmount`, `voucherReturned` vào chi tiết đơn | Chi tiết đơn (user/owner/admin): hiển thị dòng giảm giá voucher và trạng thái trả voucher |
| V6 | Có thể giới hạn `discountPercent` | Admin: cập nhật validate form |
| V7 | Không | Không |

---

## 7. Đề xuất thứ tự làm

1. V1 (chặn lạm dụng tiền) + V2: chỉ sửa `VoucherService`, thêm test vào `VoucherBookingTests`.
2. V5 (FE cần nhất để hiển thị đơn).
3. V3, V4 (V4 cần migration).
4. V6, V7 nếu nhóm chốt nghiệp vụ.
