# Luồng Tổng quan (Dashboard) của Admin

> Rà soát code nhánh `feature/SCRUM-40-Fix-LFG-Cancel-Booking` ngày 27/11/2026. **Chưa sửa code**: tài liệu mô tả hiện trạng, vấn đề và đề xuất.
> BE: `AdminDashboardController`, `AdminDashboardService`, `RevenueStats` (định nghĩa doanh thu dùng chung), `AdminWalletService.GetStatisticsAsync` (số liệu tiền).
> FE (repo `SEP490_SPORTNEXUS_FE`): `src/Admin/Dashboard/*`, `src/api/admin/dashboardApi.js`, badge menu trong `src/Admin/adminMenu.js`.
> Tài liệu liên quan: `docs/PHAN_TICH_KINH_DOANH_CHU_SAN.md` (định nghĩa doanh thu), `docs/FE_KINH_DOANH_CHU_SAN.md`, `docs/API_RESPONSES.md` mục AdminDashboardController.

## Mục lục

1. [Tổng quan màn hình và API](#1-tổng-quan-màn-hình-và-api)
2. [API Tổng quan `GET /admin/dashboard`](#2-api-tổng-quan-get-admindashboard)
3. [Doanh thu theo kỳ và so sánh Quý](#3-doanh-thu-theo-kỳ-và-so-sánh-quý)
4. [Cơ sở doanh thu thấp](#4-cơ-sở-doanh-thu-thấp)
5. [Tổng hợp vấn đề và đề xuất sửa](#5-tổng-hợp-vấn-đề-và-đề-xuất-sửa)
6. [Ảnh hưởng FE và việc FE cần làm sau khi BE sửa](#6-ảnh-hưởng-fe-và-việc-fe-cần-làm-sau-khi-be-sửa)

---

## 1. Tổng quan màn hình và API

Tất cả API dưới đây yêu cầu đăng nhập, role `Admin`. Thiếu token → 401, sai role → 403 (JSON do `OnChallenge` / `OnForbidden` trong `Program.cs`).

| API | Mô tả | FE đang dùng? |
|---|---|---|
| `GET /api/v1/admin/dashboard?fromDate&toDate` | Tổng quan trong kỳ: người dùng, cơ sở, đơn, doanh thu, giải, kèo, việc chờ xử lý, chuỗi theo ngày | **Có**: thẻ số, khối "Tài chính & hoạt động", biểu đồ Xu hướng / Lượt đặt / So sánh kỳ, badge menu, xuất CSV |
| `GET /api/v1/admin/dashboard/revenue-stats?groupBy&fromDate&toDate&compareMode` | Doanh thu nền tảng theo ngày / tháng / quý / năm, có kỳ so sánh và theo nguồn | **Chưa** (không thấy FE gọi) |
| `GET /api/v1/admin/dashboard/quarter-comparison` | Doanh thu nền tảng Quý này so với cùng số ngày của Quý trước | **Chưa** |
| `GET /api/v1/admin/facilities/low-revenue?days&limit` | Cơ sở đang hoạt động có doanh thu / tỷ lệ lấp đầy thấp nhất | **Chưa** |
| `GET /api/v1/bookings/admin` | Đơn gần đây (bảng dưới cùng) + mẫu 1.000 đơn để tính "Môn thể thao phổ biến" | Có |
| `GET /api/v1/bookings/admin/statistics`, `GET /admin/facilities/{id}/courts/statistics` | Biểu đồ "Theo cơ sở", "Theo sân con" | Có |

Màn hình Tổng quan trên FE (`AdminDashboard.jsx`) khi mở:

```mermaid
flowchart TD
    A[Mở /admin/dashboard<br/>kỳ mặc định: Tháng này] --> B[GET dashboard kỳ này]
    A --> C[GET dashboard kỳ liền trước<br/>cùng số ngày → tính % tăng trưởng ở FE]
    A --> D[GET bookings/admin tối đa 10 trang × 100 đơn<br/>→ tính môn phổ biến ở FE]
    A --> E[TrendsChart: GET dashboard 30 ngày gần nhất → byDay]
    A --> F[RecentBookings: GET bookings/admin 5 đơn]
    A --> G[Layout: GET dashboard → badge pending trên menu]
    B --> H[6 thẻ số + 4 thẻ việc chờ xử lý + khối Tài chính & hoạt động]
```

FE cache kết quả `GET dashboard` 15 giây theo cặp `fromDate|toDate`; nút "Làm mới" bỏ qua cache.

---

## 2. API Tổng quan `GET /admin/dashboard`

### 2.1 Đang xử lý như nào

`AdminDashboardService.GetOverviewAsync` (`AdminDashboardService.cs:31`):

1. `toDate` mặc định hôm nay (giờ VN), `fromDate` mặc định `toDate - 29` (30 ngày). Chỉ lấy phần ngày.
2. Kiểm tra `from <= to` và khoảng tối đa 366 ngày.
3. Gọi `AdminWalletService.GetStatisticsAsync(from, to)` để lấy toàn bộ số liệu tiền (một nguồn với trang Thanh toán).
4. Đếm các khối còn lại trực tiếp từ DB, mỗi chỉ số một câu truy vấn.

Ý nghĩa từng trường và phạm vi thời gian:

| Khối | Trường | Cách tính | Phạm vi |
|---|---|---|---|
| `users` | `total`, `players`, `owners`, `admins` | Tài khoản `!IsDeleted` theo role (tài khoản hệ thống đã `IsDeleted` nên không bị đếm) | Toàn thời gian |
| | `locked` | `!IsActive` | Toàn thời gian |
| | `newInRange` | `CreateAt` trong kỳ | Trong kỳ |
| | `claimBanned` | Đang bị cấm nhận kèo (`ClaimBannedUntil` null hoặc chưa hết) | Hiện tại |
| | `belowFairPlayThreshold` | Không phải Admin, `FairPlayScore < MinClaimScore` | Hiện tại |
| `facilities` | `total`, `approved`, `pending`, `rejected` | Theo `ApprovalStatus`, `!IsDeleted` | Toàn thời gian |
| | `courts` | Sân con chưa xóa của cơ sở chưa xóa (kể cả cơ sở chưa duyệt) | Toàn thời gian |
| `bookings` | `inRange`, `pending`, `paid`, `checkedIn`, `cancelled` | Đơn `CreatedAt` trong kỳ, gom theo trạng thái **hiện tại**. Gồm cả đơn walk-in | Trong kỳ (theo ngày tạo) |
| | `cancelRate` | `cancelled / inRange × 100`, 2 chữ số; 0 khi không có đơn | Trong kỳ |
| `revenue` | `bookingGrossValue` | Tổng `TotalAmount` đơn **online** (bỏ walk-in) tạo trong kỳ, kể cả đơn chờ thanh toán / đã hủy | Trong kỳ (ngày tạo) |
| | `platformRevenue` | Tổng doanh thu nền tảng theo `RevenueStats` (hoa hồng đơn + hoa hồng giải + phí thuê sân giải + gói đẩy tin đã trừ hoàn + phạt chủ sân + phí rút tiền). Khớp `revenue-stats.totalRevenue` | Trong kỳ (lúc tiền chốt) |
| | `bookingCommissionRevenue` | Phí nền tảng của đơn (đặt lẻ, gói định kỳ, LFG) | Trong kỳ |
| | `tournamentCommissionRevenue` | Hoa hồng lệ phí giải | Trong kỳ |
| | `promotionRevenue` | Tổng `PAYOUT PROMOTION` (**chưa trừ** tiền hoàn) | Trong kỳ |
| | `ownerBookingEarnings` | `BOOKING_EARNING - BOOKING_CLAWBACK` | Trong kỳ |
| | `totalDeposits`, `withdrawalsCompleted` | Nạp ví thành công, rút tiền đã chi | Trong kỳ |
| | `totalWalletBalance`, `totalFrozenBalance` | Tổng số dư / tạm giữ mọi ví | Hiện tại |
| | `currentBookingFeePercent` | % phí đặt sân đang áp dụng | Hiện tại |
| `tournaments` | `total`, `open`, `inProgress`, `finished`, `cancelled`, `locked` | Theo `Status`, `!IsDeleted` | Toàn thời gian |
| `lfg` | `createdInRange` | Kèo tạo trong kỳ | Trong kỳ |
| | `open`, `filled`, `cancelled` | Theo `Status` | Toàn thời gian |
| `pending` | `facilityApprovals` | Cơ sở `ApprovalStatus = PENDING` | Hiện tại |
| | `ownerVerifications` | Hồ sơ eKYC chủ sân đang chờ | Hiện tại |
| | `withdrawals`, `withdrawalAmount` | Yêu cầu rút tiền đang chờ: số lượng, tổng tiền | Hiện tại |
| | `openReports` | Khiếu nại `PENDING` hoặc `OWNER_RESPONDED` | Hiện tại |
| `byDay[]` | `date`, `newUsers`, `bookings`, `bookingGrossValue` | Theo ngày VN: người dùng mới, số đơn tạo, tổng `TotalAmount` đơn tạo (**gồm walk-in**) | Mỗi ngày trong kỳ |

### 2.2 HappyCase

| # | Tình huống | Kết quả hiện tại | Đánh giá |
|---|---|---|---|
| H1 | Không truyền tham số | 200, kỳ = 30 ngày gần nhất tính cả hôm nay, `byDay` đủ 30 phần tử | Đúng |
| H2 | `fromDate=2026-11-01&toDate=2026-11-27` (FE "Tháng này") | 200, `byDay` 27 phần tử, ngày theo giờ VN | Đúng |
| H3 | `fromDate = toDate = hôm nay` (FE "Hôm nay") | 200, `byDay` 1 phần tử | Đúng |
| H4 | Hệ thống chưa có dữ liệu trong kỳ | 200, các số = 0, `cancelRate = 0` (không chia cho 0) | Đúng |
| H5 | Đơn tạo lúc 23:30 giờ VN | Tính vào đúng ngày VN (`VietnamTime.ToVietnam`) | Đúng |
| H6 | Đơn đã chơi xong trong kỳ | `platformRevenue` khớp `revenue-stats` và trang Thanh toán cùng khoảng ngày (có test `RevenueStatsTests.Admin_matchesCashFlowStatistics`) | Đúng |
| H7 | Đủ việc chờ xử lý (cơ sở, eKYC, rút tiền, khiếu nại) | `pending.*` đếm đúng, FE hiện 4 thẻ + badge menu | Đúng, nhưng **thiếu duyệt giải đấu** (OV-4) |

### 2.3 UnHappyCase

| # | Tình huống | Kết quả hiện tại | Đánh giá |
|---|---|---|---|
| U1 | `fromDate > toDate` | 400 "Ngày bắt đầu không được sau ngày kết thúc" | Đúng |
| U2 | Khoảng > 366 ngày | 400 "Chỉ xem được tối đa 366 ngày mỗi lần" | Đúng |
| U3 | Chỉ truyền `fromDate` ở tương lai | `toDate` = hôm nay → `from > to` → 400 | Đúng |
| U4 | Sai định dạng ngày (`fromDate=abc`) | 400 từ `ValidationErrorResponse` | Đúng |
| U5 | Không có token / role khác Admin | 401 / 403 | Đúng |
| U6 | `toDate` ở tương lai | 200, `byDay` có các ngày tương lai toàn số 0 | Chấp nhận được (FE không gửi) |
| U7 | Có đơn **walk-in** trong kỳ | `bookings.inRange` và `byDay.bookingGrossValue` tính walk-in, nhưng `revenue.bookingGrossValue` bỏ walk-in → biểu đồ và khối tài chính lệch nhau | **Sai lệch** (OV-6) |
| U8 | Đơn đã hủy / chờ thanh toán trong kỳ | Vẫn cộng `TotalAmount` vào "Giá trị đặt sân" | **Số bị thổi phồng** (OV-6) |
| U9 | Có tiền phạt chủ sân hủy đơn / phí rút tiền / phí thuê sân giải | Đã nằm trong `platformRevenue` nhưng không có trường riêng; FE đọc `revenue.ownerCancelPenaltyRevenue` không tồn tại → hiện "—" | **Lỗi** (OV-1) |
| U10 | Có gói đẩy tin bị hoàn tiền | `promotionRevenue` chưa trừ hoàn, `platformRevenue` đã trừ → các dòng con cộng không ra tổng | **Lỗi** (OV-2) |
| U11 | Giải đang chờ Admin duyệt hoặc đã bị từ chối | Vẫn `Status = OPEN` nên được đếm vào `tournaments.open` ("Giải đang mở đăng ký") | **Lỗi** (OV-3) |
| U12 | Giải chờ Admin duyệt | Không có trong `pending`, không có thẻ / badge | **Thiếu** (OV-4) |
| U13 | Kèo `PENDING` đã qua giờ chơi | Vẫn đếm vào `lfg.open` ("Nhóm chơi đang mở"); trang Quản lý LFG lại tách riêng `expired` | **Lệch** (OV-5) |
| U14 | FE ghi "Kèo đủ người tháng này" / "Kèo bị hủy tháng này" | BE trả số toàn thời gian | **Sai nhãn** (OV-7) |

---

## 3. Doanh thu theo kỳ và so sánh Quý

### 3.1 `GET /admin/dashboard/revenue-stats`

`RevenueStats.BuildAsync(ownerId = null)`: chia kỳ thành các mốc (`day | month | quarter | year`), tính kỳ so sánh (`previous_period` lùi đúng số mốc; `same_period_last_year` lùi 1 năm; mốc trọn đơn vị so với trọn đơn vị), trả tổng, GMV, thực thu (trừ trợ giá voucher), theo nguồn (`AdminSources`: đặt lẻ, gói định kỳ, LFG, phí giải, thuê sân giải, gói đẩy tin, phạt chủ sân, phí rút tiền) và 2 chuỗi cùng độ dài.

| # | Case | Kết quả |
|---|---|---|
| H | Mặc định (`day`, 30 ngày, `previous_period`) | 200 |
| H | `quarter` 01/01-31/12/2026, `same_period_last_year` | 4 mốc Q1..Q4 so với 2025 (có test) |
| H | `month` trọn tháng 3 | So với trọn tháng 2 (01/02-28/02) (có test) |
| H | Kỳ so sánh = 0, kỳ này > 0 | `growthPercent = null`; cả 2 = 0 → 0 |
| U | `groupBy` / `compareMode` sai | 400 kèm danh sách giá trị hợp lệ |
| U | `from > to` | 400 |
| U | `day` > 366 ngày; loại khác > 5 năm | 400 gợi ý đổi `groupBy` |

Không thấy vấn đề logic. **FE chưa dùng API này** (OV-9).

### 3.2 `GET /admin/dashboard/quarter-comparison`

Không có tham số. Quý này = đầu quý → hôm nay; Quý trước = cùng số ngày từ đầu quý trước (vd 01/10-27/11 so với 01/07-27/08). Hôm nay là ngày cuối quý → so với trọn quý trước. Ngày không tồn tại (31/05 → 28/02) được cắt về cuối tháng. Có test `DashboardChartTests.GetQuarterComparisonAsync_01/02`. Không có UnHappyCase ngoài 401/403. **FE chưa dùng** (OV-9).

---

## 4. Cơ sở doanh thu thấp

`GET /admin/facilities/low-revenue?days=30&limit=10` (`AdminDashboardService.GetLowRevenueFacilitiesAsync`): lấy cơ sở đã duyệt, không khóa, đang mở; doanh thu = chủ sân thực nhận theo `RevenueStats`; tỷ lệ lấp đầy = ca đã đặt / ca mở bán đã qua giờ bắt đầu; xếp doanh thu tăng dần, rồi lấp đầy, số đơn, tên. Kèm cờ đang chạy gói đẩy tin, lần gợi ý gần nhất. Admin bấm "Gợi ý" → `POST /admin/facilities/{id}/recommend-promotion`.

| # | Case | Kết quả |
|---|---|---|
| H | Mặc định | 200, tối đa 10 cơ sở |
| H | Chưa có cơ sở hoạt động | 200, `items = []`, message "Chưa có cơ sở nào đang hoạt động" |
| U | `days` ngoài 1..90 / `limit` ngoài 1..50 | 400 |

Không thấy vấn đề logic. **FE chưa dùng** (OV-9).

---

## 5. Tổng hợp vấn đề và đề xuất sửa

| Mã | Mức | Vấn đề | Đề xuất BE | Ảnh hưởng FE |
|---|---|---|---|---|
| **OV-1** | Cao | `DashboardRevenue` thiếu `ownerCancelPenaltyRevenue`, `withdrawalFeeRevenue`, `tournamentRentRevenue`. FE đang đọc `ownerCancelPenaltyRevenue` (khối Tài chính, CSV) → luôn "—". Các dòng con không cộng ra `platformRevenue` | Thêm 3 trường, lấy từ `AdminWalletService` (đã có `OwnerCancelPenaltyRevenue`, `WithdrawalFeeRevenue`; thêm phần thuê sân giải từ `RevenueStats` nguồn `TOURNAMENT_RENT`). Không đổi trường cũ | Phạt chủ sân tự hiện số (FE đã đọc sẵn). Thêm 2 dòng mới |
| **OV-2** | Trung bình | `promotionRevenue` chưa trừ tiền hoàn gói đẩy tin, trong khi `platformRevenue` / `revenue-stats` nguồn `PROMOTION` đã trừ | Trong `AdminWalletService.GetStatisticsAsync`: `PromotionRevenue = PAYOUT PROMOTION - REFUND PROMOTION_REFUND`. Đổi luôn số ở trang Thanh toán (`/admin/wallets/statistics`) cho thống nhất | Không đổi code; số có thể nhỏ hơn trước, có thể âm trong kỳ chỉ có hoàn. Đổi nhãn "Gói đẩy tin (đã trừ hoàn)" |
| **OV-3** | Cao | `tournaments.open` đếm cả giải `PENDING_ADMIN` / `REJECTED` (từ chối chỉ đổi `ApprovalStatus`, `Status` vẫn `OPEN`) | `open` = `OPEN` và `ApprovalStatus = APPROVED`; thêm `pendingApproval`, `rejected`. Nên sửa cùng `AdminTournamentService.GetStatisticsAsync` (cùng lỗi) | Không đổi code, số "Giải đang mở đăng ký" giảm về đúng. Có thể thêm dòng "Chờ duyệt" / "Bị từ chối" |
| **OV-4** | Cao | `pending` không có giải chờ Admin duyệt, Admin không thấy việc cần làm trên Tổng quan | Thêm `pending.tournamentApprovals` (`ApprovalStatus = PENDING_ADMIN`, `!IsDeleted`) | Thêm thẻ "Giải đấu chờ duyệt" + badge menu "Quản lý giải đấu" |
| **OV-5** | Trung bình | `lfg.open` đếm cả kèo `PENDING` đã qua giờ chơi; trang LFG (`AdminLfgService`) đã tách `open` / `expired` | `open` = `PENDING` và giờ bắt đầu ca > hiện tại; thêm `expired` (cùng điều kiện với `AdminLfgService`) | Không đổi code, số "Nhóm chơi đang mở" khớp trang LFG |
| **OV-6** | Trung bình, **cần chốt nghiệp vụ** | "Giá trị đặt sân" có 2 cách tính lệch nhau: `revenue.bookingGrossValue` bỏ walk-in, `byDay.bookingGrossValue` gồm walk-in. Cả hai cộng đơn đã hủy và đơn chờ thanh toán | Đề xuất: (a) `byDay.bookingGrossValue` cùng điều kiện với `revenue.bookingGrossValue` (chỉ online); (b) cả 2 bỏ đơn `CANCELLED` và `PENDING`. `bookings.inRange` vẫn đếm mọi đơn (đo lượng hoạt động), thêm `bookings.walkIn` để FE ghi chú | Không đổi code. Số "Giá trị đặt sân" trên biểu đồ và khối Tài chính giảm và khớp nhau. Nên thêm tooltip giải thích |
| **OV-7** | Thấp | FE ghi "Kèo đủ người / bị hủy {tháng này}" nhưng BE trả toàn thời gian | Không cần sửa BE (hoặc thêm `filledInRange`, `cancelledInRange` nếu muốn số trong kỳ) | **FE sửa nhãn** thành "(toàn hệ thống)", hoặc dùng trường mới nếu BE thêm |
| **OV-8** | Trung bình (hiệu năng) | FE tải tối đa 10 trang × 100 đơn chỉ để tính "Môn thể thao phổ biến", và kết quả bị cắt khi > 1.000 đơn. Mỗi lần mở Tổng quan gọi `GET dashboard` 3-5 lần (mỗi lần ~25 truy vấn + thống kê ví) | Thêm `sportShares[]` (`sportName`, `bookings`, `percent`) vào `GET dashboard`, tính bằng `GROUP BY` trên DB, bỏ đơn hủy | Bỏ `loadBookingSample`, dùng `sportShares` |
| **OV-9** | Thấp | `revenue-stats`, `quarter-comparison`, `low-revenue` đã có ở BE nhưng FE chưa gọi. % tăng trưởng doanh thu đang tính ở FE bằng cách gọi dashboard kỳ trước | Không sửa BE | Tùy chọn: biểu đồ doanh thu theo nguồn / Quý, danh sách cơ sở doanh thu thấp + nút gợi ý đẩy tin |
| **OV-10** | Thấp | `facilities` không có số cơ sở bị khóa; `courts` tính cả sân của cơ sở chưa duyệt. `users.claimBanned` tính cả Admin (khác `AdminFairPlayService`) | Thêm `facilities.locked`; `courts` chỉ cơ sở đã duyệt; `claimBanned` bỏ Admin | Có thể hiện thêm "bị khóa" |

Thứ tự sửa đề xuất: **OV-1, OV-3, OV-4** (sai số / thiếu việc mà Admin nhìn thấy ngay) → OV-2, OV-5 → OV-6 (sau khi chốt nghiệp vụ) → OV-8 → OV-10. Tất cả **không cần migration**, chỉ thêm trường mới vào response, không đổi URL, không đổi kiểu trường cũ.

Test cần thêm khi sửa (hiện mới có 2 test "200" cho `GetOverviewAsync` trong `ReviewReportTests.cs`):

- OV-1: kỳ có phạt chủ sân + phí rút tiền + thuê sân giải → tổng các dòng con = `platformRevenue`.
- OV-2: mua gói đẩy tin rồi hoàn → `promotionRevenue` = mua - hoàn, khớp nguồn `PROMOTION` của `revenue-stats`.
- OV-3/OV-4: giải `PENDING_ADMIN` và `REJECTED` không vào `open`; `pending.tournamentApprovals = 1`.
- OV-5: kèo `PENDING` có ca đã qua giờ → vào `expired`, không vào `open`.
- OV-6: có đơn walk-in và đơn hủy → tổng `byDay.bookingGrossValue` = `revenue.bookingGrossValue`.

---

## 6. Ảnh hưởng FE và việc FE cần làm sau khi BE sửa

**Không có thay đổi phá vỡ.** Mọi trường cũ giữ tên và kiểu; FE cũ vẫn chạy, chỉ một số con số đổi giá trị cho đúng.

### 6.1 Không cần sửa code, chỉ cần kiểm tra lại số

| Sau khi BE sửa | Chỗ trên FE | Thay đổi người dùng thấy |
|---|---|---|
| OV-1 | `PlatformSummary.jsx` "Phạt chủ sân hủy đơn", CSV | Từ "—" thành số thật |
| OV-2 | "Doanh thu gói đẩy tin" | Đã trừ tiền hoàn |
| OV-3 | "Giải đang mở đăng ký", CSV | Không còn tính giải chờ duyệt / bị từ chối |
| OV-5 | Thẻ "Nhóm chơi đang mở" | Không còn tính kèo quá giờ |
| OV-6 | Biểu đồ Xu hướng (đường doanh thu), "Giá trị đặt sân" | Bỏ đơn hủy / chờ thanh toán / walk-in, hai nơi khớp nhau |

### 6.2 Cần sửa code

1. **Thẻ "Giải đấu chờ duyệt"** (OV-4), trong `AdminDashboard.jsx` mảng `attention`:
   ```js
   { title: 'Giải đấu chờ duyệt', count: pending.tournamentApprovals, text: 'Yêu cầu tổ chức giải đang chờ quản trị viên duyệt công khai.',
     icon: Trophy, tone: 'blue', detail: 'Chờ duyệt', action: 'Duyệt ngay', to: '/admin/tournaments?approvalStatus=PENDING_ADMIN' }
   ```
   - `dashboardApi.js`: thêm `'tournamentApprovals'` vào danh sách key của `pending`.
   - `adminMenu.js`: mục "Quản lý giải đấu" thêm `badge: 'tournamentApprovals'`.
   - Trang Quản lý giải đấu cần đọc `?approvalStatus=` từ URL (API `GET /admin/tournaments?approvalStatus=PENDING_ADMIN` đã hỗ trợ).
2. **Dòng doanh thu mới** (OV-1), `dashboardApi.js` thêm `'withdrawalFeeRevenue'`, `'tournamentRentRevenue'`, `'tournamentCommissionRevenue'` vào key của `revenue`; `PlatformSummary.jsx` và `dashboardCsvRows` thêm các dòng "Phí giải đấu", "Phí thuê sân giải", "Phí rút tiền".
3. **Giải đấu** (OV-3): thêm `'pendingApproval'`, `'rejected'` vào key `tournaments`; tùy chọn hiện dòng "Giải chờ duyệt".
4. **Kèo** (OV-5, OV-7): thêm `'expired'` vào key `lfg`. Sửa nhãn `Kèo đủ người ${periodLabel}` / `Kèo bị hủy ${periodLabel}` thành "Kèo đã đủ người (toàn hệ thống)" / "Kèo đã hủy (toàn hệ thống)". **OV-7 FE có thể sửa ngay, không chờ BE.**
5. **Môn thể thao phổ biến** (OV-8): đọc `dashboard.sportShares` thay cho `loadBookingSample` (bỏ 10 lần gọi `bookings/admin`), bỏ dòng "Dựa trên x / y đơn gần nhất".
6. **Tooltip** (OV-6): "Giá trị đặt sân = tổng tiền các đơn đặt online đã thanh toán, tạo trong kỳ (không gồm đơn hủy, đơn tại quầy)"; "Lượt đặt sân = mọi đơn tạo trong kỳ, gồm đơn tại quầy" (+ `bookings.walkIn` nếu muốn hiện).

### 6.3 Tùy chọn (OV-9, API đã có sẵn)

- Biểu đồ doanh thu nền tảng theo nguồn: `GET /admin/dashboard/revenue-stats?groupBy=month&compareMode=previous_period`, dùng `revenueBySource`, `currentSeries`, `comparisonSeries`.
- Thẻ "Doanh thu Quý này so với Quý trước": `GET /admin/dashboard/quarter-comparison` (`growthPercent = null` → hiện "Mới").
- Bảng "Cơ sở doanh thu thấp" + nút "Gợi ý đẩy tin": `GET /admin/facilities/low-revenue`, `POST /admin/facilities/{id}/recommend-promotion`.
