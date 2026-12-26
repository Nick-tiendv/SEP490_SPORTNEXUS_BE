# Luồng Hệ thống của Admin

> Rà soát code BE nhánh `feature/SCRUM-40-Fix-LFG-Cancel-Booking` và FE `SEP490_SPORTNEXUS_FE` (`src/Admin/MasterData`, `src/Admin/Notifications`, `src/Admin/Settings`) ngày 27/11/2026.
> **Cập nhật 27/11/2026: BE đã sửa** — xem bảng "Trạng thái" ở mục 6. Hướng dẫn FE: `docs/FE_HE_THONG_ADMIN.md`. Test: `SEP490_SPORTNEXUS.Tests/AdminSystemFixTests.cs` (25 case). Các bảng ở mục 2–5 giữ nguyên mô tả **trước khi sửa**.
> Phạm vi: 4 mục trong nhóm **HỆ THỐNG** của menu Admin: Danh mục dùng chung, Quản lý thông báo, Quản lý AI (Sắp ra mắt), Cài đặt hệ thống.
> Tất cả API Admin ở đây yêu cầu `[Authorize(Roles = "Admin")]`. Không phải Admin → 403; chưa đăng nhập → 401.
> Tài liệu liên quan: `docs/VAN_HANH_ADMIN.md`, `docs/QUAN_LY_NGUOI_DUNG_ADMIN.md`, `docs/TONG_QUAN_ADMIN.md`.

## Mục lục

1. [Tổng quan menu và API](#1-tổng-quan-menu-và-api)
2. [Danh mục dùng chung](#2-danh-mục-dùng-chung)
3. [Quản lý thông báo](#3-quản-lý-thông-báo)
4. [Quản lý AI](#4-quản-lý-ai)
5. [Cài đặt hệ thống](#5-cài-đặt-hệ-thống)
6. [Tổng hợp vấn đề và đề xuất sửa](#6-tổng-hợp-vấn-đề-và-đề-xuất-sửa)
7. [Ảnh hưởng FE và việc FE cần làm sau khi BE sửa](#7-ảnh-hưởng-fe-và-việc-fe-cần-làm-sau-khi-be-sửa)

---

## 1. Tổng quan menu và API

| Menu (FE `adminMenu.js`) | Route FE | Controller / Service BE | Base route BE |
|---|---|---|---|
| Danh mục dùng chung | `/admin/master-data` | `AdminMasterDataController` / `AdminMasterDataService` | `api/v1/admin/master-data` |
| Quản lý thông báo | `/admin/notifications` | `AdminNotificationController` / `AdminNotificationService` + `NotificationBroadcastWorker` | `api/v1/admin/notifications` |
| Quản lý AI | `/admin/ai` (`enabled: false`, "Sắp ra mắt") | **Không có** API Admin | – |
| Cài đặt hệ thống | `/admin/settings` | Không có controller riêng. Ghép từ `AdminWalletController` (phí, đối soát) + `AdminFairPlayController` (Fair Play, check-in). Lưu bảng `SystemSettings` qua `PlatformSettings.SetAsync` | `api/v1/admin/wallets/settings/commission`, `api/v1/admin/wallets/settlements/run`, `api/v1/admin/fair-play/settings` |

Không có badge số cho nhóm Hệ thống (không có việc "chờ xử lý").

---

## 2. Danh mục dùng chung

### 2.1 API

| Chức năng | API |
|---|---|
| Danh sách môn | `GET /admin/master-data/sports?includeDeleted=false` |
| Thêm môn | `POST /admin/master-data/sports` body `{ name, rulesDescription?, scoringRule?, defaultSlotMinutes?, minTeamSize?, maxTeamSize? }` |
| Sửa môn | `PUT /admin/master-data/sports/{id}` (body như trên) |
| Xóa môn (mềm) | `DELETE /admin/master-data/sports/{id}` |
| Khôi phục môn | `PATCH /admin/master-data/sports/{id}/restore` |
| Danh sách tiện ích | `GET /admin/master-data/amenities?includeDeleted=false` |
| Thêm / sửa tiện ích | `POST /admin/master-data/amenities`, `PUT /admin/master-data/amenities/{id}` body `{ name, iconCode? }` |
| Xóa / khôi phục tiện ích | `DELETE /admin/master-data/amenities/{id}`, `PATCH /admin/master-data/amenities/{id}/restore` |
| Gộp ca theo thời lượng môn | `POST /admin/master-data/court-slots/merge-to-sport-length` |
| (Công khai) danh sách cho app | `GET /master-data/sports`, `/master-data/amenities`, `/master-data/provinces`, `/master-data/provinces/{code}/wards` |

Tỉnh / phường xã chỉ đọc, Admin không quản lý.

### 2.2 Đang xử lý như nào

- **Môn thể thao** (`SportCategory`): `name` (≤ 100, không trùng, so sánh không phân biệt hoa thường), `rulesDescription` (≤ 5000), `scoringRule` (`BADMINTON | PICKLEBALL | TABLE_TENNIS | TENNIS | VOLLEYBALL | FOOTBALL | BASKETBALL | GENERIC_SETS | GENERIC_TOTAL`, bỏ trống = tự nhận theo tên môn), `defaultSlotMinutes` (15–480, bỏ trống = **120**), `minTeamSize / maxTeamSize` (1–50).
- Danh sách trả thêm `courtCount` (sân con chưa xóa của cơ sở chưa xóa), `tournamentCount`, `scoringRule` **đang áp dụng** và `scoringMode`. Sắp xếp: chưa xóa trước, rồi theo tên.
- **Xóa môn**: chặn nếu còn sân con dùng môn hoặc còn giải chưa `FINISHED / CANCELLED`. Xóa là `IsDeleted = true`; app (`/master-data/sports`) ẩn môn đã xóa; tạo sân con / đội / bài cộng đồng chặn môn đã xóa.
- **Khôi phục**: chặn nếu đã có môn khác (chưa xóa) trùng tên.
- **Tiện ích**: chỉ là nhãn. Xóa = gỡ khỏi mọi cơ sở (`FacilityAmenities` xóa cứng) + `IsDeleted = true`. Khôi phục **không** gắn lại vào các cơ sở cũ (FE đã cảnh báo).
- **Ai dùng các cấu hình môn**:
  - `scoringRule`: đọc **trực tiếp** khi nhập tỷ số trận giải (`TournamentService` ~dòng 2198) và khi tạo giải (môn đồng đội chỉ `PREMADE_TEAMS`, môn vợt đôi đúng 2 người).
  - `defaultSlotMinutes`: dùng khi sinh ca mới (sân con không đặt `slotMinutes` riêng). Ca đã sinh **không** đổi theo.
  - `minTeamSize / maxTeamSize` của môn: **chỉ lưu**, không chỗ nào dùng (giải dùng `MinTeamSize / MaxTeamSize` của chính giải).
- **Gộp ca**: gộp các ca **trống** sắp tới ngắn hơn thời lượng của môn thành ca đúng thời lượng (giá = tổng). Ca đã đặt / khóa / giữ cho giải giữ nguyên. Chạy lại không đổi gì thêm.

**FE hiện tại** (`MasterDataManagement.jsx`, `MasterDataDialogs.jsx`, `api/admin/masterDataApi.js`): 2 tab Môn / Tiện ích, tải `includeDeleted=true`; form môn **chỉ có** Tên + Mô tả luật; form tiện ích có Tên + Mã icon (gợi ý `parking, equipment, canteen, air_conditioner, water, shower, wifi, light`); nút "Gộp ca theo môn".

### 2.3 Happy case

| # | Tình huống | Kết quả |
|---|---|---|
| M1 | Xem danh sách môn / tiện ích (kể cả đã xóa) | 200, kèm số sân con / giải / cơ sở đang dùng |
| M2 | Thêm môn "Cầu lông" có `scoringRule = BADMINTON`, `defaultSlotMinutes = 120` | 201 "Đã thêm môn thể thao" |
| M3 | Thêm môn không chọn luật tính điểm | 201, `scoringRule` trả về theo tên môn (VD "Bóng đá" → `FOOTBALL`), tên lạ → luật chung |
| M4 | Xóa môn chưa có sân con / giải chưa kết thúc | 200 "Đã xóa môn thể thao", app không còn thấy môn |
| M5 | Khôi phục môn đã xóa | 200 "Đã khôi phục môn thể thao" |
| M6 | Thêm tiện ích "Wifi" `iconCode = wifi` | 201 |
| M7 | Xóa tiện ích đang gắn 5 cơ sở | 200 "Đã xóa tiện ích và gỡ khỏi 5 cơ sở", `data.removedFromFacilities = 5` |
| M8 | Gộp ca theo môn | 200 "Đã gộp thành N ca đúng thời lượng của môn..." (chạy lại → N = 0) |

### 2.4 Unhappy case

| # | Tình huống | Đã xử lý | Kết quả |
|---|---|---|---|
| M9 | Tên trống / > 100 ký tự, mô tả > 5000, icon > 50 | Có | 400 |
| M10 | Tên trùng (không phân biệt hoa thường) khi thêm / sửa | Có | 409 "Môn \"X\" đã tồn tại" |
| M11 | `scoringRule` sai, `defaultSlotMinutes` ngoài 15–480, team size ngoài 1–50 hoặc min > max | Có | 400 nêu giá trị hợp lệ |
| M12 | Sửa / xóa môn không tồn tại hoặc đã xóa | Có | 404 (môn đã xóa phải khôi phục trước mới sửa được) |
| M13 | Xóa môn còn sân con | Có | 400 "Đang có N sân con dùng môn này, không thể xóa" |
| M14 | Xóa môn còn giải chưa kết thúc | Có | 400 "Đang có N giải đấu chưa kết thúc..." |
| M15 | Khôi phục khi đã có môn / tiện ích khác cùng tên | Có | 409 "...hãy đổi tên môn đó trước" |
| M16 | **Sửa môn trên FE** (chỉ đổi tên hoặc mô tả) | **Lỗi** | FE chỉ gửi `{ name, rulesDescription }`. BE `ApplySportConfig` ghi đè toàn bộ: `scoringRule = null`, `defaultSlotMinutes = 120`, `minTeamSize = maxTeamSize = null`. VD "Bóng chuyền" (seed 90 phút, luật `VOLLEYBALL`) sửa mô tả → ca sinh sau đó thành 120 phút, luật quay về "tự nhận theo tên" (đổi tên sang tên lạ → luật chung, ảnh hưởng chấm điểm giải đang đá) |
| M17 | Đổi `scoringRule` khi môn đang có giải `IN_PROGRESS` | **Chưa** | Cho phép. Trận nhập tỷ số sau đó bị kiểm theo luật mới, có thể lệch với các trận đã nhập trước |
| M18 | Giảm `defaultSlotMinutes` (VD 120 → 60) | **Lưu ý** | Ca trống đã sinh vẫn 120 phút, "Gộp ca" chỉ gộp ca ngắn → dài, không tách ca dài. Chỉ các ngày sinh ca mới mới đúng 60 phút |
| M19 | Nhập `minTeamSize / maxTeamSize` cho môn | **Đã chốt** | Lưu được nhưng không chỗ nào dùng. Chốt: giữ cột, không dùng, FE không thêm ô nhập (giải dùng số người của chính giải) |
| M20 | Xóa môn còn đội / hồ sơ Elo / môn yêu thích của người chơi | **Đã chốt** | Vẫn cho xóa (xóa mềm, giữ lịch sử). Đã sửa: môn bị xóa ẩn khỏi môn yêu thích của người chơi và không bị xóa khi người chơi cập nhật danh sách; khôi phục môn là hiện lại |
| M21 | 2 Admin cùng thêm môn trùng tên / chủ sân tạo sân con đúng lúc Admin xóa môn | **Lưu ý** | Kiểm tra rồi mới lưu, không có unique index / khóa dòng → hiếm nhưng có thể lọt. Thấp |
| M22 | Xóa tiện ích: gỡ khỏi cơ sở thành công nhưng lưu `IsDeleted` lỗi | **Lưu ý** | `ExecuteDeleteAsync` chạy ngoài transaction → cơ sở mất tiện ích mà tiện ích vẫn còn. Thấp |
| M23 | Ai đã thêm / sửa / xóa danh mục | **Chưa** | Không ghi `AuditLog`, không có `UpdatedBy` |
| M24 | Tài liệu XML `defaultSlotMinutes` | **Sai chữ** | `SportCategoryRequest` ghi "Bỏ trống = 60" nhưng code dùng 120 |

### 2.5 Đề xuất

- **DM-1 (nên sửa ngay)**: `PUT sports/{id}` coi trường cấu hình **không gửi (null) = giữ nguyên** (`scoringRule`, `defaultSlotMinutes`, `minTeamSize`, `maxTeamSize`). Muốn xóa luật đã chọn thì gửi `scoringRule = "AUTO"` (hoặc chuỗi rỗng `""` = về tự nhận theo tên). Không đổi shape, chỉ đổi ý nghĩa null khi sửa.
- **DM-2 (nên làm)**: Đổi `scoringRule` khi môn còn giải `IN_PROGRESS` → 400 "Môn đang có N giải đang diễn ra, không thể đổi luật tính điểm".
- **DM-3 (nhỏ)**: Sửa XML "Bỏ trống = 60" → 120. Khi đổi `defaultSlotMinutes`, message trả về nhắc "Ca đã sinh giữ nguyên, bấm Gộp ca để gộp ca ngắn".
- **DM-4 (nhỏ)**: Xóa tiện ích bọc trong transaction. Thêm unique index có điều kiện (`lower(name)` where `!IsDeleted`) cho môn và tiện ích (cần migration, có thể để sau).
- **DM-5 (nhỏ)**: Ghi `AuditLog` (`CREATE/UPDATE/DELETE/RESTORE_SPORT`, `..._AMENITY`, `MERGE_COURT_SLOTS`).
- **M19, M20**: đã chốt (xem bảng trên).

---

## 3. Quản lý thông báo

### 3.1 API

| Chức năng | API |
|---|---|
| Gửi / hẹn giờ | `POST /admin/notifications/broadcast` body `{ title, body, target(ALL\|EVERYONE\|PLAYER\|OWNER\|USERS), userIds?, referenceType?, referenceId?, scheduledAt? }` |
| Lịch sử đợt | `GET /admin/notifications/broadcasts?status(SCHEDULED\|SENT\|CANCELLED\|RECALLED)&page&pageSize` |
| Chi tiết đợt | `GET /admin/notifications/broadcasts/{id}` |
| Hủy hẹn giờ / thu hồi | `DELETE /admin/notifications/broadcasts/{id}` |
| Thống kê | `GET /admin/notifications/statistics?days=30` (1–90) |
| (Phía người dùng) | `GET /notifications`, `unread-count`, `PUT {id}/read`, `read-all`, `DELETE`, `settings` |

### 3.2 Đang xử lý như nào

- **Tạo đợt** (`NotificationBroadcast`): kiểm tra dữ liệu, lưu `Status = SCHEDULED`.
  - Không có `scheduledAt` → gửi ngay trong request (`DispatchAsync`), trả 201 "Đã gửi thông báo tới N người".
  - Có `scheduledAt` (sau hiện tại ≥ 1 phút, tối đa 30 ngày) → `NotificationBroadcastWorker` quét mỗi 60 giây (`Notification:BroadcastIntervalSeconds`) và gửi các đợt đến hạn.
- **Gửi** (`DispatchAsync`, 1 transaction): đổi `SCHEDULED → SENT` **có điều kiện** (chống gửi trùng khi nhiều tiến trình), tính người nhận **tại thời điểm gửi**: tài khoản `IsActive && !IsDeleted`; `ALL` = Player + Owner (không gồm Admin); `PLAYER`; `OWNER`; `USERS` = danh sách chọn. Tạo 1 `NotificationLog` / người (`Type = SYSTEM`, `BroadcastId`), lưu `RecipientCount`. Sau commit: đẩy SignalR (`NotificationReceived`) + FCM (theo lô 500, xóa token hỏng). Nhóm `SYSTEM` là bắt buộc, người dùng không tắt được.
- **Tự động báo khi đổi chính sách** (`PolicyNotice`): Admin thêm / sửa / xóa môn, thể thức, hoặc đổi quy tắc trong cấu hình hệ thống, hoặc đổi văn bản chính sách (`PolicyDocumentService`: điều khoản, bảo mật, quy định khác) thì 1 đợt `target = EVERYONE` được lưu cùng transaction với thay đổi, worker gửi ở lượt quét kế tiếp. `EVERYONE` = mọi tài khoản đang hoạt động kể cả Admin khác, trừ người tạo đợt.
- **Hủy / thu hồi** (cùng 1 API `DELETE`):
  - `SCHEDULED` → `CANCELLED` (UPDATE có điều kiện, nếu worker vừa gửi xong thì chuyển sang nhánh thu hồi).
  - `SENT` → xóa mềm toàn bộ `NotificationLog` của đợt (ẩn khỏi hộp thư) + `RECALLED`.
- **Danh sách / chi tiết**: `recipientCount`, `readCount`, `readRate` (%), `targetUserCount`, người tạo, các mốc thời gian. Sắp theo ngày tạo mới nhất.
- **Thống kê**: trong `days` ngày (theo ngày Việt Nam) tính trên **mọi** thông báo (không chỉ đợt Admin): tổng gửi / đã đọc / tỷ lệ, theo `type`, theo ngày; số đợt đã gửi, số đợt đang hẹn giờ.

**FE hiện tại** (`NotificationManagement.jsx`, `CreateNotificationModal.jsx`, `api/admin/notificationApi.js`): tạo đợt (chọn đối tượng, tìm người nhận từ danh sách tài khoản, liên kết `referenceType` + nhập tay UUID, hẹn giờ theo UTC+7 → gửi `...:00+07:00` đúng múi giờ), bảng lịch sử, nút Hủy / Thu hồi theo trạng thái, xuất CSV, thống kê.

### 3.3 Happy case

| # | Tình huống | Kết quả |
|---|---|---|
| N1 | Gửi ngay tới `ALL` | 201 "Đã gửi thông báo tới N người", người dùng nhận realtime + push điện thoại |
| N2 | Gửi tới `USERS` 3 người | 201, `recipientCount = 3` |
| N3 | Hẹn giờ 20:00 tối nay | 201 "Đã hẹn gửi thông báo lúc 20:00 dd/MM/yyyy", tới giờ (trễ ≤ 60s) worker gửi, `status = SENT` |
| N4 | Hủy đợt hẹn giờ chưa tới giờ | 200 "Đã hủy đợt thông báo hẹn giờ.", `status = CANCELLED` |
| N5 | Thu hồi đợt đã gửi | 200 "Đã thu hồi thông báo khỏi hộp thư của N người.", `status = RECALLED` |
| N6 | Gắn liên kết `TOURNAMENT` + id giải | 201, bấm thông báo trên app mở màn giải |
| N7 | Xem thống kê 30 ngày | 200, có tỷ lệ đọc theo nhóm và theo ngày |
| N8 | Không có người nhận phù hợp (VD `OWNER` khi chưa có chủ sân) | 201 "Không có người nhận phù hợp, đợt thông báo được ghi nhận với 0 người nhận." |

### 3.4 Unhappy case

| # | Tình huống | Đã xử lý | Kết quả |
|---|---|---|---|
| N9 | Thiếu tiêu đề / nội dung, tiêu đề > 255, nội dung > 2000 | Có | 400 |
| N10 | `target` sai | Có | 400 "target chỉ nhận: ALL, EVERYONE, PLAYER, OWNER, USERS." |
| N11 | `USERS` mà không chọn ai / > 1000 người | Có | 400 |
| N12 | `USERS` có 1 người không tồn tại / bị khóa | Có | 400 "Một hoặc nhiều người nhận không tồn tại hoặc đã bị khóa." (từ chối **cả đợt**, không nói người nào) |
| N13 | `referenceType` sai / có type mà thiếu id (hoặc ngược lại) | Có | 400 |
| N14 | `scheduledAt` < hiện tại + 1 phút / > 30 ngày | Có | 400 |
| N15 | Hủy đợt hẹn giờ đúng lúc worker đang gửi | Có | UPDATE có điều kiện → chuyển sang thu hồi, không gửi trùng |
| N16 | Hủy / thu hồi lần 2, đợt không tồn tại | Có | 400 / 404 |
| N17 | `days` ngoài 1–90, `status` lọc sai | Có | 400 |
| N18 | Người nhận `USERS` bị khóa sau khi tạo, trước giờ gửi | Có | Bỏ qua người đó, `recipientCount < targetUserCount` |
| N19 | `referenceId` không tồn tại (FE cho nhập tay UUID) | **Chưa** | 201, người dùng bấm thông báo → app mở màn chi tiết bị 404 |
| N20 | Thu hồi đợt đã gửi | **Thiếu** | Không đẩy realtime → hộp thư / badge chưa đọc của người dùng đang mở app vẫn hiện thông báo tới khi tải lại. Push trên điện thoại không thu hồi được (giới hạn của FCM, chấp nhận) |
| N21 | App bấm "đã đọc" bằng id lấy từ sự kiện realtime / push của đợt Admin | **Lỗi tiềm ẩn** | Sự kiện đợt Admin gửi `id = broadcastId` (không phải id `NotificationLog` của từng người) → `PUT /notifications/{id}/read` trả 404. Thông báo thường thì gửi đúng id log |
| N22 | Muốn sửa nội dung đợt đang hẹn giờ | **Chưa** | Không có API sửa, phải hủy rồi tạo lại |
| N23 | Thống kê | **Hiệu năng** | Tải toàn bộ `(createdAt, isRead)` trong kỳ vào RAM để chia theo ngày; 90 ngày dữ liệu lớn sẽ chậm |
| N24 | Ai thu hồi / hủy | **Chưa** | Chỉ có `recalledAt`, không lưu người thu hồi, không `AuditLog` |
| N25 | Lịch sử đợt | **Thiếu lọc** | Chỉ lọc `status`; không tìm theo tiêu đề, `target`, khoảng ngày |

### 3.5 Đề xuất

- **TB-1 (nên sửa)**: Khi có `referenceType + referenceId`, kiểm tra đối tượng tồn tại (và chưa xóa) theo từng loại (`BOOKING, LFG_CARD, TEAM, TOURNAMENT, FACILITY, COMMUNITY_POST, ...`) → 400 "Không tìm thấy {đối tượng} để liên kết". Không đổi shape.
- **TB-2 (nên sửa)**: Sự kiện realtime / push của đợt Admin: thêm trường `broadcastId`, và `id` phải là **id log của chính người nhận** (SignalR gửi theo từng user; FCM `notificationId` = id log). Nếu ngại tốn, tối thiểu thêm trường `broadcastId` và ghi rõ "client phải tải lại danh sách, không dùng `id` để đánh dấu đọc". Thêm trường.
- **TB-3 (nên làm)**: Thu hồi xong gọi `UnreadCountChangedAsync` cho từng người nhận (hoặc 1 sự kiện mới `NotificationRecalled { broadcastId }`) để app xóa khỏi danh sách và cập nhật badge. Thêm sự kiện.
- **TB-4 (nhỏ)**: N12 trả kèm `data.invalidUserIds` để FE bỏ chọn đúng người. Thêm trường.
- **TB-5 (nhỏ)**: Thống kê chia theo ngày bằng GroupBy trên DB. Lưu `RecalledById` (cần migration) hoặc ghi `AuditLog` `BROADCAST_SEND / CANCEL / RECALL`.
- **TB-6 (tùy chọn)**: `PUT /admin/notifications/broadcasts/{id}` sửa đợt `SCHEDULED`; lọc `keyword`, `target`, `from/to` cho lịch sử.

---

## 4. Quản lý AI

### 4.1 Hiện trạng

- FE: menu `enabled: false`, nhãn "Sắp ra mắt", **chưa có màn**.
- BE: chỉ có API **người dùng** `api/v1/ai` (`AiAssistantController`, `[Authorize]`): chat, danh sách / tin nhắn / xóa cuộc trò chuyện, xác nhận đặt sân / mở kèo từ gợi ý AI. Giới hạn 5 tin / phút / người (`AiRateLimited` kèm `retryAfterSeconds`). Gọi Google Gemini, cấu hình trong appsettings (`Gemini:ApiKey`, `Gemini:Models`, timeout); câu trả lời được lọc link / email / SĐT.
- Dữ liệu sẵn có: `AiChatSession`, `AiPromptLog` (`Sender USER/BOT`, `Message`, `IntentExtracted`, `CreatedAt`).
- **Không có** API Admin nào cho AI (không thống kê, không xem log, không bật / tắt, không đổi model hay giới hạn).

### 4.2 Happy / Unhappy case

Không áp dụng (chưa có chức năng). Menu đang khóa nên người dùng Admin không vào được → không có lỗi.

### 4.3 Đề xuất (chỉ khi nhóm quyết định làm, không bắt buộc cho bản hiện tại)

- **AI-1**: `GET /admin/ai/statistics?days` — số cuộc trò chuyện, số câu hỏi, phân bố `IntentExtracted`, tỷ lệ chuyển thành đặt sân / mở kèo (đếm từ API xác nhận), số lần bị giới hạn / lỗi Gemini.
- **AI-2**: `GET /admin/ai/sessions?userId&from&to&page` + `GET /admin/ai/sessions/{id}/messages` — xem lại hội thoại để xử lý khiếu nại (lưu ý quyền riêng tư: chỉ Admin, có ghi `AuditLog`).
- **AI-3**: Đưa vào `SystemSettings`: bật / tắt trợ lý (`AiAssistantEnabled`), số tin / phút. API key và model **giữ ở appsettings**, không cho sửa qua giao diện.
- Nếu không làm trong kỳ này: **giữ nguyên menu "Sắp ra mắt"**, FE không cần làm gì.

---

## 5. Cài đặt hệ thống

> **Cập nhật 26/12/2026.** Mục này mô tả bản cũ (3 ô). Hiện Admin sửa **130 quy tắc** ở 11 nhóm qua `GET / PUT /api/v1/admin/system-settings` (`AdminSystemSettingController`), mỗi lần lưu ghi `AuditLogs` với giá trị cũ / mới. Chi tiết: `docs/FE_CAU_HINH_QUY_TAC_ADMIN.docx`. Các API riêng bên dưới vẫn chạy và sửa cùng giá trị.

### 5.1 API

| Ô trên FE | API | Key `SystemSettings` | Mặc định |
|---|---|---|---|
| Phí đặt sân (hoa hồng nền tảng) | `GET / PUT /admin/wallets/settings/commission` body `{ bookingFeePercent }` | `BookingFeePercent` | 5% (nếu DB trống thì lấy `Wallet:BookingFeePercent`) |
| Điểm Fair Play tối thiểu để nhận slot | `GET / PUT /admin/fair-play/settings` body `{ minClaimScore, checkInOpenBeforeMinutes? }` | `FairPlayMinClaimScore` | 30 |
| Mở check-in trước giờ chơi | cùng API trên | `CheckInOpenBeforeMinutes` | 30 phút (0–180) |
| Chạy đối soát thủ công | `POST /admin/wallets/settlements/run` | – | – |

Các cấu hình **không** chỉnh được trên giao diện (nằm trong appsettings / hằng số): hạn khiếu nại / giữ tiền đơn (`Wallet:BookingSettlementHoldHours`, mặc định 24h), cho phép Admin cộng tiền (`Wallet:AllowAdminCredit`), JWT, Cloudinary, Gemini, chu kỳ worker thông báo.

### 5.2 Đang xử lý như nào

- `PlatformSettings.SetAsync`: upsert theo `Key`, lưu `Value`, `UpdatedAt`, `UpdatedById`. Không lưu lịch sử giá trị cũ, không `AuditLog`.
- **Phí đặt sân**: PUT nhận 0–**50**. Áp dụng **lúc chuyển tiền cho chủ sân** (`BookingPayoutHelper.SyncOwnerAsync`): phí = (đã trả + bù voucher − đã hoàn) × % **hiện tại**. Giải đấu: `PlatformFee` tính lúc chốt giải theo % hiện tại.
- **Fair Play**: người có `FairPlayScore < minClaimScore` bị chặn tạo kèo / nhận suất LFG. Điểm tự hồi tối đa tới **40** (`RecoveryCap`). PUT **bắt buộc** `minClaimScore` (kiểu `decimal` không null → không gửi = 0 = tắt chặn); `checkInOpenBeforeMinutes` bỏ trống = giữ nguyên.
- **Check-in**: chủ sân quét QR được từ `giờ chơi − N phút` tới hết ca (dùng ở `BookingService`, `CheckInService`).
- **Đối soát thủ công**: hết hạn đơn chia tiền chưa góp đủ → hết hạn kèo LFG chưa đủ người → chuyển tiền các đơn đã qua hạn giữ. Trả `{ settledBookings, expiredSplitBookings, expiredLfgCards, holdHours }`. Worker vẫn tự chạy định kỳ; các bước đều có khóa / điều kiện nên chạy trùng không chuyển tiền 2 lần.

**FE hiện tại** (`Admin/Settings/SystemSettings.jsx`): 3 nhóm "Đặt sân & Thanh toán" (phí, min 0 max **100** bước 0.5), "Fair Play" (ngưỡng 0–100, check-in 0–180 bước 5), "Thao tác nhạy cảm" (chạy đối soát có hộp xác nhận, in các số trả về). Ô check-in lưu bằng cách GET lại `minClaimScore` rồi PUT cả 2 (`fairPlayApi.updateCheckInOpenBefore`).

### 5.3 Happy case

| # | Tình huống | Kết quả |
|---|---|---|
| S1 | Xem phí hiện tại | 200 `{ bookingFeePercent: 5, updatedAt }` |
| S2 | Đổi phí 5% → 8% | 200 "Đã đặt hoa hồng 8% (áp dụng cho các đơn chuyển tiền cho chủ sân từ bây giờ)" |
| S3 | Đặt ngưỡng Fair Play 20 | 200, người dưới 20 điểm bị chặn nhận suất LFG |
| S4 | Đặt mở check-in trước 15 phút | 200, chủ sân quét QR sớm hơn 15 phút bị từ chối |
| S5 | Chạy đối soát khi có đơn đến hạn | 200 "Đã chuyển tiền cho chủ sân của N đơn" |
| S6 | Chạy đối soát khi không có gì | 200 "Không có đơn nào đến hạn chuyển tiền" |

### 5.4 Unhappy case

| # | Tình huống | Đã xử lý | Kết quả |
|---|---|---|---|
| S7 | Phí < 0 hoặc > 50 | Có (BE) | 400 "% hoa hồng phải từ 0 đến 50" |
| S8 | FE cho nhập phí 51–100 | **Lệch FE/BE** | FE kiểm `max = 100`, gửi lên mới bị 400 |
| S9 | Ngưỡng Fair Play ngoài 0–100, check-in ngoài 0–180 | Có | 400 |
| S10 | PUT `/fair-play/settings` không gửi `minClaimScore` (VD chỉ đổi check-in) | **Bẫy** | `minClaimScore` mặc định 0 → **tắt chặn Fair Play** mà không báo. FE đang né bằng GET rồi PUT lại, nhưng 2 Admin sửa cùng lúc vẫn có thể ghi đè nhau |
| S11 | Đổi phí khi đã có đơn được chuyển tiền theo phí cũ, sau đó Admin hủy / hoàn một phần đơn đó (xử lý khiếu nại) | **Lỗi tiền** | `RefundAfterSettlementAsync` tính lại phí **toàn đơn** theo % mới. VD đơn 100k đã chuyển ở 5% (chủ sân nhận 95k), đổi phí thành 10%, hoàn 50% → chủ sân bị trừ 50k thay vì 47,5k (lệch 2,5k thu thêm từ phần đã chốt) |
| S12 | Câu chữ FE "Áp dụng cho các đơn đặt sân **mới**" | **Sai mô tả** | BE áp cho mọi đơn **chuyển tiền** từ lúc đổi, kể cả đơn đặt trước đó nhưng chưa tới hạn chuyển |
| S13 | Đặt ngưỡng Fair Play > 40 | **Lưu ý** | Điểm tự hồi tối đa 40 → người bị phạt xuống dưới ngưỡng sẽ **không bao giờ tự mở chặn**, chỉ lên điểm qua đánh giá tốt. Không cảnh báo |
| S14 | Đổi phí / ngưỡng | **Chưa** | Chủ sân / người chơi không được thông báo; không có lịch sử giá trị cũ, không `AuditLog` |
| S15 | XML controller Fair Play | **Sai chữ** | Ghi "mặc định 50" nhưng code mặc định 30 |
| S16 | Chạy đối soát | Có | Không cần lý do, không ghi ai bấm. Thấp |

### 5.5 Đề xuất

- **CD-1 (nên sửa)**: Hoàn tiền sau khi đã chuyển tiền (S11) dùng **% phí lúc chốt** của đơn: suy ra `rate = PlatformFee / gross trước khi hoàn` (đã có sẵn trên `Booking`, không cần migration), chỉ dùng % hiện tại khi đơn chưa chuyển tiền lần nào. Không đổi API.
- **CD-2 (nên sửa)**: `FairPlaySettingsRequest.MinClaimScore` đổi thành `decimal?`, null = giữ nguyên (giống `checkInOpenBeforeMinutes`). Không đổi shape, FE cũ vẫn chạy.
- **CD-3 (nhỏ)**: Ngưỡng Fair Play > 40 → vẫn cho lưu nhưng message cảnh báo "Cao hơn mức tự hồi 40, người bị phạt sẽ không tự mở chặn". Sửa XML "mặc định 50" → 30.
- **CD-4 (nên làm)**: Ghi `AuditLog` mỗi lần đổi cài đặt (key, giá trị cũ → mới, Admin) và khi chạy đối soát. Thêm `GET /admin/settings/history?key` (tùy chọn).
- **CD-5 (tùy chọn)**: Đổi phí → gửi thông báo `SYSTEM` cho mọi chủ sân ("Phí nền tảng đổi từ X% thành Y%, áp dụng cho đơn chuyển tiền từ ...").
- **CD-6 (tùy chọn)**: Gom thành `GET / PUT /admin/settings` trả mọi key (kèm `min / max / default / updatedAt / updatedBy`) để FE không phải ghép 2 controller. Giữ các API cũ để không vỡ FE.

---

## 6. Tổng hợp vấn đề và đề xuất sửa

| Mã | Menu | Vấn đề | Mức | Đổi API? | FE ảnh hưởng |
|---|---|---|---|---|---|
| DM-1 | Danh mục | Sửa môn trên FE xóa luật tính điểm, đặt lại thời lượng ca 120 phút | **Cao** | Đổi ý nghĩa null khi PUT (giữ nguyên) | Có – nên thêm ô cấu hình môn |
| CD-1 | Cài đặt | Đổi phí rồi hoàn đơn đã chốt → tính lại phí toàn đơn theo % mới | **Cao** (tiền) | Không | Không |
| CD-2 | Cài đặt | PUT Fair Play thiếu `minClaimScore` = tắt chặn | Trung bình | Không (nới request) | Tùy chọn – bỏ bước GET trước khi PUT |
| TB-1 | Thông báo | `referenceId` không kiểm tra tồn tại | Trung bình | Thêm 400 | Có – hiện lỗi / chọn đối tượng thay vì nhập UUID |
| TB-2 | Thông báo | Sự kiện realtime / push đợt Admin mang `broadcastId` thay vì id thông báo | Trung bình | Thêm / đổi giá trị trường | Có – app người dùng |
| TB-3 | Thông báo | Thu hồi không cập nhật realtime | Trung bình | Thêm sự kiện | Có – app người dùng |
| DM-2 | Danh mục | Đổi luật tính điểm khi giải đang đá | Trung bình | Thêm 400 | Có – hiện lỗi |
| S8 | Cài đặt | FE cho phí tới 100%, BE chỉ 50% | Thấp | Không | Có – sửa `max` |
| S12 | Cài đặt | Câu chữ "đơn mới" sai | Thấp | Không | Có – sửa chữ |
| CD-3 | Cài đặt | Ngưỡng Fair Play > 40 không cảnh báo, XML sai | Thấp | Đổi message | Tùy chọn |
| CD-4, DM-5, TB-5 | Chung | Không `AuditLog` cho danh mục / thông báo / cài đặt | Thấp | Không | Không |
| DM-3, DM-4 | Danh mục | XML sai, xóa tiện ích không transaction, thiếu unique index | Thấp | Không | Không |
| TB-4, TB-6 | Thông báo | Không nói người nhận nào lỗi, không sửa đợt hẹn giờ, thiếu bộ lọc | Thấp | Thêm trường / API | Tùy chọn |
| CD-5, CD-6 | Cài đặt | Báo chủ sân khi đổi phí, gom API cài đặt | Tùy chọn | Thêm API | Tùy chọn |
| AI-1 → AI-3 | AI | Chưa có chức năng Admin | Tùy chọn | API mới | Có nếu làm |
| M19, M20 | Danh mục | Team size ở môn không dùng; xóa môn khi còn đội / Elo | Đã chốt | – | Không |

Không phát hiện lỗi phân quyền (mọi API Admin đều `Roles = "Admin"`; API AI là của người dùng). Gửi thông báo và hủy / thu hồi có điều kiện trạng thái nên không gửi trùng.

### Trạng thái sau khi sửa (27/11/2026)

| Mã | Trạng thái | Ghi chú |
|---|---|---|
| DM-1 | **Đã sửa** | `PUT sports/{id}`: `scoringRule / defaultSlotMinutes / minTeamSize / maxTeamSize` không gửi = giữ nguyên; `scoringRule = "AUTO"` hoặc `""` = tự nhận theo tên. Thêm trường `scoringRuleAuto` |
| DM-2 | **Đã sửa** | Luật **đang áp dụng** đổi (do đổi luật hoặc đổi tên khi đang tự nhận) mà môn còn giải `IN_PROGRESS` → 400 |
| DM-3 | **Đã sửa** | Sửa XML (bỏ trống = 120); đổi thời lượng ca → message nhắc ca cũ giữ nguyên |
| DM-4 | **Đã sửa một phần** | Xóa tiện ích chạy trong transaction. Unique index tên **chưa làm** (cần migration, rủi ro thấp) |
| DM-5 | **Đã sửa** | AuditLog `CREATE/UPDATE/DELETE/RESTORE_SPORT`, `..._AMENITY`, `MERGE_COURT_SLOTS` |
| M20 | **Đã sửa** | Ẩn môn đã xóa khỏi môn yêu thích (`UserProfileService`) |
| CD-1 | **Đã sửa ở đợt Tài chính** (commit `dff4e09`) | `Booking.PlatformFeePercent` chốt % lúc chuyển tiền; đổi phí có AuditLog |
| CD-2 | **Đã sửa** | `minClaimScore` không gửi = giữ nguyên; body rỗng → 400 |
| CD-3 | **Đã sửa** | Ngưỡng > 40 → 200 kèm cảnh báo; sửa XML mặc định 30 |
| CD-4 | **Đã sửa** | AuditLog `UPDATE_FAIR_PLAY_SETTINGS` (cũ / mới), `RUN_SETTLEMENT`. API xem lịch sử **chưa làm** (tùy chọn) |
| CD-5, CD-6 | Chưa làm | Tùy chọn (báo chủ sân khi đổi phí, gom API cài đặt) |
| TB-1 | **Đã sửa** | Kiểm tra đối tượng liên kết tồn tại cho cả 10 loại |
| TB-2 | **Đã sửa** | SignalR / FCM gửi id thông báo của từng người + `broadcastId`; `GET /notifications` có `broadcastId` |
| TB-3 | **Đã sửa** | Thu hồi → sự kiện `notificationRemoved { id, broadcastId, unreadCount }` + `unreadCountChanged` |
| TB-4 | **Đã sửa** | `errorCode = BROADCAST_INVALID_USERS`, `errorDetail.invalidUserIds` |
| TB-5 | **Đã sửa** | Thống kê theo ngày đếm trên DB; AuditLog `SEND / UPDATE / CANCEL / RECALL_BROADCAST` (thay cho cột `RecalledById`, không cần migration) |
| TB-6 | **Đã sửa** | `PUT /admin/notifications/broadcasts/{id}` (khóa dòng `FOR UPDATE`); lọc `keyword`, `target`, `fromDate`, `toDate` |
| AI-1 → AI-3 | Chưa làm | Tùy chọn, giữ menu "Sắp ra mắt" |
| S8, S12 | Việc của FE | Xem `docs/FE_HE_THONG_ADMIN.md` mục 2.1 |

Thứ tự đề xuất làm BE: DM-1 → CD-1 → CD-2 → TB-1 → TB-2 + TB-3 → DM-2 → phần còn lại. Mỗi mục kèm test trong `SEP490_SPORTNEXUS.Tests` (đặt tên `AdminSystemFixTests.cs`). Không cần migration (trừ phần tùy chọn của DM-4, TB-5).

---

## 7. Ảnh hưởng FE và việc FE cần làm sau khi BE sửa

### 7.1 Bắt buộc khi BE làm

| Đề xuất BE | FE cần làm |
|---|---|
| **DM-1** | Không làm gì thì FE hết lỗi (null = giữ nguyên). **Nên** thêm vào form môn: "Luật tính điểm" (select 9 giá trị + "Tự nhận theo tên" = gửi `""`), "Thời lượng ca mặc định" (15–480 phút), và hiển thị `scoringRule / scoringMode / defaultSlotMinutes` ở bảng. Đọc các trường đã có trong `AdminSportCategoryResponse` (`masterDataApi.js` hiện bỏ qua). |
| **DM-2** | Form sửa môn: nhận 400 khi đổi luật → hiện `message`. Có thể làm mờ ô luật khi môn có giải đang diễn ra. |
| **TB-1** | Form tạo thông báo: nhận 400 "Không tìm thấy ..." → hiện ngay dưới ô "ID đối tượng liên kết". Nên thay ô nhập UUID bằng ô tìm chọn (giải / cơ sở / bài viết). |
| **TB-2** | App người dùng (web + mobile): khi nhận `NotificationReceived` hoặc push có `type = SYSTEM` và có `broadcastId`, **không** dùng `id` để gọi `PUT /notifications/{id}/read`; tải lại `GET /notifications` + `unread-count`. Nếu BE đẩy đúng id log cho từng người thì không cần đổi. |
| **TB-3** | App người dùng: lắng nghe sự kiện thu hồi (hoặc `UnreadCountChanged`) → xóa thông báo khỏi danh sách đang hiển thị, cập nhật badge. |

### 7.2 Nên làm (không phụ thuộc BE, hoặc BE chỉ thêm trường)

| Mục | FE nên làm |
|---|---|
| **S8** | `SystemSettings.jsx` ô phí đặt sân: `max={50}` cho khớp BE. |
| **S12** | Đổi câu "Áp dụng cho các đơn đặt sân mới" → "Áp dụng cho các đơn được chuyển tiền cho chủ sân từ thời điểm lưu (kể cả đơn đã đặt trước đó)". |
| **CD-2** | Sau khi BE làm: `updateCheckInOpenBefore` chỉ gửi `{ checkInOpenBeforeMinutes }`, bỏ bước GET trước. |
| **CD-3** | Ô ngưỡng Fair Play: cảnh báo vàng khi giá trị > 40. |
| **TB-4** | Nhận `data.invalidUserIds` → bỏ chọn / đánh dấu đỏ các người đó. Ngay bây giờ: danh sách chọn người nhận chỉ nên hiện tài khoản đang hoạt động (`isActive`), để tránh 400 cả đợt. |
| **TB-6** | Nút "Sửa" cho đợt `SCHEDULED`; bộ lọc tiêu đề / đối tượng / ngày. |
| **AI** | Giữ menu "Sắp ra mắt" tới khi BE có AI-1 / AI-2. |

### 7.3 Ghi chú FE cho hiện trạng (không phụ thuộc BE sửa)

- **Hẹn giờ**: FE đang gửi `scheduledAt` dạng `yyyy-MM-ddTHH:mm:00+07:00` — **đúng**, giữ nguyên (không gửi chuỗi không có múi giờ).
- **Hủy và thu hồi** dùng chung `DELETE /broadcasts/{id}`; FE đang chọn nhãn theo `status` (`SCHEDULED` → "Hủy", `SENT` → "Thu hồi") — đúng. Sau khi gọi, luôn tải lại dòng đó vì đợt hẹn giờ có thể vừa được gửi và bị **thu hồi** thay vì hủy.
- **Thống kê thông báo** tính mọi loại thông báo (đặt sân, ví, ...) chứ không chỉ đợt Admin gửi; ghi nhãn cho rõ.
- **Gộp ca theo môn**: chỉ gộp ca trống ngắn → dài, chạy lại an toàn. Nên hiện hộp xác nhận và `message` BE trả về.
- **Xóa môn**: FE đã chặn sớm khi `courtCount > 0`; trường hợp còn giải chưa kết thúc thì dựa vào 400 của BE.
- **Chạy đối soát**: hiện các trường `settledBookings`, `expiredSplitBookings`, `expiredLfgCards`, `holdHours` bằng nhãn tiếng Việt thay vì in tên khóa.

### 7.4 Checklist FE (sau khi BE sửa)

- [ ] Form môn: thêm Luật tính điểm + Thời lượng ca, hiện các trường này ở bảng (DM-1)
- [ ] Form môn: hiện 400 khi đổi luật lúc có giải đang đá (DM-2)
- [ ] Form thông báo: xử lý 400 liên kết không tồn tại, thay ô UUID bằng ô tìm chọn (TB-1)
- [ ] App người dùng: không đánh dấu đọc bằng `broadcastId`, xử lý sự kiện thu hồi (TB-2, TB-3)
- [ ] Cài đặt: `max = 50` cho phí, sửa câu mô tả (S8, S12)
- [ ] (Tùy chọn) CD-2, CD-3, TB-4, TB-6, AI

### 7.5 Kiểm thử nhanh trên FE (sau khi BE sửa)

1. Môn "Bóng chuyền" (90 phút, luật `VOLLEYBALL`) → sửa mô tả → GET lại vẫn 90 phút, luật `VOLLEYBALL`.
2. Môn có giải `IN_PROGRESS` → đổi luật → 400; đổi tên / mô tả → 200.
3. Tạo thông báo liên kết `TOURNAMENT` với UUID ngẫu nhiên → 400; với id giải thật → 201, bấm trên app mở đúng giải.
4. Gửi thông báo `USERS` cho chính tài khoản test → app nhận realtime → bấm vào → được đánh dấu đã đọc (không 404).
5. Thu hồi đợt vừa gửi → app đang mở tự mất thông báo, badge giảm.
6. Đơn 100k đã chuyển tiền ở phí 5% → đổi phí 10% → Admin hủy đơn hoàn 50% → ví chủ sân bị trừ 47.500 (không phải 50.000).
7. Chỉ đổi "Mở check-in trước giờ chơi" → ngưỡng Fair Play giữ nguyên.
