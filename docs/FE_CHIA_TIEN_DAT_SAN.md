# Hướng dẫn FE: Đặt sân chia tiền (thanh toán từng người)

> Cập nhật BE ngày 25/11/2026. Lỗi đã gặp: thêm player.binh02 để chia tiền nhưng tài khoản đó không thấy gì.

## 1. Nguyên nhân lỗi vừa gặp và BE đã sửa

- Kiểm tra DB: player.binh02 chưa từng được thêm vào đơn nào. Các đơn test hôm nay đều chỉ có 1 người và đã thanh toán đủ (đơn thường).
- Nguyên nhân: trước đây BE chỉ dùng `participantIds` khi FE gửi kèm `isSplitPayment: true`. Thiếu cờ này thì BE bỏ qua danh sách bạn, trừ đủ tiền người tạo đơn, không báo lỗi.
- **BE đã sửa:** chỉ cần `participantIds` có người khác người tạo đơn là BE tự coi là đơn chia tiền. FE vẫn nên gửi `isSplitPayment: true` cho rõ ràng.
- Các đơn tạo sai trước đó không tự sửa được, cần tạo đơn mới để test lại (sau khi BE deploy bản mới).

## 2. Luồng tổng quát

- **Bước 1:** Người tạo đơn (host) tìm bạn bằng SĐT để lấy id tài khoản.
- **Bước 2:** Host tạo đơn kèm danh sách bạn. Host trả ngay phần của mình; ca sân được giữ, đơn ở trạng thái `PENDING`.
- **Bước 3:** Mỗi người bạn nhận thông báo, thấy đơn trong danh sách đơn của mình và bấm góp tiền.
- **Bước 4:** Đủ người góp thì đơn chuyển `PAID` (được xác nhận). Hoặc host trả nốt phần còn thiếu để xác nhận ngay.
- **Hết hạn:** quá hạn góp (30 phút từ lúc tạo đơn, hoặc giờ bắt đầu ca nếu sớm hơn) mà chưa đủ thì đơn tự hủy, hoàn tiền người đã trả, mở lại ca. Trước khi hủy khoảng 15 phút, host nhận thông báo nhắc trả bù.

## 3. Tìm bạn: GET /api/accounts/lookup?phone=...

Cần đăng nhập, có giới hạn số lần gọi.

| Trường response | Mô tả |
|---|---|
| `id` | Id tài khoản, dùng cho `participantIds` |
| `fullName`, `avatarUrl` | Hiển thị |
| `phoneMasked` | SĐT đã che, vd `******4567` |

Không tìm thấy: 404 "Không tìm thấy người dùng phù hợp với số điện thoại này".

## 4. Host tạo đơn: POST /api/v1/bookings

```
{
  "courtSlotId": "<id ca>",
  "isSplitPayment": true,
  "participantIds": ["<id bạn 1>", "<id bạn 2>"]
}
```

- `participantIds` là **id tài khoản** (lấy từ lookup), không phải username / SĐT. Không đưa id của host vào.
- Cách chia: tiền mỗi ca chia đều cho (host + số bạn), làm tròn xuống; phần lẻ host trả.
- Không hỗ trợ chia tiền khi: dùng voucher (400), gói đặt định kỳ (400).

Response 201 `data` (các trường liên quan):

| Trường | Mô tả |
|---|---|
| `id` | Id đơn |
| `isSplitPayment` | `true` nếu là đơn chia tiền. **FE nên kiểm tra trường này** |
| `totalAmount` | Tổng tiền đơn |
| `totalAmountPaid` | Phần host vừa trả |
| `paymentDeadline` | Hạn góp tiền (giờ VN) |

Message ví dụ: "Đã giữ chỗ 1 ca. Bạn đã trả 50,000 Điểm; đơn được xác nhận khi 1 người còn lại góp đủ trước 14:30 25/11/2026."

### Lỗi thường gặp khi tạo

| Status | Message (rút gọn) |
|---|---|
| 400 | Một hoặc nhiều người chơi được mời góp tiền không tồn tại hoặc tài khoản đang bị khóa |
| 400 | Số dư không đủ để trả phần của bạn (... Điểm, số dư hiện tại ... Điểm) |
| 400 | Hiện tại voucher không hỗ trợ đơn đặt sân chia tiền. |
| 400 | Gói đặt sân định kỳ không hỗ trợ chia tiền... |

## 5. Người được mời xem đơn

| API | Ghi chú |
|---|---|
| `GET /api/v1/bookings/my-bookings?status=PENDING` | Đơn đang chờ góp (bỏ `status` để lấy tất cả) |
| `GET /api/v1/bookings/upcoming` | Đơn sắp tới, gồm cả đơn chờ góp |
| `GET /api/v1/bookings/{id}` | Chi tiết, có danh sách `participants` |

Trường cần dùng trong danh sách (`my-bookings` / `upcoming`):

| Trường | Mô tả |
|---|---|
| `myRole` | `Host` hoặc `Participant` (được mời) |
| `bookingStatus` | `PENDING` = đang chờ góp; `PAID` = đã xác nhận; `CANCELLED` |
| `myAmount` | Số tiền phần của mình |
| `myPaymentStatus` | `PENDING` = mình chưa góp; `HELD` = đã góp (tiền tạm giữ trong ví) |
| `participantCount` | Số người trong đơn (tính cả host) |

**Hiện nút "Góp tiền"** khi: `myRole = Participant`, `bookingStatus = PENDING`, `myPaymentStatus = PENDING`.

Chi tiết đơn (`GET /bookings/{id}`) có `paidAmount`, `pendingAmount` và `participants[]`: `userId`, `fullName`, `avatarUrl`, `isHost`, `amountContributed`, `paymentStatus`, `isCheckedIn`. Dùng để hiện ai đã góp / chưa góp.

Người được mời cũng nhận thông báo "Bạn được mời góp tiền đặt sân" (SignalR + trong app), `referenceId` là id đơn.

## 6. Người được mời góp tiền: POST /api/v1/bookings/{id}/join

Không cần body. Tiền được tạm giữ trong ví của chính người đó tới khi chơi xong.

| Status | Message |
|---|---|
| 200 | Góp tiền thành công. Còn N người chưa góp |
| 200 | Góp tiền thành công. Mọi người đã góp đủ, đơn đặt sân đã được xác nhận |
| 400 | Đơn đặt sân này đã bị hủy, không thể góp tiền |
| 400 | Đơn đặt sân đã được xác nhận, không cần góp thêm |
| 400 | Đã quá hạn góp tiền, đơn sẽ tự hủy |
| 400 | Không tìm thấy yêu cầu góp tiền hoặc bạn đã trả rồi |
| 400 | Số dư không đủ... |

## 7. Host trả thay phần còn thiếu: POST /api/v1/bookings/{id}/pay-remaining

Chỉ host gọi, khi đơn còn `PENDING`. Host trả nốt phần của những người chưa góp; những người chưa góp bị bỏ khỏi đơn; đơn được xác nhận ngay.

- 200: "Đã trả thêm X Điểm, đơn đặt sân đã được xác nhận"
- 403: "Chỉ người tạo đơn mới được trả thay"
- 400: "Đơn không ở trạng thái chờ góp tiền" / số dư không đủ

## 8. Host mời thêm người: POST /api/v1/bookings/{id}/participants

Body: `{ "participantIds": ["..."] }`. Chỉ dùng được khi:

- Người gọi là host.
- Đơn đang `PENDING` (chờ góp) và chưa quá hạn. **Đơn đã thanh toán đủ (đơn thường) không thêm người được**, BE trả 400 "Chỉ mời thêm người góp tiền khi đơn chia tiền đang chờ góp".
- Chưa có người bạn nào góp tiền (nếu có thì 400 "Không thể chia lại tiền vì đã có thành viên góp tiền").

BE chia lại tiền đều cho mọi người và hoàn phần dư cho host. Response `data`: `totalParticipants`, `amountPerPerson`, `hostShare`, `hostRefunded`.

## 9. Checklist FE

- Lấy id bạn qua lookup SĐT, gửi `participantIds` + `isSplitPayment: true` khi tạo đơn.
- Sau khi tạo, kiểm tra `data.isSplitPayment = true`; nếu false nghĩa là đơn thường, báo người dùng.
- Không thêm bạn sau khi đã thanh toán đủ; muốn chia tiền thì phải chọn bạn ngay lúc tạo đơn.
- Màn "Đơn của tôi" của người được mời: hiện đơn `PENDING` có `myRole = Participant`, nút "Góp tiền" gọi `/join`.
- Hiện toast theo `message` cho mọi response lỗi (400 / 403 / 404).
- Hiện hạn góp (`paymentDeadline`) và danh sách ai đã góp / chưa góp trong chi tiết đơn.
