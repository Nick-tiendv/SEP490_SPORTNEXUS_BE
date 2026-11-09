# Lưu ý cho FE – thay đổi BE sau Review 2

Nhánh BE: `feature/review2-changes`. Chi tiết nghiệp vụ: `docs/SYSTEM_OVERVIEW.md` (mục 12, 21, 22).
Ký hiệu: **[BREAKING]** = code FE hiện tại sẽ lỗi / sai nếu không sửa.

---

## 0. Mã lỗi (`errorCode`) và tài khoản / đội cũ

Mọi phản hồi có thêm `errorCode` (string, null khi không có) và `errorDetail` (object, null khi không có). FE xử lý theo `errorCode`, **không so chuỗi `message`**.

| `errorCode` | HTTP | Khi nào | `errorDetail` | FE làm gì |
|---|---|---|---|---|
| `ONBOARDING_REQUIRED` | 403 | Chưa làm khảo sát người chơi mà tạo / nhận kèo, đăng ký giải, làm khảo sát toàn diện | null | Mở màn khảo sát người chơi (mục 1.1) |
| `RATING_REQUIRED` | 403 | Chưa có Elo môn (chưa làm khảo sát toàn diện) khi tạo đội, nhận lời mời vào đội, đăng ký giải | `{ sportCategoryId, missingUserIds[] }` | `missingUserIds` có chính mình → mở khảo sát toàn diện môn `sportCategoryId` (mục 1.2); chỉ có người khác → báo đội trưởng thành viên nào chưa làm |
| `TEAM_SPORT_REQUIRED` | 400 | Đội cũ chưa khai môn đăng ký giải | `{ teamId }` | Đội trưởng mở form sửa đội để chọn môn (mục 2) |

Tài khoản / đội có từ trước Review 2:
- **Khảo sát người chơi**: bị bắt làm ngay khi đăng nhập (`NeedsOnboarding = true`).
- **Khảo sát toàn diện theo môn**: không bắt lúc đăng nhập. FE nên chủ động gọi `GET /api/v1/ratings/assessments/me` ở màn tạo đội / đội / đăng ký giải; môn chưa có khảo sát thì hiện nút "Làm khảo sát để có Elo môn này". Nếu người dùng vẫn bấm thì bắt `RATING_REQUIRED`.
- **Đội chưa khai môn** (`sportCategoryId = null`): ở trang đội, nếu người xem là đội trưởng thì hiện "Đội chưa khai môn, cập nhật ngay". Khai môn xong, BE tự tính Elo đội.

---

## 1. Đăng nhập và khảo sát

### 1.1 Khảo sát người chơi (lần đăng nhập đầu) – **[BREAKING]**
- `LoginResponse.NeedsOnboarding = true` → FE chuyển sang màn khảo sát trước khi vào app.
- `GET /api/auth/me/onboarding`, `PUT /api/auth/me/onboarding` (chỉ Player). Body PUT (thay toàn bộ):
  - `gender`: `MALE | FEMALE` (không bắt buộc)
  - `sports[]` (1–10): `{ sportCategoryId, skillLevel: BEGINNER|INTERMEDIATE|ADVANCED|PROFESSIONAL, preferredFormats?: ["SINGLES","DOUBLES"] hoặc ["5","7"] }`
  - `availability[]` (1–28): `{ dayOfWeek: 0 (CN)..6 (T7), startTime: "HH:mm", endTime: "HH:mm" }`
  - `latitude`, `longitude` (cùng có hoặc cùng trống), `radiusKm` (1–50), `maxPricePerHour`
  - `goal`: `EXCHANGE | TRAINING | COMPETITION`, `frequency`: `RARELY | WEEKLY_1_2 | WEEKLY_3_PLUS`
- Chưa làm khảo sát mà tạo / nhận kèo LFG hoặc đăng ký giải → **403**, `errorCode = ONBOARDING_REQUIRED`; FE dẫn người dùng sang màn khảo sát.
- Người chơi cũ cũng phải làm một lần.

### 1.2 Khảo sát toàn diện theo môn (Elo khởi đầu) – **[BREAKING]**
- Chưa làm khảo sát toàn diện của môn đó thì **không tạo / vào đội, không đăng ký giải** môn đó (403, `errorCode = RATING_REQUIRED`, `errorDetail.sportCategoryId`). FE bắt lỗi này và mở màn khảo sát của đúng môn.
- `GET /api/v1/ratings/assessments/questions/{sportId}` → `questions[]` (`code`, `question`, `type`: `SINGLE_CHOICE` | `SCALE_1_5`, `options[]`), `current` (khảo sát gần nhất, có thể null), `blockedReason` (khác null = không làm lại được, hiện lý do và khóa nút gửi).
- `POST /api/v1/ratings/assessments/{sportId}`:
  ```json
  {
    "answers": { "YEARS": "1_3Y", "FREQUENCY": "TWO_THREE", "SESSION": "1_2H", "CONTEXT": "CLUB", "COACHING": "NONE",
                 "TOURNAMENT_LEVEL": "LOCAL", "BEST_RESULT": "PARTICIPATED", "RECENT_TOURNAMENTS": "ONE_TWO", "SELF_LEVEL": "INTERMEDIATE" },
    "techniques": { "TECH_1": 3, "TECH_2": 4, "TECH_3": 3, "TECH_4": 2, "TECH_5": 3 },
    "evidenceUrls": ["https://..."]
  }
  ```
  - Lấy mã câu / giá trị từ API câu hỏi, không hard-code.
  - `evidenceUrls` (tối đa 5 ảnh thành tích): cần có để được Elo khởi đầu trên 1400. Upload ảnh như ảnh thường, gửi link.
  - Kết quả: `assignedRating`, `computedRating`, `skillLevel`, `flags[]` (câu trả lời mâu thuẫn), `evidenceStatus` (`NONE | PENDING | APPROVED | REJECTED`). Hiện `message` cho người dùng.
- `GET /api/v1/ratings/assessments/me`: khảo sát gần nhất mỗi môn.
- Làm lại sau 90 ngày; không làm lại khi đã có trận giải tính Elo / đang chờ duyệt bằng chứng / bị khóa (`blockedReason`).

## 2. Elo, xếp hạng, đánh giá trình độ

### 2.1 Elo – **[BREAKING]**
- `GET /api/v1/ratings/me`: Elo cá nhân (`ratingType = PERSONAL`) theo môn + Elo các đội của tôi (`TEAM`). Mỗi dòng có `rating`, `ratedMatches`, `rank` (Đồng / Bạc / Vàng / Bạch kim / Kim cương), `isProvisional`.
- `GET /api/v1/ratings/leaderboard?sportCategoryId=&ratingType=PERSONAL|TEAM&page=&pageSize=`. **Không còn `SINGLES` / `DOUBLES`** (gửi lên → 400).
- Elo sau trận giải **hiện ra muộn 15–20 phút** (chờ hết hạn khiếu nại, có khiếu nại thì chờ Admin xử lý). Đừng hiển thị "Elo +x" ngay sau khi nhập tỉ số.

### 2.2 Đánh giá trình độ sau trận (mới)
- `POST /api/v1/ratings/feedback` `{ revieweeId, contextId, verdict: LOWER | ACCURATE | HIGHER }`.
  - `contextId`: id kèo LFG, đơn sân (cùng check-in) hoặc trận giải (đã có kết quả). Trong 72 giờ sau trận.
  - Gợi ý đặt cạnh màn chấm Fair Play: "Trình độ thật của người này so với Elo: thấp hơn / đúng / cao hơn".
  - 403 nếu Fair Play người đánh giá < 50; 409 nếu đã đánh giá.

### 2.3 Admin – Elo (mới)
- `GET /api/v1/admin/ratings/assessments?evidenceStatus=PENDING` → duyệt `POST .../assessments/{id}/review` `{ approve, note }`.
- `GET /api/v1/admin/ratings/flagged` → `POST /api/v1/admin/ratings/{ratingId}/clear-flag` `{ note }` hoặc `POST .../{ratingId}/penalize` `{ newRating?, reason, reportId? }`.
- Báo cáo người dùng có thêm lý do `SKILL_MISREPRESENTATION` (lấy từ API danh sách lý do).

## 3. Đội (Team) – **[BREAKING]**
- Tạo đội: `sportCategoryId` **bắt buộc**; `skillLevel` **bỏ** (gửi lên bị bỏ qua). Trình độ / Elo đội = trung bình Elo cá nhân thành viên, tính lại khi đổi thành viên.
- `TeamResponse` có `sportCategoryId`, `sportName`, `skillLevel` (hiển thị, do hệ thống tính).
- Người tạo / người nhận lời mời chưa có Elo môn của đội → 403 (mở khảo sát toàn diện).
- Đội đang có giải chưa kết thúc: không nhận thêm thành viên, không rời / xóa thành viên (400).
- Đội chỉ đăng ký giải đúng môn. Bóng đá / bóng rổ chỉ đấu theo đội; đôi môn vợt = đội đúng 2 người; đánh đơn đăng ký cá nhân.
- Lịch sử giải của đội giờ trả 1 dòng / bảng đấu (trước bị lặp theo thành viên).

## 4. Giải đấu

### 4.1 Tạo giải / Ban tổ chức – **[BREAKING]**
- Người chơi cũng tạo giải được (`[Authorize(Roles = "Owner,Player")]`): giải của người chơi ở trạng thái **chờ Admin duyệt**. Response có `organizerId`, `organizerName`, `approvalStatus` (`APPROVED | PENDING | REJECTED`), `approvalNote`. Giải PENDING / REJECTED không hiện công khai, không nhận đăng ký.
- Các API quản lý giải (sửa, sinh nhánh, nhập tỉ số, hủy...) giờ cho **Owner, Player, Admin**; quyền theo Ban tổ chức. FE hiện nút quản lý khi `organizerId == userId`.
- Admin: `PATCH /api/v1/admin/tournaments/{id}/approve`, `PATCH .../{id}/reject` (bắt buộc lý do).
- Body tạo giải thêm: `tier` (`AMATEUR` mặc định | `SEMI_PRO` | `PRO`), `purpose` (`EXCHANGE` | `COMMERCIAL` | `DEVELOPMENT` – phải từ SEMI_PRO), `minRating`, `maxRating`, `minRatedMatches` (ghi đè mặc định 1200/3 trận, 1500/10 trận), bảng đấu thêm `minParticipants`.
- **Không còn quỹ thưởng giữ trong ví**: giải thưởng chỉ để hiển thị, BTC trao ngoài hệ thống. Bỏ UI "nạp quỹ thưởng". Lệ phí về ví Ban tổ chức khi bảng đấu kết thúc.

### 4.2 Thể thức, lịch, nhân sự
- `POST /api/v1/tournaments/{id}/generate-bracket?format=KNOCKOUT|ROUND_ROBIN|GROUP_KNOCKOUT` (trống = tự chọn). Loại trực tiếp có miễn đấu (bye).
- `GET /api/v1/tournaments/{id}/standings` (mới): `group`, `rows[]` gồm `rank, participantId, name, played, won, drawn, lost, points, diff, scored`.
- Trận có `stage` (`GROUP` | `KNOCKOUT`), `groupName`.
- Nhân sự: `POST /api/v1/tournaments/{id}/staff` `{ fullName, phone, role: REFEREE|SCORER|OTHER, accountId?, note? }`, `GET`, `DELETE .../staff/{staffId}`. Người có `accountId` nhập được tỉ số.
- `PUT /api/v1/matches/{matchId}/officials` `{ staffIds[] }`: phân trọng tài cho trận.
- `POST /api/v1/tournaments/{id}/auto-schedule`: tự xếp ca + đề xuất trọng tài.
- Thiếu người khi hết hạn đăng ký: BTC nhận thông báo, chọn trong 24 giờ `POST /api/v1/tournaments/{id}/registration-decision` `{ decision: CANCEL|EXTEND|CONTINUE, newDeadline?, reason? }`.

### 4.3 Nhập tỉ số (`PUT /api/v1/matches/{matchId}/score`) – **[BREAKING]**
- Body thêm `resultType`: `NORMAL` (mặc định) | `WALKOVER` (không ra sân, chỉ cần `winnerId`) | `RETIRED` (bỏ cuộc, tỉ số dở dang + `winnerId`).
- **Hòa**: chỉ vòng bảng / vòng tròn **bóng đá**, nhập tỉ số bằng nhau và không gửi luân lưu. Trận trả về `resultType = "DRAW"`, **`winnerId = null`**. FE phải xử lý `winnerId` null (không hiện "người thắng", hiện "Hòa"). Loại trực tiếp hòa vẫn phải nhập `tiebreakP1/P2`.
- Response có thêm `resultType`; `winnerName` có thể null.

### 4.4 Check-in, khiếu nại kết quả
- Check-in vé giải chỉ từ **45 phút trước giờ trận**. Quá giờ 15 phút mà chỉ 1 bên có mặt: hệ thống xử thua bên vắng.
- Khiếu nại kết quả trận: tạo báo cáo `targetType = MATCH`, `targetObjectId = matchId`, trong 15 phút sau khi có kết quả (lý do `WRONG_MATCH_RESULT`, `MATCH_MISCONDUCT`).
- Đăng ký giải cần: đã làm khảo sát người chơi, có Elo môn đó (cả đội), đủ điều kiện Elo của cấp giải (lỗi 400 nêu Elo hiện tại).

## 5. Đặt sân, ví, LFG

- **[BREAKING] Rút tiền chỉ cho chủ sân** (`WithdrawalController` = Owner). Ẩn chức năng rút / tài khoản ngân hàng với người chơi.
- Tiền đơn sân chuyển cho chủ sân **sau khi hết ca 24 giờ** (hạn khiếu nại) – sửa text "tiền về ví" ở màn chủ sân.
- Đơn có `isNoShow` (hết ca không ai check-in).
- Đặt sân thành công có email vé.
- LFG:
  - Tiền suất kèo **không chuyển cho chủ kèo** nữa; sửa text / lịch sử ví nếu đang ghi "nhận tiền từ người chơi".
  - `skillLevelTag` của kèo chỉ nhận `BEGINNER | INTERMEDIATE | ADVANCED | PROFESSIONAL` (400 nếu khác) – đổi ô nhập tự do thành dropdown.
  - Mới: `GET /api/v1/lfgs/recommended` → `[{ card, score (0–100), reasons[] }]` cho trang "Kèo phù hợp với bạn".
  - Tạo kèo chỉ báo cho tối đa 20 người phù hợp (không còn thông báo toàn hệ thống).
- Gợi ý trang chủ: `GET /api/v1/recommendations/courts`, `GET /api/v1/recommendations/tournaments`.

## 6. Check-in QR
- Quét thành công trả thêm `ticketType`, `userId`, `fullName`, `avatarUrl` → màn quét hiện **ảnh + tên** để chủ sân / trọng tài đối chiếu đúng người. Vẫn dùng mã tĩnh như cũ.

## 7. Trợ lý AI
- Tin của BOT có thêm `tournaments[]` (ý định `SEARCH_TOURNAMENT`) và `intent.slotsNeeded`.
- `POST /api/v1/ai/messages/{messageId}/book` `{ courtSlotId }`: nút "Đặt ca này" trên gợi ý sân.
- Mới – ý định `CREATE_LFG`: tin BOT có `facilities[]` (ca mở kèo được). Nút "Mở kèo ở ca này" → `POST /api/v1/ai/messages/{messageId}/lfg` `{ courtSlotId, slotsNeeded?, skillLevelTag?, description? }`. Nếu `intent.slotsNeeded` null thì FE hỏi số người trước khi gửi (không gửi → 400).

## 8. eKYC chủ sân (Admin)
- Ảnh giấy tờ trong chi tiết hồ sơ là **link có hạn 10 phút**: không lưu / cache link, mở chi tiết lại để lấy link mới. Số CCCD vẫn hiển thị như cũ.

## 9. Shop tại cơ sở (mới)
- `GET /api/v1/shop/facilities/{facilityId}/products?includeInactive=` (chủ sân xem cả sản phẩm ẩn).
- Chủ sân: `POST /api/v1/shop/facilities/{facilityId}/products`, `PUT /products/{id}`, `DELETE /products/{id}`, `GET /facilities/{facilityId}/orders?status=`, `PATCH /orders/{id}/status` `{ status: READY | PICKED_UP | CANCELLED }`.
- Người chơi: `POST /api/v1/shop/orders` `{ productId, quantity (1–50), note? }`, `GET /orders/me`, `POST /orders/{id}/cancel` (chỉ khi `PENDING`).
- Trả tiền tại quầy, **không qua ví**.
