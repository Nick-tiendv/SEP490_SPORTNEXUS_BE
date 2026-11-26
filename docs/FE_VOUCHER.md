# Luồng Voucher (mã giảm giá): mô tả, các case và việc FE cần làm

> BE cập nhật ngày 26/11/2026, nhánh `feature/SCRUM-40-Fix-LFG-Cancel-Booking`. **Có migration mới** `20261126100014_VoucherSource` (thêm cột `Vouchers.Source`, tự điền dữ liệu cũ).
> Code: `VoucherService`, `AdminVoucherController`, `WalletController`, `BookingService`, `BookingPayoutHelper`. Phân tích chi tiết: `docs/PHAN_TICH_LUONG_VOUCHER.md`.

## 1. Tóm tắt thay đổi

| # | Thay đổi BE | FE cần làm? |
|---|---|---|
| 1 | Admin **không sửa / xóa được** voucher đang gắn với đơn đặt sân (trước đây đổi USED → ACTIVE được, khách dùng lại nhiều lần) | **Có (Admin)**: disable Sửa / Xóa khi `usedBookingId != null`, hiện lỗi 400 |
| 2 | Admin tạo / sửa chỉ chọn được `ACTIVE` hoặc `EXPIRED` (bỏ `USED`) | **Có (Admin)**: bỏ `USED` khỏi dropdown |
| 3 | Admin thu hồi voucher: chọn `EXPIRED` thì **không cần** hạn ở tương lai | **Có (Admin)**: bỏ validate ngày khi chọn EXPIRED |
| 4 | **Breaking:** `GET /api/v1/admin/vouchers` trả **dạng phân trang** `{ page, pageSize, totalItems, items }`, lọc / hiển thị trạng thái giống phía user (ACTIVE quá hạn = EXPIRED) | **Có (Admin)**: đọc `data.items`, thêm phân trang |
| 5 | Voucher Admin trả thêm `userName`, `userEmail`, `source`, `usedBookingId` | **Có (Admin)**: hiển thị |
| 6 | Voucher có trường mới `source`: `OWNER_CANCEL` / `FORCE_MAJEURE` / `ADMIN` (cả ví user và Admin) | **Có**: hiển thị nhãn nguồn |
| 7 | Chi tiết đơn đặt sân thêm `voucherId`, `voucherDiscountAmount`, `voucherReturned` | **Có**: hiển thị dòng giảm giá voucher |
| 8 | Chủ sân hủy đơn: response thêm `voucherReturned`; thông báo cho khách ghi rõ voucher được trả lại | Không bắt buộc |
| 9 | Voucher 100% (đơn 0đ): hủy sát giờ (< 48h) không còn được trả voucher, đúng chính sách như đơn có trả tiền. `voucherWillBeReturned` ở cancel-preview tính đúng cho đơn 0đ | Không (dùng `voucherWillBeReturned` như cũ) |

Không đổi: request đặt sân (`voucherId`), quy tắc áp voucher, cách tính tiền giảm, `GET /api/v1/wallet/vouchers` (chỉ thêm `source`), các message lỗi khi đặt sân.

## 2. Quy tắc nghiệp vụ

### 2.1 Nguồn voucher

| `source` | Nhãn gợi ý | Khi nào | % / hạn |
|---|---|---|---|
| `OWNER_CANCEL` | Đền bù chủ sân hủy đơn | Chủ sân hủy đơn: mỗi người đã trả tiền (người đặt, người góp chia tiền, người tham gia kèo LFG) nhận 1 mã | 10%, 30 ngày |
| `FORCE_MAJEURE` | Bù đắp do thời tiết | Admin phân xử khiếu nại là bất khả kháng | 5%, 30 ngày |
| `ADMIN` | Quà tặng từ SportNexus | Admin tạo tay | Admin chọn (1–100%) |

`sourceBookingId`: đơn dẫn tới việc cấp mã (null với `ADMIN`).

### 2.2 Trạng thái

- `ACTIVE`: dùng được. `USED`: đã dùng cho 1 đơn. `EXPIRED`: hết hạn / bị Admin thu hồi.
- Mã `ACTIVE` đã quá `expiredDate` **luôn được BE trả về `EXPIRED`** (cả user và Admin). FE dùng thẳng `status`, không tự so ngày.

### 2.3 Khi nào được dùng voucher lúc đặt sân

Chỉ cho chọn voucher khi **tất cả** đều đúng:

1. Đơn tạo ra đúng **1 booking**: 1 ca, hoặc nhiều ca **liền nhau trên cùng 1 sân con** (BE gộp thành 1 ca dài).
2. **Không** chia tiền (không có `participantIds`).
3. **Không** phải gói định kỳ (gói luôn ≥ 4 đơn).
4. Không phải tạo kèo LFG (luồng tạo kèo không nhận voucher).
5. Voucher của chính mình, `status = ACTIVE`.

Tiền giảm = `round(giá sau giảm gói × % / 100)`, không vượt giá. Số chính xác lấy từ response.

### 2.4 Khi hủy / hoàn tiền: voucher có được trả lại không?

| Trường hợp | Voucher |
|---|---|
| Khách hủy ≥ 48h trước giờ chơi (hoàn 50% / 80% / 100%) | Trả lại ví |
| Khách hủy < 48h (không hoàn) | **Mất** (vẫn USED) |
| Chủ sân hủy | Trả lại + nhận thêm mã 10% |
| Admin hủy đơn với % hoàn > 0 | Trả lại |
| Khiếu nại hoàn một phần | **Mất** |
| Khiếu nại hoàn 100% | Trả lại |

Voucher trả về đã quá hạn thì thành `EXPIRED`. FE không cần tự tính: dùng `voucherWillBeReturned` (cancel-preview) và `voucherReturned` (kết quả hủy, chi tiết đơn).

## 3. API

### 3.1 Ví voucher của tôi: `GET /api/v1/wallet/vouchers?status=`

`status`: `ACTIVE` | `USED` | `EXPIRED` | bỏ trống (tất cả). Mới nhất trước.

```json
{
  "statusCode": 200,
  "message": "Success",
  "data": [
    {
      "id": "3f2a...",
      "discountPercent": 10,
      "status": "ACTIVE",
      "source": "OWNER_CANCEL",
      "expiredDate": "2026-12-26T03:00:00+00:00",
      "sourceBookingId": "9b1c...",
      "createdAt": "2026-11-26T03:00:00+00:00"
    }
  ]
}
```

- **Mới:** `source`.
- Không có mã nào: 200, `data: []`, message `Bạn chưa có mã giảm giá nào`.
- `status` sai: 400 `status chỉ nhận: ACTIVE, USED, EXPIRED`.

### 3.2 Đặt sân có voucher: `POST /api/v1/bookings` (không đổi)

Body thêm `"voucherId": "<id>"`. Đặt qua AI: `POST /api/v1/ai/messages/{messageId}/book` cũng nhận `voucherId`, cùng quy tắc.

Response 201 (các trường liên quan):

```json
{
  "message": "Đặt sân thành công! Đã thanh toán 80,000 Điểm. Đã áp dụng voucher, tiết kiệm 20,000 Điểm.",
  "data": {
    "originalAmount": 100000,
    "recurringDiscountAmount": 0,
    "voucherId": "3f2a...",
    "voucherDiscountAmount": 20000,
    "discountAmount": 20000,
    "totalAmount": 80000
  }
}
```

Lỗi 400 (hiển thị nguyên `message`):

| Message | Khi nào |
|---|---|
| `Voucher chỉ được sử dụng khi đặt một đơn sân duy nhất.` | Ca rời / nhiều sân / gói định kỳ |
| `Hiện tại voucher không hỗ trợ đơn đặt sân chia tiền.` | Có chia tiền |
| `Không tìm thấy voucher` | Sai id / Admin đã xóa |
| `Voucher không thuộc quyền sở hữu của bạn` | Mã của người khác |
| `Voucher không còn khả dụng` | Đã USED / EXPIRED |
| `Voucher đã hết hạn` | Quá hạn |

Lỗi khác (thiếu số dư, ca đã có người đặt...) thì voucher **không bị trừ**.

### 3.3 Chi tiết đơn (**mới 3 trường**): `GET /api/v1/bookings/{id}`, `GET /api/v1/bookings/owner/{id}`, `GET /api/v1/bookings/admin/{id}`

```json
{
  "originalAmount": 100000,
  "discountType": null,
  "voucherId": null,
  "voucherDiscountAmount": 20000,
  "voucherReturned": true,
  "totalAmount": 80000
}
```

| Trường | Ý nghĩa |
|---|---|
| `voucherDiscountAmount` | Số tiền voucher đã giảm cho đơn. `0` = không dùng voucher |
| `voucherId` | Voucher đơn đang giữ. `null` khi không dùng **hoặc đã trả lại** |
| `voucherReturned` | `true` = đơn từng dùng voucher và voucher đã được trả lại ví |

Hiển thị: `voucherDiscountAmount > 0` thì thêm dòng "Voucher giảm: −20.000 Điểm"; `voucherReturned = true` thì thêm ghi chú "Voucher đã được trả lại ví". Màn chủ sân: ghi chú "Phần giảm do hệ thống bù" (chủ sân vẫn nhận đủ tiền).

### 3.4 Hủy đơn

- `GET /api/v1/bookings/{id}/cancel-preview` → `voucherWillBeReturned` (không đổi tên; nay tính đúng cho đơn 0đ).
- `POST /api/v1/bookings/{id}/cancel` → `voucherReturned` (không đổi).
- `POST /api/v1/bookings/owner/{id}/cancel` → `vouchersIssued` (số mã đền bù đã cấp) và **mới** `voucherReturned`.

### 3.5 Admin: `/api/v1/admin/vouchers` (role Admin)

#### Danh sách (**breaking**): `GET /api/v1/admin/vouchers?status=&page=1&pageSize=20`

- `page` mặc định 1, `pageSize` mặc định 20, tối đa 100.
- `status`: `ACTIVE` (chỉ còn hạn) | `USED` | `EXPIRED` (gồm ACTIVE quá hạn) | bỏ trống.

```json
{
  "statusCode": 200,
  "message": "Success",
  "data": {
    "page": 1,
    "pageSize": 20,
    "totalItems": 57,
    "items": [
      {
        "id": "3f2a...",
        "userId": "a1b2...",
        "userName": "Nguyễn Văn A",
        "userEmail": "a@example.com",
        "discountPercent": 10,
        "status": "USED",
        "source": "OWNER_CANCEL",
        "expiredDate": "2026-12-26T03:00:00+00:00",
        "sourceBookingId": "9b1c...",
        "usedBookingId": "7d8e...",
        "createdAt": "2026-11-26T03:00:00+00:00"
      }
    ]
  }
}
```

Trước đây `data` là mảng; nay là object, danh sách nằm ở `data.items`.

#### Chi tiết: `GET /api/v1/admin/vouchers/{id}`

Cùng dạng 1 phần tử `items` ở trên. 404 `Không tìm thấy voucher`.

#### Tạo: `POST /api/v1/admin/vouchers`

```json
{ "userId": "a1b2...", "discountPercent": 10, "status": "ACTIVE", "expiredDate": "2026-12-31T16:59:59Z" }
```

- 201 `Tạo voucher thành công`, `source = ADMIN`.
- 400: `UserId không hợp lệ` / `DiscountPercent phải nằm trong khoảng 1 đến 100` / `status chỉ nhận: ACTIVE, EXPIRED` / `ExpiredDate phải nằm trong tương lai` (chỉ khi ACTIVE).
- 404: `Không tìm thấy User`.

#### Sửa: `PUT /api/v1/admin/vouchers/{id}`

```json
{ "discountPercent": 10, "status": "EXPIRED", "expiredDate": "2026-11-26T00:00:00Z" }
```

- 200 `Cập nhật voucher thành công`.
- 400 **mới** `Voucher đang gắn với đơn đặt sân, không thể sửa hoặc xóa` (khi `usedBookingId != null`).
- 400 còn lại giống Tạo. **Thu hồi voucher:** gửi `status = EXPIRED`, `expiredDate` bất kỳ (gửi lại ngày cũ cũng được).

#### Xóa: `DELETE /api/v1/admin/vouchers/{id}`

- 200 `Xóa voucher thành công` (xóa mềm, voucher biến mất khỏi ví user).
- 400 **mới** `Voucher đang gắn với đơn đặt sân, không thể sửa hoặc xóa`.

## 4. Happy case / Unhappy case để FE test

### Happy case

| # | Thao tác | Kỳ vọng |
|---|---|---|
| H1 | Đặt 1 ca + voucher ACTIVE của mình | 201, trả giá sau giảm; voucher sang USED |
| H2 | Đặt nhiều ca liền nhau cùng sân + voucher | 201, giảm trên tổng đơn gộp |
| H3 | Đặt qua AI + voucher | Như H1 |
| H4 | Khách hủy ≥ 48h | Hoàn tiền; `voucherReturned = true`; voucher về ACTIVE |
| H5 | Chủ sân hủy | Khách hoàn 100%, voucher cũ trả lại + có thêm mã 10% `OWNER_CANCEL`; thông báo cho khách |
| H6 | Admin phân xử khiếu nại FORCE_MAJEURE | Người khiếu nại có mã 5% `FORCE_MAJEURE` |
| H7 | Admin tạo voucher cho user | 201, user thấy trong ví với `source = ADMIN` |
| H8 | Admin thu hồi voucher chưa dùng (status EXPIRED) | 200, user thấy EXPIRED, không dùng được nữa |
| H9 | Chi tiết đơn có voucher | Có `voucherDiscountAmount`; sau khi hủy có hoàn thì `voucherReturned = true` |
| H10 | Admin xem danh sách, đổi trang | Phân trang đúng `totalItems` |

### Unhappy case

| # | Thao tác | Kỳ vọng |
|---|---|---|
| U1 | Dùng voucher của người khác / đã dùng / hết hạn / đã bị xóa | 400 (mục 3.2), không trừ tiền |
| U2 | Voucher + chia tiền / ca rời / gói định kỳ | 400 |
| U3 | Hai thiết bị cùng dùng 1 voucher cùng lúc | 1 đơn thành công, đơn còn lại 400 `Voucher không còn khả dụng` |
| U4 | Khách hủy < 48h | Không hoàn, `voucherReturned = false`, voucher vẫn USED |
| U5 | Admin sửa / xóa voucher đã dùng cho đơn | 400 `Voucher đang gắn với đơn đặt sân...` |
| U6 | Admin tạo với status USED | 400 `status chỉ nhận: ACTIVE, EXPIRED` |
| U7 | Admin tạo / sửa ACTIVE với hạn ở quá khứ | 400 `ExpiredDate phải nằm trong tương lai` |
| U8 | `status` lọc sai (`?status=abc`) | 400 |
| U9 | User thường gọi `/admin/vouchers` | 403 |

## 5. Checklist FE theo màn hình

### Người chơi

- [ ] **Ví voucher:** tab ACTIVE / USED / EXPIRED (gọi `?status=`); thẻ voucher hiển thị `discountPercent`, hạn dùng, **nhãn nguồn theo `source`** (mục 2.1).
- [ ] **Đặt sân:** chỉ hiện chọn voucher khi đủ điều kiện mục 2.3; danh sách lấy `?status=ACTIVE`; hiện giá dự kiến; sau 201 hiển thị `voucherDiscountAmount` / `totalAmount` từ response; lỗi 400 hiển thị nguyên `message`.
- [ ] **Tạo kèo LFG / chia tiền / gói định kỳ:** ẩn chọn voucher.
- [ ] **Chi tiết đơn:** dòng "Voucher giảm" (`voucherDiscountAmount > 0`), ghi chú "Voucher đã được trả lại ví" (`voucherReturned`).
- [ ] **Hủy đơn:** popup xác nhận dùng `voucherWillBeReturned` ("Voucher sẽ được trả lại ví" / "Bạn sẽ mất voucher đã dùng"); sau khi hủy dùng `voucherReturned`, refetch ví voucher.

### Chủ sân

- [ ] **Chi tiết đơn:** nếu `voucherDiscountAmount > 0`, ghi chú "Khách dùng voucher, hệ thống bù phần giảm".
- [ ] **Hủy đơn:** hiển thị message BE (đã có câu "Hệ thống đã cấp mã giảm 10% cho N khách").

### Admin

- [ ] **Danh sách voucher:** đọc `data.items`, phân trang bằng `page` / `pageSize` / `totalItems`; cột tên + email chủ voucher, nguồn, trạng thái, đơn đã dùng (`usedBookingId`, link tới chi tiết đơn).
- [ ] **Form tạo / sửa:** dropdown status chỉ còn ACTIVE / EXPIRED; chỉ bắt hạn ở tương lai khi chọn ACTIVE.
- [ ] **Nút Sửa / Xóa:** disable khi `usedBookingId != null` (tooltip "Voucher đang gắn với đơn đặt sân"); vẫn xử lý lỗi 400 cùng nội dung.
- [ ] **Chi tiết đơn (Admin):** hiển thị 3 trường voucher như người chơi.
