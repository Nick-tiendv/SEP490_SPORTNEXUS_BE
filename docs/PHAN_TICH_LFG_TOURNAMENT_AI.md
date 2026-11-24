# Phân tích LFG – Tournament – AI Chatbot (19/11/2026)

Tài liệu mô tả cách 3 tính năng đang chạy ở BE, API theo vai trò, lỗi đã tìm thấy, gợi ý sửa và phần còn thiếu.

Ký hiệu mức độ:
- 🔴 lỗi nặng: mất / sinh tiền, sai quyền
- 🟡 lỗi chức năng
- ⚪ nhỏ / dọn dẹp

Ký hiệu cách kiểm chứng:
- **[Đã test]**: đã chạy test trên DB thật và tái hiện được
- **[Đọc code]**: suy ra từ code, chưa tái hiện

---

## 1. LFG – Ghép kèo

### 1.1 Cách hoạt động

**Tạo kèo (chủ kèo)**
- Chủ kèo chọn 1 ca trống. BE **đặt sân thật** qua luồng đặt sân chuẩn và trừ 100% tiền sân từ ví chủ kèo.
- Kèo phải tạo **trước giờ chơi ít nhất 2 ngày**.
- Có thể gộp tối đa **6 ca liền nhau** thành 1 buổi (`numberOfSlots`), để kèo luôn gắn với đúng 1 đơn sân.
- Giá mỗi người = `floor(tiền sân / tổng số người)`, trong đó tổng số người = chủ kèo + bạn đi cùng + số người cần tìm. Chủ kèo không tự đặt giá.
- Số người cần tìm từ 1 đến 30. Tổng số người không vượt `Court.MaxPlayers × 1.5` (nếu sân có khai báo sức chứa).
- Có nhãn trình độ (`skillLevelTag`) và mô tả.
- **Mang bạn bè đi cùng** (`friendIds`, tối đa 20 người), có 2 chế độ:
  - `SELF`: bạn được giữ chỗ (trạng thái INVITED) và phải tự xác nhận, trả tiền trong 24 giờ, không quá mốc chốt.
  - `PAYER`: người mời trả hộ, bạn vào kèo luôn.
- **Kèo đối kháng** (`sideSize`): chia phe A (phe chủ kèo) và phe B, mỗi phe tối đa `sideSize` người. Thể thức phải hợp với môn (bóng đá 5/7/11, bóng rổ 3/5/7) và với `Court.TeamSize`.
- **Kèo đội** (`hostTeamId`): đội chủ kèo phải có đúng `sideSize` thành viên đang hoạt động. Chỉ đội trưởng đội khác được nhận kèo thay cả đội (`challengerTeamId`) và trả luôn cho cả đội: giữ `giá mỗi người × sideSize` trong ví đội trưởng, thành viên không bị giữ tiền. Thành viên đội chủ kèo cũng không trả, vì chủ kèo đã trả tiền sân.
- Kèo mới tạo chỉ gửi thông báo cho những người phù hợp nhất (theo khảo sát và hành vi), không phát cho toàn hệ thống.

**Nhận suất (người chơi)**
- Theo cơ chế "Flash Claim": ai nhận trước được suất. Dòng kèo bị khóa (`FOR UPDATE`) nên không bị 2 người cùng nhận suất cuối.
- Phần tiền của người nhận được **tạm giữ trong ví của chính họ** (FrozenBalance), chưa chuyển cho ai.
- Người bị chặn không nhận được suất:
  - điểm Fair Play thấp hoặc đang bị cấm;
  - chưa làm onboarding;
  - tài khoản bị khóa.

**Chốt tiền**
- Khi người chơi check-in, hoặc sau khi ca kết thúc + 2 giờ (job `LfgEscrowReleaseWorker`):
  - phần tiền của người chơi gắn vào đơn sân thành 1 dòng góp tiền;
  - chủ kèo được hoàn đúng số đó.
- Khi đơn sân hết hạn khiếu nại, toàn bộ tiền chuyển cho chủ sân.
- Nếu có báo cáo (report) đang mở về kèo hoặc đơn sân thì tiền được giữ lại cho tới khi Admin xử lý xong.

**Mốc chốt 48 giờ trước giờ chơi (`LfgRules`)**

| Tình huống | Trước mốc chốt | Sau mốc chốt |
|---|---|---|
| Kèo chưa đủ người | — | Job tự hủy kèo và đơn sân, hoàn 100% cho mọi người |
| Lời mời chưa xác nhận | Hết hạn sau 24 giờ thì nhả suất | Hết hạn đúng mốc chốt, khiến kèo thiếu người và bị hủy |
| Người chơi rời kèo | Hoàn 100%, mở lại suất | **Không hoàn.** Tiền đang giữ chuyển thẳng cho chủ kèo, bị trừ 10 điểm Fair Play, suất không mở lại |
| Chủ kèo hủy kèo | Hoàn 100% cho mọi người, chủ kèo bị trừ 10 điểm Fair Play | Hoàn 100% cho mọi người **và** chủ kèo mất 50% tiền sân để chia đều bồi thường cho người đã vào kèo, bị trừ 20 điểm Fair Play |
| Chủ kèo loại người chơi | Được (hoàn tiền) | Không loại được người đã vào |

**Bên thứ ba hủy**
- Chủ sân hủy đơn sân của kèo: kèo bị hủy theo, người tham gia được hoàn 100%. Chủ sân bị phạt như khi hủy đơn thường.
- Admin có 2 cách:
  - chỉ hủy kèo (chủ kèo vẫn giữ sân);
  - hủy cả đơn sân, kèm % hoàn tiền tùy chọn.

### 1.2 API

**Player** (`/api/v1/lfgs`)

| Method | Route | Việc |
|---|---|---|
| GET | `/` | Tìm kèo: môn, thể thức, giờ, giá, số suất, trình độ, từ khóa, vị trí / bán kính, sắp xếp |
| GET | `/recommended` | Kèo gợi ý theo khảo sát |
| GET | `/my-cards` | Kèo mình tạo |
| GET | `/joined` | Kèo mình tham gia |
| GET | `/{id}` | Chi tiết kèo |
| POST | `/` | Tạo kèo |
| PUT | `/{id}` | Sửa số người / trình độ / mô tả |
| POST | `/{id}/cancel` | Chủ kèo hủy kèo |
| POST | `/{id}/claim` | Nhận suất (lẻ / nhóm / đội) |
| POST | `/{id}/invitation/accept` · `/decline` | Người được mời xác nhận / từ chối |
| POST | `/{id}/leave` | Rời kèo (bắt buộc có lý do) |
| DELETE | `/{id}/participants/{userId}` | Chủ kèo loại người chơi |
| DELETE | `/{id}/group/{friendId}` | Người mời bỏ bớt bạn trong nhóm của mình |
| POST | `/{id}/participants/{userId}/approve` · `/reject` | Duyệt / từ chối (còn sót lại, kèo hiện luôn là Flash Claim) |
| GET | `/cancel-reasons` | Danh sách lý do hủy có sẵn |
| GET | `/{id}/qr-ticket` | Vé QR của người tham gia (chủ kèo dùng vé của đơn sân) |

**Owner**
- Không có API riêng cho LFG. Đơn sân của kèo hiện trong lịch và danh sách đơn của chủ sân. Chủ sân hủy đơn thì kèo bị hủy theo.

**Admin** (`/api/v1/admin/lfgs`)
- `GET /`: danh sách kèo
- `GET /statistics`: thống kê
- `GET /{id}`: chi tiết
- `POST /{id}/cancel`: hủy kèo, chọn hủy luôn đơn sân hay không và % hoàn

### 1.3 Lỗi

| # | Mức | Lỗi | Chỗ | Gợi ý sửa |
|---|---|---|---|---|
| L1 | 🟡 [Đọc code] | Sửa kèo (`PUT`) không khóa dòng kèo. Nếu có người nhận suất đúng lúc chủ kèo đổi số người, suất vừa nhận có thể bị ghi đè và giá mỗi người bị tính lại, lệch với số tiền người đó đã bị giữ | `LfgService.UpdateAsync` | Khóa kèo bằng `GetLfgCardForUpdateAsync` trong transaction, giống luồng nhận suất |
| L2 | ⚪ [Đọc code] | Chủ kèo hủy sau mốc chốt: tiền bồi thường 50% chia cả cho những người **chính chủ kèo trả hộ** (PAYER). Tức là chủ kèo tự bồi thường cho người mình đã trả tiền | `LfgService.CancelAsync` | Chỉ bồi thường cho người tự trả tiền (`PaidById == null`), hoặc cộng phần của người được trả hộ vào người trả hộ |
| L3 | ⚪ [Đọc code] | Khi tạo kèo nhiều ca, BE gộp ca và commit **trước**, rồi mới đặt sân. Nếu server sập giữa 2 bước, các ca bị gộp vĩnh viễn | `LfgService.CreateAsync` | Chấp nhận được. Nếu muốn chặt thì gộp ca và đặt sân trong cùng 1 transaction |
| L4 | ⚪ | `RequireApproval` luôn là false, nên `approve` / `reject` và trạng thái PENDING gần như không còn dùng | | Bỏ hẳn, hoặc ghi rõ trong tài liệu API là không dùng nữa |
| L5 | ⚪ | Danh sách tìm kèo vẫn hiện kèo đội, nhưng người chơi lẻ không nhận được (nhận thì bị 400) | `SearchAsync` | Thêm bộ lọc / cờ `isTeamCard` để FE hiển thị riêng |

### 1.4 Còn thiếu / nên có
- Danh sách chờ khi kèo đã đủ người. Khi có người rời trước mốc chốt, báo cho người đang chờ.
- Đổi giờ / dời kèo: hiện chỉ có cách hủy rồi tạo lại.
- Chủ kèo xem được ai đã check-in ngay trên màn kèo (dữ liệu đã có `IsCheckedIn`, chỉ thiếu hiển thị gọn trong chi tiết).
- Chat nhóm trong kèo (nếu còn thời gian).

---

## 2. Tournament – Giải đấu

### 2.1 Cấu trúc và ai được tổ chức

- **Giải tổng** chứa nhiều **bảng đấu con** (ví dụ Đơn nam, Đôi nam nữ). Người chơi đăng ký vào **bảng con**; đăng ký vào giải tổng bị chặn.
- **Người tổ chức (BTC):**
  - **Chủ sân**, tại cơ sở của mình: giải được duyệt ngay (`APPROVED`).
  - **Người chơi (người ngoài)**, tại bất kỳ cơ sở nào đã được duyệt và không bị khóa: giải ở trạng thái `PENDING`, **chỉ Admin duyệt**. Trong lúc chờ duyệt, giải không nhận đăng ký.
- Cơ sở chưa được duyệt hoặc đang bị khóa thì không tạo được giải.

### 2.2 Thể lệ (đang được kiểm tra trong code)

**Cấp độ (`tier`) và điều kiện Elo**

| Cấp độ | Điều kiện mặc định | Ghi chú |
|---|---|---|
| `AMATEUR` (ao làng) | Không xét Elo | |
| `SEMI_PRO` | Elo ≥ 1200 và ≥ 3 trận giải | BTC sửa được `minRating`, `maxRating`, `minRatedMatches` |
| `PRO` | Elo ≥ 1500 và ≥ 10 trận giải | Như trên |

- Đăng ký cá nhân thì xét Elo cá nhân. Đăng ký theo đội thì xét Elo đội; đội chưa có Elo thì lấy trung bình Elo cá nhân các thành viên.
- Mọi người thi đấu (kể cả từng thành viên của đội) phải **có Elo cá nhân của môn**, tức là đã làm khảo sát toàn diện.

**Mục đích (`purpose`)**

| Mục đích | Luật |
|---|---|
| `EXCHANGE` (mặc định) | Giải giao lưu |
| `COMMERCIAL` | Giải thương mại |
| `DEVELOPMENT` | Bắt buộc từ cấp SEMI_PRO trở lên |
| `INTERNAL` | Chỉ tham gia qua **lời mời** của BTC; riêng BTC được tự đăng ký. Không hiện trong gợi ý của AI |

BTC không được tự đăng ký giải của mình, trừ giải `INTERNAL`.

**Thể thức đăng ký của bảng con**

| Thể thức | Cách đăng ký | Luật theo môn |
|---|---|---|
| `SINGLES` | Cá nhân | Không dùng cho môn đồng đội |
| `PREMADE_TEAMS` | Theo đội đã lập (`teamId`) | Môn đồng đội (bóng đá, bóng rổ) **bắt buộc** thể thức này. Đánh đôi môn vợt thì mỗi đội đúng 2 người. Đội phải cùng môn với giải, không bị khóa, số thành viên trong khoảng `minTeamSize`–`maxTeamSize` |
| `RANDOM_DOUBLES` | Cá nhân, BTC bốc thăm ghép cặp (`execute-random-pairing`) | Số người phải chẵn |

**Lịch**
- Ngày bắt đầu phải ở tương lai; giải kéo dài tối đa 1 năm.
- Hạn đăng ký mặc định là 24 giờ trước ngày bắt đầu, và không được sau ngày bắt đầu.

**Số lượng**
- `maxParticipants` ≥ 2. `minParticipants` từ 2 đến số tối đa (mặc định 2).
- Bảng đội đếm theo số đội.

**Điều lệ (`rules`)**
- Văn bản tự do, tối đa 8000 ký tự, kèm 1 ảnh (link http/https).

**Lệ phí**
- Giữ trong ví người trả (FrozenBalance).
- Hủy đăng ký **trước** hạn: hoàn 100%. **Sau** hạn: vẫn rút được nhưng không hoàn.
- Giải kết thúc: lệ phí chuyển cho **BTC**, trừ phí nền tảng (cùng % với phí đặt sân).
- Giải bị hủy: hoàn 100%.
- Chỉ đổi được lệ phí khi bảng chưa có ai đăng ký.

**Giải thưởng**
- Giải mới: **chỉ để hiển thị**, BTC tự trao ngoài hệ thống, không giữ quỹ trong ví.
- Giải cũ có quỹ thưởng: tự trả giải Nhất / Nhì khi chung kết xong. Đấu đội thì chia đều cho các thành viên.

**Hết hạn đăng ký mà thiếu người** (job `TournamentWorker`)
- Hệ thống báo BTC và cho **24 giờ** để chọn `CANCEL` / `EXTEND` (gia hạn) / `CONTINUE` (vẫn đá, cần ít nhất 2 đấu thủ).
- Quá 24 giờ không chọn thì hệ thống tự hủy và hoàn lệ phí.

**Sinh sơ đồ (`generate-bracket`)**
- Chọn 1 trong 3 thể thức:
  - `KNOCKOUT`;
  - `ROUND_ROBIN`;
  - `GROUP_KNOCKOUT` (chia bảng khoảng 4 đội, rồi vào loại trực tiếp).
- Không chọn thì hệ thống gợi ý theo số đấu thủ.
- Hạt giống xếp theo Elo.
- Sinh xong, giải chuyển `IN_PROGRESS`, chốt danh sách. Không sinh lại được.

**Sân thi đấu**
- Chủ sân giữ khung giờ cho giải (`court-blocks`): các ca chuyển sang Reserved.
- BTC là người ngoài **phải tự đặt sân như khách thường**; chỉ chủ sân mới giữ khung giờ được.
- BTC phân sân cho từng trận (`assign-court`) hoặc xếp tự động (`auto-schedule`, có khoảng nghỉ tối thiểu giữa 2 trận của một đấu thủ và không trùng trọng tài).

**Nhân sự**
- Trọng tài, người nhập điểm và vai trò khác (`staff`), gán theo từng trận (`officials`).
- Trọng tài / người nhập điểm có tài khoản thì nhập tỉ số được.

**Tỉ số**
- Kiểm tra theo luật từng môn: tính theo set (cầu lông, tennis, pickleball) hoặc tổng điểm.
- Bóng đá: vòng bảng được hòa; loại trực tiếp phải có đội thắng, dùng luân lưu.
- Có kết quả đặc biệt `WALKOVER` (không ra sân) / `RETIRED` (bỏ cuộc).
- Sửa được tỉ số khi trận kế tiếp chưa đá xong.
- Elo chỉ cập nhật **sau hạn khiếu nại kết quả** (`MatchComplaintMinutes`, mặc định 15 phút) và khi không có khiếu nại đang mở.

**Vắng mặt**
- 15 phút sau giờ bắt đầu ca, nếu chỉ 1 bên đã check-in thì bên kia bị xử thua (walkover) và trừ điểm Fair Play.

**Vé QR**
- Mỗi người có vé riêng. Quét vé để check-in. Người thua bị check-out tự động.

**Admin**
- Duyệt / từ chối giải, khóa / mở khóa, hủy giải.
- Khóa cơ sở thì các giải chưa kết thúc tại đó bị tạm hoãn.

### 2.3 API

**Player – người thi đấu** (`/api/v1/tournaments`)

| Method | Route | Việc |
|---|---|---|
| GET | `/`, `/search` | Danh sách / tìm giải |
| GET | `/{id}` | Chi tiết |
| GET | `/{id}/participants` | Danh sách đấu thủ |
| GET | `/{id}/bracket` | Sơ đồ thi đấu |
| GET | `/{id}/standings` | Bảng xếp hạng |
| GET | `/{id}/court-schedule` | Lịch sân |
| POST | `/{id}/join?teamId=` | Đăng ký |
| POST | `/{id}/cancel` | Hủy đăng ký |
| GET | `/my-registrations`, `/my-matches` | Giải / trận của tôi |
| GET | `/{id}/qr-ticket` | Vé QR |
| GET | `/my-invitations` | Lời mời giải nội bộ |
| POST | `/invitations/{id}/respond` | Trả lời lời mời |
| GET | `/api/v1/matches/{matchId}` | Chi tiết trận |

**BTC – chủ sân hoặc người chơi tổ chức** (role `Owner,Player`)

| Method | Route | Việc |
|---|---|---|
| POST | `/` | Tạo giải |
| PUT | `/{id}` | Sửa thông tin / lịch / điều lệ / lệ phí |
| GET | `/my-tournaments?scope=` | Giải của tôi (`scope=facility` = giải tại cơ sở của tôi) |
| POST | `/{id}/invitations` | Mời người (giải nội bộ) |
| GET | `/{id}/invitations` | Danh sách lời mời |
| DELETE | `/invitations/{id}` | Hủy lời mời |
| POST | `/{id}/participants` | Thêm người (nay chuyển thành gửi lời mời) |
| DELETE | `/{id}/participants/{pid}` | Xóa đấu thủ |
| POST | `/{id}/check-in` | Điểm danh |
| POST | `/{id}/execute-random-pairing` | Bốc thăm ghép đôi |
| POST | `/{id}/generate-bracket?format=` | Sinh sơ đồ |
| POST | `/{id}/registration-decision` | Quyết định khi thiếu người |
| POST | `/{id}/auto-schedule` | Xếp lịch tự động |
| PUT | `/api/v1/matches/{id}/score` | Nhập tỉ số |
| PUT | `/api/v1/matches/{id}/officials` | Gán trọng tài |
| PUT | `/api/v1/matches/{id}/assign-court` | Phân sân |
| POST / GET / PUT / DELETE | `/{id}/staff…` | Quản lý nhân sự |
| PATCH | `/{id}/cancel-tournament` | Hủy giải |
| DELETE | `/{id}` | Xóa giải (chỉ khi chưa có ai đăng ký) |

**Chỉ Owner**
- `POST /{id}/court-blocks`: giữ khung giờ sân cho giải.
- `POST /{id}/court-blocks/release`: trả khung giờ.

**Admin** (`/api/v1/admin/tournaments`)
- `GET /`, `GET /statistics`
- `PATCH /{id}/approve`, `/reject`, `/lock`, `/unlock`, `/cancel`

### 2.4 Lỗi

| # | Mức | Lỗi | Chỗ | Gợi ý sửa |
|---|---|---|---|---|
| T1 | 🔴 [Đã test] | **Hủy đăng ký theo đội hoàn tiền sai người, sinh ra tiền.** Đội trưởng A trả 100k. Thành viên B (không trả gì) bấm hủy: B nhận 100k, còn 100k của A vẫn bị giữ. Sau đó BTC hủy giải thì A được hoàn thêm 100k, tức hệ thống chi ra 200k. Ngoài ra **bất kỳ thành viên nào cũng hủy được cả đội**. Bảng ghép đôi ngẫu nhiên cũng dính (sau bốc thăm, 2 người thành 1 đội) | `TournamentService.CancelRegistrationAsync` | Hoàn theo **ví đã trả**, dựa vào giao dịch `FREEZE` gắn với `ReferenceId = tournamentId`, giống cách `ReturnTournamentMoneyAsync` đang làm. Chỉ người đã đăng ký / đội trưởng mới được hủy cho cả đội. Bảng ghép đôi: chỉ hủy người bấm và hoàn đúng phần của họ (hoặc khóa hủy sau khi đã bốc thăm) |
| T2 | 🔴 [Đã test] | **BTC xóa đấu thủ thì không hoàn lệ phí.** Tiền vẫn bị giữ trong ví người chơi. Khi giải kết thúc, quyết toán gom toàn bộ tiền đang giữ chuyển cho BTC, tức BTC xóa người xong vẫn thu được lệ phí. Người bị xóa cũng không nhận được thông báo | `RemoveParticipantAsync` | Hoàn lệ phí theo ví đã trả, gửi thông báo, ghi lý do |
| T3 | 🟡 [Đã test] | BTC điểm danh bằng mã QR trên vé (dạng `TN-xxxx`) luôn bị 400. Hàm chỉ hiểu dạng cũ `TOURNAMENT:...` hoặc GUID | `CheckInParticipantAsync` | Tra theo `QrCode == mã`, hoặc chuyển sang dùng màn quét QR chung (`CheckInService` vẫn chạy đúng) |
| T4 | 🟡 [Đọc code] | Giữ sân cho giải không khóa ca. Nếu chạy cùng lúc với một lượt đặt sân, có thể ghi đè ca "Đã đặt" thành "Giữ cho giải" trong khi đơn của khách vẫn còn hiệu lực | `TournamentCourtService.BlockAsync` | Lấy ca bằng `SELECT … FOR UPDATE`, kiểm tra lại trạng thái trong transaction |
| T5 | 🟡 [Đọc code] | Bảng ghép đôi ngẫu nhiên vẫn sinh được sơ đồ khi **chưa bốc thăm**, hoặc khi có người đăng ký **sau** lúc bốc thăm: người chưa có cặp thành một "đội" 1 người | `GenerateBracketAsync` | Bảng `RANDOM_DOUBLES` bắt buộc mọi người đã có cặp; chặn đăng ký sau khi đã bốc thăm |
| T6 | 🟡 [Đọc code] | Giải do người ngoài tạo đang `PENDING` mà Admin không duyệt thì **không bao giờ hết hạn**, vì job chỉ xử lý giải đã duyệt | `ProcessRegistrationDeadlinesAsync` | Quá ngày bắt đầu mà vẫn PENDING thì tự từ chối và báo BTC |
| T7 | 🟡 [Đọc code] | Điều lệ và ảnh **sửa được cả khi giải đang thi đấu**, và không báo cho người tham gia (chỉ đổi lịch mới có thông báo) | `UpdateTournamentInfoAsync` | Sau khi chốt danh sách thì khóa điều lệ, hoặc vẫn cho sửa nhưng gửi thông báo |

### 2.5 Người ngoài tổ chức giải – lỗ hổng quy trình

1. **Chủ sân không được hỏi.** Người chơi tạo giải tại cơ sở của người khác, và chỉ Admin duyệt. Chủ sân không có bước đồng ý / từ chối, cũng không nhận được thông báo.
   → Gợi ý: thêm bước **chủ sân chấp thuận** trước khi Admin duyệt, hoặc thay hẳn bước Admin. Báo cho chủ sân khi có yêu cầu.
2. **Không bắt buộc có sân.** Giải được duyệt, nhận đăng ký và sinh sơ đồ mà BTC chưa đặt ca nào. Nhập tỉ số không phụ thuộc vào sân.
   → Gợi ý: trước khi sinh sơ đồ (hoặc trước khi duyệt) phải có ca đã giữ / đã đặt đủ cho số trận; ít nhất phải hiện cảnh báo.
3. **Không kiểm tra người tổ chức.** BTC nhận toàn bộ lệ phí (trừ phí nền tảng) mà không cần eKYC hay điểm Fair Play tối thiểu.
   → Gợi ý: người chơi muốn tổ chức giải thu phí phải đã xác minh danh tính và có điểm uy tín tối thiểu; hoặc chỉ cho tổ chức giải miễn phí.
4. **Giải thưởng chỉ để hiển thị**, BTC tự trao ngoài hệ thống. Người chơi không có gì đảm bảo.
   → Gợi ý: hiện rõ "Giải thưởng do BTC tự trao" ở trang giải, hoặc cho BTC tùy chọn ký quỹ thưởng (code ký quỹ cũ vẫn còn).
5. **Chủ sân không nhận gì từ giải**, trừ tiền các ca mà BTC tự đặt. Như vậy là hợp lý, nhưng nên ghi rõ trong điều khoản.

### 2.6 Còn thiếu
- Đăng ký theo **danh sách chờ** khi bảng đã đủ người.
- Đội đổi thành viên sau khi đăng ký: hiện các dòng đăng ký được tạo ngay lúc đăng ký và không cập nhật theo đội.
- Báo cáo kết quả, giấy chứng nhận, trang lịch sử vô địch.
- Khiếu nại kết quả trận đã có (`MatchComplaints`), nhưng BTC chưa có màn hình xử lý riêng.

---

## 3. AI Chatbot (Trợ lý AI)

### 3.1 Cách hoạt động
- **Gemini chỉ hiểu câu hỏi**, trả về JSON gồm: `intent`, môn, khu vực, ngày, khung giờ, giá tối đa, số người cần tìm và 1 câu dẫn.
- **Danh sách kết quả là dữ liệu thật** do BE tự truy vấn, nên AI không bịa ra sân hay giá.
- Các ý định (`intent`):

| Intent | Việc |
|---|---|
| `SEARCH_COURT` | Ca trống trong 7 ngày tới (hoặc ngày người dùng nói), tối đa 5 cơ sở, mỗi cơ sở tối đa 6 ca |
| `SEARCH_LFG` | Gọi lại tìm kèo LFG, bán kính 30 km nếu có vị trí |
| `CREATE_LFG` | Gợi ý ca mở kèo được (sau mốc 2 ngày); người dùng bấm chọn thì BE tạo kèo qua luồng chuẩn |
| `SEARCH_TOURNAMENT` | Giải đã duyệt, đang mở đăng ký, không phải giải nội bộ |
| `APP_HELP` | Trả lời từ đoạn "kiến thức" viết sẵn trong system prompt |
| `OTHER` | Chào hỏi / từ chối lịch sự |

- Thiếu môn thì lấy môn duy nhất người dùng khai trong khảo sát. Thiếu vị trí thì lấy vị trí trong hồ sơ.
- BE tự bắt giờ sai trong câu (25h, 24:30, giờ kết thúc trước giờ bắt đầu) và hỏi lại.
- Mỗi người tối đa 5 câu / phút. Gemini tự đổi sang model dự phòng khi model đang dùng hết lượt.
- **Đặt sân / mở kèo từ gợi ý:** ca phải nằm trong danh sách AI vừa gợi ý ở chính cuộc trò chuyện đó. Sau đó đi qua luồng đặt sân / tạo kèo chuẩn.

### 3.2 API (`/api/v1/ai`, mọi người dùng đã đăng nhập)

| Method | Route | Việc |
|---|---|---|
| POST | `/chat` | Chat, tự tạo phiên mới |
| POST | `/sessions` | Tạo phiên |
| GET | `/sessions` | Danh sách phiên |
| GET | `/sessions/{id}/messages` | Tin nhắn của phiên |
| POST | `/sessions/{id}/chat` | Chat tiếp trong phiên |
| DELETE | `/sessions/{id}` | Xóa phiên |
| POST | `/messages/{messageId}/book` | Đặt ca từ gợi ý |
| POST | `/messages/{messageId}/lfg` | Mở kèo từ gợi ý |

### 3.3 Lỗi

| # | Mức | Lỗi | Chỗ | Gợi ý sửa |
|---|---|---|---|---|
| A1 | 🟡 [Đọc code] | **Lọc theo khu vực gần như không ra kết quả.** BE so khu vực người dùng nói ("Quận 7", "Thủ Đức") với *tên cơ sở + `StreetAddress`*. Sau khi đổi sang mô hình tỉnh / phường mới, `StreetAddress` chỉ còn số nhà, tên đường; tên phường / tỉnh nằm ở bảng `Province` / `Ward`. Ngoài ra "quận" đã bỏ sau sáp nhập 2025 nhưng người dùng vẫn quen nói | `AiAssistantService.SearchCourtsAsync`, `SearchLfgAsync` | So thêm với tên phường / tỉnh, kèm bảng quy đổi tên quận cũ sang phường mới; nếu lọc ra 0 kết quả thì nới điều kiện và nói rõ |
| A2 | 🟡 [Đọc code] | **Chỉ lấy 2000 ca đầu tiên** (sắp theo giờ) rồi mới lọc khung giờ và khu vực trong bộ nhớ. Hệ thống nhiều sân thì 2000 ca có thể chỉ là ca hôm nay / ngày mai, nên hỏi "tối thứ 7 ở X" dễ ra 0 kết quả | `SearchCourtsAsync` | Lọc khung giờ ngay trong câu SQL (theo giờ Việt Nam) và lọc khu vực theo phường / tỉnh trước khi `Take` |
| A3 | 🟡 [Đọc code] | **Giá "mỗi giờ" bị so với giá cả ca.** Prompt dạy `maxPrice` là giá mỗi giờ, câu trả lời in "từ Xđ/giờ", nhưng BE so với `CourtSlot.Price` là giá cả ca (thường 120 phút). Hỏi "dưới 100k/giờ" sẽ bỏ sót sân 180k/ca 2 giờ | `SearchCourtsAsync`, `ComposeReply` | Quy đổi về giá mỗi giờ (`Price / số giờ của ca`), hoặc đổi chữ thành "/ca" |
| A4 | 🟡 [Đọc code] | **Kiến thức trong prompt đã cũ:** "ca thường 60 phút, bóng đá 90 phút" (hiện mặc định 120 phút và do chủ sân chọn); chưa có gói đặt định kỳ / % giảm, mã giảm giá (voucher), luật phạt chủ sân hủy đơn | `BuildSystemPrompt` | Cập nhật đoạn kiến thức; tốt hơn là lấy thời lượng / % giảm từ cấu hình thật |
| A5 | ⚪ [Đọc code] | "7h tối" được hiểu là 19:00–19:00, chỉ khớp ca bắt đầu **đúng** 19:00. Với lưới 90 phút (06:00, 07:30…) có thể không có ca nào | `Window` / prompt | Một giờ cụ thể thì nới thành ±1 giờ |
| A6 | ⚪ [Đọc code] | Giới hạn 5 câu / phút chỉ đếm câu đã lưu. Gửi nhiều request cùng lúc, hoặc khi Gemini lỗi (không lưu log), thì không bị đếm | `ChatAsync` | Thêm policy rate limit của ASP.NET cho `/api/v1/ai/*` |
| A7 | ⚪ | Mở kèo từ AI chỉ được 1 ca (không có `numberOfSlots`); tìm giải bỏ qua khu vực và giá | | Thêm khi cần |

### 3.4 Còn thiếu (theo vai trò)
- **Player:** nhớ bối cảnh nhiều lượt đã có (10 lượt gần nhất). Thiếu: hỏi "đơn của tôi", "kèo tôi đã vào", "hủy đơn giúp tôi"; gợi ý theo lịch rảnh trong khảo sát.
- **Owner:** chưa có ý định nào cho chủ sân (doanh thu hôm nay, ca trống tuần này, khách hủy nhiều…). Chủ sân mở chatbot cũng chỉ được tìm sân như người chơi.
- **Admin:** chưa có màn xem log chat / thống kê ý định, để biết người dùng hỏi gì và AI trả lời sai ở đâu (dữ liệu đã lưu trong `AiPromptLogs.IntentExtracted`).

---

## 4. Thứ tự sửa gợi ý

1. **T1, T2** (lỗi tiền giải đấu): nặng nhất, sửa trước.
2. **T3, A1, A2, A3** (lỗi chức năng người dùng thấy ngay).
3. **L1, T4** (lỗi khi 2 thao tác chạy cùng lúc): thêm khóa dòng.
4. **T5, T6, T7, A4** và các quy trình ở mục 2.5 (cần nhóm thống nhất nghiệp vụ trước).

*Phạm vi đã đọc:* LfgService, LfgEscrowHelper, LfgCancellationHelper, LfgSettlementService, phần LFG của BookingSettlementService, AdminLfgService (phần hủy), TournamentService (tạo / sửa, đăng ký / hủy, xóa đấu thủ, điểm danh, sinh sơ đồ, nhập tỉ số, hủy / xóa / quyết toán / thưởng), TournamentService.Jobs, TournamentCourtService (giữ sân), AiAssistantService.
*Chưa đọc kỹ:* TournamentService.Staff / Invitations / Formats (chi tiết chia bảng, hạt giống), AdminTournamentService, LfgService.Recommend, GeminiClient, các API chỉ đọc dữ liệu.
