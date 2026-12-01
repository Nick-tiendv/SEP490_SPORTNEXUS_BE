# Hướng dẫn FE: Điểm danh giải theo từng trận, nhân sự điểm danh

> Cập nhật BE ngày 01/12/2026. Thay phần điểm danh trong `FE_GIAI_DU_NGUOI_CHECKIN` (mục 3, 4) và mục 10 của `FE_VIEC_CAN_LAM`.
> Cần 2 migration mới: `TournamentMatchCheckIn` (cột `CheckInLogs.BracketMatchId`) và `MatchCheckInReminder` (cột `BracketMatches.CheckInRemindedAt`).

## 1. Tóm tắt thay đổi

| # | Trước | Bây giờ |
|---|---|---|
| 1 | Mỗi vé điểm danh **1 lần cho cả giải** | Điểm danh **từng trận**, mỗi trận 1 mã QR riêng (`TM-...`) |
| 2 | Trọng tài, BTC, Admin điểm danh | BTC, Admin, **nhân sự điểm danh** (vai trò `CHECKIN`). Trọng tài chỉ nhập điểm trận được phân công |
| 3 | Chủ sân quét được vé giải của mọi giải tại cơ sở | Giải do người khác tổ chức: chủ sân quét bị chặn (400). Giải chủ sân tự tổ chức: quét bình thường |
| 4 | `isCheckedIn` của vé = đã điểm danh (làm mờ mã mãi) | `isCheckedIn` = đã điểm danh **trận hiện tại**; trận đó xong thì mã dùng lại cho trận sau |
| 5 | Không nhắc trận | Còn 60 phút tới giờ trận: người thi đấu 2 bên nhận thông báo "Trận đấu sắp bắt đầu" |

Vắng quá 15 phút sau giờ trận (bên kia đã điểm danh trận) vẫn tự bị xử thua, trừ 10 Fair Play như cũ, nhưng giờ tính theo điểm danh **của trận đó**.

## 2. Nhân sự điểm danh (`CHECKIN`)

- Thêm như nhân sự khác, `role: "CHECKIN"`. **Bắt buộc có tài khoản** (`accountId` hoặc `usernameOrEmail`), thiếu → 400.
- **Tối đa số sân × 2** mỗi giải. Số sân = số sân nhiều nhất trong 1 buổi của "Lịch sân cần dùng" (`requestedSchedule`); giải không có lịch sân thì lấy số sân con cùng môn đang hoạt động của cơ sở. Vượt → 400 "Tối đa N nhân sự điểm danh (số sân × 2)."
- **Nhập ngay ở form tạo giải**: `POST /api/v1/tournaments` thêm trường `staffs` (mỗi phần tử cùng dạng body thêm nhân sự):

```json
"staffs": [
  { "role": "CHECKIN", "usernameOrEmail": "bandiemdanh01@gmail.com" },
  { "role": "REFEREE", "fullName": "Nguyễn Văn A", "phone": "0912345678" }
]
```

- Vẫn thêm / sửa / xóa sau khi tạo qua `POST|PUT|DELETE /api/v1/tournaments/{id}/staff`.
- Nhân sự điểm danh tìm giải của mình qua `GET /api/v1/tournaments/my-staff-matches` (`staffRole = "CHECKIN"`, kèm có mặt từng bên, mục 5).

## 3. Vé của người chơi: mã QR từng trận

Các API sau có thêm danh sách trận, mỗi trận 1 mã:

| API | Trường mới |
|---|---|
| `GET /api/v1/tournaments/{id}/qr-ticket` | `matches[]` |
| `GET /api/v1/tournaments/my-registrations` | `matches[]` (chỉ vé của chính người đăng nhập; vé của đồng đội rỗng) |
| `GET /api/v1/checkin/my-tickets` (vé `TOURNAMENT`) | `matches[]` |
| `GET /api/v1/tournaments/my-matches` | `qrCode`, `isCheckedIn` trên từng trận |

Mỗi phần tử `matches[]`:

| Trường | Ý nghĩa |
|---|---|
| `matchId`, `roundName`, `groupName`, `opponentName` | Trận và đối thủ |
| `courtName`, `startTime`, `endTime` | Ca của trận (giờ Việt Nam); null khi trận chưa xếp ca |
| `qrCode` | Mã QR của trận (`TM-...`); null khi trận đã xong / giải bị hủy / vé chưa thanh toán |
| `isCheckedIn` | Đã điểm danh trận này |
| `status` | `ACTIVE` (chờ điểm danh) · `CHECKED_IN` · `FINISHED` · `CANCELLED` |

**FE cần làm:**
- Màn vé giải: vẽ 1 QR cho mỗi trận trong `matches` (hoặc chỉ trận sắp tới). `status = CHECKED_IN` thì làm mờ + nhãn "Đã điểm danh"; `FINISHED` / `CANCELLED` thì ẩn QR. Trận `startTime = null` hiện "Chưa xếp lịch".
- Mã cũ `qrCode` (`TN-...`) của vé vẫn quét được: BE tự chọn trận chưa xong sớm nhất mà vé chưa điểm danh. Cờ `isCheckedIn` của vé giờ chỉ là "đã điểm danh trận hiện tại", nên FE cũ làm mờ mã theo cờ này vẫn đúng.
- Khi nhận thông báo "Đã điểm danh giải đấu" (giữ nguyên tiêu đề) thì tải lại vé. Nội dung thông báo nêu tên vòng của trận vừa điểm danh.
- Thông báo mới "Trận đấu sắp bắt đầu" (60 phút trước giờ trận, mỗi trận 1 lần): mở màn vé giải.

## 4. Điểm danh (BTC / Admin / nhân sự điểm danh)

### 4.1 Kiểm tra mã trước (mới)
`POST /api/v1/tournaments/{id}/check-in/preview` · cùng body với điểm danh · không ghi gì.

- Nhận ra vé: **200** kèm `canCheckIn`, `reason` (lý do chưa điểm danh được), `fullName`, `avatarUrl` (đối chiếu đúng người), `teamName`, `matchId`, `roundName`, `startTime`, `courtName`.
- Không có quyền: 403. Mã sai / hết hạn: 400. Không tìm thấy người tham gia: 404.

Mã `TM-` là mã cố định, nên **luôn hiện ảnh đại diện từ preview để so với người đứng trước bàn**, rồi mới bấm Điểm danh.

### 4.2 Điểm danh
`POST /api/v1/tournaments/{id}/check-in`

```json
{ "qrCode": "TM-..." }
{ "participantId": "...", "matchId": "..." }
```

- `qrCode`: mã của trận (`TM-...`), hoặc mã vé cũ `TN-...`.
- Nhập tay: `participantId` + `matchId` (nên gửi `matchId` khi bấm từ màn trận). Bỏ `matchId` thì BE chọn trận chưa xong sớm nhất đã xếp ca mà người đó chưa điểm danh.
- Response 200 thêm `avatarUrl`, `matchId`, `roundName`, `startTime`, `courtName`.

| Trường hợp | Mã | Message |
|---|---|---|
| Không phải BTC / Admin / nhân sự điểm danh (kể cả trọng tài) | 403 | Chỉ Ban tổ chức, Quản trị viên hoặc nhân sự điểm danh của giải mới được điểm danh. |
| Mã `TM-` sai chữ ký / của giải khác | 400 / 404 | Mã QR không hợp lệ hoặc đã hết hạn... / Không tìm thấy thông tin đăng ký... |
| Chưa có trận nào được xếp lịch | 400 | Đấu thủ / đội chưa có trận nào được xếp lịch để điểm danh. |
| Trận chưa xếp ca | 400 | Trận đấu chưa được xếp lịch, chưa thể điểm danh. |
| Sớm hơn 45 phút trước giờ trận | 400 | Chưa tới giờ check-in: mở từ 45 phút trước trận (...). |
| Đã điểm danh trận này | 400 | Người tham gia này đã được điểm danh cho trận này trước đó. |
| Trận đã có kết quả | 400 | Trận đấu đã kết thúc, không thể điểm danh. |

Giải đội: mỗi thành viên có vé riêng, quét từng người. Đội được tính có mặt khi ít nhất 1 thành viên đã điểm danh trận; Elo cá nhân chỉ tính cho thành viên đã điểm danh trận đó (không ai điểm danh thì tính cả đội).

## 5. Màn BTC / nhân sự: ai đã có mặt ở từng trận

| API | Trường mới |
|---|---|
| `GET /api/v1/tournaments/{id}/bracket` | `participant1CheckedIn`, `participant2CheckedIn` trên mỗi trận |
| `GET /api/v1/matches/{matchId}` (chi tiết trận) | `participant1CheckedIn`, `participant2CheckedIn` |
| `GET /api/v1/tournaments/my-staff-matches` | `participant1CheckedIn`, `participant2CheckedIn` |
| `GET /api/v1/tournaments/{id}/participants` | `isCheckedIn` đổi nghĩa: đã điểm danh **trận hiện tại** của người đó |

Màn điểm danh tay nên đi từ danh sách trận (có `matchId`) thay vì danh sách người tham gia.

## 6. Chủ sân quét vé giải (`POST /api/v1/checkin/scan`, `/preview`)

- Giải do người khác tổ chức: 400 "Bạn không thể check-in cho người dùng này vì người này tham gia giải đấu và Ban tổ chức là người có thẩm quyền check-in." (preview: 200 với `canCheckIn = false`, `reason` như trên).
- Giải chủ sân tự tổ chức: quét mã `TM-` / `TN-` bình thường, điểm danh theo trận như mục 4.

## 7. Lịch sử check-in của người chơi

`GET /api/v1/checkin/history`: dòng `TOURNAMENT` giờ là 1 dòng mỗi trận, thêm `matchId`, `roundName`; `startTime`, `endTime`, `courtName` lấy theo ca của trận (lượt điểm danh cả giải cũ vẫn để trống).

## 8. Lưu ý khi triển khai

- Chạy 2 migration trên DB thật trước khi bật BE mới.
- Giải đang diễn ra lúc đổi: người đã điểm danh kiểu cũ (cả giải) cần được quét lại ở từng trận. Họ **không bị tự xử thua** chỉ vì chưa quét theo trận; BTC tự xử lý trận đó.
- Số "trận đã chơi" trên hồ sơ và ngưỡng người đánh giá mới của Fair Play đếm theo lượt check-in, nên giờ mỗi trận giải tính 1 lượt (trước đây cả giải tính 1).
