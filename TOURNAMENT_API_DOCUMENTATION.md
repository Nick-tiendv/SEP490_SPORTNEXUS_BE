# TÀI LIỆU TÍCH HỢP FRONTEND - HỆ THỐNG TOURNAMENT, TEAM & MATCH SCORING
> **Dự án**: SportNexus Backend (SEP490 - FPT University)  
> **Phiên bản API**: `v1`  
> **Cấu trúc phản hồi chung**: Tất cả API đều trả về dạng `ApiResponse<T>`:
> ```json
> {
>   "statusCode": 200,
>   "message": "Thông báo kết quả",
>   "data": { ... }
> }
> ```

---

## MỤC LỤC
1. [Sơ đồ Phân quyền & Vai trò (Roles)](#1-sơ-đồ-phân-quyền--vai-trò-roles)
2. [Vòng đời các trạng thái (State Machine)](#2-vòng-đời-các-trạng-thái-state-machine)
3. [Nhóm 1: Quản lý Đội thi đấu (Team & Members)](#nhóm-1-quản-lý-đội-thi-đấu-team--members)
4. [Nhóm 2: Quản lý Giải đấu của CourtOwner](#nhóm-2-quản-lý-giải-đấu-của-courtowner-role-owner)
5. [Nhóm 3: Dành cho Player & Khách xem Giải đấu](#nhóm-3-dành-cho-player--khách-xem-giải-đấu)
6. [Nhóm 4: Quản lý Trận đấu & Nhập điểm (Matches & Scoring)](#nhóm-4-quản-lý-trận-đấu--nhập-điểm-matches--scoring)
7. [Nhóm 5: Cổng quét Check-In Tổng hợp tại Sân](#nhóm-5-cổng-quét-check-in-tổng-hợp-tại-sân)
8. [Quy tắc Thẩm định Điểm theo Môn thể thao (Score Validation Rules)](#8-quy-tắc-thẩm-định-điểm-theo-môn-thể-thao)

---

## 1. Sơ đồ Phân quyền & Vai trò (Roles)

| Phân quyền | Header yêu cầu | Mô tả |
| :--- | :--- | :--- |
| **Public** | Không cần | Dành cho mọi người dùng (kể cả chưa đăng nhập): xem danh sách giải, xem chi tiết giải, xem sơ đồ nhánh đấu, xem chi tiết trận đấu, xem danh sách VĐV đã đăng ký. |
| **Player (User)** | `Authorization: Bearer {token}` | Người chơi đã đăng nhập: Tạo đội, thêm thành viên đội, đăng ký tham gia giải (`join`), lấy mã QR vé (`qr-ticket`), xem lịch sử giải của tôi (`my-registrations`), rút lui / hủy giải hoàn tiền (`cancel`). |
| **CourtOwner (Owner)** | `Authorization: Bearer {token}` (Role = `"Owner"`) | Chủ cơ sở thể thao: Tạo giải đấu, bốc thăm ngẫu nhiên, sinh sơ đồ nhánh đấu, thêm/xóa VĐV thủ công, điểm danh VĐV, nhập điểm trận đấu, phân sân thi đấu. |

---

## 2. Vòng đời các trạng thái (State Machine)

### A. Trạng thái Giải đấu (`Tournament.Status`)
```mermaid
stateDiagram-v2
    [*] --> OPEN: CourtOwner tạo giải
    OPEN --> IN_PROGRESS: CourtOwner bấm generate-bracket (Chốt sổ)
    IN_PROGRESS --> FINISHED: Trận Chung kết (Final) hoàn tất nhập điểm & Trao thưởng
```
- **`OPEN`**: Đang mở đăng ký. Người chơi nộp tiền vào ví sẽ bị đóng băng (`FrozenBalance`). Người chơi có thể bấm Hủy đăng ký (`/cancel`) để được hoàn tiền ngay.
- **`IN_PROGRESS`**: Đã chốt sổ danh sách, sinh nhánh đấu Knockout. Chặn mọi thao tác đăng ký mới hoặc hủy đăng ký. Các trận đấu bắt đầu diễn ra.
- **`FINISHED`**: Giải đấu kết thúc sau khi trận Chung kết hoàn tất. Hệ thống tự động giải ngân giải thưởng (`PAYOUT`) vào ví người thắng/đội thắng.

### B. Trạng thái Đăng ký của Người tham gia (`TournamentParticipant.PaymentStatus`)
- **`PENDING`**: Đang chờ thanh toán (nếu áp dụng cổng ngoài).
- **`PAID`**: Đã khấu trừ lệ phí giải đấu thành công và cấp vé QR.
- **`CHECKED_IN`**: Đã có mặt tại sân và được Ban tổ chức / Lễ tân quét mã QR điểm danh.
- **`REFUNDED`**: Đã hủy đăng ký thành công (khi giải còn `OPEN`), tiền đã hoàn từ `FrozenBalance` về lại ví.

### C. Trạng thái Trận đấu nhánh (`BracketMatch.Status`)
- **`PENDING`**: Trận đấu ở vòng sau, đang chờ xác định đủ 2 đối thủ từ các trận vòng trước.
- **`SCHEDULED`**: Đã xác định đủ 2 đấu thủ (được phân nhánh hoặc vừa thắng vòng trước tiến lên), sẵn sàng thi đấu.
- **`FINISHED`**: Đã thi đấu xong, đã nhập điểm và xác định bên chiến thắng.

---

## Nhóm 1: Quản lý Đội thi đấu (Team & Members)

> Dành cho thể thức thi đấu Đội / Đôi cố định (`PREMADE_TEAMS`). Đội trưởng tạo Team và **mời** thành viên; người được mời phải chấp nhận mới trở thành thành viên. Hoàn tất đội trước khi đăng ký giải.

### 1.1. Tạo đội mới
- **Endpoint**: `POST /api/v1/teams`
- **Quyền**: `Authorize` (Player)
- **Request Body**:
```json
{
  "name": "Hải Phòng Badminton Club",
  "logoUrl": "https://example.com/logo.png",
  "description": "Câu lạc bộ cầu lông phong trào"
}
```
- **Response** (`201 Created`):
```json
{
  "statusCode": 201,
  "message": "Tạo đội thi đấu thành công.",
  "data": {
    "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
    "name": "Hải Phòng Badminton Club",
    "logoUrl": "https://example.com/logo.png",
    "description": "Câu lạc bộ cầu lông phong trào",
    "createdById": "7b8e51b2-...",
    "createdByName": "Nguyễn Văn A",
    "totalMembers": 1,
    "members": [
      {
        "accountId": "7b8e51b2-...",
        "fullName": "Nguyễn Văn A",
        "phone": "0987654321",
        "avatarUrl": "https://...",
        "joinedAt": "2026-10-15T08:00:00Z"
      }
    ]
  }
}
```

### 1.2. Lấy danh sách các đội của tôi
- **Endpoint**: `GET /api/v1/teams/my-teams`
- **Quyền**: `Authorize` (Player)
- **Response** (`200 OK`): Trả về danh sách các đội mà người dùng đang làm Đội trưởng hoặc là thành viên.

### 1.3. Xem chi tiết đội
- **Endpoint**: `GET /api/v1/teams/{id}`
- **Quyền**: `Public` / `Authorize`
- **Response** (`200 OK`): Trả về thông tin đội, thông tin đội trưởng và danh sách toàn bộ thành viên.
- **Bảo vệ thông tin cá nhân**: `phone` của thành viên chỉ hiện với người trong đội (đội trưởng / thành viên) và Admin; người khác hoặc chưa đăng nhập nhận `null`.

### 1.4. Lấy danh sách thành viên trong đội
- **Endpoint**: `GET /api/v1/teams/{id}/members`
- **Quyền**: `Public` / `Authorize`
- **Bảo vệ thông tin cá nhân**: `phone` của thành viên chỉ hiện với người trong đội (đội trưởng / thành viên) và Admin; người khác hoặc chưa đăng nhập nhận `null`.

### 1.5. Mời thành viên vào đội
> API thêm thẳng thành viên `POST /api/v1/teams/{id}/members` **đã bị bỏ**. Thành viên chỉ vào đội qua lời mời.

- **Gửi lời mời**: `POST /api/v1/teams/{id}/invitations` — `Authorize` (chỉ Đội trưởng)
```json
{
  "accountId": "8c9f52a1-...",
  "phone": "0912345678",
  "message": "Vào đội đánh giải cuối tuần nhé"
}
```
  - Truyền `accountId` HOẶC `phone`. Lời mời hết hạn sau **7 ngày**, người được mời nhận thông báo.
  - Lỗi: tài khoản bị khóa (`400`), đã là thành viên (`400`), đang có lời mời chờ (`409`), đội đã đủ **20** thành viên (`400`).
- **Lời mời tôi nhận được**: `GET /api/v1/teams/invitations/me?status=PENDING`
- **Lời mời đội đã gửi** (Đội trưởng): `GET /api/v1/teams/{id}/invitations?status=ALL`
  - `status`: `ALL` | `PENDING` | `ACCEPTED` | `DECLINED` | `CANCELLED` | `EXPIRED`
- **Chấp nhận**: `POST /api/v1/teams/invitations/{invitationId}/accept` → trả về thông tin đội.
- **Từ chối**: `POST /api/v1/teams/invitations/{invitationId}/decline`
- **Hủy lời mời** (Đội trưởng): `DELETE /api/v1/teams/invitations/{invitationId}`

### 1.6. Xóa thành viên khỏi đội
- **Endpoint**: `DELETE /api/v1/teams/{id}/members/{accountId}`
- **Quyền**: `Authorize` (Đội trưởng)
- **Lưu ý**: bị chặn khi đội đang tham gia giải chưa kết thúc (`OPEN` / `IN_PROGRESS`).

### 1.7. Rời đội
- **Endpoint**: `POST /api/v1/teams/{id}/leave`
- **Quyền**: `Authorize` (Thành viên)
- **Lưu ý**: Đội trưởng phải chuyển quyền trước (mục 1.9); bị chặn khi đội đang tham gia giải chưa kết thúc.

### 1.8. Sửa / Giải tán đội / Đổi logo
- **Sửa**: `PUT /api/v1/teams/{id}` — body `{ "name", "description", "logoUrl" }` (gửi field nào sửa field đó)
- **Giải tán**: `DELETE /api/v1/teams/{id}` — bị chặn khi đội đang tham gia giải chưa kết thúc; lời mời đang chờ bị hủy theo.
- **Upload logo**: `POST /api/v1/teams/{id}/logo` — `multipart/form-data`, field `file` (JPG/PNG/WEBP, tối đa 5MB)
- **Quyền**: chỉ Đội trưởng.

### 1.9. Chuyển quyền đội trưởng
- **Endpoint**: `PUT /api/v1/teams/{id}/captain`
- **Request Body**: `{ "newCaptainId": "..." }` (phải là thành viên hiện tại, tài khoản đang hoạt động)

### 1.10. Tìm kiếm đội & lịch sử giải
- **Tìm kiếm**: `GET /api/v1/teams?keyword=&page=1&pageSize=10` (Public)
- **Lịch sử giải đấu của đội**: `GET /api/v1/teams/{id}/tournaments` (Public; giải đang diễn ra hiển thị trước)

---

## Nhóm 2: Quản lý Giải đấu của CourtOwner (`Role: Owner`)

### 2.1. Tạo Giải đấu mới (Giải mẹ kèm các bảng con & giải thưởng)
- **Endpoint**: `POST /api/v1/tournaments`
- **Quyền**: `Authorize(Roles = "Owner")`
- **Logic**: Chỉ được tạo giải cho `facilityId` thuộc quyền sở hữu của chính chủ sân đang đăng nhập.
- **Request Body**:
```json
{
  "facilityId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "categoryId": "2bb85f64-5717-4562-b3fc-2c963f66afa7",
  "name": "Giải Cầu Lông SportNexus Mở Rộng 2026",
  "children": [
    {
      "name": "Bảng Đơn Nam Phong Trào",
      "categoryType": 0,
      "maxParticipants": 16,
      "entryFee": 100000,
      "prizes": [
        { "position": "1st", "rewardAmount": 1000000 },
        { "position": "2nd", "rewardAmount": 500000 }
      ]
    },
    {
      "name": "Bảng Đôi Nam Nữ Cố Định",
      "categoryType": 1,
      "maxParticipants": 8,
      "entryFee": 200000,
      "prizes": [
        { "position": "1st", "rewardAmount": 2000000 },
        { "position": "2nd", "rewardAmount": 1000000 }
      ]
    },
    {
      "name": "Bảng Đôi Bốc Thăm Ngẫu Nhiên",
      "categoryType": 2,
      "maxParticipants": 16,
      "entryFee": 100000,
      "prizes": [
        { "position": "1st", "rewardAmount": 1500000 },
        { "position": "2nd", "rewardAmount": 800000 }
      ]
    }
  ]
}
```
*Ghi chú `categoryType`*: `0`: `SINGLES` (Đơn), `1`: `PREMADE_TEAMS` (Đấu đội / Đôi cố định), `2`: `RANDOM_DOUBLES` (Đôi bốc thăm).

### 2.2. Lấy danh sách giải đấu do tôi tổ chức
- **Endpoint**: `GET /api/v1/tournaments/my-tournaments`
- **Quyền**: `Authorize(Roles = "Owner")`
- **Mô tả**: Trả về danh sách tất cả các giải đấu thuộc các cơ sở của CourtOwner, kèm thông tin chi tiết từng bảng con, số lượng VĐV hiện tại và giải thưởng.

### 2.3. Bốc thăm chia cặp ngẫu nhiên (`RANDOM_DOUBLES`)
- **Endpoint**: `POST /api/v1/tournaments/{id}/execute-random-pairing`
- **Quyền**: `Authorize(Roles = "Owner")`
- **Mô tả**: Ghép đôi ngẫu nhiên các VĐV đăng ký cá nhân trong bảng `RANDOM_DOUBLES`, tự động tạo `Team` và `TeamMember` đại diện cặp đôi, giữ nguyên mã vé QR của từng VĐV.

### 2.4. Chốt sổ và sinh sơ đồ nhánh đấu Knockout
- **Endpoint**: `POST /api/v1/tournaments/{id}/generate-bracket`
- **Quyền**: `Authorize(Roles = "Owner")`
- **Mô tả**:
  - Gom nhóm các đấu thủ theo đội hoặc cá nhân.
  - Sinh cây nhị phân nhánh đấu loại trực tiếp (`BracketMatches`).
  - **Tự động chuyển trạng thái giải sang `IN_PROGRESS`** (khóa đăng ký).

### 2.5. Thêm VĐV hoặc Đội vào giải thủ công
- **Endpoint**: `POST /api/v1/tournaments/{id}/participants`
- **Quyền**: `Authorize(Roles = "Owner")`
- **Request Body**:
```json
{
  "userId": "3fa85f64-...",
  "phone": "0987654321",
  "teamId": "3fa85f64-..."
}
```
*Ghi chú*:
- Nếu bảng `SINGLES` hoặc `RANDOM_DOUBLES`: truyền `userId` hoặc `phone`.
- Nếu bảng `PREMADE_TEAMS`: truyền `teamId`.

### 2.6. Xóa VĐV hoặc Đội khỏi giải đấu (khi còn `OPEN`)
- **Endpoint**: `DELETE /api/v1/tournaments/{id}/participants/{participantId}`
- **Quyền**: `Authorize(Roles = "Owner")`
- **Mô tả**: Xóa VĐV hoặc toàn bộ thành viên của đội đó khỏi giải trước khi chốt sơ đồ nhánh.

### 2.7. Điểm danh VĐV / Đội tại Bàn Ban tổ chức
- **Endpoint**: `POST /api/v1/tournaments/{id}/check-in`
- **Quyền**: `Authorize(Roles = "Owner")`
- **Request Body** (Truyền `qrCode` HOẶC `participantId`):
```json
{
  "participantId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "qrCode": "TOURNAMENT:tournamentId:participantId:userId"
}
```
- **Response** (`200 OK`):
```json
{
  "statusCode": 200,
  "message": "Điểm danh thành công cho 'Nguyễn Văn A'.",
  "data": {
    "participantId": "3fa85f64-...",
    "userId": "7b8e51b2-...",
    "fullName": "Nguyễn Văn A",
    "phone": "0987654321",
    "teamId": null,
    "teamName": null,
    "tournamentId": "2cc...",
    "tournamentName": "Bảng Đơn Nam Phong Trào",
    "isCheckedIn": true,
    "checkedInAt": "2026-10-15T09:00:00Z"
  }
}
```

---

## Nhóm 3: Dành cho Player & Khách xem Giải đấu

### 3.1. Xem danh sách giải đấu công khai
- **Endpoint**: `GET /api/v1/tournaments`
- **Query Params**:
  - `facilityId` (Guid, optional): Lọc theo cơ sở
  - `categoryId` (Guid, optional): Lọc theo môn thể thao
  - `status` (string, optional): `OPEN`, `IN_PROGRESS`, `FINISHED`

### 3.2. Xem các giải đấu tại 1 cụm sân cụ thể
- **Endpoint**: `GET /api/v1/facilities/{facilityId}/tournaments`
- **Quyền**: `Public`

### 3.3. Xem chi tiết giải đấu
- **Endpoint**: `GET /api/v1/tournaments/{id}`
- **Quyền**: `Public`
- **Response** (`200 OK`): Trả về đầy đủ thông tin giải, luật thi đấu của môn, các bảng con, giải thưởng, và `availableSlots` (số chỗ trống còn lại).

### 3.4. Xem danh sách VĐV đã đăng ký
- **Endpoint**: `GET /api/v1/tournaments/{id}/participants`
- **Quyền**: `Public`
- **Response** (`200 OK`): Trả về danh sách người tham gia, tên đội, trạng thái thanh toán, `isCheckedIn` (đã có mặt hay chưa), và danh sách `teamMembers` nếu là đấu đội.
- **Bảo vệ thông tin cá nhân** (gửi token để thấy đủ):
  - `phone` (của VĐV và của thành viên đội): chỉ hiện với chủ sân của giải, Admin, chính VĐV đó và đồng đội cùng đội. Người khác / chưa đăng nhập nhận `null`.
  - `qrCode` (vé check-in): chỉ hiện với chủ sân của giải, Admin và chính VĐV đó. Người khác nhận `null`, để không ai lấy được vé của người khác.

### 3.5. Đăng ký tham gia giải đấu
- **Endpoint**: `POST /api/v1/tournaments/{id}/join`
- **Quyền**: `Authorize` (Player)
- **Query Params**:
  - `teamId` (Guid, bắt buộc nếu bảng đấu là `PREMADE_TEAMS`).
- **Logic**:
  - Khấu trừ `entryFee` từ ví chính (`Balance`) và chuyển vào `FrozenBalance` (đóng băng).
  - Tự động đồng bộ toàn bộ thành viên trong `TeamMember` vào `TournamentParticipant` để mỗi thành viên đều có vé QR riêng.
  - Chống đăng ký trùng lặp và chống overbooking (vượt quá `maxParticipants`). Khi nhiều người bấm đăng ký cùng lúc, hệ thống khóa bảng đấu và xếp hàng từng lượt, nên chỉ đúng số suất còn lại được nhận; người đến sau nhận 400 `"Bảng đấu đã đủ số lượng ..."` và không bị giữ tiền.
- **Response** (`200 OK`): Trả về `participantId`, `qrCode`, `entryFee`.

### 3.6. Lấy mã QR vé tham dự
- **Endpoint**: `GET /api/v1/tournaments/{id}/qr-ticket`
- **Quyền**: `Authorize` (Player)
- **Response** (`200 OK`):
```json
{
  "statusCode": 200,
  "message": "Lấy mã QR vé tham dự thành công.",
  "data": {
    "tournamentId": "2cc85f64-...",
    "tournamentName": "Bảng Đơn Nam Phong Trào",
    "categoryType": "SINGLES",
    "facilityId": "3fa85f64-...",
    "facilityName": "Sân Cầu Lông SportNexus Cầu Giấy",
    "facilityAddress": "123 Cầu Giấy, Hà Nội",
    "participantId": "8dd...",
    "userId": "7b8e51b2-...",
    "fullName": "Nguyễn Văn A",
    "teamName": null,
    "qrCode": "TOURNAMENT:2cc...:8dd...:7b8...",
    "paymentStatus": "PAID",
    "tournamentStatus": "OPEN"
  }
}
```

### 3.7. Hủy đăng ký / Rút lui giải đấu (Hoàn lệ phí về ví)
- **Endpoint**: `POST /api/v1/tournaments/{id}/cancel`
- **Quyền**: `Authorize` (Player)
- **Logic**: Chỉ được hủy khi giải còn `OPEN`. Tiền lệ phí đóng băng sẽ được hoàn 100% về ví `Balance`.

### 3.8. Xem danh sách giải của tôi đã đăng ký
- **Endpoint**: `GET /api/v1/tournaments/my-registrations`
- **Quyền**: `Authorize` (Player)

### 3.9. Xem sơ đồ nhánh đấu trực tiếp (Knockout Bracket)
- **Endpoint**: `GET /api/v1/tournaments/{id}/bracket`
- **Quyền**: `Public`
- **Response** (`200 OK`): Trả về toàn bộ danh sách trận đấu trên cây nhánh đấu (`matchIndex`, `roundName`, `status`, tên đấu thủ `P1`, `P2`, người chiến thắng `Winner`, và tỉ số chi tiết các hiệp `scores`).

---

## Nhóm 4: Quản lý Trận đấu & Nhập điểm (Matches & Scoring)

### 4.1. Xem chi tiết trận đấu
- **Endpoint**: `GET /api/v1/matches/{matchId}`
- **Quyền**: `Public`
- **Response** (`200 OK`): Trả về tên môn thể thao, thông tin 2 đấu thủ (tên, avatar, số điện thoại), sân đấu (`courtSlotId`), trạng thái, tỉ số chi tiết từng hiệp.

### 4.2. Nhập điểm trận đấu & Tiến đội thắng lên vòng sau
- **Endpoint**: `PUT /api/v1/matches/{matchId}/score`
- **Quyền**: `Authorize(Roles = "Owner")`
- **Request Body** (Hỗ trợ thể thức nhiều hiệp BO3, BO5 hoặc hiệp đơn):
```json
{
  "sets": [
    { "setNumber": 1, "scoreP1": 21, "scoreP2": 19 },
    { "setNumber": 2, "scoreP1": 18, "scoreP2": 21 },
    { "setNumber": 3, "scoreP1": 30, "scoreP2": 29 }
  ],
  "winnerId": "3fa85f64-..."
}
```
*Hoặc Shortcut qua Query Params cho trận 1 hiệp đơn giản*:
`PUT /api/v1/matches/{matchId}/score?scoreP1=21&scoreP2=15`
- **Logic Tự động của Hệ thống**:
  1. Thẩm định điểm theo môn thể thao (VD: Cầu lông max 30 điểm).
  2. Tự động tính số hiệp thắng và tự động suy ra bên chiến thắng.
  3. Tiến đội thắng lên trận đấu kế tiếp trong sơ đồ nhánh (`MatchIndex / 2`).
  4. Nếu là **Trận Chung kết (MatchIndex == 1)**:
     - Tự động đóng giải (`Tournament.Status = FINISHED`).
     - Tự động giải ngân giải thưởng: Nếu là Đấu đơn, tiền chuyển vào ví VĐV thắng; nếu là Đấu đội, **tiền thưởng được chia đều tự động vào ví của từng thành viên trong `TeamMember`**!

### 4.3. Phân sân thi đấu và khung giờ cho trận đấu
- **Endpoint**: `PUT /api/v1/matches/{matchId}/assign-court`
- **Quyền**: `Authorize(Roles = "Owner")`
- **Request Body**:
```json
{
  "courtSlotId": "3fa85f64-5717-4562-b3fc-2c963f66afa6"
}
```

---

## Nhóm 5: Cổng quét Check-In Tổng hợp tại Sân

### 5.1. Quét mã QR tại quầy Lễ tân
- **Endpoint**: `POST /api/v1/checkin/scan`
- **Quyền**: `Authorize(Roles = "Owner")`
- **Query Params**:
  - `facilityId` (Guid): Mã cơ sở thể thao
  - `qrCode` (string): Chuỗi mã QR quét được từ camera
- **Đặc điểm**: Nhận diện đa năng cả Booking, Kèo LFG và Giải đấu. Tự động cập nhật `IsCheckedIn = true`, `PaymentStatus = CHECKED_IN` và ghi `CheckInLog`. VĐV chỉ cần quét **1 lần duy nhất** tại đây hoặc tại bàn giải.
- **Điều kiện hợp lệ**:
  - Người quét phải là **chủ của cơ sở** `facilityId` → nếu không: `403` `"Bạn không phải chủ của cơ sở này nên không thể check-in tại đây."`
  - Vé giải đấu phải thuộc giải tổ chức tại cơ sở này → nếu không: `400` `"Vé giải đấu này không thuộc cụm sân hiện tại!"`
  - Vé đặt sân / kèo LFG chỉ quét được **từ 1 tiếng trước giờ chơi tới khi hết ca** → quét sớm hoặc trễ: `400` kèm giờ được phép check-in.
  - Vé đã check-in rồi → `400`.

---

## 8. Quy tắc Thẩm định Điểm theo Môn thể thao

| Môn thể thao (`SportCategory`) | Điểm thắng tối thiểu | Luật cách biệt (Deuce) | Trần điểm tối đa | Ghi chú đặc thù |
| :--- | :--- | :--- | :--- | :--- |
| **Cầu lông (Badminton)** | **21 điểm** | Khi hòa 20-20, phải cách biệt 2 điểm (22-20, 23-21,...) | **30 điểm** | Cố định theo luật BWF: Khi tỷ số chạm 29-29, bên nào chạm 30 điểm trước sẽ thắng hiệp (30-29 hoặc 30-28). Tỉ số > 30 điểm sẽ bị chặn báo lỗi. |
| **Bóng rổ (Basketball)** | Không giới hạn | Bên có điểm cao hơn sẽ thắng | **250 điểm** | Hỗ trợ điểm số cao dồn theo trận (VD: 98 - 92). |
| **Bóng đá / Futsal** | 1 bàn thắng | Bên ghi nhiều bàn hơn thắng | **30 bàn** | Chặn các tỷ số bất thường > 30 bàn. |
| **Pickleball** | **11 điểm** | Phải cách biệt tối thiểu 2 điểm | **30 điểm** | Thang điểm chuẩn Pickleball. |
| **Bóng bàn (Table Tennis)**| **11 điểm** | Khi hòa 10-10, phải cách biệt 2 điểm | **30 điểm** | Thang điểm chuẩn bóng bàn quốc tế. |
| **Quần vợt (Tennis)** | 1 game / set | Cách biệt theo game | **30 game** | Chặn điểm nhập bất thường. |
