# Luồng Đội (Team): mô tả, Happy/Unhappy case, đề xuất sửa và việc FE cần làm

> Phân tích ngày 26/11/2026, nhánh `feature/SCRUM-40-Fix-LFG-Cancel-Booking`. Mục 3 mô tả luồng **trước khi sửa**; mục 4 là các đề xuất, **đã sửa P1–P9, P11, P12** (P10 chỉ ghi tài liệu). Thay đổi và việc FE cần làm: `docs/FE_LUONG_TEAM.md`.
> Code: `TeamService`, `AdminTeamService`, `TeamController` (`/api/v1/teams`), `AdminTeamController` (`/api/v1/admin/teams`).
> Liên quan: `TournamentService` (đăng ký giải PREMADE_TEAMS, ghép đôi RANDOM_DOUBLES), `LfgService` (kèo Team vs Team), `SportRatingHelper` (Elo đội).

## 1. Mô hình dữ liệu

| Bảng | Trường chính | Ghi chú |
|---|---|---|
| `Teams` | `Name` (≤100), `Description`, `LogoUrl`, `SportCategoryId`, `SkillLevel`, `CreatedById`, `IsLocked`, `LockedReason/At/ById`, `IsDeleted` | **`CreatedById` là đội trưởng hiện tại** (chuyển quyền sẽ ghi đè trường này), không phải người tạo |
| `TeamMembers` | `TeamId`, `AccountId`, `JoinedAt`, `IsDeleted` | Đội trưởng cũng có 1 dòng. Rời đội / bị xóa = xóa mềm. **Không có unique index** (TeamId, AccountId) |
| `TeamInvitations` | `TeamId`, `InviteeId`, `InvitedById`, `Message` (≤500), `Status`, `ExpiresAt` (+7 ngày), `RespondedAt` | Status DB: `PENDING / ACCEPTED / DECLINED / CANCELLED`. `EXPIRED` là trạng thái **suy ra** (PENDING mà đã quá hạn), không lưu DB |

Hằng số: tối đa **20 thành viên** (gồm đội trưởng), lời mời hết hạn sau **7 ngày**, logo ≤ **5MB** (JPG/PNG/WEBP).

"Đội đang thi đấu giải" (`HasActiveTournamentAsync`): đội có lượt đăng ký giải chưa xóa, chưa hoàn tiền, giải chưa `FINISHED`/`CANCELLED`.

## 2. Danh sách API

| # | Method + URL | Quyền | Chức năng |
|---|---|---|---|
| 1 | `POST /teams` | Đăng nhập | Tạo đội, gửi lời mời cho `memberAccountIds` / `memberPhones` |
| 2 | `GET /teams/my-teams` | Đăng nhập | Đội tôi là đội trưởng / thành viên |
| 3 | `GET /teams/{id}` | Công khai | Chi tiết đội (SĐT thành viên chỉ hiện cho người trong đội và Admin) |
| 4 | `GET /teams/{id}/members` | Công khai | Thành viên (ẩn SĐT như trên) |
| 5 | `GET /teams?keyword&page&pageSize` | Công khai | Tìm theo tên đội / tên đội trưởng (pageSize ≤ 50) |
| 6 | `PUT /teams/{id}` | Đội trưởng | Sửa tên, mô tả, logo URL; khai môn 1 lần cho đội cũ |
| 7 | `POST /teams/{id}/logo` | Đội trưởng | Upload logo (multipart, field `file`) |
| 8 | `DELETE /teams/{id}` | Đội trưởng | Giải tán (xóa mềm) |
| 9 | `PUT /teams/{id}/captain` | Đội trưởng | Chuyển quyền đội trưởng `{ newCaptainId }` |
| 10 | `POST /teams/{id}/leave` | Thành viên | Rời đội |
| 11 | `DELETE /teams/{id}/members/{accountId}` | Đội trưởng | Xóa thành viên (truyền id của chính mình = rời đội) |
| 12 | `GET /teams/{id}/tournaments` | Công khai | Lịch sử giải (xem được cả đội đã giải tán) |
| 13 | `POST /teams/{id}/invitations` | Đội trưởng | Mời theo `accountId` hoặc `phone`, kèm `message` |
| 14 | `GET /teams/{id}/invitations?status` | Đội trưởng | Lời mời đội đã gửi (mặc định ALL) |
| 15 | `GET /teams/invitations/me?status` | Đăng nhập | Lời mời tôi nhận (mặc định PENDING) |
| 16 | `POST /teams/invitations/{id}/accept` | Người được mời | Chấp nhận, vào đội |
| 17 | `POST /teams/invitations/{id}/decline` | Người được mời | Từ chối |
| 18 | `DELETE /teams/invitations/{id}` | Đội trưởng | Hủy lời mời đang chờ |
| A1 | `GET /admin/teams?keyword&captainId&status&page&pageSize` | Admin | `status`: all / active / locked / disbanded |
| A2 | `GET /admin/teams/statistics` | Admin | Tổng, đang hoạt động, bị khóa, giải tán, mới trong tháng (giờ VN), đang thi đấu, TB thành viên |
| A3 | `GET /admin/teams/{id}` | Admin | Chi tiết (kể cả đã giải tán), giải đã tham gia, thông tin khóa |
| A4 | `PATCH /admin/teams/{id}/lock` | Admin | Khóa (bắt buộc `reason`), hủy mọi lời mời đang chờ |
| A5 | `PATCH /admin/teams/{id}/unlock` | Admin | Mở khóa |
| A6 | `DELETE /admin/teams/{id}` | Admin | Giải tán (`reason` tùy chọn) |

## 3. Luồng xử lý chi tiết và các case

### 3.1 Tạo đội — `POST /teams`

Luồng:
1. `name` không rỗng (≤100), `description` ≤1000 (DataAnnotation).
2. `sportCategoryId` bắt buộc và tồn tại. `skillLevel` gửi lên **bị bỏ qua** (Elo đội = trung bình Elo cá nhân).
3. Người tạo tồn tại và **đã có Elo môn này** (đã làm khảo sát), nếu không → 403 `RATING_REQUIRED`.
4. Transaction: tạo `Team`, thêm người tạo làm `TeamMember` (đội trưởng).
5. `memberAccountIds` + `memberPhones` (chuẩn hóa SĐT, bỏ trùng): chỉ lấy tài khoản còn hoạt động, khác người tạo. Những người này nhận **lời mời** (không vào thẳng đội).
6. Số lời mời + 1 > 20 → 400, rollback.
7. Tính Elo đội, commit, gửi thông báo mời. Trả 201 + chi tiết đội; message cho biết số lời mời đã gửi và SĐT không tìm thấy.

| # | Case | Kết quả |
|---|---|---|
| H1 | Tạo đội không mời ai | 201 "Tạo đội thành công." |
| H2 | Tạo đội + mời theo id / SĐT hợp lệ | 201 "…đã gửi N lời mời." Người được mời có thông báo |
| H3 | Một số id / SĐT không hợp lệ hoặc bị khóa | 201, bỏ qua các tài khoản đó, message liệt kê SĐT không tìm thấy |
| U1 | Tên rỗng / chỉ khoảng trắng | 400 "Tên đội không được để trống." |
| U2 | Tên > 100 / mô tả > 1000 ký tự | 400 (validation tự động) |
| U3 | Không chọn môn / môn không tồn tại | 400 "Vui lòng chọn môn thể thao của đội." |
| U4 | Người tạo chưa có Elo môn | 403, `errorCode = RATING_REQUIRED` |
| U5 | Mời > 19 người | 400 "Đội chỉ được tối đa 20 thành viên…" |
| U6 | Lỗi DB | 500, rollback |

### 3.2 Xem đội — `my-teams`, chi tiết, thành viên, tìm kiếm, lịch sử giải

| # | Case | Kết quả |
|---|---|---|
| H1 | Xem đội của tôi | 200, mỗi đội có danh sách thành viên kèm SĐT, `isLocked`, `lockedReason` |
| H2 | Người ngoài / chưa đăng nhập xem chi tiết | 200, `phone = null` cho mọi thành viên |
| H3 | Thành viên / Admin xem chi tiết | 200, có SĐT |
| H4 | Tìm kiếm có / không keyword | 200, phân trang, `message = "Không tìm thấy đội phù hợp"` khi rỗng |
| H5 | Lịch sử giải của đội đã giải tán | 200 (có chủ đích) |
| U1 | Đội không tồn tại / đã giải tán (chi tiết, thành viên) | 404 "Đội không tồn tại." |
| U2 | `page < 1`, `pageSize < 1` hoặc > 50 | Tự chỉnh về 1 / 10 / 50, không báo lỗi |

### 3.3 Sửa đội — `PUT /teams/{id}` và upload logo

Gửi trường nào sửa trường đó. Chuỗi rỗng ở `description` / `logoUrl` = xóa giá trị.

| # | Case | Kết quả |
|---|---|---|
| H1 | Đội trưởng đổi tên / mô tả | 200 "Cập nhật thông tin đội thành công." |
| H2 | Đội cũ chưa có môn, khai môn lần đầu | 200, Elo đội được tính lại |
| H3 | Upload logo hợp lệ | 200, ảnh mới ghi đè ảnh cũ trên Cloudinary (publicId = teamId), có audit log |
| U1 | Không phải đội trưởng | 403 |
| U2 | Đội bị khóa | 403 "Đội đang bị Quản trị viên khóa (lý do: …)" |
| U3 | Body không có trường nào | 400 "Vui lòng nhập thông tin cần sửa." |
| U4 | `name` là chuỗi rỗng | 400 |
| U5 | Đội đã có môn, gửi môn khác | 400 "Đội đã khai môn, không thể đổi sang môn khác." |
| U6 | Logo: không có file / > 5MB / sai định dạng | 400 |
| U7 | Upload Cloudinary lỗi | 500 "Tải logo lên thất bại…" |

### 3.4 Lời mời

Mời (`POST /teams/{id}/invitations`):

| # | Case | Kết quả |
|---|---|---|
| H1 | Mời theo `accountId` hoặc `phone` | 201 "Đã gửi lời mời.", người được mời có thông báo (`referenceType = "TEAM_INVITATION"`) |
| H2 | Mời lại người đã từ chối / lời mời cũ đã hết hạn / đã rời đội | 201 (tạo lời mời mới) |
| U1 | Không phải đội trưởng | 403 |
| U2 | Đội bị khóa | 403 |
| U3 | Không gửi `accountId` lẫn `phone` | 400 |
| U4 | Tài khoản / SĐT không tồn tại | 404 |
| U5 | Tài khoản bị khóa | 400 |
| U6 | Tự mời chính mình | 400 |
| U7 | Đã là thành viên | 400 |
| U8 | Đang có lời mời PENDING còn hạn | 409 |
| U9 | Đội đã đủ 20 thành viên | 400 (lời mời PENDING **không** được tính vào giới hạn) |

Chấp nhận / Từ chối / Hủy:

| # | Case | Kết quả |
|---|---|---|
| H1 | Chấp nhận lời mời hợp lệ | 200, thêm thành viên, tính lại Elo đội, báo đội trưởng |
| H2 | Chấp nhận khi đã là thành viên (vd. được mời 2 lần) | 200, chỉ đổi status lời mời |
| H3 | Từ chối | 200, báo đội trưởng |
| H4 | Đội trưởng hủy lời mời PENDING (kể cả đã hết hạn) | 200 |
| U1 | Lời mời không tồn tại / đội đã giải tán | 404 |
| U2 | Lời mời không phải của mình | 403 |
| U3 | Lời mời đã xử lý | 400 |
| U4 | Lời mời hết hạn | 400 "Lời mời đã hết hạn." |
| U5 | Đội bị khóa (khi chấp nhận) | 403 (thực tế lời mời đã bị hủy lúc khóa đội nên thường gặp U3) |
| U6 | Tài khoản người nhận bị khóa | 403 |
| U7 | Đội đủ 20 người | 400, lời mời **vẫn PENDING** |
| U8 | Đội đang thi đấu giải chưa kết thúc | 400, lời mời **vẫn PENDING** |
| U9 | Người nhận chưa có Elo môn của đội | 403 `RATING_REQUIRED`, lời mời **vẫn PENDING** |
| U10 | Hủy lời mời không phải PENDING | 400 |
| U11 | `status` filter sai | 400 "status chỉ nhận: ALL, PENDING, …" |

### 3.5 Thành viên rời đội / bị xóa

| # | Case | Kết quả |
|---|---|---|
| H1 | Thành viên rời đội | 200, xóa mềm, tính lại Elo, báo đội trưởng |
| H2 | Đội trưởng xóa thành viên | 200, báo người bị xóa |
| H3 | Gọi DELETE member với id của chính mình | Chạy như rời đội |
| U1 | Đội trưởng rời đội | 400 "Đội trưởng không thể rời đội. Hãy chuyển quyền…" |
| U2 | Không phải thành viên | 404 |
| U3 | Không phải đội trưởng mà xóa người khác | 403 |
| U4 | Xóa đội trưởng | 400 |
| U5 | Đội đang thi đấu giải chưa kết thúc | 400 |

### 3.6 Chuyển quyền đội trưởng

| # | Case | Kết quả |
|---|---|---|
| H1 | Chuyển cho thành viên hiện tại, tài khoản hoạt động | 200, `createdById` đổi sang người mới, người mới có thông báo. Đội trưởng cũ vẫn là thành viên |
| U1 | Không phải đội trưởng | 403 |
| U2 | Chuyển cho chính mình | 400 |
| U3 | Người nhận không phải thành viên | 400 |
| U4 | Người nhận bị khóa | 400 |

### 3.7 Giải tán đội (đội trưởng và Admin)

Xóa mềm đội + toàn bộ thành viên, hủy lời mời PENDING, gửi thông báo. Lịch sử giải vẫn xem được.

| # | Case | Kết quả |
|---|---|---|
| H1 | Đội trưởng giải tán | 200, báo các thành viên (trừ đội trưởng) |
| H2 | Admin giải tán, có / không lý do | 200, báo **tất cả** thành viên kèm lý do |
| U1 | Không phải đội trưởng | 403 |
| U2 | Đội đang thi đấu giải chưa kết thúc | 400 |
| U3 | Đội không tồn tại / đã giải tán | 404 |

### 3.8 Admin khóa / mở khóa

| # | Case | Kết quả |
|---|---|---|
| H1 | Khóa có lý do | 200, hủy lời mời PENDING, báo đội trưởng |
| H2 | Mở khóa | 200, báo đội trưởng (lời mời đã hủy không được khôi phục) |
| U1 | Không có lý do / > 500 ký tự | 400 |
| U2 | Khóa đội đã khóa / mở khóa đội không khóa | 409 |
| U3 | Đội đã giải tán | 404 |
| U4 | Không phải Admin | 403 |

Đội bị khóa bị chặn: sửa thông tin, đổi logo, mời, chấp nhận lời mời, đăng ký giải, tạo / nhận kèo đội.
Đội bị khóa **không** bị chặn: rời đội, xóa thành viên, chuyển đội trưởng, **tự giải tán** (xem đề xuất P6).

### 3.9 Đội trong các luồng khác

- **Đăng ký giải PREMADE_TEAMS**: đội tồn tại, không khóa, đã khai môn (`errorCode = TEAM_SPORT_REQUIRED` nếu chưa) và đúng môn giải, người đăng ký là thành viên, số thành viên trong `MinTeamSize..MaxTeamSize` của bảng/môn, cả đội có Elo môn, đội chưa đăng ký bảng này.
- **Giải RANDOM_DOUBLES**: khi BTC bốc thăm, BE **tự tạo đội** "Cặp đôi: A & B" (người thứ nhất làm đội trưởng) cho mỗi cặp.
- **Kèo LFG Team vs Team**: chỉ đội trưởng tạo / nhận kèo; đội không khóa, đúng môn sân, có **đúng** `sideSize` thành viên đang hoạt động. Lúc đội khác nhận kèo, BE kiểm tra lại đội chủ kèo.
- **Elo đội**: tính lại khi tạo đội, khai môn, thêm / bớt thành viên.

## 4. Vấn đề phát hiện và đề xuất sửa

Mức độ: **Cao** = sai dữ liệu / mất tiền; **TB** = trải nghiệm sai hoặc lỗ hổng nghiệp vụ; **Thấp** = dọn dẹp.

| # | Mức | Vấn đề hiện tại | Đề xuất BE | FE bị ảnh hưởng? |
|---|---|---|---|---|
| P1 | **Cao** | Rời đội / xóa thành viên / giải tán **không kiểm tra kèo đội đang mở** (`HostTeamId`, status PENDING). Chủ kèo đã trả 100% tiền sân; đội đổi người thì không đội nào nhận được kèo nữa ("cần đúng N thành viên", hoặc 404 nếu đội đã giải tán) | Chặn rời / xóa / giải tán khi đội có kèo đội PENDING chưa diễn ra (400, tương tự giải đấu). Kèo FILLED không ảnh hưởng (người chơi đã chốt vào kèo) | **Có**: hiển thị message lỗi mới |
| P2 | **Cao** | Không có unique index `(TeamId, AccountId)` và chấp nhận lời mời không dùng transaction / khóa: bấm 2 lần hoặc 2 lời mời cùng lúc có thể tạo **2 dòng thành viên** hoặc vượt 20 người | Thêm partial unique index `WHERE IsDeleted = false` (cần migration, dọn dữ liệu trùng trước), bắt lỗi trùng trả 409 | **Có**: disable nút "Chấp nhận" khi đang gọi API |
| P3 | TB | Đội tự sinh của RANDOM_DOUBLES ("Cặp đôi: …") hiện trong **Đội của tôi**, **Tìm đội**, và dùng được để đăng ký giải khác / tạo kèo | Thêm cờ `IsAutoGenerated` (migration) và lọc khỏi `my-teams`, tìm kiếm, chặn dùng ngoài giải gốc. Hoặc tối thiểu trả cờ để FE ẩn | **Có** nếu chỉ trả cờ; **Không** nếu BE tự lọc |
| P4 | TB | Thông báo lời mời lúc **tạo đội** dùng `referenceType = "TEAM"` + `teamId`, còn mời lẻ dùng `"TEAM_INVITATION"` + `invitationId`. FE bấm thông báo đi 2 nơi khác nhau, thông báo lúc tạo đội không mở được lời mời | Thống nhất dùng `"TEAM_INVITATION"` + `invitationId` | **Có**: điều hướng thông báo `TeamInvitation` → màn Lời mời |
| P5 | TB | Không kiểm tra vai trò: chủ sân / admin vẫn tạo được đội (nếu có Elo) và **được mời** vào đội; tới lúc chấp nhận mới bị lỗi Elo khó hiểu | Chỉ tài khoản Player được tạo đội, được mời (giống LFG: `RoleIds.Player`), trả 403 / 400 rõ ràng | **Có**: ẩn "Tạo đội" với chủ sân / admin, hiển thị lỗi khi mời |
| P6 | TB | Đội bị Admin khóa vẫn **tự giải tán** được → đội vi phạm "thoát" kiểm duyệt rồi tạo đội mới | Chặn đội trưởng giải tán đội đang khóa (403); chỉ Admin giải tán | **Có**: ẩn / disable nút "Giải tán" khi `isLocked = true` |
| P7 | TB | Mời được người **chưa có Elo môn** của đội; người đó chỉ biết khi bấm chấp nhận | Giữ cho mời, nhưng response mời trả thêm `inviteeMissingRating = true` để đội trưởng biết; khi chấp nhận đã có `errorCode = RATING_REQUIRED` | **Có**: khi chấp nhận nhận `RATING_REQUIRED` → dẫn tới màn khảo sát; hiển thị cảnh báo cho đội trưởng |
| P8 | TB | Tìm đội không lọc theo môn, không loại đội khóa → màn chọn đội (thách đấu kèo, đăng ký giải) khó dùng | Thêm query `sportCategoryId`, `excludeLocked` vào `GET /teams` | **Có** (tùy chọn): truyền tham số mới |
| P9 | Thấp | `logoUrl` ở tạo / sửa đội nhận chuỗi bất kỳ (có thể là `javascript:`…) | Chỉ nhận URL `http(s)`, hoặc bỏ hẳn, chỉ dùng API upload | **Có** nếu bỏ: dùng `POST /teams/{id}/logo` |
| P10 | Thấp | Giới hạn số người không thống nhất: đội tối đa 20, `SportTeamFormats.MaxTeamSize = 15`, `MinTeamSize/MaxTeamSize` của môn / bảng, kèo đội cần **đúng** `sideSize` | Giữ nguyên, ghi rõ trong tài liệu API | **Có**: hiển thị gợi ý số người khi chọn đội cho giải / kèo |
| P11 | Thấp | Chuyển quyền đội trưởng không báo các thành viên khác, không ghi audit | Gửi thông báo cho cả đội, ghi `AuditTrail` | Không |
| P12 | Thấp | Tên trường `createdById / createdByName` thực chất là **đội trưởng hiện tại** | Không đổi tên (tránh vỡ FE), ghi chú trong tài liệu. Có thể thêm `captainId / captainName` song song | Không bắt buộc |
| P13 | Thấp | Test Team cũ (`TeamServiceTests`, `AdminTeamServiceTests` trong `TournamentTests.cs`) chưa phủ các case mới | Đã thêm 24 test trong `TeamFlowFixTests.cs` | Không |

Những điểm **đã xử lý tốt**, không cần sửa: chặn đổi thành viên khi đội đang thi đấu giải; lời mời hết hạn suy ra `EXPIRED`; giải tán xóa mềm giữ lịch sử; ẩn SĐT với người ngoài; lỗi gửi thông báo không làm hỏng thao tác chính; khóa đội tự hủy lời mời chờ.

## 5. Việc FE cần làm

### 5.1 Ngay bây giờ (không phụ thuộc BE sửa)

1. Coi `createdById` là **đội trưởng hiện tại**: dùng để hiện nút quản lý (sửa, mời, xóa thành viên, chuyển quyền, giải tán, xem lời mời đã gửi).
2. Thành viên thường: chỉ hiện "Rời đội". Đội trưởng: ẩn "Rời đội", hướng dẫn chuyển quyền trước.
3. `isLocked = true`: hiện banner kèm `lockedReason`, ẩn / disable sửa, đổi logo, mời thành viên, đăng ký giải, tạo / nhận kèo đội.
4. Trạng thái lời mời có thêm `EXPIRED` (BE suy ra); màn "Lời mời của tôi" mặc định chỉ trả PENDING còn hạn.
5. Chấp nhận lời mời có thể lỗi 400 (đội đủ người / đội đang thi đấu) hoặc 403 `RATING_REQUIRED`: lời mời **vẫn còn**, người dùng thử lại sau được. Với `RATING_REQUIRED` → dẫn tới màn khảo sát môn (`errorDetail.sportCategoryId`).
6. Đăng ký giải bằng đội cũ: lỗi `TEAM_SPORT_REQUIRED` → mở form sửa đội để khai môn (chỉ 1 lần, không đổi được).
7. Tạo đội: hiển thị message 201 (có danh sách SĐT không tìm thấy). Người được mời phải chấp nhận mới vào đội, không hiện họ là thành viên ngay.
8. Upload logo dùng `multipart/form-data`, field `file`, kiểm tra trước ≤ 5MB, JPG/PNG/WEBP.
9. Disable nút trong lúc gọi API (chấp nhận lời mời, tạo đội, mời) để tránh gửi 2 lần.

### 5.2 Sau khi BE sửa (theo từng đề xuất)

| Đề xuất BE | FE cần làm |
|---|---|
| P1 chặn rời / xóa / giải tán khi có kèo đội đang mở | Hiển thị `message` lỗi 400; có thể gợi ý "Hủy kèo đội trước" và link tới kèo |
| P2 unique index | Xử lý 409 khi chấp nhận trùng: tải lại danh sách đội / lời mời |
| P3 đội tự sinh | Nếu BE trả cờ `isAutoGenerated`: ẩn khỏi "Đội của tôi", màn chọn đội; gắn nhãn "Cặp ghép giải" ở lịch sử. Nếu BE tự lọc: không cần làm |
| P4 thống nhất thông báo | Thông báo `referenceType = "TEAM_INVITATION"` → mở màn Lời mời (hoặc chi tiết lời mời theo `referenceId`) |
| P5 chỉ Player | Ẩn "Tạo đội" với chủ sân / admin; hiển thị lỗi khi mời tài khoản không phải người chơi |
| P6 chặn giải tán khi bị khóa | Ẩn / disable nút "Giải tán" khi `isLocked` |
| P7 cảnh báo thiếu Elo | Sau khi mời, nếu `inviteeMissingRating = true`: hiện "Người này cần làm khảo sát môn trước khi vào đội" |
| P8 lọc tìm đội | Màn chọn đội thách đấu / đăng ký giải truyền `sportCategoryId` và `excludeLocked=true` |
| P9 bỏ `logoUrl` tự do | Không gửi `logoUrl` ở tạo / sửa; tạo đội xong mới gọi API upload logo |
| P10 giới hạn số người | Hiển thị số người cần (bảng đấu: min–max; kèo đội: đúng `sideSize`) khi chọn đội |
| P11, P12, P13 | Không cần làm |

## 6. Đề xuất thứ tự làm

1. P1, P2 (lỗi dữ liệu / tiền) + viết test P13 cho phần sửa.
2. P4, P5, P6 (sửa nhỏ, FE chỉnh nhẹ).
3. P3 (cần migration, cần thống nhất với FE chọn cách lọc).
4. P7, P8, P9, P10, P11 khi có thời gian.
