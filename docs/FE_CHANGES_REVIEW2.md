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

## 10. Sửa theo đợt test 10/11 (chi tiết lỗi: `docs/BAO_CAO_LOI_TEST_2026-11-10.xlsx`)

### 10.1 Đặt sân – **[BREAKING]**
- **1 ca = 2 tiếng**: các môn đổi thời lượng ca mặc định 60 → **120 phút**; ca trống sắp tới được gộp 2 ca 60 phút thành 1 ca 120 phút (giá = tổng). **FE bỏ hàm gộp ca (`buildTwoHourSlots`)**, hiển thị đúng ca BE trả về.
- Một lần đặt được **nhiều sân con và nhiều ca**, nhưng **cùng 1 cơ sở và cùng 1 môn** (khác môn → 400 "Một lần đặt chỉ gồm các sân cùng môn..."). Đổi sang sân con khác môn thì xóa các ca đã chọn.
- Gửi `courtSlotIds` (ca rời nhau / nhiều sân) thì **`numberOfSlots = 1`**. Hiện FE gửi `numberOfSlots = 2` → BE đặt thêm ca liền sau mỗi ca (đặt dư, trừ dư tiền).
- Không tự chọn sẵn sân / ca khi mở trang; tải lại danh sách ca định kỳ để thấy ca vừa bị đặt.

### 10.2 Kèo LFG
- **Kèo nhiều ca**: `POST /api/v1/lfgs` thêm `numberOfSlots` (1–6, mặc định 1): chủ kèo đặt `numberOfSlots` ca liên tiếp từ `courtSlotId` (cùng sân), hệ thống gộp thành 1 ca dài (vd 2 ca x 2 tiếng = 4 tiếng). Người nhận suất chơi cả buổi; **giá mỗi người = tổng tiền sân / tổng số người**, lấy `pricePerPerson` từ BE (không tự tính, không cho nhập).
- **Hủy kèo**: chủ kèo **tự hủy được tới trước giờ chơi 24 giờ**, không cần bỏ phiếu (`POST /lfgs/{id}/cancel`, hoàn 100% mọi người, chủ kèo −10 Fair Play). Trong 24 giờ cuối mới dùng yêu cầu hủy + bỏ phiếu (`POST /lfgs/{id}/cancel-requests`). Mốc này có trong thẻ kèo: `hostCancelUntil`.
- Kèo đã tham gia: `GET /api/v1/lfgs/joined?status=&sort=play_time|joined|created`, mỗi kèo có thêm `myJoinedAt`.
- Lý do hủy: dropdown từ `GET /api/v1/lfgs/cancel-reasons`. Kèo `CANCELLED` / mình đã `LEFT`: làm mờ thẻ, hiện `cancelReason`, khóa nút.
- Ô chọn phe A/B khi nhận suất chỉ hiện khi kèo có `sideSize`. Bộ lọc "Đôi Nam Nữ / Đôi Nam / Đôi Nữ" không có ở BE: bỏ hoặc chờ BE thêm.

### 10.3 Giải đấu – **[BREAKING]**
- **Giải nội bộ**: `purpose = "INTERNAL"` khi tạo giải. Không hiện ở danh sách / tìm kiếm / gợi ý công khai; người chơi **chỉ vào được qua lời mời**; Ban tổ chức **được tự thi đấu** (bấm tham gia như thường).
- **Giải giao lưu / thương mại / phát triển**: người chơi tự đăng ký; Ban tổ chức **không** tự đăng ký (400) và **không mời / thêm** người (400).
- `POST /api/v1/tournaments/{childId}/participants` **không còn thêm thẳng**: giờ là gửi lời mời (giống endpoint mới bên dưới), trả **201**.
- Lời mời (giải nội bộ):
  - Ban tổ chức: `POST /api/v1/tournaments/{childId}/invitations` `{ userId | phone | teamId, message? }` (bảng đội mời bằng `teamId`, đội trưởng nhận lời mời); `GET /api/v1/tournaments/{childId}/invitations`; thu hồi `DELETE /api/v1/tournaments/invitations/{invitationId}`.
  - Người được mời: `GET /api/v1/tournaments/my-invitations?status=PENDING|ACCEPTED|DECLINED|CANCELLED`; `POST /api/v1/tournaments/invitations/{invitationId}/respond` `{ accept: true|false }`. Chấp nhận = đăng ký thật (khảo sát, Elo, số người tối đa, **giữ lệ phí trong ví**); lỗi (vd thiếu tiền) thì lời mời vẫn chờ để thử lại.
- **Admin chỉ theo dõi giải**: Admin bị 403 ở các thao tác bốc thăm, sinh nhánh, xếp lịch, xếp sân, nhập tỉ số, trọng tài, nhân sự, thêm / xóa người, điểm danh, sửa / xóa giải, giữ sân. Admin vẫn duyệt / từ chối, khóa / mở khóa, hủy giải (`/api/v1/admin/tournaments/...`). **Trang quản lý giải (bốc thăm, sinh nhánh, xếp lịch) chuyển sang trang của Ban tổ chức.**
- Chủ sân xem giải người khác tổ chức tại cơ sở mình: `GET /api/v1/tournaments/my-tournaments?scope=facility` (mỗi giải có `organizerId`, `organizerName`, `isOrganizer`). Admin duyệt giải → chủ sân nhận thông báo kèm tên giải, cơ sở, thời gian để giữ sân (`POST /tournaments/{id}/court-blocks`).
- Sửa lệ phí: `PUT /api/v1/tournaments/{childId}` `{ entryFee }` với **id bảng đấu con**, chỉ khi bảng còn mở và chưa có ai đăng ký.

### 10.4 Khảo sát toàn diện, Elo
- Lịch sử khảo sát của tôi: `GET /api/v1/ratings/assessments/me/history?sportCategoryId=`; mỗi lần có `formVersion`.
- Admin:
  - `GET /api/v1/admin/ratings/assessments?evidenceStatus=ALL|NONE|PENDING|APPROVED|REJECTED&userId=&sportCategoryId=` (**mặc định vẫn là PENDING** → trang Admin thêm lựa chọn "Tất cả").
  - `GET /api/v1/admin/ratings/users/{userId}`: khảo sát người chơi (thói quen, lịch rảnh, vị trí), Elo cá nhân / đội, mọi lần khảo sát toàn diện.
  - **Quản lý câu hỏi khảo sát**: `GET /api/v1/admin/ratings/questions?scoringRule=COMMON|BADMINTON|...|GENERIC` (trả `formVersion`), `POST /questions`, `PUT /questions/{id}`, `DELETE /questions/{id}`. Body: `{ code, text, type: SINGLE_CHOICE|SCALE_1_5, scoringRule (bỏ trống = câu chung), maxPoints (SCALE_1_5), orderIndex, isActive, options: [{ value, label, points }] (SINGLE_CHOICE) }`. Tổng điểm quy về 0–100 → Elo = 1000 + điểm × 6. Người đã làm giữ nguyên Elo.
- Màn khảo sát đọc câu hỏi từ `GET /ratings/assessments/questions/{sportId}` (không hardcode): câu `SINGLE_CHOICE` gửi trong `answers`, câu `SCALE_1_5` gửi trong `techniques` theo đúng `code`.

### 10.5 Ví, đội, khác
- Admin **chỉ cộng tiền được trên môi trường test** (`Wallet:AllowAdminCredit = true`); production trả 403 khi cộng, vẫn trừ được. Ẩn nút "Cộng tiền" khi nhận 403.
- `Account.walletBalance` đã bỏ khỏi DB; số dư luôn lấy `GET /api/v1/wallet` (`balance`, `frozenBalance`), không đọc từ localStorage.
- Tạo đội mời bằng SĐT: BE nhận `+84...`, có dấu cách / gạch; message trả về nêu số không tìm thấy tài khoản → FE hiện đúng message, tách số theo dấu phẩy / xuống dòng.

### 10.6 Hồ sơ, cộng đồng, báo cáo
- **Đổi số điện thoại** (kể cả số đã xác thực): `POST /api/auth/me/phone` `{ phone, firebaseIdToken }`, xác thực **số mới** bằng Firebase trước. Trùng số hiện tại → 400.
- **Bình luận**: chỉ sửa được trong **15 phút** sau khi đăng (quá hạn → 400). `CommentResponse` thêm `isEdited`, `canEdit` (ẩn nút sửa khi `false`). Lịch sử sửa: `GET /api/v1/community/comments/{id}/edits` → `[{ oldContent, editedAt }]`.
- **Bài viết**: `PostResponse` thêm `isEdited`, `status` (`ACTIVE` | `DELETED` | `HIDDEN`), `hiddenReason` (chỉ tác giả thấy). Lịch sử sửa: `GET /api/v1/community/posts/{id}/edits` → `[{ oldContent, oldMediaUrls, editedAt }]`. Hiện nhãn "Đã chỉnh sửa" và cho bấm xem lịch sử.
- **Bài viết của tôi**: `GET /api/v1/community/my-posts?includeRemoved=true` gồm cả bài đã xóa / bị Admin ẩn, hiển thị theo `status`.
- **Báo cáo bình luận**: `POST /api/v1/reports` `{ targetType: "POST_COMMENT", targetObjectId: commentId, reason, description }` (lý do mẫu `INAPPROPRIATE_COMMENT`). Không báo cáo được bình luận của chính mình. Admin xử lý: `deleteCommunityPost = true` → **ẩn bình luận**; trừ Fair Play người viết bằng `deductTargetUserFairPlayPoints` (báo cáo đã gắn `targetUserId` = người viết bình luận).
- **Báo cáo bài viết** giờ gắn `targetUserId` = tác giả bài (Admin trừ được Fair Play); không báo cáo được bài của chính mình. Admin xử lý với `deleteCommunityPost = true` thì bài / bình luận bị **ẩn** (không còn xóa), lý do = `adminNote`, tác giả nhận thông báo và thấy `status = HIDDEN` + `hiddenReason` trong "Bài viết của tôi".
- **Admin xử lý vi phạm trực tiếp** (không cần báo cáo): `GET /api/v1/admin/community/hidden` (bài viết + bình luận đang ẩn); `PATCH /api/v1/admin/community/posts/{id}/hide` `{ reason }`, `PATCH .../posts/{id}/unhide`; `PATCH .../comments/{id}/hide` `{ reason }`, `PATCH .../comments/{id}/unhide`. Ẩn / bỏ ẩn đều báo tác giả.

### 10.7 Sửa hồ sơ người chơi (form "Chỉnh sửa thông tin người chơi")
- Hiện chỉ họ tên được lưu; các ô khác mất khi tải lại vì FE không gửi lên BE. Sửa như sau:
- `PUT /api/auth/me` nhận thêm `username` (đổi tên định danh / tên đăng nhập: 3–30 ký tự chữ, số, `.`, `_`; có `@` ở đầu thì BE tự bỏ; trùng → 409) và `bio` (tối đa 500 ký tự, chuỗi rỗng = xóa). Đổi username xong báo người dùng **đăng nhập bằng tên mới**.
- `GET /api/auth/me` trả thêm `bio` và `matchesPlayed` (**tổng số trận** = số lần đã check-in: đặt sân, kèo, giải). Ô "Tổng số trận đã đấu" chỉ hiển thị số này, **bỏ nút + / −**. Không đếm từ danh sách đơn nữa (hiện FE lọc `COMPLETED` – trạng thái này không tồn tại).
- **Số điện thoại**: không sửa trong form này. Để chỉ đọc + nút "Đổi số": xác thực Firebase số mới → `POST /api/auth/me/phone` `{ phone, firebaseIdToken }` (app mobile đã làm đúng luồng này).
- **Khu vực thi đấu**: bỏ khỏi form (khu vực lấy từ tọa độ trong khảo sát người chơi).
- Bỏ lưu `bio` / hồ sơ vào localStorage, luôn lấy từ `GET /api/auth/me`.


### 10.8 Kiểm tra SĐT ở form đăng ký
- `GET /api/auth/check-phone?phone=0912345678` (không cần đăng nhập) → `200 { data: { exists: true | false } }`. Nhận cả dạng `+84…`, `84…`, có dấu cách.
- Cùng luật trùng như `POST /api/auth/register`: tài khoản đã xóa không tính, tài khoản bị khóa vẫn tính là đã dùng.
- SĐT sai định dạng → 400. Giới hạn 20 lần / phút / IP (vượt → 429): gọi khi rời ô SĐT (onBlur) hoặc debounce ~500ms, **không** gọi mỗi lần gõ phím.
- `exists = true` → báo "Số điện thoại này đã được sử dụng" ngay dưới ô SĐT và không cho bấm "Gửi mã OTP". BE vẫn kiểm tra lại khi đăng ký.

## 11. Sửa theo file "DS Lỗi cần sửa FE BE" (11/11) – phần BE

### 11.1 Thời lượng ca do chủ sân chọn – **[BREAKING nhẹ]**
- Sân con có thêm `slotMinutes` (bội số 15, 15 – 480 phút; `null` = theo môn, thường 120). `POST/PUT /api/v1/facilities/{facilityId}/courts...` nhận `slotMinutes` (PUT gửi `0` = về theo môn). Response sân con có `slotMinutes` và `effectiveSlotMinutes` (thời lượng đang áp dụng).
- Đổi thời lượng chỉ áp dụng cho ca sinh sau đó; ca đã sinh giữ nguyên (chủ sân xóa ca trống rồi sinh lại). Tự sinh ca hằng ngày cũng dùng thời lượng mới.
- Sinh ca tay (`POST .../slots/generate`): **bỏ trống `durationMinutes`** để dùng thời lượng của sân. FE trang Ca sân đang gửi mặc định 60 → đổi mặc định thành `effectiveSlotMinutes` của sân (hoặc không gửi).
- FE trang "Sân & giá": bỏ ô "Cố định 2 tiếng" và "Thời gian đệm" giả, thay bằng chọn thời lượng ca theo từng sân (`slotMinutes`). Lưới đặt sân bên người chơi: tính thời lượng từ `startTime/endTime` của ca, bỏ chữ "2 tiếng / ca", "Trống • 2h".

### 11.2 Đặt nhiều ca liền nhau = 1 đơn, 1 mã QR
- `POST /api/v1/bookings` và đặt cho khách vãng lai: các ca **liền nhau cùng sân** được gộp thành 1 ca dài → **1 booking, 1 QR** (VD chọn 8 ca 15 phút 11:30 – 13:30 → 1 đơn 11:30 – 13:30, giá = tổng). Ca ở sân khác hoặc cách quãng vẫn là đơn riêng.
- Response có thêm `pickedSlots` (số ca đã chọn); `totalSlots` / `bookings[]` là số đơn sau khi gộp.
- FE bỏ phần tự đoán gộp ca (`groupConsecutiveBookings`, `resolveBookingPlayWindow` trong `api/player/bookingApi.js`) với đơn mới; hiển thị giờ đúng theo `startTime/endTime` của đơn.

### 11.3 Giờ mở check-in theo cài đặt
- Mặc định **30 phút** trước giờ chơi (trước đây cố định 60). Admin chỉnh qua `GET/PUT /api/v1/admin/fair-play/settings`: thêm trường `checkInOpenBeforeMinutes` (0 – 180; bỏ trống khi PUT = giữ nguyên). FE trang Admin Fair Play thêm ô này; vé QR hiển thị "mở check-in từ ..." theo giá trị này.

### 11.4 Đánh giá Fair Play tôi đã viết
- `GET /api/v1/fair-play/my-given-ratings?page=&pageSize=` → `{ items: [{ id, revieweeId, revieweeName, revieweeAvatarUrl, contextId, contextType (BOOKING | LFG), facilityName, courtName, sportName, startTime, endTime, score, comment, isHidden, hiddenReason, createdAt }], totalItems, ... }`. FE thêm tab "Đánh giá tôi đã viết" ở trang Đánh giá sau trận / Hồ sơ.

### 11.5 Chi tiết bài khảo sát toàn diện
- Mọi response khảo sát (`assessments/me`, `assessments/me/history`, form `current`, nộp bài) có thêm `answers: [{ code, question, type, value, answer, points, maxPoints, isSnapshot }]`. `points` là điểm gốc của câu (trước khi trừ điểm mâu thuẫn – xem `flags`). Bài làm cũ: `isSnapshot = false`, chữ câu hỏi / đáp án lấy theo bộ câu hỏi hiện tại.
- FE: bảng lịch sử khảo sát thêm nút "Xem chi tiết"; `formVersion = 0` hiển thị "Bản cũ".

### 11.6 Tỷ lệ thắng / đúng giờ trong hồ sơ
- `GET /api/auth/me` thêm: `tournamentMatches`, `tournamentWins`, `winRate` (% , null = chưa có trận giải), `lateCount`, `noShowCount`, `onTimeRate` (% = (số lần check-in − số lần muộn) / (số lần check-in + số lần vắng), null = chưa có trận nào).
- FE Hồ sơ: ô "Tỷ lệ thắng", "Đúng giờ" dùng 2 trường này (null hiển thị "—"), bỏ giá trị 0 cứng.

## 12. Sửa theo file "DS Lỗi cần sửa FE BE_v2" (12/11) – phần Admin, BE

### 12.1 Không khóa / xóa / hạ vai trò tài khoản Quản trị viên
- `DELETE /api/accounts/{id}`, `PATCH /api/accounts/{id}/toggle-status` (khi đang hoạt động) và `PUT /api/accounts/{id}` với `isActive: false` hoặc đổi `roleId` khỏi Admin → **403** "Không thể khóa, xóa hoặc đổi vai trò tài khoản Quản trị viên." (kể cả chính mình).
- FE Quản lý người dùng: ẩn / vô hiệu nút Tạm khóa, Xóa và đổi vai trò với tài khoản Admin; bỏ Admin khỏi thao tác hàng loạt.

### 12.2 Khóa cơ sở thì tạm hoãn giải
- `PATCH /api/v1/admin/facilities/{id}/lock`: các giải tổng chưa kết thúc (OPEN / IN_PROGRESS) tại cơ sở bị khóa với `lockReason` bắt đầu bằng **"Tạm hoãn do cơ sở bị khóa"**; ban tổ chức và người đã đăng ký nhận thông báo. Response thêm `postponedTournaments`.
- Mở khóa cơ sở: mở lại đúng các giải bị khóa theo cơ sở (giải Admin khóa riêng vẫn khóa). Response thêm `resumedTournaments`.
- FE: giải có `isLocked` và `lockReason` bắt đầu bằng chuỗi trên hiển thị nhãn **"Tạm hoãn"** thay cho "Đã khóa".

### 12.3 Sửa nhân sự giải
- `PUT /api/v1/tournaments/{id}/staff/{staffId}`, body giống thêm nhân sự `{ fullName, phone, role (REFEREE | SCORER | OTHER), accountId?, note? }` (ghi đè toàn bộ). Đổi khỏi vai trò trọng tài thì tự gỡ phân công ở các trận chưa đá.

## 13. Cấu hình ca sân con & gói định kỳ (19/11)

### 13.1 Thời lượng ca chỉ lấy từ sân con – **[BREAKING]**
- `POST .../slots/generate` (1 sân và cả cơ sở): gửi `durationMinutes` khác thời lượng ca của sân (`effectiveSlotMinutes`) → **400** "Sân con đang dùng ca X phút...". FE **bỏ hẳn `durationMinutes`** ở trang sinh ca; nhập "Thời lượng 1 ca" (`slotMinutes`) ở form tạo / sửa sân con.
- Job tự sinh ca (35 ngày) không chép ca tuần trước nữa: luôn sinh theo giờ mở / đóng cửa của cơ sở + `slotMinutes` + `priceRules` của sân. Ngày bị xóa hết ca sẽ được sinh lại → muốn đóng 1 ngày thì **khóa ca** (LOCK), không xóa.

### 13.2 Bảng giá giờ vàng lưu trên sân con
- `POST/PUT /api/v1/facilities/{facilityId}/courts...` nhận `priceRules: [{ daysOfWeek?, startTime, endTime, price }]` (tối đa 20). PUT: không gửi = giữ nguyên, `[]` = xóa. Response sân con có `priceRules`.
- Sinh tay không gửi `priceRules` thì dùng bảng giá đã lưu của sân.

### 13.3 Áp dụng lại lịch từ ngày X
- `POST /api/v1/courts/{courtId}/slots/regenerate-from`, body `{ "fromDate": "2026-11-25" }` (bỏ trống = ngày mai). Xóa các ca **còn trống** từ ngày đó rồi sinh lại theo cấu hình hiện tại tới hết 35 ngày; ca đã đặt / đang giữ chỗ / đang khóa / giữ cho giải giữ nguyên (ca mới trùng giờ được bỏ qua).
- Response: `{ fromDate, toDate, removedSlots, createdSlots, skippedSlots }`.
- FE: sau khi đổi `slotMinutes` / `priceRules` / giá mặc định / giờ mở cửa, hiện nút "Áp dụng lại từ ngày" gọi API này.

### 13.4 % giảm gói định kỳ do chủ sân đặt
- Cơ sở có `recurringDiscountPercent` (0 – 50, 0 = không giảm). `POST/PUT /api/v1/facilities...` nhận trường này (ngoài khoảng → 400). `isBulkDiscountEnabled` vẫn trả về (= `recurringDiscountPercent > 0`); FE cũ gửi `isBulkDiscountEnabled: true` vẫn được (đặt 10% nếu đang 0%), `false` = 0%.
- Nhãn ưu đãi: hiện `-{recurringDiscountPercent}%`, bằng 0 thì ẩn. Response đặt sân: `discountPercent` là % thực tế.

### 13.5 Cờ đặt định kỳ khi đặt sân
- `POST /api/v1/bookings` thêm `isRecurring` (mặc định `false`, giữ hành vi cũ). Khách chọn chế độ "Đặt định kỳ" thì gửi `true`: các buổi không thành gói (dưới 4 buổi, khác sân, không cách đúng 7 ngày, độ dài khác nhau) → **400** "Không đặt được gói định kỳ: ..." kèm lý do, **không trừ tiền**.
