# Trợ lý AI (ChatBot): BE đã sửa gì và FE cần làm gì

Ngày: 26/11/2026. Bổ sung cho tài liệu `FE_AI_CHATBOT.md` (25/11). Áp dụng cho cả web và app.

Tài liệu gồm 5 phần:
1. Tóm tắt.
2. Thay đổi của BE mà FE không cần sửa gì.
3. API mới / trường mới FE nên dùng.
4. Việc FE cần làm, xếp theo mức độ ưu tiên.
5. Đề xuất cải thiện giao diện.

---

## 1. Tóm tắt

- **Không có thay đổi phá vỡ.** FE hiện tại vẫn chạy bình thường. Mọi trường mới đều là trường thêm, mọi tham số mới đều không bắt buộc.
- Có một thay đổi về hành vi: `POST /api/v1/ai/sessions` giờ **trả lại phiên trống đang có** (mã 200) thay vì tạo thêm phiên rỗng mới (mã 201).
- BE đã sửa 4 lỗi tìm kiếm và một số điểm nhỏ (phần 2). Các thay đổi này chỉ làm kết quả chính xác hơn, FE không phải sửa.
- BE thêm 4 thứ mới để FE làm giao diện tốt hơn (phần 3): `errorCode` cho từng loại lỗi, `isAvailable` cho kèo và giải trong lịch sử, phân trang, và đặt sân nâng cao (nhiều ca liên tiếp, voucher, chia tiền).

---

## 2. Thay đổi của BE mà FE không cần sửa gì

| # | Trước đây | Bây giờ |
|---|---|---|
| 1 | Hỏi "sân ở Quận 1" thì ra lẫn cả sân Quận 10, 11, 12 (tương tự "Phường 1" khớp "Phường 12"). Số cuối tên sân còn bị dính vào số nhà khi so khớp. | Chỉ khớp đúng khu vực, không cắt ngang con số. |
| 2 | Đang ở TP.HCM (có GPS) mà hỏi "kèo ở Đà Nẵng" thì luôn không có kết quả (bị giới hạn 30 km quanh vị trí hiện tại). | Đã nói khu vực thì lọc theo khu vực đó. Vị trí GPS chỉ dùng để sắp xếp gần trước. |
| 3 | 15h hỏi "sân sáng nay" thì nhận câu "chưa có sân trống phù hợp", dễ hiểu nhầm là hết sân. | Trả câu rõ ràng: "Khung giờ 05:00-11:00 hôm nay đã qua rồi (bây giờ là 15:00)…" |
| 4 | Hỏi giờ cụ thể ("7h tối") thì chỉ ra ca bắt đầu đúng 19:00, bỏ sót ca 18:30 và 19:30. | Nới thêm 30 phút mỗi bên: ra các ca bắt đầu từ 18:30 đến 19:30. |
| 5 | Tìm giải bỏ qua khu vực người dùng nói. | Lọc giải theo khu vực của cơ sở tổ chức. Không có thì câu trả lời nhắc lại khu vực đó. |
| 6 | Giải lệ phí 0 hiện "lệ phí 0 Điểm". | Hiện "miễn phí đăng ký". |
| 7 | Chỉ lọc link có `http` / `www` trong câu trả lời của AI. | Lọc thêm tên miền trần (vd `abc.vn`), email và số điện thoại Việt Nam. Số tiền (vd `10.000 Điểm`) vẫn giữ nguyên. |
| 8 | Giới hạn 5 câu / phút không tính các lần Gemini lỗi, nên người dùng có thể bấm gửi lại liên tục khi AI lỗi. | Lần lỗi cũng được tính. Câu báo ghi rõ số giây phải chờ ("vui lòng đợi khoảng 42 giây"). |
| 9 | Bấm "Cuộc trò chuyện mới" nhiều lần tạo ra hàng loạt phiên rỗng. | Đã có phiên trống thì BE trả lại phiên đó. |

---

## 3. API mới / trường mới

Mọi API vẫn có dạng `{ statusCode, message, data, errorCode, errorDetail }`. `message` vẫn là câu tiếng Việt viết sẵn cho người dùng, FE vẫn có thể hiển thị nguyên văn.

### 3.1. `errorCode` cho từng loại lỗi

Trước đây FE phải đọc `message` để biết loại lỗi. Giờ mọi lỗi của trợ lý AI đều có `errorCode`. Với lỗi cần chờ, `errorDetail.retryAfterSeconds` cho biết số giây cần chờ.

| errorCode | HTTP | Khi nào | FE nên làm gì |
|---|---|---|---|
| `AI_MESSAGE_INVALID` | 400 | Câu hỏi rỗng hoặc dài hơn 1000 ký tự | Chặn ngay ở ô nhập (đếm ký tự, khóa nút Gửi khi rỗng) |
| `AI_NOT_CONFIGURED` | 503 | Server chưa cấu hình AI | Hiện "Trợ lý tạm ngưng", ẩn ô nhập |
| `AI_BUSY` | 429 | Câu trước chưa trả lời xong | Không nên xảy ra nếu FE khóa nút Gửi khi đang chờ. Nếu gặp: thử lại sau vài giây |
| `AI_RATE_LIMITED` | 429 | Gửi quá 5 câu / phút. `errorDetail: { retryAfterSeconds }` | Khóa nút Gửi, đếm ngược đúng số giây, hết giờ thì mở lại |
| `AI_OVERLOADED` | 503 | AI hết lượt gọi. `errorDetail: { retryAfterSeconds: 60 }` | Banner "Trợ lý đang quá tải" + nút "Thử lại" sau đếm ngược |
| `AI_UNAVAILABLE` | 502 | AI lỗi hoặc quá thời gian chờ | Nút "Thử lại" ngay dưới câu hỏi vừa gửi |
| `AI_SESSION_NOT_FOUND` | 404 | Phiên không tồn tại, của người khác hoặc đã xóa | Bỏ phiên khỏi danh sách, mở phiên mới |
| `AI_SUGGESTION_NOT_FOUND` | 404 | `messageId` sai khi đặt sân / mở kèo | Tải lại tin nhắn của phiên |
| `AI_SLOT_NOT_SUGGESTED` | 400 | Ca được chọn không có trong tin gợi ý đó | Lỗi phía FE (gửi sai id): kiểm tra lại code |
| `AI_SLOTS_NEEDED_REQUIRED` | 400 | Mở kèo nhưng chưa chọn số người | Mở bộ chọn số người (1–30) rồi gửi lại |

Lưu ý quan trọng: với các lỗi 429, 502, 503, **câu hỏi của người dùng không được lưu**. FE phải giữ lại nội dung ô nhập (hoặc giữ bong bóng câu hỏi với nút "Gửi lại") để người dùng không phải gõ lại.

Ví dụ:

```json
{
  "statusCode": 429,
  "message": "Bạn gửi câu hỏi quá nhanh, vui lòng đợi khoảng 42 giây rồi thử lại",
  "data": null,
  "errorCode": "AI_RATE_LIMITED",
  "errorDetail": { "retryAfterSeconds": 42 }
}
```

Lỗi từ luồng đặt sân / mở kèo chuẩn (hết tiền, ca đã bị đặt, bị cấm đặt sân…) vẫn giữ nguyên `statusCode` và `message` như khi đặt sân thường.

### 3.2. `isAvailable` cho kèo và giải trong lịch sử

Trước đây chỉ ca sân (`facilities[].slots[].isAvailable`) được tính lại khi tải lịch sử. Giờ có thêm:

| Trường | Ý nghĩa |
|---|---|
| `lfgCards[].isAvailable` | Kèo còn nhận suất ngay lúc này (còn suất, chưa tới giờ, chưa bị hủy, cơ sở đang hoạt động) |
| `lfgCards[].remainingSlots` | Khi tải lịch sử, được cập nhật theo số suất còn lại hiện tại |
| `tournaments[].isAvailable` | Giải còn mở đăng ký ngay lúc này |

Câu trả lời mới (`POST chat`) luôn có `isAvailable = true`. Chỉ `GET /sessions/{id}/messages` tính lại các giá trị này.

### 3.3. Phân trang

Cả hai tham số đều không bắt buộc. Không truyền thì BE trả hết như cũ.

**Danh sách phiên:** `GET /api/v1/ai/sessions?page=1&pageSize=20`

- `page` bắt đầu từ 1. `pageSize` từ 1 đến 50 (mặc định 20 khi có `page`).
- Mới nhất trước. Trả về ít hơn `pageSize` nghĩa là đã hết.

**Tin nhắn của phiên:** `GET /api/v1/ai/sessions/{id}/messages?limit=20&before={messageId}`

- `limit` từ 1 đến 100: lấy các tin **gần nhất**, vẫn xếp cũ trước, mới sau.
- `before` = id của tin cũ nhất đang hiển thị: lấy các tin cũ hơn tin đó (dùng khi cuộn lên).
- Trả về ít hơn `limit` nghĩa là đã tới đầu cuộc trò chuyện.
- `before` không tồn tại thì trả 404.

### 3.4. Đặt sân nâng cao từ gợi ý của AI

`POST /api/v1/ai/messages/{messageId}/book`, body:

```json
{
  "courtSlotId": "…",
  "numberOfSlots": 2,
  "voucherId": null,
  "isSplitPayment": false,
  "participantIds": []
}
```

| Trường | Bắt buộc | Ý nghĩa |
|---|---|---|
| `courtSlotId` | Có | Ca gốc, phải nằm trong tin gợi ý `messageId` |
| `numberOfSlots` | Không (mặc định 1) | Số ca liên tiếp tính từ ca gốc, giống `POST /api/v1/bookings` |
| `voucherId` | Không | Mã giảm giá của người dùng |
| `isSplitPayment` | Không | Chia tiền với bạn bè |
| `participantIds` | Không | Id bạn bè góp tiền (không gồm người đặt). Mỗi người có 30 phút để góp |

Chỉ ca gốc cần nằm trong gợi ý. Các ca liên tiếp, voucher, chia tiền được luồng đặt sân chuẩn kiểm tra như khi đặt sân bình thường. Ví dụ: voucher chỉ dùng được khi kết quả là 1 đơn; ca liên tiếp phải cùng sân và nối giờ nhau. Các ca liên tiếp được gộp thành 1 đơn dài hơn.

Body cũ `{ courtSlotId }` vẫn chạy như trước.

---

## 4. Việc FE cần làm

### Ưu tiên 1 (nên làm ngay)

- [ ] Xử lý lỗi theo `errorCode` (bảng 3.1) thay vì chỉ hiện `message`.
- [ ] `AI_RATE_LIMITED` / `AI_OVERLOADED`: khóa nút Gửi, đếm ngược theo `errorDetail.retryAfterSeconds`.
- [ ] Khi bị lỗi 429 / 502 / 503: giữ lại câu hỏi (ô nhập hoặc bong bóng có nút "Gửi lại").
- [ ] Khóa nút Gửi trong lúc chờ AI trả lời (tối đa khoảng 45 giây), hiện hiệu ứng "đang trả lời…".
- [ ] Card kèo / card giải trong lịch sử: `isAvailable = false` thì làm mờ và đổi nút thành "Hết suất" / "Đã đóng đăng ký".
- [ ] Mở kèo: nếu `reply.intent.slotsNeeded` null (hoặc nhận `AI_SLOTS_NEEDED_REQUIRED`) thì bắt chọn số người trước khi gọi `POST …/lfg`.

### Ưu tiên 2

- [ ] Danh sách phiên: cuộn vô hạn với `page` / `pageSize`.
- [ ] Màn chat: lần đầu tải `limit=20`, cuộn lên đầu thì tải thêm với `before`. Giữ nguyên vị trí cuộn sau khi chèn tin cũ.
- [ ] Màn xác nhận đặt sân: thêm chọn số ca liên tiếp, voucher, chia tiền (phần 3.4).
- [ ] Sau khi đặt sân thành công: lấy tổng tiền từ kết quả đặt sân. Giá có thể đã đổi so với lúc AI gợi ý.

### Ưu tiên 3

- [ ] Nút "Cuộc trò chuyện mới": nếu BE trả 200 (phiên trống có sẵn) thì chỉ cần chuyển sang phiên đó, không thêm dòng mới vào danh sách.
- [ ] Gửi `lat` / `lng` khi người dùng cho phép vị trí (phải gửi đủ cả hai, sai hoặc thiếu một thì BE bỏ qua).

---

## 5. Đề xuất cải thiện giao diện

### 5.1. Bong bóng chat

- Hiển thị `reply.message` giữ nguyên xuống dòng (`\n`).
- Khi tin có `facilities` / `lfgCards` / `tournaments`, có thể **ẩn phần danh sách bằng chữ** trong `message` (từ dòng "Mình tìm được…") và chỉ giữ câu dẫn (đoạn trước `\n\n` đầu tiên). Danh sách hiện bằng card bên dưới để dễ bấm.
- Hiện giờ gửi theo giờ Việt Nam ở dưới mỗi bong bóng.

### 5.2. Card sân (`facilities`)

- Đầu card: tên cơ sở, địa chỉ, môn, nhãn "từ {minPricePerHour} Điểm/giờ".
- Thân card: dãy "chip" ca giờ (tối đa 6), mỗi chip ghi `HH:mm–HH:mm dd/MM · giá`.
- Chip có `isAvailable = false`: làm mờ, gạch ngang, không bấm được.
- Bấm chip: mở bottom sheet xác nhận đặt sân (5.5).
- Intent `CREATE_LFG`: đổi nhãn nút thành "Mở kèo ở ca này" và mở sheet mở kèo (5.6).

### 5.3. Card kèo (`lfgCards`)

- Môn, cơ sở, giờ chơi, chủ kèo, trình độ, "còn {remainingSlots} suất", "{pricePerPerson} Điểm/người".
- Nút "Xem kèo": chuyển sang màn chi tiết kèo (`lfgCardId`).
- `isAvailable = false`: làm mờ, nút "Hết suất".

### 5.4. Card giải (`tournaments`)

- Tên giải, môn, cơ sở, ngày khai mạc, hạn đăng ký, cấp giải (Ao làng / Bán chuyên / Chuyên nghiệp), lệ phí (0 thì ghi "Miễn phí").
- Nút "Xem giải": chuyển sang màn chi tiết giải (`tournamentId`).
- `isAvailable = false`: làm mờ, nút "Đã đóng đăng ký".

### 5.5. Bottom sheet xác nhận đặt sân

- Thông tin ca: sân, giờ, giá.
- Bộ chọn "Số ca liên tiếp" (mặc định 1), chọn voucher, công tắc "Chia tiền" + chọn bạn bè.
- Nút "Xác nhận đặt": khóa nút trong lúc gọi API để tránh bấm 2 lần.
- Thành công: hiện vé / chuyển tới "Đơn của tôi", đồng thời đánh dấu chip ca đó là đã đặt.
- Thất bại (ca vừa bị người khác đặt, không đủ tiền…): hiện `message` và tải lại tin nhắn để cập nhật `isAvailable`.

### 5.6. Bottom sheet mở kèo

- Bộ chọn số người cần tìm thêm (1–30), điền sẵn `reply.intent.slotsNeeded` nếu có.
- Chọn trình độ (`BEGINNER | INTERMEDIATE | ADVANCED | PROFESSIONAL`), ô mô tả.
- Ghi rõ: kèo phải mở trước giờ chơi một khoảng tối thiểu, chưa đủ người khi tới mốc chốt thì kèo tự hủy và hoàn tiền.

### 5.7. Trạng thái chờ và lỗi

- Đang chờ: bong bóng "Trợ lý đang trả lời…" có 3 chấm động, nút Gửi bị khóa.
- Lỗi có `retryAfterSeconds`: dải thông báo phía trên ô nhập "Vui lòng đợi 42 giây", đếm lùi từng giây.
- `AI_UNAVAILABLE`: bong bóng câu hỏi có biểu tượng lỗi và nút "Gửi lại".

### 5.8. Danh sách phiên và màn trống

- Mỗi dòng: tiêu đề phiên, tin nhắn cuối (đã cắt 80 ký tự), thời gian tương đối ("5 phút trước").
- Vuốt hoặc nút ⋯ để xóa phiên, có hộp xác nhận.
- Màn chat trống: hiện vài câu gợi ý bấm nhanh, ví dụ "Tìm sân cầu lông tối nay gần tôi", "Có kèo bóng đá cuối tuần không?", "Tạo kèo pickleball thứ 7, cần thêm 3 người", "Hủy đặt sân được hoàn bao nhiêu?".

---

## Phụ lục: những gì BE chưa làm

- Chặn gửi song song (`AI_BUSY`) và đếm lần lỗi đang lưu trong bộ nhớ của từng server. Hiện BE chạy 1 server nên đúng. Nếu sau này chạy nhiều server thì cần chuyển sang Redis.
- Mỗi câu tìm theo khu vực vẫn tải danh sách cơ sở để so khớp không dấu. Hiện vẫn nhanh, sẽ tối ưu khi dữ liệu lớn.
- Chưa hỗ trợ đặt gói định kỳ (nhiều tuần) từ gợi ý của AI. Muốn đặt định kỳ thì dùng luồng đặt sân thường.
