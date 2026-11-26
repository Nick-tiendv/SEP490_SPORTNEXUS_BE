# Bàn giao FE: thay đổi luồng Booking sân

Nhánh BE: `feature/SCRUM-40-Fix-LFG-Cancel-Booking`. Tài liệu phân tích đầy đủ: `docs/booking-flow-review.md`.

## 1. Tóm tắt

BE đã sửa các lỗi trong luồng đặt sân. Phần lớn là sửa bên trong (khóa dữ liệu, tính tiền), không đổi API. FE cần cập nhật ở 6 chỗ:

- Thêm 2 trường mới trong danh sách đơn của tôi: `isWalkIn`, `paymentDeadline`.
- Thêm 1 trường mới trong chi tiết đơn: `paymentDeadline`.
- Thêm `voucherWillBeReturned` trong cancel-preview và `voucherReturned` trong kết quả hủy.
- Một số thao tác trước đây được phép nay trả về lỗi 400 / 403 (xem mục 3).
- Không đổi URL, không đổi request body, không xóa trường nào cũ.

## 2. Thay đổi response

| Endpoint | Trường mới | Kiểu | Ý nghĩa |
|---|---|---|---|
| `GET /api/v1/bookings/my-bookings`, `GET /api/v1/bookings/upcoming` | `isWalkIn` | boolean | Đơn chủ sân tạo tại quầy và gắn vào tài khoản khách. Khách không được tự hủy |
| `GET /api/v1/bookings/my-bookings`, `GET /api/v1/bookings/upcoming` | `paymentDeadline` | datetime (+07:00) hoặc null | Hạn góp tiền của đơn chia tiền `PENDING`. null với đơn khác |
| `GET /api/v1/bookings/{id}` | `paymentDeadline` | datetime (+07:00) hoặc null | Như trên |
| `GET /api/v1/bookings/{id}/cancel-preview` | `voucherWillBeReturned` | boolean | Hủy có hoàn tiền thì voucher của đơn được trả lại cho khách |
| `POST /api/v1/bookings/{id}/cancel` | `voucherReturned` | boolean | Voucher đã được trả lại sau khi hủy |

Thay đổi số liệu (không đổi tên trường):

- `participantCount`, `participants[]`, `totalParticipants` không còn tính người đã bị bỏ khỏi đơn (người chưa góp khi host bấm trả thay).
- `GET /api/v1/bookings/owner` và `GET /api/v1/bookings/admin` phân trang trên DB. Các trường `totalCount`, `paidCount`, `checkedInCount`, `cancelledCount`, `totalActiveRevenue`, `totalPages` giữ nguyên ý nghĩa.

## 3. Lỗi mới FE cần xử lý

| Endpoint | Khi nào | Mã | Message |
|---|---|---|---|
| `POST /api/v1/bookings` | Có `participantIds` (chia tiền) nhưng chọn các ca tạo ra nhiều hơn 1 đơn (ca rời nhau hoặc khác sân con) | 400 | Chia tiền chỉ áp dụng cho 1 khung giờ liền nhau trên 1 sân con. Vui lòng đặt riêng từng khung giờ để chia tiền. |
| `POST /api/v1/bookings/{id}/cancel` | Đơn walk-in (`isWalkIn = true`) | 400 | Đơn này được đặt trực tiếp tại quầy. Vui lòng liên hệ chủ sân để hủy đơn. |
| `GET /api/v1/bookings/{id}/cancel-preview` | Đơn walk-in | 200, `canCancel = false` | Message như dòng trên |
| `POST /api/v1/bookings/{id}/pay-remaining` | Đã quá `paymentDeadline` | 400 | Đã quá hạn góp tiền, đơn sẽ tự hủy |
| `GET /api/v1/bookings/{id}` | Người đã bị bỏ khỏi đơn (host đã trả thay) | 403 | Bạn không có quyền xem đơn đặt sân này |
| `POST /api/v1/bookings/owner/{id}/cancel` | Đơn qua app: ca đã bắt đầu, đã check-in hoặc đã chốt tiền. Đơn walk-in: ca đã kết thúc | 400 | Ca sân đã bắt đầu, đã check-in hoặc đã kết thúc nên không thể hủy đơn. Nếu có sự cố, khách hàng gửi khiếu nại để Quản trị viên xử lý hoàn tiền. |
| `POST /api/v1/bookings/owner/walk-in` | Ca đã kết thúc (ca đang diễn ra vẫn được) | 400 | Ca sân (HH:mm - HH:mm ngày dd/MM/yyyy) đã kết thúc, không thể tạo đơn |
| `POST /api/v1/bookings/owner/walk-in` | Cơ sở đang bị tạm ngưng do khiếu nại | 400 | Cơ sở đang bị tạm ngưng do có khiếu nại quá 48 giờ chưa phản hồi nên chưa thể tạo đơn mới. Vui lòng phản hồi khiếu nại và chờ Quản trị viên phân xử. |

Các lỗi đều trả về dạng cũ `{ statusCode, message, data: null }`. FE chỉ cần hiện `message`.

## 4. Việc FE cần làm theo màn hình

### 4.1 Màn đặt sân (Player)

- Khi bật chia tiền (có chọn bạn bè): chỉ cho chọn các ca liền nhau trên cùng 1 sân con. Nếu người dùng đã chọn ca rời hoặc nhiều sân, chặn ngay ở FE hoặc hiện message 400 từ BE.
- Đặt nhiều ca rời / nhiều sân con không chia tiền vẫn như cũ.

### 4.2 Danh sách "Lịch của tôi" và chi tiết đơn (Player)

- Ẩn nút **Hủy đơn** khi `isWalkIn = true`. Có thể hiện dòng "Đơn đặt tại quầy, liên hệ chủ sân để hủy".
- Đơn `PENDING` có `paymentDeadline`: hiện đồng hồ đếm ngược tới hạn góp tiền.
- Khi `bookingStatus = PENDING` mà đã quá `paymentDeadline`: hiện trạng thái "Đang hủy do quá hạn góp tiền", ẩn các nút **Góp tiền**, **Trả thay**, **Mời thêm**. Job hủy chạy mỗi 5 phút nên đơn có thể còn `PENDING` thêm tối đa 5 phút.
- Màn chi tiết nhận 403: hiện "Bạn không còn trong đơn này" (thường gặp khi bấm vào thông báo cũ "Bạn không cần góp tiền nữa") thay vì màn lỗi chung.
- Disable nút **Hủy đơn** trong lúc request đang chạy để tránh gửi 2 lần. BE đã chặn hoàn tiền 2 lần, nhưng request thứ 2 sẽ nhận 400 "đã được hủy trước đó".

### 4.3 Popup xác nhận hủy (Player)

- Dùng `voucherWillBeReturned` từ cancel-preview để báo "Voucher sẽ được trả lại".
- Sau khi hủy, nếu `voucherReturned = true` thì báo "Voucher đã được trả lại vào ví voucher".

### 4.4 Quản lý đơn (Owner)

- Ẩn / disable nút **Hủy đơn** khi `startTime <= hiện tại` hoặc `bookingStatus = CHECKED_IN` (đơn qua app). Đơn walk-in chỉ ẩn khi `endTime <= hiện tại`.
- Màn tạo walk-in: không cho chọn ca đã kết thúc; hiện message 400 khi cơ sở đang bị tạm ngưng.

### 4.5 Lưới giờ (Player và Owner)

- Render ca theo `startTime` / `endTime` thực tế của từng ca, không giả định mọi ca dài bằng nhau. Khi khách đặt nhiều ca liền nhau, BE gộp chúng thành 1 ca dài; nếu đơn đó bị hủy, ca dài vẫn giữ nguyên (không tách lại).

## 5. Hành vi BE thay đổi nhưng FE không cần sửa

- Hủy đơn (người đặt, chủ sân, admin) khóa dữ liệu nên không còn hoàn tiền 2 lần khi bấm liên tiếp hoặc hủy trùng lúc.
- Người đặt hủy đơn chia tiền: bạn bè trong đơn nhận thông báo (người đã góp được hoàn theo cùng tỷ lệ; người chưa góp được báo không cần trả nữa). Chủ sân không còn nhận thông báo hủy cho đơn chia tiền chưa đủ tiền.
- Check-in tay của chủ sân bỏ qua người đã bị bỏ khỏi đơn.

## 6. Checklist

- [ ] Màn đặt sân: giới hạn chia tiền trong 1 khung giờ liền nhau trên 1 sân con.
- [ ] Lịch của tôi + chi tiết: ẩn nút Hủy khi `isWalkIn`.
- [ ] Lịch của tôi + chi tiết: đếm ngược `paymentDeadline`; quá hạn thì ẩn Góp tiền / Trả thay / Mời thêm.
- [ ] Chi tiết đơn: xử lý 403 cho người đã bị bỏ khỏi đơn.
- [ ] Nút Hủy: disable khi đang gửi request.
- [ ] Popup hủy: hiện thông tin voucher (`voucherWillBeReturned`, `voucherReturned`).
- [ ] Owner: ẩn nút Hủy khi ca đã bắt đầu / đã check-in; walk-in khi ca đã kết thúc.
- [ ] Owner walk-in: không cho chọn ca đã kết thúc; hiện lỗi cơ sở bị tạm ngưng.
- [ ] Lưới giờ: render theo `startTime` / `endTime` thực tế.
