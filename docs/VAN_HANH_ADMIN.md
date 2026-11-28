# Luồng Vận hành của Admin

> Rà soát code nhánh `feature/SCRUM-40-Fix-LFG-Cancel-Booking` ngày 27/11/2026.
> **Cập nhật 27/11/2026: BE đã sửa toàn bộ đề xuất ở mục 8** (test: `SEP490_SPORTNEXUS.Tests/AdminOperationFixTests.cs`). 3 điểm cần chốt đã chốt: F20 chặn, F21 chặn, E18 làm API gỡ phạt. Riêng FA-4 chỉ đổi nhãn phía FE. Hướng dẫn FE: `docs/FE_VAN_HANH_ADMIN.md`.
> Các bảng case bên dưới mô tả hiện trạng **trước khi sửa**; cột trạng thái sau sửa ở mục 8.
> Phạm vi: 6 mục trong nhóm **VẬN HÀNH** của menu Admin: Quản lý cơ sở thể thao, Quản lý đặt sân, Quản lý tìm nhóm chơi (LFG), Quản lý giải đấu, Quản lý đội, Elo & trình độ.
> Tất cả API ở đây yêu cầu `[Authorize(Roles = "Admin")]`. Không phải Admin → 403; chưa đăng nhập → 401.
> Tài liệu liên quan: `docs/VAN_HANH_CHU_SAN.md` (phía chủ sân, các mã BK-x / CI-x), `docs/SYSTEM_OVERVIEW.md`.

## Mục lục

1. [Tổng quan menu và API](#1-tổng-quan-menu-và-api)
2. [Quản lý cơ sở thể thao](#2-quản-lý-cơ-sở-thể-thao)
3. [Quản lý đặt sân](#3-quản-lý-đặt-sân)
4. [Quản lý tìm nhóm chơi (LFG)](#4-quản-lý-tìm-nhóm-chơi-lfg)
5. [Quản lý giải đấu](#5-quản-lý-giải-đấu)
6. [Quản lý đội](#6-quản-lý-đội)
7. [Elo & trình độ](#7-elo--trình-độ)
8. [Tổng hợp vấn đề và đề xuất sửa](#8-tổng-hợp-vấn-đề-và-đề-xuất-sửa)
9. [Ảnh hưởng FE và việc FE cần làm sau khi BE sửa](#9-ảnh-hưởng-fe-và-việc-fe-cần-làm-sau-khi-be-sửa)

---

## 1. Tổng quan menu và API

| Menu | Controller / Service | Base route |
|---|---|---|
| Quản lý cơ sở thể thao | `AdminFacilityController` / `AdminFacilityService` | `api/v1/admin/facilities` |
| Quản lý đặt sân | `BookingController` (phần Admin) / `BookingService` | `api/v1/bookings/admin` |
| Quản lý tìm nhóm chơi | `AdminLfgController` / `AdminLfgService` | `api/v1/admin/lfgs` |
| Quản lý giải đấu | `AdminTournamentController` / `AdminTournamentService`, `TournamentService` | `api/v1/admin/tournaments` (+ các API `/tournaments/...` cho phép Admin) |
| Quản lý đội | `AdminTeamController` / `AdminTeamService` | `api/v1/admin/teams` |
| Elo & trình độ | `AdminSkillRatingController` (trong `SkillRatingController.cs`) / `SkillRatingService` | `api/v1/admin/ratings` |

**Badge số trên menu**: `GET /api/v1/admin/dashboard` trả `pending.facilityApprovals` (cơ sở chờ duyệt). Các việc chờ khác của nhóm Vận hành (giải chờ duyệt, giải chờ chốt, bằng chứng Elo chờ duyệt, hồ sơ Elo bị gắn cờ) **không có** trong `pending` → FE phải tự gọi API danh sách để đếm (xem CM-1).

Quy ước chung các API Admin ở đây: danh sách có phân trang `page` (mặc định 1), `pageSize` (mặc định 20, tối đa 100); message `"Không có ... phù hợp"` khi rỗng (vẫn 200); thao tác khóa / hủy / từ chối **bắt buộc lý do**; lỗi gửi thông báo không làm hỏng thao tác.

---

## 2. Quản lý cơ sở thể thao

### 2.1 API

| Chức năng | API |
|---|---|
| Danh sách | `GET /admin/facilities?keyword&ownerId&status(ACTIVE\|INACTIVE)&approvalStatus(PENDING\|APPROVED\|REJECTED)&isLocked&isDeleted&sortBy(newest\|oldest\|name\|rating\|bookings)&page&pageSize` |
| Thống kê | `GET /admin/facilities/statistics` |
| Cơ sở doanh thu thấp | `GET /admin/facilities/low-revenue?days(1-90, 30)&limit(1-50, 10)` |
| Gợi ý mua gói đẩy tin | `POST /admin/facilities/{id}/recommend-promotion` |
| Chi tiết (kể cả đã xóa) | `GET /admin/facilities/{id}` |
| Thống kê sân con | `GET /admin/facilities/{id}/courts/statistics?from&to` (mặc định 30 ngày, tối đa 366) |
| Duyệt | `PATCH /admin/facilities/{id}/approve` |
| Từ chối | `PATCH /admin/facilities/{id}/reject` body `{ reason }` |
| Khóa | `PATCH /admin/facilities/{id}/lock` body `{ reason, cancelUpcomingBookings = false }` |
| Mở khóa | `PATCH /admin/facilities/{id}/unlock` |

### 2.2 Đang xử lý như nào

- **Vòng đời kiểm duyệt**: chủ sân tạo cơ sở → `PENDING`. Admin duyệt → `APPROVED`, cơ sở công khai, **sinh ca ngay** cho các ngày còn trống (nếu bật tự sinh ca). Admin từ chối → `REJECTED` + lý do; chủ sân sửa thông tin → tự về `PENDING`.
- **Công khai** = chưa xóa + `ACTIVE` + `APPROVED` + không khóa (`FacilityRules.IsPublic`). Đặt sân dùng `FacilityRules.IsBookable` và chặn thêm cơ sở `IsSuspended`.
- **Khóa** (`LockAsync`): `IsLocked = true` + lý do + người khóa. Trong 1 transaction: kết thúc gói đẩy tin cơ sở còn hạn, hoàn phần ngày chưa dùng. Tùy chọn `cancelUpcomingBookings = true`: hủy + hoàn 100% từng đơn `PENDING / PAID` chưa tới giờ (mỗi đơn 1 transaction, đơn lỗi được đếm `failedCancellations`). Giải `OPEN / IN_PROGRESS` tại cơ sở bị khóa theo (lý do `"Tạm hoãn do cơ sở bị khóa: ..."`), báo Ban tổ chức + người đăng ký. Báo chủ sân.
- **Mở khóa**: bỏ khóa, sinh ca lại, mở lại **chỉ** các giải bị khóa theo cơ sở, báo chủ sân + người trong giải.
- **Tạm ngưng** (`IsSuspended`) khác với khóa: hệ thống tự bật khi chủ sân không phản hồi khiếu nại 48 giờ; chỉ nhả khi Admin phân xử xong khiếu nại (luồng Khiếu nại, không nằm ở menu này).
- **Chi tiết**: chủ sân, sân con, tiện ích, ảnh, người duyệt / khóa, `stats` (tổng đơn, đơn sắp tới, đơn hủy, doanh thu, khiếu nại, số giải).
- **Thống kê sân con**: dùng lại đúng hàm dashboard của chủ sân nên số Admin và chủ sân khớp nhau.

### 2.3 Happy case

| # | Tình huống | Kết quả |
|---|---|---|
| F1 | Lọc `approvalStatus=PENDING` | 200, danh sách chờ duyệt |
| F2 | Duyệt cơ sở chờ duyệt | 200 "Đã duyệt cơ sở", chủ sân nhận thông báo, ca được sinh ngay |
| F3 | Từ chối có lý do | 200, `approvalStatus = REJECTED`, chủ sân nhận lý do |
| F4 | Khóa, không hủy đơn | 200 "Đã khóa cơ sở. Còn N đơn sắp tới vẫn giữ nguyên" |
| F5 | Khóa + `cancelUpcomingBookings = true` | 200, các đơn sắp tới hủy + hoàn 100%, giải tại cơ sở tạm hoãn, gói đẩy tin hoàn phần chưa dùng |
| F6 | Mở khóa | 200, giải tạm hoãn mở lại, ca được sinh lại |
| F7 | Xem chi tiết cơ sở đã xóa | 200 (`isDeleted = true`) |
| F8 | Thống kê sân con kỳ 30 ngày | 200, số liệu giống dashboard chủ sân |
| F9 | Gợi ý mua gói đẩy tin cho cơ sở doanh thu thấp | 200, chủ sân nhận thông báo deep-link |

### 2.4 Unhappy case

| # | Tình huống | Đã xử lý | Kết quả |
|---|---|---|---|
| F10 | `status` / `approvalStatus` / `sortBy` sai | Có | 400 nêu giá trị hợp lệ |
| F11 | Cơ sở không tồn tại / đã xóa (duyệt, từ chối, khóa, mở khóa) | Có | 404 |
| F12 | Duyệt cơ sở đã `APPROVED` | Có | 400 "Cơ sở đã được duyệt trước đó" |
| F13 | Từ chối cơ sở đã duyệt | Có | 400 "...hãy dùng chức năng khóa cơ sở" |
| F14 | Từ chối / khóa không nhập lý do | Có | 400 |
| F15 | Khóa cơ sở đang khóa / mở khóa cơ sở không khóa | Có | 400 |
| F16 | Thống kê sân con của cơ sở đã xóa | Có | 400 |
| F17 | Hủy 1 đơn bị lỗi khi khóa cơ sở | Có | Vẫn 200, message "(X đơn hủy lỗi, vui lòng xử lý thủ công)", `failedCancellations = X` |
| F18 | Khóa **không** hủy đơn: khách có đơn sắp tới | **Chưa** | Khách không nhận thông báo nào; đơn vẫn `PAID`, khách tới sân có thể bị từ chối |
| F19 | Khóa **không** hủy đơn: đơn có kèo LFG đang mở | **Chưa** | Kèo vẫn hiện ở tìm kiếm LFG và vẫn nhận người, người lạ trả tiền vào kèo của cơ sở đang bị khóa (`LfgService.SearchAsync`, `ClaimSlotAsync` không kiểm tra cơ sở bị khóa / tạm ngưng). Cơ sở tạm ngưng (`IsSuspended`) cũng bị y như vậy |
| F20 | Duyệt cơ sở đang `REJECTED` (chủ sân chưa sửa lại) | **Lưu ý** | Cho phép (chỉ chặn `APPROVED`). Có thể đúng (Admin đổi ý), cần nhóm chốt |
| F21 | Duyệt cơ sở của chủ sân đã bị khóa tài khoản | **Lưu ý** | Cho phép, không kiểm tra `owner.isActive` |
| F22 | So doanh thu cơ sở ở chi tiết với thống kê sân con | **Lệch số** | `stats.revenue` và `topByRevenue` = tổng `totalAmount` đơn `PAID + CHECKED_IN` (gồm tiền mặt walk-in, không gồm phí hủy giữ lại); thống kê sân con = cách tính dashboard chủ sân. Cùng 1 cơ sở ra 2 con số khác nhau |
| F23 | Tìm cơ sở đang tạm ngưng | **Chưa** | Danh sách không có bộ lọc `isSuspended`, thống kê không đếm cơ sở tạm ngưng (dù danh sách / chi tiết có trả cờ `isSuspended`) |

### 2.5 Đề xuất

- **FA-1 (nên sửa)**: LFG tìm kiếm chỉ hiện kèo của sân con đang nhận đặt (`FacilityRules.IsBookable` và cơ sở không `IsSuspended`); `ClaimSlotAsync` (cá nhân và đội) chặn 400 "Cơ sở đang tạm ngưng / bị khóa". Không đổi API.
- **FA-2 (nên làm)**: Khóa cơ sở mà giữ đơn: gửi thông báo cho người đặt các đơn sắp tới ("Cơ sở X tạm khóa, vui lòng liên hệ chủ sân / chờ Admin xử lý"). Không đổi API.
- **FA-3 (nhỏ)**: Danh sách thêm lọc `isSuspended`; thống kê thêm `suspended`. Thêm trường.
- **FA-4 (nhỏ)**: Chi tiết cơ sở: đổi nhãn / tài liệu `stats.revenue` thành "Giá trị đơn đang hiệu lực" hoặc thêm `stats.ownerRevenue` tính như dashboard chủ sân. Thêm trường, không đổi trường cũ.
- **F20, F21**: chờ nhóm chốt. Nếu chốt "phải chặn" thì thêm 400.

---

## 3. Quản lý đặt sân

### 3.1 API

| Chức năng | API |
|---|---|
| Danh sách | `GET /bookings/admin?facilityId&ownerId&courtId&hostId&isWalkIn&date&dateFrom&dateTo&status&search&page&pageSize` |
| Thống kê | `GET /bookings/admin/statistics?facilityId&ownerId&dateFrom&dateTo` |
| Chi tiết | `GET /bookings/admin/{id}` (hoặc `GET /bookings/{id}` khi người gọi là Admin) |
| Hủy đơn | `POST /bookings/admin/{id}/cancel` body `{ reason?, refundPercentage = 100, lockSlotAfterCancel = false }` |

### 3.2 Đang xử lý như nào

- **Danh sách**: lọc như trên; `date` ưu tiên hơn `dateFrom/dateTo` (ngày giờ Việt Nam, theo giờ chơi); `status` ∈ `PENDING | PAID | CHECKED_IN | CANCELLED`; `search` theo tên / SĐT người đặt, tên cơ sở, tên chủ sân, chuỗi walk-in, mã đơn. Sắp xếp **theo ngày tạo** mới nhất. Trả kèm `totalActiveRevenue`, `paidCount`, `checkedInCount`, `cancelledCount`; mỗi dòng có lý do hủy / số tiền hoàn / phạt gần nhất.
- **Chi tiết**: giống chi tiết của người chơi, `myRole = "Admin"`, khối `lfg` có SĐT người chơi kèo.
- **Thống kê**: số đơn online / walk-in / theo trạng thái, tỷ lệ hủy, tỷ lệ check-in, tổng giá trị, doanh thu online / tại quầy, tiền đã hoàn, tiền phạt giữ lại, top 10 cơ sở, phân bố lý do hủy.
- **Hủy đơn** (`AdminCancelBookingAsync`): khóa dòng đơn; **không giới hạn thời điểm** (dùng để xử lý khiếu nại, kể cả đơn đã chơi / đã chốt tiền). Đơn app: hoàn `refundPercentage`% về ví người đặt; tiền còn giữ thì phần còn lại về chủ sân; tiền đã về chủ sân thì trừ lại ví chủ sân. Đơn walk-in: không hoàn qua ví. Đơn có kèo LFG: hủy kèo, người trong kèo luôn được hoàn 100%. Ca → `Available` hoặc `Maintenance`. Báo người đặt + chủ sân.

### 3.3 Happy case

| # | Tình huống | Kết quả |
|---|---|---|
| B1 | Xem toàn bộ đơn hôm nay | 200 |
| B2 | Lọc đơn walk-in của 1 chủ sân | 200 |
| B3 | Xem thống kê tháng | 200 |
| B4 | Xử lý khiếu nại: hủy đơn, hoàn 50% | 200 "Hoàn 50% = X Điểm", người đặt + chủ sân nhận thông báo |
| B5 | Hủy đơn có kèo LFG | 200, kèo hủy, người trong kèo hoàn 100% |
| B6 | Hủy + khóa ca (`lockSlotAfterCancel`) | Ca → `Maintenance` |

### 3.4 Unhappy case

| # | Tình huống | Đã xử lý | Kết quả |
|---|---|---|---|
| B7 | `status` sai | Có | 400 |
| B8 | `refundPercentage` ngoài 0–100 | Có | 400 |
| B9 | Đơn không tồn tại | Có | 404 |
| B10 | Đơn đã hủy / 2 Admin bấm hủy cùng lúc | Có | 400 "đã được hủy trước đó" (có khóa dòng) |
| B11 | Hủy đơn mà tiền đã về ví chủ sân | Có | Trừ lại ví chủ sân để hoàn |
| B12 | Đơn có kèo LFG đã có người chơi kèo check-in | **Sai số** | `participantCount / checkedInCount` (danh sách) và `participants[]` (chi tiết) còn chứa dòng góp tiền của người chơi kèo, luôn `isCheckedIn = false`. Phía chủ sân đã sửa ở BK-1 ngày 26/11, **phía Admin chưa** |
| B13 | Lọc `status=PAID` rồi xem các ô đếm | **Lưu ý** | Các ô đếm bị lọc theo `status`, không có `pendingCount` (chủ sân đã sửa ở BK-5, Admin chưa) |
| B14 | Thống kê không truyền khoảng ngày | **Hiệu năng** | Tải **toàn bộ** đơn của hệ thống vào bộ nhớ rồi mới đếm; dữ liệu lớn sẽ chậm / tốn RAM |
| B15 | `dateFrom > dateTo` | **Chưa** | 200 rỗng, không báo lỗi |
| B16 | Hủy đơn do khóa cơ sở / kèo LFG vi phạm | **Lưu ý** | Lý do luôn có tiền tố `"[Admin xử lý khiếu nại]"` kể cả khi không phải khiếu nại (VD `"[Admin xử lý khiếu nại] Cơ sở bị khóa: ..."`), người đặt đọc dễ hiểu nhầm |

### 3.5 Đề xuất

- **AB-1 (nên sửa)**: Áp dụng BK-1 cho Admin: danh sách và chi tiết không tính dòng góp tiền của người chơi kèo vào `participants[]`, `participantCount`, `checkedInCount` (dùng lại `LfgShareUserIdsAsync` / `IsLfgShareRow` đã có). Đổi số liệu, không đổi shape.
- **AB-2 (nhỏ)**: Áp dụng BK-5: thêm `pendingCount`, các ô đếm tính trước khi lọc `status`.
- **AB-3 (nên làm)**: Thống kê đếm bằng truy vấn DB (GroupBy) thay vì `ToListAsync()`; khi không truyền ngày thì mặc định 30 ngày gần nhất (giống dashboard). Lưu ý: mặc định 30 ngày là đổi hành vi, cần FE biết.
- **AB-4 (nhỏ)**: `dateFrom > dateTo` → 400.
- **AB-5 (nhỏ)**: Tách tiền tố lý do: chỉ ghi `[Admin xử lý khiếu nại]` khi hủy từ màn khiếu nại / hủy tay; khóa cơ sở ghi `[Cơ sở bị khóa]`, kèo vi phạm ghi `[Kèo LFG vi phạm]`.

---

## 4. Quản lý tìm nhóm chơi (LFG)

### 4.1 API

| Chức năng | API |
|---|---|
| Danh sách | `GET /admin/lfgs?status(all\|open\|filled\|cancelled\|expired)&hostId&facilityId&categoryId&fromDate&toDate&keyword&page&pageSize` |
| Thống kê | `GET /admin/lfgs/statistics` |
| Chi tiết | `GET /admin/lfgs/{cardId}` |
| Hủy kèo | `POST /admin/lfgs/{cardId}/cancel` body `{ reason, cancelBooking = false, bookingRefundPercentage = 100 }` |

### 4.2 Đang xử lý như nào

- `open` = `PENDING` và chưa tới giờ chơi; `expired` = `PENDING` mà đã tới giờ; `filled`, `cancelled` theo trạng thái.
- Danh sách / chi tiết kèm SĐT chủ kèo, số người `ACCEPTED / PENDING`, tiền đang giữ (`heldAmount`), đã chuyển (`releasedAmount`), trạng thái đơn sân, lý do hủy. Chi tiết thêm mọi người tham gia (mọi trạng thái), toàn bộ giao dịch của đơn và của kèo.
- Thống kê: tổng / mở / đủ người / hủy / quá hạn, tỷ lệ lấp đầy kèo và suất, tiền đang giữ, top 5 môn.
- **Hủy kèo**:
  - `cancelBooking = true`: gọi luồng hủy đơn của Admin (mục 3) → hủy cả đơn sân (hoàn chủ kèo theo `bookingRefundPercentage`) + hủy kèo (người tham gia hoàn 100%).
  - `cancelBooking = false`: khóa dòng kèo, chỉ hủy kèo: người `ACCEPTED` được mở khóa 100% tiền đang giữ; phần đã chuyển vào tiền sân (người chơi đã check-in) thì **trừ ví chủ kèo** (cho phép âm). Chủ kèo giữ sân. Báo mọi người.

### 4.3 Happy case

| # | Tình huống | Kết quả |
|---|---|---|
| L1 | Xem kèo đang mở hôm nay | 200 |
| L2 | Xem chi tiết kèo, dòng tiền | 200, có giao dịch `Source = LFG / BOOKING` |
| L3 | Kèo đăng nội dung vi phạm, chỉ hủy kèo | 200 "Đã hủy kèo, hoàn X Điểm cho N người. Đơn đặt sân của chủ kèo được giữ nguyên." |
| L4 | Kèo lừa đảo, hủy cả đơn sân, hoàn chủ kèo 0% | 200, chủ kèo không được hoàn, người tham gia hoàn 100% |

### 4.4 Unhappy case

| # | Tình huống | Đã xử lý | Kết quả |
|---|---|---|---|
| L5 | `status` sai / `fromDate > toDate` | Có | 400 |
| L6 | Không nhập lý do / `bookingRefundPercentage` ngoài 0–100 | Có | 400 |
| L7 | Kèo không tồn tại | Có | 404 |
| L8 | Kèo đã hủy / 2 Admin hủy cùng lúc | Có | 400 (có khóa dòng) |
| L9 | `cancelBooking = true` nhưng đơn sân đã hủy | Có | 400 "Không thể hủy đơn đặt sân của kèo: ..." |
| L10 | **Chỉ hủy kèo** khi trận **đã đá xong / đã chốt tiền** | **Chưa** | Không chặn theo thời gian: người đã chơi vẫn được hoàn 100%, phần tiền đó trừ vào ví chủ kèo (có thể âm). Hủy nhầm 1 kèo cũ là mất tiền chủ kèo |
| L11 | Kèo ở cơ sở bị khóa / tạm ngưng vẫn nhận người | **Chưa** | Xem F19 / FA-1 |

### 4.5 Đề xuất

- **AL-1 (nên sửa)**: `cancelBooking = false` mà kèo **đã tới giờ chơi** → 400 "Kèo đã tới giờ chơi, hoàn tiền phải xử lý qua khiếu nại". Nếu nhóm muốn Admin vẫn làm được thì thêm cờ `force = true` (thêm trường) và message ghi rõ số tiền sẽ trừ ví chủ kèo.
- **FA-1** (mục 2) xử lý luôn L11.

---

## 5. Quản lý giải đấu

### 5.1 API

| Chức năng | API |
|---|---|
| Danh sách | `GET /admin/tournaments?keyword&status(OPEN\|IN_PROGRESS\|FINISHED\|CANCELLED)&facilityId&ownerId&isLocked&approvalStatus(APPROVED\|PENDING\|PENDING_OWNER\|PENDING_ADMIN\|REJECTED)&page&pageSize` |
| Thống kê | `GET /admin/tournaments/statistics` |
| Chi tiết, bracket, người tham gia | Dùng API công khai `GET /tournaments/{id}`, `/tournaments/{id}/participants`... (Admin xem được giải khóa) |
| Duyệt / từ chối yêu cầu tổ chức | `PATCH /admin/tournaments/{id}/approve`, `PATCH /admin/tournaments/{id}/reject` body `{ reason }` |
| Khóa / mở khóa | `PATCH /admin/tournaments/{id}/lock` body `{ reason }`, `PATCH /admin/tournaments/{id}/unlock` |
| Hủy giải | `PATCH /admin/tournaments/{id}/cancel` body `{ reason, rentRefundPercent? }` |
| Chốt giải quá hạn | `POST /admin/tournaments/{id}/settle-overdue` body `{ action: PAY_ORGANIZER \| REFUND_PLAYERS, note? }` |
| Thao tác thay Ban tổ chức | Các API `/tournaments/{id}/...` có `User.IsInRole("Admin")`: loại người tham gia, check-in, nhập tỉ số, xếp lịch, giải khiếu nại trận... |

### 5.2 Đang xử lý như nào

- **Duyệt yêu cầu của người chơi**: người chơi gửi → `PENDING_OWNER` → chủ sân đồng ý → `PENDING_ADMIN` → Admin duyệt (`APPROVED`, khóa các ca Ban tổ chức chọn còn trống, trả `courtReservation.conflicts` cho ca không khóa được, báo Ban tổ chức + chủ sân). Từ chối được ở **mọi** cấp chờ duyệt: trả ca đang giữ, hoàn tiền thuê. Hạn duyệt 24 giờ (`approvalDeadline`), quá hạn job tự từ chối. Khóa dòng giải nên duyệt trùng lúc Ban tổ chức rút / job hết hạn trả 409.
- **Khóa**: ẩn khỏi danh sách công khai, ngừng nhận đăng ký / lời mời; Ban tổ chức (không phải Admin) không nhập tỉ số được. Báo Ban tổ chức.
- **Hủy**: hoàn lệ phí người chơi, trả quỹ thưởng chưa dùng, trả ca; tiền thuê ca chưa đá hoàn cho Ban tổ chức `rentRefundPercent` (mặc định 100% khi Admin hủy hộ). Không tính vi phạm cho Ban tổ chức.
- **Chốt quá hạn**: giải quá ngày kết thúc 48 giờ chưa có kết quả → job đặt `awaitingAdminSettlementAt`, trả ca, báo mọi Admin. Admin chọn `PAY_ORGANIZER` (chuyển lệ phí trừ phí nền tảng, `FINISHED`) hoặc `REFUND_PLAYERS` (hoàn 100% lệ phí, `CANCELLED`, kết thúc gói đẩy tin).
- **Thống kê**: số giải theo trạng thái, bị khóa, tổng người tham gia, lệ phí đã chuyển / đã hoàn, quỹ thưởng đang giữ / đã trả, top 5 cơ sở.

### 5.3 Happy case

| # | Tình huống | Kết quả |
|---|---|---|
| T1 | Lọc `approvalStatus=PENDING_ADMIN` | 200 |
| T2 | Duyệt yêu cầu, các ca chọn còn trống | 200 "Đã duyệt... Đã khóa N ca sân...", Ban tổ chức + chủ sân nhận thông báo |
| T3 | Từ chối có lý do | 200, ca trả lại, tiền thuê hoàn |
| T4 | Khóa giải vi phạm / mở khóa | 200 |
| T5 | Admin hủy giải, hoàn thuê 100% | 200, người chơi được hoàn lệ phí |
| T6 | Chốt giải quá hạn `PAY_ORGANIZER` / `REFUND_PLAYERS` | 200 |

### 5.4 Unhappy case

| # | Tình huống | Đã xử lý | Kết quả |
|---|---|---|---|
| T7 | `status` / `approvalStatus` sai | Có | 400 |
| T8 | Giải không tồn tại | Có | 404 |
| T9 | Duyệt giải không ở `PENDING_ADMIN` (VD chủ sân chưa đồng ý) | Có | 400 |
| T10 | Duyệt quá hạn 24 giờ | Có | 400 |
| T11 | Duyệt trùng lúc Ban tổ chức rút yêu cầu | Có | 409 "vui lòng tải lại" |
| T12 | Ca Ban tổ chức chọn đã có khách đặt | Có | Vẫn duyệt, trả `courtReservation.conflicts` |
| T13 | Khóa / từ chối / hủy không lý do, lý do > 500 ký tự | Có | 400 |
| T14 | Khóa giải đang khóa / mở khóa giải không khóa | Có | 400 |
| T15 | Hủy giải đã hủy / đã kết thúc / đã chốt | Có | 400 |
| T16 | `rentRefundPercent` ngoài 0–100 | Có | 400 |
| T17 | Chốt giải không ở trạng thái chờ chốt / `action` sai | Có | 400 |
| T18 | **Mở khóa giải bị khóa theo cơ sở** trong khi cơ sở **vẫn khóa** | **Chưa** | Giải hiện lại và nhận đăng ký ở cơ sở đang khóa |
| T19 | Khóa / mở khóa giải: người đã đăng ký | **Chưa** | Chỉ Ban tổ chức nhận thông báo (khóa theo cơ sở thì có báo người đăng ký, khóa riêng giải thì không) |
| T20 | Khóa giải đã `FINISHED` / `CANCELLED` | **Chưa** | Cho phép, vô nghĩa và làm giải biến khỏi lịch sử công khai |
| T21 | Thứ tự danh sách | **Sai** | Sắp theo `isLocked` rồi `id` (Guid) → thứ tự gần như ngẫu nhiên, không theo ngày tạo. `keyword` chỉ tìm tên giải / cơ sở, không tìm Ban tổ chức |
| T22 | Admin tìm giải **chờ chốt quá hạn** | **Chưa** | Không có bộ lọc `awaitingAdminSettlementAt`; thống kê không đếm giải chờ chốt / chờ Admin duyệt. Admin chỉ biết qua thông báo |
| T23 | Ô thống kê "Đang mở" (`open`) | **Lệch số** | Đếm theo `status = OPEN`, gồm cả giải đang chờ duyệt và **đã bị từ chối** (từ chối chỉ đổi `approvalStatus`, `status` vẫn `OPEN`) |
| T24 | Hai API hủy giải cho Admin | **Lưu ý** | `PATCH /admin/tournaments/{id}/cancel` (có `rentRefundPercent`) và `PATCH /tournaments/{id}/cancel-tournament` (Admin gọi = hoàn thuê 100%). Kết quả giống nhau khi không truyền %, FE nên chỉ dùng API admin |

### 5.5 Đề xuất

- **AT-1 (nên sửa)**: Mở khóa giải có `lockReason` bắt đầu bằng `"Tạm hoãn do cơ sở bị khóa"` mà cơ sở còn `isLocked` → 400 "Cơ sở đang bị khóa, hãy mở khóa cơ sở".
- **AT-2 (nên làm)**: Khóa / mở khóa giải báo cả người đã đăng ký (dùng lại cách của `SetFacilityTournamentsLockAsync`).
- **AT-3 (nhỏ)**: Chỉ khóa giải `OPEN / IN_PROGRESS` (400 với giải đã kết thúc / đã hủy).
- **AT-4 (nhỏ)**: Danh sách sắp `isLocked` rồi `createdAt` mới nhất; `keyword` tìm thêm tên Ban tổ chức.
- **AT-5 (nên làm)**: Danh sách thêm lọc `awaitingSettlement=true`; thống kê thêm `pendingAdminApproval`, `awaitingSettlement`, `rejected`; `open` chỉ đếm giải `APPROVED`. **Lưu ý**: sửa `open` là đổi ý nghĩa trường cũ.
- **T24**: không sửa BE, chỉ ghi chú FE.

---

## 6. Quản lý đội

### 6.1 API

| Chức năng | API |
|---|---|
| Danh sách | `GET /admin/teams?keyword&captainId&status(all\|active\|locked\|disbanded)&page&pageSize` |
| Thống kê | `GET /admin/teams/statistics` |
| Chi tiết (kể cả đã giải tán) | `GET /admin/teams/{id}` |
| Khóa | `PATCH /admin/teams/{id}/lock` body `{ reason }` |
| Mở khóa | `PATCH /admin/teams/{id}/unlock` |
| Giải tán | `DELETE /admin/teams/{id}` body `{ reason? }` |
| Loại đội khỏi giải (khi cần giải tán) | `DELETE /tournaments/{tournamentId}/participants/{participantId}` (Admin được phép) |

### 6.2 Đang xử lý như nào

- **Khóa**: đội không đăng ký giải, không mời / nhận thành viên, không sửa thông tin, không nhận kèo đội; hủy lời mời đang chờ; báo đội trưởng. Đội vẫn ở trong các giải đã đăng ký.
- **Mở khóa**: báo đội trưởng.
- **Giải tán** (xóa mềm, giữ lịch sử giải): chặn nếu đội còn trong giải chưa kết thúc (chưa hoàn tiền) hoặc đang có kèo đội chờ đội khác nhận. Xóa thành viên, hủy lời mời, báo mọi thành viên.
- **Thống kê**: tổng, đang hoạt động, bị khóa, đã giải tán, mới trong tháng, đang thi đấu, trung bình thành viên.

### 6.3 Happy case

| # | Tình huống | Kết quả |
|---|---|---|
| D1 | Lọc đội bị khóa | 200 |
| D2 | Khóa đội tên phản cảm | 200 "Đã khóa đội và hủy N lời mời đang chờ.", đội trưởng nhận thông báo |
| D3 | Mở khóa | 200 |
| D4 | Giải tán đội không còn giải / kèo | 200, mọi thành viên nhận thông báo |

### 6.4 Unhappy case

| # | Tình huống | Đã xử lý | Kết quả |
|---|---|---|---|
| D5 | `status` sai | Có | 400 |
| D6 | Đội không tồn tại / đã giải tán | Có | 404 |
| D7 | Khóa không lý do | Có | 400 |
| D8 | Khóa đội đang khóa / mở khóa đội không khóa | Có | 409 |
| D9 | Giải tán đội còn trong giải chưa kết thúc | Có | 400 "...Hãy khóa đội và loại đội khỏi giải trước." |
| D10 | Giải tán đội có kèo đội đang chờ | Có | 400 "...Hãy hủy kèo đội trước." |
| D11 | Ai mở khóa / giải tán, vì sao | **Chưa** | Mở khóa không ghi Admin; giải tán không lưu người thực hiện và lý do (lý do chỉ nằm trong thông báo). Không truy vết được |
| D12 | Thành viên đội khi đội bị khóa | **Chưa** | Chỉ đội trưởng nhận thông báo |
| D13 | Đội là đội nhận (challenger) của kèo đội đã đủ người, sắp đá | **Lưu ý** | Giải tán không chặn; thành viên vẫn ở trong kèo nên trận vẫn diễn ra, nhưng hiển thị đội đã giải tán |
| D14 | Ô "mới trong tháng" | **Lệch số** | Đếm cả đội đã giải tán, trong khi `totalTeams` không đếm |

### 6.5 Đề xuất

- **TM-1 (nên làm)**: Ghi `AuditLog` cho khóa / mở khóa / giải tán (người, lý do). Không cần migration, không đổi API. Controller truyền `adminId` cho mở khóa / giải tán.
- **TM-2 (nhỏ)**: Khóa / mở khóa báo cả thành viên.
- **TM-3 (nhỏ)**: Giải tán chặn thêm kèo đội `FILLED` chưa tới giờ mà đội là chủ kèo hoặc đội nhận (400 "Đội đang có kèo sắp đá").
- **TM-4 (nhỏ)**: `newTeamsThisMonth` chỉ đếm đội chưa giải tán.

---

## 7. Elo & trình độ

### 7.1 API

| Chức năng | API |
|---|---|
| Khảo sát theo trạng thái bằng chứng | `GET /admin/ratings/assessments?evidenceStatus(NONE\|PENDING\|APPROVED\|REJECTED\|ALL, mặc định PENDING)&userId&sportCategoryId` |
| Duyệt / từ chối bằng chứng | `POST /admin/ratings/assessments/{id}/review` body `{ approve, note? }` |
| Hồ sơ Elo bị gắn cờ | `GET /admin/ratings/flagged` |
| Bỏ cờ | `POST /admin/ratings/{ratingId}/clear-flag` body `{ note? }` |
| Phạt khai gian | `POST /admin/ratings/{ratingId}/penalize` body `{ reason, newRating?, reportId? }` |
| Hồ sơ trình độ 1 người | `GET /admin/ratings/users/{userId}` |
| Bộ câu hỏi | `GET /admin/ratings/questions?scoringRule`, `POST`, `PUT /questions/{id}`, `DELETE /questions/{id}` |

### 7.2 Đang xử lý như nào

- **Khảo sát toàn diện** mỗi môn → Elo khởi đầu 1000–1600; **tối đa 1400** nếu chưa có bằng chứng được duyệt. Người chơi nộp ảnh bằng chứng khi điểm vượt trần → `evidenceStatus = PENDING`, không làm lại được tới khi Admin xử lý.
- **Duyệt**: `APPROVED`, Elo lên theo điểm khảo sát (chưa đá trận tính Elo thì đặt bằng điểm khảo sát; đã đá thì cộng phần chênh). Đồng bộ trình độ hiển thị. **Từ chối**: `REJECTED`, giữ Elo.
- **Gắn cờ** tự động: câu trả lời mâu thuẫn, hoặc ≥ 3 người cùng chơi đánh giá lệch 1 phía (tự chỉnh ±50 Elo 1 lần).
- **Bỏ cờ**: ghi `AuditLog`. **Phạt khai gian** (chỉ Elo cá nhân): đặt lại Elo (tùy chọn, 0–3000), khóa khảo sát môn đó, trừ 20 Fair Play, bỏ cờ, ghi `AuditLog`.
- **Bộ câu hỏi**: sửa / thêm / xóa tăng `formVersion`; khảo sát đã làm giữ nguyên Elo.

### 7.3 Happy case

| # | Tình huống | Kết quả |
|---|---|---|
| E1 | Mở danh sách bằng chứng chờ duyệt | 200, cũ nhất trước |
| E2 | Duyệt bằng chứng hợp lệ | 200 "Đã duyệt bằng chứng, Elo khởi đầu được cập nhật." |
| E3 | Từ chối bằng chứng | 200, Elo giữ nguyên |
| E4 | Xem hồ sơ bị gắn cờ, xác nhận hợp lệ | 200 "Đã bỏ cờ..." |
| E5 | Phạt khai gian, đặt Elo về 1100 | 200 "Đã phạt khai gian: Elo X → 1100, trừ 20 điểm Fair Play, khóa khảo sát môn này." |
| E6 | Thêm / sửa / xóa câu hỏi | 201 / 200, `formVersion` tăng |

### 7.4 Unhappy case

| # | Tình huống | Đã xử lý | Kết quả |
|---|---|---|---|
| E7 | Duyệt khảo sát không có bằng chứng chờ duyệt / đã duyệt | Có | 400 |
| E8 | Khảo sát / hồ sơ Elo / câu hỏi không tồn tại | Có | 404 |
| E9 | Bỏ cờ hồ sơ không bị gắn cờ | Có | 400 |
| E10 | Phạt Elo đội / phạt lần 2 cùng môn / không lý do / `newRating` ngoài 0–3000 | Có | 400 |
| E11 | Câu hỏi sai mã / loại / đáp án | Có | 400 |
| E12 | **Người chơi không biết kết quả** duyệt / từ chối bằng chứng, bị phạt, bị hệ thống chỉnh ±50 Elo | **Chưa** | `SkillRatingService` không gửi thông báo nào. Người chơi bị trừ 20 Fair Play và khóa khảo sát mà không được báo |
| E13 | Duyệt bằng chứng khi môn đó đã bị phạt (khóa khảo sát) hoặc chưa có hồ sơ Elo | **Sai message** | `APPROVED` nhưng Elo không đổi, message vẫn "Elo khởi đầu được cập nhật" |
| E14 | Hai Admin duyệt cùng 1 bằng chứng cùng lúc | **Chưa** | Không khóa dòng, có thể cộng Elo 2 lần; duyệt bằng chứng cũng không ghi `AuditLog` (bỏ cờ / phạt thì có) |
| E15 | `evidenceStatus` sai (VD `PENDINGG`) | **Chưa** | 200 rỗng thay vì 400 |
| E16 | Nhiều hơn 200 khảo sát / hồ sơ bị gắn cờ | **Chưa** | Cắt cứng 200 dòng, không phân trang, không lọc môn / người ở `flagged` |
| E17 | `GET users/{userId}` với người không tồn tại | **Chưa** | 200 với `onboarding = null`, `ratings = []` |
| E18 | Phạt nhầm | **Chưa** | Không có API gỡ khóa khảo sát (cần nhóm chốt có cho gỡ không) |

### 7.5 Đề xuất

- **EL-1 (nên sửa)**: Gửi thông báo (`type = SKILL_RATING` hoặc dùng `SYSTEM`, `referenceType = SPORT_RATING`, `referenceId = ratingId / assessmentId`) khi: duyệt / từ chối bằng chứng (kèm ghi chú), phạt khai gian (Elo trước / sau, trừ Fair Play, khóa khảo sát), hệ thống tự chỉnh ±50 Elo.
- **EL-2 (nhỏ)**: Duyệt bằng chứng khi hồ sơ đã khóa khảo sát → 400 "Người chơi đã bị phạt khai gian ở môn này"; chưa có hồ sơ thì message nói rõ "chưa có Elo để cập nhật".
- **EL-3 (nhỏ)**: Duyệt bằng chứng khóa dòng (`FOR UPDATE`) và ghi `AuditLog` `REVIEW_SKILL_EVIDENCE`.
- **EL-4 (nhỏ)**: `evidenceStatus` sai → 400; `GET users/{userId}` người không tồn tại → 404.
- **EL-5 (nên làm khi dữ liệu nhiều)**: Thêm `page / pageSize` cho `assessments` và `flagged`, lọc `sportCategoryId` cho `flagged`. **Đổi shape** (`data` từ mảng thành `{ items, totalItems }`) → phải làm cùng FE, hoặc giữ mảng và chỉ thêm tham số.
- **E18**: chờ nhóm chốt; nếu có thì thêm `POST /admin/ratings/{ratingId}/unlock-assessment`.

---

## 8. Tổng hợp vấn đề và đề xuất sửa

| Mã | Menu | Vấn đề | Mức | Đổi API? | FE ảnh hưởng |
|---|---|---|---|---|---|
| | | **Tất cả các dòng dưới: Đã sửa 27/11** (FA-4: chỉ đổi nhãn ở FE) | | | |
| FA-1 | Cơ sở / LFG | Kèo ở cơ sở bị khóa / tạm ngưng vẫn hiện và nhận người | Cao | Không (thêm chặn) | Có – hiện lỗi mới |
| AL-1 | LFG | Admin hủy kèo đã đá xong → hoàn người đã chơi, trừ ví chủ kèo | Cao | Thêm 400 (+ tùy chọn `force`) | Có – xử lý 400 / thêm ô xác nhận |
| AB-1 | Đặt sân | Số người / check-in sai với đơn kèo LFG (chưa áp BK-1) | Trung bình | Đổi số liệu | Có – kiểm tra hiển thị |
| AT-1 | Giải đấu | Mở khóa giải khi cơ sở vẫn khóa | Trung bình | Thêm 400 | Có – hiện lỗi |
| EL-1 | Elo | Không báo người chơi khi duyệt / từ chối / phạt | Trung bình | Thêm thông báo | Có – app người chơi xử lý thông báo mới |
| AT-5 | Giải đấu | Không lọc / đếm giải chờ chốt, `open` đếm cả giải bị từ chối | Trung bình | Thêm trường + đổi ý nghĩa `open` | Có – thêm tab / ô đếm |
| AB-3 | Đặt sân | Thống kê tải toàn bộ đơn vào RAM | Trung bình | Mặc định 30 ngày | Có – truyền ngày rõ ràng |
| FA-2 | Cơ sở | Khóa cơ sở giữ đơn: khách không được báo | Trung bình | Thêm thông báo | Không |
| CM-1 | Chung | Badge menu chỉ có cơ sở chờ duyệt | Trung bình | Thêm trường `pending.*` | Có – dùng trường mới cho badge |
| TM-1 | Đội | Không truy vết mở khóa / giải tán | Thấp | Không | Không |
| AT-2 | Giải đấu | Khóa giải không báo người đăng ký | Thấp | Thêm thông báo | Không |
| AT-3 | Giải đấu | Khóa được giải đã kết thúc / hủy | Thấp | Thêm 400 | Có – ẩn nút |
| AT-4 | Giải đấu | Thứ tự danh sách ngẫu nhiên, `keyword` thiếu Ban tổ chức | Thấp | Đổi thứ tự | Không |
| AB-2 | Đặt sân | Ô đếm bị lọc theo status, thiếu `pendingCount` | Thấp | Thêm trường (+ đổi ý nghĩa) | Tùy chọn |
| AB-4, AB-5 | Đặt sân | `dateFrom > dateTo`, tiền tố lý do hủy | Thấp | Thêm 400 / đổi chữ | Không |
| FA-3, FA-4 | Cơ sở | Lọc tạm ngưng, nhãn doanh thu | Thấp | Thêm trường | Tùy chọn |
| TM-2, TM-3, TM-4 | Đội | Thông báo thành viên, chặn giải tán khi có kèo sắp đá, số đếm | Thấp | Thêm 400 | Có – hiện lỗi |
| EL-2 → EL-5 | Elo | Message sai, khóa dòng, 400/404, phân trang | Thấp | Thêm 400/404 (EL-5 có thể đổi shape) | Có nếu làm EL-5 |
| F20, F21, E18 | – | Duyệt lại cơ sở bị từ chối, duyệt / mở khóa cơ sở khi chủ sân bị khóa, gỡ phạt khai gian | Đã chốt: chặn F20, F21; làm E18 | Thêm 400; API mới `POST /admin/ratings/{ratingId}/revoke-penalty` | Có – ẩn nút, nút Gỡ phạt |

**CM-1 (chi tiết)**: thêm vào `GET /admin/dashboard` → `pending`: `tournamentApprovals` (giải `PENDING_ADMIN`), `tournamentSettlements` (giải chờ chốt), `skillEvidence` (bằng chứng `PENDING`), `flaggedRatings`. Chỉ thêm trường.

Không phát hiện lỗi phân quyền (mọi API đều `Roles = "Admin"`). Các thao tác tiền (hủy đơn, hủy kèo, duyệt / hủy / chốt giải) đều khóa dòng và chạy trong transaction.

Thứ tự đề xuất làm BE: FA-1 → AL-1 → AB-1 → AT-1 → EL-1 → AT-5 + CM-1 → AB-3 → FA-2 → phần còn lại. Mỗi mục kèm test trong `SEP490_SPORTNEXUS.Tests` (đặt tên `AdminOperationFixTests.cs`). Không cần migration.

---

## 9. Ảnh hưởng FE và việc FE cần làm sau khi BE sửa

> BE đã sửa. Hướng dẫn chi tiết cho FE (request / response, message, checklist): `docs/FE_VAN_HANH_ADMIN.md`. Mục dưới giữ lại bản tóm tắt lúc đề xuất. Bổ sung khi sửa: kèo gợi ý (`GET /lfgs/recommended`) cũng ẩn kèo ở cơ sở bị khóa; chi tiết đơn Admin dùng chung dữ liệu với màn chủ sân (thêm giờ check-in / trễ).

### 9.1 Bắt buộc khi BE làm

| Đề xuất BE | FE cần làm |
|---|---|
| **FA-1** | App người chơi: nhận kèo có thể trả 400 "Cơ sở đang tạm ngưng / bị khóa" → hiện `message`, tải lại danh sách kèo. Admin: không đổi. |
| **AL-1** | Màn chi tiết kèo (Admin), nút "Hủy kèo": nếu kèo đã tới giờ chơi (`startTime <= now`) và chọn "chỉ hủy kèo" thì ẩn / làm mờ, gợi ý xử lý qua khiếu nại. Nếu BE làm `force`: thêm hộp xác nhận "Người đã chơi vẫn được hoàn, X Điểm sẽ trừ ví chủ kèo" rồi gửi `force: true`. Luôn hiện `message` khi nhận 400. |
| **AB-1** | Màn danh sách / chi tiết đơn Admin: `participantCount`, `checkedInCount`, `participants[]` sẽ **không còn** người chơi kèo LFG. Hiện người chơi kèo **chỉ** từ `data.lfg.participants[]`. Bỏ mọi chỗ FE tự cộng / tự lọc. |
| **AT-1** | Nút "Mở khóa giải": nếu `lockReason` bắt đầu bằng "Tạm hoãn do cơ sở bị khóa" thì đổi thành link tới cơ sở ("Mở khóa cơ sở để tiếp tục giải"). Nhận 400 thì hiện `message`. |
| **EL-1** | App người chơi: xử lý thông báo mới về Elo (bấm vào mở màn trình độ / khảo sát của môn). Admin: không đổi. |
| **AT-5** | Màn Quản lý giải đấu: thêm tab / bộ lọc "Chờ chốt" (`awaitingSettlement=true`) có nút "Chốt giải" gọi `settle-overdue`; ô thống kê dùng `pendingAdminApproval`, `awaitingSettlement`, `rejected`. Ô "Đang mở" sẽ **giảm** (chỉ còn giải đã duyệt). |
| **AB-3** | Màn thống kê đặt sân: luôn gửi `dateFrom / dateTo` (mặc định 30 ngày trên UI); nếu không gửi BE tự lấy 30 ngày, không còn là "toàn thời gian". |
| **CM-1** | Badge menu "Quản lý giải đấu" = `pending.tournamentApprovals + pending.tournamentSettlements`; "Elo & trình độ" = `pending.skillEvidence + pending.flaggedRatings`; "Quản lý cơ sở" giữ `pending.facilityApprovals`. Bỏ các lệnh gọi danh sách chỉ để đếm. |

### 9.2 Nên làm khi BE thêm trường / chặn thêm (không làm cũng không lỗi)

| Đề xuất BE | FE nên làm |
|---|---|
| **AT-3** | Ẩn nút "Khóa" với giải `FINISHED / CANCELLED`. |
| **AB-2** | Dùng các ô đếm làm số trên tab trạng thái, thêm tab "Chờ góp tiền" (`pendingCount`). |
| **FA-3** | Thêm bộ lọc "Đang tạm ngưng" (`isSuspended=true`) và ô thống kê `suspended`. |
| **FA-4** | Đổi nhãn "Doanh thu" ở chi tiết cơ sở theo trường mới. |
| **TM-3** | Nút "Giải tán": hiện `message` 400 khi đội có kèo sắp đá. |
| **EL-2, EL-4** | Hiện `message` 400 / 404. |
| **EL-5** | Chỉ khi BE đổi shape: đọc `data.items`, thêm phân trang. |

### 9.3 Ghi chú FE cho hiện trạng (không phụ thuộc BE sửa)

- **Giải tán đội** dùng `DELETE` **có body** `{ reason }`: với axios phải truyền `axios.delete(url, { data: { reason } })`, không phải tham số thứ 2.
- **Hủy giải**: chỉ dùng `PATCH /admin/tournaments/{id}/cancel` (có ô `% hoàn tiền thuê sân`, bỏ trống = 100%). Không dùng `/tournaments/{id}/cancel-tournament` ở màn Admin.
- **Giải tán đội bị chặn vì đang trong giải**: hiện danh sách `tournaments[]` từ chi tiết đội, mỗi giải có nút "Loại đội khỏi giải" gọi `DELETE /tournaments/{tournamentId}/participants/{participantId}` (`participantId` có trong `tournaments[].participantId`).
- **Khóa cơ sở**: sau khi khóa, hiện `data.upcomingBookings`, `cancelledBookings`, `failedCancellations`, `postponedTournaments`, `promotionRefunded`. `failedCancellations > 0` thì gợi ý mở màn Quản lý đặt sân lọc `facilityId` + `status=PAID` để hủy tay.
- **Duyệt giải**: hiện `data.courtReservation.conflicts` (ca không khóa được) sau khi duyệt.
- **Cơ sở tạm ngưng** (`isSuspended = true`) khác **bị khóa** (`isLocked`): hiện 2 nhãn khác nhau; tạm ngưng không có nút mở ở màn này, phải xử lý khiếu nại.

### 9.4 Checklist FE (sau khi BE sửa)

- [ ] App người chơi: xử lý 400 khi nhận kèo ở cơ sở bị khóa (FA-1)
- [ ] Màn kèo Admin: chặn / xác nhận hủy kèo đã đá (AL-1)
- [ ] Màn đơn Admin: lấy người chơi kèo từ `lfg.participants` (AB-1)
- [ ] Màn giải Admin: nút mở khóa giải tạm hoãn theo cơ sở (AT-1), tab "Chờ chốt" + ô đếm mới (AT-5)
- [ ] App người chơi: thông báo Elo (EL-1)
- [ ] Thống kê đặt sân luôn gửi khoảng ngày (AB-3)
- [ ] Badge menu dùng `pending.*` mới (CM-1)
- [ ] (Tùy chọn) AT-3, AB-2, FA-3, FA-4, TM-3, EL-2, EL-4, EL-5

### 9.5 Kiểm thử nhanh trên FE (sau khi BE sửa)

1. Khóa cơ sở có 1 đơn kèo LFG đang mở, không hủy đơn → người chơi khác không thấy kèo ở tìm kiếm, mở link kèo bấm "Tham gia" nhận 400.
2. Kèo đã đá xong hôm qua → Admin bấm "Chỉ hủy kèo" → 400, ví chủ kèo không đổi.
3. Đơn kèo LFG 4 người, 3 người chơi kèo đã check-in → danh sách đơn Admin không còn hiện "1/4 đã check-in".
4. Khóa cơ sở có giải đang mở → Admin bấm mở khóa giải → 400; mở khóa cơ sở → giải tự mở lại.
5. Duyệt / từ chối 1 bằng chứng Elo → người chơi nhận thông báo.
6. Có 1 giải quá hạn chưa có kết quả → badge "Quản lý giải đấu" tăng, tab "Chờ chốt" có giải đó, chốt xong badge giảm.
