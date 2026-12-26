# SportNexus Backend – Tài liệu tổng quan hệ thống

Tài liệu cho người mới vào dự án: hệ thống làm gì, mỗi tính năng chạy ra sao, tiền đi đâu, và các trường hợp phụ
(khách không tới, hủy sát giờ, kèo không đủ người, khiếu nại sau khi chơi...).

- Cấu trúc database, quan hệ giữa các bảng và tính năng nào dùng bảng nào: xem [DATABASE.md](DATABASE.md)
- Sơ đồ ERD chi tiết từng cột: [ERD.md](ERD.md), [ERD-conceptual.md](ERD-conceptual.md)
- Danh sách API: [../API_DOCUMENTATION.md](../API_DOCUMENTATION.md), luật validate: [../VALIDATION_RULES.md](../VALIDATION_RULES.md)

> Mọi con số (24 giờ, 48 giờ, 5%, 15 phút...) bên dưới lấy từ code tại thời điểm viết. Khi sửa luật, sửa luôn tài liệu này.

---

## Mục lục

1. [SportNexus là gì](#1-sportnexus-là-gì)
2. [Kiến trúc và quy ước code](#2-kiến-trúc-và-quy-ước-code)
3. [Các job chạy nền](#3-các-job-chạy-nền)
4. [Ví và dòng tiền (đọc trước khi đọc các tính năng)](#4-ví-và-dòng-tiền)
5. [Tài khoản và xác thực](#5-tài-khoản-và-xác-thực)
6. [Cơ sở, sân con, ca sân](#6-cơ-sở-sân-con-ca-sân)
7. [Đặt sân (Booking)](#7-đặt-sân-booking)
8. [Check-in / check-out](#8-check-in--check-out)
9. [Ghép kèo LFG](#9-ghép-kèo-lfg)
10. [Điểm Fair Play](#10-điểm-fair-play)
11. [Đội (Team)](#11-đội-team)
12. [Giải đấu (Tournament)](#12-giải-đấu-tournament)
13. [Khiếu nại / báo cáo](#13-khiếu-nại--báo-cáo)
14. [Đánh giá cơ sở](#14-đánh-giá-cơ-sở)
15. [Cộng đồng](#15-cộng-đồng)
16. [Thông báo](#16-thông-báo)
17. [Nạp tiền, rút tiền, gói đẩy tin](#17-nạp-tiền-rút-tiền-gói-đẩy-tin)
18. [Trợ lý AI](#18-trợ-lý-ai)
19. [Admin](#19-admin)
20. [Cấu hình quan trọng](#20-cấu-hình-quan-trọng)
21. [Lưu ý và giới hạn đã biết](#21-lưu-ý-và-giới-hạn-đã-biết)
22. [Bổ sung sau Review 2](#22-bổ-sung-sau-review-2)

---

## 1. SportNexus là gì

Nền tảng đặt sân thể thao, ghép kèo và tổ chức giải đấu. Có 3 vai trò (bảng `Roles`, id cố định trong `RoleIds.cs`):

| Vai trò | Làm gì |
|---|---|
| **Player** (người chơi) | Tìm sân, đặt sân (một mình hoặc chia tiền với bạn), ghép kèo LFG, lập đội, đăng ký giải, đánh giá sân, đánh giá Fair Play người chơi cùng, đăng bài cộng đồng, khiếu nại, chat với trợ lý AI |
| **Owner** (chủ sân) | Xác minh danh tính (eKYC), tạo cơ sở và sân con, sinh ca sân và đặt giá, quét QR check-in, tạo đơn khách vãng lai, hủy đơn, tổ chức giải đấu, trả lời đánh giá / khiếu nại, rút tiền, mua gói đẩy tin |
| **Admin** | Duyệt chủ sân và cơ sở, khóa cơ sở / đội / giải / tài khoản, phân xử khiếu nại, điều chỉnh ví và điểm Fair Play, xử lý rút tiền, gửi thông báo hệ thống, cấu hình (phí nền tảng, ngưỡng Fair Play, môn thể thao, tiện ích, gói đẩy tin) |

Một tài khoản chỉ có một vai trò. Player muốn làm chủ sân thì Admin đổi vai trò, sau đó gửi hồ sơ eKYC.

---

## 2. Kiến trúc và quy ước code

### 2.1 Cấu trúc solution

```
SEP490_SPORTNEXUS_BE/            Web API (.NET 10): Controllers, BackgroundJobs, Hubs (SignalR), Program.cs
SEP490_SPORTNEXUS.Services/      Nghiệp vụ: Implementations (*Service), Helpers (luật dùng chung), Request/ResponseModel
SEP490_SPORTNEXUS.Repositories/  EF Core: Entities, Enums, ApplicationDbContext, Migrations, Repository, AuditInterceptor
SEP490_SPORTNEXUS.Tests/         Unit test tầng service
docs/                            Tài liệu
```

Luồng một request: `Controller` → `I*Service` → `ApplicationDbContext` (đôi khi qua `*Repository` cho các truy vấn có khóa dòng).

### 2.2 Công nghệ và dịch vụ ngoài

| Thành phần | Dùng cho |
|---|---|
| PostgreSQL + EF Core (Npgsql) + PostGIS (NetTopologySuite) | Database; `Facility.Location` là kiểu `Point` để tìm sân gần |
| JWT (access + refresh token theo phiên) | Xác thực, phân quyền theo role |
| SignalR (`/hubs/notifications`) + Firebase Cloud Messaging | Thông báo realtime và push |
| Firebase Phone Auth | Xác thực số điện thoại khi đăng ký |
| Google / Facebook | Đăng nhập mạng xã hội |
| PayOS (VietQR) | Nạp tiền thật vào ví, webhook `POST /api/v1/payments/payos/webhook` |
| Cloudinary | Lưu ảnh (avatar, logo đội, ảnh cơ sở, giấy tờ eKYC) |
| Gemini | Trợ lý AI hiểu câu hỏi tiếng Việt |
| SMTP | Gửi email |

### 2.3 Quy ước quan trọng

- **Response chuẩn**: mọi service trả `ApiResponse<T> { StatusCode, Message, Data }`. Message là tiếng Việt, hiển thị thẳng cho người dùng.
- **Giờ**: DB lưu UTC (`timestamptz`). Ngày/giờ người dùng nhập là giờ Việt Nam (UTC+7). Mọi quy đổi đi qua `Helpers/VietnamTime.cs`. Khi trả về FE, giờ được đổi sang +07:00.
- **Xóa mềm**: hầu hết bảng kế thừa `Entity<T>` có cột `IsDeleted`. Không xóa cứng lịch sử đặt sân / giao dịch. Cơ sở, sân con, ca sân, tài khoản, đội, giải đều xóa mềm.
- **Enum lưu dạng chuỗi** (`HasConversion<string>()`): `BookingStatus`, `CourtSlotStatus`, `PaymentStatus`, `TransactionType`, `LfgCardStatus`... Một số trạng thái khác là chuỗi tự do (`Facility.Status`, `WithdrawalRequest.Status`, `Transaction.Status`).
- **Chống đua (race condition)**: các luồng tiền / giữ chỗ chạy trong transaction và khóa dòng bằng `SELECT ... FOR UPDATE` (ca sân, đơn, kèo, ví). Khi khóa nhiều dòng thì khóa theo thứ tự cố định (sắp xếp theo Guid) để tránh deadlock.
- **Thông báo là phụ**: lỗi gửi thông báo được log và bỏ qua, không làm hỏng nghiệp vụ chính. Thông báo luôn gửi **sau** khi commit.
- **Audit**: `AuditInterceptor` tự ghi mọi thay đổi (Added / Modified / Deleted) vào bảng `AuditLogs` (trừ chính `AuditLogs`, `NotificationLogs`, `PaymentGatewayLogs`).
- **Luật dùng chung** nằm trong `SEP490_SPORTNEXUS.Services/Helpers/`:

| File | Nội dung |
|---|---|
| `AccountRules` | Định dạng username / SĐT / email / mật khẩu, kiểm tra trùng, xóa mềm tài khoản |
| `FacilityRules` | Cơ sở nào hiện công khai, sân con nào nhận đặt |
| `LfgRules` | Mốc 48 giờ (chốt kèo) và 24 giờ (hủy sát giờ) |
| `FairPlayRules` | Thang điểm, mức cộng / trừ, ngưỡng tối thiểu |
| `PlatformSettings` | % phí nền tảng |
| `QrTokens` | Sinh và kiểm tra mã QR tĩnh / động |
| `SlotHoldRules` | Ca `Reserved` có thật sự đang bị giải đấu giữ không |
| `SportScoringRules` | Luật tính điểm từng môn khi nhập tỉ số giải |
| `SportTeamFormats` | Số người mỗi đội theo môn (bóng đá 5/7/11, bóng rổ 3/5/7) |
| `WalletTransactionDisplay` | Mô tả dễ đọc và ảnh hưởng tới số dư của từng loại giao dịch |

---

## 3. Các job chạy nền

Đăng ký trong `Program.cs`, code ở `SEP490_SPORTNEXUS_BE/BackgroundJobs/`. Mỗi job có cờ bật/tắt và chu kỳ trong `appsettings`.

| Job | Chu kỳ mặc định | Làm gì |
|---|---|---|
| `BookingSettlementWorker` | 5 phút | (1) Hủy đơn chia tiền quá hạn 30 phút chưa đủ tiền. (2) Hủy kèo LFG chưa đủ người khi còn ≤ 2 ngày, hủy luôn đơn sân, hoàn 100%. (3) Hết giờ ca + hạn khiếu nại 24 giờ (`Wallet:BookingSettlementHoldHours`), đơn không có khiếu nại đang mở: chuyển tiền đang giữ của đơn sang ví chủ sân, đánh dấu `IsNoShow` nếu không ai check-in. (4) Hết giờ ca: tự check-out các lượt check-in còn mở. |
| `LfgEscrowReleaseWorker` | 5 phút | Hết giờ ca + 2 giờ: tiền LFG đang giữ (của người không check-in) được tính vào tiền sân của đơn (mục 9.2), trừ khi đang có khiếu nại chưa xử lý. Đóng các yêu cầu hủy kèo hết hạn bỏ phiếu. |
| `TournamentWorker` | 5 phút | Bảng đấu hết hạn đăng ký mà thiếu người: báo Ban tổ chức, quá 24 giờ không quyết thì tự hủy + hoàn lệ phí. Trận quá giờ 15 phút mà chỉ 1 bên check-in: xử thua bên vắng (walkover), trừ 10 Fair Play. Trận đã có kết quả, hết hạn khiếu nại (15 phút) và không còn khiếu nại đang mở: cộng / trừ Elo (`BracketMatch.RatingAppliedAt`). |
| `FairPlayWorker` | 15 phút | Nhắc đánh giá sau trận, phạt vắng mặt kèo LFG, chốt điểm theo đánh giá khi hết hạn 24 giờ, tự hồi điểm dưới 40. |
| `BookingReminderWorker` | 5 phút | Nhắc "sắp tới giờ chơi" trước 120 phút (chủ đơn, bạn đã góp tiền, người trong kèo LFG). |
| `DepositExpiryWorker` | 5 phút | Đánh dấu `EXPIRED` các lệnh nạp PayOS quá hạn (15 phút + 10 phút chờ webhook trễ). |
| `SlotAutoGenerateWorker` | 6 giờ | Tự sinh ca 35 ngày tới cho cơ sở bật `AutoGenerateSlots`. |
| `NotificationBroadcastWorker` | 60 giây | Gửi các đợt thông báo hệ thống đã tới giờ hẹn. |

---

## 4. Ví và dòng tiền

Đây là phần dễ sai nhất, đọc kỹ trước khi sửa bất kỳ luồng nào có tiền.

### 4.1 Ví

Mỗi tài khoản có đúng 1 `Wallet` (tạo khi đăng ký hoặc lần đầu cần dùng):

- `Balance`: tiền khả dụng, tiêu được.
- `FrozenBalance`: tiền **đang tạm giữ** (escrow), vẫn nằm trong ví của chính người trả nhưng không tiêu được.

> Số dư luôn đọc từ `Wallets.Balance` / `FrozenBalance` (cột cũ `Account.WalletBalance` đã bỏ, migration `RemoveAccountWalletBalance`).

Mọi thay đổi số dư phải ghi một dòng `Transactions` (`Type` + `Status` + `ReferenceId` trỏ tới đơn / kèo / giải / yêu cầu rút). Bảng đầy đủ các cặp `Type/Status` xem [DATABASE.md](DATABASE.md#transactions-sổ-giao-dịch).

| Type | Ý nghĩa với Balance |
|---|---|
| `DEPOSIT` | + tiền vào (nạp tiền, chủ sân nhận tiền đơn, chủ kèo nhận tiền) |
| `FREEZE` | Balance → FrozenBalance (tạm giữ) |
| `RELEASE` | FrozenBalance ra khỏi ví (chuyển cho người khác); Balance không đổi |
| `REFUND` | + tiền hoàn (từ FrozenBalance về Balance, hoặc từ người khác) |
| `PAYOUT` | − tiền ra (mua gói, Admin trừ tiền, chủ sân bị trừ lại khi hoàn tiền). Ngoại lệ: `PAYOUT` với status `PRIZE_*` là tiền thưởng **vào** ví |

### 4.2 Mô hình tạm giữ (escrow)

Tiền không chuyển thẳng cho chủ sân lúc đặt. Nó bị giữ trong `FrozenBalance` của người trả cho tới khi chơi xong:

```mermaid
flowchart LR
    A[Balance người trả] -- "đặt sân / vào kèo / đăng ký giải<br/>FREEZE" --> B[FrozenBalance người trả]
    B -- "hủy hợp lệ<br/>REFUND" --> A
    B -- "hết giờ ca / check-in / giải kết thúc<br/>RELEASE" --> C[Balance người nhận<br/>chủ sân / chủ kèo]
    C -. "khiếu nại được hoàn sau khi đã nhận<br/>PAYOUT BOOKING_CLAWBACK" .-> A
```

| Loại tiền | Ai trả | Ai nhận | Nhận khi nào |
|---|---|---|---|
| Tiền đặt sân | Người đặt (+ bạn góp tiền, + người nhận suất kèo LFG) | Chủ sân (sau khi trừ phí nền tảng) | Hết giờ ca + 24 giờ hạn khiếu nại, đơn không có khiếu nại mở (`BookingSettlementWorker`) |
| Phí hủy đơn (hủy < 24 giờ) | Người đặt | Chủ sân | Ngay lúc hủy |
| Tiền suất kèo LFG | Người nhận suất | **Không chuyển cho chủ kèo**: lúc check-in / hết giờ ca + 2 giờ thành phần góp tiền sân của chính người đó, chủ kèo được hoàn phần tương ứng | Chủ sân nhận cùng tiền đơn sân |
| Lệ phí giải | Người đăng ký | Ban tổ chức (`Tournament.OrganizerId`), trừ phí nền tảng cùng % đặt sân | Khi bảng đấu kết thúc |
| Quỹ thưởng giải | Không còn: giải thưởng chỉ để hiển thị, Ban tổ chức trao ngoài hệ thống. Giải tạo trước thay đổi này vẫn trả thưởng từ quỹ đã giữ | — | — |
| Tiền mua gói đẩy tin | Chủ sân | Nền tảng | Ngay lúc mua |

### 4.3 Phí nền tảng

`Booking.PlatformFee = round((PaidAmount − RefundedAmount) × % phí)`. % phí đọc theo thứ tự: bảng `SystemSettings` key `BookingFeePercent` (Admin chỉnh) → config `Wallet:BookingFeePercent` → mặc định **5%**. Chủ sân nhận `OwnerEarning = gross − fee`. Chỉ áp dụng cho tiền đặt sân.

Mọi tính toán tiền đặt sân nằm trong `BookingPayoutHelper` (`HoldAsync`, `RefundAsync`, `SettleAsync`). Luôn gọi qua helper này, không tự cộng / trừ ví.

### 4.4 Đối soát

`WalletReconciliationService` (chỉ đọc, Admin gọi) kiểm tra: `Balance` = tổng ảnh hưởng của mọi giao dịch; `FrozenBalance` = tổng các khoản đang giữ thật; không ví nào âm (trừ ví chủ sân / chủ kèo từng bị trừ lại tiền do hoàn tiền: được phép âm, có cảnh báo).

---

## 5. Tài khoản và xác thực

Code: `AuthService.cs`, `AuthService.Social.cs`, `AccountService.cs`, `UserProfileService.cs`.

**Đăng ký** (Player): username / SĐT / email / họ tên / mật khẩu (luật trong `AccountRules`) → kiểm tra trùng → xác thực SĐT bằng Firebase ID token (hoặc OTP cũ khi bật cờ dev) → tạo `Account` + `Wallet` + (tùy chọn) môn yêu thích và trình độ (`UserSportProfiles`). Điểm Fair Play khởi đầu 100.

**Đăng nhập** bằng username, email hoặc SĐT. Mỗi lần đăng nhập là một phiên (`RefreshTokens.SessionId`). Access token ngắn hạn, client gọi refresh khi gặp 401; refresh token xoay vòng (cấp mới thì thu hồi cũ). Đăng xuất một máy hoặc mọi máy.

**Mật khẩu** băm bằng PBKDF2 (HMAC-SHA512, 100.000 vòng, salt ngẫu nhiên; `Helpers/PasswordHashing.cs`). Mật khẩu cũ băm SHA-256 không salt vẫn đăng nhập được và được băm lại bằng PBKDF2 ngay lần đăng nhập đúng đầu tiên.

**Đăng nhập Google / Facebook**: backend xác minh token với nhà cung cấp → tìm theo `GoogleId`/`FacebookId` → rồi theo email (chỉ tự liên kết nếu tài khoản có sẵn đã xác thực email, chống chiếm tài khoản) → chưa có thì trả hồ sơ để FE hỏi, gọi lại với `confirmCreate = true` mới tạo. Tài khoản mạng xã hội chưa có SĐT / mật khẩu thì bổ sung sau.

**Quên mật khẩu**: OTP (`OtpVerifications`, type `FORGOT_PASSWORD`) → verification token 15 phút → đặt mật khẩu mới → thu hồi mọi refresh token. OTP cách nhau tối thiểu 60 giây. Câu trả lời luôn giống nhau dù tài khoản có tồn tại hay không (chống dò tài khoản).

**Khóa / xóa tài khoản**: khóa (`IsActive = false`) hoặc xóa mềm (`IsDeleted`) đều đặt `TokenRevokedAt` để mọi access token cũ hết hiệu lực, thu hồi refresh token, xóa device token. Xóa mềm nhả SĐT / email để đăng ký lại được và gỡ liên kết Google / Facebook. Lịch sử đặt sân / giao dịch giữ nguyên.

**Admin không sửa được thông tin riêng tư** (tên, SĐT, email, mật khẩu, avatar) của người dùng; chỉ đổi vai trò, điểm Fair Play, trạng thái hoạt động.

**eKYC chủ sân** (`OwnerVerifications`): chủ sân gửi CCCD 2 mặt + ảnh selfie (+ giấy phép kinh doanh) → `PENDING` → Admin `APPROVED` / `REJECTED` (có lý do, gửi lại được). Phải `APPROVED` mới tạo được cơ sở (tắt bằng `Owner:RequireVerification = false`).

- **Lịch sử thay đổi** (`AuditLogs`, `Helpers/AuditTrail`): đổi avatar (`UPDATE_AVATAR`), sửa hồ sơ họ tên / username / bio (`UPDATE_PROFILE`), đổi số điện thoại (`CHANGE_PHONE`), đổi logo đội (`UPDATE_TEAM_LOGO`) đều ghi giá trị cũ → mới. Ảnh trên Cloudinary bị ghi đè theo id nên link cũ trong log có thể không còn mở được.

---

## 6. Cơ sở, sân con, ca sân

Code: `FacilityService.cs`, `AdminFacilityService.cs`, `CourtService.cs`, `CourtSlotService.cs`.

### 6.1 Mô hình

```
Facility (cơ sở / cụm sân, của 1 chủ sân)
  └── Court (sân con, thuộc 1 môn SportCategory, có DefaultPrice)
        └── CourtSlot (ca sân: StartTime, EndTime, Price, Status)  ← thứ được đặt
```

### 6.2 Vòng đời cơ sở

```mermaid
stateDiagram-v2
    [*] --> PENDING: Chủ sân tạo
    PENDING --> APPROVED: Admin duyệt
    PENDING --> REJECTED: Admin từ chối (lý do)
    REJECTED --> PENDING: Chủ sân sửa thông tin (tự gửi duyệt lại)
    APPROVED --> APPROVED: Admin khóa / mở khóa (IsLocked)
```

Cơ sở **hiện công khai và nhận đặt** chỉ khi: chưa xóa, `Status = ACTIVE`, `ApprovalStatus = APPROVED`, `IsLocked = false` (`FacilityRules.IsPublic`). Sân con nhận đặt khi thêm điều kiện sân con `ACTIVE` (`FacilityRules.IsBookable`).

- **Admin khóa cơ sở**: bắt buộc lý do; tùy chọn hủy + hoàn 100% mọi đơn sắp tới (mỗi đơn một transaction riêng). Cơ sở bị khóa không hiện, không nhận đặt, không tổ chức giải mới.
- **Chủ sân đóng cơ sở** (xóa mềm): bị chặn nếu còn đơn chưa kết thúc hoặc giải chưa kết thúc. Khi đóng: xóa mềm ca tương lai chưa đặt, sân con, cơ sở.
- **Xóa sân con**: bị chặn nếu còn đơn sắp tới, đang được xếp cho trận giải, hoặc nằm trong khung giờ giữ cho giải còn diễn ra.

### 6.3 Ca sân

Trạng thái `CourtSlotStatus`:

| Trạng thái | Nghĩa |
|---|---|
| `Available` | Trống, đặt được |
| `Locking` | Đang giữ chỗ cho đơn chia tiền chưa góp đủ (tối đa 30 phút) |
| `Booked` | Đã có đơn |
| `Maintenance` | Chủ sân / Admin khóa (bảo trì) |
| `Reserved` | Giữ cho giải đấu (trận cụ thể hoặc khung giờ của giải) |

- **Sinh ca thủ công**: chủ sân chọn ngày, giờ (mặc định giờ mở / đóng cửa), thời lượng (mặc định theo môn: `SportCategory.DefaultSlotMinutes`, **1 ca = 120 phút**), giá (giá mỗi ca). Ca 60 phút cũ còn trống được gộp thành ca 120 phút bằng `POST /api/v1/admin/master-data/court-slots/merge-to-sport-length` (chạy 1 lần khi triển khai). Ca trùng ca trống có sẵn thì chỉ cập nhật giá; ca đã đặt / bảo trì giữ nguyên.
- **Tự sinh ca** (`SlotAutoGenerateWorker`, 35 ngày tới): chỉ sinh cho ngày sân con **không còn ca nào chưa xóa** (ngày bị xóa hết ca thì **được sinh lại**; muốn nghỉ cả ngày thì khóa ca). Luôn sinh theo giờ mở cửa của cơ sở + thời lượng ca + bảng giá của sân con + đợt giá đặc biệt (không chép tuần trước). Không bao giờ sửa ca có sẵn. Ngoài job, ca được sinh ngay khi: thêm sân con, Admin duyệt / mở khóa cơ sở, chủ sân bật lại cơ sở / bật tự sinh ca / chuyển sân con về `ACTIVE`.
- **Xóa ca**: xóa 1 ca / xóa hàng loạt trả `willRegenerate` + `regenerateDates` khi có ngày bị xóa hết ca mà job sẽ sinh lại.
- **Ràng buộc DB**: không có 2 ca chưa xóa cùng `(CourtId, StartTime)`.
- Chủ sân có thể đổi giá / khóa / mở hàng loạt ca chưa bắt đầu theo bộ lọc (thứ, khung giờ).
- Khóa / mở / đổi giá / xóa ca (lẻ và hàng loạt), xóa sân con, đóng cơ sở đều khóa dòng ca hoặc ghi có điều kiện trạng thái, nên không ghi đè ca khách vừa đặt.

---

## 7. Đặt sân (Booking)

Code: `BookingService.cs`, `BookingPayoutHelper.cs`, `BookingSettlementService.cs`, `BookingReminderService.cs`.

### 7.1 Luồng chuẩn (đặt một mình)

1. Người chơi chọn 1 ca (hoặc 1 ca + `NumberOfSlots` ca liên tiếp, tối đa 24 ca). Các ca liền nhau cùng sân con được gộp thành **1 ca dài, 1 Booking** (ca đầu kéo dài, các ca sau xóa mềm và đánh dấu `Booked`); ca rời nhau hoặc khác sân là các Booking riêng. Hủy đơn thì ca dài được tách lại đúng các ca ban đầu (`Helpers/BookingSlotRelease.cs`), đơn đã hủy vẫn giữ giờ chơi đầy đủ.
   - Trang thanh toán giữ chỗ tạm 5 phút (`POST /bookings/hold`, gọi lại để gia hạn): tối đa 24 ca mỗi lần, và số dư phải đủ trả phần của người giữ (tính như đặt sân: giảm giá gói định kỳ, voucher, phần của người tạo đơn khi chia tiền), thiếu thì 400 `INSUFFICIENT_BALANCE`.
2. Server khóa các ca (`FOR UPDATE`, theo thứ tự Guid), kiểm tra: ca chưa bắt đầu, `Available`, giá hợp lệ, sân đang nhận đặt.
3. **Giá tính lại từ DB** (`CourtSlot.Price`), bỏ qua giá client gửi.
4. Kiểm tra `Balance` đủ → giữ tiền (`FREEZE BOOKING_HOLD`, participant `HELD`).
5. Tạo `Booking` (`PAID`), `BookingParticipant` cho người đặt (kèm mã QR tĩnh `BK-...`), ca → `Booked`.
6. Thông báo người đặt và chủ sân.
7. Trước giờ chơi 120 phút: nhắc giờ chơi.
8. Tới sân: check-in (mục 8).
9. Hết giờ ca + 24 giờ (hạn khiếu nại; khiếu nại đơn đã chơi phải gửi trong hạn này): tiền giữ → ví chủ sân (trừ phí), `Booking.SettledAt` được đặt. Không có khiếu nại mở mới chốt, nên ví chủ sân không bị trừ lại sau đó.

### 7.2 Trạng thái

```mermaid
stateDiagram-v2
    [*] --> PENDING: Đặt có chia tiền (chờ bạn góp)
    [*] --> PAID: Đặt một mình
    PENDING --> PAID: Mọi người góp đủ / người đặt trả nốt
    PENDING --> CANCELLED: Quá hạn 30 phút / người đặt hủy
    PAID --> CHECKED_IN: Người đầu tiên check-in
    PAID --> CANCELLED: Khách / chủ sân / Admin hủy
    CHECKED_IN --> CANCELLED: Chỉ chủ sân / Admin / khiếu nại được hoàn
```

- `Booking.Status` **không đổi khi hết giờ**. Đơn đã chơi xong vẫn là `PAID` (không ai check-in) hoặc `CHECKED_IN`. Đơn đã chốt tiền nhận biết bằng `SettledAt != null`.
- `BookingParticipant.PaymentStatus`: `PENDING` (chưa góp) → `HELD` (đã góp, đang giữ) → `RELEASED` (đã chuyển chủ sân) hoặc `REFUNDED` (đã hoàn). Đơn vãng lai dùng `PAID`.

### 7.3 Đặt sân chia tiền (split payment)

- Người đặt gửi kèm `ParticipantIds` (bạn bè, tài khoản phải đang hoạt động). Mỗi ca: phần mỗi bạn = `floor(giá / số người)`, phần lẻ người đặt trả.
- Người đặt trả phần mình ngay. Đơn `PENDING`, ca `Locking`, `PaymentDeadline` = 30 phút (không quá giờ bắt đầu).
- Mỗi bạn gọi "góp tiền" → giữ tiền trong ví của bạn đó. Đủ hết → đơn `PAID`, ca `Booked`.
- Người đặt có thể **trả nốt** phần của những người chưa góp → đơn xác nhận ngay, người chưa góp bị bỏ khỏi đơn.
- Người đặt có thể **mời thêm người** khi chưa ai góp → chia lại, người đặt được hoàn chênh lệch (`REFUND SPLIT_RESHARE`).
- **Quá hạn chưa đủ** → job hủy đơn, hoàn 100% cho người đã góp (`REFUND SPLIT_EXPIRED`), ca về `Available`.
- Đơn `PENDING` không check-in được.

### 7.4 Đơn khách vãng lai (walk-in)

Chủ sân tạo đơn tại quầy cho khách trả tiền mặt. Tiền **không đi qua ví**. Đơn đánh dấu bằng `Booking.DynamicQRCode = "WALKIN|tên|sđt|ghi chú"`. Có SĐT trùng tài khoản thì gắn cho tài khoản đó, không thì `HostId` = chủ sân. Có thể tự check-in luôn. Đơn vãng lai không bị chốt tiền, hủy không hoàn qua ví.

### 7.5 Các trường hợp phụ

| Tình huống | Hệ thống xử lý |
|---|---|
| **Đặt xong, khách tới đúng giờ** | Chủ sân quét QR (hoặc điểm danh thủ công) từ 30 phút trước giờ chơi (Admin chỉnh `CheckInOpenBeforeMinutes`) tới hết ca → participant `IsCheckedIn`, đơn `CHECKED_IN`, ghi `CheckInLogs`. Hết ca: tự check-out (`AUTO`), tiền chuyển cho chủ sân. Nếu ≥ 2 người cùng check-in: nhắc đánh giá Fair Play nhau trong 24 giờ. |
| **Đặt xong, khách KHÔNG tới** | Không hoàn tiền tự động. Đơn vẫn `PAID`. Hết giờ ca, job vẫn chuyển toàn bộ tiền cho chủ sân (chủ sân đã giữ sân cho khách). Đơn thường **không** bị trừ điểm Fair Play (phạt vắng mặt chỉ áp dụng cho kèo LFG). Khách có lý do chính đáng (sân hỏng, đóng cửa...) thì gửi khiếu nại (mục 13). |
| **Khách tới sớm hơn khung mở check-in (mặc định 30 phút)** | Từ chối check-in: "Chưa tới giờ check-in". |
| **Khách tới sau khi hết ca** | Từ chối check-in: "Ca chơi đã kết thúc". |
| **Khách tới trễ (> 15 phút)** | Đơn thường: check-in bình thường, không phạt. Đơn của kèo LFG: người check-in trễ bị −10 điểm Fair Play (mục 9). |
| **Chỉ một vài người trong đơn chia tiền tới** | Mỗi người có vé riêng; chỉ người được quét mới `IsCheckedIn`. Tiền của cả đơn vẫn chuyển cho chủ sân. Chỉ người đã check-in mới được đánh giá Fair Play nhau. |
| **Khách về sớm** | Chủ sân bấm "kết thúc ca" → check-out mọi lượt còn mở (`OWNER`), báo cho người chơi, không hoàn tiền, không ai check-in thêm vào ca đó được. |
| **Khách hủy trước giờ chơi ≥ 24 giờ** | Hoàn 100% về `Balance` của từng người đã góp. Ca về `Available`. |
| **Khách hủy trong vòng 24 giờ** | Không hoàn. Toàn bộ tiền thành phí hủy, chuyển cho chủ sân ngay (trừ phí nền tảng). Ca về `Available` (có thể bán lại). |
| **Khách hủy đơn chia tiền chưa đủ người góp** | Luôn hoàn 100%, bất kể thời gian. |
| **Khách muốn hủy sau giờ bắt đầu / đã check-in** | Không cho hủy. Chỉ còn cách khiếu nại. |
| **Khách hủy đơn đang dùng cho kèo LFG** | Không cho hủy trực tiếp; phải hủy kèo (để hoàn tiền cho người trong kèo). |
| **Chủ sân hủy** (mất điện, mưa, bảo trì...) | Luôn hoàn 100% bất kể thời gian. Tùy chọn khóa ca sang `Maintenance`. Nếu đơn có kèo LFG: hủy kèo, người trong kèo được hoàn 100%. |
| **Admin hủy** | Admin chọn % hoàn 0–100. Tiền còn giữ: hoàn theo %, phần còn lại cho chủ sân. Tiền đã về chủ sân: trừ lại ví chủ sân. Người trong kèo LFG (nếu có) luôn được hoàn 100%. |
| **Admin khóa cơ sở** | Tùy chọn hủy + hoàn 100% các đơn sắp tới. |
| **Khiếu nại được chấp nhận sau khi tiền đã về chủ sân** | Trừ lại ví chủ sân (`PAYOUT BOOKING_CLAWBACK`), cộng cho người đã trả theo tỷ lệ góp. Ví chủ sân có thể âm. |
| **Hai người đặt cùng 1 ca cùng lúc** | Khóa dòng ca + ràng buộc trạng thái: người thứ hai nhận lỗi "đã có người đặt". |
| **Không đủ số dư** | Từ chối, không tạo gì. Người dùng nạp tiền qua PayOS rồi đặt lại. |

---

## 8. Check-in / check-out

Code: `CheckInService.cs`, `BookingService.OwnerManualCheckInAsync / OwnerEndSessionAsync`.

**Mã QR** (`QrTokens`):
- Mã tĩnh: chuỗi ngẫu nhiên có tiền tố `BK-` (đơn), `LFG-` (kèo), `TN-` (giải), sinh mới mỗi lần đặt / nhận suất / đăng ký. Chỉ dùng làm khóa ký, **không check-in được** và không gửi qua email.
- Mã động (cả 3 loại vé): `{tiền tố}{participantId}_{khung 30 giây}_{chữ ký HMAC}`, tiền tố `TICKET_` (đơn), `TICKETL_` (kèo), `TICKETT_` (giải). Đổi mỗi 30 giây, chống chụp màn hình gửi người khác. Hợp lệ trong khung hiện tại hoặc khung liền trước (~60 giây). Khóa ký: `Qr:SigningKey` (không có thì dùng `Jwt:Key`). Lấy qua `GET bookings/{id}/qr-ticket`, `GET lfg/{cardId}/qr-ticket`, `GET tournaments/{id}/qr-ticket`.

**Quét QR** (`POST /api/v1/checkin/scan`, body `{ facilityId, qrCode }`; chủ sân, tại đúng cơ sở của mình): tiền tố mã động cho biết loại vé. Mỗi lần check-in khóa dòng (đơn / kèo / vé giải) nên hai thiết bị quét cùng lúc chỉ tạo 1 lượt.

| Loại vé | Điều kiện | Hệ quả |
|---|---|---|
| Đơn đặt sân | Đơn không hủy, không `PENDING`, đúng cơ sở, chưa check-in, trong khung giờ, ca chưa bị chủ sân kết thúc | `IsCheckedIn`, đơn → `CHECKED_IN`. Nếu người này là chủ kèo LFG của đơn và trễ > 15 phút → −10 Fair Play |
| Kèo LFG | Người chơi `ACCEPTED`, kèo không hủy, đúng cơ sở, trong khung giờ, ca chưa bị chủ sân kết thúc | `IsCheckedIn`, tiền đang giữ gắn vào đơn sân (chủ kèo được hoàn phần đó); trễ > 15 phút → −10 Fair Play |
| Giải đấu | Đúng cơ sở của giải, chưa check-in, `PaymentStatus = PAID`, giải chưa kết thúc / hủy, từ 45 phút trước trận sắp tới (nếu đã xếp lịch) | `IsCheckedIn`, `PaymentStatus = CHECKED_IN`, báo người chơi |

Khung giờ check-in vé đơn / kèo: từ **30 phút trước** giờ bắt đầu (Admin chỉnh `CheckInOpenBeforeMinutes`, 0–180) tới **hết ca**.

**Điểm danh thủ công** (`POST bookings/owner/{id}/check-in`): cùng khung giờ và điều kiện với quét QR vé đơn; bỏ qua người đã bị bỏ khỏi đơn / đã hoàn tiền và dòng góp tiền không vé của người chơi kèo; ghi người điểm danh; chủ kèo trễ > 15 phút cũng bị −10 Fair Play. `participantUserId` là người chơi kèo LFG của đơn → điểm danh theo vé kèo (cùng điều kiện, chuyển tiền tạm giữ, phạt trễ như quét QR vé kèo); "điểm danh tất cả" không điểm danh người chơi kèo. Check-in vé đơn / vé kèo (quét hoặc điểm danh tay) gửi thông báo "Đã check-in" cho người chơi. Walk-in `autoCheckIn` chỉ check-in ca đang trong khung check-in.

**Điểm danh giải** (`POST tournaments/{id}/check-in`, Ban tổ chức / Admin / trọng tài): nhận mã động `TICKETT_` hoặc `participantId`; cùng điều kiện với dòng "Giải đấu" ở bảng trên.

**Check-out** (`CheckInLogs.CheckOutType`):
- `AUTO`: job tự check-out khi hết ca (giờ check-out = giờ kết thúc ca).
- `OWNER`: chủ sân kết thúc ca sớm.
- `MATCH_END`: vé giải được check-out khi đấu thủ bị loại, hoặc mọi người khi giải kết thúc / bị hủy. Sửa tỉ số làm đổi người thắng thì lượt của người nay thắng được mở lại.

Người chơi xem lịch sử check-in của mình (lọc `BOOKING` / `LFG` / `TOURNAMENT`), có cờ đến trễ và thời lượng chơi.

---

## 9. Ghép kèo LFG

Code: `LfgService.cs`, `LfgEscrowHelper.cs`, `LfgCancellationHelper.cs`, `LfgSettlementService.cs`, `Helpers/LfgRules.cs`.

LFG (Looking For Group): người chơi đã đặt sân đăng "kèo" tìm thêm người. Ai nhận trước được suất (Flash Claim).

### 9.1 Tạo kèo

- Điều kiện: điểm Fair Play ≥ ngưỡng (mặc định 30) và không bị cấm nhận suất; ca phải bắt đầu **sau ít nhất 2 ngày**.
- Chủ kèo **trả 100% tiền sân** qua luồng đặt sân chuẩn (tạo 1 Booking). Kèo trỏ tới booking đó.
- **Buổi chơi nhiều ca** (`numberOfSlots` 1–6): các ca trống liên tiếp cùng sân được gộp thành 1 ca dài (giá = tổng; `Helpers/CourtSlotMerger`), nên kèo vẫn gắn với đúng 1 đơn sân. Đặt sân thất bại thì tách lại như cũ. Kèo bị hủy thì ca dài trở về trống (không tách lại).
- Giá mỗi suất = `floor(giá ca / tổng số người)` (chủ kèo + bạn mang theo + người cần tìm). Chủ kèo không tự đặt giá.
- Chủ kèo có thể mang theo bạn bè: chế độ `PAYER` (chủ kèo trả hộ – không thu thêm) hoặc `SELF` (bạn được giữ chỗ `INVITED`, tự xác nhận và trả trong 24 giờ, không quá mốc chốt kèo).
- **Kèo đối kháng** (`SideSize`, ví dụ 5v5): chia phe A (phe chủ kèo) / B, mỗi phe tối đa `SideSize` người, số người theo thể thức môn và `Court.TeamSize`.

### 9.2 Nhận suất

Khóa dòng kèo (tránh 2 người cùng lấy suất cuối) → kiểm tra Fair Play, kèo chưa đủ, chưa tới giờ → tiền `PricePerPerson` bị giữ trong ví **người nhận** (`HELD`) → `SlotsNeeded` giảm, về 0 thì kèo `FILLED`. Có thể kéo theo bạn (cùng phe). Người đã bị chủ kèo loại thì không vào lại được.

Tiền của người chơi **không chuyển cho chủ kèo** (không có tiền đi giữa người chơi). Khi người đó **check-in** hoặc **hết giờ ca + 2 giờ** (job), phần tiền đang giữ thành 1 dòng `BookingParticipant` (HELD) của chính người chơi trong đơn sân của kèo, và chủ kèo được hoàn đúng số đó (`REFUND LFG_SHARE_REFUND`). Đơn sân chuyển toàn bộ cho chủ sân khi chốt. Hoàn lại cho người chơi sau đó thì đảo ngược trong đơn (chủ kèo giữ lại phần đã được hoàn, `FREEZE LFG_SHARE_REHOLD`) (`LfgEscrowHelper`). Trước đây: tiền chuyển cho chủ kèo, như vậy chủ kèo thu lại phần tiền sân đã ứng.

### 9.3 Mốc thời gian

```mermaid
timeline
    title Kèo LFG theo thời gian (T = giờ bắt đầu)
    Trước T − 48h : Kèo đang gom người
                  : Chủ kèo tự hủy được (hoàn 100% mọi người, chủ kèo −10 FP)
                  : Người chơi rời kèo được hoàn 100%
    Mốc T − 48h  : Chưa đủ người → hệ thống tự hủy kèo + đơn sân, hoàn 100% tất cả
                  : Đủ người → kèo CHỐT
    T − 48h → T − 24h : Chủ kèo vẫn tự hủy được, không cần bỏ phiếu (hoàn 100% mọi người, chủ kèo −10 FP)
                      : Người chơi rời kèo KHÔNG được hoàn, suất không mở lại
    T − 24h → T  : Chủ kèo muốn hủy phải gửi yêu cầu, mọi người bỏ phiếu
                 : Hủy (chủ kèo hoặc người chơi) → không ai được hoàn, −10 FP
    T → hết ca   : Check-in, tiền chuyển cho chủ kèo
    Hết ca + 30' : Phạt vắng mặt −10 FP
    Hết ca + 2h  : Tiền còn giữ của người vắng → chủ kèo
```

### 9.4 Các trường hợp phụ

| Tình huống | Hệ thống xử lý |
|---|---|
| **Người chơi tới, check-in đúng giờ** | Tiền giữ của người đó chuyển ngay cho chủ kèo. |
| **Người chơi tới trễ > 15 phút** | Vẫn check-in được, nhưng −10 Fair Play (kèo đối kháng: trừ người đại diện đã mời nhóm). |
| **Người chơi đã nhận suất nhưng KHÔNG tới** | Hết ca + 30 phút: −10 Fair Play (chỉ khi kèo có ít nhất 1 người check-in – nếu không ai check-in thì coi như cơ sở không dùng check-in, không phạt ai). Hết ca + 2 giờ: tiền giữ của người đó chuyển cho chủ kèo, **không hoàn**. |
| **Chủ kèo không tới** | Chủ kèo check-in bằng vé của đơn đặt sân. Không check-in (mà có người khác check-in) → chủ kèo −10 Fair Play. |
| **Kèo chưa đủ người khi còn 48 giờ** | Job tự hủy kèo và đơn sân, hoàn 100% cho người trong kèo và cho chủ kèo. |
| **Chủ kèo hủy trước giờ chơi từ 24 giờ trở lên** | Tự hủy, không cần bỏ phiếu (kể cả kèo đã chốt): hoàn 100% cho tất cả, hủy đơn sân hoàn 100% cho chủ kèo, chủ kèo −10 Fair Play. |
| **Chủ kèo muốn hủy trong 24 giờ cuối** | Gửi yêu cầu hủy (`LfgCancelRequests`), hạn bỏ phiếu chậm nhất 1 giờ trước giờ chơi. Một người không đồng ý → kèo vẫn diễn ra. Hết hạn chưa đủ phiếu → kèo vẫn diễn ra. Mọi người đồng ý: còn > 24 giờ → người chơi hoàn 100%, đơn sân hủy theo chính sách đặt sân (≥ 24 giờ = hoàn 100%), không trừ điểm; trong 24 giờ → không ai được hoàn (tiền giữ chuyển cho chủ kèo), chủ kèo −10. Không còn ai để hỏi → hủy luôn. |
| **Người chơi rời kèo trước mốc chốt** | Hoàn 100%, suất mở lại. Người được trả hộ rời → hoàn phần đó cho người trả hộ. Người trả hộ rời → những người được trả hộ rời theo. |
| **Người chơi rời kèo sau mốc chốt** | Không hoàn, tiền chuyển cho chủ kèo, suất không mở lại. Trong 24 giờ: thêm −10 Fair Play. |
| **Bạn được mời (SELF) không xác nhận kịp** | Job nhả suất (`DECLINED`), kèo mở lại suất đó. |
| **Chủ sân / Admin hủy đơn sân của kèo** | Hủy kèo, hoàn 100% cho người trong kèo. Người đã check-in (phần tiền đã gắn vào đơn sân) được hoàn đủ ngay trong luồng hoàn của đơn sân **kể cả khi Admin chọn hoàn dưới 100%**: phần thiếu trừ vào phần hoàn của chủ kèo, không đủ thì chủ sân chịu; không hoàn lần 2 từ ví chủ kèo. |
| **Admin chỉ hủy kèo** | Chủ kèo vẫn giữ sân, người tham gia được hoàn 100%. |
| **Có khiếu nại chưa xử lý về đơn / kèo** | Job không chuyển tiền giữ cho chủ kèo cho tới khi Admin xử lý xong. |
| **Fair Play dưới ngưỡng / bị cấm** | Không tạo kèo, không nhận suất. Thông báo lý do và mốc hết cấm. |

---

## 10. Điểm Fair Play

Code: `FairPlayService.cs`, `AdminFairPlayService.cs`, `Helpers/FairPlayRules.cs`.

Thang 0–100, tài khoản mới 100. **Mọi lần cộng / trừ đều ghi `FairPlayAdjustments`** (có `Source`, `Reason`, `ScoreAfter`).

| Sự kiện | Điểm | Source |
|---|---|---|
| Vắng mặt kèo LFG đã nhận | −10 | `NO_SHOW` |
| Check-in kèo LFG trễ > 15 phút | −10 | `LATE` |
| Hủy suất / hủy kèo trong 24 giờ trước giờ chơi | −10 | `CANCEL` |
| Chủ kèo tự hủy kèo (trước mốc chốt) | −10 | `CANCEL` |
| Trung bình sao nhận được trong 1 trận: < 1.5 / < 2.5 / 2.5–4 / > 4 / ≥ 4.5 | −5 / −2 / 0 / +3 / +5 | `RATING` |
| Điểm < 40: mỗi ngày tự hồi | +1 (tối đa tới 40) | `RECOVERY` |
| Nhận thẻ đỏ ở trận giải đấu (trừ khi trận có kết quả; Admin đổi được, 0 = không trừ) | −5 | `RED_CARD` |
| Admin điều chỉnh / phạt khi xử lý khiếu nại | tùy | `ADMIN` / `REPORT` |

**Đánh giá lẫn nhau**: chỉ những người **cùng check-in** trong một "trận" (một kèo LFG, hoặc một đơn đặt sân thường có ≥ 2 người check-in) mới được chấm nhau 1–5 sao, từ giờ bắt đầu tới hết ca + 24 giờ. Mỗi cặp (người chấm, người bị chấm, trận) chỉ một lần. Điểm được cộng / trừ **một lần cho cả trận** khi hết hạn đánh giá (`FairPlayContextSettlements` đánh dấu đã xử lý để không chạy lại). Admin có thể ẩn đánh giá ác ý (không tính khi chốt).

**Ngưỡng tối thiểu** để tạo / nhận suất LFG: `SystemSettings.FairPlayMinClaimScore` (mặc định 30). Admin có thể cấm nhận suất có thời hạn (`Account.IsClaimBanned`, `ClaimBannedUntil`).

**Kèo đối kháng**: người đi cùng nhóm do người khác mời thì điểm cộng / trừ tính cho người mời (người đại diện).

---

## 11. Đội (Team)

Code: `TeamService.cs`, `AdminTeamService.cs`.

- Người tạo là đội trưởng (`Team.CreatedById`) và là thành viên đầu tiên.
- Thêm thành viên bằng **lời mời** (`TeamInvitations`, có hạn), người được mời phải chấp nhận. `EXPIRED` là trạng thái suy ra (PENDING quá hạn), không lưu.
- Thành viên tự rời; đội trưởng loại thành viên, sửa thông tin, giải tán (xóa mềm, giữ lịch sử giải).
- Không giải tán được khi đội còn đăng ký giải chưa kết thúc.
- Admin khóa đội → hủy các lời mời đang chờ, đội không nhận thêm người.
- Đội dùng cho: giải đấu thể thức đội (`PREMADE_TEAMS`), kèo LFG (`LfgCard.TeamId`, ít dùng).

---

## 12. Giải đấu (Tournament)

Code: `TournamentService.cs` (+ `.Formats.cs` thể thức / bốc thăm / xếp hạng, `.Staff.cs` nhân sự / xếp lịch, `.Jobs.cs` việc định kỳ), `TournamentCourtService.cs`, `AdminTournamentService.cs`, `SportRatingHelper.cs`, `Helpers/SportScoringRules.cs`, `Helpers/EloRules.cs`.

### 12.1 Cấu trúc

- **Giải mẹ** (`ParentTournamentId = null`): vỏ chứa tên, ảnh, luật, ngày, hạn đăng ký, Ban tổ chức, cấp độ, mục đích.
- **Bảng đấu** (giải con): kiểu đăng ký (`SINGLES` cá nhân / `PREMADE_TEAMS` theo đội / `RANDOM_DOUBLES` ghép đôi ngẫu nhiên), số tối thiểu (`MinParticipants`, mặc định 2) / tối đa, lệ phí, giải thưởng (chỉ hiển thị). Người chơi đăng ký vào **bảng**.
- **Ban tổ chức** (`OrganizerId`): chủ sân tạo giải ở cơ sở mình thì duyệt ngay; người khác (người chơi) tạo giải là **gửi yêu cầu tổ chức**, `ApprovalStatus = PENDING`, Admin duyệt / từ chối (`PATCH /api/v1/admin/tournaments/{id}/approve|reject`). Giải chưa duyệt không hiện công khai, không nhận đăng ký. Mọi API quản lý giải kiểm tra theo Ban tổ chức (không phải chủ cơ sở). **Admin chỉ theo dõi**: không bốc thăm, sinh nhánh, xếp lịch, nhập tỉ số...; chỉ duyệt, khóa, hủy giải. Admin duyệt giải người khác tổ chức thì chủ sân nhận thông báo; chủ sân xem các giải này ở `my-tournaments?scope=facility` để giữ sân.
- **Cấp độ** (`Tier`): `AMATEUR` ao làng (không xét Elo, bốc thăm ngẫu nhiên) / `SEMI_PRO` (mặc định Elo ≥ 1200, ≥ 3 trận giải) / `PRO` (mặc định Elo ≥ 1500, ≥ 10 trận). BTC ghi đè `MinRating`, `MaxRating`, `MinRatedMatches`. **Mục đích** (`Purpose`): `EXCHANGE` / `COMMERCIAL` / `DEVELOPMENT` (phải từ SEMI_PRO) / `INTERNAL` (nội bộ).
- **Giải nội bộ** (`INTERNAL`, vd giải công ty): không hiện công khai; Ban tổ chức mời người / đội vào từng bảng (`TournamentInvitations`), người được mời chấp nhận mới được đăng ký (đủ kiểm tra, giữ lệ phí); Ban tổ chức được tự thi đấu. Giải khác: người chơi tự đăng ký, Ban tổ chức không mời và không tự thi đấu. API "thêm người" cũ (`POST {id}/participants`) giờ là gửi lời mời, không còn thêm thẳng.
- **Luật Team theo môn**: bóng đá, bóng rổ chỉ thi đấu theo đội; nội dung đôi môn vợt (cầu lông, tennis, pickleball) là đội đúng 2 người; đánh đơn đăng ký cá nhân (ghép đôi ngẫu nhiên: đăng ký cá nhân, hệ thống tạo đội 2 người khi bốc thăm). Đội khai môn khi tạo và chỉ đăng ký giải đúng môn; Elo đội = trung bình Elo cá nhân thành viên (mục 22.2).

### 12.2 Thể thức (`GenerateBracketAsync`, tham số `format`)

| Thể thức | Khi nào | Cách sinh |
|---|---|---|
| `KNOCKOUT` | Mặc định khi ≤ 8 đấu thủ | Khung lũy thừa 2, hạt giống cao được miễn đấu (bye) vòng 1. Cây nhị phân `MatchIndex` (1 = chung kết; thắng trận `i` lên trận `i / 2`) |
| `ROUND_ROBIN` | 3 – 8 đấu thủ | 1 bảng vòng tròn (circle method). Hết các trận: giải kết thúc, vô địch = nhất bảng |
| `GROUP_KNOCKOUT` | Mặc định khi ≥ 9 (tối thiểu 6) | Bảng 3–4 đấu thủ chia theo nhóm hạt giống. Hết vòng bảng: lấy lũy thừa 2 lớn nhất ≤ 2 × số bảng (nhất bảng trước, rồi nhì tốt nhất) vào vòng loại trực tiếp; người bị loại được check-out |

Trận vòng bảng: `Stage = GROUP`, `GroupName`, `MatchIndex` từ 1000. Bốc thăm: ao làng ngẫu nhiên; bán chuyên / chuyên nghiệp xếp theo Elo. Xếp hạng bảng (`GET /tournaments/{id}/standings`): điểm thắng (bóng đá 3, bóng rổ 2, môn khác 1) → đối đầu (2 bên bằng điểm) → hiệu số ván / bàn → điểm / bàn ghi được. **Hòa**: chỉ trận vòng bảng / vòng tròn môn bóng đá (tỉ số bằng nhau, không nhập luân lưu): `ResultType = DRAW`, `WinnerId = null`, mỗi đội 1 điểm, Elo tính hòa (0.5). Loại trực tiếp và các môn khác phải có bên thắng. Đã có vòng loại trực tiếp thì không sửa được tỉ số vòng bảng.

### 12.3 Luồng

1. Ban tổ chức tạo giải mẹ + các bảng (người chơi: chờ Admin duyệt).
2. Giữ sân: chủ sân giữ khung giờ ca của cơ sở cho giải (`TournamentCourtService`, ca → `Reserved`). BTC không phải chủ sân thì **đặt ca qua luồng đặt sân** (tiền thuê sân đi qua hệ thống) và chỉ xếp trận vào ca mình đã đặt.
3. Khai nhân sự (`/tournaments/{id}/staff`): trọng tài / khác. Trọng tài có tài khoản (REFEREE) được nhập tỉ số tới khi giải kết thúc.
4. Người chơi / đội đăng ký: kiểm tra khảo sát người chơi, **mọi người thi đấu đã có Elo cá nhân của môn** (khảo sát toàn diện), đúng môn, điều kiện Elo (cá nhân: Elo cá nhân; đội: Elo đội); lệ phí giữ trong ví người đăng ký (`FREEZE`), vé QR `TN-`.
5. Hết hạn đăng ký: thiếu người → Ban tổ chức chọn trong 24 giờ `CANCEL` / `EXTEND` / `CONTINUE` (`/registration-decision`), quá hạn hệ thống tự hủy, hoàn 100% lệ phí. Hủy vì thiếu người thì tiền thuê sân ca chưa đá hoàn theo mốc hủy đặt sân, tối thiểu 50%.
6. Sinh sơ đồ theo thể thức (bảng → `IN_PROGRESS`), xếp lịch tự động (`/auto-schedule`: ca của giải, đấu thủ nghỉ ≥ 20 phút, đề xuất trọng tài rảnh ít trận nhất; BTC sửa ca / trọng tài, `PUT /matches/{id}/officials`).
7. Check-in bằng QR từ 45 phút trước trận. Quá giờ 15 phút mà chỉ 1 bên có mặt: xử thua bên vắng, trừ 10 Fair Play.
8. Nhập tỉ số theo luật môn (`SportScoringRules`); `resultType`: `NORMAL` / `WALKOVER` (không ra sân, không cần tỉ số) / `RETIRED` (bỏ cuộc, tỉ số dở dang). Người thắng lên vòng sau ngay. Người thi đấu khiếu nại kết quả trong 15 phút (`TargetType = MATCH`). **Elo chỉ tính khi hết hạn khiếu nại và không còn khiếu nại đang mở** (job `ProcessPendingRatingsAsync`, mục 22.2); sửa tỉ số thì Elo lần cũ được hoàn ngay và chờ hết hạn khiếu nại mới tính lại.
9. Kết thúc (chung kết / hết vòng tròn): lệ phí đang giữ → ví Ban tổ chức (trừ phí nền tảng), trả ca `Reserved` chưa dùng, check-out mọi người.

### 12.4 Các trường hợp phụ

| Tình huống | Hệ thống xử lý |
|---|---|
| **Rút đăng ký trước hạn đăng ký** | Hoàn 100% lệ phí. Đấu đội: cả đội rút. |
| **Rút sau hạn đăng ký (chưa sinh nhánh)** | Được rút nhưng không hoàn; lệ phí chuyển cho Ban tổ chức khi giải kết thúc. |
| **Rút sau khi đã sinh nhánh** | Không cho rút. |
| **Bảng đầy** | Từ chối đăng ký. |
| **Một người ở nhiều đội** (bảng `PREMADE_TEAMS`) | Mỗi người chỉ thi đấu cho 1 đội trong một bảng: đội có thành viên đã ở trong bảng (qua đội khác) thì không đăng ký được (400, nêu tên người và đội). |
| **Số đấu thủ lẻ / không phải lũy thừa 2** | Hạt giống cao được miễn đấu vòng 1. |
| **Đấu thủ không tới** | Job xử thua bên vắng nếu bên kia đã check-in; cả 2 cùng vắng / cùng có mặt thì Ban tổ chức tự xử lý. |
| **Nhập sai tỉ số** | Nhập lại được khi trận sau chưa đá; Elo lần cũ được hoàn lại rồi tính lại. |
| **Hủy giải** (Ban tổ chức / Admin) | Hoàn toàn bộ lệ phí đang giữ, trả các ca chưa tới giờ, check-out, thông báo. Giải cũ có quỹ thưởng thì trả phần chưa dùng cho chủ sân. |
| **Xóa giải** | Chỉ khi chưa có ai đăng ký còn hiệu lực hoặc giải đã bị hủy. |
| **Admin khóa giải** | Giải bị khóa không thao tác được (`IsLocked`, `LockReason`). |

---

## 13. Khiếu nại / báo cáo

Code: `ReportService.cs`. Bảng `SystemReports`.

Đối tượng (`TargetType`): `BOOKING` (đơn đặt sân), `FACILITY` (cơ sở), `USER` (người dùng), `COMMUNITY_POST` (bài viết), `POST_COMMENT` (bình luận: gắn người viết làm `TargetUserId`, Admin xử lý có thể ẩn bình luận), `MATCH` (kết quả trận).

```mermaid
stateDiagram-v2
    [*] --> PENDING: Người chơi gửi (lý do, mô tả, ảnh, % muốn hoàn)
    PENDING --> OWNER_RESPONDED: Chủ sân giải trình (BOOKING / FACILITY)
    PENDING --> WITHDRAWN: Người gửi rút lại
    OWNER_RESPONDED --> WITHDRAWN
    PENDING --> RESOLVED_REFUNDED: Admin xử hoàn tiền
    OWNER_RESPONDED --> RESOLVED_REFUNDED
    PENDING --> RESOLVED_NO_REFUND: Admin xử đúng nhưng không hoàn
    OWNER_RESPONDED --> RESOLVED_NO_REFUND
    PENDING --> REJECTED: Admin bác
    OWNER_RESPONDED --> REJECTED
```

- Khiếu nại đơn: chỉ người đặt hoặc người tham gia đơn; mỗi người tối đa 1 khiếu nại đang mở cho 1 đơn.
- **Hoàn tiền** (`REFUND`, chỉ cho `BOOKING`): Admin chọn 1–100%. Hệ thống hoàn phần **chênh lệch** so với số đã hoàn trước đó (ví dụ khách đã hủy sát giờ không được hoàn, nay khiếu nại được hoàn thêm). Tiền còn giữ thì hoàn từ tiền giữ; đã về chủ sân thì trừ lại ví chủ sân. Đơn chuyển `CANCELLED`, tùy chọn khóa ca bảo trì.
- Kèm theo (tùy chọn, khi không bác): trừ điểm Fair Play người bị báo cáo, xóa bài viết bị báo cáo.
- Ghi `AuditLogs`, thông báo người gửi và chủ sân.
- Khiếu nại đang mở (`PENDING` / `OWNER_RESPONDED`) về đơn / kèo sẽ **chặn việc chuyển tiền kèo LFG** cho chủ kèo. Lưu ý: không chặn việc chốt tiền đơn đặt sân cho chủ sân (tiền đơn vẫn chuyển khi hết ca; hoàn sau thì trừ lại).
- Mọi thông báo của module (khiếu nại mới, phản hồi, hoàn tiền, phân xử, tạm ngưng / mở lại cơ sở, khiếu nại trận) ghi `NotificationLogs` rồi **đẩy realtime** sau khi lưu / commit (`ReportService.SaveWithNotificationsAsync`).

---

## 14. Đánh giá cơ sở

Code: `FacilityReviewService.cs`, `OwnerFacilityReviewService.cs`, `AdminFacilityReviewService.cs`.

- Điều kiện: không phải chủ sân, **đã từng check-in** tại cơ sở (vé đơn / kèo / giải, hoặc là người đặt của một đơn đã `CHECKED_IN` tại đó), chưa có đánh giá còn hiệu lực. 1–5 sao + bình luận.
- Người dùng xóa (mềm) rồi đánh giá lại được.
- Chủ sân trả lời (`OwnerReply`), xem thống kê theo cơ sở.
- Admin ẩn đánh giá vi phạm (`IsHidden`, lý do), thống kê top cao / thấp.

---

## 15. Cộng đồng

Code: `CommunityService.cs`.

- Bài viết: nội dung, ảnh (`MediaUrls` jsonb, chỉ nhận ảnh trong kho `res.cloudinary.com`; khi sửa bài giữ được ảnh cũ), gắn môn, chia sẻ **1 trong 2**: kèo LFG đang mở hoặc giải đấu đang mở (`OPEN`, đã duyệt, không khóa). `sharedTournament.isJoinable` = còn nhận đăng ký.
- Bình luận lồng **1 cấp** (trả lời một câu trả lời thì gắn vào bình luận gốc). Xóa bình luận gốc xóa luôn câu trả lời. Chủ bài được xóa bình luận trong bài mình.
- Lượt thích: unique `(PostId, UserId)`, thích lại thì dùng lại bản ghi cũ.
- Bảng tin "nổi bật": bài đăng trong 7 ngày gần nhất, xếp theo lượt thích + 2 × bình luận. `keyword` tìm đúng ký tự `%`, `_`.
- `commentCount` không đếm câu trả lời của bình luận gốc đã xóa / bị ẩn.
- Chống spam (theo tài khoản, quá thì 429): đăng bài + tải ảnh 20 lần / 10 phút, bình luận 20 lần / phút, thích / bỏ thích 60 lần / phút.
- Bài / bình luận bị xóa hoặc bị Admin ẩn thì không hiện với người khác và không tương tác được. Tác giả vẫn mở được chi tiết bài + bình luận của bài mình (chỉ đọc); bình luận bị ẩn chỉ người viết thấy (`status = HIDDEN`, `hiddenReason`).
- **Sửa**: bình luận chỉ sửa được trong 15 phút sau khi đăng; bài viết sửa lúc nào cũng được. Mỗi lần sửa lưu nội dung (và ảnh) cũ vào `ContentEditHistories`, ai xem được bài / bình luận thì xem được lịch sử (`/posts/{id}/edits`, `/comments/{id}/edits`); response có `isEdited`.
- **Bài viết của tôi** (`my-posts?includeRemoved=true`): gồm cả bài đã xóa / bị ẩn, có `status` và lý do ẩn.
- **Xử lý vi phạm**: theo báo cáo (`COMMUNITY_POST` / `POST_COMMENT` gắn tác giả làm `TargetUserId`; Admin chọn `deleteCommunityPost` thì **ẩn** nội dung kèm lý do, có thể trừ Fair Play tác giả) hoặc trực tiếp (`AdminCommunityService`, `/api/v1/admin/community`: ẩn / bỏ ẩn bài viết, bình luận). Mọi tài khoản đăng nhập (kể cả chủ sân, Admin) đều đăng bài / thích / bình luận được, không xét Fair Play. Ẩn / bỏ ẩn đều báo tác giả (đẩy realtime) và ghi `AuditLogs` (Admin, lý do). Ẩn lần 2 / bỏ ẩn nội dung đang hiện: 409. Không báo cáo được nội dung đang bị ẩn.

---

## 16. Thông báo

Code: `NotificationService.cs`, `AdminNotificationService.cs`, `DeviceTokenService.cs`, `Hubs/`.

- Mọi thông báo ghi `NotificationLogs` (Type: `BOOKING`, `LFG`, `TEAM`, `TOURNAMENT`, `REVIEW`, `COMMUNITY`, `WALLET`, `REPORT`, `SYSTEM`; `ReferenceType` + `ReferenceId` để FE mở đúng màn hình), rồi đẩy realtime qua SignalR và push FCM tới các thiết bị (`DeviceTokens`).
- Người dùng tắt được từng nhóm (`Account.DisabledNotificationTypes`), trừ nhóm bắt buộc: `BOOKING`, `WALLET`, `REPORT`, `SYSTEM`.
- Admin gửi thông báo hệ thống (`NotificationBroadcasts`): ngay hoặc hẹn giờ, tới mọi người / theo vai trò / danh sách user; thu hồi được nếu job chưa gửi. Mỗi người nhận có 1 `NotificationLog` gắn `BroadcastId`.
- Admin đổi chính sách hoạt động (môn thể thao, thể thức, quy tắc trong cấu hình hệ thống, văn bản điều khoản / chính sách `PolicyDocuments`): hệ thống tự gửi 1 đợt tới mọi tài khoản đang hoạt động, kể cả các Admin khác, trừ Admin vừa đổi (`PolicyNotice.cs`).

---

## 17. Nạp tiền, rút tiền, gói đẩy tin

**Nạp tiền (PayOS)** – `WalletService`, `BackOfficeService`:
1. Người dùng nhập số tiền (10.000đ – 50.000.000đ, số nguyên) → tạo `Transaction DEPOSIT PENDING_PAYMENT` với `ExternalRef` = orderCode PayOS → trả link / mã VietQR (hạn 15 phút).
2. Người dùng chuyển khoản → PayOS gọi webhook → kiểm tra chữ ký → ghi `PaymentGatewayLogs` → chuyển giao dịch sang `SUCCESS` **có điều kiện** (chỉ cộng tiền 1 lần) → cộng `Balance`.
3. Quá hạn chưa trả → job đánh `EXPIRED`. Người dùng tự hủy → `CANCELLED`. **Nếu ngân hàng vẫn báo đã nhận tiền cho lệnh đã hủy / hết hạn thì vẫn cộng tiền.**

Không có nạp giả lập; chưa cấu hình PayOS thì API trả 503. Seed / test dùng Admin cộng tiền.

**Rút tiền** – `WithdrawalService` (duyệt thủ công). **Chỉ chủ sân** được rút doanh thu; số dư của người chơi chỉ dùng để thanh toán trong hệ thống (403 nếu người chơi gửi yêu cầu):
1. Chủ sân gửi yêu cầu (tối thiểu 50.000đ, cấu hình `Wallet:MinWithdrawal`), kèm tài khoản ngân hàng → tiền bị giữ ngay (`FREEZE WITHDRAW_HOLD`), yêu cầu `PENDING`.
2. Admin chuyển khoản tay rồi bấm "Đã chuyển" kèm mã giao dịch ngân hàng → `COMPLETED`, `RELEASE WITHDRAWN`.
3. Hoặc Admin từ chối (lý do) / người dùng tự hủy khi còn `PENDING` → tiền trả lại ví (`REFUND WITHDRAW_REJECTED` / `WITHDRAW_CANCELLED`).

**Gói đẩy tin** – `PromotionService`: Admin tạo gói (`PromotionPackages`: đẩy `FACILITY` hoặc `TOURNAMENT`, N ngày, giá). Chủ sân mua bằng ví (`PAYOUT PROMOTION`, doanh thu nền tảng) → `Promotions` có `StartAt / EndAt`. Mua tiếp khi đang chạy thì nối thời hạn. Cơ sở / giải đang được đẩy luôn đứng đầu danh sách tìm kiếm.

**Admin điều chỉnh ví**: cộng / trừ có ghi lý do (`DEPOSIT` / `PAYOUT` status `ADMIN_ADJUST`). Cộng tiền chỉ được khi `Wallet:AllowAdminCredit = true` (môi trường test); production trả 403.

---

## 18. Trợ lý AI

Code: `AiAssistantService.cs`, `GeminiClient.cs`.

Người dùng hỏi tiếng Việt tự nhiên ("tối mai có sân cầu lông nào ở Cầu Giấy dưới 150k không"). Gemini **chỉ** dùng để trích ý định (môn, khu vực, ngày giờ, giá) và viết lời dẫn; danh sách sân trống / kèo trả về là **dữ liệu thật** truy vấn từ DB nên không bị bịa. Giờ người dùng nhập sai (25h, 24:00–26:00) thì báo lại thay vì đoán. Có giới hạn tần suất; khi model Gemini hết quota thì tự chuyển model dự phòng. Hội thoại lưu `AiChatSessions` / `AiPromptLogs`.

---

## 19. Admin

- **Dashboard** (`AdminDashboardService`): người dùng, đơn, doanh thu, ví toàn hệ thống.
- **Duyệt**: chủ sân (eKYC), cơ sở.
- **Khóa**: tài khoản, cơ sở, đội, giải, cấm nhận suất LFG.
- **Đơn đặt sân**: xem, thống kê, hủy với % hoàn tùy chọn.
- **LFG**: xem giao dịch của kèo, hủy kèo hoặc hủy cả đơn.
- **Fair Play**: điều chỉnh điểm, ẩn đánh giá, đặt ngưỡng tối thiểu.
- **Ví**: xem mọi ví / giao dịch, điều chỉnh số dư, thống kê dòng tiền, đối soát, xử lý rút tiền, đặt % phí nền tảng.
- **Master data**: môn thể thao (thời lượng ca mặc định, luật tính điểm, giới hạn số người mỗi đội), tiện ích, gói đẩy tin.
- **Thông báo hệ thống**, **khiếu nại**, **kiểm duyệt đánh giá**.

Chủ sân có dashboard riêng (`OwnerDashboardService`): doanh thu tính theo ngày chơi, gồm tiền đơn đã chơi + phí hủy giữ lại; thu nhập thực nhận (`WalletService.GetOwnerEarningsAsync`).

---

## 20. Cấu hình quan trọng

| Key | Mặc định | Ý nghĩa |
|---|---|---|
| `ConnectionStrings:DefaultConnection` | – | PostgreSQL (cần extension PostGIS) |
| `Jwt:Key`, `Jwt:AccessTokenMinutes` | – | Ký token, thời hạn access token |
| `Qr:SigningKey` | `Jwt:Key` | Ký mã QR động |
| `Auth:RequirePhoneVerification` | true | Đăng ký phải xác thực SĐT |
| `Auth:ExposeDevOtp` | false | Trả OTP trong response để test. **Không bật trên môi trường thật** |
| `Owner:RequireVerification` | true | Chủ sân phải qua eKYC mới tạo cơ sở |
| `Wallet:BookingFeePercent` | 5 | % phí nền tảng (bị ghi đè bởi `SystemSettings.BookingFeePercent`) |
| `Wallet:BookingSettlementHoldHours` | 0 | Giữ tiền đơn thêm bao lâu sau giờ chơi |
| `Wallet:MinWithdrawal` | 50000 | Số tiền rút tối thiểu |
| `Lfg:EscrowReleaseGraceHours` | 2 | Chờ bao lâu sau giờ chơi mới chuyển tiền kèo cho chủ kèo |
| `FairPlay:RatingWindowHours` | 24 | Hạn đánh giá sau trận |
| `Booking:ReminderLeadMinutes` | 120 | Nhắc giờ chơi trước bao lâu |
| `PayOS:*`, `PayOS:DepositExpireMinutes` | 15 | Thông tin PayOS, hạn link nạp |
| `Slots:AutoGenerateDays` | 35 | Số ngày tự sinh ca (1 - 60) |
| `*:Enabled` / `*:IntervalMinutes` của từng job | xem mục 3 | Bật / tắt và chu kỳ job |

`SystemSettings` (Admin chỉnh trên giao diện): 130 quy tắc thời gian, tiền, điểm chia 11 nhóm, danh mục nằm ở `RuntimeSettings.Definitions`. Thứ tự lấy giá trị: DB (Admin đã sửa) → appsettings (nếu có `ConfigPath`) → mặc định trong danh mục. Lưu xong áp dụng ngay cho mọi thao tác sau đó.

- Admin xem / sửa: `GET / PUT /api/v1/admin/system-settings`.
- Web / app đọc để hiện câu chữ và chặn sẵn: `GET /api/v1/master-data/rules` (không cần đăng nhập, chỉ gồm quy tắc có `isPublic = true`).
- Quy tắc nội bộ (`isPublic = false`: mã xác thực, chống phá điểm): không trả ở API công khai và khi đổi không gửi thông báo tới mọi tài khoản.
- Thêm quy tắc mới: khai báo trong `RuntimeSettings.Definitions` rồi đọc qua `RuntimeSettings`, không thêm hằng số.

---

## 21. Lưu ý và giới hạn đã biết

Những điểm người mới hay hiểu nhầm, hoặc hành vi hiện tại có thể cần sửa:

1. **Đơn đặt sân thường vắng mặt**: khách không tới vẫn mất tiền, không bị trừ Fair Play; lúc chốt tiền đơn được đánh dấu `Booking.IsNoShow = true`.
2. **Ảnh giấy tờ eKYC không tự xóa** (đã chốt giữ ảnh); link xem ảnh hết hạn sau 10 phút.
3. **QR tĩnh được chấp nhận khi quét** (đã chốt QĐ23: giữ mã tĩnh); kết quả quét trả họ tên + ảnh để đối chiếu đúng người.
4. **Trận giải chỉ hòa được ở vòng bảng bóng đá**; môn tính theo ván / bóng rổ luôn phải có bên thắng.
5. **`LfgCard.RequireApproval` luôn là `false`** khi tạo kèo; luồng duyệt / từ chối người xin vào kèo vẫn còn trong code nhưng không đi tới được qua tạo kèo.
6. **Admin cộng tiền vào ví chỉ bật trên môi trường test** (`Wallet:AllowAdminCredit`); production chỉ cho trừ, hoàn tiền thật đi qua hủy đơn / xử khiếu nại.
7. **`Entities/SystemLogs/*.cs`** là class rỗng còn sót, bảng thật nằm ở `Entities/System/`.
8. **Đơn vãng lai** nhận diện bằng chuỗi `WALKIN|...` trong `Booking.DynamicQRCode` (không có cột riêng).
9. Đơn nhiều ca liên tiếp tạo **nhiều Booking độc lập**; hủy / check-in / chốt tiền từng đơn riêng.

---

## 22. Bổ sung sau Review 2

### 22.1 Khảo sát người chơi (`UserProfileService`, `GET/PUT /api/auth/me/onboarding`)

Lần đăng nhập đầu `LoginResponse.NeedsOnboarding = true` (người chơi chưa khảo sát). Khảo sát lưu: giới tính (`Account.Gender`), môn + trình độ + nội dung hay chơi (`UserSportProfiles.PreferredFormats`), khung giờ rảnh (`UserAvailabilities`, thứ 0–6 + giờ VN), khu vực / bán kính / mức giá / mục tiêu / tần suất (`UserPreferences`). **Bắt buộc** trước khi tạo / nhận kèo LFG và đăng ký giải (`OnboardingRules`, 403).

### 22.2 Elo (`SportRatingHelper`, `EloRules`, `GET /api/v1/ratings/me|leaderboard?ratingType=PERSONAL|TEAM`)

Chỉ thay đổi qua **trận giải** (LFG không tính), đánh giá trình độ (mục 22.7) và Admin. Bảng `SportRatings`, `SportRatingHistories` (`Source`: MATCH / FEEDBACK / ADMIN / ASSESSMENT; theo trận thì hoàn lại được).

- **Elo cá nhân** (`USER`, `PERSONAL`): mỗi người 1 Elo / môn, khởi đầu từ **khảo sát toàn diện** (mục 22.7). "Có Elo" = đã làm khảo sát, kể cả chưa đánh trận nào. **Bắt buộc** để tạo / vào đội và đăng ký giải môn đó (403 kèm hướng dẫn làm khảo sát). Dữ liệu cũ: Elo Đơn được chuyển thành Elo cá nhân; Elo Đôi theo người không dùng nữa.
- **Elo đội** (`TEAM`, `TEAM`): mọi đội (bóng đá, bóng rổ, đôi môn vợt). Tạo đội: Elo đội = trung bình Elo cá nhân thành viên. **Đổi thành viên** (vào / rời / bị xóa) → tính lại trung bình, số trận về 0 (Elo tạm tính lại); chỉ đổi được khi đội không còn giải đang mở / đang đấu. 1 người ở 2 đội thì 2 đội có Elo khác nhau. `Team.SkillLevel` hiển thị theo Elo đội (không còn tự khai).
- **Tính điểm**: K vòng bảng 30, loại trực tiếp 35, chung kết 40; Elo tạm tính: 5 trận đầu × 2, trận 6–10 × 1.5. Đấu cá nhân: Elo cá nhân đủ K. Đấu đội: Elo đội đủ K, Elo cá nhân từng thành viên **nửa K** (kỳ vọng tính theo Elo cá nhân 2 bên). Walkover: bên vắng bị trừ, bên thắng không được cộng.
- **Gắn cờ tự động** (`SportRatings.IsFlagged`): còn Elo tạm tính mà thắng đối thủ cao hơn ≥ 300 Elo (bên thắng được K × 1.5), hoặc vô địch giải ao làng khi còn Elo tạm tính.
- Hạng: Đồng < 1100 ≤ Bạc < 1300 ≤ Vàng < 1500 ≤ Bạch kim < 1700 ≤ Kim cương. Trình độ theo Elo: < 1100 BEGINNER, < 1300 INTERMEDIATE, < 1500 ADVANCED, còn lại PROFESSIONAL.

### 22.3 Gợi ý (`LfgService.Recommend.cs`, `RecommendationService`)

- `UserActivityLogs`: đặt sân, tạo / nhận kèo, đăng ký giải.
- Điểm phù hợp kèo (`LfgMatchScore`, 0–100, không dùng Elo): trình độ 30, khung giờ rảnh 25, khoảng cách 20, nội dung 10, Fair Play chủ kèo 10, sân từng chơi 5. `GET /api/v1/lfgs/recommended`. Tạo kèo chỉ gửi thông báo cho tối đa 20 người phù hợp (điểm ≥ 50), **không phát cho toàn hệ thống**. `SkillLevelTag` của kèo phải là 1 trong 4 trình độ.
- `GET /api/v1/recommendations/courts`: ca trống 7 ngày tới trong khung giờ rảnh, bán kính, mức giá. `GET /api/v1/recommendations/tournaments`: giải đang mở đúng môn, cấp độ hợp với Elo.

### 22.4 Trợ lý AI

Thêm ý định `SEARCH_TOURNAMENT`; câu hỏi thiếu môn / vị trí thì lấy từ khảo sát. `POST /api/v1/ai/messages/{messageId}/book`: người dùng xác nhận đặt 1 ca trong danh sách AI vừa gợi ý, đi qua luồng đặt sân chuẩn (AI không tự trừ tiền). Ý định `CREATE_LFG` ("tạo kèo cầu lông thứ 7, cần thêm 3 người"): AI gợi ý ca trống mở kèo được (bắt đầu sau 2 ngày), người dùng xác nhận `POST /api/v1/ai/messages/{messageId}/lfg` (`courtSlotId`, `slotsNeeded` – trống thì lấy theo câu hỏi, `skillLevelTag`, `description`) → luồng tạo kèo chuẩn (`LfgService.CreateAsync`).

### 22.5 Bảo mật giấy tờ eKYC

Số CCCD lưu mã hóa AES-256-GCM (`PiiProtector`, khóa `Security:PiiKey` base64 32 byte) + `IdNumberHash` để kiểm tra trùng. Ảnh giấy tờ upload dạng Cloudinary `authenticated` (lưu `auth:{publicId}`), chỉ trả link tải có chữ ký **hết hạn sau 10 phút** (Cloudinary `DownloadPrivate`, `expires_at`) khi Admin xem chi tiết; ảnh không tự xóa; mỗi lần xem ghi `AuditLogs` (`VIEW_KYC`). Hồ sơ cũ (chưa mã hóa, link công khai) vẫn đọc được.

### 22.6 Check-in

Quét QR thành công trả `ticketType`, họ tên, ảnh đại diện để đối chiếu; `CheckInLogs.ScannedById` lưu người quét.

### 22.7 Khảo sát toàn diện và chống khai gian trình độ (`SkillRatingService`, `Helpers/SkillAssessmentRules.cs`)

**Khảo sát** (`GET /api/v1/ratings/assessments/questions/{sportId}`, `POST /api/v1/ratings/assessments/{sportId}`, `GET /api/v1/ratings/assessments/me`): bộ câu hỏi lưu trong DB (`SkillQuestions`, `SkillQuestionOptions`), mặc định 9 câu chung + 5 kỹ thuật riêng của môn (tự chấm 1–5). Admin thêm / sửa / xóa câu và điểm đáp án (`/api/v1/admin/ratings/questions`); tổng điểm quy về thang 0–100, Elo = 1000 + điểm × 6. Mỗi lần sửa tăng `SystemSettings.SkillFormVersion`; khảo sát đã làm giữ nguyên điểm / Elo (`SkillAssessment.FormVersion`). Lịch sử: `GET /api/v1/ratings/assessments/me/history`. Admin xem mọi khảo sát (`evidenceStatus=ALL`) và hồ sơ trình độ 1 người (`/api/v1/admin/ratings/users/{userId}`).

| Nhóm | Điểm tối đa |
|---|---|
| Số năm chơi | 15 |
| Số buổi / tuần, thời lượng mỗi buổi | 8 + 3 |
| Môi trường chơi, học bài bản với HLV | 5 + 4 |
| Cấp giải cao nhất, thành tích tốt nhất, số giải 12 tháng | 20 + 5 + 5 |
| Tự đánh giá trình độ | 10 |
| 5 kỹ thuật của môn | 25 |

Kiểm soát lúc khai:
- Câu trả lời mâu thuẫn trực tiếp (chưa đánh giải nhưng có thành tích) → 400.
- Mâu thuẫn mềm → trừ điểm phần liên quan + gắn cờ hồ sơ Elo: kỹ thuật ≥ 4 nhưng chơi < 1 năm hoặc < 1 buổi / tuần (kỹ thuật ÷ 2); chấm 5 mọi kỹ thuật (× 0.8); tự nhận khá / giỏi nhưng chưa đánh giải, tự nhận giỏi nhưng chơi < 1 năm (tự đánh giá tối đa 3); khai thành tích cấp tỉnh trở lên nhưng chơi < 1 năm.
- **Giới hạn 1400**: điểm khảo sát trên 1400 chỉ được giữ 1400 cho tới khi Admin duyệt ảnh bằng chứng thành tích (`EvidenceStatus` PENDING → APPROVED / REJECTED).
- Làm lại sau 90 ngày; không làm lại khi đã có trận giải tính Elo, đang chờ duyệt bằng chứng hoặc bị khóa.

**Đánh giá trình độ sau trận** (`POST /api/v1/ratings/feedback`, `SkillFeedbacks`): người cùng chơi (cùng check-in kèo LFG / đơn sân, hoặc cùng trận giải đã có kết quả) trong 72 giờ chọn `LOWER` / `ACCURATE` / `HIGHER`. Người đánh giá Fair Play < 50 bị từ chối. Từ 3 người khác nhau cùng 1 ý và nhiều hơn tổng 2 ý còn lại → ±50 Elo 1 lần, gắn cờ.

**Admin** (`/api/v1/admin/ratings`): `GET assessments?evidenceStatus=PENDING`, `POST assessments/{id}/review`, `GET flagged`, `POST {ratingId}/clear-flag`, `POST {ratingId}/penalize` (đặt lại Elo, trừ 20 Fair Play, khóa khảo sát môn, ghi `AuditLogs`). Người chơi báo cáo bằng lý do `SKILL_MISREPRESENTATION` (đối tượng USER).

### 22.8 Shop (`ShopService`, `/api/v1/shop`)

Chủ sân quản lý sản phẩm (`Products`) theo cơ sở; người chơi đặt trước (`ProductOrders`, giữ tồn kho), nhận và **trả tiền tại quầy** (không qua ví). Trạng thái: `PENDING` → `READY` → `PICKED_UP`, hoặc `CANCELLED` (trả lại tồn kho).
