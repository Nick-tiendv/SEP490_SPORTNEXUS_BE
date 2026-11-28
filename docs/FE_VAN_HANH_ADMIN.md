# Hướng dẫn FE: Thay đổi luồng Vận hành của Admin

> BE cập nhật ngày 27/11/2026, nhánh `feature/SCRUM-40-Fix-LFG-Cancel-Booking`. **Không có migration mới. Không đổi URL API cũ, không đổi kiểu dữ liệu trường cũ.**
> Phạm vi: menu **VẬN HÀNH** của Admin (Quản lý cơ sở thể thao, Quản lý đặt sân, Quản lý tìm nhóm chơi, Quản lý giải đấu, Quản lý đội, Elo & trình độ) và 2 chỗ ở app người chơi (nhận kèo LFG, thông báo Elo).
> Phân tích đầy đủ (HappyCase / UnHappyCase, mã vấn đề FA-1, AB-1...): `docs/VAN_HANH_ADMIN.md`.
> Mọi lỗi mới đều trả `{ statusCode, message, data: null }` như cũ: **FE chỉ cần hiện `message`**.

## 1. Tóm tắt

**Bắt buộc rà soát (đổi hành vi / số liệu):**

1. Kèo LFG ở cơ sở bị khóa / tạm ngưng **không còn hiện ở tìm kiếm** và **nhận suất trả 400** (mục 2.1, app người chơi).
2. Admin **"Chỉ hủy kèo" khi kèo đã tới giờ chơi trả 400**, phải gửi lại với `force: true` (mục 2.2).
3. Danh sách / chi tiết đơn của Admin **không còn tính người chơi kèo LFG** vào người tham gia đơn (mục 2.3).
4. Ô đếm danh sách đơn của Admin **không còn bị lọc theo `status`**, thêm `pendingCount` (mục 2.4).
5. Thống kê đặt sân của Admin **không truyền ngày thì mặc định 30 ngày gần nhất** (trước đây: toàn thời gian) (mục 2.5).
6. Duyệt cơ sở **đã bị từ chối** hoặc của **chủ sân bị khóa tài khoản**, mở khóa cơ sở của chủ sân bị khóa: trả 400 (mục 2.6).
7. Mở khóa giải **đang tạm hoãn vì cơ sở bị khóa** trả 400; khóa giải đã kết thúc / đã hủy trả 400 (mục 2.7).
8. Thống kê giải: ô **`open` chỉ còn đếm giải đã duyệt** (trước đây gồm cả giải chờ duyệt / bị từ chối) (mục 2.8).
9. Giải tán đội có **kèo đội sắp đá** trả 400 (mục 2.9).
10. Duyệt bằng chứng Elo của môn **đã bị phạt khai gian** trả 400; `evidenceStatus` sai trả 400; xem hồ sơ trình độ của người không tồn tại trả 404 (mục 2.10).

**Nên làm (trường / API / thông báo mới):**

11. Badge menu: `pending.tournamentApprovals`, `tournamentSettlements`, `skillEvidence`, `flaggedRatings` (mục 3.1).
12. Giải đấu: lọc `awaitingSettlement=true` (tab "Chờ chốt"), thống kê thêm ô (mục 3.2).
13. Cơ sở: lọc `isSuspended`, thống kê `suspended` (mục 3.3).
14. Elo: API **gỡ phạt khai gian** mới, phân trang danh sách (mục 3.4).
15. Thông báo mới: Elo (app người chơi), khóa cơ sở giữ đơn, khóa giải / đội (mục 3.5).

---

## 2. Thay đổi bắt buộc rà soát

### 2.1 Kèo LFG ở cơ sở bị khóa / tạm ngưng (app người chơi)

Cơ sở bị Admin khóa, đang tạm ngưng (chủ sân không phản hồi khiếu nại 48 giờ), hoặc chủ sân bị khóa tài khoản:

- `GET /api/v1/lfgs` (tìm kèo) và `GET /api/v1/lfgs/recommended` (kèo gợi ý): kèo của cơ sở đó **không còn trong kết quả**.
- Nhận suất `POST /api/v1/lfgs/{cardId}/claim` (cá nhân và đội): **400** `"Cơ sở của kèo đang tạm ngưng hoặc bị khóa, không thể tham gia kèo lúc này."`

FE: hiện `message`, tải lại danh sách kèo. Người mở kèo qua link / thông báo cũ sẽ gặp lỗi này.

### 2.2 Admin hủy kèo đã tới giờ chơi

`POST /api/v1/admin/lfgs/{cardId}/cancel` body thêm trường **`force`** (mặc định `false`):

```json
{ "reason": "Lừa đảo", "cancelBooking": false, "bookingRefundPercentage": 100, "force": false }
```

| Trường hợp | Kết quả |
|---|---|
| `cancelBooking = false`, kèo **chưa** tới giờ | 200 như cũ |
| `cancelBooking = false`, kèo **đã** tới giờ, `force = false` | **400** `"Kèo đã tới giờ chơi. Hủy kèo lúc này vẫn hoàn 100% cho người đã chơi và trừ phần đã vào tiền sân từ ví chủ kèo; nên xử lý qua khiếu nại. Nếu vẫn muốn hủy, gửi lại với force = true."` |
| Như trên, `force = true` | 200; `message` ghi thêm "Trong đó X Điểm trừ từ ví chủ kèo." nếu có |
| `cancelBooking = true` | Như cũ (không xét `force`) |

Response 200 khi chỉ hủy kèo thêm `data.chargedFromHost` (số Điểm trừ ví chủ kèo).

**FE**: màn chi tiết kèo, khi `startTime <= now` và chọn "Chỉ hủy kèo": hiện hộp xác nhận nêu rõ hậu quả, đồng ý thì gửi `force: true`. Hoặc gửi bình thường, nhận 400 thì hiện `message` + nút "Vẫn hủy" gửi lại với `force: true`.

### 2.3 Người chơi kèo LFG trong đơn (Admin)

Giống thay đổi BK-1 đã làm cho chủ sân ngày 26/11.

**`GET /api/v1/bookings/admin`** – mỗi `items[]`:

| Trường | Ý nghĩa |
|---|---|
| `participantCount`, `checkedInCount` | **Chỉ** người có vé đơn (không còn cộng người chơi kèo) |
| `lfgCardId` (mới, nullable) | Kèo gắn với đơn |
| `lfgAcceptedCount` (mới) | Số người chơi kèo đã vào kèo |
| `lfgCheckedInCount` (mới) | Số người chơi kèo đã check-in bằng vé kèo |

**`GET /api/v1/bookings/admin/{id}`** (và `GET /api/v1/bookings/{id}` khi người gọi là Admin): dùng chung dữ liệu với màn chủ sân:

- `participants[]` **không còn** người chơi kèo; người chơi kèo chỉ ở `lfg.participants[]` (có SĐT).
- Thêm như màn chủ sân: `participants[].checkedInAt`, `isLate`, `checkedOutAt`, `checkOutType`, `checkInOpensAt`, `sessionEndedAt`, `lfg.participants[].checkedInAt / checkedOutAt / isLate`.
- `myRole = "Admin"`. Các cờ `canCheckIn`, `canEndSession`, `canCancel` luôn `false` với Admin (đó là nút của chủ sân). Nút "Hủy đơn" của Admin hiện khi `bookingStatus != "CANCELLED"`.

FE: tổng người tới sân = `checkedInCount + lfgCheckedInCount`. Bỏ mọi chỗ tự cộng / tự lọc dòng người chơi kèo.

### 2.4 Ô đếm danh sách đơn (Admin)

`GET /api/v1/bookings/admin`:

- `pendingCount` (mới), `paidCount`, `checkedInCount`, `cancelledCount`, `totalActiveRevenue`: tính theo **mọi bộ lọc trừ `status`** → dùng làm số trên các tab, không đổi khi chuyển tab.
- `totalCount`, `totalPages`, `items` vẫn theo bộ lọc `status`.
- `dateFrom > dateTo` (không truyền `date`): **400** `"Ngày bắt đầu không được lớn hơn ngày kết thúc"`.

### 2.5 Thống kê đặt sân (Admin)

`GET /api/v1/bookings/admin/statistics?facilityId&ownerId&dateFrom&dateTo`:

- Không truyền ngày: **30 ngày gần nhất** tính tới hôm nay (theo giờ chơi, giờ Việt Nam). Chỉ truyền `dateFrom`: tới hôm nay. Chỉ truyền `dateTo`: 30 ngày kết thúc ở `dateTo`.
- Response thêm `dateFrom`, `dateTo` (khoảng đã áp dụng) → FE hiện "Từ ... đến ...".
- `dateFrom > dateTo`: **400**.
- Các trường cũ giữ nguyên tên và ý nghĩa.

FE: bộ chọn ngày mặc định 30 ngày; muốn "toàn thời gian" thì truyền `dateFrom` thật xa (VD `2024-01-01`).

### 2.6 Duyệt / mở khóa cơ sở

| API | Trường hợp mới | Kết quả |
|---|---|---|
| `PATCH /admin/facilities/{id}/approve` | Cơ sở `approvalStatus = REJECTED` | **400** `"Cơ sở đã bị từ chối, chờ chủ sân chỉnh sửa và gửi duyệt lại"` |
| `PATCH /admin/facilities/{id}/approve` | Chủ sân bị khóa tài khoản | **400** `"Tài khoản chủ sân đang bị khóa, hãy mở khóa tài khoản chủ sân trước"` |
| `PATCH /admin/facilities/{id}/unlock` | Chủ sân bị khóa tài khoản | **400** như trên |

FE: ẩn nút "Duyệt" khi `approvalStatus = REJECTED` (chủ sân sửa thông tin → cơ sở tự về `PENDING`). Chi tiết cơ sở đã có `ownerIsActive`: `false` thì ẩn "Duyệt" / "Mở khóa", hiện nhãn "Chủ sân đang bị khóa".

Khóa cơ sở `cancelUpcomingBookings = true`: lý do hủy đơn giờ ghi `"[Cơ sở bị khóa] <lý do>"` (trước: `"[Admin xử lý khiếu nại] Cơ sở bị khóa: <lý do>"`). Hủy đơn từ kèo LFG vi phạm ghi `"[Kèo LFG vi phạm] <lý do>"`. Hủy tay ở màn Quản lý đặt sân giữ `"[Admin xử lý khiếu nại] ..."`.

### 2.7 Khóa / mở khóa giải

| API | Trường hợp mới | Kết quả |
|---|---|---|
| `PATCH /admin/tournaments/{id}/lock` | Giải `FINISHED` / `CANCELLED` | **400** `"Chỉ khóa được giải đang mở đăng ký hoặc đang diễn ra"` |
| `PATCH /admin/tournaments/{id}/unlock` | `lockReason` bắt đầu bằng `"Tạm hoãn do cơ sở bị khóa"` và cơ sở còn khóa | **400** `"Giải đang tạm hoãn vì cơ sở bị khóa, hãy mở khóa cơ sở để giải tiếp tục"` |

FE: ẩn "Khóa" với giải đã kết thúc / đã hủy. Giải có `lockReason` bắt đầu bằng "Tạm hoãn do cơ sở bị khóa": thay nút "Mở khóa" bằng link tới cơ sở ("Mở khóa cơ sở để tiếp tục giải"). Mở khóa cơ sở thì giải tự mở lại.

Danh sách giải: **sắp xếp đổi** thành giải bị khóa trước, rồi **mới tạo trước** (trước đây gần như ngẫu nhiên). `keyword` tìm thêm theo tên Ban tổ chức.

### 2.8 Thống kê giải (`GET /admin/tournaments/statistics`)

- `open`: **chỉ** giải `OPEN` đã được duyệt công khai. Số này sẽ **giảm** so với trước.
- Trường mới xem mục 3.2.

### 2.9 Giải tán đội

`DELETE /api/v1/admin/teams/{id}` thêm trường hợp:

- Đội là chủ kèo hoặc đội nhận của **kèo đội đã đủ, chưa tới giờ chơi**: **400** `"Đội đang có kèo đội sắp đá, không thể giải tán. Hãy chờ trận kết thúc hoặc hủy kèo trước."`

Nhắc lại: API này là `DELETE` **có body** `{ reason }` → axios: `axios.delete(url, { data: { reason } })`.

### 2.10 Elo & trình độ

| API | Trường hợp mới | Kết quả |
|---|---|---|
| `POST /admin/ratings/assessments/{id}/review` `approve = true` | Môn đó người chơi đã bị phạt khai gian | **400** `"Người chơi đã bị phạt khai gian ở môn này, không thể duyệt bằng chứng để nâng Elo."` (từ chối vẫn được) |
| như trên | Người chơi chưa có hồ sơ Elo môn đó | 200, `message` = "Đã duyệt bằng chứng. Người chơi chưa có hồ sơ Elo môn này nên chưa có Elo để cập nhật." |
| `GET /admin/ratings/assessments?evidenceStatus=` | Giá trị khác `NONE, PENDING, APPROVED, REJECTED, ALL` | **400** |
| `GET /admin/ratings/users/{userId}` | Người không tồn tại | **404** |

---

## 3. Thay đổi nên làm

### 3.1 Badge menu (`GET /api/v1/admin/dashboard` → `data.pending`)

| Trường | Ý nghĩa | Gợi ý badge |
|---|---|---|
| `facilityApprovals` (cũ) | Cơ sở chờ duyệt | Quản lý cơ sở thể thao |
| `tournamentApprovals` (mới) | Yêu cầu tổ chức giải chờ Admin duyệt (`PENDING_ADMIN`) | Quản lý giải đấu = `tournamentApprovals + tournamentSettlements` |
| `tournamentSettlements` (mới) | Giải quá hạn chờ Admin chốt | (như trên) |
| `skillEvidence` (mới) | Bằng chứng khảo sát Elo chờ duyệt | Elo & trình độ = `skillEvidence + flaggedRatings` |
| `flaggedRatings` (mới) | Hồ sơ Elo bị gắn cờ | (như trên) |

Bỏ các lệnh gọi danh sách chỉ để đếm badge.

### 3.2 Giải đấu

- `GET /admin/tournaments?awaitingSettlement=true`: giải quá hạn chờ chốt → tab **"Chờ chốt"**, mỗi dòng nút "Chốt giải" gọi `POST /admin/tournaments/{id}/settle-overdue` body `{ action: "PAY_ORGANIZER" | "REFUND_PLAYERS", note }`. `awaitingSettlement=false`: loại các giải đó ra.
- `GET /admin/tournaments/statistics` thêm: `pendingAdminApproval`, `pendingOwnerApproval`, `rejected`, `awaitingSettlement`.

### 3.3 Cơ sở

- `GET /admin/facilities?isSuspended=true|false`: lọc cơ sở đang tạm ngưng (khiếu nại quá 48 giờ). Bộ lọc "Đang tạm ngưng".
- `GET /admin/facilities/statistics` thêm `suspended`.
- Hiện 2 nhãn khác nhau: **Bị khóa** (`isLocked`, Admin mở được) và **Tạm ngưng** (`isSuspended`, chỉ nhả khi Admin phân xử xong khiếu nại).
- Chi tiết cơ sở `stats.revenue` là **tổng giá trị đơn đang hiệu lực** (`PAID + CHECKED_IN`, gồm tiền mặt walk-in), **không phải** doanh thu chủ sân thực nhận. Đổi nhãn thành "Giá trị đơn đã thanh toán". Doanh thu chuẩn (khớp dashboard chủ sân) xem `GET /admin/facilities/{id}/courts/statistics`.

### 3.4 Elo & trình độ

**API mới – gỡ phạt khai gian** (phạt nhầm):

```
POST /api/v1/admin/ratings/{ratingId}/revoke-penalty
{ "reason": "Phạt nhầm, đã xác minh lại", "restoreRating": true }
```

- Mở lại khảo sát môn đó, cộng lại số điểm Fair Play đã trừ khi phạt, `restoreRating = true` (mặc định) trả Elo về mức trước khi phạt. Người chơi nhận thông báo.
- 200 `message` VD `"Đã gỡ phạt: mở lại khảo sát, Elo 1500 → 1000, cộng lại 20 điểm Fair Play."`
- 400: không nhập lý do / lý do > 500 ký tự; hồ sơ không bị phạt (`"Hồ sơ Elo này không bị phạt khai gian."`). 404: không có hồ sơ.
- FE: ở hồ sơ trình độ (`GET /admin/ratings/users/{userId}` → `ratings[]`), môn đang bị khóa khảo sát hiện nút **"Gỡ phạt"** (hộp nhập lý do + checkbox "Trả Elo về trước khi phạt").

**Phân trang** (data **vẫn là mảng**, không đổi shape):

- `GET /admin/ratings/assessments?...&page=1&pageSize=50`
- `GET /admin/ratings/flagged?sportCategoryId=&page=1&pageSize=50` (thêm lọc môn)
- `pageSize` tối đa 200 (mặc định 200 như cũ). Trả ít hơn `pageSize` dòng = trang cuối.

### 3.5 Thông báo mới

| Ai nhận | Khi nào | `title` | `type` / `referenceType` / `referenceId` | FE bấm vào |
|---|---|---|---|---|
| Người chơi | Admin duyệt bằng chứng Elo | "Bằng chứng thành tích đã được duyệt" | `SYSTEM` / `SPORT_RATING` / `sportCategoryId` | Mở màn trình độ / khảo sát của môn |
| Người chơi | Admin từ chối bằng chứng | "Bằng chứng thành tích chưa được duyệt" | như trên | như trên |
| Người chơi | Admin phạt khai gian | "Bạn bị phạt khai sai trình độ" | như trên | như trên |
| Người chơi | Admin gỡ phạt | "Đã gỡ phạt khai sai trình độ" | như trên | như trên |
| Người chơi | Hệ thống tự chỉnh ±50 Elo (≥ 3 người đánh giá lệch) | "Elo của bạn đã được điều chỉnh" | như trên | như trên |
| Người đặt đơn sắp tới | Admin khóa cơ sở nhưng giữ đơn | "Cơ sở bạn đặt đang tạm khóa" | `BOOKING` / `BOOKING` / `bookingId` | Mở chi tiết đơn |
| Người đã đăng ký giải | Admin khóa / mở khóa riêng giải | "Giải đấu tạm khóa" / "Giải đấu tiếp tục" | `TOURNAMENT` / `TOURNAMENT` / `tournamentId` | Mở chi tiết giải |
| Thành viên đội (ngoài đội trưởng) | Admin khóa / mở khóa đội | "Đội của bạn đã bị khóa" / "...đã được mở khóa" | `TEAM_MODERATION` / `TEAM` / `teamId` | Mở chi tiết đội |

`referenceType = "SPORT_RATING"` là **giá trị mới**: FE cần thêm vào bảng điều hướng thông báo (không có thì ít nhất không crash, mở danh sách thông báo).

### 3.6 Khác (không cần đổi FE)

- Khóa / mở khóa / giải tán đội ghi nhật ký (người thực hiện, lý do).
- Duyệt bằng chứng Elo khóa dòng (2 Admin bấm cùng lúc không cộng Elo 2 lần) và ghi nhật ký.
- Thống kê đặt sân đếm trên DB, nhanh hơn với dữ liệu lớn.

---

## 4. Checklist FE

**App người chơi**

- [ ] Nhận kèo: hiện `message` khi 400 "Cơ sở của kèo đang tạm ngưng hoặc bị khóa" (2.1)
- [ ] Thông báo `referenceType = SPORT_RATING` mở màn trình độ của môn (3.5)

**Admin – Quản lý cơ sở thể thao**

- [ ] Ẩn "Duyệt" khi `approvalStatus = REJECTED`; ẩn "Duyệt" / "Mở khóa" khi `ownerIsActive = false` (2.6)
- [ ] Bộ lọc "Đang tạm ngưng" (`isSuspended`), ô thống kê `suspended`, nhãn Bị khóa / Tạm ngưng (3.3)
- [ ] Đổi nhãn `stats.revenue` thành "Giá trị đơn đã thanh toán" (3.3)

**Admin – Quản lý đặt sân**

- [ ] Danh sách: số người = `participantCount`, thêm cột kèo LFG (`lfgAcceptedCount`, `lfgCheckedInCount`) (2.3)
- [ ] Chi tiết: người chơi kèo chỉ lấy từ `lfg.participants[]`; hiện giờ check-in / trễ (2.3)
- [ ] Tab trạng thái dùng `pendingCount / paidCount / checkedInCount / cancelledCount` (2.4)
- [ ] Thống kê: bộ chọn ngày mặc định 30 ngày, hiện `dateFrom – dateTo` (2.5)

**Admin – Quản lý tìm nhóm chơi**

- [ ] Hủy kèo đã tới giờ: xác nhận rồi gửi `force: true` (2.2)

**Admin – Quản lý giải đấu**

- [ ] Ẩn "Khóa" với giải đã kết thúc / hủy; giải tạm hoãn theo cơ sở: link sang cơ sở thay "Mở khóa" (2.7)
- [ ] Tab "Chờ chốt" (`awaitingSettlement=true`) + nút "Chốt giải" (3.2)
- [ ] Ô thống kê mới; lưu ý `open` giảm (2.8, 3.2)

**Admin – Quản lý đội**

- [ ] Giải tán: hiện `message` 400 khi đội có kèo sắp đá (2.9)

**Admin – Elo & trình độ**

- [ ] Nút "Gỡ phạt" ở hồ sơ trình độ (3.4)
- [ ] Phân trang danh sách bằng chứng / hồ sơ bị gắn cờ (3.4)
- [ ] Hiện `message` 400 khi duyệt bằng chứng của môn đã bị phạt (2.10)

**Chung**

- [ ] Badge menu dùng `pending.*` mới (3.1)

---

## 5. Kiểm thử nhanh trên FE

1. Admin khóa cơ sở có kèo LFG đang mở (không hủy đơn) → app người chơi không thấy kèo; mở link kèo bấm "Tham gia" → 400. Người đặt đơn sắp tới nhận thông báo "Cơ sở bạn đặt đang tạm khóa".
2. Kèo đã đá hôm qua → Admin "Chỉ hủy kèo" → 400; xác nhận "Vẫn hủy" (`force: true`) → 200.
3. Đơn kèo LFG 1 người chơi kèo đã check-in → danh sách đơn Admin: `participantCount = 1`, `lfgCheckedInCount = 1`; chi tiết: người chơi kèo chỉ ở khối LFG.
4. Lọc danh sách đơn `status = CANCELLED` → số trên các tab không đổi.
5. Mở thống kê đặt sân không chọn ngày → hiện 30 ngày gần nhất.
6. Cơ sở đã bị từ chối → không có nút "Duyệt"; gọi API vẫn 400.
7. Khóa cơ sở có giải đang mở → giải bị khóa; bấm mở khóa giải → 400; mở khóa cơ sở → giải mở lại.
8. Giải quá hạn chờ chốt → badge "Quản lý giải đấu" tăng, tab "Chờ chốt" có giải; chốt xong badge giảm.
9. Phạt khai gian 1 người (Elo 1000 → 1500) → "Gỡ phạt" → Elo về 1000, Fair Play cộng lại 20, người chơi nhận thông báo.
10. Duyệt bằng chứng Elo → người chơi nhận thông báo, bấm vào mở màn trình độ của môn.
