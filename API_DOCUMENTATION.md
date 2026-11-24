# TÀI LIỆU API - SPORT NEXUS BACKEND

Tài liệu này mô tả danh sách các API chính và luồng hoạt động (Workflow) của hệ thống Sport Nexus.

---
-acc: admin1 mk: admin1/acc: User1 mk: user1/acc: CourtOwner1 mk: courtowner1.
## 1. Authentication & Quản lý Tài khoản (Auth & Accounts)

### A. Xác thực người dùng (`/api/auth`)
- `POST /api/auth/register`: Đăng ký tài khoản (**Bắt buộc** xác thực SĐT: gửi `firebaseIdToken` hoặc `otpCode`, thiếu trả 400; tắt bằng `Auth:RequirePhoneVerification = false`; mặc định Role: Player hoặc CourtOwner, tự động khởi tạo Ví).
- `POST /api/auth/register-admin`: Tạo tài khoản Quản trị viên (Chỉ Admin mới có quyền gọi; kiểm tra định dạng và trùng lặp giống hệt `register`).
- `POST /api/auth/login`: Đăng nhập hệ thống (Hỗ trợ Username / Số điện thoại / Email + Mật khẩu, chặn tài khoản bị khóa `isActive == false`, cấp Access Token + Refresh Token).
- `POST /api/auth/send-otp`: Gửi mã OTP xác thực SĐT (Hỗ trợ loại `REGISTER` và `FORGOT_PASSWORD`, tự động chặn spam gửi liên tục < 60s, OTP hiệu lực 5 phút). Chưa có cổng SMS: mã chỉ trả trong `data.devOtp` khi server bật `Auth:ExposeDevOtp` (Development đã bật), còn lại `devOtp = null`.
- `POST /api/auth/verify-otp`: Xác thực mã OTP (Kiểm tra tính hợp lệ, trả về `verificationToken` và đánh dấu số điện thoại đã xác thực). Với `FORGOT_PASSWORD`: `phone` nhận số điện thoại hoặc email, mã không bị tiêu (còn dùng cho `reset-password`).
- `POST /api/auth/forgot-password`: Yêu cầu gửi OTP quên mật khẩu (nhập SĐT hoặc Email, mã gửi về SĐT của tài khoản). **Luôn trả 200 cùng một câu** dù tài khoản có tồn tại hay không, để không ai dò được SĐT / email đã đăng ký.
- `POST /api/auth/reset-password`: Đặt lại mật khẩu mới bằng mã OTP (trường `phone` nhận SĐT hoặc Email đã nhập ở bước quên mật khẩu; tự động thu hồi và đăng xuất tất cả các phiên đăng nhập cũ).
- `POST /api/auth/refresh-token`: Làm mới mã truy cập JWT bằng Refresh Token (Cơ chế Rotating Refresh Token).
- `POST /api/auth/change-password`: Đổi mật khẩu cho người dùng hiện tại (`[Authorize]`, yêu cầu mật khẩu cũ).
- `POST /api/auth/logout`: Đăng xuất (`[Authorize]`, thu hồi Refresh Token và vô hiệu hóa JWT trên máy chủ thông qua sự kiện `OnTokenValidated`).
- `GET /api/auth/me`: Lấy thông tin hồ sơ của tài khoản đang đăng nhập (`[Authorize]`).
- `PUT /api/auth/me`: Cập nhật thông tin hồ sơ của tài khoản đang đăng nhập (`[Authorize]`, cho phép cập nhật FullName tối đa 100 ký tự, AvatarUrl phải là link http/https).
- `POST /api/auth/me/email/send-otp`: (`[Authorize]`) Gửi mã OTP 6 số (hiệu lực 10 phút) về email của tài khoản để xác thực email. Cần cấu hình SMTP (`Email__SmtpHost`, `Email__SmtpPort`, `Email__SmtpUser`, `Email__SmtpPassword`, `Email__FromAddress`), chưa cấu hình trả 503.
- `POST /api/auth/me/email/verify`: (`[Authorize]`) Body `{ "otpCode": "123456" }`, xác thực email. `login` và `GET /api/auth/me` trả thêm `isEmailVerified`.
- Đăng nhập Google / Facebook chỉ tự liên kết vào tài khoản có cùng email khi email đó **đã xác thực**; chưa xác thực trả 409, người dùng phải đăng nhập mật khẩu và xác thực email trước.

**🛡️ Giới hạn số lần gọi (theo IP):**
- `login`, `register`, `verify-otp`, `reset-password`, `refresh-token`, đăng nhập Google / Facebook: tối đa **10 lần / 1 phút**.
- `send-otp`, `forgot-password`, `me/email/send-otp`: tối đa **5 lần / 10 phút**; `me/email/verify`: 10 lần / phút.
- Vượt giới hạn trả **HTTP 429**: `{ "statusCode": 429, "message": "Bạn thao tác quá nhiều lần, vui lòng thử lại sau ít phút." }`. FE nên hiện thông báo này và chờ rồi thử lại.

### B. Quản trị & Tra cứu Tài khoản (`/api/accounts`)
- `GET /api/accounts/lookup?phone={phone}`: **Người dùng / Khách** tra cứu bạn bè bằng SĐT để mời vào đội, chia tiền đặt sân (SĐT trả về đã được che `phoneMasked`: `******1234` để bảo vệ quyền riêng tư, an toàn cho người dùng thông thường).
- `GET /api/accounts/admin/by-phone?phone={phone}`: (`Admin`) Tra cứu thông tin tài khoản đầy đủ bằng SĐT.
- `GET /api/accounts`: (`Admin`) Xem danh sách toàn bộ tài khoản trong hệ thống.
- `GET /api/accounts/{id}`: (`Admin`) Xem thông tin chi tiết một tài khoản bất kỳ.
- `POST /api/accounts`: (`Admin`) Tạo tài khoản mới.
- `PUT /api/accounts/{id}`: (`Admin`) Cập nhật thông tin tài khoản (Vai trò, Trạng thái, Số dư ví,...).
- `DELETE /api/accounts/{id}`: (`Admin`) Xóa tài khoản.
- `PATCH /api/accounts/{id}/toggle-status`: (`Admin`) Khóa hoặc Mở khóa tài khoản (Khi khóa sẽ lập tức thu hồi mọi token và ép đăng xuất).

## 2. Quản lý Cơ sở vật chất (Facility & Court) - *Dành cho Court Owner*
- **FacilityController**:
  - `GET /api/v1/facilities`: Lấy danh sách khu sân (có lọc theo tên, địa chỉ, vị trí, danh mục, tiện ích).
  - `GET /api/v1/facilities/my-facilities`: (Owner) Lấy danh sách các cơ sở thể thao thuộc sở hữu của tôi.
  - `GET /api/v1/facilities/{id}`: Xem chi tiết khu sân.
  - `POST /api/v1/facilities`: Đăng ký khu sân mới.
  - `PUT /api/v1/facilities/{id}`: Cập nhật thông tin khu sân.
  - `GET /api/v1/facilities/{facilityId}/bookings`: (Owner) Xem danh sách các đơn đặt sân tại cơ sở (lọc theo ngày, trạng thái).
- **CourtController**:
  - `POST /api/v1/courts`: Thêm một sân lẻ (Court) vào khu sân (Facility).
- **MasterDataController**:
  - Lấy danh sách tiện ích (Amenities), Môn thể thao (Sport Categories).

## 3. Đặt sân & Thanh toán (Booking Flow)
- **CourtSlotController**:
  - `GET /api/v1/courtslots`: Lấy danh sách các khung giờ trống của một sân trong ngày.
  - `POST /api/v1/courtslots/generate`: (Chủ sân) Tự động sinh ra các khung giờ trống dựa vào giờ mở/đóng cửa.
- **BookingController**:
  - `POST /api/v1/bookings`: Tạo đơn đặt sân. 
  - `POST /api/v1/bookings/{id}/cancel`: Hủy đặt sân.
- **PaymentController**:
  - `POST /api/v1/payments/webhook`: Nhận IPN (Webhook) từ cổng thanh toán (VNPay/Momo) để cập nhật trạng thái đơn hàng.

**🔄 Luồng hoạt động (Booking & Split Payment Workflow):**
1. Host (Người đặt) tìm sân trống qua `CourtSlotController`.
2. Host tiến hành Booking, hệ thống giữ chỗ (Pending).
3. Host thanh toán 100% tiền cọc (Chuyển khoản / Cổng thanh toán).
4. Hệ thống nhận Webhook, đổi trạng thái Booking thành `Confirmed`.
5. Bạn bè của Host sẽ dùng Ví nội bộ (Internal Wallet) để trả lại tiền chia sẻ (Split Payment) trực tiếp cho Host.

---

## 4. Ghép kèo & Tìm đối (Social & LFG)
- **SocialController**:
  - `GET /api/v1/social/posts`: Lấy bảng tin cộng đồng (Feed).
  - `POST /api/v1/social/posts`: Đăng bài tìm đối / giao lưu.
  - `POST /api/v1/social/lfg`: Đăng thẻ LFG (Looking For Group) có thu phí.

**🔄 Luồng hoạt động LFG (Ký quỹ bằng Ví):**
1. Chủ LFG tạo kèo (Cần 3 slot, mỗi slot 50k).
2. Người chơi claim (nhận) slot -> Hệ thống trừ 50k từ Ví của họ và đưa vào `FrozenBalance` (Tiền đóng băng).
3. Nếu kèo đủ người -> Tiền đóng băng chuyển sang Ví của Chủ LFG. Nếu kèo thất bại / bị hủy -> Tiền đóng băng tự động hoàn trả về Ví người chơi.

---

## 5. Tổ chức Giải đấu (Tournament), Đội thi đấu (Team) & Trận đấu (Match)
- **TeamController**:
  - `POST /api/v1/teams`: Tạo đội thi đấu mới (người trong `memberAccountIds` / `memberPhones` nhận lời mời, không bị thêm thẳng).
  - `GET /api/v1/teams?keyword=`: Tìm kiếm đội theo tên đội / tên đội trưởng (phân trang).
  - `GET /api/v1/teams/my-teams`: Lấy danh sách các đội của tôi (làm đội trưởng hoặc thành viên).
  - `GET /api/v1/teams/{id}`: Xem chi tiết đội và danh sách thành viên. `phone` của thành viên chỉ hiện với người trong đội (đội trưởng / thành viên) và Admin; người khác hoặc chưa đăng nhập nhận `null`.
  - `PUT /api/v1/teams/{id}`: (Đội trưởng) Sửa tên, mô tả, logo.
  - `DELETE /api/v1/teams/{id}`: (Đội trưởng) Giải tán đội — bị chặn nếu đội đang tham gia giải chưa kết thúc.
  - `POST /api/v1/teams/{id}/logo`: (Đội trưởng) Upload logo (multipart, field `file`).
  - `PUT /api/v1/teams/{id}/captain`: (Đội trưởng) Chuyển quyền đội trưởng cho thành viên khác.
  - `GET /api/v1/teams/{id}/members`: Lấy danh sách thành viên trong đội. `phone` của thành viên chỉ hiện với người trong đội (đội trưởng / thành viên) và Admin; người khác hoặc chưa đăng nhập nhận `null`.
  - `DELETE /api/v1/teams/{id}/members/{accountId}`: (Đội trưởng) Xóa thành viên khỏi đội.
  - `POST /api/v1/teams/{id}/leave`: Thành viên rời đội.
  - `GET /api/v1/teams/{id}/tournaments`: Lịch sử giải đấu của đội.
  - `POST /api/v1/teams/{id}/invitations`: (Đội trưởng) Mời thành viên qua accountId hoặc phone (hết hạn sau 7 ngày).
  - `GET /api/v1/teams/{id}/invitations`: (Đội trưởng) Xem lời mời đội đã gửi.
  - `GET /api/v1/teams/invitations/me`: Lời mời tôi nhận được.
  - `POST /api/v1/teams/invitations/{invitationId}/accept` | `/decline`: Chấp nhận / từ chối lời mời.
  - `DELETE /api/v1/teams/invitations/{invitationId}`: (Đội trưởng) Hủy lời mời đang chờ.
- **TournamentController**:
  - `POST /api/v1/tournaments`: (Owner) Tạo giải đấu mẹ kèm các bảng con & cơ cấu giải thưởng.
  - `GET /api/v1/tournaments/my-tournaments`: (Owner) Danh sách các giải do cơ sở tôi tổ chức.
  - `POST /api/v1/tournaments/{id}/execute-random-pairing`: (Owner) Bốc thăm ghép đôi ngẫu nhiên.
  - `POST /api/v1/tournaments/{id}/generate-bracket`: (Owner) Chốt danh sách, sinh nhánh Knockout, chuyển giải sang `IN_PROGRESS`.
  - `POST /api/v1/tournaments/{id}/participants`: (Owner) Thêm VĐV hoặc Đội vào giải thủ công.
  - `DELETE /api/v1/tournaments/{id}/participants/{participantId}`: (Owner) Xóa VĐV/Đội khỏi giải khi còn `OPEN`.
  - `POST /api/v1/tournaments/{id}/check-in`: (Owner) Điểm danh VĐV tại bàn giải qua mã QR hoặc `participantId`.
  - `GET /api/v1/tournaments`: Xem danh sách giải đấu công khai (lọc `facilityId`, `categoryId`, `status`).
  - `GET /api/v1/facilities/{facilityId}/tournaments`: Xem các giải đấu tại cụm sân cụ thể.
  - `GET /api/v1/tournaments/{id}`: Xem chi tiết giải, luật môn, bảng con, giải thưởng, chỗ trống còn lại.
  - `GET /api/v1/tournaments/{id}/participants`: Xem danh sách VĐV đã đăng ký, thanh toán, trạng thái điểm danh. `phone` chỉ trả về cho chủ sân của giải / Admin / chính VĐV đó và đồng đội; `qrCode` chỉ trả về cho chủ sân của giải / Admin / chính VĐV đó (người khác nhận `null`).
  - `POST /api/v1/tournaments/{id}/join`: Đăng ký tham gia (đấu đơn hoặc đấu đội kèm `teamId`), trừ tiền ví `FrozenBalance`, tự động đồng bộ vé cho từng thành viên. Nhiều người đăng ký cùng lúc được xếp hàng, không bao giờ vượt `maxParticipants` hay đăng ký trùng.
  - `GET /api/v1/tournaments/{id}/qr-ticket`: Lấy mã QR vé tham dự của VĐV.
  - `POST /api/v1/tournaments/{id}/cancel`: Hủy đăng ký rút lui và hoàn lệ phí về ví (khi giải còn `OPEN`).
  - `GET /api/v1/tournaments/my-registrations`: Lịch sử các giải tôi / đội tôi đã đăng ký.
  - `GET /api/v1/tournaments/{id}/bracket`: Xem sơ đồ nhánh đấu trực tiếp Knockout.
- **MatchController**:
  - `GET /api/v1/matches/{matchId}`: Xem chi tiết trận đấu (đối thủ, tỉ số, sân đấu). `participant1Phone` / `participant2Phone` chỉ trả về cho chủ sân của giải / Admin / 2 người thi đấu.
  - `PUT /api/v1/matches/{matchId}/score`: (Owner) Nhập điểm trận đấu, thẩm định luật môn thể thao (Cầu lông max 30 theo BWF, bóng rổ, bóng đá,...), tự động tiến đội thắng lên vòng sau và tự động giải ngân giải thưởng khi xong trận Chung kết.
  - `PUT /api/v1/matches/{matchId}/assign-court`: (Owner) Phân sân thi đấu (`courtSlotId`) cho trận đấu.

---

## 6. Check-In bằng QR Code & Fair Play
- **CheckInController**:
  - `POST /api/v1/checkin/scan?facilityId={facilityId}&qrCode={qrCode}`: (`Owner`) Quét mã QR tại sân.
- **Fair Play (Nằm chung CheckIn / Social)**: Đánh giá thái độ người chơi.

**🔄 Luồng hoạt động Check-In:**
1. Khi đơn đặt sân / kèo LFG / đăng ký giải thành công, hệ thống sinh ra một QR Code (Polymorphic QR). Người chơi lấy vé qua API `qr-ticket`.
2. Tới sân, Chủ sân chọn cơ sở của mình rồi dùng app quét QR.
3. Hệ thống kiểm tra:
   - Người quét phải là **chủ của cơ sở** `facilityId`, nếu không trả **403** `"Bạn không phải chủ của cơ sở này nên không thể check-in tại đây."`.
   - Vé phải thuộc đúng cơ sở đó (vé đặt sân / kèo của sân khác, vé giải của cơ sở khác trả **400**).
   - Vé đặt sân và vé kèo LFG chỉ check-in được **từ 1 tiếng trước giờ chơi cho tới khi hết ca**. Quét sớm trả **400** `"Chưa tới giờ check-in. Chỉ được check-in từ HH:mm dd/MM/yyyy (trước giờ chơi 60 phút)."`; quét sau khi hết ca trả **400** `"Ca chơi đã kết thúc, không thể check-in."`.
   - Vé đã quét rồi trả **400** (không check-in 2 lần).
4. Hợp lệ thì ghi nhận `IsCheckedIn = true` và ghi `CheckInLog`. Với kèo LFG, check-in là lúc tiền tạm giữ của người tham gia được chuyển cho chủ kèo.
5. **Lưu ý:** User chỉ được phép đánh giá (Review/Fair Play) những người có cùng trạng thái `IsCheckedIn = true` trong trận đó để chống spam.

---

## 7. Trợ lý Ảo (AI Assistant)
- **AiAssistantController**:
  - `POST /api/v1/ai/chat`: Chat với trợ lý ảo (Hỏi luật chơi, tư vấn sân bãi). Lịch sử chat được lưu trong `AiChatSessions` và `AiPromptLogs`.

---

## 8. Development Tools (Môi trường Dev)
- **SeederController**:
  - `POST /api/v1/seeder/run`: Tạo dữ liệu ảo 29 bảng.
  - Chỉ tài khoản **Admin** gọi được (gửi token Admin), và chỉ chạy khi server ở môi trường **Development** (Production trả 404). Không còn dùng `?secret=`. API này được ẩn khỏi Swagger.

### Cấu hình bí mật (Secrets)
`appsettings.json` **không chứa** chuỗi kết nối DB và JWT key. Server đọc từ:
- **Máy dev:** file `SEP490_SPORTNEXUS_BE/appsettings.Local.json` (đã gitignore, xin file này từ nhóm qua kênh riêng):
  ```json
  {
    "ConnectionStrings": { "DefaultConnection": "Host=...;Port=5432;Database=...;Username=...;Password=...;SSL Mode=Require" },
    "Jwt": { "Key": "chuỗi ngẫu nhiên tối thiểu 32 ký tự" }
  }
  ```
- **Render / server:** biến môi trường `ConnectionStrings__DefaultConnection`, `Jwt__Key` và PayOS: `PayOS__ClientId`, `PayOS__ApiKey`, `PayOS__ChecksumKey`, `PayOS__ReturnUrl`, `PayOS__CancelUrl` (trang FE sau khi thanh toán / hủy), `PayOS__MobileReturnUrl`, `PayOS__MobileCancelUrl` (deep link app, vd `sportnexus://wallet/deposit-success` / `sportnexus://wallet/deposit-cancel`; thiếu thì dùng link web). Webhook PayOS trỏ về `/api/v1/payments/payos/webhook`. Hệ thống chỉ nạp tiền thật, không có nạp giả lập.
- Thiếu một trong hai giá trị trên thì server dừng ngay khi khởi động kèm thông báo thiếu cấu hình nào.

---
*Tài liệu này được tạo tự động để hỗ trợ team Frontend và Giám khảo hiểu luồng đi của dữ liệu trong đồ án SEP490.*

---

## 9. DANH SÁCH TOÀN BỘ API CHI TIẾT (FULL ENDPOINTS)

Dưới đây là danh sách toàn bộ các API đã được code trong Backend:

### 👤 AccountController
- **GET** `/api/accounts` : Danh sách tất cả tài khoản
- **GET** `/api/accounts/{id:guid}` : Chi tiết tài khoản theo ID
- **GET** `/api/accounts/lookup?phone={phone}` : Tra cứu người dùng bằng SĐT (Công khai / không bắt buộc đăng nhập, ẩn số `PhoneMasked`, trả về Id, Họ tên, Avatar để mời đặt sân/chia tiền)
- **GET** `/api/accounts/admin/by-phone?phone={phone}` : (Yêu cầu quyền Admin) Tra cứu đầy đủ thông tin tài khoản bằng SĐT (trả về JSON thông báo nếu chưa đăng nhập hoặc không có quyền)
- **POST** `/api/accounts` : Tạo tài khoản
- **PUT** `/api/accounts/{id:guid}` : Cập nhật tài khoản
- **DELETE** `/api/accounts/{id:guid}` : Xóa tài khoản

### 🤖 AiAssistantController
- **POST** `/api/v1/ai/sessions` : Tạo phiên chat mới
- **GET** `/api/v1/ai/sessions` : Lấy lịch sử chat
- **GET** `/api/v1/ai/sessions/{id}/messages` : Lấy tin nhắn trong 1 phiên
- **POST** `/api/v1/ai/sessions/{id}/chat` : Chat với AI

### 🔐 AuthController
- **POST** `/api/auth/register` : Đăng ký User
- **POST** `/api/auth/register-admin` : Đăng ký Admin
- **POST** `/api/auth/login` : Đăng nhập (Trả về JWT). Giới hạn 10 lần / phút / IP, vượt trả 429

### 💳 PaymentController & NotificationController (Xử lý giao dịch & Thông báo)
- **POST** `/api/v1/payments/webhook` : Nhận Webhook từ cổng thanh toán
- **GET** `/api/v1/notifications` : Lấy danh sách thông báo
- **PUT** `/api/v1/notifications/{id}/read` : Đánh dấu đã đọc

### 📅 BookingController
- **POST** `/api/v1/bookings` : Tạo đơn đặt sân
- **POST** `/api/v1/bookings/{bookingId}/join` : Tham gia vào đơn đặt sân (Split Payment)
- **GET** `/api/v1/bookings/{bookingId}/qr-ticket` : Lấy vé QR Code
- **GET** `/api/v1/bookings/my-bookings` : Lịch sử đặt sân của tôi (đơn mình đặt + đơn được mời). Query tùy chọn `?status=PAID|PENDING|CHECKED_IN|CANCELLED`
- **GET** `/api/v1/bookings/{bookingId}` : Chi tiết đơn đặt sân (sân, giờ, danh sách người tham gia và trạng thái PAID/PENDING, thông tin hủy nếu có)
- **GET** `/api/v1/bookings/cancellation-reasons` : Lấy danh sách 5 lý do hủy sân có sẵn + tùy chọn Khác
- **POST** `/api/v1/bookings/{bookingId}/cancel` : Hủy đơn đặt sân (Hủy trước 24h hoàn 100%, dưới 24h không hoàn tiền)

### 💰 WalletController (Ví tiền)
- **GET** `/api/v1/wallet` : Xem số dư ví của tôi (`balance`, `frozenBalance`, `availableBalance`)
- **POST** `/api/v1/wallet/deposit` : Nạp tiền thật vào ví qua PayOS (từ 10.000đ đến 50.000.000đ, số nguyên). Body: `{ "amount": 200000, "platform": "web" }` (`platform` không bắt buộc: `web` mặc định | `mobile` → PayOS quay về deep link app; giá trị khác trả 400). Trả 201 kèm `orderCode`, `checkoutUrl`, `qrCode`; tiền vào ví khi PayOS gọi webhook, FE hỏi lại `GET /api/v1/wallet/deposits/{orderCode}`. Chưa cấu hình PayOS trả 503 `"Chức năng nạp tiền tạm thời chưa sẵn sàng"`
  - **Ghi chú FE / mobile:** Web không cần đổi gì (không gửi `platform` vẫn như cũ). App mobile gửi `"platform": "mobile"` và đăng ký deep link `sportnexus://wallet/deposit-success`, `sportnexus://wallet/deposit-cancel`. Mở lại app chưa có nghĩa là đã nạp xong: luôn gọi `GET /api/v1/wallet/deposits/{orderCode}` để lấy trạng thái.
- **GET** `/api/v1/wallet/transactions?page=1&pageSize=20` : Lịch sử giao dịch ví (DEPOSIT / PAYOUT / REFUND...)

### 📸 CheckInController
- **POST** `/api/v1/checkin/scan` : (Owner) Quét mã QR tại sân. Chỉ chủ của cơ sở, vé phải thuộc cơ sở đó, vé đặt sân / kèo chỉ quét từ 1 tiếng trước giờ chơi tới khi hết ca
- **POST** `/api/v1/checkin/fair-play` : Đánh giá người chơi sau trận
- **POST** `/api/v1/checkin/facility` : Đánh giá chất lượng sân

### 🏸 CourtController
- **GET** `/api/v1/facilities/{facilityId}/courts` : Lấy danh sách sân
- **POST** `/api/v1/facilities/{facilityId}/courts` : Thêm sân mới
- **PUT** `/api/v1/facilities/{facilityId}/courts/{courtId}` : Sửa sân
- **DELETE** `/api/v1/facilities/{facilityId}/courts/{courtId}` : Xóa sân

### 🕒 CourtSlotController
- **GET** `/api/v1/courts/{courtId}/slots` : Xem giờ trống
- **POST** `/api/v1/courts/{courtId}/slots/generate` : (Owner) Tự động sinh giờ trống
- **PUT** `/api/v1/courts/api/v1/slots/{slotId}/status` : Đổi trạng thái giờ (Bảo trì/Khóa)

### 🏢 FacilityController
- **GET** `/api/v1/facilities` : Tìm kiếm khu thể thao
- **GET** `/api/v1/facilities/my-facilities` : (Owner) Xem danh sách cơ sở của tôi
- **GET** `/api/v1/facilities/{id}` : Xem chi tiết khu thể thao
- **POST** `/api/v1/facilities` : Đăng ký khu sân mới
- **PUT** `/api/v1/facilities/{id}` : Cập nhật thông tin
- **GET** `/api/v1/facilities/{facilityId}/bookings` : (Owner) Xem danh sách khách đặt sân tại cơ sở (hỗ trợ lọc theo `date`, `status`)

### 📚 MasterDataController
- **GET** `/api/v1/master-data/sports` : Danh sách môn thể thao
- **GET** `/api/v1/master-data/amenities` : Danh sách tiện ích (Wifi, Trà đá...)

### 🛠️ SeederController
- **POST** `/api/v1/seeder/run` : Sinh dữ liệu ảo (Chỉ Admin, chỉ môi trường Development)

### 🤝 SocialController (Mạng xã hội & LFG)
- **POST** `/api/v1/lfgs` : Tạo thẻ Tìm nhóm (LFG)
- **POST** `/api/v1/lfgs/{cardId}/claim` : Nhận slot vào nhóm
- **POST** `/api/v1/lfgs/posts` : Đăng bài feed
- **POST** `/api/v1/lfgs/posts/{postId}/comments` : Bình luận

### 🏆 TournamentController
- **POST** `/api/v1/tournaments` : Tạo giải đấu
- **GET** `/api/v1/tournaments` : Xem danh sách giải
- **GET** `/api/v1/tournaments/{id}/bracket` : Xem sơ đồ nhánh đấu (Tree)
- **POST** `/api/v1/tournaments/{id}/join` : Đăng ký thi đấu
- **POST** `/api/v1/tournaments/{id}/execute-random-pairing` : Random ghép đội (Đánh đôi)
- **POST** `/api/v1/tournaments/{id}/generate-bracket` : Chốt sổ & Sinh nhánh đấu
- **PUT** `/api/v1/tournaments/{matchId}/score` : Cập nhật tỉ số trận đấu

