# Lưu ý cho FE – Giải đấu chỉ còn 1 tầng (bỏ "giải tổng + bảng con")

Ngày: 24/11/2026, cập nhật 25/11/2026 (mục 1b: mọi giải chờ Admin duyệt). Nhánh BE: `feature/SCRUM-40-Fix-LFG-Cancel-Booking` (chưa deploy).
Migration: `20261124160017_RemoveTournamentHierarchy`, `20261125035436_TournamentAdminApprovalContract`.
Ký hiệu: **[BREAKING]** = code FE hiện tại sẽ lỗi hoặc hiển thị sai nếu không sửa.

---

## 0. Tóm tắt

- Trước: 1 "giải tổng" (chỉ để hiển thị) chứa nhiều "bảng con". Đăng ký, lệ phí, sơ đồ, tỉ số nằm ở bảng con. FE phải chọn bảng con rồi mới gọi `join`.
- Bây giờ: **1 giải = 1 thể thức thi đấu** (đơn / đội / đôi bốc thăm), không còn `children`. Người dùng tạo giải nào thì đăng ký, đóng lệ phí, sinh sơ đồ, nhập điểm, hủy... trực tiếp trên giải đó.
- **Mọi API giải đấu dùng chung 1 id giải**: chi tiết, `join`, hủy đăng ký, vé QR, mời, nhân sự / trọng tài, giữ sân, lịch sân, khiếu nại trận, sửa, hủy, xóa, khóa, duyệt, đẩy tin.
- Muốn có "Đơn nam" và "Đôi nam nữ" trong cùng 1 đợt thì tạo **2 giải riêng** (vd "Giải X - Đơn nam", "Giải X - Đôi nam nữ").
- Lỗi cũ `400 "Đây là giải đấu tổng. Vui lòng chọn một bảng đấu con..."` khi `join` **không còn nữa**.
- **Mọi giải mới tạo đều chờ Admin duyệt** rồi mới hiện công khai và nhận đăng ký, kể cả giải chủ sân tự tổ chức. Bỏ bước "chủ sân đồng ý trong app". Người ngoài tổ chức phải nộp hợp đồng thuê sân (mục 1b).

---

## 1. Tạo giải – `POST /api/v1/tournaments` – **[BREAKING]**

Bỏ mảng `children`. Các trường của bảng con đưa lên cấp giải.

Trước:
```json
{
  "facilityId": "...", "categoryId": "...", "name": "Giải Cầu lông Mùa Thu",
  "startDate": "2026-12-20T08:00:00+07:00",
  "children": [
    { "name": "Đơn nam", "categoryType": 0, "maxParticipants": 16, "minParticipants": 4, "entryFee": 100000,
      "prizes": [{ "position": "1", "rewardAmount": 1000000 }], "minTeamSize": null, "maxTeamSize": null }
  ]
}
```

Bây giờ:
```json
{
  "facilityId": "...", "categoryId": "...", "name": "Giải Cầu lông Mùa Thu - Đơn nam",
  "startDate": "2026-12-20T08:00:00+07:00",
  "categoryType": 0,
  "maxParticipants": 16,
  "minParticipants": 4,
  "entryFee": 100000,
  "prizes": [{ "position": "1", "rewardAmount": 1000000 }],
  "minTeamSize": null,
  "maxTeamSize": null
}
```

- Các trường khác không đổi: `endDate`, `registrationDeadline`, `imageUrl`, `rules`, `rulesFileUrl`, `defaultBracketFormat`, `requestedSchedule`, `tier`, `purpose`, `minRating`, `maxRating`, `minRatedMatches`.
- Trường mới `contractFileUrl` (hợp đồng thuê sân): xem mục 1b.
- `categoryType` vẫn gửi **số**: `0` = SINGLES (đơn), `1` = PREMADE_TEAMS (đội / đôi cố định), `2` = RANDOM_DOUBLES (đôi bốc thăm). Response trả về dạng chữ (`"SINGLES"`...).
- `minTeamSize` / `maxTeamSize` chỉ dùng khi `categoryType = 1`. Môn vợt (cầu lông, tennis, pickleball) đánh đôi thì BE tự đặt 2 người / đội.
- Form tạo giải: bỏ phần "thêm bảng đấu", đưa các ô thể thức, số người, lệ phí, giải thưởng, số thành viên đội lên form chính.

Response 201 **[BREAKING]**: `data` đổi từ `{ parentId, approvalStatus }` thành:
```json
{ "tournamentId": "...", "approvalStatus": "PENDING_ADMIN" }
```
`approvalStatus` lúc tạo luôn là `PENDING_ADMIN` (xem mục 1b). Message: "Đã tạo giải, chờ Quản trị viên duyệt trước khi công khai và nhận đăng ký."

Câu báo lỗi kiểm tra dữ liệu (400) đổi chữ, không còn tên bảng con:

| Trường hợp | Message mới |
|---|---|
| `maxParticipants` < 2 | Giải đấu phải có số lượng người/đội tham gia tối đa từ 2 trở lên. |
| `minParticipants` < 2 hoặc > tối đa | Số đấu thủ tối thiểu phải từ 2 đến số tối đa. |
| `entryFee` âm | Phí tham gia không được âm. |
| Tiền thưởng âm | Tiền thưởng không được âm. |
| Số thành viên đội ngoài 1–50 | Số thành viên mỗi đội phải từ 1 đến 50. |
| `minTeamSize` > `maxTeamSize` | Số thành viên tối thiểu mỗi đội không được lớn hơn tối đa. |
| Môn đồng đội mà không phải đội | {Môn} là môn đồng đội, chỉ thi đấu theo đội (PREMADE_TEAMS). |
| Môn vợt đánh đôi khác 2 người | Nội dung đôi của {Môn} mỗi đội đúng 2 người. |

Lỗi `"Giải đấu cần ít nhất một bảng đấu con"` đã bỏ.

---

## 1b. Duyệt giải: mọi giải chờ Admin, hợp đồng thuê sân – **[BREAKING]**

Quy trình mới:
1. Ban tổ chức (chủ sân hoặc người chơi đã eKYC) tạo giải → `approvalStatus = PENDING_ADMIN`. Giải **chưa hiện công khai, chưa nhận đăng ký** (đăng ký trả 400 "Giải đấu đang chờ Quản trị viên duyệt, chưa nhận đăng ký.").
2. Người tổ chức **không phải chủ sân** tự liên hệ, thương lượng và ký hợp đồng thuê sân với chủ sân bên ngoài app, rồi **bắt buộc** gửi `contractFileUrl` khi tạo giải. Chủ sân tự tổ chức ở cơ sở của mình thì không cần.
3. Chủ sân nhận thông báo "Có giải đấu đăng ký tổ chức tại cơ sở của bạn" (để báo Admin nếu không có thỏa thuận). Admin nhận thông báo "Có giải đấu chờ duyệt".
4. Admin xem hợp đồng, **giữ các ca sân 2 bên đã thỏa thuận** bằng `POST /api/v1/tournaments/{id}/court-blocks` (Admin gọi được, mục 10), rồi duyệt `PATCH /api/v1/admin/tournaments/{id}/approve` → `APPROVED`, giải công khai và nhận đăng ký. Hoặc từ chối `.../reject` (bắt buộc lý do) → `REJECTED`.
5. Quá hạn đăng ký mà Admin chưa duyệt → hệ thống tự chuyển `REJECTED` và báo Ban tổ chức.

`contractFileUrl`:
- Upload như file điều lệ (`POST /api/v1/uploads/documents`), gửi link http/https (tối đa 1000 ký tự).
- Thiếu khi người tạo không phải chủ sân → 400 "Vui lòng tải lên hợp đồng thuê sân đã ký với chủ sân (contractFileUrl)." Link sai → 400 "File hợp đồng thuê sân phải là link http/https (tối đa 1000 ký tự)."
- `GET /api/v1/tournaments/{id}` trả `contractFileUrl` **chỉ cho Admin, Ban tổ chức, chủ sân của cơ sở** (cần gửi token); người khác nhận `null`.
- `GET /api/v1/admin/tournaments` có thêm `contractFileUrl` ở mỗi giải.
- Thay hợp đồng: `PUT /api/v1/tournaments/{id}` với `contractFileUrl`, chỉ khi giải đang chờ duyệt. Ban tổ chức không phải chủ sân không được xóa hợp đồng (gửi chuỗi rỗng → 400).

Đã bỏ:
- **API chủ sân đồng ý / từ chối giải** `PATCH /api/v1/owner/tournaments/{id}/approve|reject` (404). FE bỏ nút đồng ý / từ chối ở màn chủ sân.
- Trạng thái `PENDING_OWNER` (giải cũ đang ở trạng thái này đã chuyển sang `PENDING_ADMIN`). `approvalStatus` chỉ còn `PENDING_ADMIN | APPROVED | REJECTED`.
- Lỗi Admin duyệt "Chủ sân chưa đồng ý cho tổ chức giải tại cơ sở...".
- `ownerApprovedAt`, `ownerNote` vẫn có trong response nhưng giải mới luôn `null` (chỉ còn ở dữ liệu cũ).

FE cần sửa:
- Form tạo giải: thêm ô upload hợp đồng thuê sân, bắt buộc khi người tạo không phải chủ sân của cơ sở đã chọn.
- Sau khi tạo: hiện "Chờ Quản trị viên duyệt" (cả với chủ sân), không mở nút mời / quản lý đăng ký cho tới khi `APPROVED`.
- Màn Admin duyệt giải: hiện link hợp đồng, lịch sân yêu cầu (`requestedSchedule`), nút giữ sân (court-blocks) và nút duyệt / từ chối.

---

## 2. Chi tiết giải – `GET /api/v1/tournaments/{id}` – **[BREAKING]**

Bỏ: `children`, `parentTournamentId`, `parentTournamentName`.

Đọc thẳng ở cấp giải (trước đây phải lấy trong `children[i]`):
`categoryType`, `categoryTypeName`, `registrationGuide`, `format`, `maxParticipants`, `minTeamSize`, `maxTeamSize`,
`currentParticipants`, `availableSlots`, `entryFee`, `status`, `isRegistrationOpen`, `prizes`.

Các trường khác giữ nguyên (`rules`, `rulesFileUrl`, `requestedSchedule`, `ownerApprovedAt`, `ownerNote`, `approvalStatus`...).

FE cần sửa:
- Màn chi tiết: bỏ danh sách / tab bảng con. Nút "Đăng ký" gọi `join` với **id của giải đang xem**.
- Số người, lệ phí, giải thưởng, trạng thái lấy ở cấp giải.

---

## 3. Đăng ký và vé

Không đổi đường dẫn, chỉ đổi id truyền vào: luôn là id giải.
- `POST /api/v1/tournaments/{id}/join` (body như cũ: `teamId` khi giải đội).
- `POST /api/v1/tournaments/{id}/cancel` (rút đăng ký), `GET /api/v1/tournaments/{id}/qr-ticket`, `GET /api/v1/tournaments/{id}/participants`.
- `GET /api/v1/tournaments/{id}/participants` giờ chỉ trả người của đúng giải đó. Trước đây gọi bằng id giải tổng thì nhận người của mọi bảng con.

---

## 4. Danh sách / tìm kiếm giải

`GET /api/v1/tournaments`, `GET /api/v1/tournaments/search`, `GET /api/v1/facilities/{facilityId}/tournaments`:
- Bỏ `totalSubTournaments` **[BREAKING nếu FE đang hiển thị "x bảng đấu"]**.
- Mỗi phần tử là 1 giải đăng ký được. `status`, `isRegistrationOpen` là của chính giải.
- `search?keyword=` chỉ tìm theo tên giải (không còn tìm theo tên bảng con).
- `search?registrationOpen=true`: giải đang OPEN và chưa quá hạn đăng ký.

Danh sách không có `entryFee` / `categoryType`. Cần hiển thị thì lấy ở chi tiết giải (hoặc báo BE thêm).

---

## 5. Giải của tôi – `GET /api/v1/tournaments/my-tournaments` – **[BREAKING]**

Bỏ: `children`, `totalChildren`.

Thêm ở cấp giải: `categoryType`, `categoryTypeName`, `registrationGuide`, `format`, `maxParticipants`, `minTeamSize`, `maxTeamSize`,
`availableSlots`, `entryFee`, `prizes`.
Giữ: `totalParticipants` (= số người đã đăng ký của giải), `isRegistrationOpen` (của chính giải), `status` (trạng thái thật của giải).

FE cần sửa: các nút quản lý (sinh sơ đồ, bốc thăm đôi, xếp lịch tự động, điểm danh, quyết định thiếu người, sửa lệ phí...) gọi bằng **id giải trong danh sách**. Không lấy `children[i].id` nữa.

---

## 6. Response bỏ `parentTournamentId` / `parentTournamentName` – **[BREAKING nếu FE đang hiển thị "Giải tổng - Bảng"]**

| API | Ghi chú |
|---|---|
| `GET /api/v1/tournaments/my-registrations` | hiển thị `tournamentName` |
| `GET /api/v1/tournaments/my-matches` | hiển thị `tournamentName` |
| `GET /api/v1/tournaments/my-invitations`, `GET /api/v1/tournaments/{id}/invitations` | hiển thị `tournamentName` |
| `GET /api/v1/teams/{id}/tournaments` | lịch sử giải của đội |
| `GET /api/v1/admin/teams/{teamId}` | mảng `tournaments[]` |

`tournamentName` là tên đầy đủ của giải. Không ghép thêm tên giải tổng.

---

## 7. Nhân sự, trọng tài, khiếu nại trận

- `POST|GET /api/v1/tournaments/{id}/staff`, `PUT|DELETE /api/v1/tournaments/{id}/staff/{staffId}`: gọi bằng id giải. Nhân sự thuộc đúng giải đó. Hết khái niệm "nhân sự của giải tổng dùng cho mọi bảng".
- Giải đã **kết thúc / bị hủy** thì không thêm / sửa nhân sự được (400 "Giải đấu đã kết thúc hoặc bị hủy."). Trước đây vẫn thêm được vì giải tổng không bao giờ kết thúc.
- `GET /api/v1/tournaments/my-staff-matches`: bỏ `rootTournamentId`, `rootTournamentName` **[BREAKING]**. Dùng `tournamentId`, `tournamentName`.
- `GET /api/v1/tournaments/{id}/match-complaints`: trả khiếu nại các trận của đúng giải đó.
- `PUT /api/v1/matches/{matchId}/officials`: chỉ chọn trọng tài trong danh sách nhân sự của giải chứa trận.

---

## 8. Sửa giải – `PUT /api/v1/tournaments/{id}`

- Gọi bằng id giải. **Lệ phí không đổi được sau khi tạo giải** (gửi `entryFee` khác lệ phí hiện tại → 400 "Không được đổi lệ phí sau khi đã tạo giải.").
- `contractFileUrl`: thay hợp đồng khi giải đang chờ duyệt (mục 1b).
- Message đổi lịch: "Giải đấu đã chốt danh sách / đang thi đấu, không thể đổi lịch giải."

---

## 9. Hủy / xóa giải

- `PATCH /api/v1/tournaments/{id}/cancel-tournament`, `DELETE /api/v1/tournaments/{id}`, `PATCH /api/v1/admin/tournaments/{id}/cancel`: gọi bằng id giải, chỉ hủy / xóa giải đó.
- `data.cancelledTournaments` / `data.deletedTournaments` vẫn là mảng nhưng giờ chỉ có 1 id.
- Lỗi "Mọi bảng đấu đã kết thúc, không còn gì để hủy." đã bỏ. Giải đã kết thúc thì báo "Giải đấu đã kết thúc, không thể hủy."

---

## 10. Giữ sân, lịch sân, xếp lịch

- `POST /api/v1/tournaments/{id}/court-blocks`, `.../court-blocks/release`, `GET .../court-schedule`, `POST .../auto-schedule`: id giải.
- `court-blocks` và `court-blocks/release` giờ **Admin và chủ sân của cơ sở** đều gọi được (trước chỉ chủ sân). Admin dùng để giữ các ca đã thỏa thuận trước khi duyệt giải; giữ được cả khi giải đang chờ duyệt.
- `court-schedule` chỉ trả khung giờ và trận của đúng giải đó (không gom giải tổng + bảng con).

---

## 11. Admin

- `GET /api/v1/admin/tournaments`: bỏ `subTournamentCount` **[BREAKING]**. `participantCount`, `prizeFundAmount`, `prizePaidAmount` là của chính giải. Lọc `status` theo trạng thái thật của giải.
- `GET /api/v1/admin/tournaments/statistics`: bỏ `subTournaments` **[BREAKING]**. `totalTournaments` = tổng số giải.
- `PATCH /api/v1/admin/tournaments/{id}/lock|unlock|approve|reject`: gọi với bất kỳ giải nào. Lỗi "Chỉ khóa / duyệt được giải tổng (giải mẹ)..." đã bỏ.
- Dashboard admin (khối giải đấu): `total`, `locked`, số theo trạng thái đều đếm theo giải.
- `GET /api/v1/admin/tournaments`: thêm `contractFileUrl`. Lọc `approvalStatus=PENDING` = giải chờ Admin duyệt.
- API chủ sân duyệt giải (`/api/v1/owner/tournaments/{id}/approve|reject`) **đã bỏ** (mục 1b).

---

## 12. Khác

- Đẩy tin (`POST /api/v1/promotions`, gói `TOURNAMENT`): `targetId` = id giải bất kỳ của mình (không còn giới hạn giải tổng).
- Gợi ý giải (`GET /api/v1/recommendations/tournaments`) và trợ lý AI (`/api/v1/ai`): trả từng giải đang mở đăng ký. Trường `minEntryFee` trong gợi ý của AI giữ tên cũ, giá trị = lệ phí của giải.
- Bài viết cộng đồng gắn giải (`tournamentId`) và thông báo loại giải (`referenceId`) đều dùng id giải mới.

---

## 13. Dữ liệu cũ sau khi BE áp migration

BE và migration sẽ lên cùng lúc. Sau đó:
- **Id giải tổng cũ không còn tồn tại** (gọi vào → 404). Các id bảng con cũ trở thành id giải. FE xóa cache / link lưu sẵn theo id giải tổng cũ.
- Giải tổng chỉ có 1 bảng → giải mới lấy **tên giải tổng**. Giải tổng có nhiều bảng → mỗi bảng thành 1 giải tên **"Tên giải tổng - Tên bảng"**. Hiện có 2 giải như vậy: "Giải Cầu lông Mùa Thu SportNexus 2026" (3 giải) và "Giải Pickleball Thủ Đức Open 2026" (2 giải).
- Thông tin chỉ lưu ở giải tổng (khóa Admin, duyệt, lịch sân yêu cầu, điều lệ, ảnh) đã được chép xuống từng giải. Nhân sự / trọng tài chép sang mọi giải. Ca giữ sân, đẩy tin, bài viết, thông báo chuyển sang giải đầu tiên.
- Đăng ký, vé QR, lệ phí, sơ đồ, tỉ số giữ nguyên.

---

## 14. Checklist FE

- [ ] Form tạo giải: bỏ `children`, gửi các trường thể thức ở cấp giải. Đọc `data.tournamentId` (không còn `parentId`).
- [ ] Màn chi tiết giải: bỏ danh sách bảng con. `join` / rút / vé QR dùng id giải đang xem.
- [ ] Danh sách / tìm kiếm: bỏ hiển thị `totalSubTournaments`.
- [ ] Giải của tôi: bỏ `children` / `totalChildren`, dùng các trường mới ở cấp giải. Mọi nút quản lý dùng id giải.
- [ ] Lịch đăng ký, lịch thi đấu, lời mời, lịch sử giải của đội: bỏ `parentTournamentName`, hiển thị `tournamentName`.
- [ ] Trận trọng tài: bỏ `rootTournamentId` / `rootTournamentName`.
- [ ] Admin: bỏ `subTournamentCount`, `subTournaments`. Khóa / duyệt gọi thẳng id giải.
- [ ] Xóa các xử lý riêng cho lỗi "giải đấu tổng" / "bảng đấu con".
- [ ] Sau khi BE deploy: xóa cache id giải cũ ở client (nếu có).
- [ ] Tạo giải: thêm upload `contractFileUrl` (bắt buộc khi không phải chủ sân); sau khi tạo hiện "Chờ Quản trị viên duyệt" cho mọi giải.
- [ ] Bỏ màn / nút chủ sân đồng ý / từ chối giải và trạng thái `PENDING_OWNER`.
- [ ] Màn Admin duyệt giải: xem hợp đồng, giữ ca sân (court-blocks), rồi duyệt / từ chối.
- [ ] Sửa giải: bỏ ô sửa lệ phí.
