# Luồng giải đấu hiện tại (BE SportNexus)

> Ngày viết: 21/12/2026 · Nhánh: `feature/SCRUM-40-Fix-LFG-Cancel-Booking`
> Mục đích: chụp lại luồng giải đấu **đang chạy trong code BE** để làm mốc so sánh với bản đề xuất "Luồng giải đấu mới SportNexus". Tài liệu chỉ mô tả, không sửa code.
> Mọi mốc thời gian dưới đây là **mặc định**; Admin đổi được trong Cài đặt hệ thống (nhóm Tournament), đổi là áp dụng ngay.

---

## 1. Tổng quan

| Chặng | Việc chính | Ai làm |
|---|---|---|
| 1. Tạo giải | Điền form, chọn ca sân tại **1 cơ sở**, giữ ca + giữ tiền thuê | Ban tổ chức (chủ sân hoặc người chơi đủ điều kiện) |
| 2. Duyệt | Duyệt / từ chối trong 24h, quá hạn tự từ chối | Admin |
| 3. Đăng ký | Người chơi / đội đăng ký, lệ phí bị đóng băng trong ví | Người chơi, đội trưởng |
| 4. Chốt danh sách | Hết hạn đăng ký; thiếu người thì BTC chọn hủy / gia hạn / vẫn đá | Hệ thống + BTC |
| 5. Bốc thăm & sơ đồ | (Đôi ngẫu nhiên) ghép cặp; sinh sơ đồ, giải chuyển `IN_PROGRESS` | BTC |
| 6. Xếp lịch & nhân sự | Xếp trận vào ca / tự đặt giờ / tự xếp 1 lần; phân trọng tài | BTC |
| 7. Ngày thi đấu | Nhắc trước 60', điểm danh QR theo trận, xử thua vắng mặt, nhập tỉ số, tự đẩy người thắng lên vòng sau | Nhân sự điểm danh, trọng tài, BTC, hệ thống |
| 8. Sau trận | Khiếu nại kết quả (15'), Elo tính sau khi hết hạn khiếu nại | Người chơi, trọng tài, BTC, Admin |
| 9. Kết thúc | Nhập chung kết → `FINISHED`, quyết toán lệ phí, trả ca chưa dùng | Hệ thống |

Trạng thái giải (`TournamentStatus`): `OPEN` → `IN_PROGRESS` → `FINISHED`, hoặc `CANCELLED` ở bất kỳ bước nào trước khi xong.
Trạng thái duyệt (`ApprovalStatus`): `PENDING_ADMIN` → `APPROVED` | `REJECTED` (`PENDING_OWNER` chỉ còn ở dữ liệu cũ).
Trạng thái trận (`BracketMatch.Status`): chỉ có `SCHEDULED` và `FINISHED`. Loại kết quả: `NORMAL`, `WALKOVER`, `RETIRED`, `DRAW` (hòa, chỉ vòng bảng bóng đá).

```
Tạo giải ──► PENDING_ADMIN ──(Admin duyệt ≤24h)──► APPROVED + OPEN (nhận đăng ký)
   │                 └─(từ chối / quá hạn / BTC rút)─► REJECTED, trả ca, hoàn 100% tiền thuê
   ▼
Hết hạn đăng ký ── đủ người ──► BTC sinh sơ đồ ──► IN_PROGRESS ──► nhập chung kết ──► FINISHED
        └─ thiếu người ─► BTC chọn trong 24h: CANCEL | EXTEND | CONTINUE (không chọn = tự hủy)
```

---

## 2. Tạo giải

API: `POST /api/v1/tournaments` (`TournamentService.CreateTournamentAsync`). Hỗ trợ khi chọn ca: `GET /api/v1/tournaments/court-availability`.

**Ai được tạo**
- Chủ sân tạo tại cơ sở của mình, hoặc người chơi tổ chức tại cơ sở của người khác.
- Người không phải chủ sân: phải đã eKYC, đủ điểm Fair Play tổ chức (mặc định ≥ 80), và **bắt buộc nộp hợp đồng thuê sân** đã ký với chủ sân (`contractFileUrl`). Chủ sân **không có bước bấm đồng ý** trong app, chỉ nhận thông báo "có giải đăng ký tại cơ sở của bạn" và báo Admin nếu không có thỏa thuận.
- Bị chặn khi: đang bị cấm tổ chức (hủy giải nhiều lần), Fair Play dưới ngưỡng, đang có ≥ 2 giải chờ duyệt, cơ sở chưa duyệt / bị khóa / tạm ngưng, chủ sân bị khóa.

**Nội dung form**
- **1 cơ sở** (`FacilityId`), 1 môn (`CategoryId`), 1 loại bảng: `SINGLES`, `PREMADE_TEAMS`, `RANDOM_DOUBLES`. Môn đồng đội (bóng đá, bóng rổ) chỉ được `PREMADE_TEAMS`; nội dung đôi môn vợt là đội 2 người.
- Thể thức môn (`SportFormat`, Admin cấu hình sẵn): BTC chọn một, hệ thống **chụp lại** vào `SportFormatJson` nên Admin sửa thể thức sau đó không ảnh hưởng giải.
- Thể thức sơ đồ (`DefaultBracketFormat`): `KNOCKOUT` | `ROUND_ROBIN` | `GROUP_KNOCKOUT`, chốt luôn lúc tạo (có thể bỏ trống để chọn khi sinh sơ đồ).
- Cấp độ `Tier`: `AMATEUR` (không xét Elo, bốc ngẫu nhiên) | `SEMI_PRO` | `PRO` (xét Elo, xếp hạt giống). Có `MinRating`, `MaxRating`, `MinRatedMatches`.
- Mục đích `Purpose`: `EXCHANGE`, `COMMERCIAL`, `DEVELOPMENT`, `INTERNAL` (giải nội bộ: không công khai, chỉ vào qua lời mời, BTC được tự thi đấu).
- Ngày bắt đầu / kết thúc (tối đa 30 ngày), hạn đăng ký (mặc định = bắt đầu − 48h), số đấu thủ tối thiểu / tối đa, lệ phí, giải thưởng (**chỉ hiển thị**, BTC tự trao ngoài app), ảnh, điều lệ, hồ sơ (điều lệ, danh sách BTC, kế hoạch, hợp đồng), nhân sự ban đầu.
- `requestedSchedule[{date, session, courtIds/courtSlotIds}]`: các ca muốn giữ. Ca sớm nhất được chọn = lúc gửi + 24h duyệt + 24h nhận đăng ký tối thiểu + 48h (tức khoảng 96h).

**Khi gửi form (một giao dịch)**
1. Lưu giải `PENDING_ADMIN`, hạn duyệt = bây giờ + 24h.
2. Giữ ngay các ca đã chọn (khóa dòng, ai giữ trước được trước). Có ca vừa bị người khác đặt thì trả 409, không tạo giải.
3. BTC không phải chủ sân: **tạm giữ tiền thuê** các ca trong ví BTC (`TournamentCourtRental`, trạng thái `HELD`).
4. Thông báo Admin (cần duyệt trước hạn), chủ sân (nếu BTC là người ngoài), nhân sự được thêm.

Chủ sân / Admin còn có thể giữ hoặc trả thêm khung giờ cho giải: `POST /{id}/court-blocks`, `POST /{id}/court-blocks/release`. Lịch sân của giải: `GET /{id}/court-schedule`.

---

## 3. Admin duyệt

API: `PATCH /api/v1/admin/tournaments/{id}/approve | reject` (`AdminTournamentService`).

- **Duyệt**: giải thành `APPROVED`, hiện công khai và nhận đăng ký. Giải cũ chưa giữ ca thì khóa các ca còn trống lúc duyệt; ca đã có người đặt trả về trong `conflicts`.
- **Từ chối** (bắt buộc lý do): trả ca, hoàn 100% tiền thuê đang giữ.
- **Quá 24h chưa duyệt** hoặc **quá hạn đăng ký khi vẫn chờ duyệt**: job tự từ chối, trả ca, hoàn tiền thuê, báo BTC.
- BTC tự rút yêu cầu khi đang chờ: `POST /{id}/withdraw-request` (hoàn 100%).
- Admin còn: khóa / mở khóa giải vi phạm, hủy hộ (mặc định hoàn 100% tiền thuê ca chưa đá cho BTC), xem thống kê, chốt giải quá hạn.

---

## 4. Đăng ký

API: `POST /{id}/join?teamId=` (`RegisterCoreAsync`), lời mời: `POST /{id}/invitations`, `POST /invitations/{id}/respond`.

**Điều kiện**
- Giải `APPROVED`, `OPEN`, không bị khóa, chưa hết hạn đăng ký, chưa đủ suất (khóa dòng giải để không vượt `MaxParticipants`).
- Người chơi đã làm khảo sát trình độ (có Elo cá nhân của môn); đăng ký theo đội thì cả đội phải có.
- `SEMI_PRO` / `PRO`: Elo nằm trong `MinRating`–`MaxRating`, đủ số trận đã tính Elo.
- `SINGLES`: cá nhân, không chọn đội. `PREMADE_TEAMS`: đội trưởng đăng ký cho cả đội, đội đúng môn, đủ số người, không bị khóa, mỗi người chỉ ở 1 đội trong 1 bảng. `RANDOM_DOUBLES`: cá nhân đăng ký lẻ, chờ bốc thăm.
- Giải `INTERNAL`: chỉ qua lời mời. Giải khác: BTC không tự đăng ký giải của mình.

**Tiền**: lệ phí bị trừ khỏi số dư và **đóng băng** (`FrozenBalance`) trong ví người trả. Sau đó hệ thống gửi email vé có mã QR cho từng thành viên (email đã xác thực).

**Rút đăng ký** (`POST /{id}/cancel`): chỉ khi giải còn `OPEN`. Trước hạn đăng ký hoàn 100% về đúng ví đã trả; sau hạn vẫn rút được nhưng không hoàn. Đội: chỉ đội trưởng / người đã trả được rút cho cả đội. Đôi ngẫu nhiên đã bốc thăm thì không tự rút được.

BTC loại người thi đấu: `DELETE /{id}/participants/{participantId}` (kèm lý do).

---

## 5. Chốt danh sách khi hết hạn đăng ký

Job `ProcessRegistrationDeadlinesAsync`:
- Đủ `MinParticipants` (mặc định 2): không làm gì, chờ BTC sinh sơ đồ.
- Thiếu người: đặt hạn quyết định = bây giờ + 24h, báo BTC. BTC gọi `POST /{id}/registration-decision`:
  - `CANCEL`: hủy, hoàn 100% lệ phí, **không tính vi phạm** cho BTC; tiền thuê ca chưa đá hoàn theo mốc hủy đặt sân, tối thiểu 50%.
  - `EXTEND`: gia hạn đăng ký (không sau giờ bắt đầu).
  - `CONTINUE`: vẫn đá với số hiện có (cần ≥ 2).
- Quá 24h BTC không chọn: hệ thống tự hủy như `CANCEL`.

Người quyết định là **BTC** (`OrganizerId`), không phải chủ sân (đã giữ nguyên theo quyết định ngày 01/12).

---

## 6. Bốc thăm và sinh sơ đồ

**Ghép đôi ngẫu nhiên** (`POST /{id}/execute-random-pairing`, chỉ bảng `RANDOM_DOUBLES`, giải `OPEN`): xáo trộn danh sách, ghép từng cặp thành đội tự sinh (`IsAutoGenerated`). Số người lẻ thì báo lỗi.

**Sinh sơ đồ** (`POST /{id}/generate-bracket?format=`, `GenerateBracketAsync`):
1. Khóa dòng giải, kiểm tra còn `OPEN`, chưa có sơ đồ; bảng đôi ngẫu nhiên phải đã ghép xong.
2. Thể thức: lấy thể thức đã chốt lúc tạo; không có thì BTC chọn; không chọn thì gợi ý (≤ 8 đấu thủ: loại trực tiếp; ≥ 9: vòng bảng → loại trực tiếp). Ràng buộc: vòng tròn 3–8 đấu thủ, vòng bảng → loại trực tiếp ≥ 6.
3. Thứ tự đấu thủ (`OrderCompetitorsAsync`):
   - `AMATEUR`: ngẫu nhiên hoàn toàn.
   - `SEMI_PRO` / `PRO`: **xếp hạt giống theo Elo giảm dần** (đội lấy trung bình Elo), bằng Elo thì ngẫu nhiên.
4. Dựng trận:
   - Loại trực tiếp: khung = lũy thừa 2 ≥ số đấu thủ, đặt hạt giống theo kiểu 1 gặp N, 1 và 2 ở hai nửa nhánh; chỗ trống (bye) đặt cạnh hạt giống cao để vào thẳng vòng sau. `MatchIndex` là chỉ số cây nhị phân (1 = chung kết).
   - Vòng tròn: 1 bảng. Vòng bảng → loại trực tiếp: số bảng = ⌈n/4⌉, trận vòng bảng có `MatchIndex` từ 1000.
5. Giải chuyển `IN_PROGRESS` (không nhận đăng ký / rút nữa), báo mọi người tham gia.

Chưa có: luật tránh cùng đội / câu lạc bộ ở vòng đầu, BTC chỉnh tay hạt giống, màn bốc thăm công khai, mã kiểm chứng.

---

## 7. Xếp lịch, sân và nhân sự

**Nhân sự giải** (`/{id}/staff`): BTC tự mang người, app không tìm hay trả thù lao.
- `REFEREE`: nhập tỉ số các trận được phân công, gửi biên bản khiếu nại.
- `CHECKIN`: quét QR điểm danh; bắt buộc có tài khoản, tối đa số sân × 2.
- `OTHER`.

**Phân trọng tài cho trận**: `PUT /api/v1/matches/{id}/officials`.

**Xếp trận vào sân**, ba cách, đều chỉ trong phần sân giải được dùng (ca giữ cho giải, hoặc ca BTC đã đặt và trả tiền tại cơ sở):
1. **Theo ca** — `PUT /matches/{id}/assign-court` với `courtSlotId`: trận chiếm trọn 1 ca. Ca phải trống (không khách, không bảo trì, không trận khác giữ).
2. **Tự đặt giờ** — `PUT /matches/{id}/assign-court` với `courtId + startTime + endTime`, hoặc sửa bằng `PUT /matches/{id}/schedule`: khung giờ nằm trọn trong các ca liền nhau của sân, không chồng trận khác trên sân, đấu thủ và trọng tài không bị trùng giờ. 1 ca chứa được nhiều trận, 1 trận trải được qua nhiều ca. Khóa dòng sân để 2 lượt xếp cùng lúc không chồng nhau.
3. **Tự xếp** — `POST /{id}/auto-schedule` `{matchMinutes?, startFrom?, breakMinutes?}` (`AutoScheduleAsync`): xếp **một lần** mọi trận chưa có ca:
   - Không có `matchMinutes`: lấy thời lượng ước tính theo thể thức; giải không có thể thức thì mỗi trận 1 ca.
   - Có `matchMinutes`: gộp các ca liền nhau thành đoạn, nhét trận vào chỗ trống sớm nhất, có `breakMinutes` giữa 2 trận trên cùng sân.
   - Không trùng giờ trên cùng sân; **mỗi đấu thủ nghỉ tối thiểu 20 phút** giữa 2 trận.
   - Đề xuất trọng tài: người rảnh trong giờ trận và đang ít trận nhất.

Mỗi lần xếp / đổi lịch, hai bên nhận thông báo lịch mới. Đổi sân chỉ sang các sân đã chọn cho giải.

Chưa có: xếp lại tự động khi trận trước kéo dài, trận vòng sau "dự kiến", thời gian di chuyển giữa cơ sở, API danh sách xung đột, lưới kéo thả có kiểm tra lại.

---

## 8. Ngày thi đấu

### 8.1 Nhắc và điểm danh theo trận
- Job `ProcessMatchRemindersAsync`: trận `SCHEDULED`, đủ 2 bên, có sân, bắt đầu trong **60 phút** tới → báo hai bên (cả thành viên đội) mở mã QR của trận. Mỗi trận nhắc 1 lần.
- Điểm danh: `POST /{id}/check-in` (kiểm tra trước: `/check-in/preview`). Người quét: BTC, Admin, hoặc nhân sự `CHECKIN` (trọng tài **không** điểm danh).
  - Nhận mã QR động trên vé (đổi mỗi 30 giây, có chữ ký), mã tĩnh `TN-...`, mã trận `TM-...` hoặc nhập tay `matchId`; bỏ trống thì lấy trận chưa xong sớm nhất đã xếp ca.
  - Điều kiện: đã thanh toán, giải còn diễn ra, trận đã xếp ca, **mở từ 45 phút trước giờ trận**, chưa điểm danh trận này.
  - Preview trả họ tên, ảnh đại diện để đối chiếu đúng người, đúng trận.

### 8.2 Xử thua vắng mặt
Job `ProcessMatchNoShowsAsync`: quá giờ trận **15 phút** (theo thể thức) mà:
- Chỉ 1 bên có mặt (đội: đủ số người tối thiểu theo thể thức) → tự nhập kết quả `WALKOVER` cho bên có mặt, bên vắng bị **−10 Fair Play**.
- Cả hai cùng có mặt hoặc cùng vắng → không tự xử, BTC xử lý tay.

### 8.3 Nhập tỉ số
API: `PUT /api/v1/matches/{id}/score` (`ScoreMatchAsync`).
- **Ai được nhập**: BTC, Admin, hoặc trọng tài có tài khoản được phân công đúng trận đó (quyền trọng tài hết khi giải kết thúc / bị hủy). **Người chơi bình thường không tự nhập tỉ số** ở BE.
- Trọng tài đã nhập thì BTC và trọng tài không sửa được nữa; sai thì đấu thủ khiếu nại.
- Trận phải đủ 2 đấu thủ. `WALKOVER` / `RETIRED` phải chỉ định bên thắng.
- Tỉ số nhập **một lần ở dạng cuối cùng**: danh sách ván / hiệp (`sets[]` hoặc `scoreP1/scoreP2`), kiểm tra theo luật từng môn (ván cho cầu lông, pickleball, tennis; tổng điểm cho bóng đá, bóng rổ; hiệp phụ; luân lưu lưu thành dòng `SetNumber = 99`). Vòng bảng bóng đá được hòa.
- Sửa tỉ số: được khi vòng sau chưa đá xong, vòng bảng chưa kết thúc, chung kết chưa chốt.

### 8.4 Sau khi chốt tỉ số (tự động trong cùng request)
1. Lưu chi tiết điểm, đặt `FinishedAt` (mốc tính hạn khiếu nại), reset mốc Elo nếu là sửa tỉ số.
2. **Loại trực tiếp**: đẩy người thắng vào trận cha trong cây (vị trí P1/P2 theo chỉ số).
3. **Vòng bảng**: không đẩy ai; hết vòng bảng thì kết thúc giải (vòng tròn) hoặc tự sinh vòng loại trực tiếp (số suất = lũy thừa 2 lớn nhất ≤ 2 × số bảng, ưu tiên nhất bảng rồi nhì bảng tốt nhất).
4. Check-out vé cho lượt điểm danh của trận; bên thua bị loại thì check-out khỏi giải.
5. Trả lại ca chưa tới giờ đang giữ riêng cho trận vừa xong (đá sớm).
6. Chung kết xong → xem mục 10.

Chưa có: trạng thái trận `READY / CALLED / IN_PLAY`, gọi người ra sân, tự đẩy trận kế vào sân trống, sự kiện realtime riêng cho trận (SignalR hiện chỉ có thông báo chung, `statusChanged` theo bản ghi, đổi trạng thái ca sân), hai bên tự xác nhận tỉ số, livescore từng điểm.

---

## 9. Khiếu nại kết quả, Elo, Fair Play

### 9.1 Khiếu nại kết quả trận
- Tạo: `POST /api/v1/reports` với `TargetType = MATCH`. Chỉ người thi đấu trận đó (hoặc thành viên đội), trận đã có kết quả, trong **15 phút** sau khi trận kết thúc (giải đặt riêng được `MatchComplaintMinutes`).
- Trọng tài được phân công gửi / cập nhật biên bản: `POST /api/v1/match-complaints/{id}/referee-note`.
- BTC chốt: `POST /api/v1/match-complaints/{id}/decide` (`ACCEPT | REJECT`, bắt buộc ghi chú). Sửa tỉ số khi xử lý khiếu nại dùng luồng `viaComplaint` (được sửa cả tỉ số trọng tài đã nhập).
- Người khiếu nại không đồng ý: `POST /{id}/escalate` lên Admin trong 24h sau quyết định, hoặc khi BTC quá 24h chưa xử lý. Admin đóng qua `POST /api/v1/reports/admin/{id}/resolve`.
- Danh sách cho BTC: `GET /{id}/match-complaints`; BTC xử lý nhanh: `POST /api/v1/match-complaints/{complaintId}/resolve`.

### 9.2 Elo
Job `ProcessPendingRatingsAsync`: trận `FINISHED`, hết hạn khiếu nại, không còn khiếu nại mở, giải không bị hủy → cộng / trừ Elo (`EloRules`):
- `E_A = 1 / (1 + 10^((R_B − R_A)/400))`, `Δ = K × (S_A − E_A)`.
- K: vòng bảng 30, loại trực tiếp 35, chung kết 40. Elo tạm tính: 5 trận đầu × 2, trận 6–10 × 1.5.
- Trận đội: Elo đội tính đủ K, Elo cá nhân từng thành viên tính nửa K.
- Elo theo từng môn (`SportRating`), khởi đầu từ khảo sát (1000–1600).

`EloRules` đã có hàm xác suất thắng kỳ vọng nhưng **chưa trả ra API chi tiết trận** để hiển thị % thắng.

### 9.3 Fair Play
- Vắng trận giải: −10 (tự động khi xử thua).
- BTC tự hủy giải đã duyệt, đã có người đăng ký: −20 và tính 1 lần vi phạm; 2 lần trong 60 ngày bị cấm tổ chức 90 ngày.
- Fair Play < 80: không được tạo giải.

---

## 10. Kết thúc, hủy và quyết toán

**Kết thúc bình thường** (nhập tỉ số chung kết / hết vòng tròn):
- Giải `FINISHED`, báo mọi người tham gia.
- Quyết toán: lệ phí đang đóng băng chuyển cho BTC **trừ phí nền tảng** (cùng % với đặt sân). Giải cũ còn quỹ thưởng trong ví thì trả thưởng tự động (đơn: cho VĐV; đội: chia đều thành viên). Giải mới thưởng chỉ hiển thị.
- Ca sân chưa đá:
  - BTC là chủ sân: mở lại cho khách đặt.
  - BTC là người ngoài: **vẫn giữ cho giải, không hoàn tiền thuê**, tiền về chủ sân khi tới giờ từng ca (quyết định ngày 10/12).

**Tiền thuê sân** (job `ProcessRentalPayoutsAsync`): ca đá xong thì chuyển tiền thuê cho chủ sân (trừ phí nền tảng). Cơ sở bị Admin khóa thì ca qua giờ hoàn 100% cho BTC.

**Giải quá ngày kết thúc mà chưa xong** (job `ProcessOverdueTournamentsAsync`):
- Quá 24h: nhắc BTC nhập kết quả.
- Quá 48h: trả ca, chốt tiền thuê, chờ Admin chọn `POST /api/v1/admin/tournaments/{id}/settle-overdue`: `PAY_ORGANIZER` (lệ phí về BTC, giải `FINISHED`) hoặc `REFUND_PLAYERS` (hoàn 100% người chơi, giải `CANCELLED`).

**Hủy giải** (`PATCH /{id}/cancel-tournament`, Admin: `PATCH /admin/tournaments/{id}/cancel`): hoàn lệ phí đang giữ, trả quỹ thưởng (giải cũ), trả ca. Tiền thuê ca chưa đá: Admin hủy hộ hoàn 100%; BTC / hệ thống hủy hoàn theo mốc hủy đặt sân (thiếu người: tối thiểu 50%). Hủy khi còn ≤ 7 ngày tới ngày bắt đầu thì báo khẩn chủ sân + Admin. Giải bị hủy không tính Elo.

**Xóa giải** (`DELETE /{id}`, xóa mềm): chỉ khi chưa có ai đăng ký còn hiệu lực hoặc giải đã hủy.

---

## 11. Job nền

`TournamentWorker` chạy mỗi **5 phút** (`Tournament:JobIntervalMinutes`), gọi `ProcessDueAsync` theo thứ tự:

| # | Job | Việc |
|---|---|---|
| 1 | `ProcessExpiredApprovalsAsync` | Giải chờ duyệt quá hạn → tự từ chối, trả ca, hoàn tiền thuê |
| 2 | `ProcessRegistrationDeadlinesAsync` | Hết hạn đăng ký mà thiếu người → hỏi BTC; quá hạn quyết định → tự hủy |
| 3 | `ProcessMatchRemindersAsync` | Nhắc mở QR trước trận 60' |
| 4 | `ProcessMatchNoShowsAsync` | Quá 15' chỉ 1 bên có mặt → xử thua, −10 Fair Play |
| 5 | `ProcessPendingRatingsAsync` | Hết hạn khiếu nại → tính Elo |
| 6 | `ProcessRentalPayoutsAsync` | Ca đá xong → trả tiền thuê cho chủ sân |
| 7 | `ProcessOverdueTournamentsAsync` | Quá ngày kết thúc 24h nhắc, 48h chuyển Admin chốt |

Không có job nào chạy theo sự kiện "trận vừa xong" để chọn trận kế hay gọi người ra sân.

---

## 12. Mốc thời gian mặc định (Admin đổi được)

| Mốc | Mặc định |
|---|---|
| Hạn Admin duyệt | 24 giờ |
| Thời gian nhận đăng ký tối thiểu | 24 giờ |
| Hạn đăng ký khi không nhập | Bắt đầu − 48 giờ |
| Ca sớm nhất chọn được khi tạo giải | ≈ 96 giờ sau lúc gửi |
| BTC quyết định khi thiếu người | 24 giờ |
| Nhắc trước trận | 60 phút |
| Mở điểm danh trước trận | 45 phút |
| Chờ bên vắng trước khi xử thua | 15 phút |
| Hạn khiếu nại kết quả | 15 phút |
| Hạn BTC xử lý / chuyển Admin khiếu nại | 24 giờ |
| Nghỉ tối thiểu giữa 2 trận của 1 đấu thủ | 20 phút |
| Giải kéo dài tối đa | 30 ngày |
| Số giải chờ duyệt tối đa / BTC | 2 |
| Fair Play tối thiểu để tổ chức | 80 |
| Nhắc / báo Admin khi giải quá ngày kết thúc | 24 giờ / 48 giờ |

---

## 13. Đối chiếu nhanh với bản "Luồng giải đấu mới"

Những điểm bản đề xuất mô tả khác với code BE hiện tại, nên chỉnh lại trước khi chia việc:

| Bản đề xuất nói | Code BE hiện tại |
|---|---|
| "Bốc thăm hiện ngẫu nhiên hoàn toàn" | Chỉ giải `AMATEUR` ngẫu nhiên. `SEMI_PRO` / `PRO` **đã xếp hạt giống theo Elo** (1 và 2 ở hai nửa nhánh). Còn thiếu: chỉnh tay, luật tránh cùng đội, bốc thăm công khai. |
| Xếp lịch có ràng buộc: thêm `minRestMinutes`, chặn trùng giờ người chơi | Auto-schedule **đã** chặn trùng giờ trên sân, đã giữ nghỉ tối thiểu 20 phút / đấu thủ (Admin cấu hình), đã có `breakMinutes`. Tự đặt giờ tay cũng đã chặn trùng giờ đấu thủ và trọng tài. Còn thiếu: thời gian di chuyển, API xung đột, dời lịch tự động. |
| "updateMatchScore phía người chơi" đã có, chỉ cần thêm xác nhận | BE chỉ cho BTC, Admin, trọng tài được phân công nhập. Người chơi **chưa** tự gửi tỉ số; tính năng 6 phải thêm cả quyền gửi lẫn `PENDING_CONFIRM`. Kiểm tra "đã điểm danh mới gửi" hiện chỉ nằm ở FE. |
| Chủ sân đối tác "bấm đồng ý" giữ sân | Hiện không có bước chủ sân đồng ý; thay bằng hợp đồng thuê sân nộp kèm form + Admin duyệt. Giải xuyên sân cần đổi `Tournament.FacilityId` (1 cơ sở) thành quan hệ nhiều cơ sở, và tiền thuê đang tính theo 1 chủ sân. |
| Kiểm tra sức chứa sân làm hoàn toàn ở FE | Đúng, BE không có. Lưu ý: số trận loại trực tiếp có bye vẫn là n − 1; vòng bảng → loại trực tiếp số bảng = ⌈n/4⌉, vòng trong = lũy thừa 2 ≤ 2 × số bảng. |
| % thắng: BE trả Elo hai bên trong chi tiết trận | Chưa trả. `EloRules` đã có hàm xác suất kỳ vọng, có thể tái dùng ở BE. |
| Auto-Run: trạng thái `READY / CALLED / IN_PLAY` | Trận chỉ có `SCHEDULED / FINISHED`. Việc đẩy người thắng lên vòng sau đã chạy ngay trong request nhập điểm, là chỗ móc "chọn trận kế" vào. |
| Trung tâm sự cố: "quá 10 phút chưa điểm danh" | Hiện là 15 phút và **tự xử thua luôn** (không chờ BTC duyệt). Cả hai bên vắng / cùng có mặt thì không có cảnh báo nào cho BTC. |
| Trọng tài: chặn xung đột lợi ích | Chưa có. Hiện chỉ đề xuất người rảnh và ít trận nhất. |

---
---

# PHẦN II — ĐỀ XUẤT TÍNH NĂNG MỚI (CHƯA CODE)

> Phần I (mục 1–13) ở trên mô tả code hiện tại và giữ nguyên. Phần II là thiết kế đề xuất, gồm toàn bộ 11 tính năng của bản "Luồng giải đấu mới", phần "Ngày hội đa môn", và các tính năng bổ sung để hệ thống đủ sâu về nghiệp vụ.
> Tính năng được đánh số **F1–F18 theo thứ tự nên làm** (tính năng sau dựa trên tính năng trước). Mỗi tính năng viết theo cùng một khung: mục tiêu, luồng, quy tắc, dữ liệu, API, realtime, job, ngoại lệ, cài đặt, tiêu chí nghiệm thu.
> Tên bảng, trường, API là **đề xuất**, nhóm BE chốt lại khi code.

## II.0 Nguyên tắc chung cho mọi tính năng mới

1. **Không phá giải đang chạy.** Giải cũ mặc định `RunMode = FIXED_SCHEDULE`, `ScoreMode = REFEREE_ONLY`: hành vi giống hệt Phần I. Trạng thái trận mới chỉ dùng khi giải bật chế độ mới.
2. **Mọi mốc thời gian, tỉ lệ, số tiền đều là cài đặt Admin** (nhóm Tournament trong Cài đặt hệ thống), áp dụng ngay, đúng như các mốc hiện có. Giá trị trong tài liệu là mặc định.
3. **Ghi nhận, không xóa.** Tỉ số, sự kiện trận, quyết định phân xử, bốc thăm đều lưu dạng bản ghi nối tiếp (append-only), có người làm và thời điểm.
4. **Chống gửi trùng.** Mọi thao tác từ điện thoại tại sân (bấm điểm, gửi tỉ số, điểm danh, xác nhận) mang `clientEventId`; gửi lại cùng mã trả kết quả cũ, không ghi hai lần (mạng sân hay chập chờn).
5. **Khóa đúng chỗ.** Thao tác tranh nhau tài nguyên (gọi trận vào sân, gán trọng tài, bốc thăm, phân xử) khóa theo giải (`pg_advisory_xact_lock`) hoặc khóa dòng sân / trận, giống cách `ScheduleMatchTimeAsync` đang khóa dòng sân.
6. **Realtime qua `NotificationHub` sẵn có**, thêm nhóm theo giải (`tournament:{id}`), theo trận (`match:{id}`), theo sân (`court:{id}`). Mọi sự kiện realtime đều có API đọc lại trạng thái đầy đủ để màn hình vào muộn / mất kết nối đồng bộ lại.
7. **Thông báo kép.** Việc gấp (gọi ra sân, chờ xác nhận tỉ số, sự cố nghiêm trọng) gửi cả SignalR lẫn thông báo đẩy có đường dẫn mở thẳng màn hình cần thao tác.

## II.1 Lộ trình và phụ thuộc

| # | Tính năng | Giai đoạn | Dựa trên | Độ khó | Nguồn |
|---|---|---|---|---|---|
| F1 | Vòng đời trận mới (máy trạng thái) | 1. Nền móng | — | Cao | Bổ sung |
| F2 | Nhật ký sự kiện trận và lịch sử tỉ số | 1. Nền móng | F1 | Trung bình | Bổ sung |
| F3 | Tỉ số hai bên xác nhận | 2. Ngày thi đấu | F1, F2 | Cao | Đề xuất 6 |
| F4 | Bàn điều phối Auto-Run | 2. Ngày thi đấu | F1, F3 | Rất cao | Đề xuất 5 |
| F5 | Trung tâm sự cố | 2. Ngày thi đấu | F1, F4 | Cao | Đề xuất 8 |
| F6 | Livescore từng pha và màn hình sân | 2. Ngày thi đấu | F2, F3 | Rất cao | Đề xuất 7 |
| F7 | Trọng tài: cân tải, xung đột lợi ích, chấm trọng tài | 2. Ngày thi đấu | F4 | Trung bình | Đề xuất 9 |
| F8 | Kỷ luật theo luật môn (thẻ phạt, treo giò) | 2. Ngày thi đấu | F6 | Trung bình | Đề xuất (đa môn) |
| F9 | Kiểm tra sức chứa sân | 3. Chuẩn bị | — | Thấp | Đề xuất 3 |
| F10 | Bộ xếp lịch có ràng buộc | 3. Chuẩn bị | F1, F9 | Rất cao | Đề xuất 2 |
| F11 | Hạt giống, luật tránh, bốc thăm công khai kiểm chứng được | 3. Chuẩn bị | — | Cao | Đề xuất 4 |
| F12 | Thể thức mới: Swiss, nhánh thua, tranh hạng ba | 3. Chuẩn bị | F1, F11 | Cao | Bổ sung |
| F13 | Danh sách chờ và thay người | 3. Chuẩn bị | — | Trung bình | Bổ sung |
| F14 | Giải xuyên sân | 4. Mở rộng | F10 | Rất cao | Đề xuất 1 |
| F15 | Ngày hội đa môn và bảng tổng sắp | 4. Mở rộng | F10, F14 | Rất cao | Đề xuất (đa môn) |
| F16 | Dự đoán % thắng: trước trận, trong trận, vô địch | 5. Dự đoán | (F6 cho phần trong trận) | Cao | Đề xuất 10 |
| F17 | Báo cáo sau giải và thẻ thành tích | 5. Dự đoán | F2, F4 | Trung bình | Đề xuất 11 |
| F18 | Chế độ mô phỏng giải | 5. Trình diễn | F1–F6 | Rất cao | Bổ sung |

Làm song song được: F9 và phần "trước trận" của F16 không phụ thuộc gì, có thể làm ngay từ giai đoạn 1 (chủ yếu FE). F11, F13 độc lập với ngày thi đấu.

---

## F1. Vòng đời trận mới (máy trạng thái)

**Mục tiêu.** Hiện trận chỉ có `SCHEDULED` và `FINISHED`, nên hệ thống không biết trận nào đang chờ, đang gọi, đang đá hay đang tranh chấp tỉ số. Mọi tính năng ngày thi đấu (F3–F8) cần biết điều đó.

**Chế độ vận hành của giải** (trường mới `Tournament.RunMode`):
- `FIXED_SCHEDULE` (mặc định, giữ như hiện nay): trận có giờ cố định, nhắc, điểm danh, xử thua tính theo giờ trận.
- `ASSISTED`: hệ thống đề xuất trận kế cho từng sân, Ban tổ chức bấm duyệt (F4).
- `AUTO`: hệ thống tự gọi trận (F4).

Đổi chế độ: `FIXED_SCHEDULE` → `ASSISTED/AUTO` được bất kỳ lúc nào trước hoặc trong giải (trận đã xếp giờ trở thành "giờ dự kiến"); `ASSISTED` ↔ `AUTO` đổi tự do; quay về `FIXED_SCHEDULE` chỉ khi không còn trận `CALLED` / `IN_PLAY`.

**Trạng thái trận mới**

| Trạng thái | Ý nghĩa | Sân bị chiếm? |
|---|---|---|
| `PENDING` | Chưa đủ 2 bên (chờ người thắng vòng trước) | Không |
| `SCHEDULED` | Đủ 2 bên, có giờ dự kiến hoặc đang trong hàng chờ | Không |
| `READY` | Đủ điều kiện gọi ngay: hai bên rảnh, đã nghỉ đủ, không bị chặn | Không |
| `CALLED` | Đã gán sân, đã gọi ra sân, đang đếm ngược | Có |
| `IN_PLAY` | Đang thi đấu | Có |
| `SUSPENDED` | Tạm dừng (mưa, chấn thương, sự cố sân) | Tùy chọn giữ sân |
| `SCORE_PENDING` | Một bên đã gửi tỉ số, chờ bên kia xác nhận (F3) | Không (giải phóng sân ngay) |
| `DISPUTED` | Hai bên không khớp tỉ số, chờ phân xử | Không |
| `FINISHED` | Kết quả đã chốt | Không |
| `CANCELLED` | Giải bị hủy / trận bị bỏ | Không |

Trận vòng 1 sinh ra ở `SCHEDULED`; trận vòng sau sinh ra ở `PENDING` và tự lên `SCHEDULED` khi đủ 2 bên. Chế độ `FIXED_SCHEDULE` không dùng `READY` / `CALLED`.

**Bảng chuyển trạng thái**

| Từ → Sang | Điều kiện | Ai / cái gì kích hoạt |
|---|---|---|
| `PENDING` → `SCHEDULED` | Bên thứ hai được đẩy lên từ vòng trước | Hệ thống (lúc chốt trận trước) |
| `SCHEDULED` → `READY` | (ASSISTED / AUTO) cả hai bên không ở trận `CALLED` / `IN_PLAY` / `SUSPENDED` nào (mọi giải), đã nghỉ đủ `MinRestBetweenMatches`, không bị treo giò (F8), không vướng tranh chấp chặn | Bộ điều phối (F4) |
| `READY` → `SCHEDULED` | Mất một điều kiện trên | Bộ điều phối |
| `READY` → `CALLED` | AUTO: bộ điều phối chọn; ASSISTED: BTC duyệt đề xuất; mọi chế độ: BTC gọi tay | F4 |
| `SCHEDULED` → `IN_PLAY` | (FIXED) đủ điểm danh và trọng tài / BTC bấm "Bắt đầu", hoặc tự động khi đến giờ trận và đủ điểm danh | Trọng tài, BTC, hệ thống |
| `CALLED` → `IN_PLAY` | Đủ điểm danh hai bên và trọng tài bấm "Bắt đầu"; không có trọng tài thì tự chuyển sau `TournamentAutoStartAfterCheckInMinutes` (2 phút) | Trọng tài, hệ thống |
| `CALLED` → `FINISHED` (WALKOVER) | Quá hạn gọi, chỉ một bên có mặt (xem F4, F5) | Hệ thống (AUTO) / BTC (ASSISTED) |
| `CALLED` → `SCHEDULED` | Cả hai vắng và BTC chọn "dời xuống cuối hàng chờ"; hoặc BTC hủy lượt gọi | BTC |
| `IN_PLAY` → `SUSPENDED` | Trọng tài / BTC tạm dừng, ghi lý do | Trọng tài, BTC |
| `SUSPENDED` → `IN_PLAY` | Tiếp tục trên cùng sân | Trọng tài, BTC |
| `SUSPENDED` → `CALLED` | Chuyển sang sân khác (giữ nguyên tỉ số đang có) | BTC |
| `IN_PLAY` → `SCORE_PENDING` | Một bên tự báo tỉ số (F3) | Người chơi |
| `IN_PLAY` → `FINISHED` | Trọng tài gửi tỉ số / kết thúc livescore; BTC nhập; RETIRED | Trọng tài, BTC |
| `SCORE_PENDING` → `FINISHED` | Bên kia xác nhận, hoặc hai bên gửi trùng khớp, hoặc hết hạn xác nhận | Người chơi, hệ thống |
| `SCORE_PENDING` → `DISPUTED` | Bên kia gửi tỉ số khác hoặc bấm "Không đồng ý" | Người chơi |
| `DISPUTED` → `FINISHED` | Trọng tài / BTC phân xử | Trọng tài, BTC |
| `FINISHED` → `FINISHED` (sửa) | Xử lý khiếu nại, Admin sửa: tạo bản tỉ số mới (F2) | BTC, Admin |
| bất kỳ chưa chốt → `CANCELLED` | Giải hủy; trận bị loại do rút giải giữa chừng (F13) | Hệ thống |

**Quy tắc ăn theo trạng thái**
- **Đẩy người thắng lên vòng sau, tính bảng xếp hạng, trả ca, check-out** chỉ chạy khi vào `FINISHED` (như hiện nay).
- **Sân được giải phóng** khi trận rời `CALLED` / `IN_PLAY` / `SUSPENDED` (kể cả sang `SCORE_PENDING`) để sân không phải chờ hai bên bấm xác nhận.
- **Điểm danh trận** (chế độ ASSISTED / AUTO) mở khi trận vào `CALLED`, không theo "45 phút trước giờ trận". Chế độ FIXED giữ luật cũ.
- **Xử thua vắng mặt** (ASSISTED / AUTO) tính từ `CallDeadlineAt`, không tính từ giờ trận.

**Dữ liệu mới trên `BracketMatch`:** `CourtId` (gán trực tiếp, không bắt buộc qua ca), `PlannedStart` / `PlannedEnd` (giờ dự kiến), `EtaStart` (giờ dự đoán, F4), `CalledAt`, `CallDeadlineAt`, `ActualStartAt`, `ActualEndAt`, `SuspendedAt`, `SuspendReason`, `BlockedReason`, `IsPinned` (BTC ghim giờ/sân, bộ xếp lịch không đụng), cột phiên bản (`xmin` của PostgreSQL) để chống ghi đè đồng thời.

**API:** `POST /matches/{id}/start`, `POST /matches/{id}/suspend {reason, holdCourt}`, `POST /matches/{id}/resume {courtId?}`, `GET /matches/{id}/transitions` (lịch sử chuyển trạng thái). Mọi chuyển trạng thái đi qua một hàm duy nhất `MatchLifecycle.TransitionAsync(match, to, actor, reason)` kiểm tra bảng trên, ghi sự kiện `STATUS_CHANGED` (F2), phát `matchStatusChanged`.

**Ngoại lệ**
- Trận có một bên được miễn đấu (bye): sinh thẳng `FINISHED` (như hiện nay).
- Chuyển trạng thái không hợp lệ (ví dụ `FINISHED` → `CALLED`): trả 409 kèm trạng thái hiện tại.
- Hai thao tác cùng lúc trên một trận: thao tác sau thấy phiên bản đổi, trả 409 "trận vừa được cập nhật, tải lại".

**Cài đặt:** `TournamentAutoStartAfterCheckInMinutes` = 2.

**Nghiệm thu:** giải cũ chạy y như Phần I; giải ASSISTED / AUTO đi đúng bảng chuyển trạng thái; mọi chuyển trạng thái có bản ghi lịch sử; không còn trận nào ở trạng thái lạ sau khi giải `FINISHED` / `CANCELLED`.

---

## F2. Nhật ký sự kiện trận và lịch sử tỉ số

**Mục tiêu.** Hiện sửa tỉ số là xóa chi tiết điểm cũ rồi ghi đè, nên không biết ai đã nhập gì. Có tự báo tỉ số, khiếu nại, livescore thì phải có dấu vết đầy đủ.

**Dữ liệu mới**
- `MatchEvent` (nối tiếp, không xóa): `Id`, `MatchId`, `Seq` (tăng dần trong từng trận, server cấp dưới khóa dòng trận), `Type`, `PayloadJson`, `ActorAccountId`, `ActorRole` (`PLAYER | REFEREE | ORGANIZER | CHECKIN | ADMIN | SYSTEM`), `ClientEventId` (duy nhất theo trận), `DeviceId`, `OccurredAt` (giờ máy người bấm), `RecordedAt` (giờ server), `SupersededBySeq` (bị hoàn tác bởi sự kiện nào).
- Loại sự kiện: `STATUS_CHANGED`, `CALLED`, `ACK`, `CHECKED_IN`, `STARTED`, `POINT`, `UNDO`, `SERVE_CHANGE`, `SET_END`, `PERIOD_START`, `PERIOD_END`, `GOAL`, `BASKET`, `CARD`, `FOUL`, `SUBSTITUTION`, `TIMEOUT`, `PENALTY_KICK`, `SCORE_SUBMITTED`, `SCORE_CONFIRMED`, `SCORE_DISPUTED`, `SCORE_RESOLVED`, `SCORE_OVERRIDDEN`, `SUSPENDED`, `RESUMED`, `NOTE`.
- `MatchScoreRevision`: `MatchId`, `RevisionNo`, `SetsJson`, `ResultType`, `WinnerId`, `Source` (`REFEREE | SELF_REPORT | CONFIRMED | AUTO_CONFIRMED | DISPUTE_RESOLUTION | COMPLAINT | ADMIN | NO_SHOW_JOB | LIVESCORE`), `CreatedBy`, `Reason`, `CreatedAt`, `IsCurrent`.
- `MatchScoreDetails` giữ nguyên làm **bản chiếu của revision hiện tại**, để bảng xếp hạng, Elo, sơ đồ không phải sửa.

**Quy tắc**
1. Không UPDATE / DELETE `MatchEvent`. Hoàn tác = thêm sự kiện `UNDO` trỏ tới `Seq` bị hoàn tác.
2. Mọi lần chốt hoặc sửa tỉ số tạo một `MatchScoreRevision` mới, đánh dấu bản trước `IsCurrent = false`.
3. Gửi trùng `ClientEventId` trả lại sự kiện đã lưu, mã 200, không tạo bản ghi mới.
4. Thứ tự đúng là `Seq` (server), không phải `OccurredAt`. Sự kiện đến muộn khi trận đã `FINISHED` bị từ chối (trừ Admin), trả 409.
5. Hàng đợi ngoại tuyến trên điện thoại: lưu sự kiện, gửi lại theo thứ tự khi có mạng, hiển thị "đang chờ gửi N sự kiện".

**API:** `GET /matches/{id}/events?afterSeq=` (đồng bộ lại), `GET /matches/{id}/score-history` (các revision, ai, lúc nào, lý do), `POST /matches/{id}/notes` (trọng tài / BTC ghi chú).

**Phân quyền xem:** người thi đấu của trận, nhân sự giải, BTC, Admin xem toàn bộ; khán giả chỉ thấy sự kiện công khai (điểm, bàn thắng, thẻ), không thấy ghi chú, thiết bị, tranh chấp.

**Nghiệm thu:** sửa tỉ số 3 lần thì `score-history` hiện đủ 3 bản cũ + bản hiện tại, có người và lý do; gửi cùng một sự kiện 5 lần chỉ lưu 1.

---

## F3. Tỉ số hai bên xác nhận

**Mục tiêu.** Không cần trọng tài ở mọi sân. Người chơi tự báo tỉ số, bên kia xác nhận; trọng tài / BTC chỉ ra tay khi hai bên không khớp.

**Chế độ báo tỉ số của giải** (trường mới `Tournament.ScoreMode`):
- `REFEREE_ONLY` (mặc định, như hiện nay): chỉ BTC, Admin, trọng tài được phân công.
- `SELF_REPORT`: người chơi tự báo, bên kia xác nhận.
- `HYBRID`: trận có trọng tài được phân công **và trọng tài đã điểm danh trận** thì theo trọng tài; trận không có thì tự báo.

**Ai được gửi:** đấu đơn: chính người thi đấu; đấu đội / đôi: đội trưởng hoặc một thành viên được đội chỉ định "người báo điểm" (mỗi đội 1 người, đổi được trước trận). Người gửi phải đã điểm danh trận đó.

**Luồng**
1. Trận ở `IN_PLAY` (hoặc `CALLED` mà hai bên đã điểm danh đủ thì tự chuyển `IN_PLAY` trước khi nhận tỉ số).
2. Bên A gửi tỉ số (cùng định dạng `UpdateMatchScoreRequest`: các ván / hiệp, loại kết quả, bên thắng) kèm ảnh bảng điểm nếu có. Hệ thống kiểm tra theo luật môn như hiện nay.
3. Trận sang `SCORE_PENDING`, sân được giải phóng, `ConfirmDeadlineAt = now + TournamentScoreConfirmMinutes` (5 phút). Bên B nhận thông báo đẩy + SignalR `scoreSubmitted` mở thẳng màn xác nhận.
4. Bên B chọn:
   - **Xác nhận** → `FINISHED`, revision nguồn `CONFIRMED`.
   - **Gửi tỉ số khác / Không đồng ý** → `DISPUTED`.
   - Không làm gì → hết hạn thì `FINISHED`, revision nguồn `AUTO_CONFIRMED`. Nhắc lần cuối khi còn 2 phút.
5. Nếu hai bên **cùng gửi** và tỉ số trùng nhau → `FINISHED` ngay (nguồn `CONFIRMED`); khác nhau → `DISPUTED`.

**Phân xử tranh chấp**
1. `DISPUTED` tạo sự cố `SCORE_DISPUTE` mức nghiêm trọng (F5), báo trọng tài đang rảnh gần nhất (theo sân) và BTC.
2. Người phân xử (trọng tài được giao, nhân sự `REFEREE` bất kỳ của giải, BTC, Admin) xem hai bản tỉ số, ảnh, nhật ký sự kiện, rồi chốt tỉ số cuối và chọn kết luận: `SIDE_A_CORRECT | SIDE_B_CORRECT | BOTH_WRONG | UNDETERMINED`.
3. Trận `FINISHED`, revision nguồn `DISPUTE_RESOLUTION`, sự kiện `SCORE_RESOLVED` ghi kết luận.
4. Hạn phân xử `TournamentDisputeResolveMinutes` (15 phút); quá hạn sự cố lên mức khẩn và báo lại toàn bộ BTC.

**Ảnh hưởng tới sơ đồ khi đang tranh chấp:** trận kế của hai bên (nếu có) đứng ở `PENDING`, không vào hàng chờ; các trận khác của giải chạy bình thường. BTC có nút "Cho đi tạm" để đẩy bên được đa số bằng chứng ủng hộ lên vòng sau trước; khi phân xử ngược lại, hệ thống đổi người ở trận kế nếu trận kế chưa bắt đầu, còn nếu đã bắt đầu thì chặn và báo BTC xử lý tay.

**Khiếu nại sau khi chốt**
- Chốt bằng **xác nhận chủ động** của hai bên: không nhận khiếu nại kết quả thông thường (đã đồng ý); chỉ nhận loại "gian lận" kèm bằng chứng, vẫn trong hạn 15 phút. Elo tính ngay ở lần chạy job kế tiếp.
- Chốt bằng **hết hạn tự xác nhận** hoặc **phân xử**: khiếu nại như Phần I (15 phút, trọng tài → BTC → Admin); Elo chờ như hiện nay.

**Khai sai và Fair Play**
- Chỉ tính "khai sai" khi người phân xử kết luận một bên sai (`SIDE_A_CORRECT` / `SIDE_B_CORRECT` / `BOTH_WRONG`); `UNDETERMINED` không trừ ai.
- Mỗi lần khai sai: −5 Fair Play (`TournamentFalseScorePenalty`).
- 3 lần trong 90 ngày (`TournamentFalseScoreBanThreshold`, `...WindowDays`): thêm −10 và mất quyền tự báo tỉ số 30 ngày (`Account.SelfReportBannedUntil`); trong thời gian đó trận của người này phải có trọng tài, hệ thống tự đánh dấu trận cần trọng tài (F7).

**API:** `POST /matches/{id}/score-reports` (gửi), `POST /matches/{id}/score-reports/confirm`, `POST /matches/{id}/score-reports/dispute {sets, reason, photoUrl}`, `POST /matches/{id}/score-reports/resolve {sets, resultType, winnerId, verdict, note}`, `POST /matches/{id}/score-reports/provisional-advance {winnerId}`, `PUT /tournaments/{id}/teams/{teamId}/score-reporter {accountId}`.

**Realtime:** `scoreSubmitted`, `scoreConfirmed`, `scoreDisputed`, `scoreResolved` cho hai bên, nhân sự, BTC; công khai chỉ thấy kết quả cuối.

**Job:** thêm vào worker nhanh của F4 (chạy mỗi 30 giây): tự xác nhận trận quá hạn, nhắc 2 phút cuối, nâng mức sự cố tranh chấp quá hạn.

**Ngoại lệ**
- Bên gửi chưa điểm danh: 403.
- Tỉ số sai luật môn: 400 như hiện nay, không đổi trạng thái.
- Trận đã có trọng tài nhập (`ScoredByReferee`): người chơi không gửi được, đi đường khiếu nại.
- Một bên bỏ cuộc giữa trận: gửi `RETIRED` kèm bên thắng; bên kia vẫn phải xác nhận.
- Job xử thua vắng mặt vẫn ghi thẳng `FINISHED`, không qua xác nhận.

**Cài đặt:** `TournamentScoreConfirmMinutes` = 5, `TournamentDisputeResolveMinutes` = 15, `TournamentFalseScorePenalty` = −5, `TournamentFalseScoreBanThreshold` = 3, `TournamentFalseScoreWindowDays` = 90, `TournamentSelfReportBanDays` = 30.

**Nghiệm thu:** A gửi, B xác nhận → chốt trong 1 giây, người thắng lên vòng sau; B không làm gì → tự chốt đúng sau 5 phút; hai bản khác nhau → `DISPUTED`, có sự cố, trận kế của hai bên không bị gọi; phân xử "A đúng" → B bị −5.

---

## F4. Bàn điều phối Auto-Run

**Mục tiêu.** Một màn hình cho BTC thấy mọi sân cùng lúc. Sân vừa trống thì hệ thống chọn trận kế đủ điều kiện, gán sân, gán trọng tài, gọi hai bên ra sân, và dự báo giờ kết thúc giải theo tốc độ thực tế.

**Phạm vi sân dùng được:** chỉ các ca đang giữ cho giải (hoặc BTC đã đặt), đúng môn, trong giờ hiện tại, như luật xếp sân hiện nay. Tiền thuê không đổi vì không dùng thêm ca nào ngoài phần đã giữ.

**Thời lượng ước tính một trận** (`d`):
- Ban đầu: theo thể thức (`PeriodMinutes × RegularPeriods + BreakBetweenPeriodsMinutes × (RegularPeriods − 1)`; môn tính ván dùng thời lượng ước tính sẵn có của thể thức) + `TournamentChangeoverMinutes` (5 phút đổi sân).
- Khi đã có ≥ 3 trận cùng thể thức xong trong giải: `d = 0.5 × ước tính thể thức + 0.5 × trung bình 5 trận gần nhất`.

**Một sân được coi là trống** khi: không có trận `CALLED` / `IN_PLAY` / `SUSPENDED (giữ sân)`, giờ hiện tại nằm trong ca đã giữ, và phần ca giữ liền nhau còn lại ≥ `d`.

**Thuật toán chọn trận (mỗi lần chạy)**
1. Khóa theo giải (`pg_advisory_xact_lock(hash(tournamentId))`) để hai lần chạy không gọi trùng.
2. Cập nhật `READY` / `SCHEDULED` cho mọi trận (điều kiện F1). Xét bận **theo tài khoản** trên mọi giải đang diễn ra, nên người đánh nhiều nội dung không bị gọi hai nơi.
3. Lấy danh sách sân trống. Với từng sân, xếp các trận `READY` hợp sân (đúng môn; giải xuyên sân thì cộng thời gian di chuyển, F14) theo thứ tự ưu tiên:
   1. Trận trễ so với giờ dự kiến hơn `TournamentLateBoostMinutes` (15 phút) đứng đầu.
   2. Trận ở vòng sâu hơn (gần chung kết hơn) trước, để sơ đồ không bị kẹt.
   3. Trận chờ ở `READY` lâu hơn trước.
   4. Ưu tiên sân mà một trong hai bên vừa đá (đỡ di chuyển).
   5. `MatchIndex` nhỏ hơn trước (để kết quả ổn định, tái lập được).
4. Chọn trọng tài (F7) nếu giải cần trọng tài cho trận đó.
5. AUTO: chuyển trận sang `CALLED` ngay. ASSISTED: tạo **đề xuất** `MatchCallProposal` kèm lý do ("chờ lâu nhất 18 phút, vòng tứ kết, sân 3 vừa trống"), hết hạn sau `TournamentProposalExpireMinutes` (2 phút); hết hạn thì tạo đề xuất mới.

**Khi nào chạy:** ngay sau các sự kiện: trận `FINISHED`, trận rời sân (`SCORE_PENDING`), sân / ca thay đổi, có người điểm danh, đổi chế độ, BTC bấm "Chạy lại". Sự kiện đẩy vào hàng đợi trong tiến trình; thêm `TournamentDispatchWorker` chạy mỗi 30 giây làm lưới an toàn (kể cả khi worker 5 phút đang tắt).

**Gọi ra sân**
1. Trận `CALLED`: `CalledAt = now`, `CallDeadlineAt = now + TournamentCallWindowMinutes` (10 phút), gán `CourtId`, trọng tài.
2. Gửi `matchCalled {court, facility, deadline}` + thông báo đẩy "Ra sân 3 trong 10 phút" cho mọi thành viên hai bên và trọng tài; màn hình điện thoại có đếm ngược.
3. Người chơi bấm "Tôi đang tới" (`ACK`); 5 phút không ai của một bên bấm thì tạo sự cố `CALL_NO_ACK` (F5). Nhắc lại khi còn 3 phút.
4. Điểm danh trận mở ngay khi `CALLED`. Đủ điểm danh → `IN_PLAY` (F1).
5. Hết `CallDeadlineAt`:
   - Một bên có mặt: AUTO tự xử thắng (`WALKOVER`) sau thêm `TournamentNoShowGraceMinutes` (2 phút), trừ −10 Fair Play bên vắng như hiện nay; ASSISTED tạo sự cố để BTC bấm.
   - Cả hai vắng: sự cố `NO_SHOW_BOTH`, BTC chọn (F5); trong lúc chờ, sân được giải phóng cho trận khác.

**Dự báo giờ và độ trễ**
- Sau mỗi lần chạy, mô phỏng tiến lên: lần lượt đặt các trận chưa xong vào sân sớm trống nhất theo đúng thứ tự ưu tiên và `d`, ra `EtaStart` cho từng trận và **giờ kết thúc dự kiến của giải**.
- **Độ trễ giải** = giờ kết thúc dự kiến − giờ kết thúc kế hoạch (hoặc giờ hết ca cuối đã giữ). Vượt giờ ca cuối thì tạo sự cố `CAPACITY_SHORTFALL`.
- Phát `tournamentEtaChanged`. Người chơi được báo khi giờ dự kiến trận của mình lệch > `TournamentEtaNotifyShiftMinutes` (20 phút), tối đa 1 lần mỗi 30 phút.

**Thao tác tay của BTC trên bàn điều phối:** tạm dừng / chạy lại bộ điều phối; gọi tay một trận vào một sân; ghim trận vào sân / giờ (`IsPinned`); giữ sân nghỉ (đánh dấu sân không dùng trong khoảng giờ); bỏ qua trận (đẩy xuống cuối); hủy lượt gọi; đổi thứ tự hai trận; duyệt / từ chối đề xuất.

**Giao diện bàn điều phối**
- Lưới sân × giờ (nền là lưới `BookingSchedule` sẵn có): ô trận đang đá, đang gọi (đếm ngược), dự kiến.
- Cột hàng chờ: trận `READY` theo đúng thứ tự ưu tiên, trận `SCHEDULED` kèm lý do chưa sẵn sàng ("Huy còn nghỉ 7 phút", "đang tranh chấp").
- Ô đề xuất (ASSISTED) với nút Duyệt / Đổi sân / Bỏ qua.
- Thanh độ trễ và giờ kết thúc dự kiến; hộp sự cố (F5) bên phải.

**Dữ liệu mới:** `Tournament.RunMode`, `Tournament.DispatcherPaused`, `MatchCallProposal` (`MatchId`, `CourtId`, `RefereeStaffId`, `Reason`, `Status: PENDING | ACCEPTED | REJECTED | EXPIRED | SUPERSEDED`, `CreatedAt`, `ExpiresAt`, `DecidedBy`), `CourtHold` (`TournamentId`, `CourtId`, `From`, `To`, `Reason`), các trường thời gian trên trận (F1).

**API:** `GET /tournaments/{id}/control-board`, `PUT /tournaments/{id}/run-mode`, `POST /tournaments/{id}/dispatcher/pause|resume|run`, `POST /matches/{id}/call {courtId, refereeStaffId?}`, `POST /matches/{id}/cancel-call`, `POST /matches/{id}/ack`, `POST /match-call-proposals/{id}/accept|reject`, `PUT /matches/{id}/pin`, `POST /tournaments/{id}/court-holds`, `GET /tournaments/{id}/eta`.

**Realtime:** `matchCalled`, `matchStatusChanged`, `courtFreed`, `queueChanged`, `proposalCreated`, `tournamentEtaChanged`.

**Ngoại lệ**
- Ca đang giữ bị chủ sân chuyển bảo trì: trận đang `CALLED` trên sân đó quay về `READY`, tạo sự cố `COURT_UNAVAILABLE`.
- Hai sân cùng trống, chỉ có một trận `READY`: trận vào sân ưu tiên theo bước 3.4, sân còn lại chờ.
- Không có trận `READY` nhưng còn trận `SCHEDULED`: hiển thị "sân 2 chờ vì mọi trận còn lại đang chờ người nghỉ đủ", không tạo sự cố.
- Bộ điều phối bị tạm dừng: không gọi trận mới, vẫn tính dự báo.

**Cài đặt:** `TournamentCallWindowMinutes` = 10, `TournamentCallAckWarnMinutes` = 5, `TournamentNoShowGraceMinutes` = 2, `TournamentChangeoverMinutes` = 5, `TournamentLateBoostMinutes` = 15, `TournamentProposalExpireMinutes` = 2, `TournamentEtaNotifyShiftMinutes` = 20, `TournamentDispatchIntervalSeconds` = 30.

**Nghiệm thu:** ở AUTO, chốt tỉ số trận trên sân 2 thì trong 5 giây trận đủ điều kiện kế tiếp được gọi vào sân 2 và hai bên nhận thông báo; không ai bị gọi khi chưa nghỉ đủ; không ai bị gọi vào hai sân cùng lúc (kể cả hai giải khác nhau); hai trận xong cùng lúc không bị gọi trùng sân; giải 16 người, 4 sân chạy hết mà BTC không phải xếp tay.

---

## F5. Trung tâm sự cố

**Mục tiêu.** Gom mọi việc BTC cần ra tay vào một hộp, mỗi việc có đề xuất xử lý một chạm, không để sự cố chìm trong thông báo.

**Dữ liệu:** `TournamentIncident`: `TournamentId`, `MatchId?`, `CourtId?`, `Type`, `Severity` (`INFO | WARNING | CRITICAL`), `Status` (`OPEN | ACKNOWLEDGED | RESOLVED | AUTO_RESOLVED | DISMISSED`), `DedupKey` (không trùng khi đang mở), `DataJson`, `SuggestedActionsJson`, `CreatedAt`, `AckBy/At`, `ResolvedBy/At`, `ResolutionAction`, `DismissReason`.

**Danh mục sự cố**

| Loại | Phát sinh khi | Mức | Hành động một chạm | Tự đóng khi |
|---|---|---|---|---|
| `CALL_NO_ACK` | Gọi trận 5 phút, một bên chưa bấm "đang tới" | Cảnh báo | Gọi lại; gọi điện (hiện số); đổi sang trận khác | Bên đó bấm ACK / điểm danh |
| `NO_SHOW_ONE_SIDE` | Hết hạn gọi (hoặc quá 15 phút ở FIXED), một bên có mặt | Nghiêm trọng | Xử thắng bên có mặt; gia hạn 5 phút | Trận chốt |
| `NO_SHOW_BOTH` | Hết hạn gọi, cả hai vắng | Nghiêm trọng | Xử cả hai thua (đối thủ vòng sau được miễn đấu); dời xuống cuối hàng chờ; gia hạn 5 phút | Trận chốt / được gọi lại |
| `MATCH_OVERRUN` | `IN_PLAY` quá 1,5 × `d` | Cảnh báo | Hỏi trọng tài; tạm dừng; tính lại giờ | Trận rời sân |
| `SCORE_LATE` | Trận rời sân / quá 2 × `d` mà chưa có tỉ số | Cảnh báo | Nhắc người báo điểm; BTC nhập tay | Có tỉ số |
| `SCORE_DISPUTE` | Trận `DISPUTED` (F3) | Nghiêm trọng | Mở màn phân xử; giao trọng tài; cho đi tạm | Đã phân xử |
| `COMPLAINT_NEW` | Có khiếu nại kết quả mới | Cảnh báo | Mở khiếu nại | Khiếu nại đóng |
| `COURT_UNAVAILABLE` | Ca của giải bị bảo trì / cơ sở bị khóa / chủ sân hủy (sự kiện `courtSlotsChanged`) và có trận dùng | Nghiêm trọng | Dời các trận sang sân trống (hệ thống tính sẵn phương án); tạm dừng | Không còn trận trên ca đó |
| `CAPACITY_SHORTFALL` | Giờ kết thúc dự kiến vượt giờ ca cuối đã giữ | Nghiêm trọng | Thuê thêm ca (gợi ý đúng ca còn trống, F9); dời trận sang ngày dự phòng | Dự báo hết vượt |
| `REFEREE_MISSING` | Trận cần trọng tài mà không có ai rảnh hợp lệ (F7) | Cảnh báo | Giao tay; cho trận tự báo tỉ số | Có trọng tài / trận bắt đầu |
| `PLAYER_CONFLICT` | Người chơi đang bận trận ở giải / nội dung khác | Thông tin | (Bộ điều phối tự bỏ qua) | Hết bận |
| `SUSPENSION_BLOCK` | Người bị treo giò (F8) có trong danh sách điểm danh | Cảnh báo | Xem quyết định treo giò | Trận bắt đầu |
| `SUSPENDED_TOO_LONG` | Trận `SUSPENDED` quá 20 phút | Cảnh báo | Chuyển sân; xử `RETIRED`; dời ngày | Trận tiếp tục / chốt |

**Quy tắc**
1. Sự cố phát sinh từ hai nguồn: móc ngay trong luồng (chuyển trạng thái, tranh chấp, đổi ca) và quét định kỳ trong `TournamentDispatchWorker` (quá giờ, quá hạn).
2. `DedupKey = loại + trận/sân`: đã có sự cố mở cùng khóa thì cập nhật dữ liệu, không tạo mới.
3. Hành động một chạm gọi đúng API đã có (xử thua = API nhập tỉ số `WALKOVER`, dời trận = API đặt giờ trận...), nên mọi kiểm tra nghiệp vụ vẫn áp dụng; lỗi trả về hiện ngay trên sự cố.
4. Leo thang: sự cố nghiêm trọng chưa ai nhận sau 5 phút → báo lại toàn bộ nhân sự BTC; sau 15 phút → hiện trên bảng điều khiển Admin (chỉ theo dõi).
5. Đóng thủ công cần lý do (`DISMISSED`).

**API:** `GET /tournaments/{id}/incidents?status=&severity=`, `POST /incidents/{id}/ack`, `POST /incidents/{id}/actions/{actionCode} {params}`, `POST /incidents/{id}/dismiss {reason}`.

**Realtime:** `incidentOpened`, `incidentUpdated`, `incidentClosed` cho nhóm BTC của giải.

**Cài đặt:** `TournamentOverrunFactor` = 1.5, `TournamentScoreLateFactor` = 2, `TournamentSuspendedWarnMinutes` = 20, `TournamentIncidentEscalateMinutes` = 5, `TournamentIncidentAdminMinutes` = 15.

**Nghiệm thu:** chủ sân chuyển một ca đang có trận sang bảo trì → trong 1 phút có `COURT_UNAVAILABLE` kèm phương án dời cụ thể; bấm "Dời" thì trận sang sân trống hợp lệ và sự cố tự đóng.

---

## F6. Livescore từng pha và màn hình sân

**Mục tiêu.** Trọng tài (hoặc người báo điểm) bấm từng điểm thay vì gõ tỉ số cuối; khán giả xem trực tiếp; mỗi trận có dòng thời gian để làm thống kê.

**Bộ máy tính điểm dùng chung, luật theo môn** (đọc từ `SportFormatJson` đã chụp vào giải):

| Môn / kiểu | Sự kiện | Luật hệ thống tự áp |
|---|---|---|
| Cầu lông, pickleball (tính ván) | `POINT(side)`, `UNDO`, `SERVE_CHANGE`, `TIMEOUT` | Hết ván khi đạt `PointsToWin` và cách 2 (`WinByTwo`) hoặc chạm `PointCap`; ván quyết định dùng `DecidingSetPoints`; hết trận khi đủ `SetsToWin`; tự đổi giao bóng theo luật tính điểm |
| Pickleball tính điểm giao bóng | Như trên | Trường mới `SportFormat.ScoringSystem = RALLY | SIDE_OUT`; `SIDE_OUT` chỉ bên giao được điểm, có người giao số 1 / 2 |
| Tennis | `POINT(side)` | Trường mới `GamesPerSet` (6), `TiebreakAt` (6-6), `TiebreakPoints` (7); hiển thị 0/15/30/40/AD; ván = set |
| Bóng đá (tổng điểm) | `PERIOD_START/END`, `GOAL(side, minute, scorerId?, ownGoal)`, `CARD(type, playerId, minute)`, `SUBSTITUTION(out, in)`, `PENALTY_KICK(side, scored)` | Đồng hồ hiệp do server giữ (giờ bắt đầu hiệp + bù giờ ≤ `MaxStoppageMinutes`); hết giờ chính hòa thì sang hiệp phụ (`ExtraTimePeriods`), rồi luân lưu nếu `PenaltyShootout`; vòng bảng cho hòa theo `AllowDrawInGroupStage` |
| Bóng rổ | `PERIOD_START/END`, `BASKET(side, points 1/2/3, playerId?)`, `FOUL(playerId)`, `TIMEOUT` | Hiệp theo `RegularPeriods` / `PeriodMinutes`; 5 lỗi cá nhân thì cầu thủ bị truất quyền trận đó; hòa thì hiệp phụ |

**Quyền bấm điểm (khóa người ghi điểm)**
- Mỗi trận chỉ một thiết bị giữ quyền bấm (`MatchScorerLock`: người giữ, thiết bị, nhịp tim mỗi 30 giây). Mất nhịp 60 giây thì người khác được nhận; BTC chuyển quyền được bất cứ lúc nào.
- Người được nhận quyền: trọng tài được phân công; nếu không có trọng tài và giải cho tự báo (F3) thì người báo điểm của một trong hai đội.
- Hoàn tác: người giữ quyền hoàn tác sự kiện của chính mình trong 2 phút gần nhất; cũ hơn phải qua BTC.

**Kết thúc trận:** bộ máy báo "đã đủ điều kiện kết thúc" → người bấm xác nhận → sinh tỉ số cuối:
- Người bấm là trọng tài → `FINISHED` (nguồn `LIVESCORE`, khóa như trọng tài nhập).
- Người bấm là người chơi → `SCORE_PENDING`, bên kia xác nhận như F3 (xem được toàn bộ dòng sự kiện khi xác nhận).

**Xem trực tiếp**
- Trang công khai của giải: ô "Đang đấu" mỗi sân, tỉ số cập nhật từng điểm; giải `INTERNAL` chỉ người trong giải xem.
- SignalR nhóm `match:{id}` và `tournament:{id}`, cho phép kết nối ẩn danh với giải công khai; gộp phát tối đa 4 lần/giây mỗi trận.
- Vào muộn / rớt mạng: `GET /matches/{id}/live` (trạng thái điểm + 20 sự kiện cuối), sau đó nghe tiếp từ `Seq` mới nhất.
- **Màn hình sân (chế độ TV):** đường dẫn riêng mỗi sân (`/live/courts/{courtId}?token=`), hiện trận đang đá, tỉ số lớn, giao bóng, và trận kế đang được gọi có đếm ngược.

**Thống kê sinh ra:** thời lượng từng ván / hiệp, chuỗi điểm dài nhất, lần lật ngược; bóng đá: danh sách ghi bàn → bảng **Vua phá lưới** của giải; bóng rổ: điểm theo cầu thủ.

**API:** `POST /matches/{id}/scorer-lock` (nhận / gia hạn / nhả), `POST /matches/{id}/live-events` (một hoặc nhiều sự kiện, có `clientEventId`), `GET /matches/{id}/live`, `GET /tournaments/{id}/live`, `GET /tournaments/{id}/top-scorers`, `POST /matches/{id}/live-finish`.

**Ngoại lệ:** sự kiện vi phạm luật (thêm điểm khi ván đã xong) trả 409 kèm trạng thái đúng; hai thiết bị cùng bấm thì thiết bị không giữ quyền nhận 403; trận bị tạm dừng thì không nhận sự kiện điểm.

**Nghiệm thu:** bấm điểm một trận cầu lông 2-1 thì hệ thống tự hết ván ở 21-19, 20-22, 30-29 (chạm trần), tự ra tỉ số cuối đúng; khán giả thấy điểm trong 1 giây; tắt mạng điện thoại bấm 10 điểm, bật lại thì đủ 10 điểm, không trùng.

---

## F7. Trọng tài: cân tải, xung đột lợi ích, chấm trọng tài

**Mục tiêu.** Phân trọng tài công bằng, không ai bắt liên tục, không ai bắt trận có người mình, và có phản hồi về chất lượng trọng tài.

**Ràng buộc cứng (không được vi phạm)**
1. Không bắt trận mình thi đấu, trận của đồng đội (cùng đội đã đăng ký ở bất kỳ nội dung nào của giải), trận của người cùng đơn vị (ngày hội, F15).
2. Không trùng giờ với trận mình thi đấu ở bất kỳ giải nào, cộng thời gian nghỉ của người chơi.
3. Không vượt `TournamentRefereeMaxConsecutive` (3) trận liên tiếp mà không nghỉ `TournamentRefereeMinRestMinutes` (10 phút).
4. Không vượt `TournamentRefereeMaxPerDay` (10) trận mỗi ngày.

**Ràng buộc mềm (cảnh báo):** trọng tài là người thi đấu của chính giải đó (ở nhánh khác); trọng tài có điểm chấm trung bình < 3 trên ≥ 5 phiếu.

**Cách chọn:** trong các trọng tài thỏa ràng buộc cứng, chọn người có tổng phút đã bắt trong ngày ít nhất, rồi ít trận liên tiếp hiện tại nhất, rồi gần sân nhất (giải xuyên sân). Dùng trong bộ điều phối (F4), trong bộ xếp lịch (F10), và khi BTC bấm "Gợi ý trọng tài".

**Trọng tài điểm danh trận:** trọng tài quét mã trận / bấm "Có mặt" khi trận `CALLED`; chế độ `HYBRID` (F3) chỉ coi trận "có trọng tài" khi trọng tài đã có mặt.

**Chấm trọng tài**
- Sau trận, người đã điểm danh của hai bên chấm 1–5 sao trong 2 giờ; 1–2 sao bắt buộc chọn lý do (`BIASED`, `SLOW`, `WRONG_RULE`, `ABSENT`, `RUDE`); 4–5 sao chọn được lời khen.
- Phiếu của bên thua có sức nặng 0,5 (giảm chấm trả đũa).
- Điểm Fair Play của trọng tài cộng / trừ theo cùng thang đánh giá người chơi hiện có (1★ −3 … 5★ +2), tối đa −10 mỗi giải; nhiều phiếu `BIASED` (≥ 3 phiếu từ ≥ 2 đội khác nhau) thì không trừ ngay mà tạo ticket cho Admin xem.

**Dữ liệu:** `RefereeAssignmentLoad` (tính sẵn theo ngày), `RefereeRating` (`MatchId`, `RefereeStaffId`, `RaterId`, `Stars`, `Reasons`, `Weight`, `CreatedAt`), `MatchOfficial.CheckedInAt`.

**API:** `GET /tournaments/{id}/referees/load`, `GET /matches/{id}/referee-suggestions`, `POST /matches/{id}/officials/check-in`, `POST /matches/{id}/referee-ratings`, `GET /tournaments/{id}/referees/{staffId}/ratings`.

**Nghiệm thu:** gán tay trọng tài vào trận của đồng đội → 400 nêu rõ lý do; trong giải 30 trận, 3 trọng tài, chênh số trận giữa người nhiều nhất và ít nhất ≤ 2.

---

## F8. Kỷ luật theo luật môn (thẻ phạt, treo giò)

**Mục tiêu.** Thẻ phạt và lỗi được ghi trong trận (F6 hoặc biên bản trọng tài) tự sinh án treo giò theo luật môn, chặn ở bước điểm danh trận sau.

**Luật (trường mới trên `SportFormat`, chụp vào giải):** `YellowCardsForBan` (2), `RedCardBanMatches` (1), `SecondYellowIsRed` (có), `ResetYellowsAfterGroupStage` (có), `PersonalFoulsForEjection` (bóng rổ, 5, chỉ trong trận).

**Luồng**
1. Sự kiện `CARD` / `FOUL` được ghi (livescore hoặc trọng tài nhập trong biên bản sau trận).
2. Khi trận `FINISHED`, hệ thống cộng dồn thẻ theo người trong giải (hoặc ngày hội); đủ ngưỡng thì tạo `Suspension` (`AccountId`, `TournamentId` / `FestivalId`, `MatchesRemaining`, `Reason`, `SourceMatchId`).
3. Điểm danh trận: người đang bị treo giò bị từ chối, hiển thị lý do; đội vẫn cần đủ `MinPlayersPresent` không tính người này.
4. Mỗi trận đội của người đó thi đấu xong, `MatchesRemaining` giảm 1; về 0 thì hết án.
5. Fair Play: thẻ đỏ −5, thẻ vàng thứ hai thành đỏ −3.

**Kháng cáo:** người bị phạt gửi khiếu nại loại "kỷ luật" trong 2 giờ; BTC giữ / giảm / hủy án, ghi lý do; không đồng ý thì chuyển Admin như khiếu nại kết quả.

**API:** `GET /tournaments/{id}/discipline`, `POST /matches/{id}/cards` (biên bản), `POST /suspensions/{id}/appeal`, `POST /suspensions/{id}/decide`.

**Nghiệm thu:** cầu thủ nhận 2 thẻ vàng ở 2 trận vòng bảng → bị chặn điểm danh trận kế; sang vòng loại trực tiếp mà luật reset thẻ thì thẻ vàng lẻ bị xóa.

---

## F9. Kiểm tra sức chứa sân

**Mục tiêu.** Ngay lúc tạo giải (và lúc Admin duyệt) biết số ca đang giữ có đủ cho số trận tối đa không.

**Số trận tối đa theo thể thức** (n = số đấu thủ tối đa):

| Thể thức | Số trận |
|---|---|
| Loại trực tiếp | n − 1 (+1 nếu có trận tranh hạng ba, F12) |
| Vòng tròn | n(n − 1)/2 |
| Vòng bảng → loại trực tiếp | Σ g_i(g_i − 1)/2 với g = số bảng ⌈n/4⌉ chia đều, cộng K − 1 với K = lũy thừa 2 lớn nhất ≤ 2 × số bảng (khớp code hiện tại) |
| Swiss (F12) | R × ⌊n/2⌋ với R = ⌈log2 n⌉ hoặc số vòng BTC đặt |
| Nhánh thua (F12) | 2n − 2, tối đa 2n − 1 nếu có trận chung kết lại |

**Tính toán**
1. `Cần = Số trận × (d + đổi sân)` (d như F4).
2. `Có = Σ phút các ca đã giữ × hệ số sử dụng` (`TournamentCapacityUtilization` = 0,85, vì không thể kín 100%).
3. **Thời gian tối thiểu theo vòng** (ràng buộc nối tiếp): `T_min = Σ_vòng ⌈số trận vòng / số sân song song⌉ × (d + đổi sân)` cộng nghỉ tối thiểu giữa các vòng. So với độ dài khung giờ giữ mỗi ngày.
4. Kết luận: `ĐỦ` (Có ≥ 1,2 × Cần và T_min vừa khung), `SÁT` (1,0–1,2), `THIẾU` (< 1,0 hoặc T_min vượt khung).

**Gợi ý khi thiếu:** liệt kê **đúng các ca còn trống** tại cơ sở trong những ngày giải (dùng `court-availability` sẵn có) đủ bù phần thiếu; đề xuất thể thức khác ít trận hơn; giảm số đấu thủ tối đa; thêm cơ sở (F14).

**Chặn hay cảnh báo:** FE hiện kết quả trực tiếp khi chọn ca; BE tính lại khi gửi form, `THIẾU` thì chặn nếu `TournamentCapacityBlock` bật (mặc định: chỉ cảnh báo, ghi vào hồ sơ để Admin thấy khi duyệt).

**API:** `POST /tournaments/capacity-check` (tính thuần, không lưu); kết quả cũng trả trong chi tiết giải chờ duyệt cho Admin.

**Nghiệm thu:** 32 đấu thủ loại trực tiếp, trận 30 phút, giữ 12 giờ sân → báo "Cần 31 trận × 35 phút ≈ 18,1 giờ sân, đang giữ 12 giờ (dùng được 10,2 giờ): THIẾU" và liệt kê ca trống để thêm.

---

## F10. Bộ xếp lịch có ràng buộc

**Mục tiêu.** Nâng "Tự xếp" từ xếp tham lam một lần thành bộ giải ràng buộc: biết người chơi, trọng tài, nhiều giải, nhiều cơ sở, trả danh sách xung đột, cho kéo thả sửa tay và kiểm tra lại ngay, tự dời lịch khi trận trước kéo dài.

**Đầu vào:** các trận chưa bắt đầu; khung giờ sân dùng được (ca đã giữ, trừ `CourtHold`); `d` theo thể thức; người chơi theo **tài khoản** (đội mở ra thành từng thành viên); trọng tài; khoảng cách giữa cơ sở (F14); khung giờ bận người chơi khai khi đăng ký (mới, tối đa 2 khung mỗi ngày); trận đã ghim.

**Ràng buộc cứng**
1. Trận chỉ ở sân đúng môn, trong khung giờ dùng được.
2. Không hai trận chồng giờ trên một sân (cộng đổi sân).
3. Một tài khoản không ở hai trận chồng giờ, **xét mọi giải đang diễn ra** (hiện tại chỉ xét trong một giải), cộng nghỉ tối thiểu.
4. Giữa hai trận ở hai cơ sở khác nhau phải đủ thời gian di chuyển (F14).
5. Trận vòng sau bắt đầu sau giờ kết thúc dự kiến của cả hai trận nguồn + nghỉ tối thiểu.
6. Trận đã ghim giữ nguyên.
7. Trọng tài (nếu bắt buộc) thỏa ràng buộc cứng F7.

**Ràng buộc mềm (có trọng số, Admin chỉnh được)**

| Mục tiêu | Trọng số mặc định |
|---|---|
| Kết thúc giải sớm nhất (giảm tổng thời gian) | 10 |
| Tôn trọng khung giờ bận người chơi khai | 8 |
| Thời gian nghỉ đều giữa các trận của mỗi người | 5 |
| Chung kết, bán kết vào khung giờ đẹp BTC chọn | 4 |
| Người chơi ở cùng một cơ sở cho các trận liên tiếp | 3 |
| Dàn đều tải giữa các sân | 2 |

**Thuật toán**
1. Chia khung giờ sân thành ô 5 phút.
2. Sắp trận theo thứ tự phụ thuộc (vòng), ưu tiên trận nằm trên đường găng (nhánh dài nhất tới chung kết).
3. Xếp tham lam: mỗi trận vào ô sớm nhất thỏa ràng buộc cứng.
4. Cải thiện bằng tìm kiếm cục bộ (đổi chỗ hai trận, dời một trận, mô phỏng tôi luyện) trong tối đa `TournamentSolverTimeBudgetSeconds` (5 giây), giảm tổng điểm phạt ràng buộc mềm.
5. Trận không xếp được: trả danh sách kèm lý do cụ thể ("không còn khung nào sau 17:40 đủ 35 phút mà Huy đã nghỉ đủ").
6. Trận vòng sau chưa biết người: xếp **dự kiến** theo giờ kết thúc dự kiến của trận nguồn; khi biết người thì kiểm tra lại ràng buộc người chơi.

**Kéo thả và kiểm tra lại**
- Lưới sân × giờ, ô đỏ là xung đột. Kéo một trận → FE gửi phương án → BE trả danh sách xung đột trong < 300 ms, chưa lưu.
- "Áp dụng" lưu phương án; trận BTC kéo tay tự được ghim.

**Tự dời lịch:** khi trận kết thúc lệch giờ dự kiến > 10 phút, chạy lại bộ giải cho các trận chưa bắt đầu **trong cùng ngày**, giữ nguyên trận đã ghim, báo người chơi nếu lệch > 20 phút (cùng luật F4). Ở chế độ AUTO, kết quả này chỉ dùng làm giờ dự kiến; bộ điều phối vẫn quyết thứ tự thực.

**Dữ liệu:** `ScheduleRun` (`TournamentId`, `Options`, `Score`, `Conflicts`, `CreatedBy`, `AppliedAt`), `ParticipantUnavailability` (`ParticipantId`, `From`, `To`), `BracketMatch.IsPinned`, `PlannedStart/End`.

**API:** `POST /tournaments/{id}/schedule/solve {matchMinutes, minRestMinutes, travel, weights, dryRun}`, `POST /tournaments/{id}/schedule/validate {changes}`, `POST /tournaments/{id}/schedule/apply {runId | changes}`, `GET /tournaments/{id}/schedule/conflicts`, `PUT /tournaments/{id}/participants/{pid}/unavailability`.

**Nghiệm thu:** người đăng ký cả đơn và đôi (hai giải) không bao giờ có hai trận chồng giờ; kéo một trận vào giờ người chơi đang đá ở giải khác thì ô đỏ kèm lý do; giải 32 người, 6 sân xếp xong trong 5 giây.

---

## F11. Hạt giống, luật tránh, bốc thăm công khai kiểm chứng được

**Mục tiêu.** Bốc thăm giống giải thật: hạt giống theo Elo (đã có cho SEMI_PRO / PRO), BTC chỉnh tay có lý do, tránh cùng đội gặp sớm, và **ai cũng kiểm chứng được** kết quả không bị sửa.

**Hạt giống**
- Số hạt giống `S = max(2, kích thước nhánh / 4)`. AMATEUR: `S = 0` (ngẫu nhiên hoàn toàn, nhưng vẫn kiểm chứng được).
- Thứ tự theo Elo của môn (đội: trung bình Elo, như code hiện tại); chụp Elo lúc chốt vào `DrawEntry.SeedRatingSnapshot`.
- BTC đổi thứ tự hạt giống trước khi cam kết bốc thăm, bắt buộc lý do, hiển thị công khai ("Hạt giống 2 do BTC chỉnh: vô địch giải trước").

**Luật tránh (theo thứ tự ưu tiên, nới dần nếu không thỏa được)**
1. Hai đấu thủ / đội cùng một đơn vị (F15) không gặp nhau ở vòng 1 và không chung bảng.
2. Hai người đơn từng chung một đội của môn này không gặp ở vòng 1.
3. Hai trận đối đầu gần nhất (trong 30 ngày) không lặp lại ở vòng 1.

Cách làm: đặt hạt giống theo `SeedOrder` hiện có, rồi xếp phần còn lại bằng hoán vị ngẫu nhiên có quay lui (tối đa 1.000 lần thử); không thỏa thì bỏ luật ưu tiên thấp nhất, ghi rõ luật nào đã bị nới.

**Chia bảng theo nhóm hạt giống (pot):** vòng bảng chia đấu thủ thành các nhóm theo Elo (nhóm 1 = G người mạnh nhất…), mỗi bảng nhận đúng một người từ mỗi nhóm, áp luật tránh.

**Bốc thăm công khai, cam kết trước – tiết lộ sau**
1. Chốt danh sách (hết hạn đăng ký hoặc BTC quyết định `CONTINUE`) → bốc thăm ở `DRAFT`.
2. BTC hẹn giờ bốc thăm (≥ 1 giờ sau, báo mọi người). Server sinh `ServerSeed` ngẫu nhiên, công bố `CommitHash = SHA-256(ServerSeed)` → `COMMITTED`. Từ lúc này danh sách và hạt giống bị khóa.
3. Đến giờ → `LIVE`: `PublicEntropy` = SHA-256 của danh sách đấu thủ đã sắp theo mã + thời điểm bắt đầu + cụm từ BTC nhập trên màn hình. Hạt giống bốc thăm = `SHA-256(ServerSeed ‖ PublicEntropy)`; bộ sinh số giả ngẫu nhiên SHA-256 chế độ đếm + xáo trộn Fisher–Yates (thuật toán `SN-DRAW-v1`, công bố mã nguồn).
4. Màn hình bốc thăm lật từng cặp / từng người vào bảng mỗi 3 giây qua SignalR `drawStep`; mọi người xem trực tiếp.
5. Xong → `PUBLISHED`: công bố `ServerSeed`. Sinh sơ đồ dùng đúng kết quả bốc thăm (thay cho xáo trộn trong `GenerateBracketAsync`).
6. Trang kiểm chứng: hiện `CommitHash`, `ServerSeed`, `PublicEntropy`, thuật toán; nút "Tự kiểm tra" chạy lại thuật toán ngay trên trình duyệt và so kết quả.
7. Hủy bốc thăm (`VOIDED`) chỉ Admin, bắt buộc lý do, công khai; bốc lại phải cam kết mới.

**Áp dụng cho ghép đôi ngẫu nhiên:** `execute-random-pairing` dùng cùng cơ chế cam kết – tiết lộ.

**Dữ liệu:** `TournamentDraw` (`Status`, `ScheduledAt`, `CommitHash`, `ServerSeed` mã hóa tới lúc tiết lộ, `PublicEntropy`, `Algorithm`, `ResultJson`, `RelaxedRules`, `VoidReason`), `DrawEntry` (`ParticipantId`, `SeedNo`, `SeedRatingSnapshot`, `ManualSeedReason`, `Position`, `GroupName`).

**API:** `GET /tournaments/{id}/draw`, `PUT /tournaments/{id}/draw/seeds`, `POST /tournaments/{id}/draw/commit {scheduledAt}`, `POST /tournaments/{id}/draw/start {phrase}`, `GET /tournaments/{id}/draw/verify`, `POST /admin/tournaments/{id}/draw/void {reason}`.

**Nghiệm thu:** hạt giống 1 và 2 luôn ở hai nửa nhánh; chạy lại thuật toán với dữ liệu công bố ra đúng kết quả; sửa một ký tự `ServerSeed` thì hash không khớp.

---

## F12. Thể thức mới: Swiss, nhánh thua, tranh hạng ba

**Mục tiêu.** Có thêm thể thức giải thật dùng: Swiss (nhiều người, ít trận, ai cũng đá đủ vòng) và nhánh thua (thua một trận chưa bị loại).

**Thay đổi cấu trúc sơ đồ:** cây nhị phân theo `MatchIndex` không biểu diễn được hai thể thức này. Thêm liên kết tường minh trên `BracketMatch`: `BracketSide` (`WINNERS | LOSERS | GRAND_FINAL | SWISS | GROUP`), `RoundNo`, `NextMatchId` + `NextSlot` (1/2) cho người thắng, `LoserNextMatchId` + `LoserNextSlot` cho người thua. Giải loại trực tiếp cũ vẫn dùng `MatchIndex`; API sơ đồ trả dạng đồ thị chung cho mọi thể thức.

**Tranh hạng ba (tùy chọn cho loại trực tiếp):** hai người thua bán kết đá một trận; giải `FINISHED` khi cả chung kết và tranh hạng ba xong. Huy chương đồng (F15) lấy người thắng trận này.

**Swiss**
- Số vòng `R = ⌈log2 n⌉` (BTC chọn 3–9).
- Mỗi vòng sinh **sau khi vòng trước xong** (hợp với Auto-Run):
  1. Xếp hạng theo điểm, rồi Buchholz (tổng điểm các đối thủ đã gặp), rồi hiệu số ván / bàn, rồi Elo.
  2. Ghép trong cùng nhóm điểm: nửa trên gặp nửa dưới; không lặp lại cặp đã gặp; ai lẻ thì chuyển xuống nhóm điểm kế.
  3. Số lẻ người: người xếp thấp nhất chưa từng được miễn đấu nhận miễn đấu (tính thắng).
- Tùy chọn "Swiss → loại trực tiếp": top 4 / 8 vào nhánh loại trực tiếp có hạt giống theo thứ hạng Swiss.

**Nhánh thua (double elimination)**
- Nhánh thắng như loại trực tiếp; người thua rơi xuống nhánh thua theo bảng rơi xen kẽ (tránh gặp lại sớm).
- Thua hai trận thì bị loại. Chung kết tổng: người thắng nhánh thắng gặp người thắng nhánh thua; nếu người nhánh thua thắng thì đá **trận chung kết lại** (tùy chọn `GrandFinalReset`).
- Số trận 2n − 2 hoặc 2n − 1.

**Ảnh hưởng:** F9 dùng công thức mới; F10 xếp lịch theo đồ thị phụ thuộc thay vì vòng; Elo dùng K theo `BracketSide` (nhánh thua dùng K loại trực tiếp, Swiss dùng K vòng bảng); bảng xếp hạng Swiss có cột Buchholz.

**API:** `generate-bracket` nhận thêm `SWISS`, `DOUBLE_ELIMINATION`, tùy chọn `thirdPlace`, `swissRounds`, `swissTopCut`, `grandFinalReset`; `POST /tournaments/{id}/swiss/next-round` (BTC sinh vòng kế, hoặc tự sinh khi vòng trước xong).

**Nghiệm thu:** Swiss 12 người 4 vòng không có cặp gặp lại; nhánh thua 8 người: mỗi người bị loại đúng sau trận thua thứ hai, chung kết lại chỉ xuất hiện khi người nhánh thua thắng.

---

## F13. Danh sách chờ và thay người

**Danh sách chờ**
1. Giải đã đủ suất: người chơi / đội đăng ký vào danh sách chờ (không trừ tiền), biết vị trí của mình.
2. Có suất trống (rút đăng ký, bị loại khỏi giải) khi giải còn `OPEN`: người đầu danh sách được báo, có `TournamentWaitlistConfirmMinutes` (120 phút) để xác nhận và trả lệ phí (kiểm tra đủ điều kiện như đăng ký thường); quá hạn thì chuyển người kế.
3. Đóng danh sách chờ khi sinh sơ đồ; mọi người còn chờ được báo.

**Thay người (sau khi chốt sơ đồ)**
- Bảng đội: đội trưởng thay tối đa `TournamentMaxSubstitutions` (2) thành viên mỗi giải, BTC duyệt; người vào phải đủ điều kiện Elo / khảo sát, chưa ở đội khác trong cùng giải, tổng số người vẫn trong giới hạn; có hiệu lực từ trận chưa bắt đầu kế tiếp.
- Đôi: thay đồng đội do chấn thương, BTC duyệt kèm lý do; Elo đội tính lại từ cặp mới.

**Rút / bị loại giữa giải**
- Loại trực tiếp: các trận còn lại của bên đó thành `WALKOVER` cho đối thủ.
- Vòng bảng: nếu đã đá < 50% số trận bảng thì hủy toàn bộ kết quả của bên đó (bảng xếp hạng tính lại); ngược lại các trận còn lại thành `WALKOVER` (`TournamentWithdrawAnnulThreshold` = 0,5).
- Không hoàn lệ phí (đúng luật sau hạn đăng ký hiện tại); rút không có lý do được BTC chấp nhận: −10 Fair Play.

**API:** `POST /tournaments/{id}/waitlist`, `DELETE /tournaments/{id}/waitlist`, `POST /tournaments/{id}/waitlist/confirm`, `POST /tournaments/{id}/substitutions`, `POST /substitutions/{id}/decide`, `POST /tournaments/{id}/withdraw-midway {reason}`.

**Nghiệm thu:** người A rút trước hạn → người đầu danh sách chờ nhận thông báo, trả phí trong 2 giờ thì vào bảng; vòng bảng 4 đội, đội rút sau 1/3 trận → kết quả của đội bị hủy, bảng tính lại.

---

## F14. Giải xuyên sân

**Mục tiêu.** Một giải dùng sân của nhiều cơ sở đối tác trong cùng khu vực, chung một sơ đồ và một bàn điều phối.

**Dữ liệu**
- `TournamentFacility`: `TournamentId`, `FacilityId`, `IsPrimary`, `Status` (`PENDING_OWNER | ACCEPTED | DECLINED | EXPIRED | REMOVED`), `OwnerRespondedAt`, `OwnerNote`, `ContractFileUrl` (riêng mỗi cơ sở khi BTC không phải chủ sân), `RespondDeadline`.
- `Tournament.FacilityId` giữ làm **cơ sở chính** (hiển thị, tương thích dữ liệu cũ).
- `requestedSchedule` mỗi dòng thêm `facilityId`.
- `TournamentCourtRental` đã có `OwnerId` theo từng ca, nên tiền thuê tự chia đúng chủ sân.

**Giới hạn:** tối đa `TournamentMaxFacilities` (4) cơ sở; mọi cơ sở trong bán kính `TournamentMaxFacilityRadiusKm` (15 km) tính từ cơ sở chính (khoảng cách PostGIS từ `Facility.Location`).

**Luồng duyệt mới**
1. BTC gửi form với nhiều cơ sở → giữ ca và tạm giữ tiền thuê như hiện nay cho **từng** cơ sở.
2. Giải ở trạng thái duyệt mới `PENDING_FACILITIES`. Mỗi chủ sân (trừ cơ sở do chính BTC sở hữu, tự `ACCEPTED`) nhận yêu cầu, có `TournamentFacilityRespondMinutes` (12 giờ) để **Đồng ý / Từ chối** kèm ghi chú. Đây là bước chủ sân bấm đồng ý mà Phần I chưa có.
3. Chủ sân từ chối hoặc hết hạn: ca của cơ sở đó được trả, tiền thuê hoàn 100%; BTC chọn bỏ cơ sở đó (kiểm tra lại sức chứa F9) hoặc rút cả giải.
4. Mọi cơ sở còn lại `ACCEPTED` → `PENDING_ADMIN`, Admin duyệt như hiện nay (thấy hợp đồng từng cơ sở). Tổng thời gian vẫn nằm trong hạn duyệt 24 giờ.

**Thời gian di chuyển:** `phút = ⌈khoảng cách km / TournamentTravelSpeedKmh (20) × 60 + TournamentTravelBufferMinutes (10)⌉` làm tròn lên bội 5. Dùng trong F4 (không gọi người chơi sang cơ sở khác khi chưa đủ thời gian đi), F10 (ràng buộc cứng 4), F7 (trọng tài).

**Người chơi thấy:** lịch thi đấu hiện cơ sở, địa chỉ, bản đồ; "Trận 2 ở Sân ABC, cách trận trước 4 km, nên xuất phát trước 13:20". Khi bị gọi sang cơ sở khác (AUTO), hạn gọi = thời gian di chuyển + 10 phút.

**Vận hành theo cơ sở:** nhân sự điểm danh gắn với từng cơ sở (tối đa số sân của cơ sở × 2); bàn điều phối lọc theo cơ sở; sự cố `COURT_UNAVAILABLE` theo cơ sở.

**Tiền và hủy**
- Tiền thuê từng ca vẫn chuyển cho đúng chủ sân sau khi đá xong (job hiện có).
- Hủy giải: hoàn tiền thuê theo luật hiện tại, tính riêng từng cơ sở.
- Giải kết thúc sớm: giữ đúng quyết định hiện tại — BTC ngoài không trả lại ca đã thuê; cơ sở do chính BTC sở hữu thì mở lại ca.
- Một cơ sở bị khóa giữa giải: ca qua giờ của cơ sở đó hoàn 100% cho BTC (như hiện nay), các trận chưa đá được đề xuất dời sang cơ sở khác (F5).

**Báo cáo:** mỗi chủ sân thấy phần của mình: số ca, số phút sử dụng thật, tiền thuê nhận (F17).

**API:** `POST /tournaments` nhận `facilities[]`; `GET /tournaments/{id}/facilities`; `POST /tournaments/{id}/facilities/{facilityId}/respond {accept, note}` (chủ sân); `DELETE /tournaments/{id}/facilities/{facilityId}` (BTC bỏ cơ sở khi đang chờ); `GET /tournaments/facility-distances?ids=`.

**Nghiệm thu:** giải 2 cơ sở cách 4 km: người chơi xong trận ở cơ sở A không bị gọi sang cơ sở B trong vòng 20 + 10 phút; chủ sân B từ chối thì ca B được trả và tiền thuê B hoàn 100%, cơ sở A không ảnh hưởng.

---

## F15. Ngày hội đa môn và bảng tổng sắp

**Mục tiêu.** Một sự kiện (giải công ty, trường học) gồm nhiều nội dung ở nhiều môn chạy song song, chung bảng tổng sắp huy chương theo đơn vị.

**Vì sao dùng thực thể mới thay vì giải cha – con:** nhóm đã gỡ quan hệ `ParentTournamentId` ngày 24/11 (migration `RemoveTournamentHierarchy`). Ngày hội dùng thực thể riêng `SportFestival` để mỗi nội dung vẫn là một giải bình thường (giữ toàn bộ luật Phần I), chỉ thêm lớp gom nhóm.

**Dữ liệu**
- `SportFestival`: `Name`, `OrganizerId`, `Visibility` (`INTERNAL | PUBLIC`), `StartDate`, `EndDate`, `MedalMode` (`GOLD_FIRST | POINTS`), `MedalPoints` (mặc định vàng 5, bạc 3, đồng 1), `Status` (`DRAFT | PENDING_ADMIN | APPROVED | IN_PROGRESS | FINISHED | CANCELLED`), `ApprovalDeadline`.
- `Tournament.FestivalId` (null = giải độc lập).
- `FestivalUnit` (đơn vị: phòng ban / lớp): `Name`, `LogoUrl`, `LeaderAccountId`; `FestivalUnitMember` (`AccountId`, `Status`: chờ / đã duyệt bởi trưởng đơn vị).
- `CourtSport` (mới): một sân đa năng phục vụ nhiều môn (hiện `Court.CategoryId` chỉ một môn); ca dùng cho môn nào thì giữ cho nội dung của môn đó.
- `FestivalMedal`: `FestivalId`, `TournamentId`, `UnitId`, `ParticipantId`, `Medal` (`GOLD | SILVER | BRONZE`).

**Luồng**
1. BTC tạo ngày hội (thông tin chung, đơn vị, cơ sở) rồi thêm các nội dung (mỗi nội dung là một giải: môn, thể thức, số người, lệ phí…). Kiểm tra sức chứa (F9) tính cho **toàn ngày hội** trên chung các sân.
2. Gửi duyệt một lần: Admin duyệt cả gói (không duyệt lẻ từng nội dung); hạn duyệt và luật giữ ca như Phần I.
3. Người chơi xin vào một đơn vị, trưởng đơn vị duyệt; đăng ký nhiều nội dung trong một lần (giỏ đăng ký), lệ phí tính theo từng nội dung; hệ thống cảnh báo nếu hai nội dung có lịch dự kiến chồng nhau.
4. Đội phải gồm thành viên cùng một đơn vị (`FestivalSameUnitTeams`, mặc định bật).
5. Xếp lịch (F10) và điều phối (F4) chạy ở **cấp ngày hội**: chung tập sân, chung ràng buộc người chơi giữa các nội dung; mỗi môn có `d` riêng; sân đa năng chia theo giờ giữa các môn.
6. Mỗi nội dung xong chung kết → ghi huy chương: vàng = vô địch, bạc = á quân, đồng = thắng trận tranh hạng ba (nếu bật) hoặc cả hai người thua bán kết.
7. Bảng tổng sắp cập nhật realtime (`medalTableChanged`): `GOLD_FIRST` xếp theo số vàng, rồi bạc, rồi đồng; `POINTS` xếp theo tổng điểm.
8. Ngày hội `FINISHED` khi mọi nội dung xong hoặc bị hủy.

**Hủy:** hủy ngày hội hủy mọi nội dung chưa xong theo đúng luật hủy từng giải (hoàn lệ phí, tiền thuê). Hủy một nội dung không hủy ngày hội.

**Hồ sơ "vận động viên đa năng":** trang người chơi hiện Elo từng môn, số huy chương theo ngày hội, nội dung đã đá.

**Kỷ luật và trọng tài:** treo giò (F8) có thể áp ở cấp ngày hội (thẻ đỏ bóng đá không ảnh hưởng cầu lông, trừ khi BTC bật `FestivalSharedDiscipline`); luật tránh xung đột trọng tài theo đơn vị (F7).

**API:** `POST /festivals`, `PUT /festivals/{id}`, `POST /festivals/{id}/events` (thêm nội dung), `POST /festivals/{id}/submit`, `PATCH /admin/festivals/{id}/approve|reject`, `POST /festivals/{id}/units`, `POST /festival-units/{id}/join`, `POST /festival-units/{id}/members/{accountId}/decide`, `POST /festivals/{id}/register-cart`, `GET /festivals/{id}/medal-table`, `GET /festivals/{id}/control-board`.

**Nghiệm thu:** ngày hội 3 nội dung (cầu lông đôi, pickleball đơn, bóng đá 5) trên 6 sân trong đó 2 sân đa năng: không ai đánh hai nội dung bị gọi chồng giờ; xong chung kết bóng đá thì bảng tổng sắp cập nhật trong 2 giây.

---

## F16. Dự đoán % thắng: trước trận, trong trận, vô địch

**Mục tiêu.** Đưa Elo vào từng trận: mọi thẻ trận có % thắng mỗi bên và độ tin cậy, cập nhật trong trận theo tỉ số, và % vô địch của từng người. Chỉ để tham khảo, không có cược.

**Trước trận**
- `P(A thắng) = 1 / (1 + 10^((R_B − R_A)/400))` (hàm có sẵn trong `EloRules`); đội dùng Elo đội.
- Độ tin cậy theo số trận đã tính Elo của bên ít trận hơn: < 10 "thấp" (thanh % làm mờ), 10–30 "vừa", > 30 "cao".
- Bóng đá vòng bảng: tách xác suất hòa `P(hòa) = h × (1 − |P_A − P_B|)` với `h` = tỉ lệ hòa lịch sử của thể thức (mặc định 0,25).

**Trong trận (dùng dữ liệu livescore F6)**
- Môn tính ván: suy ra xác suất thắng một điểm `p` từ `P(A thắng)` trước trận (giải ngược theo mô hình Markov của thể thức), rồi tính xác suất thắng trận từ tỉ số hiện tại bằng quy hoạch động trên trạng thái (điểm ván, ván, cách 2, trần điểm). Cập nhật sau mỗi điểm.
- Bóng đá: số bàn mỗi đội theo phân phối Poisson với kỳ vọng suy từ Elo, tính lại theo phút và tỉ số hiện tại.
- Bóng rổ: phân phối chuẩn của hiệu số điểm còn lại theo thời gian còn lại.

**% vô địch:** mô phỏng Monte Carlo 10.000 lần (`TournamentChampionSimulations`) trên đồ thị sơ đồ hiện tại (kể cả vòng bảng, Swiss), tính ở server, lưu tạm; tính lại sau mỗi trận `FINISHED` (gộp các lần trong 30 giây). Hiện "đường tới chức vô địch" và % vào từng vòng.

**Sau trận**
- Gắn nhãn "Lật kèo" khi bên thắng có `P` trước trận < `TournamentUpsetThreshold` (0,4): "Huy thắng, lật kèo 32%".
- Elo vốn đã cộng nhiều hơn khi thắng kèo dưới; **không thêm luật thưởng riêng** để giữ đúng thang Elo.

**Đo độ chính xác:** điểm Brier của các dự đoán trước trận trong giải, hiện trong báo cáo sau giải (F17).

**API:** chi tiết trận và sơ đồ trả thêm `ratingA`, `ratingB`, `ratedMatchesA/B`, `winProbability`, `drawProbability`, `confidence`; `GET /matches/{id}/prediction/live`; `GET /tournaments/{id}/predictions` (% vô địch, % vào từng vòng).

**Nghiệm thu:** Elo 1500 vs 1300 hiện 76% – 24%; ở tỉ số 20-10 ván quyết định, % của bên dẫn > 99%; % vô địch của mọi người cộng lại đúng 100%.

---

## F17. Báo cáo sau giải và thẻ thành tích

**Sinh khi:** giải `FINISHED` → job tạo `TournamentReport` (ảnh chụp số liệu dạng JSON, không đổi về sau) và thẻ thành tích cho từng người.

**Thẻ vận động viên (mỗi người một thẻ):** thứ hạng cuối, thắng – thua, ván / bàn thắng – thua, Elo trước và sau giải, trận lật kèo lớn nhất, đối thủ khó nhất, huy chương (ngày hội), danh hiệu (Vua phá lưới, nhiều điểm nhất). Chia sẻ thành bài viết trang Cộng đồng (đính ảnh thẻ) hoặc tải ảnh. Chỉ chủ thẻ chia sẻ được; giải `INTERNAL` không công khai.

**Báo cáo vận hành (BTC, chủ sân, Admin)**

| Chỉ số | Cách tính |
|---|---|
| Tỉ lệ sử dụng sân | Phút trận thực tế / phút ca đã giữ, theo sân và theo cơ sở |
| Độ trễ trung bình | Trung bình (giờ bắt đầu thực − giờ dự kiến) |
| Thời lượng trận | Trung bình, trung vị theo thể thức; so với ước tính |
| Tỉ lệ xử thua vắng mặt | Số `WALKOVER` / tổng trận |
| Tranh chấp và khiếu nại | Số tranh chấp, thời gian phân xử trung bình, số khiếu nại, tỉ lệ được chấp nhận |
| Sự cố | Số theo loại, thời gian xử lý trung bình |
| Trọng tài | Số trận, phút, điểm chấm trung bình mỗi người |
| Dự đoán | Điểm Brier, số trận lật kèo |
| Tài chính | Lệ phí thu, phí nền tảng, tiền thuê từng chủ sân, hoàn tiền |
| So với giải trước | Cùng BTC, cùng môn: các chỉ số trên tăng / giảm (dùng `periodCompare` sẵn có) |

Giải xuyên sân: mỗi chủ sân nhận phần của cơ sở mình (ca, phút dùng, tiền thuê). Xuất PDF / Excel.

**API:** `GET /tournaments/{id}/report`, `GET /tournaments/{id}/report/export?format=pdf|xlsx`, `GET /tournaments/{id}/athletes/{userId}/card`, `POST /tournaments/{id}/athletes/me/card/share`.

**Nghiệm thu:** giải xong trong 1 phút có báo cáo; tỉ lệ sử dụng sân khớp với tính tay trên dữ liệu thử.

---

## F18. Chế độ mô phỏng giải

**Mục tiêu.** Chạy trọn một giải (hoặc ngày hội) bằng người chơi ảo, tăng tốc thời gian, để trình diễn khi bảo vệ và để kiểm thử tải bộ điều phối, tranh chấp, sự cố. Dựa trên `DemoTournamentFillService` đã có (lấp người đăng ký qua đúng luồng thật).

**Phạm vi an toàn**
- Chỉ Admin bật, chỉ trên giải đánh dấu `IsSimulation = true` tạo từ màn mô phỏng.
- Giải mô phỏng không tính Elo, không cộng trừ Fair Play, không hiện công khai, tiền chỉ đi giữa các tài khoản demo.

**Đồng hồ ảo:** mọi mốc thời gian của giải (gọi trận, hạn xác nhận, xử thua, nhắc) đọc qua `ITournamentClock`; giải thường dùng giờ thật, giải mô phỏng dùng giờ ảo tăng tốc ×1 đến ×60. Đây là thay đổi lớn: mọi chỗ đang dùng `DateTimeOffset.UtcNow` trong luồng giải phải đi qua đồng hồ này.

**Người chơi ảo (bot)** với tỉ lệ chỉnh được:

| Hành vi | Mặc định |
|---|---|
| Có mặt khi bị gọi | 95% |
| Thời gian từ lúc gọi tới lúc điểm danh | 1–8 phút (ảo) |
| Kết quả từng điểm | Theo `p` suy từ Elo (F16) |
| Bỏ cuộc giữa trận | 1% |
| Xác nhận tỉ số đúng | 90%; không làm gì 7%; tranh chấp 3% |
| Khai sai tỉ số | 2% |
| Trận kéo dài bất thường | 5% |

**Kịch bản dựng sẵn:** "Giải cầu lông 16 người, 4 sân, AUTO"; "Giải bóng đá 8 đội vòng bảng"; "Ngày hội 3 môn, 2 cơ sở"; "Ngày xấu" (nhiều vắng mặt, một sân bảo trì giữa chừng, tranh chấp liên tục).

**Điều khiển:** bắt đầu, tạm dừng, đổi tốc độ, chèn sự cố tay (khóa một sân, cho một người vắng), xem bàn điều phối và màn hình sân chạy thật.

**Kết quả:** báo cáo F17 của lần mô phỏng, cộng số liệu kỹ thuật: thời gian xử lý mỗi lần điều phối, số lần xung đột khóa, số sự kiện / giây.

**API:** `POST /admin/simulations {scenario, speed, rates}`, `POST /admin/simulations/{id}/start|pause|speed|inject`, `GET /admin/simulations/{id}`.

**Nghiệm thu:** kịch bản 16 người chạy ×30 xong trong < 5 phút thật, không có trận nào kẹt trạng thái, không người nào bị gọi chồng; chạy lại cùng hạt giống ngẫu nhiên ra cùng kết quả.

---

## II.2 Tổng hợp thay đổi

### Bảng / trường mới

| Bảng / trường | Tính năng |
|---|---|
| `Tournament.RunMode`, `ScoreMode`, `DispatcherPaused`, `FestivalId`, `IsSimulation` | F1, F3, F4, F15, F18 |
| `BracketMatch`: `CourtId`, `PlannedStart/End`, `EtaStart`, `CalledAt`, `CallDeadlineAt`, `ActualStartAt/EndAt`, `SuspendedAt`, `SuspendReason`, `BlockedReason`, `IsPinned`, `BracketSide`, `RoundNo`, `NextMatchId/Slot`, `LoserNextMatchId/Slot` | F1, F4, F10, F12 |
| `MatchEvent`, `MatchScoreRevision`, `MatchScorerLock` | F2, F6 |
| `MatchCallProposal`, `CourtHold` | F4 |
| `TournamentIncident` | F5 |
| `RefereeRating`, `MatchOfficial.CheckedInAt` | F7 |
| `Suspension`; `SportFormat`: `YellowCardsForBan`, `RedCardBanMatches`, `SecondYellowIsRed`, `ResetYellowsAfterGroupStage`, `PersonalFoulsForEjection`, `ScoringSystem`, `GamesPerSet`, `TiebreakAt`, `TiebreakPoints` | F6, F8 |
| `ScheduleRun`, `ParticipantUnavailability` | F10 |
| `TournamentDraw`, `DrawEntry` | F11 |
| `TournamentWaitlist`, `TeamSubstitution` | F13 |
| `TournamentFacility`; trạng thái duyệt `PENDING_FACILITIES` | F14 |
| `SportFestival`, `FestivalUnit`, `FestivalUnitMember`, `FestivalMedal`, `CourtSport` | F15 |
| `TournamentReport`, `AthleteCard` | F17 |
| `Account.SelfReportBannedUntil` | F3 |

### Cài đặt Admin mới (nhóm Tournament)

| Khóa | Mặc định | Tính năng |
|---|---|---|
| `TournamentAutoStartAfterCheckInMinutes` | 2 phút | F1 |
| `TournamentScoreConfirmMinutes` | 5 phút | F3 |
| `TournamentDisputeResolveMinutes` | 15 phút | F3 |
| `TournamentFalseScorePenalty` / `BanThreshold` / `WindowDays` / `SelfReportBanDays` | −5 / 3 / 90 / 30 | F3 |
| `TournamentCallWindowMinutes` | 10 phút | F4 |
| `TournamentCallAckWarnMinutes` | 5 phút | F4, F5 |
| `TournamentNoShowGraceMinutes` | 2 phút | F4 |
| `TournamentChangeoverMinutes` | 5 phút | F4, F9, F10 |
| `TournamentLateBoostMinutes` | 15 phút | F4 |
| `TournamentProposalExpireMinutes` | 2 phút | F4 |
| `TournamentEtaNotifyShiftMinutes` | 20 phút | F4, F10 |
| `TournamentDispatchIntervalSeconds` | 30 giây | F4 |
| `TournamentOverrunFactor` / `ScoreLateFactor` | 1,5 / 2 | F5 |
| `TournamentSuspendedWarnMinutes` | 20 phút | F5 |
| `TournamentIncidentEscalateMinutes` / `IncidentAdminMinutes` | 5 / 15 phút | F5 |
| `TournamentRefereeMaxConsecutive` / `RefereeMinRestMinutes` / `RefereeMaxPerDay` | 3 / 10 phút / 10 | F7 |
| `TournamentCapacityUtilization` / `CapacityBlock` | 0,85 / tắt | F9 |
| `TournamentSolverTimeBudgetSeconds` | 5 giây | F10 |
| `TournamentWaitlistConfirmMinutes` / `MaxSubstitutions` / `WithdrawAnnulThreshold` | 120 phút / 2 / 0,5 | F13 |
| `TournamentMaxFacilities` / `MaxFacilityRadiusKm` / `FacilityRespondMinutes` | 4 / 15 km / 12 giờ | F14 |
| `TournamentTravelSpeedKmh` / `TravelBufferMinutes` | 20 km/h / 10 phút | F14 |
| `TournamentUpsetThreshold` / `ChampionSimulations` | 0,4 / 10.000 | F16 |

### Sự kiện realtime mới
`matchStatusChanged`, `matchCalled`, `courtFreed`, `queueChanged`, `proposalCreated`, `tournamentEtaChanged`, `scoreSubmitted`, `scoreConfirmed`, `scoreDisputed`, `scoreResolved`, `liveEvent`, `incidentOpened`, `incidentUpdated`, `incidentClosed`, `drawStep`, `medalTableChanged`, `predictionUpdated`.

### Worker / job
- `TournamentDispatchWorker` (mới, 30 giây): điều phối, hết hạn gọi, tự xác nhận tỉ số, quét sự cố, nâng mức sự cố.
- `TournamentWorker` (5 phút, có sẵn) thêm: hết hạn danh sách chờ, hết hạn chủ sân phản hồi (F14), sinh báo cáo sau giải, tính lại % vô địch bị lỡ.
- Tác vụ theo sự kiện trong tiến trình: chạy điều phối ngay khi trận chốt / sân trống.

### Kiểm thử bắt buộc
- Kiểm thử đơn vị: bảng chuyển trạng thái F1 (mọi cặp hợp lệ / không hợp lệ); bộ máy tính điểm từng môn F6; thuật toán bốc thăm (cùng đầu vào ra cùng kết quả) F11; ghép cặp Swiss và rơi nhánh thua F12; công thức sức chứa F9; xác suất trong trận F16.
- Kiểm thử đồng thời: hai trận xong cùng lúc không gọi trùng sân; hai thiết bị gửi tỉ số cùng lúc; gửi lại sự kiện trùng.
- Kiểm thử tích hợp: chạy trọn kịch bản mô phỏng F18 trong bộ test.

### Rủi ro chính và cách giảm

| Rủi ro | Cách giảm |
|---|---|
| Phá giải đang chạy | Mặc định `FIXED_SCHEDULE` + `REFEREE_ONLY`; chỉ giải tạo mới mới bật được chế độ mới |
| Bộ điều phối gọi trùng / kẹt | Khóa theo giải, lưới an toàn 30 giây, nút tạm dừng, kiểm thử đồng thời và mô phỏng |
| Tranh chấp làm đứng sơ đồ | Chỉ chặn trận kế của hai bên liên quan; nút "Cho đi tạm"; hạn phân xử 15 phút |
| Tự báo tỉ số bị lạm dụng | Phân xử có kết luận, phạt khai sai, mất quyền tự báo |
| Dòng tiền giải xuyên sân sai | Tận dụng `TournamentCourtRental.OwnerId` sẵn có; hoàn / chuyển tiền tính riêng từng cơ sở; kiểm thử hoàn tiền cho từng nhánh hủy |
| Đồng hồ ảo làm sai giờ giải thật | `ITournamentClock` chỉ trả giờ ảo khi `IsSimulation = true`; kiểm thử riêng |
| Khối lượng quá lớn | Làm đúng thứ tự giai đoạn; mỗi giai đoạn kết thúc ở trạng thái chạy được và demo được |
