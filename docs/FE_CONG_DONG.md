# Luồng Cộng đồng: thay đổi BE và việc FE cần làm

> BE cập nhật ngày 26/11/2026, nhánh `feature/SCRUM-40-Fix-LFG-Cancel-Booking`. **Không có migration mới.**
> Code: `CommunityService`, `AdminCommunityService`, `ReportService` (phần báo cáo bài viết / bình luận), `CommunityController`.
> Phân tích đầy đủ (hiện trạng, happy / unhappy case): `docs/PHAN_TICH_CONG_DONG.md`.

## 1. Tóm tắt thay đổi

| # | Thay đổi BE | FE cần làm? |
|---|---|---|
| 1 | Tác giả **mở được chi tiết bài của mình đã bị ẩn / đã xóa** (chỉ đọc) và xem bình luận của bài đó. Trước đây trả 404 | **Có**: màn chi tiết đọc `status`, hiện banner, ẩn nút tương tác |
| 2 | Bình luận bị Admin ẩn: **người viết vẫn thấy** trong danh sách, có `status = HIDDEN` + `hiddenReason`. Người khác không thấy | **Có**: hiện bình luận mờ + nhãn "Đã bị ẩn" |
| 3 | Chia sẻ giải đấu: **chỉ giải đang mở** (`OPEN`, đã duyệt, không khóa). `sharedTournament` thêm `startDate`, `registrationDeadline`, `isJoinable` | **Có**: lọc danh sách giải khi đăng bài, nút "Đăng ký" theo `isJoinable` |
| 4 | Mỗi bài chỉ gắn **1 trong 2**: kèo LFG hoặc giải đấu. Gửi cả hai: 400 | **Có**: form chọn 1 trong 2 |
| 5 | `mediaUrls` **chỉ nhận ảnh trong kho của hệ thống** (tải qua `POST /community/posts/images`). Link ảnh ngoài: 400. Khi sửa bài, ảnh cũ đang có vẫn giữ được | **Có**: bỏ ô dán link ảnh (nếu có) |
| 6 | **Chống spam**: quá số lần cho phép trả **429** | **Có**: bắt 429, giữ nội dung đang soạn |
| 7 | Admin ẩn / bỏ ẩn: nội dung đã ở đúng trạng thái trả **409** (trước là 400) | **Có (màn Admin)**: coi 409 là "đã ở trạng thái này", tải lại |
| 8 | Không báo cáo được bài / bình luận **đang bị ẩn** (400) | Không bắt buộc. Hiển thị `message` |
| 9 | `commentCount` không còn đếm câu trả lời của bình luận gốc đã bị ẩn (trước đây đếm dư) | Không |
| 10 | Thông báo "bài / bình luận bị ẩn / bỏ ẩn" giờ **đẩy realtime** (SignalR / push) như các thông báo khác | Không (tự hiện) |
| 11 | Tìm kiếm `keyword` gõ `%` hoặc `_` tìm đúng ký tự đó (trước đây `%` ra toàn bộ bài) | Không |
| 12 | Admin ẩn / bỏ ẩn được ghi lịch sử (`AuditLogs`: Admin nào, lúc nào, lý do) | Không |
| 13 | **Toàn bộ thông báo của module Khiếu nại** giờ đẩy realtime: khiếu nại mới (chủ sân / BTC), chủ sân phản hồi, chủ sân đồng ý hoàn tiền, Admin phân xử, cơ sở bị tạm ngưng / hoạt động lại, khiếu nại trận (trọng tài, BTC, chuyển Admin) | Không bắt buộc. Nếu FE đang tự gọi lại danh sách khiếu nại theo chu kỳ thì có thể nghe sự kiện thông báo `type = REPORT` để tải lại |

Không đổi: URL, request body, các response cũ (chỉ **thêm** field), luật 15 phút sửa bình luận, giới hạn 5000 / 1000 ký tự, 10 ảnh.

## 2. Thay đổi response

### 2.1. `PostResponse` (bảng tin, chi tiết bài, bài của tôi)

Không thêm field. Khác ở chỗ: `GET /api/v1/community/posts/{postId}` của **chính tác giả** giờ trả 200 cho bài `status = HIDDEN` hoặc `DELETED` (người khác vẫn 404).

`sharedTournament` thêm 3 field:

```json
"sharedTournament": {
  "id": "…", "name": "Giải cầu lông mở rộng", "facilityName": "…",
  "status": "OPEN", "entryFee": 100000, "maxParticipants": 16,
  "startDate": "2026-12-05T01:00:00Z",
  "registrationDeadline": "2026-12-03T17:00:00Z",
  "isJoinable": true
}
```

- `isJoinable`: giải đang mở, đã duyệt, không khóa, chưa quá hạn đăng ký (nếu không có hạn đăng ký thì chưa tới ngày bắt đầu). **Chưa xét đủ suất**: giải đầy thì nút đăng ký vẫn bật, BE trả lỗi khi đăng ký.
- `startDate`, `registrationDeadline` có thể `null`.

### 2.2. `CommentResponse` (danh sách bình luận, tạo / sửa bình luận)

Thêm 2 field:

```json
{
  "status": "HIDDEN",
  "hiddenReason": "Ngôn từ thô tục",
  "canEdit": false,
  "isEdited": false,
  "id": "…", "content": "…", "isMine": true, "replies": []
}
```

- `status`: `ACTIVE` | `HIDDEN`. Bình luận `HIDDEN` chỉ xuất hiện với **người viết** nó.
- `hiddenReason`: chỉ có khi `status = HIDDEN` và người xem là người viết.
- `canEdit` luôn `false` khi `HIDDEN`.

## 3. Mã lỗi mới

| API | Mã | Khi nào | Message |
|---|---|---|---|
| `POST /community/posts` | 400 | Gửi cả `lfgCardId` và `tournamentId` | "Mỗi bài viết chỉ chia sẻ được 1 kèo hoặc 1 giải đấu." |
| `POST /community/posts` | 400 | Giải đã hủy / đang diễn ra / đã kết thúc / chưa duyệt / bị khóa | "Chỉ chia sẻ được giải đấu đang mở." |
| `POST`, `PUT /community/posts` | 400 | Ảnh không thuộc kho ảnh hệ thống (trừ ảnh bài đang có sẵn khi sửa) | "Ảnh phải được tải lên qua hệ thống, không dùng link ảnh bên ngoài." |
| `POST /community/posts`, `POST /community/posts/images` | 429 | Quá **20 lần / 10 phút** (tính chung đăng bài + tải ảnh) | "Bạn thao tác quá nhiều lần, vui lòng thử lại sau ít phút." |
| `POST /community/posts/{id}/comments` | 429 | Quá **20 bình luận / phút** | (như trên) |
| `POST`, `DELETE /community/posts/{id}/like` | 429 | Quá **60 lần / phút** | (như trên) |
| `PATCH /admin/community/{posts\|comments}/{id}/hide` | 409 | Nội dung đã bị ẩn | "Nội dung đã bị ẩn trước đó." |
| `PATCH /admin/community/{posts\|comments}/{id}/unhide` | 409 | Nội dung đang hiển thị | "Nội dung đang hiển thị, không cần bỏ ẩn." |
| `POST /reports` (`COMMUNITY_POST`) | 400 | Bài đang bị ẩn | "Bài viết đã bị ẩn do vi phạm, không cần báo cáo thêm." |
| `POST /reports` (`POST_COMMENT`) | 400 | Bình luận (hoặc bài chứa nó) đang bị ẩn | "Bình luận đã bị ẩn do vi phạm, không cần báo cáo thêm." |

Giới hạn 429 tính **theo tài khoản** (chưa đăng nhập thì theo IP). Response 429 vẫn đúng dạng `ApiResponse` (`statusCode`, `message`, `data = null`).

## 4. Việc FE cần làm

### 4.1. Bắt buộc (theo thay đổi BE)

1. **Chi tiết bài của tôi bị ẩn / đã xóa** (từ "Bài viết của tôi" hoặc từ thông báo):
   - Mở chi tiết bình thường, đọc `post.status`.
   - `HIDDEN`: banner đỏ "Bài viết đã bị Quản trị viên ẩn. Lý do: {hiddenReason}".
   - `DELETED`: banner xám "Bạn đã xóa bài viết này."
   - Cả hai: **ẩn** nút Thích, ô bình luận, nút Trả lời, nút Sửa bài. Vẫn hiện danh sách bình luận (chỉ đọc). Bài `HIDDEN` vẫn cho nút Xóa.
   - Bỏ đoạn code tạm chặn không cho mở bài `HIDDEN` / `DELETED` (nếu đã làm).
2. **Bình luận bị ẩn của tôi**: khi `comment.status === "HIDDEN"`: hiện mờ, nhãn "Đã bị ẩn: {hiddenReason}", ẩn nút Sửa / Trả lời, vẫn cho Xóa.
3. **Form đăng bài**:
   - Chọn kèo thì bỏ chọn giải và ngược lại (chỉ 1 trong 2).
   - Danh sách giải để chia sẻ: chỉ giải `OPEN` (dùng API danh sách giải đang mở hiện có).
   - Ảnh: chỉ cho chọn file, upload qua `POST /api/v1/community/posts/images` rồi đưa `urls` vào `mediaUrls`. **Bỏ ô dán link ảnh** nếu có.
4. **Sửa bài**: gửi lại `mediaUrls` đúng như link BE đã trả (không tự đổi link, không resize qua dịch vụ khác) để ảnh cũ được giữ.
5. **Thẻ giải đấu trong bài**: hiện `startDate` (và hạn đăng ký nếu có). Nút "Đăng ký" chỉ bật khi `sharedTournament.isJoinable`; ngược lại hiện nhãn theo `status` (Đang diễn ra / Đã kết thúc / Đã hủy / Hết hạn đăng ký).
6. **Bắt 429** ở đăng bài, tải ảnh, bình luận, thích: toast `message` của BE, **giữ nguyên** nội dung đang soạn và ảnh đã chọn, không tự gửi lại.
7. **Màn Admin "Nội dung bị ẩn"** (`Admin/Reviews/HiddenContentTab.jsx`): ẩn / bỏ ẩn nhận 409 thì báo "Nội dung đã ở trạng thái này" và tải lại danh sách (không coi là lỗi hệ thống).

### 4.2. Nên làm (không phụ thuộc thay đổi lần này)

1. Khóa nút Thích / Gửi bình luận / Đăng bài khi request đang chạy. Thích nhận 409 thì coi như đã thích (`isLikedByMe = true`).
2. Sau khi thích / bỏ thích dùng `data.likeCount` BE trả về, không tự cộng trừ.
3. Nút Sửa bình luận theo `canEdit`; nút Xóa bình luận hiện khi `isMine` **hoặc** người xem là chủ bài (`post.isMine`).
4. Nút "Vào kèo" trên bài chia sẻ kèo theo `sharedLfg.isJoinable`.
5. Nhãn "Đã chỉnh sửa" khi `isEdited`, bấm xem lịch sử (`/posts/{id}/edits`, `/comments/{id}/edits`).
6. Ẩn nút "Báo cáo" trên nội dung của chính mình. Lỗi 400 khi báo cáo thì hiện `message`.
7. Thông báo `type = COMMUNITY`, `referenceType = COMMUNITY_POST`: bấm vào mở chi tiết bài `referenceId` (giờ tác giả mở được cả khi bài bị ẩn).

## 5. Case kiểm thử mới / đổi

| # | Case | Kết quả | Test |
|---|---|---|---|
| T1 | Tác giả xem chi tiết bài bị ẩn | 200, `HIDDEN` + lý do; xem được bình luận; bình luận vào: 404; người khác: 404 | `GetPostAsync_authorSeesHidden` |
| T2 | Tác giả xem chi tiết bài đã xóa | 200, `DELETED` | `GetPostAsync_authorSeesDeleted` |
| T3 | Ẩn bình luận gốc có 1 câu trả lời | `commentCount` 2 → 0 | `CommentCount_hiddenRootExcludesReplies` |
| T4 | Người viết xem bình luận bị ẩn của mình | `HIDDEN` + lý do, `canEdit = false`; người khác không thấy | `GetCommentsAsync_writerSeesHiddenComment` |
| T5 | Tìm `keyword` có `%` | Chỉ ra bài có ký tự `%` thật | `GetFeedAsync_keywordEscapesWildcard` |
| T6 | Gửi cả kèo và giải | 400 | `CreatePostAsync_lfgAndTournament` |
| T7 | Chia sẻ giải đang mở | 201, `isJoinable = true`, có `startDate` | `CreatePostAsync_shareOpenTournament` |
| T8 | Chia sẻ giải đã hủy | 400 | `CreatePostAsync_shareCancelledTournament` |
| T9 | Ảnh link ngoài | 400 | `CreatePostAsync_externalMedia` |
| T10 | Sửa bài giữ ảnh link ngoài cũ + thêm ảnh mới; thêm link ngoài mới | 200; 400 | `UpdatePostAsync_keepsExistingExternalMedia` |
| T11 | Admin ẩn rồi bỏ ẩn bài | Ghi 2 `AuditLogs`, đẩy realtime 2 thông báo | `SetPostHiddenAsync_auditAndPush` |
| T12 | Admin ẩn lần 2 / bỏ ẩn nội dung đang hiện | 409 | `SetCommentHiddenAsync_sameState409`, `SetPostHiddenAsync_01`, `_invalid` |
| T13 | Báo cáo bình luận / bài đang bị ẩn | 400 | `CreateReportAsync_hiddenContent` |
| T14 | Admin xử lý báo cáo, ẩn bài | Thông báo cho tác giả được đẩy realtime | `AdminResolveReportAsync_pushesContentNotification` |
| T15 | Khiếu nại: tạo, chủ sân phản hồi, chủ sân hoàn tiền, Admin phân xử, job tạm ngưng cơ sở | Người nhận được đẩy thông báo realtime | `ReportNotifications_pushedOn*` (4 test) |
| T16 | 429 khi spam | Kiểm tay trên Swagger / Postman (gọi liên tục > 20 lần) | (không có unit test) |

## 6. Nghiệp vụ đã chốt (26/11/2026)

- **Chủ sân và Admin được đăng bài, thích, bình luận** như người chơi. FE **không ẩn** các nút này theo vai trò.
- **Không hạn chế** người có Fair Play thấp / bị cấm ghép kèo trong Cộng đồng.
- **Không làm** chức năng chặn người dùng.
- Để sau: dọn ảnh đã tải lên nhưng không đăng bài.
