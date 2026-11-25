# Trợ lý AI (ChatBot): những gì FE cần sửa

Ngày: 25/11/2026. Áp dụng cho web (nút robot tròn màu xanh ở góc phải) và app.

Tài liệu gồm 3 phần:
1. Thay đổi của BE mà FE phải biết.
2. Việc FE cần sửa, xếp theo mức độ ưu tiên.
3. Giao diện đề xuất.

---

## 1. API và thay đổi của BE

Mọi API cần đăng nhập (Bearer token). Kết quả có dạng `{ statusCode, message, data }`. Khi có lỗi, FE hiển thị nguyên văn `message` (tiếng Việt, đã viết sẵn cho người dùng).

| Việc | API | Body |
|---|---|---|
| Gửi câu hỏi (phiên mới hoặc phiên có sẵn) | `POST /api/v1/ai/chat` | `{ message, sessionId?, lat?, lng? }` |
| Gửi câu hỏi trong phiên | `POST /api/v1/ai/sessions/{id}/chat` | `{ message, lat?, lng? }` |
| Tạo phiên trống | `POST /api/v1/ai/sessions` | (không có) |
| Danh sách phiên (mới nhất trước) | `GET /api/v1/ai/sessions` | (không có) |
| Tin nhắn của 1 phiên | `GET /api/v1/ai/sessions/{id}/messages` | (không có) |
| Xóa phiên | `DELETE /api/v1/ai/sessions/{id}` | (không có) |
| Đặt 1 ca AI đã gợi ý | `POST /api/v1/ai/messages/{messageId}/book` | `{ courtSlotId }` |
| Mở kèo ở 1 ca AI đã gợi ý | `POST /api/v1/ai/messages/{messageId}/lfg` | `{ courtSlotId, slotsNeeded?, skillLevelTag?, description? }` |

`messageId` là `reply.id`, tức id của tin trả lời của AI (không phải tin của người dùng). Ca được chọn phải nằm trong chính tin đó. Nếu không, BE trả 400.

### Kết quả `POST chat` (`data`)

```jsonc
{
  "sessionId": "…", "sessionTitle": "tìm sân cầu lông tối mai",
  "userMessage": { "id": "…", "sender": "USER", "message": "…", "createdAt": "…" },
  "reply": {
    "id": "…", "sender": "BOT",
    "message": "Mình tìm sân cầu lông tối mai cho bạn.\n\nMình tìm được 2 cơ sở còn ca trống:\n1. …",
    "intent": { "intent": "SEARCH_COURT", "sport": "Cầu lông", "location": null, "date": "2026-11-26",
                "timeFrom": "17:00", "timeTo": "22:00", "maxPrice": null, "slotsNeeded": null },
    "facilities": [ {
        "facilityId": "…", "facilityName": "…", "address": "…", "sportName": "Cầu lông",
        "minPrice": 200000,          // giá ca rẻ nhất (giá cả ca)
        "minPricePerHour": 100000,   // MỚI: giá mỗi giờ thấp nhất
        "slots": [ { "courtSlotId": "…", "courtId": "…", "courtName": "Sân 1",
                     "startTime": "2026-11-26T12:00:00+00:00", "endTime": "2026-11-26T14:00:00+00:00",
                     "price": 200000,
                     "isAvailable": true } ]   // MỚI
    } ],
    "lfgCards": [ { "lfgCardId": "…", "facilityName": "…", "facilityAddress": "…", "sportName": "…", "hostName": "…",
                    "startTime": "…", "endTime": "…", "remainingSlots": 2, "pricePerPerson": 50000, "skillLevelTag": "INTERMEDIATE" } ],
    "tournaments": [ { "tournamentId": "…", "name": "…", "sportName": "…", "facilityName": "…", "startDate": "…",
                       "registrationDeadline": "…", "tier": "AMATEUR|SEMI_PRO|PRO", "minEntryFee": 100000 } ],
    "createdAt": "…"
  }
}
```

Giờ trả về ở dạng ISO 8601. FE luôn hiển thị theo giờ Việt Nam (`Asia/Ho_Chi_Minh`). Tiền luôn ghi đơn vị **Điểm**, không ghi đ / VNĐ / k.

### Thay đổi mới của BE (25/11)

| Thay đổi | FE cần làm |
|---|---|
| `slots[].isAvailable`. Câu trả lời mới luôn là `true`. Khi tải lại lịch sử (`GET …/messages`), BE tính lại theo trạng thái ca hiện tại: ca đã có người đặt, đã qua giờ, hoặc cơ sở bị khóa / tạm ngưng thì là `false`. | Ẩn hoặc làm mờ nút **Đặt** khi `isAvailable = false`, ghi "Đã hết chỗ". |
| `facilities[].minPricePerHour`. Câu trả lời có dạng "từ X Điểm/giờ". | Trên thẻ cơ sở ghi "từ {minPricePerHour} Điểm/giờ". Mỗi ca ghi giá cả ca `price` kèm thời lượng ("2 giờ"). |
| 429 mới: "Trợ lý đang trả lời câu trước của bạn, vui lòng đợi một chút rồi gửi tiếp". Mỗi người chỉ được 1 câu đang chờ trả lời. | Khóa ô nhập và nút gửi khi đang chờ (xem mục 2.2). |
| Gemini trả lời chậm: BE chờ tối đa khoảng 45 giây cho mọi model, rồi trả 502. | Đặt timeout phía FE ≥ 60 giây. Đừng tự gửi lại khi chưa có kết quả. |
| AI không còn gợi ý ca hoặc kèo ở cơ sở bị khóa / tạm ngưng, giải đã khai mạc, hay ca mở kèo trước mốc chốt. | Không cần làm gì. |
| Câu trả lời của AI không còn chứa đường link. | Vẫn phải hiển thị như văn bản thuần (mục 2.3). |

### Mã lỗi cần xử lý

| Mã | Khi nào | Hiển thị |
|---|---|---|
| 400 | Câu hỏi rỗng hoặc quá 1000 ký tự; khi đặt / mở kèo: ca không có trong gợi ý, ca đã có người đặt, đã qua giờ, cơ sở tạm ngưng, thiếu `slotsNeeded`… | `message` của BE |
| 403 | Bị tạm khóa quyền đặt sân (hủy nhiều lần). `data.bookingBannedUntil` | `message` |
| 404 | Phiên hoặc gợi ý không thuộc tài khoản này | Tải lại danh sách phiên |
| 429 | Gửi quá 5 câu / phút, hoặc câu trước chưa trả lời xong | `message`, cho gửi lại sau |
| 502 / 503 | Gemini lỗi, quá tải, chưa cấu hình | `message` kèm nút **Thử lại** (gửi lại đúng câu cũ) |

---

## 2. Việc FE cần sửa (ưu tiên từ trên xuống)

### 2.1 Đặt qua AI xong, trang đặt sân vẫn hiện ca còn trống — lỗi đã được báo

BE đã kiểm tra: đặt qua AI thì ca chuyển sang `Booked` và đơn ở trạng thái `PAID`. Đặt tay lại ca đó thì BE trả 400. Dữ liệu trên Neon không có ca nào bị đặt trùng. Lỗi nằm ở FE đang hiển thị dữ liệu cũ. Cần sửa:
- Sau khi `POST /ai/messages/{id}/book` trả 201:
  - xóa / làm mới (invalidate) cache lịch trống của cơ sở và ngày đó (`GET /api/v1/facilities/{id}/availability?date=…`, `GET /api/v1/courts/{courtId}/slots?date=…`), lịch đặt của tôi và số dư ví;
  - nếu dùng React Query / SWR thì gọi `invalidateQueries` cho các key đó.
- Trong thẻ gợi ý của AI: đổi ca vừa đặt thành "Đã đặt ✓", tắt nút. Khi mở lại phiên, dùng `isAvailable` từ BE.
- Trang đặt sân phải tải lại lịch trống mỗi khi mở hoặc quay lại trang (refetch on focus / mount), không giữ state cũ trong store.

### 2.2 Trạng thái đang tải và gửi trùng

- Khi đã gửi: hiện ngay tin của người dùng (optimistic) và bong bóng "Trợ lý đang soạn…" (ba chấm). Khóa ô nhập và nút gửi tới khi có kết quả. Không cho Enter gửi tiếp.
- Nút gửi chỉ bật khi ô nhập có chữ (đã trim) và ≤ 1000 ký tự. Hiện bộ đếm `x/1000` khi gần giới hạn.
- Lỗi 502 / 503 / 429 / mạng:
  - giữ tin của người dùng, đánh dấu "Chưa gửi được" kèm nút **Thử lại**;
  - không xóa nội dung người dùng đã gõ.
- Chống double-click cho nút **Đặt** và **Mở kèo**: khóa nút trong lúc chờ.

### 2.3 Hiển thị nội dung — bảo mật

- `message` là **văn bản thuần** có xuống dòng `\n` và danh sách đánh số / gạch đầu dòng "•". Hiển thị bằng `white-space: pre-line` hoặc tách theo `\n`.
- **Không** dùng `dangerouslySetInnerHTML` / `v-html`, không render markdown thành HTML. Tên sân, địa chỉ, tên giải do người khác nhập, có thể chứa HTML hoặc script.
- Không tự biến chữ trong câu trả lời thành link.
- Danh sách sân / kèo trong `message` là bản tóm tắt. Phần chính để người dùng thao tác là **thẻ** dựng từ `facilities` / `lfgCards` / `tournaments` (2.4). Có thể rút gọn `message` chỉ còn đoạn đầu (trước `\n\n` đầu tiên) khi có thẻ, để không lặp nội dung.

### 2.4 Thẻ gợi ý

**Sân** (`facilities`, tối đa 5 cơ sở, mỗi cơ sở tối đa 6 ca):
- Đầu thẻ: tên cơ sở, địa chỉ, môn, "từ {minPricePerHour} Điểm/giờ", link "Xem cơ sở" sang trang chi tiết.
- Các ca dạng chip hoặc nút: `Sân 1 · 19:00–21:00 · T5 26/11 · 200.000 Điểm`. Chip có `isAvailable = false` thì làm mờ, gạch ngang, ghi "Hết chỗ".
- Bấm một ca mở **hộp xác nhận** (bắt buộc, không đặt ngay):
  - thông tin: cơ sở, sân con, ngày giờ (giờ VN), thời lượng, giá, số dư ví hiện tại;
  - một dòng luật hủy: "Hủy trước 7 ngày hoàn 100%, 3–7 ngày 80%, 48 giờ–3 ngày 50%, dưới 48 giờ không hoàn";
  - nút **Xác nhận đặt** gọi `POST /ai/messages/{reply.id}/book`.
- Đặt thành công (201):
  - toast "Đặt sân thành công" kèm `data.remainingBalance`;
  - nút "Xem vé" sang chi tiết đơn `data.id`;
  - làm mới các cache như ở 2.1.
- Thiếu tiền: hiện `message` kèm nút **Nạp tiền** sang trang ví.

**Mở kèo** (`intent.intent = CREATE_LFG`, thẻ giống thẻ sân):
- Hộp xác nhận có thêm:
  - ô chọn **số người cần tìm** (1–30), điền sẵn `intent.slotsNeeded` nếu có;
  - trình độ (BEGINNER / INTERMEDIATE / ADVANCED / PROFESSIONAL), không bắt buộc;
  - mô tả.
- Nhắc: "Kèo chốt người 48 giờ trước giờ chơi; chưa đủ người thì tự hủy và hoàn tiền".
- Gọi `POST /ai/messages/{reply.id}/lfg`. Thành công thì chuyển sang chi tiết kèo vừa tạo.

**Kèo** (`lfgCards`): môn, cơ sở, giờ, "còn {remainingSlots} suất", "{pricePerPerson} Điểm/người", trình độ, chủ kèo. Bấm vào thì mở trang chi tiết kèo để nhận suất. Không nhận suất ngay trong chat.

**Giải** (`tournaments`): tên, môn, cơ sở, ngày khai mạc, hạn đăng ký, cấp (AMATEUR = Ao làng, SEMI_PRO = Bán chuyên, PRO = Chuyên nghiệp), lệ phí. Bấm vào thì mở trang chi tiết giải.

Không có kết quả: không hiện thẻ, chỉ hiện `message` (BE đã viết gợi ý đổi ngày / giờ / khu vực).

### 2.5 Phiên và lịch sử

- Mở widget lần đầu: gọi `GET /ai/sessions`. Có phiên thì mở phiên mới nhất và tải `GET …/messages`; không có thì hiện màn chào.
- Lưu `sessionId` hiện tại (localStorage theo user id). Đăng xuất thì xóa.
- Câu đầu của phiên mới gọi `POST /ai/chat` không kèm `sessionId`, rồi lưu `data.sessionId` để gửi tiếp. Đừng tạo phiên trống trước rồi mới gửi (đỡ 1 request, không sinh phiên rỗng).
- Danh sách phiên (ngăn bên hoặc menu): tiêu đề, `lastMessage`, thời gian; có nút **Cuộc trò chuyện mới** và **Xóa** (hỏi xác nhận trước khi xóa).
- Cuộn:
  - tự cuộn xuống cuối khi có tin mới, trừ khi người dùng đang kéo lên đọc tin cũ (lúc đó hiện nút "↓ Tin mới");
  - giữ vị trí cuộn khi đóng rồi mở lại widget.
- BE chỉ dùng 10 lượt hỏi đáp gần nhất làm ngữ cảnh. Phiên quá dài thì gợi ý "Bắt đầu cuộc trò chuyện mới".

### 2.6 Vị trí

- Gửi `lat`, `lng` (nếu người dùng cho phép định vị) để AI ưu tiên sân / kèo gần. Chỉ xin quyền khi người dùng hỏi kiểu "gần tôi" hoặc bấm chip "Sân gần tôi", không xin ngay khi mở widget.
- Không có vị trí thì BE dùng khu vực người dùng khai trong khảo sát. Gửi cả hai số, đúng phạm vi (lat −90..90, lng −180..180); sai thì BE bỏ qua.

---

## 3. Giao diện đề xuất

### Nút mở (launcher)
- Nút tròn 56px, góc phải dưới, cách mép 24px (mobile: 16px, nằm trên thanh điều hướng dưới), có tooltip "Trợ lý SportNexus".
- Không che nút chính của trang (vd nút "Đặt sân" ở cuối trang chi tiết cơ sở). Trang đó nên đẩy launcher lên hoặc thu nhỏ.
- Có chấm báo khi AI trả lời xong mà widget đang đóng.

### Khung chat
- Desktop: panel 380–420 × 600px, bo góc 16px, đổ bóng, mở / đóng có animation trượt lên. Có nút thu nhỏ và nút mở rộng (toàn chiều cao bên phải).
- Mobile (< 768px): **toàn màn hình**. Header cố định có nút ← đóng. Ô nhập cố định đáy và không bị bàn phím ảo che (dùng `100dvh`, `env(safe-area-inset-bottom)`).
- Header: avatar robot, "Trợ lý SportNexus", nút lịch sử phiên, nút cuộc trò chuyện mới, nút đóng.

### Tin nhắn
- Người dùng: bong bóng bên phải, màu chủ đạo (xanh), chữ trắng.
- AI: bên trái, nền xám nhạt, avatar nhỏ. Thẻ gợi ý hiển thị ngay dưới bong bóng, chiếm toàn chiều rộng, cuộn ngang khi có nhiều thẻ trên mobile.
- Giờ gửi nhỏ dưới bong bóng. Gộp ngày ("Hôm nay", "Hôm qua", "20/11").
- Tin dài thì giới hạn chiều rộng khoảng 85%, xuống dòng đúng `\n`.

### Màn chào và câu gợi ý
- Lời chào: "Chào bạn! Mình có thể tìm sân trống, tìm kèo, mở kèo, tìm giải hoặc giải đáp cách dùng SportNexus."
- Chip bấm nhanh (gửi luôn thành câu hỏi):
  - "Sân cầu lông tối nay"
  - "Kèo bóng đá cuối tuần"
  - "Sân gần tôi"
  - "Tạo kèo pickleball thứ 7, cần thêm 2 người"
  - "Giải đấu đang mở đăng ký"
  - "Hủy đặt sân được hoàn bao nhiêu?"
  - "Cách rút tiền"
- Sau một câu trả lời có thẻ, có thể hiện chip hỏi tiếp: "Tối mai thì sao?", "Rẻ hơn", "Khu vực khác".

### Trạng thái
- Đang soạn: ba chấm nhấp nháy trong bong bóng AI. Sau 10 giây đổi chữ thành "Trợ lý đang tìm, chờ chút nhé…".
- Lỗi: bong bóng viền đỏ nhạt, nội dung `message` của BE, nút **Thử lại**.
- Mất mạng: banner trên ô nhập "Mất kết nối", khóa nút gửi.
- Ô nhập: placeholder "Hỏi về sân, kèo, giải đấu…"; Enter gửi, Shift+Enter xuống dòng; tự giãn tối đa 4 dòng.

### Trợ năng
- Nút có `aria-label`. Vùng tin nhắn có `role="log"` và `aria-live="polite"`. Hộp xác nhận bắt focus (focus trap), Esc đóng.
- Độ tương phản chữ ≥ 4.5:1. Chip ca đủ lớn để bấm trên mobile (≥ 40px).

### Kiểm thử FE trước khi giao
1. Đặt 1 ca qua AI, mở trang đặt sân của cơ sở đó: ca hiện đã đặt; bấm đặt tay thì nhận thông báo lỗi, không hiện nút đặt được.
2. Mở lại phiên cũ có ca đã bị người khác đặt: chip "Hết chỗ", không bấm được.
3. Bấm gửi 2 lần thật nhanh: chỉ 1 câu được gửi, không hiện lỗi 429.
4. Tắt mạng, gửi câu: hiện "Chưa gửi được" và **Thử lại** dùng được.
5. Tên cơ sở chứa `<b>x</b><script>alert(1)</script>` hiện đúng nguyên chữ, không chạy script.
6. Mobile 375px: bàn phím không che ô nhập, thẻ cuộn ngang được, hộp xác nhận vừa màn hình.
7. Tiền hiện "Điểm"; giờ hiện theo giờ Việt Nam.
