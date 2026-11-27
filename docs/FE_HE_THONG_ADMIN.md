# Hướng dẫn FE: Thay đổi nhóm Hệ thống của Admin (Danh mục, Thông báo, Cài đặt)

> BE cập nhật ngày 27/11/2026, nhánh `feature/SCRUM-40-Fix-LFG-Cancel-Booking`. **Không có migration mới. Không đổi URL API cũ, không xóa trường cũ.** Thêm 1 API (`PUT /admin/notifications/broadcasts/{id}`), 1 sự kiện SignalR (`notificationRemoved`) và vài trường mới.
> Phạm vi: menu **Danh mục dùng chung**, **Quản lý thông báo**, **Cài đặt hệ thống** (`src/Admin/MasterData`, `src/Admin/Notifications`, `src/Admin/Settings`, `src/api/admin/*`) và phần nhận thông báo của **app người dùng** (web + mobile). **Quản lý AI** giữ nguyên "Sắp ra mắt", FE không làm gì.
> Phân tích đầy đủ (HappyCase / UnHappyCase, mã DM-x, TB-x, CD-x): `docs/HE_THONG_ADMIN.md`.
> Phí hoa hồng chốt theo đơn (đổi phí không ảnh hưởng đơn đã chuyển tiền) đã làm ở đợt Tài chính: `docs/FE_TAI_CHINH_KIEM_DUYET_ADMIN.md`.

## 1. Tóm tắt

**A. Lỗi đã sửa ở BE, FE không làm gì cũng hết lỗi:**

1. **Sửa môn không còn làm mất cấu hình** (luật tính điểm, thời lượng ca, số người mỗi đội). Trước đây FE chỉ gửi tên + mô tả nên BE đặt lại luật = tự nhận theo tên, ca = 120 phút. Nay trường không gửi = giữ nguyên.
2. **Đổi ô "Mở check-in trước giờ chơi" không còn có nguy cơ tắt chặn Fair Play.** `minClaimScore` không gửi = giữ nguyên.
3. **Thông báo đợt Admin gửi: realtime / push mang đúng id thông báo của từng người**, bấm "đã đọc" không còn 404.

**B. BE thêm chặn / đổi response (bắt buộc rà soát):** mục 3.

4. Sửa môn: đổi luật tính điểm khi môn còn giải **đang diễn ra** → 400.
5. Gửi thông báo: liên kết (`referenceType + referenceId`) **không tồn tại** → 400.
6. Gửi thông báo `USERS` có người bị khóa → 400 kèm **danh sách người lỗi** (`errorCode`, `errorDetail.invalidUserIds`).
7. `PUT /admin/fair-play/settings`: body rỗng → 400; ngưỡng > 40 → 200 kèm câu **cảnh báo** trong `message`.
8. App người dùng: sự kiện mới `notificationRemoved` khi Admin thu hồi; `broadcastId` trên thông báo.

**C. Lỗi FE hiện tại, sửa ngay (không phụ thuộc BE):** mục 2.

9. Ô phí đặt sân cho nhập tới 100%, BE chỉ nhận 0–50.
10. Câu mô tả phí "áp dụng cho các đơn đặt sân mới" sai.
11. Form môn thiếu ô Luật tính điểm và Thời lượng ca.

**D. API / trường mới (nên làm):** mục 4.

12. Sửa đợt thông báo đang hẹn giờ: `PUT /admin/notifications/broadcasts/{id}`.
13. Bộ lọc lịch sử thông báo: `keyword`, `target`, `fromDate`, `toDate`.
14. `scoringRuleAuto` trên môn thể thao.

**Đã chốt nghiệp vụ (không cần FE làm):**

- **Số người mỗi đội ở môn** (`minTeamSize / maxTeamSize`): chưa dùng ở nghiệp vụ nào (giải dùng số người của chính giải). **Không thêm ô nhập** vào form môn.
- **Xóa môn khi còn đội / Elo / người chơi chọn môn đó**: vẫn cho xóa (xóa mềm). Môn bị xóa tự ẩn khỏi "môn yêu thích" của người chơi, khôi phục là hiện lại. FE không cần xử lý.

---

## 2. Lỗi FE hiện tại (sửa ngay)

### 2.1 Cài đặt hệ thống → Phí đặt sân

File: `src/Admin/Settings/SystemSettings.jsx`.

- `NumberSetting id="ss-booking-fee"`: đổi `max={100}` → `max={50}` (BE trả 400 "% hoa hồng phải từ 0 đến 50").
- Đổi `help`:
  - Cũ: "Áp dụng cho các đơn đặt sân mới; phần còn lại chuyển cho chủ sân."
  - Mới: "Áp dụng cho các đơn được chuyển tiền cho chủ sân từ lúc lưu (kể cả đơn đã đặt trước đó). Đơn đã chuyển tiền giữ % cũ."

### 2.2 Danh mục dùng chung → Form môn thể thao

File: `src/api/admin/masterDataApi.js`, `src/Admin/MasterData/MasterDataDialogs.jsx`, `masterDataHelpers.js`, `MasterDataManagement.jsx`.

`map` của `sports` đang bỏ qua các trường cấu hình. Thêm:

```js
map: raw => ({
  id: String(raw?.id ?? ''), name: raw?.name || '', description: raw?.rulesDescription || '',
  isDeleted: Boolean(raw?.isDeleted), courtCount: count(raw?.courtCount), tournamentCount: count(raw?.tournamentCount),
  scoringRule: raw?.scoringRule || '',            // luật đang áp dụng (luôn có giá trị)
  scoringRuleAuto: Boolean(raw?.scoringRuleAuto), // true = đang tự nhận theo tên môn
  scoringMode: raw?.scoringMode || '',            // SETS | TOTAL_SCORE
  defaultSlotMinutes: count(raw?.defaultSlotMinutes),
}),
body: ({ name, description, scoringRule, defaultSlotMinutes }) => ({
  name: name.trim(),
  rulesDescription: description.trim() || null,
  scoringRule: scoringRule || 'AUTO',             // 'AUTO' = tự nhận theo tên môn
  defaultSlotMinutes: Number(defaultSlotMinutes) || null, // null = giữ nguyên (sửa) / 120 (thêm)
}),
```

Form môn thêm 2 ô:

| Ô | Kiểu | Giá trị | Ghi chú |
|---|---|---|---|
| Luật tính điểm | select | `AUTO` + 9 luật (bảng dưới) | Khi sửa: chọn sẵn `AUTO` nếu `scoringRuleAuto = true`, ngược lại chọn `scoringRule` |
| Thời lượng ca mặc định | number, phút | 15–480, bước 15 | Mặc định 120. Gợi ý: "Chỉ áp dụng cho ca sinh từ bây giờ" |

| Giá trị gửi | Nhãn hiển thị | Cách tính |
|---|---|---|
| `AUTO` | Tự nhận theo tên môn | – |
| `BADMINTON` | Cầu lông | Theo hiệp |
| `PICKLEBALL` | Pickleball | Theo hiệp |
| `TABLE_TENNIS` | Bóng bàn | Theo hiệp |
| `TENNIS` | Tennis | Theo hiệp |
| `VOLLEYBALL` | Bóng chuyền | Theo hiệp |
| `FOOTBALL` | Bóng đá | Tổng bàn thắng |
| `BASKETBALL` | Bóng rổ | Tổng điểm |
| `GENERIC_SETS` | Chung: thắng theo số hiệp | Theo hiệp |
| `GENERIC_TOTAL` | Chung: thắng theo tổng điểm | Tổng điểm |

Bảng danh sách môn: thêm cột "Luật tính điểm" (nhãn ở trên, thêm chữ "(tự nhận)" nếu `scoringRuleAuto`) và "Ca mặc định" (`defaultSlotMinutes` phút).

**Không** thêm ô số người mỗi đội.

Lưu ý `rulesDescription`: vẫn thay theo body (gửi `null` = xóa mô tả), giữ như FE đang làm.

---

## 3. BE thêm chặn / đổi response (bắt buộc rà soát)

### 3.1 Sửa môn khi môn còn giải đang diễn ra

```http
PUT /api/v1/admin/master-data/sports/{id}
{ "name": "Cầu lông", "scoringRule": "GENERIC_TOTAL" }
```

```json
{ "statusCode": 400, "message": "Môn đang có 1 giải đấu đang diễn ra, không thể đổi luật tính điểm (BADMINTON → GENERIC_TOTAL). Hãy giữ luật / tên cũ tới khi các giải kết thúc", "data": null }
```

- Chỉ chặn khi **luật đang áp dụng** thay đổi. Với môn `scoringRuleAuto = true`, **đổi tên** cũng có thể đổi luật (VD "Cầu lông" → "Môn mới") nên cũng bị chặn.
- Đổi mô tả, thời lượng ca, hoặc đổi tên mà luật không đổi: vẫn 200.
- FE: hiện `message` dưới form (đã có `setError(err.message)`).

Đổi thời lượng ca → 200 với message dài hơn, FE nên hiện nguyên văn (đang hiện `message` qua `onDone`):

> "Đã cập nhật môn thể thao. Thời lượng ca 90 phút áp dụng cho các ca sinh từ bây giờ; ca đã sinh giữ nguyên (bấm "Gộp ca theo môn" để gộp các ca trống ngắn hơn)"

### 3.2 Gửi thông báo: liên kết không tồn tại

```json
{ "statusCode": 400, "message": "Không tìm thấy giải đấu có id 3f2b… để liên kết (không tồn tại hoặc đã bị xóa).", "data": null }
```

File `CreateNotificationModal.jsx`: hiện lỗi ngay dưới ô "ID đối tượng liên kết". BE kiểm tra cả 10 loại: `BOOKING, LFG_CARD, TEAM, TEAM_INVITATION, TOURNAMENT, FACILITY_REVIEW, FACILITY, COMMUNITY_POST, REPORT, WALLET`.

### 3.3 Gửi thông báo `USERS` có người không hợp lệ

```json
{
  "statusCode": 400,
  "message": "1 người nhận không tồn tại hoặc đã bị khóa, hãy bỏ chọn rồi gửi lại.",
  "data": null,
  "errorCode": "BROADCAST_INVALID_USERS",
  "errorDetail": { "invalidUserIds": ["8c1d…"] }
}
```

FE: nếu `errorCode === 'BROADCAST_INVALID_USERS'` thì bỏ chọn (hoặc tô đỏ) các id trong `errorDetail.invalidUserIds`. Danh sách chọn người nhận nên chỉ hiện tài khoản đang hoạt động (`isActive`).

### 3.4 `DELETE /admin/notifications/broadcasts/{id}` (hủy / thu hồi)

`data` nay luôn có `status`:

| Trường hợp | message | data |
|---|---|---|
| Hủy đợt hẹn giờ | "Đã hủy đợt thông báo hẹn giờ." | `{ "status": "CANCELLED", "recalled": 0 }` (trước đây `null`) |
| Thu hồi đợt đã gửi (kể cả đợt hẹn giờ vừa được gửi lúc bấm hủy) | "Đã thu hồi thông báo khỏi hộp thư của N người." | `{ "status": "RECALLED", "recalled": N }` |

FE: cập nhật nhãn dòng theo `data.status` (không tự đoán "Đã hủy").

### 3.5 Cài đặt Fair Play / check-in

```http
PUT /api/v1/admin/fair-play/settings
{ "checkInOpenBeforeMinutes": 45 }          // chỉ đổi check-in, ngưỡng giữ nguyên
{ "minClaimScore": 20 }                      // chỉ đổi ngưỡng
{}                                           // 400 "Vui lòng nhập minClaimScore hoặc checkInOpenBeforeMinutes"
```

Response 200 trả **cả 2 giá trị đang áp dụng** `{ minClaimScore, checkInOpenBeforeMinutes }`.

Ngưỡng > 40: vẫn 200, `message` có thêm "…Lưu ý: ngưỡng 50 cao hơn mức điểm tự hồi tối đa (40), người bị phạt xuống dưới ngưỡng sẽ không tự được mở chặn…".

File `src/api/admin/fairPlayApi.js`:

```js
export const updateFairPlaySettings = async minClaimScore =>
  (await apiClient.put('/api/v1/admin/fair-play/settings', { minClaimScore })).data   // trả cả message
export const updateCheckInOpenBefore = async checkInOpenBeforeMinutes =>
  (await apiClient.put('/api/v1/admin/fair-play/settings', { checkInOpenBeforeMinutes })).data
// Bỏ bước getFairPlaySettings() trước khi PUT.
```

File `SystemSettings.jsx`: ô "Điểm Fair Play tối thiểu" hiện `message` của BE khi có chữ "Lưu ý" (toast cảnh báo màu vàng), hoặc tự cảnh báo khi giá trị > 40.

### 3.6 App người dùng: thông báo đợt Admin gửi (web + mobile)

**Sự kiện `notificationReceived`** (SignalR) với thông báo `type = SYSTEM` của đợt Admin:

| Trường | Trước | Bây giờ |
|---|---|---|
| `id` | id **đợt** (dùng `PUT /notifications/{id}/read` bị 404) | id thông báo **của chính người nhận** (đánh dấu đã đọc được) |
| `broadcastId` | – | id đợt (mới) |

**Push FCM** `data`: `notificationId` = id thông báo của người nhận; thêm `broadcastId`.

**`GET /api/v1/notifications`**: mỗi item thêm `broadcastId` (null với thông báo thường).

**Sự kiện mới `notificationRemoved`** (khi Admin thu hồi đợt):

```json
{ "id": "<id thông báo của người này>", "broadcastId": "<id đợt>", "unreadCount": 3 }
```

Kèm theo là `unreadCountChanged(3)`. FE: xóa item có `id` khỏi danh sách đang hiện, cập nhật badge. Push trên điện thoại đã hiện thì không thu hồi được; khi người dùng bấm vào, `GET` chi tiết / đánh dấu đọc có thể trả 404 → mở danh sách thông báo thay vì báo lỗi.

```js
connection.on('notificationRemoved', ({ id, unreadCount }) => {
  removeNotification(id)
  setUnread(unreadCount)
})
```

---

## 4. API / trường mới (nên làm)

### 4.1 Sửa đợt thông báo đang hẹn giờ

```http
PUT /api/v1/admin/notifications/broadcasts/{id}
Content-Type: application/json

{ "title": "...", "body": "...", "target": "USERS", "userIds": ["..."], "referenceType": null, "referenceId": null, "scheduledAt": "2026-11-28T20:00:00+07:00" }
```

- Body giống `POST broadcast`, kiểm tra giống hệt (mục 3.2, 3.3, thời gian hẹn ≥ hiện tại + 1 phút, ≤ 30 ngày).
- `scheduledAt` bỏ trống (`null`) = **gửi ngay** sau khi sửa (message "Đã gửi thông báo tới N người.", `status = SENT`).
- 200 "Đã cập nhật, hẹn gửi thông báo lúc 20:00 28/11/2026." + `data` là đợt (như `GET broadcasts/{id}`).
- Đợt không còn `SCHEDULED` (đã gửi / hủy / thu hồi, hoặc job vừa gửi) → 400 "Chỉ sửa được đợt đang hẹn giờ (chưa gửi)." / "Đợt thông báo vừa được gửi hoặc hủy, không thể sửa."; không tồn tại → 404.

FE: nút "Sửa" chỉ hiện với `status = SCHEDULED`, mở lại `CreateNotificationModal` với dữ liệu cũ, gửi `PUT`.

### 4.2 Bộ lọc lịch sử thông báo

```http
GET /api/v1/admin/notifications/broadcasts?status=SENT&keyword=bảo trì&target=ALL&fromDate=2026-11-01&toDate=2026-11-27&page=1&pageSize=20
```

| Tham số | Ý nghĩa |
|---|---|
| `keyword` | Tìm trong tiêu đề / nội dung, không phân biệt hoa thường |
| `target` | `ALL \| PLAYER \| OWNER \| USERS` (sai → 400) |
| `fromDate`, `toDate` | Ngày tạo theo giờ Việt Nam, gồm 2 đầu (`fromDate > toDate` → 400) |

### 4.3 `scoringRuleAuto` trên môn thể thao

`GET /admin/master-data/sports`, kết quả thêm / sửa môn: thêm `scoringRuleAuto` (bool). Dùng ở mục 2.2.

---

## 5. Không đổi (để FE yên tâm)

- `POST broadcast` thành công: response giữ nguyên.
- `GET /admin/notifications/statistics`: giữ nguyên shape (BE chỉ đổi cách đếm theo ngày sang truy vấn DB, số liệu giống cũ).
- Danh mục: thêm / xóa / khôi phục môn và tiện ích, "Gộp ca theo môn": giữ nguyên request / response.
- `GET / PUT /admin/wallets/settings/commission`, `POST /admin/wallets/settlements/run`: giữ nguyên.
- Mọi thao tác ở 3 menu này nay đều ghi `AuditLog` (Admin nào, lúc nào, giá trị cũ / mới). Chưa có màn xem, FE không cần làm.

---

## 6. Checklist FE

**Admin – Danh mục dùng chung**
- [ ] `masterDataApi.js`: map thêm `scoringRule`, `scoringRuleAuto`, `scoringMode`, `defaultSlotMinutes`; body gửi `scoringRule`, `defaultSlotMinutes` (mục 2.2)
- [ ] Form môn: ô Luật tính điểm (10 lựa chọn) + Thời lượng ca; bảng thêm 2 cột
- [ ] Hiện `message` 400 khi đổi luật lúc có giải đang diễn ra (mục 3.1)

**Admin – Quản lý thông báo**
- [ ] Hiện lỗi liên kết không tồn tại dưới ô ID (mục 3.2)
- [ ] Xử lý `BROADCAST_INVALID_USERS`, chỉ cho chọn tài khoản đang hoạt động (mục 3.3)
- [ ] Nhãn dòng sau Hủy / Thu hồi lấy theo `data.status` (mục 3.4)
- [ ] Nút "Sửa" cho đợt hẹn giờ (mục 4.1)
- [ ] Bộ lọc từ khóa / đối tượng / khoảng ngày (mục 4.2)

**Admin – Cài đặt hệ thống**
- [ ] Phí đặt sân `max = 50`, sửa câu mô tả (mục 2.1)
- [ ] `fairPlayApi.js`: mỗi ô chỉ gửi trường của mình, bỏ GET trước PUT (mục 3.5)
- [ ] Cảnh báo khi ngưỡng Fair Play > 40 (mục 3.5)

**App người dùng (web + mobile)**
- [ ] `notificationReceived`: dùng `id` để đánh dấu đã đọc (nay đúng cho cả đợt Admin) (mục 3.6)
- [ ] Lắng nghe `notificationRemoved`: xóa khỏi danh sách, cập nhật badge (mục 3.6)
- [ ] Push FCM: `data.notificationId` là id của người nhận; bấm push mà 404 thì mở danh sách thông báo

## 7. Kiểm thử nhanh trên FE

1. Môn "Bóng chuyền" (ca 90 phút, luật Bóng chuyền) → sửa mô tả → lưu → bảng vẫn 90 phút, luật Bóng chuyền.
2. Môn có giải đang diễn ra → đổi luật → thấy lỗi 400; chỉ đổi mô tả → lưu được.
3. Đổi thời lượng ca 120 → 90 → thấy message nhắc "ca đã sinh giữ nguyên".
4. Tạo thông báo liên kết "Giải đấu" với UUID bịa → lỗi dưới ô ID; với id giải thật → gửi được, bấm trên app mở đúng giải.
5. Chọn 2 người nhận, 1 người đã bị khóa → lỗi, người bị khóa bị bỏ chọn / tô đỏ.
6. Gửi thông báo cho tài khoản test đang mở app → bấm vào → đánh dấu đã đọc thành công (không 404).
7. Thu hồi đợt vừa gửi → app đang mở tự mất thông báo, badge giảm.
8. Hẹn giờ 1 đợt → bấm Sửa đổi tiêu đề / giờ → lịch sử cập nhật; Sửa và bỏ hẹn giờ → gửi ngay.
9. Cài đặt: chỉ đổi "Mở check-in trước giờ chơi" → ô ngưỡng Fair Play giữ nguyên sau khi tải lại trang.
10. Nhập phí 60% → FE chặn trước khi gửi.
