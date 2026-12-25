# Hướng dẫn FE: % thắng theo Elo và tỉ số hai bên xác nhận

> Cập nhật BE ngày 25/12/2026 (đợt 1 của "Luồng giải đấu mới").
> Cần migration mới: `MatchScoreSubmissions` (bảng `MatchScoreSubmissions`).

## 1. Tóm tắt thay đổi

| # | Trước | Bây giờ |
|---|---|---|
| 1 | Chi tiết trận, sơ đồ không có Elo | Có `prediction`: Elo, số trận đã tính Elo, % thắng của 2 bên |
| 2 | Chỉ Ban tổ chức, Admin, trọng tài nhập tỉ số | Trận **không có trọng tài**: đấu thủ / đội trưởng tự báo, đối thủ xác nhận |
| 3 | Trạng thái trận: `PENDING`, `SCHEDULED`, `FINISHED` | Thêm **`PENDING_CONFIRM`**: đã có bên báo tỉ số, chưa chốt |
| 4 | Hai người nhập tỉ số cùng lúc: người sau ghi đè | Người sau nhận **409**, FE tải lại trận |

## 2. % thắng: `prediction`

Có trong `GET /api/v1/matches/{matchId}` và từng trận của API sơ đồ giải.

```json
"prediction": {
  "participant1Elo": 1200, "participant1RatedMatches": 12, "participant1WinPercent": 76,
  "participant2Elo": 1000, "participant2RatedMatches": 3,  "participant2WinPercent": 24,
  "isLowConfidence": true
}
```

- `null` khi trận chưa đủ 2 đấu thủ, hoặc trận xử thua vì không ra sân.
- Giải đội dùng Elo đội, giải cá nhân dùng Elo cá nhân. Tổng 2 bên luôn là 100, mỗi bên từ 1 đến 99.
- `isLowConfidence = true` khi có bên chưa đủ 10 trận tính Elo: làm mờ thanh %.
- Trận đã tính Elo thì trả Elo **trước trận**, nên % không đổi sau khi có kết quả. Trận lật kèo: bên thắng (`winnerId`) có % dưới 50.

## 3. Tỉ số hai bên xác nhận

### 3.1. API

Cả 3 API cần đăng nhập, `{matchId}` là id trận.

| API | Ai gọi | Kết quả |
|---|---|---|
| `POST /api/v1/matches/{matchId}/score-report` | Bên muốn báo tỉ số | Trận sang `PENDING_CONFIRM`, đối thủ nhận thông báo |
| `POST /api/v1/matches/{matchId}/score-report/confirm` | Bên còn lại, không cần body | Trận `FINISHED`, đẩy vòng sau như Ban tổ chức nhập điểm |
| `POST /api/v1/matches/{matchId}/score-report/dispute` | Bên còn lại, body `{ "reason": "..." }` | Chờ Ban tổ chức nhập tỉ số. `reason` bắt buộc, tối đa 500 ký tự |

Body của `score-report` giống `PUT /api/v1/matches/{matchId}/score`: `sets[]` (hoặc `scoreP1`, `scoreP2`), `tiebreakP1`, `tiebreakP2`. Luật kiểm tra tỉ số cũng giống. `scoreP1` luôn là điểm của `participant1`, không phải của người gửi. Không nhận `WALKOVER`, `RETIRED`: hai loại này do Ban tổ chức nhập.

Bên còn lại cũng có thể gọi `score-report` với tỉ số của mình:

- **Trùng** tỉ số đối thủ: chốt luôn.
- **Khác**: coi như phản đối, chuyển Ban tổ chức.

Bên đã gửi được gửi lại khi chưa ai trả lời; tỉ số mới thay tỉ số cũ và tính lại hạn.

### 3.2. Điều kiện để tự báo

- Giải đang thi đấu (`IN_PROGRESS`), không bị khóa.
- Trận không có trọng tài nào được phân công, và đã tới giờ thi đấu.
- **Cả hai bên đã điểm danh** trận này, và người gửi cũng đã điểm danh.
- Giải đội: chỉ **đội trưởng**. Cặp ghép ngẫu nhiên: cả 2 người đều được.

FE không cần tự tính, dùng cờ ở mục 3.3.

### 3.3. Trường mới trong `GET /api/v1/matches/{matchId}`

`GET /api/v1/tournaments/my-matches` cũng trả `canReportScore`, `canRespondScore` cho từng trận, để hiện nút ngay trong danh sách. Tỉ số đối thủ gửi (`scoreReports[]`) chỉ có ở chi tiết trận.

| Trường | Ý nghĩa |
|---|---|
| `canReportScore` | Hiện nút "Báo tỉ số" |
| `canRespondScore` | Hiện nút "Xác nhận" và "Phản đối" |
| `scoreReports[]` | Tỉ số đang chờ xử lý. Rỗng khi không có, 2 dòng khi hai bên gửi khác nhau |

```json
"scoreReports": [{
  "id": "...", "participantId": "...", "status": "PENDING",
  "scores": [{ "setNumber": 1, "scoreP1": 21, "scoreP2": 15, "isTiebreak": false }],
  "createdAt": "2026-12-25T08:00:00+00:00",
  "confirmDeadline": "2026-12-25T08:05:00+00:00",
  "disputeReason": null
}]
```

| `status` | FE hiển thị |
|---|---|
| `PENDING` | Đếm ngược tới `confirmDeadline` |
| `EXPIRED` | "Đối thủ không trả lời, chờ Ban tổ chức chốt". Đối thủ vẫn xác nhận / phản đối được |
| `DISPUTED` | "Hai bên không khớp, chờ Ban tổ chức chốt", kèm `disputeReason` |

### 3.4. Hết hạn xác nhận

- Mặc định **5 phút**, Admin đổi được ở cài đặt hệ thống (`TournamentScoreConfirmMinutes`). Dùng `confirmDeadline`, không ghi cứng 5 phút.
- Quá hạn thì hệ thống tự chốt, chậm nhất khoảng 30 giây sau hạn.
- **Ngoại lệ:** chung kết và trận cuối cùng của vòng bảng **không tự chốt**, vì chốt xong là không sửa được nữa. Trận chuyển `EXPIRED` và Ban tổ chức nhận thông báo.

### 3.5. Màn hình Ban tổ chức

- Trận `PENDING_CONFIRM` vẫn nhập điểm bằng `PUT /api/v1/matches/{matchId}/score` như cũ. Nhập xong thì các tỉ số tự báo của trận bị đóng.
- Trận `PENDING_CONFIRM` không bị xử thua vắng mặt.
- Không sửa được tỉ số vòng trước khi trận vòng sau đang `PENDING_CONFIRM` hoặc `FINISHED`.

### 3.6. Sau khi chốt

Khiếu nại kết quả, cách tính Elo và check-out giữ nguyên như khi Ban tổ chức nhập điểm.

## 4. Realtime và thông báo

- `WatchEntity("BracketMatch", matchId)` hoặc `WatchEntity("Tournament", tournamentId)` nhận `statusChanged` khi trận sang `PENDING_CONFIRM` hoặc `FINISHED`.
- Khi **phản đối**, hoặc khi tỉ số chuyển `EXPIRED`, trạng thái trận không đổi nên **không có** `statusChanged`. Dùng `notificationReceived` để tải lại.

| Tiêu đề thông báo | Người nhận |
|---|---|
| Xác nhận tỉ số trận đấu | Đấu thủ / đội trưởng bên còn lại |
| Hai bên không khớp tỉ số | Ban tổ chức |
| Tỉ số chờ Ban tổ chức chốt | Đấu thủ / đội trưởng cả 2 bên |
| Trận đấu chờ Ban tổ chức chốt tỉ số | Ban tổ chức (khi `EXPIRED`) |

## 5. Mã lỗi cần xử lý

| Mã | Khi nào | FE nên làm |
|---|---|---|
| 400 | Chưa đủ điều kiện, tỉ số sai luật môn, không có tỉ số nào chờ trả lời | Hiện `message` |
| 403 | Không phải đấu thủ của trận hoặc đội trưởng | Hiện `message` |
| 409 | Người khác vừa thao tác trên trận. **Cũng áp dụng cho `PUT /score`** | Tải lại trận rồi cho thao tác lại |
