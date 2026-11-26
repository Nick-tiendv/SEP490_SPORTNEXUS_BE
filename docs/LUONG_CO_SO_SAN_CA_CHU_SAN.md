# Luồng Cơ sở – Sân & Giá – Ca sân của chủ sân

> Rà soát code ngày 26/11/2026, nhánh `feature/SCRUM-40-Fix-LFG-Cancel-Booking`.
>
> **Cập nhật 26/11/2026: đã sửa cả 9 vấn đề ở mục 6** (6.2 theo cách a). Test: `SEP490_SPORTNEXUS.Tests/FacilityCourtSlotFixTests.cs`. Việc FE cần làm: `docs/FE_CO_SO_SAN_CA.md`. Mục 3 – 5 mô tả hành vi trước khi sửa; thay đổi so với mô tả đó xem file FE.
>
> Code: `FacilityController`, `CourtController`, `CourtSlotController`, `PricePeriodController`; `FacilityService`, `CourtService`, `CourtSlotService`, `PricePeriodService`; `Helpers/FacilityRules`, `SlotPriceRules`, `PricePeriodRules`, `SlotHoldRules`; `BackgroundJobs/SlotAutoGenerateWorker`.

## 1. Tóm tắt

- Luồng của chủ sân **đã đủ chức năng**: tạo / sửa / đóng cơ sở, ảnh, tiện ích; thêm / sửa / xóa sân con; bảng giá giờ vàng; đợt giá Lễ / Tết; sinh ca thủ công, tự sinh ca, áp dụng lại cấu hình; khóa / mở / đổi giá / xóa ca (lẻ và hàng loạt); lịch ngày / tuần.
- Phần lớn UnhappyCase đã được chặn và có message tiếng Việt rõ ràng (mục 3 – 5).
- Phát hiện **9 vấn đề** (mục 6). Nặng nhất:
  1. **Khóa / xóa / đổi giá ca không khóa dòng**: chủ sân thao tác đúng lúc khách đang đặt có thể ghi đè ca `Booked` thành `Maintenance` hoặc xóa ca đã có đơn.
  2. **Xóa hết ca 1 ngày thì job tự sinh lại** sau tối đa 6 giờ. Chủ sân xóa ca ngày nghỉ lễ thì ca quay lại và khách đặt được.
  3. **Admin duyệt cơ sở không sinh ca ngay**: cơ sở mới duyệt không có ca nào tới 6 giờ nếu chủ sân không bấm sinh ca.
- Ảnh hưởng FE: 3 vấn đề cần FE sửa sau khi BE sửa (mục 7). Các vấn đề còn lại BE sửa xong là chạy, FE không phải làm gì.

## 2. Mô hình và trạng thái

```
Facility (cơ sở, 1 chủ sân)        Status: ACTIVE | INACTIVE
  │                                ApprovalStatus: PENDING | APPROVED | REJECTED
  │                                IsLocked (Admin khóa), IsSuspended (khiếu nại quá 48h), IsDeleted (chủ sân đóng)
  ├── FacilityPricePeriod (đợt giá Lễ / Tết / Sale)
  └── Court (sân con, 1 môn)        Status: ACTIVE | MAINTENANCE | INACTIVE
        │                          DefaultPrice, SlotMinutes, PriceRulesJson (giờ vàng)
        └── CourtSlot (ca)          Status: Available | Locking | Booked | Maintenance | Reserved
```

Điều kiện nhận đặt (`FacilityRules.IsBookable`): sân con `ACTIVE` + cơ sở chưa xóa, `ACTIVE`, `APPROVED`, không bị khóa. Ngoài ra đặt sân còn chặn cơ sở `IsSuspended` (trong `BookingService`).

Giá 1 ca khi sinh (ưu tiên từ trên xuống):

1. Đợt giá đặc biệt (`FacilityPricePeriod`) khớp ngày + sân + khung giờ.
2. Bảng giá giờ vàng của sân con (quy tắc **khớp đầu tiên** thắng).
3. `Price` truyền khi sinh ca thủ công, không có thì `Court.DefaultPrice`.

Thời lượng ca: `Court.SlotMinutes`, chưa đặt thì theo môn (`SportCategory.DefaultSlotMinutes`), mặc định 120 phút.

---

## 3. Cơ sở của tôi

### 3.1 API

| API | Quyền | Chức năng |
|---|---|---|
| `GET /api/v1/facilities/my-facilities` | Owner | Danh sách cơ sở của tôi (mọi trạng thái duyệt, trừ đã đóng) |
| `GET /api/v1/facilities/{id}` | Ai cũng gọi được | Chi tiết. Cơ sở chưa duyệt / bị khóa: chỉ chủ sân và Admin xem được |
| `POST /api/v1/facilities` | Owner | Tạo cơ sở → `PENDING` |
| `PUT /api/v1/facilities/{id}` | Owner, Admin | Sửa (chỉ đổi trường được gửi) |
| `DELETE /api/v1/facilities/{id}` | Owner | Đóng cơ sở (xóa mềm) |
| `POST /api/v1/facilities/{id}/images` | Owner | Tải ảnh (multipart, field `files`) |
| `DELETE /api/v1/facilities/{id}/images/{imageId}` | Owner | Xóa 1 ảnh |
| `PATCH /api/v1/facilities/{id}/images/{imageId}/thumbnail` | Owner | Đặt ảnh đại diện |
| `PUT /api/v1/facilities/{id}/amenities` | Owner | Thay toàn bộ tiện ích |
| `GET /api/v1/facilities/{id}/bookings?date=&status=` | Owner, Admin | Đơn đặt của cơ sở |

### 3.2 HappyCase

| # | Tình huống | Kết quả |
|---|---|---|
| F-H1 | Owner đã eKYC được duyệt, tạo cơ sở đủ thông tin | 201, "Tạo cơ sở thành công, cơ sở đang chờ Quản trị viên duyệt". `ApprovalStatus = PENDING`, `Status = ACTIVE`, `AutoGenerateSlots` mặc định `true`, ảnh đầu tiên làm ảnh đại diện |
| F-H2 | Sửa cơ sở đang `APPROVED` | 200, "Cập nhật cơ sở thành công". Không phải duyệt lại |
| F-H3 | Sửa cơ sở bị `REJECTED` | 200, tự chuyển về `PENDING`, xóa lý do từ chối. Message: "...đã được gửi lại để Quản trị viên duyệt" |
| F-H4 | Đổi `Status` sang `INACTIVE` (tạm ngưng) | Cơ sở ẩn khỏi tìm kiếm, không nhận đặt mới. Đơn cũ giữ nguyên |
| F-H5 | Đóng cơ sở không còn đơn / giải dở dang | 200, "Đã đóng cơ sở". Xóa mềm cơ sở, mọi sân con, các ca tương lai chưa đặt. Trả `RemovedCourts`, `RemovedFutureSlots` |
| F-H6 | Tải ảnh (JPG / PNG / WEBP, ≤ 5MB, tổng ≤ 10 ảnh) | 201, cơ sở chưa có ảnh đại diện thì ảnh đầu làm ảnh đại diện |
| F-H7 | Xóa ảnh đại diện | Ảnh kế tiếp tự làm ảnh đại diện |
| F-H8 | Cập nhật tiện ích với `[]` | Bỏ hết tiện ích |
| F-H9 | Gửi `IsBulkDiscountEnabled` (FE cũ) | `true` = giữ mức đang có hoặc 10%, `false` = 0%. `RecurringDiscountPercent` ưu tiên hơn |

### 3.3 UnHappyCase (đã xử lý)

| # | Tình huống | Mã | Message |
|---|---|---|---|
| F-U1 | Tài khoản không phải Owner tạo cơ sở | 403 | Chỉ tài khoản chủ sân mới được tạo cơ sở thể thao |
| F-U2 | eKYC đang chờ duyệt | 403 | Hồ sơ xác minh của bạn đang chờ duyệt, chưa thể tạo cơ sở |
| F-U3 | Chưa gửi / bị từ chối eKYC | 403 | Vui lòng gửi hồ sơ xác minh danh tính (eKYC) và chờ Quản trị viên duyệt trước khi tạo cơ sở |
| F-U4 | Tên trống / < 2 / > 200 ký tự | 400 | Vui lòng nhập tên cơ sở / Tên cơ sở phải từ 2 đến 200 ký tự |
| F-U5 | Trùng tên với cơ sở khác của mình (không phân biệt hoa thường) | 409 | Bạn đã có cơ sở tên "..." |
| F-U6 | Thiếu / sai mã tỉnh, phường; phường không thuộc tỉnh | 400 | Mã tỉnh/thành phố là bắt buộc / Mã phường/xã '...' không thuộc tỉnh/thành phố '...' ... |
| F-U7 | Thiếu số nhà, tên đường hoặc > 250 ký tự | 400 | Vui lòng nhập số nhà, tên đường |
| F-U8 | Chỉ gửi 1 trong lat / lng, hoặc ngoài phạm vi | 400 | Vui lòng truyền đủ cả latitude và longitude |
| F-U9 | SĐT sai định dạng (`0` / `+84` + 8–10 số) | 400 | Số điện thoại không hợp lệ |
| F-U10 | Chỉ gửi giờ mở hoặc giờ đóng; giờ mở ≥ giờ đóng | 400 | Vui lòng truyền đủ cả giờ mở cửa và giờ đóng cửa / Giờ mở cửa phải trước giờ đóng cửa |
| F-U11 | Giảm gói định kỳ < 0 hoặc > 50 | 400 | Mức giảm gói định kỳ phải từ 0 đến 50% |
| F-U12 | Mô tả > 2000, nội quy > 4000 ký tự | 400 | Mô tả không được vượt quá 2000 ký tự |
| F-U13 | Link ảnh không phải http(s), > 10 ảnh | 400 | Link ảnh không hợp lệ: ... / Mỗi cơ sở tối đa 10 ảnh |
| F-U14 | Tiện ích không tồn tại / đã xóa | 400 | Có tiện ích không tồn tại hoặc đã bị xóa |
| F-U15 | Sửa / đóng / tải ảnh cơ sở của người khác | 403 | Bạn không có quyền chỉnh sửa / quản lý cơ sở này |
| F-U16 | Cơ sở không tồn tại hoặc đã đóng | 404 | Không tìm thấy cơ sở thể thao |
| F-U17 | `Status` khác `ACTIVE` / `INACTIVE` | 400 | Trạng thái cơ sở chỉ nhận: ACTIVE, INACTIVE |
| F-U18 | Đóng cơ sở khi còn đơn chưa hủy mà giờ chơi chưa kết thúc | 400 | Cơ sở đang có N đơn đặt sắp tới. Vui lòng hủy và hoàn tiền các đơn này trước khi đóng cơ sở |
| F-U19 | Đóng cơ sở khi còn giải chưa kết thúc | 400 | Cơ sở đang có N giải đấu chưa kết thúc, không thể đóng |
| F-U20 | Ảnh rỗng / > 5MB / sai định dạng / vượt 10 ảnh | 400 | Ảnh "..." vượt quá 5MB / Chỉ hỗ trợ ảnh định dạng JPG, PNG hoặc WEBP / Mỗi cơ sở tối đa 10 ảnh (hiện có N ảnh) |
| F-U21 | Cloudinary lỗi | 500 | Tải ảnh lên thất bại, vui lòng thử lại sau |
| F-U22 | Người ngoài xem cơ sở chưa duyệt / bị khóa | 404 | Không tìm thấy cơ sở thể thao |

---

## 4. Sân và Giá

### 4.1 API

| API | Quyền | Chức năng |
|---|---|---|
| `GET /api/v1/facilities/{facilityId}/courts` | Ai cũng gọi được | Danh sách sân con |
| `GET /api/v1/facilities/{facilityId}/courts/{courtId}` | Ai cũng gọi được | Chi tiết sân con, số ca trống 7 ngày, khoảng giá sắp tới |
| `POST /api/v1/facilities/{facilityId}/courts` | Owner | Thêm sân con (kèm `SlotMinutes`, `PriceRules`) |
| `PUT /api/v1/facilities/{facilityId}/courts/{courtId}` | Owner, Admin | Sửa sân con |
| `DELETE /api/v1/facilities/{facilityId}/courts/{courtId}` | Owner, Admin | Xóa mềm sân con |
| `GET /api/v1/facilities/{facilityId}/price-periods?from=&to=&courtId=` | Owner | Danh sách đợt giá |
| `POST /api/v1/facilities/{facilityId}/price-periods` | Owner | Tạo đợt giá |
| `PUT /api/v1/facilities/{facilityId}/price-periods/{id}` | Owner | Sửa đợt giá |
| `DELETE /api/v1/facilities/{facilityId}/price-periods/{id}` | Owner | Xóa đợt giá |

### 4.2 HappyCase – Sân con

| # | Tình huống | Kết quả |
|---|---|---|
| C-H1 | Thêm sân con hợp lệ | 201, "Tạo sân con thành công". Cơ sở đã duyệt + bật tự sinh ca → BE sinh ngay ca 35 ngày tới (không chờ job) |
| C-H2 | Sửa tên, giá mặc định, loại sân, mặt sân, số người | 200 |
| C-H3 | Gửi `""` cho `CourtType` / `SurfaceType`, `0` cho `MaxPlayers` / `TeamSize` / `SlotMinutes`, `ClearIsIndoor = true` | Xóa giá trị (về chưa khai báo / mặc định môn) |
| C-H4 | Đổi `SlotMinutes` hoặc `PriceRules` | 200, message nhắc: ca đã sinh giữ nguyên, dùng "Áp dụng lại từ ngày" để cập nhật ca còn trống |
| C-H5 | Chuyển sân con sang `MAINTENANCE` / `INACTIVE` khi còn đơn | 200, message: "Lưu ý: còn N đơn đặt sắp tới vẫn giữ nguyên, hãy hủy và hoàn tiền nếu sân không phục vụ được". Sân ngừng nhận đặt mới |
| C-H6 | Xóa sân con không có đơn / không dính giải | 200, xóa mềm sân con + ca tương lai chưa đặt. Ca quá khứ giữ làm lịch sử |
| C-H7 | Đổi môn khi chưa có đơn sắp tới | 200, `TeamSize` được kiểm tra lại theo môn mới |

### 4.3 UnHappyCase – Sân con (đã xử lý)

| # | Tình huống | Mã | Message |
|---|---|---|---|
| C-U1 | Thêm sân con cho cơ sở người khác | 403 | Bạn không có quyền thêm sân con cho cơ sở này |
| C-U2 | Tên trống / > 100 ký tự | 400 | Vui lòng nhập tên sân con |
| C-U3 | Trùng tên sân con trong cơ sở | 409 | Cơ sở đã có sân con tên "..." |
| C-U4 | Giá mặc định ≤ 0 hoặc > 100.000.000 | 400 | Giá mặc định phải lớn hơn 0 |
| C-U5 | Môn không tồn tại / đã xóa | 400 | Môn thể thao không tồn tại hoặc đã bị xóa |
| C-U6 | Thể thức không hợp môn (vd bóng đá 6 người) | 400 | (theo `SportTeamFormats`) |
| C-U7 | `SlotMinutes` không phải bội số 15, ngoài 15–480 | 400 | Thời lượng mỗi ca phải là bội số 15 phút, từ 15 đến 480 phút |
| C-U8 | Bảng giá > 20 khung, giờ sai, giá ≤ 0, thứ sai | 400 | Bảng giá tối đa 20 khung giờ / Khung giờ của bảng giá không hợp lệ ... |
| C-U9 | Loại sân / mặt sân > 50 ký tự; số người ngoài 1–100 | 400 | Loại sân tối đa 50 ký tự |
| C-U10 | `Status` sai | 400 | Trạng thái sân con chỉ nhận: ACTIVE, MAINTENANCE, INACTIVE |
| C-U11 | Đổi môn khi còn đơn sắp tới | 400 | Sân con đang có N đơn đặt sắp tới, không thể đổi môn thể thao |
| C-U12 | Xóa sân con còn đơn sắp tới | 400 | Sân con đang có N đơn đặt sắp tới. Vui lòng hủy và hoàn tiền các đơn này trước khi xóa |
| C-U13 | Xóa sân con có trận giải sắp tới | 400 | Sân con đang được xếp lịch cho trận đấu giải sắp tới, không thể xóa |
| C-U14 | Xóa sân con đang giữ khung giờ cho giải còn diễn ra | 400 | Sân con đang được giữ khung giờ cho giải đấu sắp tới, không thể xóa |
| C-U15 | Sân con không thuộc cơ sở / đã xóa | 404 | Không tìm thấy sân con trong cơ sở này |

### 4.4 HappyCase – Đợt giá đặc biệt

| # | Tình huống | Kết quả |
|---|---|---|
| P-H1 | Tạo đợt "Phụ thu Tết", toàn cơ sở hoặc vài sân, cả ngày hoặc khung giờ | 201. Giá mọi ca **trống** trong đợt đổi ngay. Trả `UpdatedSlots`, `SkippedBookedSlots` |
| P-H2 | Sửa đợt | 200. Tính lại giá ca trống theo cả vùng cũ và vùng mới (ca ra khỏi đợt trở về giá thường) |
| P-H3 | Sửa đợt đang diễn ra | Chỉ được đổi ngày kết thúc / giá / khung giờ, giữ ngày bắt đầu |
| P-H4 | Xóa đợt | 200, ca trống trả về giá bảng giá / giá mặc định |
| P-H5 | Sinh ca thủ công / tự sinh / áp dụng lại | Ca thuộc đợt lấy giá đợt |

Thao tác đợt giá khóa dòng cơ sở và khóa các ca (`FOR UPDATE`) nên **không** bị lỗi tranh chấp như mục 6.1.

### 4.5 UnHappyCase – Đợt giá (đã xử lý)

| # | Tình huống | Mã | Message |
|---|---|---|---|
| P-U1 | Thiếu tên / > 100 ký tự | 400 | Vui lòng nhập tên đợt giá |
| P-U2 | Ngày kết thúc trước ngày bắt đầu; ngày bắt đầu trước hôm nay | 400 | Ngày kết thúc không được trước ngày bắt đầu / Ngày bắt đầu không được trước hôm nay |
| P-U3 | Chỉ gửi 1 trong 2 giờ; khung giờ sai | 400 | Vui lòng nhập đủ giờ bắt đầu và giờ kết thúc (hoặc bỏ trống cả 2 để áp dụng cả ngày) |
| P-U4 | Giá ≤ 0 / > 100.000.000 | 400 | Giá mỗi ca phải lớn hơn 0 ... |
| P-U5 | Chồng đợt khác (cùng sân, cùng ngày, cùng khung giờ) | 409 | Sân A, Sân B đã có đợt '...' từ dd/MM/yyyy đến dd/MM/yyyy, khung giờ HH:mm - HH:mm |
| P-U6 | Sân con không thuộc cơ sở / đã xóa | 400 | Có sân con không thuộc cơ sở này hoặc đã bị xóa |
| P-U7 | Sửa / xóa đợt đã kết thúc | 400 | Đợt giá đã kết thúc, không thể sửa / xóa |
| P-U8 | Đổi ngày bắt đầu của đợt đang diễn ra | 400 | Đợt giá đang diễn ra, không thể đổi ngày bắt đầu (...) |

---

## 5. Ca sân

### 5.1 API

| API | Quyền | Chức năng |
|---|---|---|
| `GET /api/v1/facilities/{id}/slots?date=` | Owner, Admin | Lịch 1 ngày của cả cơ sở (kèm khách, đơn, trận giải) |
| `GET /api/v1/facilities/{id}/slots/range?from=&to=` | Owner, Admin | Lịch nhiều ngày (mặc định 7, tối đa 31) |
| `GET /api/v1/courts/{courtId}/slots?date=` | Ai cũng gọi được | Lưới ca 1 sân 1 ngày |
| `GET /api/v1/facilities/{id}/availability?date=&categoryId=` | Ai cũng gọi được | Lịch trống cho người chơi |
| `POST /api/v1/courts/{courtId}/slots/generate` | Owner | Sinh ca 1 sân con |
| `POST /api/v1/facilities/{id}/slots/generate` | Owner | Sinh ca nhiều sân con (`courtIds` trống = mọi sân không `INACTIVE`) |
| `POST /api/v1/courts/{courtId}/slots/regenerate-from` | Owner | Áp dụng lại cấu hình từ ngày `fromDate` (mặc định ngày mai) |
| `PUT /api/v1/slots/{slotId}/status` | Owner, Admin | Khóa / mở 1 ca, đổi giá |
| `DELETE /api/v1/slots/{slotId}` | Owner, Admin | Xóa 1 ca |
| `PUT /api/v1/facilities/{id}/slots/bulk` | Owner | `LOCK` / `UNLOCK` / `SET_PRICE` hàng loạt theo bộ lọc |
| `POST /api/v1/facilities/{id}/slots/bulk-delete` | Owner | Xóa hàng loạt |
| (job) `SlotAutoGenerateWorker` | – | 6 giờ / lần, sinh ca 35 ngày tới |

### 5.2 HappyCase

| # | Tình huống | Kết quả |
|---|---|---|
| S-H1 | Sinh ca không gửi giờ | Lấy giờ mở / đóng cửa của cơ sở. Thời lượng theo sân con |
| S-H2 | Sinh ca trùng đúng ca trống có sẵn | Chỉ cập nhật giá nếu khác. Ca đã đặt / khóa / lệch khung giữ nguyên |
| S-H3 | Sinh ca gồm hôm nay | Ca đã qua giờ bị bỏ qua (`PastSlots`) |
| S-H4 | Sinh ca nhiều sân | Trả kết quả từng sân (`Success`, `CreatedSlots`, ...) |
| S-H5 | Tự sinh ca (job) | Chỉ cho sân đang nhận đặt của cơ sở bật `AutoGenerateSlots`; chỉ sinh ngày **chưa còn ca nào chưa xóa**; không sửa ca có sẵn |
| S-H6 | Áp dụng lại từ ngày | Xóa mềm ca `Available` (không dính giải / trận) từ ngày đó, sinh lại theo cấu hình mới, trong 1 transaction |
| S-H7 | Khóa 1 ca trống / mở lại ca đã khóa | 200 |
| S-H8 | Ca `Reserved` "mồ côi" (giải đã kết thúc / hủy, trận không còn dùng) | Chủ sân mở / khóa lại được, `TournamentId` bị xóa |
| S-H9 | Bulk `LOCK` (nghỉ lễ), `UNLOCK`, `SET_PRICE` (lọc theo sân, ngày, giờ, thứ) | Chỉ tác động ca chưa bắt đầu; ca đã có khách giữ nguyên; trả `MatchedSlots` / `AffectedSlots` / `SkippedSlots` |
| S-H10 | Xóa 1 ca / xóa hàng loạt ca trống / khóa | 200 |
| S-H11 | Lịch cơ sở | Mỗi ca có trạng thái, khách (kể cả khách vãng lai), đơn, giải / trận đang giữ; tổng số ca theo trạng thái |

### 5.3 UnHappyCase (đã xử lý)

| # | Tình huống | Mã | Message |
|---|---|---|---|
| S-U1 | Thiếu khoảng ngày; `DateFrom > DateTo` | 400 | Vui lòng chọn khoảng ngày (DateFrom, DateTo) / DateFrom không được lớn hơn DateTo |
| S-U2 | Sinh ca cho ngày đã qua | 400 | Không thể sinh ca cho ngày đã qua |
| S-U3 | Khoảng > 92 ngày; > 5000 ca 1 lần | 400 | Mỗi lần chỉ được thao tác tối đa 92 ngày / Mỗi lần chỉ được sinh tối đa 5000 ca, hãy chia nhỏ khoảng ngày |
| S-U4 | Gửi `DurationMinutes` khác cấu hình sân | 400 | Sân con đang dùng ca N phút. Muốn đổi thời lượng ca, hãy sửa "Thời lượng 1 ca" của sân con rồi dùng "Áp dụng lại từ ngày" ... |
| S-U5 | Cơ sở chưa có giờ mở cửa và không gửi giờ | 400 | Vui lòng nhập giờ mở / đóng cửa (hoặc cài đặt giờ mở cửa cho cơ sở) |
| S-U6 | Khung giờ ngắn hơn 1 ca | 400 | Khoảng giờ mở cửa ngắn hơn thời lượng 1 ca |
| S-U7 | 2 lần sinh ca chạy cùng lúc (trùng `(CourtId, StartTime)`) | 409 | Đang có thao tác sinh ca khác cho sân này, vui lòng thử lại |
| S-U8 | Áp dụng lại cho ngày đã qua / ngoài 35 ngày | 400 | Không thể áp dụng lại cho ngày đã qua / Chỉ áp dụng lại được trong 35 ngày tới (tới dd/MM/yyyy) |
| S-U9 | Chuyển ca sang trạng thái khác `Available` / `Maintenance` | 400 | Chỉ được chuyển ca sang Available (mở) hoặc Maintenance (khóa / bảo trì) |
| S-U10 | Sửa ca đã kết thúc; xóa ca đã bắt đầu | 400 | Ca sân đã qua, không thể chỉnh sửa / Ca sân đã bắt đầu hoặc đã qua, không thể xóa |
| S-U11 | Khóa / mở / xóa ca đang có khách (`Booked`, `Locking`) | 400 | Ca sân này đang có khách đặt. Vui lòng hủy đơn đặt sân của khách ... |
| S-U12 | Khóa / mở / xóa ca đang giữ cho giải còn diễn ra | 400 | Ca sân đang được giữ cho giải đấu / trận đấu ... |
| S-U13 | Bulk `action` sai; `SET_PRICE` thiếu giá | 400 | action chỉ nhận: LOCK, UNLOCK, SET_PRICE / Vui lòng nhập giá mới ... |
| S-U14 | Bulk chỉ gửi 1 trong `StartTime` / `EndTime`; thứ ngoài 0–6 | 400 | Vui lòng truyền đủ cả StartTime và EndTime / Thứ chỉ nhận 0 (Chủ nhật) đến 6 (Thứ 7) |
| S-U15 | `courtIds` chứa sân không thuộc cơ sở | 400 | Có sân con không thuộc cơ sở này hoặc đã bị xóa |
| S-U16 | Xem lịch cơ sở người khác; > 31 ngày | 403 / 400 | Bạn không có quyền xem lịch của cơ sở này / Chỉ xem được tối đa 31 ngày mỗi lần |
| S-U17 | Xem lịch trống ngày đã qua / cơ sở không công khai | 400 / 404 | Không xem được lịch trống của ngày đã qua / Không tìm thấy cơ sở thể thao |

---

## 6. Vấn đề phát hiện và đề xuất sửa

| # | Mức | Vấn đề | Ảnh hưởng FE |
|---|---|---|---|
| 6.1 | **Cao** | Khóa / mở / đổi giá / xóa ca không khóa dòng, có thể ghi đè ca khách vừa đặt | Không (chỉ thêm message lỗi mới) |
| 6.2 | **Cao** | Xóa hết ca 1 ngày → job tự sinh lại | **Có** |
| 6.3 | **Trung bình** | Admin duyệt / mở khóa cơ sở không sinh ca ngay | Không |
| 6.4 | Trung bình | `PUT /slots/{id}/status` thiếu `status` thì mặc định `Available` → đổi giá ca đang khóa sẽ mở khóa luôn | **Có** |
| 6.5 | Trung bình | Đổi giờ mở cửa / giá mặc định của sân không báo ca cũ giữ nguyên | **Có** (nhỏ) |
| 6.6 | Thấp | Đóng cơ sở / xóa sân con: kiểm tra đơn và xóa không cùng transaction | Không |
| 6.7 | Thấp | API công khai lộ sân con / lưới ca của cơ sở chưa duyệt, bị khóa | Không |
| 6.8 | Thấp | Sửa cơ sở bằng `ImageUrls` xóa cứng ảnh; cập nhật tiện ích xóa trước khi lưu, không transaction | Không |
| 6.9 | Thấp | `docs/SYSTEM_OVERVIEW.md` mục 6.3 mô tả sai job tự sinh ca | Không |

### 6.1 Khóa / xóa / đổi giá ca không khóa dòng (Cao)

**Hiện trạng.** Đặt sân khóa ca bằng `SELECT ... FOR UPDATE` (`BookingService`, `GetSlotForUpdateAsync`). Nhưng phía chủ sân thì không khóa:

- `UpdateSlotStatusAsync` (`CourtSlotService.cs:339`): đọc ca → kiểm tra `Booked` / `Locking` → ghi.
- `DeleteSlotAsync` (`:372`), `BulkUpdateSlotsAsync` (`:388`), `BulkDeleteSlotsAsync` (`:433`): đọc danh sách ca → lọc theo trạng thái trong bộ nhớ → ghi.

`CourtSlot` không có concurrency token, nên lệnh ghi không kiểm tra lại trạng thái.

**Tình huống lỗi.** Chủ sân bấm "Khóa ca 18:00", cùng lúc khách thanh toán ca đó:
1. Chủ sân đọc ca: `Available`, qua kiểm tra.
2. Khách đặt xong: ca `Booked`, tiền đã trừ.
3. Chủ sân lưu: ca thành `Maintenance` (hoặc `IsDeleted = true` nếu là xóa hàng loạt).

Kết quả: khách có đơn đã trả tiền trên ca bị khóa / bị xóa, ca không hiện trên lịch chủ sân, check-in có thể lỗi.

**Đề xuất BE.** Ghi có điều kiện, để DB kiểm tra lại trạng thái lúc ghi:

- 1 ca: chạy trong transaction, khóa ca bằng `GetSlotForUpdateAsync`, rồi mới kiểm tra và ghi.
- Hàng loạt: dùng `ExecuteUpdateAsync` với điều kiện trạng thái nằm trong câu `WHERE`, ví dụ `LOCK`: `... WHERE Id IN (...) AND Status = 'Available'`. Số dòng trả về là `AffectedSlots`. Tương tự cho `UNLOCK`, `SET_PRICE`, `bulk-delete`.
- Thêm test: ca đổi sang `Booked` giữa lúc đọc và lúc ghi → không bị ghi đè.

**FE.** Không phải sửa. Hiếm khi gặp: khóa 1 ca có thể trả 400 "Ca sân này đang có khách đặt..." dù lịch vừa tải còn trống. FE đã hiển thị `message` của 400 thì đủ; nên tải lại lịch sau khi gặp lỗi này.

### 6.2 Xóa hết ca 1 ngày thì job tự sinh lại (Cao)

**Hiện trạng.** `AutoGenerateUpcomingSlotsAsync` (`CourtSlotService.cs:228`) chỉ xét các ca **chưa xóa**. Ngày mà mọi ca đều đã xóa được coi là "chưa có ca" và sinh lại. Đây là hành vi cố ý (comment trong code và test `SlotConfigTests` "Ngày mai đã sinh ca rồi bị xóa hết → được sinh lại"), nhưng:

- API `bulk-delete` có mô tả "vd sinh nhầm", không cảnh báo gì.
- Chủ sân muốn nghỉ Tết hay dùng "Xóa ca các ngày 28–30/1". Sau tối đa 6 giờ (hoặc ngay khi thêm sân con mới), ca quay lại `Available` và khách đặt được.

**Đề xuất BE** (chọn 1, khuyến nghị cách a):

- **a.** Giữ hành vi, nhưng `bulk-delete` / `DELETE /slots/{id}` trả thêm cờ `willRegenerate` (true khi cơ sở bật tự sinh ca và ngày bị xóa hết ca nằm trong 35 ngày tới) và thêm vào message: "Các ngày này đã hết ca nên hệ thống sẽ tự sinh lại. Muốn nghỉ cả ngày, hãy dùng Khóa ca". Không đổi dữ liệu, không ảnh hưởng job.
- **b.** Đổi job: ngày có ca đã xóa bởi chủ sân thì không sinh lại. Cần thêm cách để biết ca bị xóa do "Áp dụng lại" (vì "Áp dụng lại" cũng xóa mềm rồi sinh lại ngay trong cùng transaction nên không ảnh hưởng). Rủi ro: chủ sân xóa nhầm thì phải tự sinh ca lại.

**FE cần làm (sau khi BE sửa theo a).**

- Màn "Xóa ca hàng loạt" / xóa 1 ca: đọc `data.willRegenerate`. Nếu `true`, hiện cảnh báo và gợi ý nút "Khóa ca thay vì xóa" (gọi `PUT /facilities/{id}/slots/bulk` với `action = LOCK` và cùng bộ lọc).
- Nên đổi chữ trên nút: "Nghỉ lễ / đóng cửa" → gọi `LOCK`, không gọi `bulk-delete`.

### 6.3 Admin duyệt / mở khóa cơ sở không sinh ca ngay (Trung bình)

**Hiện trạng.** Thêm sân con khi cơ sở còn `PENDING`: `CourtController.Create` gọi tự sinh ca nhưng job lọc `FacilityRules.IsBookable` (cơ sở phải `APPROVED`) nên **không sinh ca nào**. `AdminFacilityService.ApproveAsync` (`:304`) và `UnlockAsync` (`:406`) không gọi sinh ca. Cơ sở vừa được duyệt (notification "đang hiển thị công khai cho người chơi đặt sân") nhưng **không có ca** cho tới lần chạy job kế tiếp (tối đa 6 giờ). Tương tự khi chủ sân đổi `INACTIVE` → `ACTIVE` hoặc sân con `MAINTENANCE` → `ACTIVE` (ngày chưa có ca).

**Đề xuất BE.** Sau `ApproveAsync`, `UnlockAsync`, và khi `UpdateFacilityAsync` / `UpdateCourtAsync` chuyển về `ACTIVE`: gọi `AutoGenerateUpcomingSlotsAsync` cho các sân con của cơ sở (giống `CourtController.Create`, lỗi thì chỉ ghi log). Cần thêm tham số `facilityId` cho hàm này (hiện chỉ có `courtId`).

**FE.** Không phải sửa.

### 6.4 `PUT /slots/{id}/status` thiếu `status` thì mở khóa ca (Trung bình)

**Hiện trạng.** `UpdateSlotStatusRequest.Status` là enum không nullable, `Available = 0`. FE chỉ muốn đổi giá ca đang khóa và gửi `{ "price": 200000 }` → BE hiểu `status = Available` → **ca bị mở khóa** cho khách đặt.

**Đề xuất BE.** Đổi `Status` thành `CourtSlotStatus?`; `null` = giữ trạng thái hiện tại. Bắt buộc có ít nhất `status` hoặc `price`, nếu không trả 400 "Vui lòng chọn trạng thái hoặc giá mới". FE cũ luôn gửi `status` vẫn chạy như cũ.

**FE cần làm.** Màn đổi giá 1 ca: chỉ gửi `price` (không gửi `status`), hoặc luôn gửi đúng trạng thái hiện tại của ca. Rà lại chỗ đang gọi API này để chắc chắn không gửi thiếu `status`.

### 6.5 Đổi giờ mở cửa / giá mặc định không báo ca cũ giữ nguyên (Trung bình)

**Hiện trạng.**

- `UpdateCourtAsync` chỉ nhắc "dùng Áp dụng lại từ ngày" khi đổi `SlotMinutes` hoặc `PriceRules`. Đổi `DefaultPrice` thì không nhắc, dù ca đã sinh vẫn giữ giá cũ (35 ngày tới).
- `UpdateFacilityAsync` đổi `OpenTime` / `CloseTime` cũng không nhắc. Ca ngoài giờ mới vẫn còn, khách vẫn đặt được.

**Đề xuất BE.** Thêm 2 nhánh message giống C-H4:
- Sân con: tính `DefaultPrice` vào điều kiện "cấu hình thay đổi".
- Cơ sở: khi đổi giờ mở cửa, message thêm "Ca đã sinh giữ nguyên. Dùng Áp dụng lại từ ngày cho từng sân con để cập nhật". Có thể trả thêm cờ `slotConfigChanged = true` trong `data` để FE bắt.

**FE cần làm.** Sau khi lưu sân con / cơ sở: hiển thị `message` (đang có thể chỉ hiện "Lưu thành công"). Nếu BE trả `slotConfigChanged = true` (cơ sở) hoặc message có "Áp dụng lại từ ngày" (sân con), hiện nút "Áp dụng lại từ ngày mai" gọi `POST /api/v1/courts/{courtId}/slots/regenerate-from` (với cơ sở: gọi cho từng sân con).

### 6.6 Đóng cơ sở / xóa sân con không cùng transaction với bước kiểm tra (Thấp)

`CloseFacilityAsync` (`FacilityService.cs:877`) và `DeleteCourtAsync` (`CourtService.cs:216`) đếm đơn sắp tới rồi mới xóa, không khóa. Khách đặt đúng khoảnh khắc giữa 2 bước → đơn nằm trên sân con / cơ sở đã xóa. `DeleteCourtAsync` còn chạy `ExecuteUpdateAsync` và `SaveChangesAsync` không trong transaction.

**Đề xuất BE.** Bọc trong transaction và khóa dòng sân con / cơ sở (`FOR UPDATE`) trước khi đếm; luồng đặt sân khóa dòng ca nên cần khóa các ca tương lai của sân (`SELECT ... FROM CourtSlots WHERE CourtId = ... AND StartTime > now FOR UPDATE`) rồi mới đếm. FE không phải sửa.

### 6.7 API công khai lộ dữ liệu cơ sở chưa duyệt / bị khóa (Thấp)

`GET /facilities/{id}/courts`, `GET /facilities/{id}/courts/{courtId}`, `GET /courts/{courtId}/slots` không kiểm tra cơ sở đã duyệt / không bị khóa, trong khi `GET /facilities/{id}` thì có (trả 404). Không đặt được (vì `IsBookable = false`), nhưng người ngoài xem được tên sân, giá.

**Đề xuất BE.** Áp dụng cùng quy tắc với `GetFacilityDetailsAsync`: người ngoài → 404; chủ sân / Admin vẫn xem được (cần đọc `viewerId` như controller chi tiết cơ sở). **FE:** màn quản lý của chủ sân phải gửi token khi gọi 3 API này (nếu đang gọi không token thì sẽ bị 404 sau khi BE sửa) — cần FE kiểm tra.

### 6.8 Ảnh và tiện ích (Thấp)

- `UpdateFacilityAsync` có `ImageUrls` thì `RemoveRange` **xóa cứng** ảnh cũ, trong khi `DELETE /images/{imageId}` xóa mềm. Không sai chức năng, chỉ lệch kiểu xóa. Đề xuất: đánh dấu `IsDeleted` cho đồng bộ.
- `UpdateAmenitiesAsync` chạy `ExecuteDeleteAsync` (xóa ngay) rồi mới `SaveChangesAsync`. Nếu bước lưu lỗi, cơ sở mất hết tiện ích. Đề xuất: bọc transaction.

FE không phải sửa.

### 6.9 Tài liệu lệch code (Thấp)

`docs/SYSTEM_OVERVIEW.md` mục 6.3 ghi job tự sinh ca "kể cả ca đã xóa – để không sinh lại ngày chủ sân cố ý đóng" và "copy từ cùng thứ của tuần trước". Code hiện tại làm ngược lại: ngày xóa hết ca **được sinh lại**, và luôn sinh theo giờ mở cửa + cấu hình sân (không chép tuần trước). Mục 9 ghi `Slots:AutoGenerateDays = 14`, code mặc định là **35**. Cần sửa tài liệu theo quyết định ở 6.2.

---

## 7. Việc FE cần làm sau khi BE sửa

| Vấn đề BE | FE bắt buộc? | Việc FE cần làm |
|---|---|---|
| 6.2 Xóa ca bị sinh lại | Nên làm | Đọc `data.willRegenerate` sau khi xóa ca; nếu `true` cảnh báo và gợi ý "Khóa ca". Nút "Nghỉ lễ / đóng cửa" dùng `bulk` `action = LOCK` thay vì `bulk-delete` |
| 6.4 `status` nullable | **Bắt buộc rà soát** | Đổi giá 1 ca: chỉ gửi `price`, hoặc gửi kèm đúng `status` hiện tại. Không gửi `{ price }` một mình khi BE chưa sửa |
| 6.5 Cảnh báo ca cũ | Nên làm | Hiển thị `message` sau khi lưu sân con / cơ sở; thêm nút "Áp dụng lại từ ngày mai" |
| 6.7 Ẩn API công khai | **Bắt buộc rà soát** | Màn quản lý của chủ sân phải gửi `Authorization` khi gọi danh sách sân con, chi tiết sân con, lưới ca |
| 6.1, 6.3, 6.6, 6.8, 6.9 | Không | BE sửa là chạy. Với 6.1: sau lỗi 400 "đang có khách đặt" thì tải lại lịch |

Không đổi: URL các API, tên trường response hiện có.

## 8. Thứ tự sửa đề xuất

1. 6.1 (tranh chấp ghi ca) + 6.4 (`status` nullable) – cùng nằm trong `CourtSlotService`, ảnh hưởng tiền của khách.
2. 6.2 (cách a) + 6.9 (sửa tài liệu).
3. 6.3 (sinh ca khi duyệt / mở khóa / bật lại).
4. 6.5, 6.6, 6.7, 6.8.

Mỗi mục sửa kèm test trong `CourtSlotTests.cs` / `FacilityServiceTests.cs` / `SlotConfigTests.cs` (đang có ~220 test cho các luồng này).
