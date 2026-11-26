# Luồng Cộng đồng (Community): mô tả, các case, đề xuất sửa và việc FE cần làm

> Phân tích ngày 26/11/2026 trên nhánh `feature/SCRUM-40-Fix-LFG-Cancel-Booking`, mô tả hiện trạng **trước khi sửa**.
> **Cập nhật 26/11/2026:** đã sửa P1–P13 (P14 để sau). Thay đổi và việc FE cần làm: `docs/FE_CONG_DONG.md`.
> Code: `CommunityController`, `AdminCommunityController`, `CommunityService`, `AdminCommunityService`, phần `COMMUNITY_POST` / `POST_COMMENT` trong `ReportService`.
> Bảng: `CommunityPosts`, `PostComments`, `PostReactions` (unique `PostId + UserId`), `ContentEditHistories`.
> Test: `SocialTests.cs` (bài viết, thích, bình luận, Admin ẩn), `CommunityUploadImagesTests.cs`.

## 1. Danh sách API (21 endpoint)

| # | Method | Đường dẫn | Quyền | Việc |
|---|---|---|---|---|
| 1 | GET | `/api/v1/community/posts` | Công khai | Bảng tin: lọc `sportCategoryId`, `authorId`, `keyword`; `sortBy` = `newest` / `hot`; phân trang (tối đa 50) |
| 2 | GET | `/api/v1/community/my-posts` | Đăng nhập | Bài của tôi; `includeRemoved=true` gồm cả bài đã xóa / bị ẩn |
| 3 | GET | `/api/v1/community/users/{userId}/posts` | Công khai | Bài của một người |
| 4 | GET | `/api/v1/community/posts/{postId}` | Công khai | Chi tiết bài |
| 5 | GET | `/api/v1/community/posts/{postId}/edits` | Công khai | Lịch sử sửa bài |
| 6 | GET | `/api/v1/community/comments/{commentId}/edits` | Công khai | Lịch sử sửa bình luận |
| 7 | POST | `/api/v1/community/posts` | Đăng nhập | Đăng bài |
| 8 | PUT | `/api/v1/community/posts/{postId}` | Đăng nhập | Sửa bài (gửi field nào sửa field đó) |
| 9 | DELETE | `/api/v1/community/posts/{postId}` | Đăng nhập | Xóa bài (xóa mềm) |
| 10 | POST | `/api/v1/community/posts/images` | Đăng nhập | Tải ảnh (field `file` và / hoặc `files`, tối đa 10 ảnh) |
| 11 | POST | `/api/v1/community/posts/{postId}/like` | Đăng nhập | Thích |
| 12 | DELETE | `/api/v1/community/posts/{postId}/like` | Đăng nhập | Bỏ thích |
| 13 | GET | `/api/v1/community/posts/{postId}/comments` | Công khai | Bình luận (phân trang theo bình luận gốc, kèm câu trả lời) |
| 14 | POST | `/api/v1/community/posts/{postId}/comments` | Đăng nhập | Bình luận / trả lời (`parentCommentId`) |
| 15 | PUT | `/api/v1/community/comments/{commentId}` | Đăng nhập | Sửa bình luận (trong 15 phút) |
| 16 | DELETE | `/api/v1/community/comments/{commentId}` | Đăng nhập | Xóa bình luận |
| 17 | GET | `/api/v1/admin/community/hidden` | Admin | Bài + bình luận đang bị ẩn (tối đa 200 mỗi loại) |
| 18–21 | PATCH | `/api/v1/admin/community/{posts\|comments}/{id}/{hide\|unhide}` | Admin | Ẩn (bắt buộc `reason` ≤ 500) / bỏ ẩn |

Báo cáo vi phạm đi qua module Khiếu nại: `POST /api/v1/reports` với `targetType = COMMUNITY_POST | POST_COMMENT`, Admin xử lý ở `POST /api/v1/reports/admin/{reportId}/resolve` (`deleteCommunityPost = true` thì ẩn nội dung).

## 2. Luồng xử lý hiện tại

### 2.1. Bài viết

**Quy tắc chung:** bài "đang hiển thị" = `!IsDeleted && !IsHidden`. Bài đã xóa / bị ẩn thì không xem, không thích, không bình luận được.

**Đăng bài** (`CreatePostAsync`):
1. Đăng nhập bắt buộc (401). Tài khoản bị khóa (`IsActive = false`) bị chặn ngay ở bước xác thực token.
2. `mediaUrls`: bỏ link rỗng / trùng, tối đa 10, phải là link `http` / `https`.
3. `content` bắt buộc, sau khi trim ≤ 5000 ký tự.
4. `sportCategoryId` (nếu có) phải tồn tại.
5. `lfgCardId` (nếu có): kèo tồn tại, đang `PENDING`, còn suất, chưa tới giờ chơi.
6. `tournamentId` (nếu có): giải tồn tại (không kiểm tra trạng thái).
7. Lưu bài, trả 201 + chi tiết bài.

**Sửa bài** (`UpdatePostAsync`): chỉ tác giả, chỉ bài đang hiển thị. Không gửi field nào thì 400. `mediaUrls = []` xóa hết ảnh. `clearSportCategory = true` bỏ môn. Nội dung hoặc ảnh có đổi thì lưu bản cũ vào `ContentEditHistories` (đổi môn thì không). Không sửa được kèo / giải đã gắn.

**Xóa bài** (`DeletePostAsync`): chỉ tác giả, xóa mềm. Xóa được cả bài đang bị Admin ẩn.

**Bảng tin** (`GetFeedAsync`):
- `newest`: mới nhất trước.
- `hot`: chỉ bài **đăng trong 7 ngày gần nhất**, sắp theo `lượt thích + 2 × bình luận` (tính toàn bộ tương tác của bài, không riêng 7 ngày).
- `keyword`: tìm trong nội dung hoặc tên tác giả (không phân biệt hoa thường).
- `includeRemoved` chỉ có tác dụng khi xem bài của chính mình.

**Dữ liệu bài trả về** (`PostResponse`): `status` (`ACTIVE` / `DELETED` / `HIDDEN`), `hiddenReason` (chỉ tác giả thấy), `isEdited`, `likeCount`, `commentCount`, `isLikedByMe`, `isMine`, `sharedLfg` (kèm `isJoinable`), `sharedTournament`.

**Tải ảnh** (`UploadImagesAsync`): 1–10 ảnh, JPG / PNG / WEBP, mỗi ảnh ≤ 5MB. Kiểm tra hết trước, có ảnh lỗi thì không tải ảnh nào. Lỗi kho ảnh trả 500. Trả `url` (ảnh đầu) + `urls`.

### 2.2. Lượt thích

- Thích: bài phải đang hiển thị; đã thích rồi thì 409. Thích lại sau khi bỏ thích thì dùng lại bản ghi cũ. Hai request cùng lúc: request thua nhận 409 (nhờ unique index).
- Chỉ báo tác giả ở **lần thích đầu tiên** (thích, bỏ, thích lại không báo lần nữa), không báo khi tự thích bài mình.
- Bỏ thích: chưa thích thì 404. Cả hai trả `likeCount` mới.

### 2.3. Bình luận

- Nội dung bắt buộc, ≤ 1000 ký tự. Bài phải đang hiển thị.
- Lồng 1 cấp: trả lời một câu trả lời thì BE gắn vào bình luận gốc. Bình luận cha phải thuộc đúng bài, chưa xóa / ẩn.
- Thông báo: báo tác giả bài (trừ khi tự bình luận), báo người được trả lời (trừ khi là chính mình hoặc trùng tác giả bài).
- Danh sách: phân trang theo bình luận gốc (cũ trước, tối đa 50), mỗi gốc kèm **toàn bộ** câu trả lời. Có `isEdited`, `canEdit`, `isMine`.
- Sửa: chỉ người viết, trong **15 phút** sau khi đăng, bài phải đang hiển thị. Nội dung đổi thì lưu lịch sử.
- Xóa: người viết **hoặc chủ bài**. Xóa bình luận gốc thì xóa luôn các câu trả lời.

### 2.4. Lịch sử sửa

Ai xem được bài / bình luận thì xem được lịch sử (mới nhất trước). Tác giả xem được cả khi bài / bình luận đã xóa hoặc bị ẩn.

### 2.5. Kiểm duyệt

- **Trực tiếp** (Admin): ẩn cần lý do 1–500 ký tự; ẩn nội dung đã ẩn hoặc bỏ ẩn nội dung đang hiện thì 400. Ẩn / bỏ ẩn đều ghi thông báo cho tác giả.
- **Theo báo cáo**: người dùng báo cáo bài / bình luận của người khác (không báo cáo được của chính mình). Admin xử lý với `deleteCommunityPost = true` thì ẩn nội dung, lý do = `adminNote`, có thể trừ Fair Play tác giả.

## 3. Happy case

| # | Case | Kết quả | Test |
|---|---|---|---|
| H1 | Đăng bài có nội dung + 2 ảnh | 201 | `CreatePostAsync_01` |
| H2 | Đăng bài chia sẻ kèo LFG đang mở | 201, có `sharedLfg` | `CreatePostAsync_02` |
| H3 | Bảng tin lọc theo tác giả, `newest` | 200 | `GetFeedAsync_01` |
| H4 | Bảng tin tìm theo từ khóa, `hot` | 200 | `GetFeedAsync_02` |
| H5 | Bài của tôi `includeRemoved = true` | Có cả bài `DELETED`; người khác gọi chỉ thấy bài đang hiện | `GetFeedAsync_myRemoved` |
| H6 | Xem chi tiết bài | 200 | `GetPostAsync_01` |
| H7 | Sửa nội dung bài | 200 | `UpdatePostAsync_01` |
| H8 | Bỏ môn thể thao của bài | 200 | `UpdatePostAsync_02` |
| H9 | Sửa bài 2 lần | `isEdited = true`, lịch sử 2 bản (mới nhất trước) | `UpdatePostAsync_history` |
| H10 | Xóa bài của mình | 200 | `DeletePostAsync_01` |
| H11 | Tải 1 ảnh / 3 ảnh | 201, `urls` đúng thứ tự | `UploadImageAsync_01`, `UploadImagesAsync_01` |
| H12 | Thích bài | 200 + `likeCount` | `LikeAsync_01` |
| H13 | Thích, bỏ thích, thích lại | 200 | `LikeAsync_03` |
| H14 | Bỏ thích | 200 | `UnlikeAsync_01` |
| H15 | Bình luận / trả lời bình luận | 201 | `CreateCommentAsync_01`, `_02` |
| H16 | Xem bình luận (có / chưa có) | 200 | `GetCommentsAsync_01`, `_02` |
| H17 | Sửa bình luận trong 15 phút | 200, `isEdited = true`, lịch sử có bản cũ | `UpdateCommentAsync_01`, `_history` |
| H18 | Xóa bình luận của mình | 200 | `DeleteCommentAsync_01` |
| H19 | Chủ bài xóa bình luận gốc có câu trả lời | 200 "Đã xóa bình luận và 1 câu trả lời." | `DeleteCommentAsync_02` |
| H20 | Admin ẩn rồi bỏ ẩn bài | Người khác 404, tác giả thấy `HIDDEN` + lý do; bỏ ẩn thì hiện lại; 2 thông báo | `SetPostHiddenAsync_01` |
| H21 | Admin ẩn rồi bỏ ẩn bình luận | Mất khỏi danh sách rồi hiện lại | `SetCommentHiddenAsync_01` |

## 4. Unhappy case

| # | Case | Mã | Message | Test |
|---|---|---|---|---|
| U1 | Chưa đăng nhập gọi API cần đăng nhập | 401 | — | (framework) |
| U2 | Tài khoản bị khóa | 401 | "Tài khoản của bạn đã bị vô hiệu hóa…" | (middleware) |
| U3 | Nội dung bài rỗng | 400 | "Nội dung bài viết không được để trống." | `CreatePostAsync_03`, `UpdatePostAsync_05` |
| U4 | Nội dung > 5000 ký tự | 400 | "…tối đa 5000 ký tự." | `CreatePostAsync_04` |
| U5 | > 10 ảnh | 400 | "Mỗi bài viết tối đa 10 ảnh." | `CreatePostAsync_05` |
| U6 | Link ảnh không phải http/https | 400 | "Link ảnh không hợp lệ…" | `CreatePostAsync_06`, `UpdatePostAsync_06` |
| U7 | Môn thể thao không tồn tại | 404 | "Không tìm thấy môn thể thao." | `CreatePostAsync_07`, `UpdatePostAsync_07` |
| U8 | Kèo LFG không tồn tại | 404 | "Không tìm thấy kèo LFG." | `CreatePostAsync_08` |
| U9 | Chia sẻ kèo đã hủy / đầy / đã tới giờ | 400 | "Chỉ chia sẻ được kèo đang mở…" | `CreatePostAsync_09` |
| U10 | Giải đấu không tồn tại | 404 | "Không tìm thấy giải đấu." | `CreatePostAsync_10` |
| U11 | `sortBy` sai | 400 | "sortBy chỉ nhận: newest, hot." | `GetFeedAsync_03` |
| U12 | Xem bài đã xóa / bị ẩn / không tồn tại | 404 | "Không tìm thấy bài viết hoặc bài đã bị gỡ." | `GetPostAsync_02` |
| U13 | Sửa / xóa bài của người khác | 403 | "Bạn chỉ có thể sửa / xóa bài viết của chính mình." | `UpdatePostAsync_03`, `DeletePostAsync_02` |
| U14 | Sửa bài không gửi field nào | 400 | "Vui lòng nhập thông tin cần sửa." | `UpdatePostAsync_04` |
| U15 | Sửa / xóa bài không tồn tại | 404 | — | `UpdatePostAsync_08`, `DeletePostAsync_03` |
| U16 | Ảnh rỗng / > 5MB / sai định dạng / > 10 ảnh / không chọn ảnh | 400 | — | `UploadImageAsync_02..04`, `UploadImagesAsync_02..05` |
| U17 | Kho ảnh lỗi | 500 | "Tải ảnh lên thất bại…" | `UploadImageAsync_05` |
| U18 | Thích lần 2 / bấm thích 2 lần cùng lúc | 409 | "Bạn đã thích bài viết này." | `LikeAsync_02` |
| U19 | Thích bài không tồn tại / bị gỡ | 404 | — | `LikeAsync_04` |
| U20 | Bỏ thích khi chưa thích | 404 | "Bạn chưa thích bài viết này." | `UnlikeAsync_02` |
| U21 | Bình luận rỗng / > 1000 ký tự | 400 | — | `CreateCommentAsync_03`, `_04`, `UpdateCommentAsync_03` |
| U22 | Trả lời bình luận không tồn tại / đã xóa / bị ẩn | 404 | "Không tìm thấy bình luận cần trả lời." | `CreateCommentAsync_05` |
| U23 | Bình luận / xem bình luận bài không tồn tại | 404 | — | `CreateCommentAsync_06`, `GetCommentsAsync_03` |
| U24 | Sửa bình luận của người khác | 403 | — | `UpdateCommentAsync_02` |
| U25 | Sửa bình luận sau 15 phút | 400 | "Chỉ sửa được bình luận trong 15 phút sau khi đăng." | `UpdateCommentAsync_after15Minutes` |
| U26 | Xóa bình luận không phải của mình, không phải bài mình | 403 | — | `DeleteCommentAsync_03` |
| U27 | Sửa / xóa bình luận không tồn tại | 404 | — | `UpdateCommentAsync_04`, `DeleteCommentAsync_04` |
| U28 | Admin ẩn không có lý do / bỏ ẩn nội dung đang hiện / ẩn nội dung đã ẩn | 400 | — | `SetPostHiddenAsync_invalid`, `_01` |
| U29 | Admin ẩn bài không tồn tại | 404 | — | `SetPostHiddenAsync_invalid` |
| U30 | Báo cáo bài / bình luận của chính mình | 400 | "Bạn không thể báo cáo … của chính mình." | `ReviewReportTests` / `ReportService` |
| U31 | Xem lịch sử sửa của bài đã xóa (không phải tác giả) | 404 | — | `GetFeedAsync_myRemoved` |

## 5. Lỗ hổng và đề xuất sửa BE

Xếp theo mức ưu tiên. Mỗi dòng ghi rõ có ảnh hưởng FE hay không.

| # | Mức | Vấn đề hiện tại | Đề xuất BE | Ảnh hưởng FE |
|---|---|---|---|---|
| P1 | Cao | **Tác giả bấm vào bài bị ẩn / đã xóa trong "Bài viết của tôi" thì nhận 404** (`GetPostAsync` chỉ lấy bài đang hiển thị), dù danh sách vẫn hiện bài đó với `status = HIDDEN` | Cho tác giả xem chi tiết bài của mình ở mọi trạng thái (chỉ đọc, kèm `status`, `hiddenReason`). Người khác vẫn 404. Bình luận của bài ẩn: tác giả xem được, không tương tác được | **Có** |
| P2 | Cao | **`commentCount` sai khi bình luận gốc bị ẩn**: câu trả lời của bình luận bị ẩn vẫn được đếm, nhưng không hiện trong danh sách (vì gốc bị ẩn) | Chỉ đếm bình luận có gốc đang hiển thị (gốc chưa xóa / ẩn) | Không (số đếm tự đúng) |
| P3 | Cao | **Thông báo kiểm duyệt không đẩy realtime / push**: `AdminCommunityService` (và `ReportService.AddContentNotification`) ghi thẳng `NotificationLogs`, không qua `NotificationService` nên không có SignalR / FCM | Gửi qua pusher của `NotificationService` (vẫn luôn gửi, không tôn trọng tắt loại `COMMUNITY`, vì là thông báo vi phạm) | Không bắt buộc. Thông báo tự hiện realtime |
| P4 | Trung bình | **Admin ẩn / bỏ ẩn không lưu ai làm, lúc nào**: tham số `adminId` không dùng, không ghi `AuditLog` | Ghi `AuditLog` (admin, hành động, đối tượng, lý do). Không cần migration nếu dùng bảng `AuditLog` có sẵn | Không. (Nếu muốn, màn Admin hiện "Ẩn bởi / lúc" sau khi BE trả thêm field) |
| P5 | Trung bình | **Không giới hạn tần suất** đăng bài / bình luận / thích: một tài khoản có thể spam hàng trăm bài mỗi phút | Thêm rate limit theo người dùng (ví dụ 5 bài / 10 phút, 20 bình luận / phút), quá thì 429 | **Có** |
| P6 | Trung bình | **Chia sẻ giải đấu không kiểm tra trạng thái**: chia sẻ được giải đã hủy / đã kết thúc. `sharedTournament` thiếu ngày bắt đầu và cờ còn đăng ký được | Chỉ cho chia sẻ giải `OPEN`. Response thêm `startDate`, `isJoinable` (giống `sharedLfg`) | **Có** |
| P7 | Trung bình | **`mediaUrls` nhận mọi link http/https**: có thể gắn ảnh từ trang ngoài (ảnh bậy, link theo dõi), không qua kiểm tra định dạng / dung lượng | Chỉ nhận link thuộc kho ảnh của hệ thống (domain lưu trữ đang dùng), sai thì 400 | Không, nếu FE luôn upload qua API #10 trước. **Có** nếu FE đang cho dán link ảnh ngoài |
| P8 | Trung bình | **Tác giả không biết bình luận của mình bị ẩn** ngoài thông báo: `CommentResponse` không có `status` / `hiddenReason`, bình luận biến mất khỏi danh sách | Trong danh sách bình luận, trả bình luận bị ẩn **của chính người xem** với `status = HIDDEN` + `hiddenReason` (người khác vẫn không thấy) | **Có** |
| P9 | Thấp | `keyword` không escape `%` và `_`: gõ `%` thì ra toàn bộ bài | Escape ký tự đại diện trước khi `ILIKE` | Không |
| P10 | Thấp | Gửi cùng lúc `lfgCardId` và `tournamentId` vẫn được | Chỉ cho gắn 1 trong 2, gửi cả hai thì 400 | Có (nhỏ): chỉ cho chọn 1 trong form |
| P11 | Thấp | "Ẩn nội dung đã ẩn" trả 400, trong khi ẩn đánh giá sân trả 409 | Thống nhất 409 cho trường hợp trùng trạng thái | Có (nhỏ): nếu FE đang so mã 400 |
| P12 | Thấp | Báo cáo được bài / bình luận **đang bị ẩn** (chỉ kiểm tra `!IsDeleted`) | Chặn báo cáo nội dung đang ẩn (400 "Nội dung đã bị gỡ") | Không |
| P13 | Thấp | Docs ghi `hot` = "nhiều tương tác trong 7 ngày", thực tế là "bài đăng trong 7 ngày, xếp theo tổng tương tác" | Sửa mô tả cho đúng (không đổi logic) | Không |
| P14 | Thấp | Ảnh đã upload nhưng không đăng bài thì nằm mãi trong kho | Để sau (job dọn ảnh mồ côi). Không cần làm trong đợt này | Không |

**Nghiệp vụ đã chốt (26/11/2026):**
- Chủ sân / Admin **được** đăng bài, thích, bình luận (giữ như hiện tại).
- Người bị cấm ghép kèo hoặc điểm Fair Play thấp **không** bị hạn chế trong Cộng đồng.
- **Không** làm chức năng chặn người dùng.
- Làm thêm: đẩy realtime **toàn bộ** thông báo của module Khiếu nại (không chỉ thông báo ẩn nội dung).

## 6. FE cần làm

### 6.1. Ngay bây giờ (không phụ thuộc BE sửa)

1. **Chống bấm 2 lần**: khóa nút Thích / Gửi bình luận / Đăng bài khi request đang chạy. Nhận 409 khi thích thì coi như đã thích (đặt `isLikedByMe = true`), không báo lỗi.
2. Sau khi thích / bỏ thích, dùng `data.likeCount` BE trả về, không tự cộng trừ.
3. Ẩn nút **Sửa** bình luận khi `canEdit = false`; nút **Xóa** bình luận hiện khi `isMine` **hoặc** người xem là chủ bài (`post.isMine`).
4. Nút **"Vào kèo"** trên bài chia sẻ kèo chỉ bật khi `sharedLfg.isJoinable = true`; ngược lại hiện nhãn theo `sharedLfg.status` (Đã đủ người / Đã hủy / Đã diễn ra).
5. Hiện nhãn **"Đã chỉnh sửa"** khi `isEdited = true`, bấm vào gọi API lịch sử sửa.
6. "Bài viết của tôi" gọi `includeRemoved=true`, hiện nhãn theo `status`: `HIDDEN` hiện lý do `hiddenReason`, `DELETED` hiện "Đã xóa". Tạm thời **không cho bấm mở chi tiết** bài `HIDDEN` / `DELETED` (đang 404, xem P1).
7. Chia sẻ kèo: chỉ liệt kê kèo đang mở, còn suất, chưa tới giờ (BE trả 400 nếu sai).
8. Luôn upload ảnh qua `POST /community/posts/images` rồi dùng `urls` cho `mediaUrls`, không cho dán link ảnh ngoài (chuẩn bị cho P7). Kiểm tra trước ở FE: ≤ 10 ảnh, JPG / PNG / WEBP, ≤ 5MB.
9. Hiển thị `message` của BE cho mọi lỗi 400 / 403 / 404 thay vì message cố định.

### 6.2. Sau khi BE sửa

| Sau khi BE làm | FE cần làm |
|---|---|
| P1 | Cho mở chi tiết bài `HIDDEN` / `DELETED` từ "Bài viết của tôi": hiện banner "Bài viết đã bị ẩn. Lý do: …" hoặc "Bạn đã xóa bài này", **ẩn** nút Thích / Bình luận / Sửa (chỉ đọc) |
| P5 | Bắt mã **429**: hiện "Bạn thao tác quá nhanh, vui lòng thử lại sau ít phút", không xóa nội dung đang soạn |
| P6 | Thẻ giải đấu được chia sẻ hiện ngày bắt đầu; nút "Đăng ký" chỉ bật khi `sharedTournament.isJoinable = true`. Form đăng bài chỉ cho chọn giải đang mở |
| P7 | Bỏ ô dán link ảnh (nếu có). Lỗi 400 "Link ảnh không hợp lệ" thì yêu cầu tải lại ảnh |
| P8 | Bình luận của mình có `status = HIDDEN`: hiện mờ, nhãn "Đã bị ẩn: {hiddenReason}", ẩn nút Sửa / Trả lời |
| P10 | Form đăng bài: chọn kèo thì bỏ chọn giải và ngược lại |
| P11 | Màn Admin: coi 409 khi ẩn / bỏ ẩn là "đã ở trạng thái này", tải lại danh sách |
| P2, P3, P4, P9, P12, P13 | Không cần làm gì |

## 7. Đề xuất thứ tự làm

1. **Đợt 1 (nên làm ngay, ít rủi ro):** P1, P2, P3, P9. Kèm test: tác giả xem bài ẩn 200 / người khác 404; `commentCount` khi gốc bị ẩn; thông báo ẩn có gọi pusher.
2. **Đợt 2:** P5, P6, P8 (có đổi response, cần báo FE).
3. **Đợt 3 (tùy thời gian):** P4, P7, P10, P11, P12, P13. P14 để sau.

Không cần migration cho P1–P13 (P4 dùng bảng `AuditLog` có sẵn).
