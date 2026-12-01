# Phân tích luồng Kinh doanh của Chủ sân

> Rà soát trên nhánh `feature/SCRUM-40-Fix-LFG-Cancel-Booking` (commit `d55d1c8`), ngày 26/11/2026.
> **Cập nhật 26/11/2026: BE đã sửa** (không migration). Việc FE cần làm: `docs/FE_KINH_DOANH_CHU_SAN.md`. Test: `SEP490_SPORTNEXUS.Tests/OwnerBusinessFixTests.cs`.
>
> | Nhóm | Đã sửa | Ghi chú |
> |---|---|---|
> | Khiếu nại | K1, K2, K3, K4, K5, K6 | K1: đơn đã xử lý trả 409 |
> | Giải đấu | T1, T2, T3, T4, T5 (sửa chữ), T6, T8 (sàn 50%), T9 | T7 = D1, T10 = P1/P2 |
> | Doanh thu | D1, D2, D3, D4, S1 | `totalRevenue` dashboard đổi cách tính (cộng bù voucher, trừ hoàn khiếu nại) |
> | Quảng bá | P1 (hoàn theo thời gian chưa dùng), P2, P4, P5 | P3: nhãn đã có sẵn |
> | Đánh giá | R1, R2, R3 (chỉ thông báo, không thêm `updatedAt` vì cần migration), R4 (xóa 2 lần thì không đánh giá lại, không dùng thời gian chờ) | |
> | Rút tiền | W1, W3 (cảnh báo + thông báo, không chặn), W4 | W2 được giải quyết qua K2 |
> | Shop | B1–B10 đã sửa ở commit `fac4e55` trước đó (B5 đã chặn sẵn ở đóng cơ sở) | |
>
> Phần dưới là hiện trạng **trước khi sửa**, giữ lại để đối chiếu.
> Phạm vi: Quảng bá (đẩy tin), Shop tại sân, Đánh giá, Khiếu nại, Doanh thu, Rút tiền, Giải đấu (góc nhìn chủ sân: tổ chức giải tại sân mình và cho người ngoài thuê sân làm giải).
> Tài liệu giải đấu liên quan: `TOURNAMENT_API.md`, `FE_GIU_CA_TIEN_THUE_GIAI.md`, `FE_CHANGES_TOURNAMENT_1_TANG.md`, `FE_CHON_CA_GIAI_DAU.md`. Lưu ý: mục 2 của `PHAN_TICH_LFG_TOURNAMENT_AI.md` (19/11) đã **cũ** ở các điểm "giải tổng + bảng con", "giải chủ sân được duyệt ngay", "BTC người ngoài tự đặt sân như khách".

Mức độ: 🔴 cao (sai tiền / lạm dụng được), 🟠 trung bình (sai nghiệp vụ / thiếu dữ liệu cho FE), 🟡 thấp.

---

## 1. Quảng bá (Gói đẩy tin)

**Code:** `PromotionController` (`/api/v1/promotions`), `AdminPromotionController` (`/api/v1/admin/promotions`), `PromotionService`.

### 1.1 Luồng
1. Admin tạo gói: `name`, `targetType` (`FACILITY` | `TOURNAMENT`), `durationDays` (1–365), `price` (>0, ≤100tr).
2. Chủ sân `GET /promotions/packages?targetType=` → `POST /promotions { packageId, targetId }`.
3. Kiểm tra: gói còn bán; mục tiêu là của mình; cơ sở đã duyệt + không khóa; giải chưa FINISHED/CANCELLED.
4. Trong transaction, khóa ví `FOR UPDATE` → đủ số dư → trừ `Balance`, ghi giao dịch `PAYOUT / PROMOTION`. Đang có lượt chạy thì **nối thời hạn** sau lượt hiện tại.
5. Hiệu lực: `FacilityService` và `TournamentService` đưa cơ sở/giải có lượt đang chạy lên đầu và trả `isPromoted`.
6. Admin gợi ý mua gói (`RecommendAsync`) → thông báo `PROMOTION_RECOMMENDATION` → chủ sân mở `GET /promotions/recommendations/{id}` để vào màn mua đã chọn sẵn.
7. `GET /promotions/mine?activeOnly=` xem lượt đã mua: `status` = `SCHEDULED` / `ACTIVE` / `EXPIRED`.

### 1.2 Happy case
| # | Case | Kết quả |
|---|---|---|
| H1 | Mua gói FACILITY cho cơ sở đã duyệt, đủ tiền | 201, trừ ví, cơ sở `isPromoted = true` |
| H2 | Mua gói TOURNAMENT cho giải đang mở | 201, giải lên đầu danh sách |
| H3 | Mua tiếp khi đang chạy | Lượt mới `SCHEDULED`, bắt đầu khi lượt cũ hết |
| H4 | Mở gợi ý của Admin | 200, có gói + cơ sở; gói ngừng bán thì message báo chọn gói khác |
| H5 | Admin sửa/xóa gói | Lượt đã mua giữ giá và hạn cũ |

### 1.3 Unhappy case đã chặn
| # | Case | Kết quả |
|---|---|---|
| U1 | Thiếu `packageId`/`targetId` | 400 |
| U2 | Gói không tồn tại / ngừng bán | 404 |
| U3 | Cơ sở/giải của người khác | 403 |
| U4 | Cơ sở chưa duyệt / bị khóa | 400 |
| U5 | Giải đã kết thúc / bị hủy | 400 |
| U6 | Số dư không đủ | 400, rollback |
| U7 | `targetType` sai ở `GET packages` | 400 |
| U8 | Mở gợi ý của chủ sân khác | 404 |

### 1.4 Vấn đề & đề xuất
| # | Mức | Vấn đề | Đề xuất BE | FE cần làm |
|---|---|---|---|---|
| P1 | 🟠 | Giải bị **hủy** hoặc cơ sở bị **khóa/xóa** khi lượt đẩy tin còn hạn: tiền không được hoàn, lượt vẫn "ACTIVE" trong `mine` | Khi hủy giải / khóa / xóa cơ sở: hoàn phần ngày chưa dùng (theo tỷ lệ) về ví (`REFUND / PROMOTION_REFUND`) và kết thúc lượt (`EndAt = now`). Tối thiểu: `ToResponse` trả `status = CANCELLED` khi mục tiêu không còn hợp lệ | Hiển thị trạng thái `CANCELLED` + số tiền hoàn trong "Lượt đẩy tin của tôi" |
| P2 | 🟠 | Đẩy tin giải chỉ chặn FINISHED/CANCELLED: mua được cho giải **chưa được duyệt / bị từ chối**, và không kiểm tra cơ sở của giải có bị khóa | Chỉ cho mua khi giải đã được duyệt và đang mở / chưa kết thúc; cơ sở của giải phải `Approved && !IsLocked` | Ẩn nút "Đẩy tin" với giải chưa duyệt; hiện message 400 |
| P3 | 🟡 | Giao dịch mua gói dùng `Type = PAYOUT`, cùng kiểu với tiền chủ sân bị trừ lại (clawback), dễ đọc nhầm ở lịch sử ví | Giữ type (để không vỡ thống kê), nhưng đảm bảo `WalletTransactionDisplay` có nhãn riêng "Mua gói đẩy tin" | Lịch sử ví dùng nhãn hiển thị BE trả về |
| P4 | 🟡 | Admin `GET /admin/promotions?targetType=abc` trả rỗng thay vì 400 | Validate giống `GET packages` | Không |
| P5 | 🟡 | `PromotionResponse` không cho biết mục tiêu còn hiển thị hay không | Thêm `targetStatus` (cơ sở bị khóa / giải bị hủy) | Hiện cảnh báo bên cạnh lượt đẩy tin |

---

## 2. Shop tại sân

Đã có tài liệu chi tiết riêng: **[`docs/FE_PRO_SHOP.md`](FE_PRO_SHOP.md)** (API, luồng, 11 happy case, 16 unhappy case, 11 lỗi B1–B11, việc FE F1–F6 và sau khi BE sửa). Tóm tắt:

- Shop **không qua ví**: khách đặt trước (giữ tồn kho), nhận + trả tiền tại quầy. `PENDING → READY → PICKED_UP`, hủy được khi chưa giao (trả tồn kho).
- Lỗi cần sửa trước: **B1+B3** (hủy/đổi trạng thái không chống tranh chấp → cộng tồn kho 2 lần; không cùng transaction), **B2** (trừ tồn kho xong lỗi lưu đơn → mất tồn kho), **B4** (đặt được hàng ở cơ sở bị khóa/chưa duyệt), B5 (xóa cơ sở → đơn treo), B6 (sửa sản phẩm ghi đè tồn kho).
- Bổ sung từ rà soát này:

| # | Mức | Vấn đề | Đề xuất | FE |
|---|---|---|---|---|
| S1 | 🟠 | Shop **không có số liệu doanh thu** nào: Dashboard chủ sân không tính đơn `PICKED_UP` | Thêm vào `GET /owner/dashboard`: `shopRevenue` (tổng `TotalAmount` đơn `PICKED_UP` trong kỳ, tính theo `UpdatedAt`), `shopOrders`; ghi rõ là tiền mặt tại quầy, không qua ví | Thêm thẻ "Doanh thu Shop (tại quầy)" trên dashboard, tách khỏi doanh thu đặt sân |

---

## 3. Đánh giá (Review cơ sở)

**Code:** `FacilityReviewController` (người chơi), `OwnerFacilityReviewController` (`/api/v1/owner/facility-reviews`), `AdminFacilityReviewController`, các service tương ứng.

### 3.1 Luồng
- **Người chơi:** `GET eligibility/{facilityId}` → điều kiện: cơ sở tồn tại, không phải chủ sân, chưa có review còn hiệu lực, **đã từng check-in** tại cơ sở (đặt sân / LFG / giải). `POST` (1–5 sao, comment ≤1000) → báo chủ sân "Sân của bạn có đánh giá mới". Sửa/xóa (xóa mềm, xóa xong được đánh giá lại).
- **Chủ sân:** `GET` danh sách (lọc cơ sở, số sao, đã/chưa phản hồi, phân trang ≤50); `GET statistics` (tổng, trung bình, tỷ lệ phản hồi, 30 ngày gần nhất, phân bố sao theo cơ sở); `POST/PUT/DELETE {reviewId}/reply` (≤1000 ký tự, 1 phản hồi / review).
- **Admin:** ẩn / hiện review có lý do (báo người viết). Review ẩn không tính vào thống kê và không hiện cho chủ sân.

### 3.2 Happy case
| # | Case | Kết quả |
|---|---|---|
| H1 | Người đã check-in đánh giá | 201, chủ sân nhận thông báo |
| H2 | Chủ sân phản hồi | 201; sửa 200; xóa 200 |
| H3 | Chủ sân lọc "chưa phản hồi" | Đúng danh sách |
| H4 | Thống kê có cả cơ sở chưa có review | Cơ sở đó có `totalReviews = 0` |
| H5 | Admin ẩn review | Biến mất khỏi danh sách/thống kê chủ sân, người viết được báo |

### 3.3 Unhappy case đã chặn
| # | Case | Kết quả |
|---|---|---|
| U1 | Chủ sân tự đánh giá cơ sở mình | 403 |
| U2 | Chưa từng check-in | 403 |
| U3 | Đánh giá lần 2 | 409 + `existingReviewId` |
| U4 | Sao ngoài 1–5 / comment >1000 | 400 |
| U5 | Chủ sân phản hồi review cơ sở khác | 403 |
| U6 | Phản hồi lần 2 bằng POST | 409 |
| U7 | Sửa/xóa phản hồi khi chưa có | 404 |
| U8 | Phản hồi rỗng / >1000 | 400 |
| U9 | Lọc sao ngoài 1–5 / cơ sở của người khác | 400 / 403 |

### 3.4 Vấn đề & đề xuất
| # | Mức | Vấn đề | Đề xuất BE | FE cần làm |
|---|---|---|---|---|
| R1 | 🟠 | Chủ sân **không có cách báo cáo review sai sự thật / xúc phạm**: `ReportTargetType` không có loại review, chỉ Admin tự ẩn | Thêm `TargetType = FACILITY_REVIEW` vào `CreateReportAsync` (`TargetObjectId` = reviewId; chỉ chủ của cơ sở đó được báo; chặn trùng đơn mở). Admin `RESOLVE_NO_REFUND` → ẩn review | Nút "Báo cáo đánh giá" ở màn quản lý review của chủ sân → form lý do + mô tả, gọi `POST /reports` |
| R2 | 🟠 | Người viết **không được báo** khi chủ sân phản hồi | `ReplyAsync` gửi thông báo cho `review.UserId` (`ReferenceType = FACILITY_REVIEW`) | Bấm thông báo mở chi tiết review |
| R3 | 🟡 | Người chơi sửa số sao/nội dung **sau khi chủ sân đã phản hồi**: phản hồi cũ treo dưới nội dung mới, chủ sân không được báo | Khi sửa review đã có phản hồi: báo chủ sân "Khách đã sửa đánh giá"; thêm `updatedAt` vào response | Hiển thị "đã chỉnh sửa" + thời gian |
| R4 | 🟡 | Xóa rồi đánh giá lại không giới hạn → spam thông báo / thao túng sao | Giới hạn: sau khi xóa phải chờ X ngày mới đánh giá lại (hoặc chỉ khôi phục review cũ) | Hiện message 400 |

---

## 4. Khiếu nại

**Code:** `ReportController` (`/api/v1/reports`), `ReportService`, job `SuspendOverdueFacilitiesAsync`, `BookingSettlementService.SettleDueAsync`, `BookingPayoutHelper`.

### 4.1 Luồng (phần liên quan chủ sân)
1. Người chơi `POST /reports` loại `BOOKING` (host/người tham gia, trong hạn **24h sau khi hết ca** — `Wallet:BookingSettlementHoldHours`) hoặc `FACILITY`. Chủ sân nhận thông báo.
2. Trong lúc đơn có khiếu nại mở (`PENDING` / `OWNER_RESPONDED`), **job quyết toán không chuyển tiền đơn cho chủ sân**.
3. Chủ sân: `GET /reports/owner` (lọc), `GET /reports/owner/{id}`, rồi:
   - `POST owner/{id}/respond` — giải trình + ảnh → `OWNER_RESPONDED`, báo người khiếu nại; hoặc
   - `POST owner/{id}/accept-refund` — tự hoàn x% (mặc định = % khách yêu cầu) → `RESOLVED_REFUNDED`, đơn `CANCELLED`, có thể khóa ca bảo trì.
4. Quá **48h** chủ sân không phản hồi → job tạm ngưng cơ sở (`IsSuspended`): chặn đặt sân mới + **chặn chủ sân rút tiền**; chỉ Admin được đóng đơn đó.
5. Admin `POST admin/{id}/resolve`: `REFUND` (x%), `RESOLVE_NO_REFUND`, `REJECT`, `FORCE_MAJEURE` (chủ sân giữ tiền, khách nhận voucher 5%). Xử lý xong mà không còn đơn lỡ hạn → gỡ tạm ngưng, báo chủ sân.
6. Hoàn tiền: tiền còn giữ thì hoàn từ tiền giữ; tiền đã về ví chủ sân thì **trừ lại ví chủ sân** (ví có thể âm; ví âm không rút tiền được).

### 4.2 Happy case
| # | Case | Kết quả |
|---|---|---|
| H1 | Khách khiếu nại trong 24h | 201, chủ sân được báo, tiền đơn bị giữ lại |
| H2 | Chủ sân giải trình | `OWNER_RESPONDED`, khách được báo; sửa giải trình được khi đơn còn mở |
| H3 | Chủ sân tự đồng ý hoàn 50% | Khách nhận 50%, chủ sân nhận phần còn lại (trừ phí), đơn đóng |
| H4 | Admin REFUND / REJECT / FORCE_MAJEURE | Tiền chạy đúng, chủ sân được báo |
| H5 | Quá 48h không phản hồi | Cơ sở tạm ngưng, chủ sân được báo; Admin xử lý xong thì gỡ |

### 4.3 Unhappy case đã chặn
| # | Case | Kết quả |
|---|---|---|
| U1 | Khiếu nại đơn không tham gia | 403 |
| U2 | Quá hạn 24h sau ca | 400 |
| U3 | Trùng đơn khiếu nại đang mở | 400 |
| U4 | Chủ sân thao tác khiếu nại cơ sở khác | 403 |
| U5 | Giải trình rỗng / đơn đã đóng | 400 |
| U6 | Accept-refund cho khiếu nại không phải BOOKING / % ngoài 1–100 | 400 |
| U7 | Accept-refund khi cơ sở đang tạm ngưng vì chính đơn này | 400 (chỉ Admin xử lý) |
| U8 | Rút tiền khi có cơ sở tạm ngưng / ví âm | 400 |

### 4.4 Vấn đề & đề xuất
| # | Mức | Vấn đề | Đề xuất BE | FE cần làm |
|---|---|---|---|---|
| K1 | 🔴 | **Chủ sân accept-refund và Admin resolve cùng lúc → hoàn tiền 2 lần.** Cả 2 request đọc đơn `PENDING` và `booking.RefundedAmount` cũ trước khi khóa ví; không khóa dòng `SystemReports` | Đầu `OwnerAcceptRefundAsync` và `AdminResolveReportAsync`: `SELECT ... FROM "SystemReports" WHERE "Id" = … FOR UPDATE` rồi reload (giống `WithdrawalService.LockAsync`), khóa luôn dòng `Bookings` trước khi tính tiền. Đơn đã đóng → **409** | Nhận 409 → báo "Khiếu nại vừa được xử lý" và tải lại chi tiết; khóa nút trong lúc gọi API |
| K2 | 🔴 | **Đơn đã hủy khiếu nại được vô thời hạn**: điều kiện hạn 24h bỏ qua đơn `CANCELLED`. Khách hủy sát giờ (0% hoàn, chủ sân đã nhận phí hủy) có thể khiếu nại sau nhiều tuần → trừ lại ví chủ sân | Áp hạn cho đơn hủy: tính từ lúc hủy (`BookingCancellations.CreatedAt`) + 24h, hoặc từ giờ kết thúc ca, lấy mốc muộn hơn | Ẩn nút "Khiếu nại" với đơn hủy đã quá hạn; hiện message 400 |
| K3 | 🟠 | Hoàn một phần cho đơn **đã chơi** vẫn đặt `Booking.Status = CANCELLED` → dashboard chủ sân tính đơn đó là "đơn hủy" và tiền giữ lại là "phí hủy"; lịch sử đơn của khách hiện "Đã hủy" dù đã chơi | Không đổi trạng thái đơn đã chơi (đơn CHECKED_IN / đã qua giờ) khi hoàn do khiếu nại; chỉ ghi `RefundedAmount`. Thống kê trừ `RefundedAmount` | Chi tiết đơn hiện "Đã hoàn x Điểm do khiếu nại" thay vì "Đã hủy" |
| K4 | 🟠 | Accept-refund / REFUND với đơn **vãng lai (walk-in)**: hoàn 0đ nhưng vẫn ghi `RESOLVED_REFUNDED` và báo khách "đã hoàn x%" | Chặn REFUND cho walk-in (400 "Đơn trả tại quầy, vui lòng hoàn trực tiếp") hoặc ghi rõ `RESOLVED_NO_REFUND` | Ẩn nút "Đồng ý hoàn tiền" khi đơn walk-in |
| K5 | 🟡 | Endpoint `/reports/owner/*` cho role `Owner,Admin` nhưng Admin luôn nhận 403 (lấy id Admin làm ownerId) | Bỏ `Admin` khỏi `[Authorize]` (Admin đã có `/reports/admin/*`) | Không |
| K6 | 🟡 | Response danh sách/chi tiết chưa cho chủ sân biết **hạn phản hồi** | Thêm `ownerResponseDeadline` (= `CreatedAt + 48h`) và `isOverdue` | Hiện đếm ngược "Còn X giờ để phản hồi, quá hạn cơ sở sẽ bị tạm ngưng" |

---

## 5. Doanh thu

**Code:** `OwnerDashboardController` (`/api/v1/owner/dashboard`), `OwnerDashboardService`, `RevenueStats`.

### 5.1 Hiện trạng: có **2 định nghĩa doanh thu khác nhau**
| API | Cách tính | Ghi nhận theo |
|---|---|---|
| `GET /owner/dashboard` (+ `revenue-by-court`) | `TotalAmount` của đơn `PAID`/`CHECKED_IN` + `PenaltyAmount` của đơn hủy. **Gộp cả walk-in**, **chưa trừ phí nền tảng**, **chưa cộng tiền bù voucher**, đơn tương lai đã trả cũng tính | Ngày chơi (giờ bắt đầu ca) |
| `GET /owner/dashboard/revenue-stats` | Đúng sổ giao dịch ví chủ sân: `BOOKING_EARNING − BOOKING_CLAWBACK + VOUCHER_SUBSIDY − VOUCHER_SUBSIDY_CLAWBACK` + `TOURNAMENT_FEE` (đã trừ phí). Không gồm walk-in | Ngày tiền vào ví |

Ngoài ra dashboard có: số đơn, tỷ lệ hủy, công suất ca, theo giờ/thứ, theo sân/cơ sở, số review + sao trung bình, khiếu nại đang mở, đơn sắp tới hôm nay. `revenue-stats` có gom ngày/tháng/quý/năm, so sánh kỳ trước / cùng kỳ năm trước, theo nguồn (đặt lẻ, gói định kỳ, LFG, phí giải).

### 5.2 Happy / Unhappy
| # | Case | Kết quả |
|---|---|---|
| H1 | Mặc định 30 ngày gần nhất | 200, có đủ mọi ngày (ngày trống = 0) |
| H2 | Lọc 1 cơ sở | Đúng số liệu |
| H3 | `revenue-stats` groupBy month + so sánh năm trước | Có 2 chuỗi số liệu + % tăng trưởng |
| U1 | `from > to` | 400 |
| U2 | Quá 366 ngày (dashboard / groupBy day) / quá 5 năm | 400 |
| U3 | Cơ sở của người khác / không tồn tại | 403 / 404 |
| U4 | `groupBy` / `compareMode` sai | 400 |

### 5.3 Vấn đề & đề xuất
| # | Mức | Vấn đề | Đề xuất BE | FE cần làm |
|---|---|---|---|---|
| D1 | 🔴 | **Thiếu tiền thuê sân giải đấu**: tiền Ban tổ chức thuê sân về ví chủ sân với status `TOURNAMENT_RENT_EARNING` (`TournamentRentalHelper`) nhưng `RevenueStats` không đọc status này → doanh thu thực nhận **thấp hơn** tiền thật trong ví, không khớp đối soát. Phía Admin cũng thiếu: hoa hồng nền tảng trên tiền thuê (`TournamentCourtRental.PlatformFee`) không được tính vào doanh thu nền tảng | Thêm `TOURNAMENT_RENT_EARNING` vào ledger chủ sân (giao dịch này chỉ cộng, không có clawback), nguồn mới `TOURNAMENT_RENT` "Thuê sân giải" trong `OwnerSources`. Phạm vi Admin: thêm event từ `TournamentCourtRentals` đã `Settled` (theo `SettledAt`, `PlatformFee`) | Thêm nguồn "Thuê sân giải" vào biểu đồ theo nguồn (FE đang render theo danh sách `revenueBySource` BE trả thì không cần sửa, chỉ cần màu/nhãn) |
| D2 | 🟠 | 2 con số "Doanh thu" lệch nhau trên 2 màn hình (D1 ở trên + phí nền tảng + voucher + walk-in) → chủ sân không hiểu số nào đúng | Giữ cả 2 nhưng **đổi tên rõ**: dashboard thêm `ownerNetRevenue` (từ `RevenueStats`, cùng kỳ) và `platformFee`; giữ `totalRevenue` nhưng ghi chú là "giá trị đơn (gộp)". Cộng tiền bù voucher vào `bookingRevenue` (dùng `OriginalAmount` thay `TotalAmount`) | Dashboard: thẻ "Giá trị đơn" và thẻ "Thực nhận về ví" tách bạch; tooltip giải thích; trang thống kê dùng `revenue-stats` |
| D3 | 🟠 | Dashboard tính đơn hoàn một phần do khiếu nại là "phí hủy" (do K3) | Sửa cùng K3 | Không thêm |
| D4 | 🟡 | Chi phí của chủ sân (mua gói đẩy tin, phạt chủ sân hủy đơn) không xuất hiện ở bất kỳ thống kê chủ sân nào | Thêm `expenses { promotion, ownerCancelPenalty }` vào `revenue-stats` (scope OWNER) | Thẻ "Chi phí" + "Lợi nhuận ròng = thực nhận − chi phí" |
| D5 | 🟡 | Doanh thu Shop không có (xem S1) | Xem S1 | Xem S1 |

---

## 6. Rút tiền

**Code:** `WithdrawalController` (`/api/v1/wallet`, role `Owner,Player`), `AdminWithdrawalController`, `WithdrawalService`.

### 6.1 Luồng (chủ sân)
1. `PUT /wallet/bank-account` lưu ngân hàng (tên ≤100, số TK 6–20 chữ số, chủ TK viết hoa).
2. `POST /wallet/withdrawals { amount }`: số nguyên, ≥ `Wallet:MinWithdrawal` (mặc định 50.000), **không phí** cho chủ sân (người chơi: eKYC + ≥200.000 + phí 5.000). Chặn khi: chưa có TK ngân hàng, có cơ sở tạm ngưng, đang có 1 yêu cầu PENDING, ví âm, không đủ số dư. Khóa ví → chuyển `Balance → FrozenBalance` (`WITHDRAW_HOLD`). Lưu **ảnh chụp** TK ngân hàng tại thời điểm rút.
3. `GET /wallet/withdrawals` lịch sử; `POST /wallet/withdrawals/{id}/cancel` khi còn PENDING → trả lại ví.
4. Admin chuyển khoản tay → `PATCH complete { bankTransactionRef }` (giải phóng tiền giữ, `WITHDRAWN`) hoặc `PATCH reject { reason }` (trả lại ví). Có khóa dòng `FOR UPDATE` nên hủy/duyệt/từ chối không tranh chấp.

### 6.2 Happy / Unhappy
| # | Case | Kết quả |
|---|---|---|
| H1 | Rút 100.000, đủ tiền | 201, tiền chuyển sang đóng băng |
| H2 | Hủy yêu cầu PENDING | 200, tiền về ví |
| H3 | Admin duyệt / từ chối | Thông báo cho chủ sân, tiền xử lý đúng |
| U1 | < 50.000 hoặc số lẻ | 400 |
| U2 | Chưa lưu TK ngân hàng | 400 |
| U3 | Có cơ sở tạm ngưng do khiếu nại | 400 |
| U4 | Đã có yêu cầu PENDING | 400 |
| U5 | Ví âm / không đủ tiền | 400 |
| U6 | Hủy yêu cầu của người khác / đã xử lý | 404 / 400 |
| U7 | Admin xử lý yêu cầu đã xử lý | 400 |

### 6.3 Vấn đề & đề xuất
| # | Mức | Vấn đề | Đề xuất BE | FE cần làm |
|---|---|---|---|---|
| W1 | 🟠 | Kiểm tra "đã có yêu cầu PENDING" nằm **ngoài** khóa ví → 2 request rút cùng lúc có thể tạo 2 yêu cầu PENDING | Chuyển kiểm tra PENDING xuống sau `GetOrCreateWalletForUpdateAsync` (đã khóa ví nên tuần tự) | Khóa nút "Rút tiền" khi đang gửi |
| W2 | 🟠 | Chủ sân rút được **tiền đang có khiếu nại mở nhưng cơ sở chưa bị tạm ngưng** (trong 48h đầu). Nếu sau đó hoàn tiền cho đơn đã quyết toán (K2) thì ví âm | Sửa K2 là đủ cho phần lớn trường hợp; tùy chọn: giới hạn số rút = `Balance − tổng tiền có thể bị trừ lại` | Không bắt buộc |
| W3 | 🟡 | Tên chủ TK ngân hàng không đối chiếu với tên đã eKYC của chủ sân → rủi ro rút về TK người khác khi tài khoản bị chiếm | Cảnh báo/chặn khi `BankAccountHolder` khác tên eKYC (bỏ dấu, viết hoa); đổi TK ngân hàng thì gửi thông báo | Hiện cảnh báo khi tên không khớp |
| W4 | 🟡 | `GET /wallet/bank-account` / lịch sử không cho biết **số tối thiểu và phí** → FE phải hard-code | Thêm `GET /wallet/withdrawals/config` trả `minAmount`, `fee`, `blockedReason` (tạm ngưng / ví âm / đang có PENDING) | Đọc cấu hình từ API, hiện lý do không rút được trước khi bấm |

---

## 7. Giải đấu

**Code:** `TournamentController` (`/api/v1/tournaments`, `/api/v1/matches`), `AdminTournamentController`, `TournamentService` (+ partial `Approval`, `Jobs`, `Rental`, `Staff`, `Formats`, `Invitations`), `TournamentCourtService`, `TournamentRentalHelper`, `AdminFacilityService.SetFacilityTournamentsLockAsync`.

Chủ sân có **2 vai trò** trong giải đấu:
- **(A) Tự làm Ban tổ chức (BTC) tại sân mình**: nhận lệ phí người chơi.
- **(B) Cho người ngoài thuê sân làm giải**: nhận tiền thuê ca sân.

### 7.1 Luồng

| Bước | Chủ sân tự tổ chức (A) | Người ngoài tổ chức (B) |
|---|---|---|
| Gửi form `POST /tournaments` | Kiểm tra: không bị cấm tạo giải, Fair Play ≥ ngưỡng, tối đa **2 giải chờ duyệt**, cơ sở đã duyệt + không khóa, luật môn / số người / Elo / lịch / điều lệ. Ca chọn phải cách **≥ 96h** | Thêm: BTC đã eKYC + Fair Play ≥ ngưỡng, **bắt buộc hợp đồng thuê sân** (`contractFileUrl`) |
| Giữ ca | Giữ ngay các ca đã chọn (`Reserved`, gắn `TournamentId`) | Như A |
| Tiền thuê | Không có | **Tạm giữ trong ví BTC** = tổng giá các ca (`TOURNAMENT_RENT`), chủ sân được báo |
| Duyệt | **Mọi giải chờ Admin** (`PENDING_ADMIN`), hạn **24h**. Quá hạn / bị từ chối / BTC rút form → trả ca, hoàn 100% tiền thuê | Như A |
| Mở đăng ký | Người chơi trả lệ phí, **giữ trong ví người chơi** | Như A |
| Hết hạn đăng ký thiếu người | BTC có 24h chọn `CANCEL` / `EXTEND` / `CONTINUE`; quá hạn tự hủy, hoàn lệ phí | Như A + tiền thuê ca chưa đá hoàn theo mốc hủy đặt sân, **tối thiểu 50%**; BTC (khi hệ thống tự hủy) và chủ sân được báo |
| Thi đấu | Sinh sơ đồ, xếp lịch, phân sân, trọng tài, nhập tỉ số, vắng mặt 15 phút xử thua | Như A |
| Mỗi ca đá xong | — | Job chuyển tiền thuê ca đó cho chủ sân, **trừ % hoa hồng** (`TOURNAMENT_RENT_EARNING`) |
| Nhập chung kết | Lệ phí về ví BTC (= chủ sân), trừ hoa hồng (`TOURNAMENT_FEE`). Trả ca chưa đá | Lệ phí về BTC. Ca chưa đá: hoàn BTC **theo mốc hủy đặt sân**, phần còn lại về chủ sân (trừ hoa hồng) |
| BTC hủy giải sau duyệt | Hoàn 100% lệ phí. Có người đăng ký → trừ Fair Play, hủy nhiều lần bị cấm tạo giải | Như A + tiền thuê ca chưa đá hoàn theo mốc hủy; hủy sát ngày (≤ `UrgentCancelWindow`) báo khẩn cho Admin + chủ sân |
| Quá ngày kết thúc | 24h: nhắc BTC. 48h: trả ca, chốt tiền thuê, chờ Admin `settle-overdue` (`PAY_ORGANIZER` / `REFUND_PLAYERS`) | Như A |
| Chủ sân tự trả ca `court-blocks/release` | — | Hoàn **100%** tiền thuê các ca đó cho BTC; ca đã xếp trận vẫn giữ |
| Admin khóa cơ sở | Các giải `OPEN`/`IN_PROGRESS` bị khóa (tạm hoãn), người chơi được báo; mở khóa cơ sở thì mở lại | Như A |
| Chủ sân đóng cơ sở | Bị chặn khi còn giải chưa kết thúc | Như A |

### 7.2 Happy case
| # | Case | Kết quả |
|---|---|---|
| H1 | Chủ sân tạo giải tại sân mình, Admin duyệt | Giữ ca, không giữ tiền thuê, mở đăng ký |
| H2 | Người ngoài tạo giải, đủ tiền thuê | 201, `heldSlots`, `courtRentHeld`, `approvalDeadline`; chủ sân được báo |
| H3 | BTC rút form khi chờ duyệt | Trả ca, hoàn 100% tiền thuê |
| H4 | Admin từ chối / quá 24h | Trả ca, hoàn 100% |
| H5 | Đá xong từng ca (B) | Chủ sân nhận tiền thuê (đã trừ hoa hồng) theo từng ca |
| H6 | Nhập chung kết | Lệ phí về BTC trừ hoa hồng; ca chưa đá được trả |
| H7 | BTC hủy giải | Hoàn 100% lệ phí người chơi; tiền thuê ca chưa đá theo mốc hủy |
| H8 | Chủ sân tự trả ca | BTC hoàn 100% tiền các ca đó |
| H9 | Giải quá hạn 48h | Admin chốt trả BTC hoặc hoàn người chơi |
| H10 | Đẩy tin giải (xem mục 1) | Giải lên đầu danh sách |

### 7.3 Unhappy case đã chặn
| # | Case | Kết quả |
|---|---|---|
| U1 | Cơ sở chưa duyệt / bị khóa | 400 |
| U2 | Người ngoài chưa eKYC / Fair Play thấp / thiếu hợp đồng | 403 / 400 |
| U3 | Bị cấm tạo giải do hủy nhiều lần | 403 + `tournamentBannedUntil` |
| U4 | Đã có 2 giải chờ duyệt | 400 |
| U5 | Ca cách lúc gửi < 96h / ca không trống | 400 |
| U6 | Ca vừa bị người khác đặt | 409 + `data.conflicts` |
| U7 | Ví BTC không đủ tiền thuê | 400 |
| U8 | Admin duyệt sau 24h | 400 |
| U9 | Hủy giải 2 lần cùng lúc / hủy trùng lúc người chơi rút | Khóa dòng giải `FOR UPDATE`, không hoàn 2 lần |
| U10 | Người không phải chủ cơ sở gọi `court-blocks` | 403 |
| U11 | Hủy giải đã FINISHED / đã hủy | 400 |
| U12 | Chủ sân đóng cơ sở khi còn giải | 400 |
| U13 | Nhập tỉ số khi giải bị khóa (không phải Admin) | Bị chặn |

### 7.4 Vấn đề & đề xuất
| # | Mức | Vấn đề | Đề xuất BE | FE cần làm |
|---|---|---|---|---|
| T1 | 🔴 | **Cơ sở bị Admin khóa nhưng job vẫn chuyển tiền thuê cho chủ sân.** `ProcessRentalPayoutsAsync` chỉ xét `ApprovalStatus == Approved` và ca đã qua giờ, không xét `Tournament.IsLocked` / `Facility.IsLocked`. Giải bị tạm hoãn vì cơ sở vi phạm → trận không đá được (nhập tỉ số bị chặn) → ca vẫn qua giờ → **BTC mất tiền thuê, chủ sân vi phạm vẫn nhận tiền** | Job bỏ qua giải đang khóa. Khi Admin khóa cơ sở: hoàn **100%** tiền thuê các ca chưa đá cho BTC (lỗi phía cơ sở) và trả ca | BTC: hiện "Đã hoàn x Điểm tiền thuê do cơ sở bị khóa" trong thông báo / chi tiết giải |
| T2 | 🔴 | **Chủ sân tự trả ca của giải đã duyệt bất kỳ lúc nào, không báo BTC, không bị phạt.** `court-blocks/release` cho trả mọi ca `Reserved` chưa tới giờ, kể cả sát giờ khi giải đã có người đăng ký. BTC chỉ được hoàn tiền, giải mất sân | Sau khi giải được duyệt: chủ sân chỉ trả được ca **không** nằm trong lịch BTC đã chọn (`RequestedScheduleJson`), hoặc phải qua Admin; ca BTC đã chọn mà chủ sân trả → coi như chủ sân hủy (phạt giống `OWNER_CANCEL_PENALTY` + báo BTC + Admin). Tối thiểu: **gửi thông báo cho BTC** kèm số ca bị trả và tiền hoàn | Màn chủ sân: cảnh báo "Giải đã duyệt, trả ca sẽ bị phạt"; màn BTC: thông báo ca bị trả, mở lịch sân để phân lại |
| T3 | 🟠 | **Admin hủy giải → tiền thuê vẫn hoàn theo mốc hủy đặt sân** (`ReleaseTournamentCourtTimeAsync` không biết ai hủy). Admin hủy vì lỗi chủ sân / cơ sở thì BTC vẫn mất tới 100% tiền ca sát giờ | Truyền lý do hủy vào `ReleaseTournamentCourtTimeAsync`: Admin hủy cho chọn `rentRefundPercent` (mặc định 100%), BTC tự hủy / hệ thống hủy do thiếu người giữ mốc hủy | Admin: thêm ô "% hoàn tiền thuê sân cho BTC" trong hộp hủy giải |
| T4 | 🟠 | Duyệt / từ chối / BTC rút form / job hết hạn **không khóa dòng giải**. Admin bấm duyệt đúng lúc BTC rút form → giải `Approved` nhưng tiền thuê đã hoàn và ca đã trả | `ReviewRequestAsync`, `WithdrawRequestAsync`, `ProcessExpiredApprovalsAsync`: `SELECT ... FOR UPDATE` dòng `Tournaments` rồi reload, kiểm tra lại `ApprovalStatus`; thay đổi rồi → 409 | Admin / BTC: gặp 409 thì tải lại giải |
| T5 | 🟠 | **Chủ sân không có quyền từ chối** giải người ngoài làm tại sân mình: chỉ được báo, phải tự trả ca (T2). Trong khi BTC phải nộp "hợp đồng thuê sân đã ký với chủ sân" — nhưng tiền thuê lại thu **trong app** theo giá ca → dễ hiểu là trả 2 lần | Chốt nghiệp vụ: (a) hợp đồng chỉ là bằng chứng đồng ý, tiền chỉ thu trong app (ghi rõ trong message/hướng dẫn); (b) thêm bước chủ sân xác nhận (`PENDING_OWNER` đã có sẵn trong enum) trước khi tới Admin | Theo phương án chốt: (a) sửa chữ ở form tạo giải; (b) màn chủ sân "Giải chờ tôi xác nhận" với nút Đồng ý / Từ chối |
| T6 | 🟠 | Tạo giải không kiểm tra cơ sở **đang tạm ngưng** (`IsSuspended` do khiếu nại quá 48h) — chỉ xét `IsLocked` | Chặn tạo giải (và đẩy tin) khi `IsSuspended`, dùng message `FacilitySuspensionRules` | Hiện message 400 |
| T7 | 🟠 | Tiền thuê sân giải không có trong thống kê chủ sân lẫn Admin | = **D1** | = D1 |
| T8 | 🟡 | BTC nhập chung kết sớm → các ca chưa đá **< 48h** không được hoàn (0%), tiền về chủ sân dù sân bỏ trống và được trả lại cho khách đặt → chủ sân có thể thu 2 lần cho cùng 1 ca | Ca đã trả về `Available` và được khách khác đặt thì hoàn BTC phần đó; đơn giản hơn: ca chưa đá khi giải kết thúc luôn hoàn theo mốc nhưng tối thiểu 50% | Ghi chú ở màn nhập chung kết: "Ca chưa đá sẽ được hoàn theo mốc hủy" |
| T9 | 🟡 | `GET /tournaments/my-tournaments?scope=facility` (giải tại cơ sở của tôi) không trả tiền thuê theo giải | Thêm `courtRentHeld`, `courtRentEarned` cho chủ sân | Cột "Tiền thuê sân" ở danh sách giải tại cơ sở |
| T10 | 🟡 | Đẩy tin giải chưa duyệt / giải bị hủy không hoàn tiền | = **P1, P2** | = P1, P2 |

---

## 8. Thứ tự sửa đề xuất

1. **K1** (hoàn tiền 2 lần), **K2** (khiếu nại đơn hủy vô thời hạn), **T1** (cơ sở bị khóa vẫn nhận tiền thuê), **T2** (chủ sân tự trả ca giải đã duyệt), **D1** (thiếu tiền thuê sân giải trong doanh thu).
2. Shop **B1–B4** (xem `FE_PRO_SHOP.md`), **W1**, **T4**.
3. **K3/D3**, **D2**, **T3**, **T6**, **P1**, **P2**, **R1**, **R2**, **K4**. **T5** cần chốt nghiệp vụ trước.
4. Còn lại (🟡) sau khi chốt nghiệp vụ.

## 9. Tổng hợp việc FE sau khi BE sửa

| Sửa BE | FE |
|---|---|
| K1 (409) | Khóa nút accept-refund/resolve; gặp 409 thì tải lại chi tiết khiếu nại |
| K2 | Ẩn nút khiếu nại với đơn hủy quá hạn |
| K3 | Chi tiết đơn: "Đã hoàn x Điểm do khiếu nại" thay "Đã hủy" |
| K4 | Ẩn "Đồng ý hoàn tiền" với đơn walk-in |
| K6 | Đếm ngược hạn phản hồi 48h |
| D1 | Nhãn/màu cho nguồn mới `TOURNAMENT_RENT` |
| D2 | Tách thẻ "Giá trị đơn" và "Thực nhận về ví" |
| D4 / S1 | Thẻ "Chi phí", "Lợi nhuận ròng", "Doanh thu Shop (tại quầy)" |
| P1 / P2 / P5 | Trạng thái `CANCELLED` + tiền hoàn ở lượt đẩy tin; ẩn nút đẩy tin giải chưa duyệt |
| R1 / R2 / R3 | Nút "Báo cáo đánh giá"; mở review từ thông báo phản hồi; nhãn "đã chỉnh sửa" |
| W1 / W4 | Khóa nút rút tiền; đọc `minAmount`, `fee`, `blockedReason` từ API |
| T1 | BTC: hiện tiền thuê được hoàn do cơ sở bị khóa |
| T2 | Chủ sân: cảnh báo khi trả ca giải đã duyệt; BTC: thông báo ca bị trả, phân lại sân |
| T3 | Admin: ô "% hoàn tiền thuê sân" khi hủy giải |
| T4 | Admin / BTC: gặp 409 thì tải lại giải |
| T5 | Tùy phương án: sửa chữ ở form tạo giải, hoặc màn "Giải chờ tôi xác nhận" cho chủ sân |
| T9 | Cột "Tiền thuê sân" ở danh sách giải tại cơ sở |
| Shop | Xem mục 7 của `FE_PRO_SHOP.md` |

Các sửa còn lại không đổi URL hay các trường response FE đang dùng; chỉ **thêm** trường mới.
