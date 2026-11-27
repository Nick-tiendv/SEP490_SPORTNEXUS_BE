# Hướng dẫn FE: Góp ý ngày 26-27/11 (LFG, đặt sân, thanh toán, check-in, giải đấu)

> BE cập nhật ngày 27/11/2026, nhánh `feature/SCRUM-40-Fix-LFG-Cancel-Booking`.
> **Có 1 migration mới** (`TournamentDocuments`: thêm cột `Tournaments.DocumentsJson`). **Không đổi URL API cũ, không xóa trường cũ.** FE cũ vẫn chạy như trước.
> Thêm 4 API, 1 sự kiện SignalR, 1 mã lỗi và vài trường mới.

## 1. Phân loại 14 góp ý

| # | Góp ý | Loại | BE đã làm | FE cần làm |
|---|---|---|---|---|
| 1 | Thống kê lý do hủy sân cho chủ sân | BE + FE | Trường `cancellationReasons` trong dashboard chủ sân | Vẽ biểu đồ / bảng (mục 3.1) |
| 2 | Cảnh báo "Bạn đã có suất đặt khung giờ này, bạn có muốn tiếp tục đặt không" | BE + FE | API `POST /bookings/schedule-conflicts` | Gọi trước khi đặt, hiện popup (mục 3.2) |
| 3 | Nút "Áp dụng" bộ lọc khi tạo kèo, có SignalR | BE + FE | Sự kiện SignalR `courtSlotsChanged` theo cơ sở | Nút Áp dụng + kết nối SignalR (mục 3.3) |
| 4 | Không đủ tiền khi nhận suất kèo phải có popup nạp tiền | BE + FE | Mã lỗi `INSUFFICIENT_BALANCE` kèm số thiếu | Popup nạp tiền (mục 3.4) |
| 5 | Đăng kèo không đủ tiền: chuyển sang PayOS nạp đúng số hoặc nạp dư | BE + FE | Như mục 4 | Như mục 4 |
| 6 | Thay vì trả bằng Điểm, cho chuyển khoản ngân hàng thẳng | BE + FE | Như mục 4 (`topUpFull`) | Lựa chọn "Thanh toán toàn bộ bằng chuyển khoản" (mục 3.4) |
| 7 | Popup "Bạn đang thiếu X Điểm, nạp phần thiếu hay thanh toán toàn bộ" | BE + FE | Như mục 4 | Như mục 4 |
| 8 | Quy định check-in trong vé QR kèo LFG ghi 1 tiếng, phải là 30 phút | **FE** (BE đã đúng 30 phút) | Vé QR kèo trả `checkInOpensAt`, `checkInOpenBeforeMinutes` | Bỏ chữ cứng "1 tiếng" (mục 2.1) |
| 9 | AI chatbot chọn sân thì chuyển sang màn thanh toán, không tự trừ tiền | **FE** | Không đổi | Chuyển sang màn thanh toán (mục 2.2) |
| 10 | Kiểm tra file PDF tối đa khi tạo giải | BE + FE | Mỗi ô 1 file PDF ≤ 5MB; API trả `maxSizeMb` | Chặn trước khi tải lên (mục 3.6) |
| 11 | Tách phần nộp file thành các ô riêng, có link tải form mẫu | BE + FE | 4 ô + 4 file mẫu .docx + trường `documents` | Form 4 ô (mục 3.6) |
| 12 | Admin duyệt giải phải thấy tên file người dùng nộp | BE + FE | `documents[].fileName` (tên gốc) trong danh sách Admin + chi tiết giải | Hiện tên file (mục 3.6) |
| 13 | Nhập mã QR, bấm "Kiểm tra" hiện thông tin người rồi mới bấm "Check-in" | BE + FE | API `POST /checkin/preview` | 2 bước Kiểm tra → Check-in (mục 3.5) |
| 14 | Nhập điểm có giới hạn điểm tối đa theo môn | BE + FE | BE đã chặn khi lưu; nay trả `scoring` (giới hạn) theo môn | Đặt `max` cho ô nhập điểm (mục 3.7) |

---

## 2. Việc chỉ FE (BE không đổi hoặc chỉ thêm trường hỗ trợ)

### 2.1 Quy định check-in: 1 tiếng → theo cài đặt hệ thống (mặc định 30 phút)

BE nhận check-in từ **30 phút** trước giờ chơi (Admin đổi được ở Cài đặt hệ thống) tới khi hết ca. FE đang ghi cứng 1 tiếng:

- `src/Player/LFG/CommunityFeed.jsx` (khoảng dòng 3131), modal vé QR kèo: "Vé chỉ check-in được từ **1 tiếng trước giờ chơi**…"
- `src/Player/CheckIn/CheckInQR.jsx` dòng 28-29: `CHECKIN_OPEN_BEFORE_MS = 60 * 60 * 1000`, và chú thích dòng ~1584.

Sửa: lấy số phút từ BE, không ghi cứng.

- Vé kèo `GET /api/v1/lfgs/{cardId}/qr-ticket` có thêm:

```json
{ "checkInOpenBeforeMinutes": 30, "checkInOpensAt": "2026-11-28T18:30:00+07:00" }
```

- Vé đơn đặt sân: đã có sẵn `checkInOpensAt` trong chi tiết đơn `GET /api/v1/bookings/{id}`.

Câu mới: `Vé chỉ check-in được từ ${checkInOpenBeforeMinutes} phút trước giờ chơi (từ ${HH:mm của checkInOpensAt}) đến khi hết ca; quét sớm hoặc trễ hệ thống sẽ từ chối nhận check-in.`

`CheckInQR.jsx`: thay `CHECKIN_OPEN_BEFORE_MS` bằng `checkInOpensAt` của vé (nếu thiếu thì mặc định 30 phút).

### 2.2 AI chatbot: chọn sân → sang màn thanh toán

Hiện tại bấm chip ca trong chat gọi thẳng `POST /api/v1/ai/messages/{messageId}/book` nên bị trừ Điểm ngay. Sửa:

- Bấm chip ca → **điều hướng sang màn thanh toán đặt sân thường** (màn đang dùng cho `POST /api/v1/bookings`), truyền sẵn `courtSlotId`, cơ sở, sân, giờ, giá.
- Người dùng xem lại, chọn voucher / chia tiền / phương thức trả (mục 3.4), bấm xác nhận → gọi `POST /api/v1/bookings` như đặt sân bình thường (đi qua cả kiểm tra trùng giờ mục 3.2).
- API `/ai/messages/{id}/book` vẫn giữ, FE không cần gọi nữa. Mở kèo từ AI (`/ai/messages/{id}/lfg`) giữ nguyên, nếu thiếu tiền thì xử lý như mục 3.4.

---

## 3. API / trường mới

### 3.1 Thống kê lý do hủy (dashboard chủ sân)

`GET /api/v1/owner/dashboard?facilityId=&from=&to=` có thêm `cancellationReasons` (đơn bị hủy trong kỳ, tính theo ngày chơi, nhiều nhất trước):

```json
"cancellationReasons": [
  { "reason": "Sự cố kỹ thuật sân bãi (Mất điện, hỏng đèn, ngập sân)", "cancelledBy": "OWNER", "isPreset": true,
    "count": 3, "percent": 37.5, "refundedAmount": 600000, "penaltyAmount": 0 },
  { "reason": "Thay đổi lịch trình / Bận việc đột xuất", "cancelledBy": "CUSTOMER", "isPreset": true,
    "count": 2, "percent": 25, "refundedAmount": 300000, "penaltyAmount": 100000 },
  { "reason": "Khác (tự nhập lý do)", "cancelledBy": "CUSTOMER", "isPreset": false, "count": 1, "percent": 12.5,
    "refundedAmount": 100000, "penaltyAmount": 0 }
]
```

| Trường | Ý nghĩa |
|---|---|
| `reason` | Lý do đã gom nhóm: lý do chọn sẵn (bỏ phần ghi chú thêm). Lý do tự nhập gom vào "Khác (tự nhập lý do)". Lý do hệ thống: "Chủ kèo hủy kèo LFG", "Kèo LFG không đủ người, hệ thống tự hủy", "Đơn chia tiền hết hạn góp tiền, hệ thống tự hủy", "Admin hủy đơn", "Admin hủy khi xử lý khiếu nại" |
| `cancelledBy` | `CUSTOMER` (khách / hệ thống hủy thay khách), `OWNER` (chủ sân), `ADMIN` |
| `percent` | % trên tổng số đơn bị hủy trong kỳ (`cancelledBookings`) |
| `refundedAmount` / `penaltyAmount` | Tiền đã hoàn cho khách / phí hủy giữ lại |

FE (trang Thống kê kinh doanh của chủ sân): thêm khối "Lý do hủy sân":

- Biểu đồ tròn hoặc thanh ngang theo `count`, nhãn `reason`, màu theo `cancelledBy` (Khách / Chủ sân / Admin).
- Bảng: Lý do, Người hủy, Số đơn, %, Tiền hoàn, Phí hủy giữ lại.
- Mảng rỗng: "Không có đơn bị hủy trong kỳ".
- Dùng chung bộ lọc cơ sở + khoảng ngày của dashboard.

### 3.2 Kiểm tra trùng giờ trước khi đặt sân

```http
POST /api/v1/bookings/schedule-conflicts
{ "courtSlotId": "…", "numberOfSlots": 2, "courtSlotIds": null }
```

Body giống `POST /api/v1/bookings` (gửi nguyên body đặt sân cũng được, trường thừa bị bỏ qua). Không đặt sân, không giữ ca.

```json
{
  "statusCode": 200,
  "data": {
    "hasConflict": true,
    "message": "Bạn đã có suất đặt khung giờ này (18:00 - 20:00 ngày 28/11/2026 tại Sân ABC). Bạn có muốn tiếp tục đặt không?",
    "conflicts": [
      { "type": "BOOKING", "bookingId": "…", "lfgCardId": null, "facilityName": "Sân ABC", "courtName": "Sân 1",
        "startTime": "2026-11-28T18:00:00+07:00", "endTime": "2026-11-28T20:00:00+07:00", "status": "PAID" }
    ]
  }
}
```

- `type`: `BOOKING` (đơn mình đặt hoặc góp tiền; nếu là đơn của kèo mình làm chủ thì có `lfgCardId`) hoặc `LFG` (kèo mình đang tham gia / chờ duyệt / được mời).
- Tính trùng: hai khoảng giờ giao nhau (kể cả khác sân, khác cơ sở).

FE, ở mọi nút "Xác nhận đặt sân" (đặt thường, đặt nhiều ca, đặt định kỳ, đặt từ AI ở mục 2.2):

1. Gọi `schedule-conflicts` với cùng body.
2. `hasConflict = false` → đặt luôn.
3. `hasConflict = true` → popup: tiêu đề "Trùng khung giờ", nội dung `data.message`, liệt kê `conflicts` (cơ sở, sân, giờ). Nút **"Tiếp tục đặt"** → gọi `POST /api/v1/bookings`; nút **"Hủy"** → đóng.
4. API kiểm tra lỗi (400/404, vd ca không liên tiếp) → hiện `message` như lỗi đặt sân.

Tạo kèo LFG **không cần** gọi API này: BE vẫn chặn cứng (409) khi chủ kèo đã có lịch trùng giờ.

### 3.3 Tạo kèo: nút "Áp dụng" bộ lọc + ca trống cập nhật realtime (SignalR)

**Nút Áp dụng** (FE, `src/Player/LFG/CreateMatch.jsx`): các ô lọc (môn, khu vực, ngày, …) đổi giá trị thì chỉ lưu tạm; bấm **"Áp dụng"** mới gọi API tải cơ sở / ca trống. Hiện chấm "Bộ lọc chưa áp dụng" khi giá trị tạm khác giá trị đang áp dụng.

**SignalR** (hub có sẵn `/hubs/notifications`, đăng nhập bằng JWT, web truyền `?access_token=`):

- Cài `@microsoft/signalr`. Web FE hiện **chưa có** kết nối SignalR nào: tạo 1 kết nối dùng chung toàn app (cũng dùng để nhận thông báo `notificationReceived`, `unreadCountChanged`, `notificationRemoved`).
- Client gọi lên server:
  - `WatchFacility(facilityId)`: theo dõi ca của 1 cơ sở.
  - `UnwatchFacility(facilityId)`: thôi theo dõi.
- Server gửi xuống: `courtSlotsChanged`

```json
{ "facilityId": "…", "courtIds": ["…"], "dates": ["2026-11-28"] }
```

Phát khi ca của cơ sở được đặt, trả lại (hủy đơn), chuyển bảo trì, thêm hoặc xóa. `dates` là ngày chơi giờ VN.

Luồng ở màn tạo kèo:

1. Bấm "Áp dụng" → tải danh sách cơ sở. Khi người dùng chọn 1 cơ sở để xem ca: `UnwatchFacility(cơ sở cũ)` rồi `WatchFacility(cơ sở mới)`.
2. Nhận `courtSlotsChanged` có `facilityId` = cơ sở đang xem và `dates` chứa ngày đang xem → tải lại danh sách ca (giữ ca đang chọn nếu vẫn còn trống, ngược lại bỏ chọn và báo "Ca bạn chọn vừa có người đặt").
3. Rời màn / đổi cơ sở → `UnwatchFacility`. Mất kết nối rồi kết nối lại (`onreconnected`) → gọi lại `WatchFacility` và tải lại ca.

```js
import * as signalR from '@microsoft/signalr'
const conn = new signalR.HubConnectionBuilder()
  .withUrl(`${API_BASE}/hubs/notifications`, { accessTokenFactory: () => getAccessToken() })
  .withAutomaticReconnect().build()
conn.on('courtSlotsChanged', e => { if (e.facilityId === currentFacilityId && e.dates.includes(currentDate)) reloadSlots() })
conn.onreconnected(() => currentFacilityId && conn.invoke('WatchFacility', currentFacilityId))
await conn.start()
await conn.invoke('WatchFacility', facilityId)
```

Có thể dùng cùng cách cho màn chi tiết sân / đặt sân thường.

### 3.4 Không đủ Điểm → popup nạp tiền PayOS (mục 4, 5, 6, 7)

Mọi chỗ trừ / giữ Điểm khi ví không đủ nay trả thêm `errorCode` (vẫn `statusCode: 400`, `message` như cũ):

```json
{
  "statusCode": 400,
  "message": "Số dư không đủ để thanh toán 1 ca sân (Cần 300.000 Điểm, số dư hiện tại 120.000 Điểm)",
  "errorCode": "INSUFFICIENT_BALANCE",
  "errorDetail": { "required": 300000, "balance": 120000, "shortfall": 180000, "minDeposit": 10000,
                   "topUpShortfall": 180000, "topUpFull": 300000 }
}
```

| API trả `INSUFFICIENT_BALANCE` |
|---|
| `POST /api/v1/bookings` (đặt sân, kể cả phần của người tạo đơn chia tiền) |
| `POST /api/v1/bookings/{id}/join` (góp tiền đơn chia tiền), `POST /api/v1/bookings/{id}/pay-remaining` |
| `POST /api/v1/lfgs` (đăng kèo: tiền sân của chủ kèo) |
| `POST /api/v1/lfgs/{cardId}/claim` (nhận suất: người lẻ / nhóm / trả hộ bạn / đội trưởng nhận kèo theo đội) |
| `POST /api/v1/lfgs/{cardId}/invitation/accept` (xác nhận lời mời vào kèo) |
| `POST /api/v1/ai/messages/{id}/lfg` (mở kèo từ AI) |

| Trường | Ý nghĩa |
|---|---|
| `required` / `balance` / `shortfall` | Số Điểm cần, đang có (khả dụng), còn thiếu |
| `topUpShortfall` | Số tiền nạp khi chọn **"Nạp phần thiếu"** (= `shortfall`, không dưới mức nạp tối thiểu 10.000) |
| `topUpFull` | Số tiền nạp khi chọn **"Thanh toán toàn bộ bằng chuyển khoản"** (= toàn bộ số cần trả, không dưới 10.000) |

Lưu ý: duyệt yêu cầu vào kèo của chủ kèo (người chơi không đủ tiền) vẫn trả 400 kiểu cũ, không có `errorCode` (người thiếu tiền không phải người đang bấm).

**Popup** (khi `errorCode === 'INSUFFICIENT_BALANCE'`):

> **Không đủ Điểm**
> Bạn đang thiếu **{shortfall} Điểm** (cần {required}, đang có {balance}). Bạn muốn nạp thêm phần thiếu hay thanh toán toàn bộ bằng chuyển khoản?
> [Nạp phần thiếu ({topUpShortfall} đ)] [Thanh toán toàn bộ ({topUpFull} đ)] [Hủy]

Cả 2 nút đều mở PayOS bằng API nạp tiền có sẵn:

```http
POST /api/v1/wallet/deposit
{ "amount": 180000, "returnUrl": "<trang hiện tại>?resume=1", "cancelUrl": "<trang hiện tại>" }
```

Luồng "nạp rồi tự đặt lại" (đã chốt: ca **không** được giữ trong lúc chuyển khoản, link PayOS hết hạn sau 15 phút):

1. Trước khi mở PayOS, lưu thao tác đang làm vào `sessionStorage` (vd `{ action: 'CREATE_BOOKING', body, orderCode }`; các action: đặt sân, đăng kèo, nhận suất kèo, xác nhận lời mời, góp tiền đơn chia tiền).
2. Mở `checkoutUrl` PayOS (cùng tab, hoặc tab mới + theo dõi).
3. Quay về `returnUrl`: gọi `GET /api/v1/wallet/deposits/{orderCode}` mỗi 2 giây (tối đa ~1 phút) tới khi đã thanh toán (tiền vào ví qua webhook).
4. Đã nạp → **tự gọi lại** thao tác đã lưu với cùng body (với đặt sân: gọi lại `schedule-conflicts` không cần hỏi lại nếu người dùng đã đồng ý trước đó). Thành công → xóa `sessionStorage`, hiện kết quả như bình thường.
5. Gọi lại thất bại (ca vừa có người đặt, kèo đã đủ người…) → hiện `message`, báo "Tiền đã nạp vào ví, bạn có thể chọn ca khác". Hủy / hết hạn PayOS → xóa `sessionStorage`, không làm gì thêm.

"Thanh toán toàn bộ bằng chuyển khoản" là nạp đúng toàn bộ số tiền rồi trừ ngay, nên Điểm sẵn có trong ví của người dùng không bị dùng tới. Có thể thêm lựa chọn phương thức trả ngay ở màn thanh toán: **"Trả bằng Điểm trong ví"** / **"Chuyển khoản ngân hàng (PayOS)"**; chọn chuyển khoản thì đi thẳng bước 1 với `amount = tổng tiền` mà không cần chờ lỗi.

### 3.5 Check-in: "Kiểm tra" rồi mới "Check-in"

```http
POST /api/v1/checkin/preview        (role Owner)
{ "facilityId": "…", "qrCode": "TICKET_…" }
```

Không check-in, không trừ / chuyển tiền. Kết quả:

```json
{
  "statusCode": 200,
  "message": "Vé hợp lệ, bấm Check-in để xác nhận.",
  "data": {
    "canCheckIn": true, "reason": null, "ticketType": "BOOKING",
    "userId": "…", "fullName": "Nguyễn Văn A", "avatarUrl": "https://…",
    "ticket": { "bookingId": "…", "facilityName": "Sân ABC", "courtName": "Sân 1",
                "startTime": "2026-11-28T18:00:00+07:00", "endTime": "2026-11-28T20:00:00+07:00", "isHost": true, "isCheckedIn": false }
  }
}
```

- `ticketType` = `BOOKING` | `LFG` | `TOURNAMENT`. `ticket` theo loại:
  - LFG: `lfgCardId, bookingId, facilityName, courtName, startTime, endTime, side, amountHeld, isCheckedIn`
  - TOURNAMENT: `tournamentId, tournamentName, teamId, teamName, isCheckedIn`
- Nhận ra chủ vé nhưng chưa check-in được (đã check-in, chưa tới giờ, đơn đã hủy, khác cơ sở…) → **vẫn 200**, `canCheckIn: false`, `reason` = lý do (cùng câu như khi quét check-in), vẫn có họ tên / ảnh để chủ sân đối chiếu.
- Mã sai / hết hạn / không phải chủ cơ sở → 400 / 403 như `/scan`.

FE màn quét / nhập mã của chủ sân:

1. Quét hoặc nhập mã → bấm **"Kiểm tra"** → gọi `/checkin/preview`.
2. Hiện thẻ thông tin: ảnh, họ tên, loại vé, cơ sở / sân / giờ (hoặc tên giải, đội). `canCheckIn = false` → hiện `reason` màu cảnh báo và khóa nút Check-in.
3. Bấm **"Check-in"** → gọi `POST /api/v1/checkin/scan` với **cùng mã** (giữ trong state). Mã động đổi mỗi 30 giây, hợp lệ khoảng 60 giây: nếu `/scan` báo mã hết hạn → nhắc người chơi mở lại vé rồi quét lại.

### 3.6 Tạo giải: hồ sơ theo 4 ô + file mẫu + tên file gốc (mục 10, 11, 12)

**Danh sách ô và file mẫu:**

```http
GET /api/v1/tournaments/document-templates      (không cần đăng nhập)
```

```json
[
  { "type": "RULES", "label": "Điều lệ giải", "description": "Thể lệ, thể thức, luật thi đấu, cách xếp hạng, giải thưởng",
    "required": true, "requiredNote": null,
    "templateUrl": "/api/v1/tournaments/document-templates/RULES/download", "templateFileName": "Mau_Dieu_le_giai.docx",
    "accept": ".pdf", "maxSizeMb": 5 },
  { "type": "STAFF_LIST", "label": "Danh sách Ban tổ chức / trọng tài", "required": false, … },
  { "type": "PLAN", "label": "Kế hoạch tổ chức", "required": false, … },
  { "type": "CONTRACT", "label": "Hợp đồng thuê sân", "required": false,
    "requiredNote": "Bắt buộc khi Ban tổ chức không phải chủ sân của cơ sở", … }
]
```

`templateUrl` là đường dẫn tương đối: FE ghép với địa chỉ API (`${API_BASE}${templateUrl}`), mở bằng thẻ `<a href download>`.

**Form tạo / sửa giải**: thay ô tải file chung bằng 4 ô, mỗi ô:

- Nhãn `label` (+ dấu * nếu `required`, hoặc ô hợp đồng khi người tạo không phải chủ sân), mô tả `description`, link **"Tải file mẫu"**.
- Chọn **1 file**, `accept=".pdf"`. Kiểm tra trước khi tải lên: đúng đuôi `.pdf`, dung lượng ≤ `maxSizeMb` MB. Sai → báo "Chỉ nhận file PDF tối đa 5MB" ngay, không gọi API.
- Tải lên bằng API có sẵn `POST /api/v1/uploads/documents` (field `file`). Kết quả nay có thêm `files`:

```json
{ "url": "https://res.cloudinary.com/…/Dieu_le_abc123.pdf", "urls": ["…"],
  "files": [{ "url": "https://…", "fileName": "Dieu_le_giai_cau_long.pdf", "size": 182345, "contentType": "application/pdf" }] }
```

- Sau khi tải xong: hiện tên file gốc + dung lượng, nút "Đổi file" / "Xóa".

**Gửi khi tạo / sửa giải**: trường mới `documents`

```json
"documents": [
  { "type": "RULES", "url": "https://…", "fileName": "Dieu_le_giai_cau_long.pdf" },
  { "type": "STAFF_LIST", "url": "https://…", "fileName": "BTC.pdf" },
  { "type": "CONTRACT", "url": "https://…", "fileName": "Hop_dong_thue_san.pdf" }
]
```

- `POST /api/v1/tournaments` và `PUT /api/v1/tournaments/{id}` (sửa thông tin giải). Gửi `documents` thì **không cần** gửi `rulesFileUrl / rulesFileUrls / contractFileUrl` (BE bỏ qua, tự điền lại từ RULES / CONTRACT).
- Sửa giải: `documents` là **toàn bộ** danh sách (ô bỏ khỏi mảng = xóa). Không gửi = giữ nguyên.
- Lỗi 400 BE trả (hiện `message` dưới form):
  - Thiếu RULES: "Vui lòng nộp file Điều lệ giải (PDF, điền theo file mẫu)."
  - Không phải PDF: "File \"…\" phải là file PDF (điền theo file mẫu rồi xuất ra PDF)."
  - 2 file cùng ô, `type` sai, link sai.
  - Ban tổ chức không phải chủ sân mà thiếu CONTRACT: thông báo hợp đồng như cũ.
  - Sửa điều lệ / nhân sự / kế hoạch khi giải đã sinh sơ đồ; đổi hợp đồng khi giải không còn chờ duyệt: thông báo như cũ.

**Hiển thị** (chi tiết giải `GET /api/v1/tournaments/{id}` và danh sách Admin `GET /api/v1/admin/tournaments`): trường mới `documents`

```json
"documents": [
  { "type": "RULES", "label": "Điều lệ giải", "url": "https://…", "fileName": "Dieu_le_giai_cau_long.pdf" },
  { "type": "CONTRACT", "label": "Hợp đồng thuê sân", "url": "https://…", "fileName": "Hop_dong_thue_san.pdf" }
]
```

- Người xem thường chỉ thấy RULES; Admin, Ban tổ chức, chủ sân của cơ sở thấy đủ 4 ô.
- Giải cũ (tạo trước bản này): BE tự dựng `documents` từ file cũ, `fileName` lấy theo link.
- **Admin → Duyệt giải**: hiện từng ô theo `label`, link mở file với chữ là `fileName` (tên gốc người dùng nộp), thay vì hiện link Cloudinary.

### 3.7 Giới hạn điểm khi nhập tỉ số theo môn

BE đã chặn tỉ số sai khi lưu (vd cầu lông > 30 điểm một ván → 400). Nay trả thêm giới hạn để FE chặn ngay ở ô nhập:

- `GET /api/v1/master-data/sports` (và danh sách môn của Admin): mỗi môn có `scoring`.
- Chi tiết trận `GET /api/v1/matches/{matchId}` (màn nhập điểm của trọng tài / Ban tổ chức): `scoring` của môn của giải.

```json
"scoring": { "scoringRule": "BADMINTON", "scoringMode": "SETS", "periodLabel": "Ván", "maxPeriods": 3,
             "maxPointsPerPeriod": 30, "targetPoints": 21, "decidingPeriodTargetPoints": null,
             "winByTwo": true, "allowsPenaltyShootout": false, "maxPenaltyShootoutGoals": null }
```

| Môn | Số hiệp tối đa | Điểm tối đa / hiệp | Mốc thắng |
|---|---|---|---|
| Cầu lông | 3 ván | 30 | 21, cách 2 |
| Pickleball | 3 ván | 30 | 11, cách 2 |
| Bóng bàn | 7 ván | 30 | 11, cách 2 |
| Tennis | 5 set | 7 game | 6-0…6-4, 7-5, 7-6 |
| Bóng chuyền | 5 set | 60 | 25 (set 5: 15), cách 2 |
| Bóng đá | 4 hiệp | 30 bàn | Tổng bàn; hòa → luân lưu (≤ 30) |
| Bóng rổ | 8 hiệp | 100 | Tổng điểm; hòa → thêm hiệp phụ |
| Chung (theo hiệp) | 9 | 99 | – |
| Chung (tổng điểm) | 9 | 999 | – |

FE màn nhập điểm:

- Ô điểm: `type="number" min=0 max={scoring.maxPointsPerPeriod}`; gõ quá thì kẹp về max và báo "Môn {môn} điểm tối đa một {periodLabel} là {max}".
- Nút "Thêm {periodLabel}" khóa khi đủ `maxPeriods`.
- Gợi ý dưới ô (không chặn): môn có `targetPoints` → "Bên thắng phải đạt tối thiểu {targetPoints} điểm{winByTwo ? ', cách biệt 2' : ''}"; ván cuối dùng `decidingPeriodTargetPoints` nếu có.
- `allowsPenaltyShootout` → hiện ô luân lưu khi tổng hòa, max `maxPenaltyShootoutGoals`.
- Kiểm tra chi tiết (cách 2 điểm, tennis 7-5…) vẫn do BE trả 400 kèm câu lỗi: hiện `message`.

---

## 4. Checklist FE

- [ ] 2.1 Bỏ chữ "1 tiếng": `CommunityFeed.jsx`, `CheckInQR.jsx` dùng `checkInOpenBeforeMinutes` / `checkInOpensAt`.
- [ ] 2.2 AI chatbot: chip ca → màn thanh toán đặt sân thường.
- [ ] 3.1 Khối "Lý do hủy sân" ở dashboard chủ sân.
- [ ] 3.2 Gọi `schedule-conflicts` trước mọi lần đặt sân, popup "Bạn đã có suất đặt khung giờ này…".
- [ ] 3.3 Nút "Áp dụng" bộ lọc ở màn tạo kèo; kết nối SignalR dùng chung, `WatchFacility` / `courtSlotsChanged`.
- [ ] 3.4 Xử lý `INSUFFICIENT_BALANCE` ở mọi chỗ đặt sân / kèo / góp tiền: popup 2 lựa chọn, nạp PayOS, tự gọi lại sau khi nạp.
- [ ] 3.5 Màn check-in chủ sân: Kiểm tra (`/checkin/preview`) → Check-in (`/checkin/scan`).
- [ ] 3.6 Form tạo / sửa giải 4 ô PDF + tải file mẫu; gửi `documents`; Admin duyệt giải hiện `fileName`.
- [ ] 3.7 Ô nhập điểm theo `scoring` của môn.

## 5. Ghi chú triển khai BE

- Chạy migration `TournamentDocuments` trên DB trước khi deploy bản này.
- File mẫu `.docx` nằm ở `SEP490_SPORTNEXUS_BE/Templates/Tournament/` (được copy khi build / publish). Muốn đổi nội dung mẫu: thay file cùng tên.
- `courtSlotsChanged` không phát với các thay đổi ca làm bằng câu SQL thô (hiện chỉ dùng để khóa dòng, không đổi trạng thái ca).
