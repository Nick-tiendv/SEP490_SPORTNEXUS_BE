# Hướng dẫn FE: Thay đổi luồng Cơ sở – Sân & Giá – Ca sân (chủ sân)

> BE cập nhật ngày 26/11/2026, nhánh `feature/SCRUM-40-Fix-LFG-Cancel-Booking`. **Không có migration mới.** Phân tích đầy đủ (HappyCase / UnHappyCase): `docs/LUONG_CO_SO_SAN_CA_CHU_SAN.md`.

## 1. Tóm tắt

BE đã sửa 9 vấn đề của luồng chủ sân. FE **bắt buộc** rà soát 2 chỗ:

1. **`PUT /api/v1/slots/{slotId}/status`: `status` không còn mặc định là `Available`.** Màn đổi giá 1 ca phải gửi đúng ý định (mục 2.1).
2. **3 API công khai trả 404 với cơ sở chưa duyệt / bị khóa** nếu không gửi token của chủ sân. Màn quản lý của chủ sân phải gửi `Authorization` (mục 2.2).

Nên làm (không bắt buộc ngay):

3. Xóa ca: đọc `willRegenerate`, cảnh báo và gợi ý "Khóa ca" (mục 3.1).
4. Sửa sân con / cơ sở: đọc `slotConfigChanged`, hiện nút "Áp dụng lại từ ngày mai" (mục 3.2).
5. Sau lỗi 400 "Ca sân này đang có khách đặt..." khi khóa / xóa ca: tải lại lịch (mục 3.3).

BE tự xử lý, FE không phải làm gì (mục 4): sinh ca ngay khi Admin duyệt / mở khóa cơ sở, khóa dòng khi khóa / xóa / đổi giá ca, xóa sân con và đóng cơ sở an toàn hơn, ảnh và tiện ích.

Không đổi: URL các API, tên các trường response đang có. Chỉ **thêm** trường mới.

## 2. Bắt buộc

### 2.1 `PUT /api/v1/slots/{slotId}/status` (khóa / mở / đổi giá 1 ca)

Request:

```json
{ "status": "Maintenance", "price": 150000 }
```

| Trường | Trước | Bây giờ |
|---|---|---|
| `status` | Bắt buộc về mặt logic, **thiếu thì BE hiểu là `Available`** | Tùy chọn. Thiếu = **giữ trạng thái hiện tại** |
| `price` | Tùy chọn | Tùy chọn |

Phải có ít nhất 1 trong 2 trường.

Lỗi cũ đã sửa: FE gửi `{ "price": 150000 }` cho ca đang khóa → BE mở khóa ca luôn, khách đặt được. Bây giờ ca vẫn khóa, chỉ đổi giá.

FE cần làm:

- Màn **đổi giá 1 ca**: chỉ gửi `{ "price": ... }`. Không gửi kèm `status` nếu không muốn đổi trạng thái.
- Nút **Khóa ca**: gửi `{ "status": "Maintenance" }`. Nút **Mở ca**: gửi `{ "status": "Available" }`.
- Rà mọi chỗ gọi API này, bỏ các chỗ gửi cứng `"status": "Available"` khi chỉ muốn đổi giá.

Lỗi mới:

| Khi nào | Mã | Message |
|---|---|---|
| Không gửi cả `status` lẫn `price` | 400 | Vui lòng chọn trạng thái hoặc giá mới cho ca sân |
| Đổi giá ca đã có khách đặt (`Booked`, `Locking`) | 400 | Ca sân này đang có khách đặt. Vui lòng hủy đơn đặt sân của khách ... |

### 2.2 API công khai ẩn cơ sở chưa duyệt / bị khóa

| API | Trước | Bây giờ |
|---|---|---|
| `GET /api/v1/facilities/{facilityId}/courts` | Ai cũng xem được | Cơ sở chưa duyệt (`PENDING` / `REJECTED`) hoặc bị khóa: chỉ **chủ sân của cơ sở** và Admin xem được, người khác nhận 404 "Không tìm thấy cơ sở thể thao" |
| `GET /api/v1/facilities/{facilityId}/courts/{courtId}` | Ai cũng xem được | Như trên, 404 "Không tìm thấy sân con trong cơ sở này" |
| `GET /api/v1/courts/{courtId}/slots?date=` | Ai cũng xem được | Như trên, 404 "Không tìm thấy sân con" |

Giống quy tắc của `GET /api/v1/facilities/{id}` đang có. Cơ sở đã duyệt, không bị khóa: không đổi, không cần đăng nhập.

FE cần làm:

- Các màn quản lý của chủ sân (Cơ sở của tôi, Sân và Giá, Ca sân) phải gửi header `Authorization: Bearer <token>` khi gọi 3 API trên. Nếu đang gọi qua client không gắn token (ví dụ client "public"), đổi sang client có token. Nếu không, cơ sở mới tạo (chờ duyệt) sẽ không hiện sân con.
- App người chơi: không đổi.

## 3. Nên làm

### 3.1 Xóa ca: cảnh báo ca sẽ bị tự sinh lại

Job tự sinh ca (6 giờ / lần, 35 ngày tới) sinh lại ca cho ngày **không còn ca nào**. Chủ sân xóa hết ca một ngày (ví dụ nghỉ Tết) thì ca quay lại và khách đặt được. Muốn nghỉ cả ngày phải **khóa ca**, không xóa.

BE thêm 2 trường vào response của 2 API xóa:

| API | Trường mới |
|---|---|
| `POST /api/v1/facilities/{id}/slots/bulk-delete` | `data.willRegenerate` (bool), `data.regenerateDates` (mảng ngày `yyyy-MM-dd`) |
| `DELETE /api/v1/slots/{slotId}` | `data.willRegenerate`, `data.regenerateDates` (trước đây `data = null`) |

`willRegenerate = true` khi: cơ sở bật tự sinh ca, và có ngày (trong 35 ngày tới) vừa bị xóa hết ca. Khi đó `message` có thêm: "Lưu ý: ngày dd/MM/yyyy đã hết ca nên hệ thống sẽ tự sinh lại ca. Muốn nghỉ cả ngày, hãy dùng Khóa ca thay vì xóa".

Ví dụ response `bulk-delete`:

```json
{
  "statusCode": 200,
  "message": "Đã xóa 9/9 ca (ca đã có người đặt được giữ lại). Lưu ý: ngày 28/01/2027 đã hết ca nên hệ thống sẽ tự sinh lại ca. Muốn nghỉ cả ngày, hãy dùng Khóa ca thay vì xóa",
  "data": {
    "matchedSlots": 9, "affectedSlots": 9, "skippedSlots": 0,
    "willRegenerate": true,
    "regenerateDates": ["2027-01-28T00:00:00"]
  }
}
```

FE cần làm:

- Sau khi xóa ca, nếu `data.willRegenerate = true`: hiện cảnh báo (dùng `message`) kèm nút **"Đóng cửa các ngày này"**. Ngày đã hết ca thì không còn gì để khóa, nên nút gọi lần lượt cho từng ngày trong `regenerateDates` (cùng `courtIds` đã dùng khi xóa):
  1. `POST /api/v1/facilities/{id}/slots/generate` với `dateFrom` = `dateTo` = ngày đó (sinh lại ca theo cấu hình sân).
  2. `PUT /api/v1/facilities/{id}/slots/bulk` với `action = "LOCK"`, `dateFrom` = `dateTo` = ngày đó.

  Ca bị khóa không bị job xóa hay sinh thêm, khách không đặt được.
- Nên đổi chữ trên giao diện: nút "Nghỉ lễ / đóng cửa cả ngày" → gọi `bulk` `LOCK`; nút "Xóa ca" chỉ dùng cho ca sinh nhầm.
- Có thể hiện xác nhận trước khi xóa cả ngày: "Ngày đã hết ca sẽ được hệ thống tự sinh lại. Bạn muốn khóa ca thay vì xóa?".

### 3.2 Sửa sân con / cơ sở: gợi ý "Áp dụng lại từ ngày"

Đổi cấu hình chỉ áp dụng cho ca sinh **sau đó**. Ca đã sinh (35 ngày tới) giữ cấu hình cũ cho tới khi chủ sân bấm "Áp dụng lại từ ngày".

BE thêm trường `slotConfigChanged` (bool, chỉ có trong response của API sửa; các API khác trả `null`):

| API | `slotConfigChanged = true` khi |
|---|---|
| `PUT /api/v1/facilities/{facilityId}/courts/{courtId}` | Đổi `defaultPrice` (**mới**), `slotMinutes` hoặc `priceRules` |
| `PUT /api/v1/facilities/{id}` | Đổi `openTime` / `closeTime` (**mới**) |

`message` cũng có thêm câu nhắc:

- Sân con: "Cấu hình ca mới áp dụng cho các ca sinh từ bây giờ; ca đã sinh giữ nguyên (dùng "Áp dụng lại từ ngày" để cập nhật các ca còn trống)" (trước đây không nhắc khi chỉ đổi giá mặc định).
- Cơ sở: "Giờ mở cửa mới áp dụng cho các ca sinh từ bây giờ; ca đã sinh giữ nguyên (dùng "Áp dụng lại từ ngày" cho từng sân con để cập nhật các ca còn trống)".

FE cần làm:

- Sau khi lưu, hiển thị `message` của BE (không thay bằng "Lưu thành công").
- Nếu `data.slotConfigChanged = true`: hiện nút **"Áp dụng lại từ ngày mai"**:
  - Sân con: gọi `POST /api/v1/courts/{courtId}/slots/regenerate-from` (body rỗng = từ ngày mai, hoặc `{ "fromDate": "2026-12-01" }`).
  - Cơ sở: gọi API trên cho **từng sân con** của cơ sở (lấy từ `data.courts`).
- Nhắc chủ sân: ca đã có khách đặt / đang khóa / giữ cho giải giữ nguyên.

### 3.3 Khóa / xóa ca đúng lúc khách đang đặt

BE nay khóa dòng ca khi chủ sân khóa / mở / đổi giá / xóa ca (lẻ và hàng loạt). Nếu khách đặt ca đúng lúc đó:

| Thao tác | Kết quả |
|---|---|
| Khóa / mở / đổi giá / xóa 1 ca | 400 "Ca sân này đang có khách đặt..." / "Ca sân đang có khách đặt, không thể xóa" |
| Hàng loạt `LOCK` / `UNLOCK` / `SET_PRICE` / `bulk-delete` | 200, ca đó tính vào `skippedSlots` (ví dụ "Đã khóa 8/9 ca") |

FE cần làm: sau 400 ở trên, hoặc khi `skippedSlots > 0`, **tải lại lịch** (`GET /api/v1/facilities/{id}/slots/range`) để chủ sân thấy ca vừa có khách.

## 4. BE tự xử lý, FE không phải làm gì

| Thay đổi | Ghi chú |
|---|---|
| Sinh ca ngay khi Admin **duyệt** hoặc **mở khóa** cơ sở | Trước đây cơ sở mới duyệt không có ca tới 6 giờ. FE không cần gọi sinh ca sau khi được duyệt. Chỉ sinh cho ngày chưa có ca, cơ sở bật tự sinh ca, cơ sở có giờ mở cửa |
| Sinh ca ngay khi chủ sân đổi cơ sở về `ACTIVE`, bật `autoGenerateSlots`, hoặc đổi sân con về `ACTIVE` | Như trên |
| Đóng cơ sở / xóa sân con khóa các ca trước khi đếm đơn | Không còn trường hợp khách đặt chen vào lúc đang đóng / xóa. Message lỗi không đổi |
| Sửa cơ sở với `imageUrls`: ảnh cũ bị xóa mềm (trước đây xóa hẳn) | Response không đổi |
| Cập nhật tiện ích chạy trong 1 transaction | Lỗi giữa chừng không làm mất tiện ích cũ |

## 5. Checklist cho FE

- [ ] Màn đổi giá 1 ca: chỉ gửi `price` (không gửi `status` cứng).
- [ ] Màn quản lý chủ sân: gửi token khi gọi danh sách sân con, chi tiết sân con, lưới ca 1 sân. Thử với cơ sở **đang chờ duyệt**: phải thấy sân con.
- [ ] Xóa ca (lẻ và hàng loạt): đọc `willRegenerate`, hiện cảnh báo + nút "Khóa các ngày này".
- [ ] Sửa sân con / cơ sở: hiển thị `message`; `slotConfigChanged = true` thì hiện nút "Áp dụng lại từ ngày mai".
- [ ] Sau lỗi "đang có khách đặt" hoặc `skippedSlots > 0`: tải lại lịch.
