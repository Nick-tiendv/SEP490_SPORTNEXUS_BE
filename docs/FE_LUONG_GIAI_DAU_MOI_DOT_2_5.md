# Hướng dẫn FE: Luồng giải đấu mới, đợt 2 đến 5

> Cập nhật BE ngày 26/12/2026. Đợt 1 (% thắng, tỉ số hai bên xác nhận) xem `FE_TI_SO_HAI_BEN_XAC_NHAN.md`.
> Cần 3 migration: `MatchScoreSubmissions` (đợt 1), `TournamentOperations` (đợt 2 đến 5) và `NotificationMatchId` (id trận trong thông báo).

Quy ước trong file này:

- `BTC` là Ban tổ chức của giải; Admin làm được mọi việc của BTC, trừ các chỗ ghi riêng.
- Mọi API trả `{ statusCode, message, data }`. Thời gian là UTC, dạng ISO 8601.
- Lỗi chung: 401 chưa đăng nhập, 403 không có quyền hoặc giải bị khóa, 404 không tồn tại. Các lỗi 400 / 409 có `message` tiếng Việt, hiện thẳng cho người dùng.

## 1. Màn hình cần thêm

| Màn hình | Ai dùng | Mục |
|---|---|---|
| Ô "đủ / thiếu giờ sân" ở màn tạo giải và quản lý giải | BTC | 2 |
| Danh sách xung đột lịch | BTC | 3 |
| Bảng điều phối sân (Auto-Run) | BTC | 4 |
| Xếp hạt giống, biên bản bốc thăm | BTC / mọi người | 5 |
| Ghi điểm trực tiếp, trang xem trực tiếp | BTC, trọng tài / mọi người | 6 |
| Trung tâm sự cố | BTC | 7 |
| Thuê thêm cơ sở, hộp yêu cầu của chủ sân | BTC / chủ sân | 8 |
| Chấm trọng tài | Người thi đấu | 9 |
| Thẻ thành tích, báo cáo vận hành | Mọi người / BTC, chủ sân | 10 |
| Ngày hội đa môn, hồ sơ vận động viên đa môn | BTC / mọi người | 11 |

Trường mới trong API cũ:

| Chỗ | Trường | Ý nghĩa |
|---|---|---|
| Chi tiết trận | `liveState` | `READY` đủ 2 bên, `CALLED` đã gọi ra sân, `IN_PLAY` đang đá, `null` chưa đủ 2 bên hoặc đã xong |
| Chi tiết trận | `calledAt`, `startedAt`, `plannedStartTime` | `plannedStartTime` khác `null`: trận đã đổi giờ so với lịch ban đầu |
| Trận của tôi | `liveState`, `calledAt` | Hiện nhãn "Mời ra sân" khi `CALLED` |
| Trận của tôi | `travel` | Nhắc di chuyển giữa 2 cơ sở, xem mục 8.1 |
| Trận của tôi | `canReportScore`, `canRespondScore` | Hiện nút báo tỉ số / xác nhận ngay trong danh sách, cùng quy tắc với chi tiết trận |
| Trận tôi làm nhân sự | `liveState` | Biết trận đã gọi, đang đá hay chưa |
| Vé check-in từng trận, sơ đồ, lịch sân (`blocks[]`, `matches[]`), chi tiết trận | `facilityName` | Giải có thể đá ở nhiều cơ sở, phải hiện tên cơ sở. `null` khi trận chưa xếp sân |
| Thông báo (danh sách, SignalR, thông báo đẩy) | `matchId` | Có khi thông báo giải đấu nói về đúng 1 trận: mở thẳng `GET /api/v1/matches/{matchId}`. `referenceId` vẫn là id giải. Thông báo đẩy: không có thì là chuỗi rỗng |

`status` của trận **không có giá trị mới**. Trận đang đá vẫn là `SCHEDULED`, dùng `liveState` để phân biệt.

## 2. Sức chứa sân

| API | Quyền | Tham số |
|---|---|---|
| `GET /api/v1/tournaments/capacity-estimate` | Không cần đăng nhập | `competitors`, `matchMinutes`, `heldMinutes`, `format?` |
| `GET /api/v1/tournaments/{id}/capacity` | BTC | `matchMinutes` (bắt buộc nếu giải chưa có thời lượng trận), `competitors?`, `format?` |

`format`: `KNOCKOUT`, `ROUND_ROBIN`, `GROUP_KNOCKOUT`. `heldMinutes` là tổng số phút của các ca đang chọn.

```json
{ "competitors": 16, "format": "GroupKnockout", "matchCount": 31, "matchMinutes": 30,
  "requiredMinutes": 930, "heldMinutes": 300, "enough": false, "missingMinutes": 630,
  "message": "Cần 31 trận × 30 phút = 15,5 giờ sân. Đang giữ 5 giờ, thiếu 10,5 giờ.",
  "alternatives": [{ "format": "Knockout", "matchCount": 15, "requiredMinutes": 450, "enough": false }] }
```

Đây chỉ là cảnh báo, không chặn tạo giải.

## 3. Lịch có ràng buộc

### 3.1. Tự xếp lịch

API tự xếp lịch cũ nhận thêm 2 trường:

| Trường | Ý nghĩa |
|---|---|
| `minRestMinutes` | Nghỉ tối thiểu của mỗi người giữa 2 trận, tính cả trận ở giải khác. Bỏ trống thì theo cấu hình Admin |
| `includeLaterRounds` | `true`: xếp luôn giờ dự kiến cho vòng sau chưa biết đấu thủ. `data.tentative` là số trận loại này |

### 3.2. Xếp tay

- **Chặn (400):** một người có 2 trận cùng giờ (tính cả giải khác), trọng tài cùng đội với một bên, trọng tài đang thi đấu cùng giờ.
- **Chỉ cảnh báo:** nghỉ chưa đủ hoặc không kịp di chuyển giữa 2 cơ sở.

### 3.3. Danh sách xung đột

`GET /api/v1/tournaments/{id}/schedule-conflicts` (BTC). Trả mảng:

```json
{ "type": "PLAYER_OVERLAP", "severity": "ERROR", "matchId": "...", "roundName": "Tứ kết",
  "relatedMatchId": "...", "message": "..." }
```

| `type` | Nghĩa |
|---|---|
| `PLAYER_OVERLAP` | Một người 2 trận cùng giờ |
| `SHORT_REST` | Nghỉ hoặc di chuyển không đủ |
| `COURT_OVERLAP` | 2 trận cùng sân cùng giờ |
| `COURT_NOT_HELD` | Sân không còn giữ cho giải, hoặc ngưng hoạt động |
| `ROUND_ORDER` | Vòng sau đá trước khi vòng trước xong |
| `REFEREE_OVERLAP` | Trọng tài bắt 2 trận cùng giờ |
| `REFEREE_CONFLICT` | Trọng tài liên quan tới một bên |

`severity`: `ERROR` tô đỏ, `WARNING` tô vàng. `relatedMatchId` có thể là trận của giải khác.

## 4. Auto-Run: điều phối sân

### 4.1. API

| API | Quyền | Body |
|---|---|---|
| `PUT /api/v1/tournaments/{id}/auto-run` | BTC | `{ "mode": "AUTO", "matchMinutes": 30 }` |
| `GET /api/v1/tournaments/{id}/auto-run` | BTC | |
| `POST /api/v1/matches/{matchId}/call` | BTC | `{ "courtId": "..." }`, bỏ trống thì hệ thống chọn sân |
| `POST /api/v1/matches/{matchId}/uncall` | BTC | `{ "holdMinutes": 15 }`, số phút Auto-Run không gọi lại trận này |
| `POST /api/v1/matches/{matchId}/start` | BTC, trọng tài của trận | |

| `mode` | Hoạt động |
|---|---|
| `AUTO` | Có sân trống thì hệ thống tự gọi trận kế tiếp |
| `SUGGEST` | Hệ thống đề xuất, BTC bấm gọi |
| `MANUAL` | BTC tự chọn trận và gọi |
| `OFF` | Tắt |

Trận được gọi sẽ bắt đầu sau `callLeadMinutes` phút (mặc định 10). Hai bên nhận thông báo mời ra sân.

### 4.2. Bảng điều phối

`GET .../auto-run` trả:

- `courts[]`: `state` là `FREE`, `BUSY` hoặc `CLOSED`; kèm `match`, `expectedFreeAt`, `suggestedMatchId`, `reason`.
- `queue[]`: các trận chờ, đúng thứ tự sẽ gọi. `ready = false` thì hiện `reason` và `readyAt`.
- `plannedFinish`, `predictedFinish`, `delayMinutes`: giờ xong theo lịch, giờ xong dự kiến, số phút trễ (âm là sớm).
- `unplacedMatches`: số trận không còn đủ giờ sân. Lớn hơn 0 thì nhắc BTC giữ thêm ca.

Lưu ý:

- Sân tính là bận từ lúc gọi trận tới lúc trận **có tỉ số**. Quên nhập tỉ số thì sân không được giải phóng.
- Sau khi nhập tỉ số, hệ thống gọi trận tiếp gần như ngay. Các trường hợp khác chậm nhất khoảng 30 giây.
- Giải vòng bảng + loại trực tiếp: `predictedFinish` chỉ tính các trận đã sinh, chưa có vòng loại trực tiếp khi vòng bảng chưa xong. Nên ghi chú trên màn hình.

## 5. Hạt giống và bốc thăm

| API | Quyền | Ghi chú |
|---|---|---|
| `GET /api/v1/tournaments/{id}/seeds` | BTC | `canEdit`, `defaultSeeding`, `maxSeeds`, `competitors[]` |
| `PUT /api/v1/tournaments/{id}/seeds` | BTC | `{ "participantIds": ["...", "..."] }`, phần tử đầu là hạt giống 1. Mảng rỗng là bỏ xếp tay |
| `POST /api/v1/tournaments/{id}/generate-bracket?seeding=` | BTC | Thêm `seeding`: `RANDOM`, `ELO`, `MANUAL`. Bỏ trống thì hệ thống chọn |
| `GET /api/v1/tournaments/{id}/draw` | Mọi người | Biên bản bốc thăm |

- Chỉ xếp hạt giống khi giải còn `OPEN`, tối đa một nửa số đấu thủ.
- Người cùng câu lạc bộ (hoặc cùng đơn vị trong ngày hội) được tránh gặp nhau ở vòng 1 nếu còn cách.

**Biên bản bốc thăm.** Trước khi bốc: có `commitment`, `secret` là `null`. Bốc xong: `secret` công khai và có `result`. Ai cũng tự kiểm tra được:

1. `SHA256(secret)` phải bằng `commitment` đã công bố từ trước.
2. Với `RANDOM`: sắp xếp tăng dần theo `SHA256(secret + ":" + competitorKey)` ra đúng `result.order`.
3. Đổi chỗ lần lượt theo `result.swaps` ra `result.finalOrder`.

`result.unavoidable` là các cặp cùng câu lạc bộ vẫn phải gặp nhau sớm.

## 6. Livescore

### 6.1. API

| API | Quyền |
|---|---|
| `GET /api/v1/tournaments/live?tournamentId=` | Mọi người. Các trận đang đá hoặc vừa gọi của giải công khai |
| `GET /api/v1/matches/{matchId}/live` | Mọi người |
| `POST /api/v1/matches/{matchId}/live/events` | BTC, trọng tài của trận |
| `POST /api/v1/matches/{matchId}/live/undo` | Như trên. Hoàn tác lượt vừa bấm |
| `POST /api/v1/matches/{matchId}/live/finish` | Như trên. Body tùy chọn `{ "tiebreakP1": 4, "tiebreakP2": 3 }` |

Body của `live/events`:

```json
{ "type": "POINT", "side": 1, "value": 1, "minute": 12, "playerId": "...", "lastSequence": 7 }
```

| `type` | Bắt buộc |
|---|---|
| `POINT` | `side`. `value` mặc định 1, bóng rổ từ 1 đến 3 |
| `SERVE` | `side`: đổi bên giao cầu |
| `PERIOD_END` | Không cần `side`. Môn tính ván tự hết ván, không gửi loại này |
| `YELLOW_CARD` | `side` |
| `RED_CARD` | `side`, `playerId` |

### 6.2. Cách làm màn ghi điểm

1. Gọi `GET .../live`, vẽ theo `scoringMode`: `SETS` thì `score1`, `score2` là số ván thắng; `TOTAL_SCORE` là tổng điểm hoặc bàn.
2. Mỗi lần bấm gửi `lastSequence` đang có. API trả tỉ số mới, dùng luôn để vẽ.
3. Gặp **409**: có máy khác vừa ghi. `data` là tỉ số mới nhất, vẽ lại rồi cho bấm tiếp.
4. `matchOver = true`: khóa nút cộng điểm. `canFinish = true`: bật nút "Chốt kết quả". `needsTiebreak = true`: hiện ô nhập luân lưu.
5. `live/finish` cho kết quả như nhập tỉ số bằng tay: đẩy vòng sau, tính Elo, mở hạn khiếu nại.

**Thẻ đỏ:**

- Người nhận thẻ bị trừ Fair Play (mặc định 5 điểm) **khi trận có kết quả**, không trừ ngay lúc bấm. Hoàn tác thẻ trước khi chốt thì không bị trừ. Người đó nhận thông báo "Bạn bị trừ điểm Fair Play".
- Lịch sử Fair Play có thêm `source` mới: `RED_CARD`.
- Ở giải đội, người nhận thẻ không điểm danh được trận kế tiếp của đội trong giải đó.

### 6.3. Realtime

| Kênh | Dùng khi |
|---|---|
| `/hubs/live` | Không cần đăng nhập. Gọi `WatchTournament(tournamentId)`; trả `false` là giải không công khai |
| `/hubs/notifications` | Đã đăng nhập. Gọi `WatchEntity("Tournament", tournamentId)` như cũ |

| Sự kiện | Nội dung | Kênh công khai |
|---|---|---|
| `matchCalled` | `tournamentId`, `matchId`, `roundName`, `courtId`, `courtName`, `startTime`, `player1`, `player2` | Có |
| `matchStarted` | `tournamentId`, `matchId`, `roundName`, `startedAt` | Có |
| `liveScore` | Giống hệt `data` của `GET /matches/{matchId}/live` | Có |
| `courtFreed` | `tournamentId`, `matchId`, `winnerId`, `courtId`, `courtName` | Có |
| `matchSuggested` | `tournamentId`, `matchId`, `roundName`, `courtId`, `courtName` | Không |
| `incidentsChanged` | `tournamentId`, `opened`, `resolved` | Không |

Mất kết nối rồi nối lại: gọi lại `Watch...` và tải lại API, vì sự kiện bị lỡ không gửi lại.

## 7. Trung tâm sự cố

| API (BTC) | Việc |
|---|---|
| `GET /api/v1/tournaments/{id}/incidents?includeResolved=` | Danh sách sự cố |
| `POST /api/v1/tournaments/{id}/courts/{courtId}/close` | Ngưng dùng sân, chuyển trận sang sân khác |
| `POST /api/v1/tournaments/{id}/courts/{courtId}/reopen` | Dùng lại sân |
| `POST /api/v1/tournaments/{id}/courts/{courtId}/shift` | Lùi các trận trên sân. Body `{ "resumeAt": "..." }`, bỏ trống là chờ trận đang đá xong |

| `type` | Khi nào | `actions` |
|---|---|---|
| `LATE_CHECKIN` | Quá giờ trận mà chưa điểm danh | `WALKOVER`, `UNCALL`, `RESCHEDULE` |
| `COURT_LOST` | Sân đã xếp không dùng được nữa | `CLOSE_COURT`, `RESCHEDULE` |
| `OVERRUN` | Trận kéo dài quá mức | `ENTER_SCORE`, `SHIFT_COURT` |
| `SCORE_DISPUTE` | Hai bên báo tỉ số không khớp | `ENTER_SCORE` |
| `COMPLAINT` | Có khiếu nại chưa xử lý | `RESOLVE_COMPLAINT` |

Danh sách đã xếp sẵn: `COMPLAINT` và `SCORE_DISPUTE` đang mở luôn ở trên cùng, sau đó mới nhất trước. FE giữ nguyên thứ tự.

Hiện nút theo `actions`. Hệ thống chỉ báo, **không tự xử thua ai**. Sự cố tự đóng khi nguyên nhân hết, không có nút "đã xong".

`close` và `shift` trả `moved[]` (trận đổi lịch) và `unplaced` (số trận chưa có chỗ). Hai bên của trận đổi lịch được báo tự động.

## 8. Giải ở nhiều cơ sở

Giải vẫn có 1 cơ sở chính. Sau khi giải **được duyệt**, BTC xin thuê thêm cơ sở khác.

| API | Quyền |
|---|---|
| `POST /api/v1/tournaments/{id}/facilities` | BTC (không gồm Admin). Body `{ "facilityId", "courtSlotIds": [], "note" }` |
| `GET /api/v1/tournaments/{id}/facilities` | Mọi người chỉ thấy cơ sở đã đồng ý. BTC thấy hết, có giá và ghi chú |
| `POST /api/v1/tournaments/facility-requests/{requestId}/withdraw` | BTC. Chỉ khi `PENDING` |
| `GET /api/v1/tournaments/facility-requests?status=` | Chủ sân: các yêu cầu gửi tới cơ sở của mình |
| `POST /api/v1/tournaments/facility-requests/{requestId}/respond` | Chủ sân. Body `{ "approve": true, "note": "..." }`, từ chối phải có `note` |

| `status` | Ca sân | Tiền thuê |
|---|---|---|
| `PENDING` | Giữ cho giải | Giữ trong ví BTC |
| `APPROVED` | Xếp trận được | Trả dần cho chủ cơ sở khi ca kết thúc |
| `REJECTED`, `WITHDRAWN`, `EXPIRED` | Trả lại | Hoàn 100% |

- Hiện đếm ngược tới `respondBy` (mặc định 24 giờ, sớm hơn nếu ca đầu tiên bắt đầu trước đó). Quá giờ đó thì yêu cầu thành `EXPIRED`.
- Cơ sở khác của chính BTC: đồng ý ngay, trả **201** với thông báo "Đã thêm...".
- **409** là có ca vừa bị đặt: tải lại lịch, chọn lại. Chưa ca nào bị giữ, chưa trừ tiền.
- Mỗi cơ sở chỉ có 1 yêu cầu đang mở. Muốn thêm ca ở cơ sở đã đồng ý thì đặt sân như bình thường.
- Ca thuê ở cơ sở phụ không tự trả lại được. Hủy giải thì hoàn theo mốc hủy đang áp dụng.

### 8.1. Nhắc di chuyển cho người chơi

API "Trận của tôi" trả thêm `travel` ở trận có trận liền trước **trong cùng ngày, ở cơ sở khác** (tính cả trận ở giải khác):

```json
{ "fromMatchId": "...", "fromFacilityName": "Sân ABC", "distanceKm": 5.8, "travelMinutes": 14, "departBy": "2027-01-10T02:36:00Z" }
```

- Hiện dạng: "Cách trận trước 5,8 km, xuất phát trước 09:36".
- `departBy` = giờ trận, trừ số phút gọi trận trước giờ đá, trừ thời gian đi. Trận đổi giờ thì số này đổi theo.
- Quãng đường là ước tính từ tọa độ, không phải chỉ đường thật.
- `null`: không phải di chuyển, trận đã xong, hoặc cơ sở chưa có tọa độ.

## 9. Chấm trọng tài

| API | Quyền |
|---|---|
| `GET /api/v1/matches/{matchId}/referees` | Người đã đăng nhập. `canRate`, `rateUntil`, `referees[]` (`staffId`, `fullName`, `avatarUrl`, `myScore`, `myComment`) |
| `POST /api/v1/matches/{matchId}/referee-ratings` | Người thi đấu trận đó. Body `{ "staffId", "score": 5, "comment" }` |

- `score` từ 1 đến 5; 1 và 2 sao phải có `comment`. Gửi lại là sửa phiếu.
- `canRate = false` thì `message` cho biết lý do.
- Hạn chấm mặc định 24 giờ sau trận. Hết hạn, điểm trung bình của trận mới cộng hoặc trừ vào Fair Play của trọng tài.

## 10. Báo cáo sau giải

### 10.1. Thẻ thành tích

`GET /api/v1/tournaments/{id}/athletes/{userId}/card`: mọi người xem được với giải công khai, dùng làm trang chia sẻ.

- `rank`, `achievement`: "Vô địch", "Á quân"... `null` khi ngoài top 3 hoặc giải chưa xong.
- `played`, `won`, `drawn`, `lost`, `eloBefore`, `eloAfter`, `matches[]`.
- `bestUpset`: trận thắng đối thủ Elo cao hơn nhiều nhất, `null` khi không có.
- `eloPending = true`: hiện "Elo đang chờ tính", vì Elo chỉ tính sau hạn khiếu nại.

BE trả dữ liệu, FE tự vẽ ảnh để chia sẻ.

### 10.2. Báo cáo vận hành

`GET /api/v1/tournaments/{id}/report` (BTC, Admin, chủ sân có giải mượn sân):

- `summary` và `previous` (giải cùng môn liền trước, `null` nếu chưa có) có cùng cấu trúc, đặt cạnh nhau để so sánh.
- `facilities[]`, `courts[]`: phút giữ, phút dùng, số trận, `usePercent`.
- `incidents[]`: số sự cố theo loại, thời gian xử lý trung bình.
- `referees[]`: số trận, số phiếu, điểm trung bình.

**Chủ sân** (chủ cơ sở chính, hoặc cơ sở phụ đã đồng ý) gọi cùng API này nhưng chỉ nhận phần của cơ sở mình:

- `summary`, `facilities[]`, `courts[]` chỉ tính các trận, ca sân và tiền thuê ở đó. Riêng `summary.competitors` vẫn là của cả giải.
- `facilities[].rentPaid`: tiền thuê BTC trả. `facilities[].rentReceived`: tiền đã về ví chủ sân sau phí nền tảng (BTC xem thì `null`).
- `previous` là `null`; `incidents`, `referees` rỗng. Ẩn 3 khối này.
- Cơ sở phụ chưa đồng ý hoặc đã từ chối: 403.

`averageDelayMinutes` là `null` khi không trận nào bấm "Bắt đầu". Hiện "Chưa có dữ liệu", không hiện 0.

## 11. Ngày hội đa môn

| API | Quyền |
|---|---|
| `GET /api/v1/festivals` | Mọi người |
| `GET /api/v1/festivals/{id}` | Mọi người |
| `GET /api/v1/festivals/mine` | Người đã đăng nhập |
| `POST /api/v1/festivals` | Owner, Player. Body `name`, `description`, `imageUrl`, `startDate`, `endDate` |
| `PUT`, `DELETE /api/v1/festivals/{id}` | BTC ngày hội. Xóa ngày hội không xóa giải |
| `POST`, `DELETE /api/v1/festivals/{id}/tournaments/{tournamentId}` | BTC ngày hội. Chỉ thêm được giải do chính mình tổ chức |
| `GET /api/v1/festivals/{id}/members` | BTC ngày hội. `accountId`, `fullName`, `avatarUrl`, `unitName`, `tournaments` |
| `PUT /api/v1/festivals/{id}/units` | BTC ngày hội. Body là **mảng** `[{ "accountId": "...", "unitName": "Khoa A" }]` |

Trang ngày hội có `tournaments[]`, `medals[]` (tổng sắp theo đơn vị) và `multiSportAthletes[]` (người đấu từ 2 giải).

- Tổng sắp xếp theo số vàng, rồi bạc, rồi đồng. Mỗi giải loại trực tiếp có 1 vàng, 1 bạc, 2 đồng (hai người thua bán kết).
- Huy chương của đội tính cho đơn vị của **đội trưởng**.
- Chỉ xếp đơn vị được cho người đã đăng ký ít nhất 1 giải. `unitName` trống là bỏ đơn vị.
- Nên xếp đơn vị **trước khi sinh sơ đồ**, để người cùng đơn vị không gặp nhau ở vòng 1.

### 11.1. Hồ sơ vận động viên đa môn

`GET /api/v1/ratings/users/{userId}` (người đã đăng nhập): `userId`, `fullName`, `avatarUrl`, `sports[]`.

- Mỗi phần tử của `sports[]` giống một dòng của `GET /api/v1/ratings/me`, chỉ gồm Elo cá nhân (`PERSONAL`), môn Elo cao đứng trước.
- `position`, `totalRanked`: thứ hạng trong môn, `null` khi người đó chưa đấu trận tính Elo nào.
- `sports` rỗng: hiện `message`. Không có người này: 404.

## 12. Cấu hình mới của Admin

Nằm trong nhóm giải đấu của màn cài đặt hệ thống, đổi là áp dụng ngay.

| Khóa | Mặc định | Ý nghĩa |
|---|---|---|
| `TournamentTravelSpeedKmh` | 25 km/h | Tốc độ di chuyển giữa 2 cơ sở |
| `TournamentCallLeadMinutes` | 10 phút | Gọi trận trước giờ đá |
| `TournamentAutoRunEarlyMinutes` | 30 phút | Được gọi sớm hơn lịch tối đa |
| `TournamentLateCheckInMinutes` | 10 phút | Trễ bao lâu thì báo sự cố |
| `TournamentOverrunPercent` | 150% | Trận dài quá mức này thì báo sự cố |
| `TournamentRefereeRatingHours` | 24 giờ | Hạn chấm trọng tài |
| `TournamentRedCardFairPlayPenalty` | 5 điểm | Fair Play bị trừ khi nhận thẻ đỏ, 0 là không trừ |
