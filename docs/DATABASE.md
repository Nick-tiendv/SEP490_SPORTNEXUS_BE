# SportNexus – Mô tả Database

Tài liệu giải thích **ý nghĩa** từng bảng, các bảng liên kết với nhau thế nào, và **tính năng nào dùng bảng nào**.

- Danh sách đầy đủ từng cột / kiểu dữ liệu (sinh tự động từ migration): [ERD.md](ERD.md)
- Luồng nghiệp vụ (đặt sân, kèo, giải, tiền...): [SYSTEM_OVERVIEW.md](SYSTEM_OVERVIEW.md)
- Nguồn sự thật: `SEP490_SPORTNEXUS.Repositories/Entities/*` và `ApplicationDbContext.cs`

---

## Mục lục

1. [Quy ước chung](#1-quy-ước-chung)
2. [Bản đồ tổng quát](#2-bản-đồ-tổng-quát)
3. [Nhóm Tài khoản](#3-nhóm-tài-khoản)
4. [Nhóm Cơ sở – Sân – Ca](#4-nhóm-cơ-sở--sân--ca)
5. [Nhóm Đặt sân](#5-nhóm-đặt-sân)
6. [Nhóm Ví – Tài chính](#6-nhóm-ví--tài-chính)
7. [Nhóm Ghép kèo LFG](#7-nhóm-ghép-kèo-lfg)
8. [Nhóm Đội](#8-nhóm-đội)
9. [Nhóm Giải đấu](#9-nhóm-giải-đấu)
10. [Nhóm Check-in và Fair Play](#10-nhóm-check-in-và-fair-play)
11. [Nhóm Cộng đồng](#11-nhóm-cộng-đồng)
12. [Nhóm Hệ thống (thông báo, báo cáo, log, cấu hình)](#12-nhóm-hệ-thống)
13. [Nhóm Trợ lý AI](#13-nhóm-trợ-lý-ai)
14. [Tham chiếu "mềm" (không có khóa ngoại)](#14-tham-chiếu-mềm-không-có-khóa-ngoại)
15. [Bảng giá trị trạng thái](#15-bảng-giá-trị-trạng-thái)
16. [Ma trận Tính năng × Bảng](#16-ma-trận-tính-năng--bảng)
17. [Truy vấn mẫu hay dùng](#17-truy-vấn-mẫu-hay-dùng)

---

## 1. Quy ước chung

| Quy ước | Chi tiết |
|---|---|
| DBMS | PostgreSQL + PostGIS (`Facilities.Location` kiểu `geometry Point`, tìm theo khoảng cách) |
| Khóa chính | `Id uuid` (kế thừa `Entity<Guid>`). Ngoại lệ: `FacilityAmenities` (khóa ghép `FacilityId + AmenityId`), `SystemSettings` (khóa `Key` chuỗi) |
| Xóa mềm | Cột `IsDeleted` trên mọi bảng kế thừa `Entity<T>`. **Luôn lọc `!IsDeleted`** khi truy vấn. Không có global query filter – phải tự lọc |
| Thời gian | `timestamptz`, lưu UTC. Giờ mở / đóng cửa (`Facilities.OpenTime/CloseTime`) kiểu `time`, là giờ Việt Nam |
| Tiền | `decimal(18,2)`, đơn vị VNĐ |
| Enum | Lưu **chuỗi** (`'PAID'`, `'Available'`...) nhờ `HasConversion<string>()`. Một số trạng thái là chuỗi tự do (`Transactions.Status`, `WithdrawalRequests.Status`...) |
| JSON | Cột `jsonb`: `Accounts.DisabledNotificationTypes`, `CommunityPosts.MediaUrls`, `NotificationBroadcasts.TargetUserIds`, `AuditLogs.Old/NewValues`, `PaymentGatewayLogs.RawPayload`, `AiPromptLogs.IntentExtracted` |
| Audit | `AuditInterceptor` tự ghi mọi INSERT / UPDATE / DELETE vào `AuditLogs` |
| Xóa dây chuyền | Hạn chế tối đa. Bảng lịch sử (đơn, giao dịch, ca) dùng `Restrict`; chỉ các bảng con thuần túy dùng `Cascade` (thành viên đội, bình luận, lượt thích, người tham gia kèo) |

Database có **79 bảng**, tài liệu này mô tả 50 bảng.

---

## 2. Bản đồ tổng quát

`Accounts` là trung tâm; `Bookings` là trục nghiệp vụ nối sân, tiền, kèo, check-in, khiếu nại.

```mermaid
flowchart TB
    subgraph ID[Tài khoản]
        Accounts --- Roles
        Accounts --- Wallets
    end
    subgraph FAC[Cơ sở]
        Facilities --> Courts --> CourtSlots
        SportCategories --> Courts
    end
    subgraph BK[Đặt sân]
        Bookings --> BookingParticipants
        Bookings --> BookingCancellations
    end
    subgraph LFG[Ghép kèo]
        LfgCards --> LfgParticipants
    end
    subgraph TN[Giải đấu]
        Tournaments --> TournamentParticipants
        Tournaments --> BracketMatches
    end
    CourtSlots --> Bookings
    Bookings --> LfgCards
    Tournaments -. giữ ca .-> CourtSlots
    BracketMatches -. xếp vào ca .-> CourtSlots
    Wallets --> Transactions
    BookingParticipants --> CheckInLogs
    LfgParticipants --> CheckInLogs
    TournamentParticipants --> CheckInLogs
    Bookings --> SystemReports
    Accounts --> Facilities
    Accounts --> Bookings
    Accounts --> Teams
```

---

## 3. Nhóm Tài khoản

```mermaid
erDiagram
    Roles ||--o{ Accounts : "RoleId"
    Accounts ||--|| Wallets : "UserId (unique)"
    Accounts ||--o{ RefreshTokens : "AccountId"
    Accounts ||--o{ DeviceTokens : "AccountId"
    Accounts ||--o{ UserSportProfiles : "UserId"
    SportCategories ||--o{ UserSportProfiles : "SportCategoryId"
    Accounts ||--o{ OwnerVerifications : "UserId"
```

| Bảng | Ý nghĩa | Cột đáng chú ý |
|---|---|---|
| **Roles** | 3 vai trò cố định (seed): Player `1111...`, Owner `2222...`, Admin `3333...` | `Name` unique |
| **Accounts** | Người dùng (cả 3 vai trò) | `Username` unique; `Phone`, `Email` không unique ở DB nhưng service kiểm tra trùng (bỏ qua tài khoản đã xóa); `GoogleId`, `FacebookId` unique khi khác null; `FairPlayScore` (0–100); `IsActive` (khóa), `IsDeleted` (xóa mềm); `IsClaimBanned` + `ClaimBannedUntil` (cấm nhận suất LFG); `TokenRevokedAt` (vô hiệu hóa access token cũ); `HasPassword` (tài khoản mạng xã hội chưa đặt mật khẩu); `DisabledNotificationTypes`; thông tin ngân hàng mặc định để rút tiền. `WalletBalance` là **cột cũ, không dùng** |
| **OtpVerifications** | Mã OTP (đăng ký, quên mật khẩu, đổi SĐT) | Không có khóa ngoại – tìm theo `PhoneNumber` / `Email` + `Type`; `ExpiredAt`, `IsUsed` |
| **RefreshTokens** | Refresh token theo phiên đăng nhập | `SessionId` = một máy; index `(AccountId, SessionId)`; `IsRevoked` |
| **DeviceTokens** | Token FCM để push | `Token` unique; `Platform` |
| **UserSportProfiles** | Môn yêu thích + trình độ tự đánh giá của Player | unique `(UserId, SportCategoryId)` khi chưa xóa |
| **OwnerVerifications** | Hồ sơ eKYC chủ sân (CCCD, selfie, giấy phép) | `Status`: PENDING / APPROVED / REJECTED; bản mới nhất là trạng thái hiện tại; `ReviewedById` (Admin, không có FK) |

---

## 4. Nhóm Cơ sở – Sân – Ca

```mermaid
erDiagram
    Accounts ||--o{ Facilities : "OwnerId"
    Facilities ||--o{ FacilityImages : "FacilityId"
    Facilities ||--o{ FacilityAmenities : "FacilityId"
    Amenities ||--o{ FacilityAmenities : "AmenityId"
    Facilities ||--o{ FacilityReviews : "FacilityId"
    Accounts ||--o{ FacilityReviews : "UserId"
    Facilities ||--o{ Courts : "FacilityId"
    SportCategories ||--o{ Courts : "CategoryId"
    Courts ||--o{ CourtSlots : "CourtId"
    Tournaments |o--o{ CourtSlots : "TournamentId (giữ khung giờ)"
```

| Bảng | Ý nghĩa | Cột đáng chú ý |
|---|---|---|
| **SportCategories** | Danh mục môn (master data, Admin quản lý) | `DefaultSlotMinutes` (thời lượng ca mặc định), `ScoringRule` (luật tính điểm giải: BADMINTON, FOOTBALL...), `SportType` (TEAM / RACKET / INDIVIDUAL, null = suy theo luật tính điểm), `Min/MaxTeamSize` (null = không giới hạn) |
| **Amenities** | Danh mục tiện ích (wifi, gửi xe...) | `IconCode` |
| **Facilities** | Cơ sở / cụm sân của 1 chủ sân | `Location` (Point); `Province`, `District`; `OpenTime/CloseTime`; `Status` ACTIVE/INACTIVE; `ApprovalStatus` PENDING/APPROVED/REJECTED + `RejectReason`; `IsLocked` + `LockedReason` (Admin khóa); `AutoGenerateSlots` |
| **FacilityImages** | Ảnh cơ sở | `IsThumbnail` |
| **FacilityAmenities** | Bảng nối nhiều-nhiều Cơ sở – Tiện ích | Khóa ghép, không có `Id` / `IsDeleted` |
| **FacilityReviews** | Đánh giá sao của người chơi cho cơ sở | `Rating` 1–5; `OwnerReply`; `IsHidden` (Admin ẩn) |
| **Courts** | Sân con, thuộc 1 cơ sở và 1 môn | `DefaultPrice`; `Status` ACTIVE/MAINTENANCE/INACTIVE; `TeamSize` (sân 5/7/11 người); `CourtType`, `IsIndoor`, `SurfaceType`, `MaxPlayers` |
| **CourtSlots** | Ca sân – đơn vị được đặt | `StartTime`, `EndTime`, `Price`; `Status` (Available / Locking / Booked / Maintenance / Reserved); `TournamentId` (ca nằm trong khung giờ giữ cho giải); **unique `(CourtId, StartTime)` khi chưa xóa** |

Quan hệ cần nhớ:
- `CourtSlot` **không có** cột trỏ tới booking; ngược lại `Bookings.CourtSlotId` trỏ tới ca. Một ca có thể có nhiều booking trong lịch sử (các đơn đã hủy) nhưng **tối đa 1 booking chưa hủy**.
- Ca giữ cho giải có 2 kiểu: ca thuộc khung giờ của giải (`CourtSlots.TournamentId`) hoặc ca được xếp cho một trận (`BracketMatches.CourtSlotId`). Cả hai đều có `Status = Reserved`.
- Xóa `Tournaments` → `CourtSlots.TournamentId` về null (`SetNull`).

---

## 5. Nhóm Đặt sân

```mermaid
erDiagram
    CourtSlots ||--o{ Bookings : "CourtSlotId"
    Accounts ||--o{ Bookings : "HostId (người đặt)"
    Bookings ||--o{ BookingParticipants : "BookingId"
    Accounts ||--o{ BookingParticipants : "UserId"
    Bookings ||--o| BookingCancellations : "BookingId (unique)"
    Accounts ||--o{ BookingCancellations : "CancelledBy"
```

| Bảng | Ý nghĩa | Cột đáng chú ý |
|---|---|---|
| **Bookings** | 1 đơn = 1 ca sân. Đặt nhiều ca liên tiếp = nhiều đơn | `HostId` người đặt (đơn vãng lai không có tài khoản thì là chủ sân); `TotalAmount` (= giá ca); `Status` PENDING/PAID/CHECKED_IN/CANCELLED; `PaymentDeadline` (đơn chia tiền); `DynamicQRCode` (đơn vãng lai: `WALKIN|tên|sđt|ghi chú`); **sổ tiền**: `PaidAmount` (tổng đã trả), `RefundedAmount` (tổng đã hoàn), `OwnerEarning` (chủ sân đã nhận), `PlatformFee`, `SettledAt` (đã chốt tiền); `ReminderSentAt` |
| **BookingParticipants** | Người góp tiền / có vé của đơn (người đặt luôn có 1 dòng) | `AmountContributed`; `PaymentStatus` PENDING/HELD/RELEASED/REFUNDED (vãng lai: PAID); `QrCode` (vé tĩnh `BK-...`); `IsCheckedIn`. Người đặt "trả nốt" cho bạn thì có thêm 1 dòng thứ hai của chính người đặt |
| **BookingCancellations** | Biên bản hủy đơn (tối đa 1 / đơn) | `CancelledBy` (người hủy: khách / chủ sân / Admin / người đặt khi hệ thống tự hủy); `Reason`; `RefundAmount`; `PenaltyAmount` (phí hủy chủ sân giữ). Khiếu nại được hoàn sau khi hủy thì cập nhật dòng này |

Bất biến: `PaidAmount − RefundedAmount` = tiền thật sự thuộc về chủ sân (trước phí); `OwnerEarning = (PaidAmount − RefundedAmount) − PlatformFee` sau khi chốt.

---

## 6. Nhóm Ví – Tài chính

```mermaid
erDiagram
    Accounts ||--|| Wallets : "UserId"
    Wallets ||--o{ Transactions : "WalletId"
    Transactions ||--o{ PaymentGatewayLogs : "TransactionId"
    Accounts ||--o{ WithdrawalRequests : "UserId"
    PromotionPackages ||--o{ Promotions : "PackageId"
    Accounts ||--o{ Promotions : "OwnerId"
```

| Bảng | Ý nghĩa | Cột đáng chú ý |
|---|---|---|
| **Wallets** | Ví, 1–1 với tài khoản | `Balance` (khả dụng), `FrozenBalance` (đang tạm giữ). `UserId` unique |
| **Transactions** | Sổ giao dịch – mọi biến động số dư | `Type` (DEPOSIT/FREEZE/PAYOUT/REFUND/RELEASE); `Status` (chuỗi cho biết nghiệp vụ, xem bảng dưới); `Amount` luôn dương; `ReferenceId` (đơn / kèo / giải / yêu cầu rút – không có FK); `ExternalRef` (orderCode PayOS, unique khi khác null); `Note` |
| **PaymentGatewayLogs** | Payload thô webhook PayOS (đối soát) | `Gateway`, `RawPayload` jsonb |
| **WithdrawalRequests** | Yêu cầu rút tiền | `Status` PENDING/COMPLETED/REJECTED/CANCELLED; thông tin ngân hàng; `BankTransactionRef`; `ProcessedById` (Admin, không FK) |
| **PromotionPackages** | Gói đẩy tin Admin tạo | `TargetType` FACILITY / TOURNAMENT; `DurationDays`; `Price`; `IsActive` |
| **Promotions** | Lượt mua gói của chủ sân | `TargetType` + `TargetId` (cơ sở / giải, không FK); `StartAt`, `EndAt`; index `(TargetType, TargetId, EndAt)` |
| **SystemSettings** | Cấu hình key–value Admin chỉnh | Khóa `Key`. 152 key trong `RuntimeSettings.Definitions`; chỉ key Admin đã sửa mới có dòng trong bảng |

### Transactions: sổ giao dịch

`ReferenceId` cho biết giao dịch thuộc về cái gì. Cặp `Type + Status` cho biết nghiệp vụ (nguồn: `WalletTransactionDisplay.cs`):

| Type | Status | Nghiệp vụ | ReferenceId | Balance |
|---|---|---|---|---|
| DEPOSIT | `PENDING_PAYMENT` / `SUCCESS` / `CANCELLED` / `EXPIRED` / `FAILED` | Nạp tiền PayOS (chỉ `SUCCESS` cộng tiền) | – (`ExternalRef` = orderCode) | + khi SUCCESS |
| FREEZE | `BOOKING_HOLD` | Giữ tiền đặt sân | BookingId | − |
| RELEASE | `BOOKING_RELEASE` | Tiền giữ của người trả chuyển cho chủ sân | BookingId | 0 |
| DEPOSIT | `BOOKING_EARNING` | Chủ sân nhận tiền đơn (sau phí) | BookingId | + |
| PAYOUT | `BOOKING_CLAWBACK` | Chủ sân bị trừ lại khi hoàn tiền sau chốt | BookingId | − |
| REFUND | `REFUNDED`, `REFUNDED_BY_OWNER`, `REFUNDED_BY_ADMIN`, `REFUNDED_BY_ADMIN_REPORT`, `SPLIT_EXPIRED`, `SPLIT_RESHARE`, `LFG_EXPIRED`, `LFG_HOST_CANCEL`... | Hoàn tiền đơn đặt sân | BookingId | + |
| FREEZE | `LFG_HOLD` | Giữ tiền suất kèo trong ví người nhận suất | LfgCardId | − |
| RELEASE / DEPOSIT | `LFG_RELEASE` | Tiền giữ chuyển cho chủ kèo (RELEASE ở ví người chơi, DEPOSIT ở ví chủ kèo) | LfgCardId | 0 / + |
| REFUND / PAYOUT | `LFG_REFUND` | Hoàn tiền suất (REFUND cho người chơi; PAYOUT trừ lại chủ kèo nếu tiền đã chuyển) | LfgCardId | + / − |
| DEPOSIT / PAYOUT | `LFG_JOIN` | Dữ liệu cũ (trước khi có tạm giữ): trả thẳng cho chủ kèo | LfgCardId | + / − |
| FREEZE | `SUCCESS` | Giữ lệ phí giải | TournamentId (bảng) | − |
| REFUND | `SUCCESS` | Hoàn lệ phí giải | TournamentId | + |
| RELEASE / DEPOSIT | `TOURNAMENT_FEE` | Lệ phí chuyển cho chủ sân khi bảng kết thúc | TournamentId | 0 / + |
| FREEZE | `PRIZE_FUND` | Giữ quỹ thưởng từ ví chủ sân | TournamentId | − |
| RELEASE | `PRIZE_PAYOUT` | Quỹ thưởng chi ra | TournamentId | 0 |
| PAYOUT | `PRIZE_1ST`, `PRIZE_2ND` | Người thắng **nhận** thưởng (ngoại lệ: PAYOUT nhưng là tiền vào) | TournamentId | + |
| REFUND | `PRIZE_FUND_RETURN` | Trả chủ sân phần quỹ thưởng không dùng | TournamentId | + |
| FREEZE | `WITHDRAW_HOLD` | Giữ tiền yêu cầu rút | WithdrawalRequestId | − |
| RELEASE | `WITHDRAWN` | Đã chuyển khoản ra ngân hàng | WithdrawalRequestId | 0 |
| REFUND | `WITHDRAW_REJECTED` / `WITHDRAW_CANCELLED` | Rút tiền bị từ chối / tự hủy | WithdrawalRequestId | + |
| PAYOUT | `PROMOTION` | Mua gói đẩy tin | PromotionId | − |
| DEPOSIT / PAYOUT | `ADMIN_ADJUST` | Admin cộng / trừ tiền | – | + / − |

> Khi thêm nghiệp vụ tiền mới: thêm cặp `Type/Status` vào `WalletTransactionDisplay` (mô tả + `BalanceChange`) và kiểm tra `WalletReconciliationService` vẫn đúng.

---

## 7. Nhóm Ghép kèo LFG

```mermaid
erDiagram
    Bookings ||--o{ LfgCards : "BookingId"
    Accounts ||--o{ LfgCards : "HostId (chủ kèo)"
    Teams |o--o{ LfgCards : "TeamId"
    LfgCards ||--o{ LfgParticipants : "LfgCardId (cascade)"
    Accounts |o--o{ LfgParticipants : "UserId"
    Teams |o--o{ LfgParticipants : "TeamId"
    LfgCards ||--o{ LfgCancelRequests : "LfgCardId"
    Accounts ||--o{ LfgCancelRequests : "RequestedById"
    LfgCancelRequests ||--o{ LfgCancelVotes : "RequestId"
    Accounts ||--o{ LfgCancelVotes : "UserId"
```

| Bảng | Ý nghĩa | Cột đáng chú ý |
|---|---|---|
| **LfgCards** | Kèo tìm người. Gắn với **đơn đặt sân của chủ kèo** | `BookingId` (chủ kèo đã trả 100% tiền sân qua đơn này); `TotalSlots` (số suất ngoài chủ kèo), `SlotsNeeded` (còn trống); `PricePerPerson`; `SideSize` (kèo đối kháng NvN); `SkillLevelTag`; `Status` PENDING/FILLED/CANCELLED; `CancelReason`; `RequireApproval` (hiện luôn false) |
| **LfgParticipants** | Người trong kèo (không gồm chủ kèo – chủ kèo nằm ở `BookingParticipants`) | `Status` (PENDING/ACCEPTED/REJECTED/LEFT/REMOVED/CANCELLED/INVITED/DECLINED); `PaymentStatus` HELD/RELEASED/REFUNDED; `AmountPaid` (gồm cả phần trả hộ bạn); `Side` A/B; `InvitedById` (ai mời – người đại diện chịu Fair Play), `PaidById` (ai trả hộ); `InviteExpiresAt`; `QrCode` (`LFG-...`); `IsCheckedIn`; `SettledAt` |
| **LfgCancelRequests** | Yêu cầu hủy kèo đã chốt (cần mọi người đồng ý) | `Status` PENDING/APPROVED/REJECTED/EXPIRED; `ExpiresAt`; index `(LfgCardId, Status)` |
| **LfgCancelVotes** | Phiếu đồng ý / không đồng ý | unique `(RequestId, UserId)`; `Approve` |

Lưu ý: một người có tối đa 1 dòng `LfgParticipants` cho 1 kèo – rời rồi nhận lại thì **dùng lại dòng cũ** (đổi `Status`).

---

## 8. Nhóm Đội

```mermaid
erDiagram
    Accounts ||--o{ Teams : "CreatedById (đội trưởng)"
    Teams ||--o{ TeamMembers : "TeamId (cascade)"
    Accounts ||--o{ TeamMembers : "AccountId"
    Teams ||--o{ TeamInvitations : "TeamId"
    Accounts ||--o{ TeamInvitations : "InviteeId / InvitedById"
```

| Bảng | Ý nghĩa | Cột đáng chú ý |
|---|---|---|
| **Teams** | Đội | `CreatedById` = đội trưởng; `IsLocked` (Admin khóa); xóa mềm = giải tán. Đội ghép đôi ngẫu nhiên trong giải cũng là 1 dòng ở đây |
| **TeamMembers** | Thành viên (gồm đội trưởng) | `JoinedAt` |
| **TeamInvitations** | Lời mời vào đội | `Status` PENDING/ACCEPTED/DECLINED/CANCELLED (EXPIRED suy ra từ `ExpiresAt`); index `(InviteeId, Status)` |

---

## 9. Nhóm Giải đấu

```mermaid
erDiagram
    Facilities ||--o{ Tournaments : "FacilityId"
    Tournaments |o--o{ Tournaments : "ParentTournamentId (giải mẹ - bảng)"
    Tournaments ||--o{ TournamentPrizes : "TournamentId"
    Tournaments ||--o{ TournamentParticipants : "TournamentId"
    Accounts |o--o{ TournamentParticipants : "UserId"
    Teams |o--o{ TournamentParticipants : "TeamId"
    Tournaments ||--o{ BracketMatches : "TournamentId"
    TournamentParticipants |o--o{ BracketMatches : "Participant1Id / Participant2Id / WinnerId"
    CourtSlots |o--o{ BracketMatches : "CourtSlotId"
    BracketMatches ||--o{ MatchScoreDetails : "BracketMatchId"
```

| Bảng | Ý nghĩa | Cột đáng chú ý |
|---|---|---|
| **Tournaments** | Cả **giải mẹ** (`ParentTournamentId` null) và **bảng đấu** (có `ParentTournamentId`) | `CategoryId` (môn – **không có FK**); `CategoryType` SINGLES/PREMADE_TEAMS/RANDOM_DOUBLES (giải mẹ để SINGLES giả); `MaxParticipants`, `EntryFee` (của bảng); `StartDate`, `EndDate`, `RegistrationDeadline`; `Status` OPEN/IN_PROGRESS/FINISHED/CANCELLED; `PrizeFundAmount` / `PrizePaidAmount` / `SettledAt` (sổ tiền thưởng); `Min/MaxTeamSize`; `IsLocked` (Admin); `CancelledAt`, `CancelReason` |
| **TournamentPrizes** | Giải thưởng của bảng | `Position` (`1st`, `2nd`, ... – chỉ 1st / 2nd được trả tự động), `RewardAmount` |
| **TournamentParticipants** | Suất thi đấu. Đấu đơn: 1 dòng / người (`UserId`). Đấu đội: mỗi đội có dòng gắn `TeamId` (người đăng ký là `UserId`) | `PaymentStatus` PAID/REFUNDED/CHECKED_IN; `QrCode` (`TN-...`); `IsCheckedIn` |
| **BracketMatches** | Trận trong sơ đồ loại trực tiếp | `MatchIndex` (1 = chung kết; thắng trận `i` lên trận `i/2`, `i` chẵn vào vị trí 1, lẻ vào vị trí 2); `RoundName`; `Participant1Id`, `Participant2Id`, `WinnerId` → `TournamentParticipants.Id`; `CourtSlotId` (ca đấu, tùy chọn); `Status` PENDING/SCHEDULED/FINISHED |
| **MatchScoreDetails** | Tỉ số từng hiệp / ván / set | `SetNumber` (99 = loạt sút luân lưu), `ScoreP1`, `ScoreP2` |

---

## 10. Nhóm Check-in và Fair Play

```mermaid
erDiagram
    Facilities ||--o{ CheckInLogs : "FacilityId"
    BookingParticipants |o--o{ CheckInLogs : "BookingParticipantId"
    LfgParticipants |o--o{ CheckInLogs : "LfgParticipantId"
    TournamentParticipants |o--o{ CheckInLogs : "TournamentParticipantId"
    Accounts ||--o{ FairPlayRatings : "ReviewerId / RevieweeId"
    Accounts ||--o{ FairPlayAdjustments : "UserId"
```

| Bảng | Ý nghĩa | Cột đáng chú ý |
|---|---|---|
| **CheckInLogs** | Mỗi lượt check-in tại sân. **Đúng 1** trong 3 cột vé được đặt: `BookingParticipantId` / `LfgParticipantId` / `TournamentParticipantId` | `CheckedInAt`; `CheckedOutAt` + `CheckOutType` AUTO/OWNER/MATCH_END; index `CheckedOutAt` (job quét lượt còn mở). Một lượt có `CheckOutType = OWNER` nghĩa là chủ sân đã kết thúc ca → chặn check-in thêm |
| **FairPlayRatings** | Người chơi chấm sao nhau sau trận | `ContextId` = LfgCardId **hoặc** BookingId (không FK); `Score` 1–5; `IsHidden` (Admin ẩn, không tính điểm) |
| **FairPlayAdjustments** | Lịch sử mọi lần cộng / trừ điểm Fair Play | `Delta`, `ScoreAfter`; `Source` ADMIN/REPORT/RATING/NO_SHOW/LATE/CANCEL/RECOVERY/RED_CARD; `ReferenceId` (kèo / đơn / báo cáo); `CreatedById` (Admin) |
| **FairPlayContextSettlements** | Đánh dấu job Fair Play đã xử lý 1 trận (tránh chạy lặp) | `ContextId` unique; `ContextType` LFG/BOOKING; `ReminderSentAt`, `NoShowProcessedAt`, `RatingsSettledAt` |

`Accounts.FairPlayScore` = điểm hiện tại; `FairPlayAdjustments` = lịch sử. Luôn đổi điểm qua `FairPlayRules.ApplyAsync` để 2 nơi khớp nhau.

---

## 11. Nhóm Cộng đồng

```mermaid
erDiagram
    Accounts ||--o{ CommunityPosts : "AuthorId"
    SportCategories |o--o{ CommunityPosts : "SportCategoryId"
    LfgCards |o--o{ CommunityPosts : "LfgCardId (chia sẻ kèo)"
    Tournaments |o--o{ CommunityPosts : "TournamentId (chia sẻ giải)"
    CommunityPosts ||--o{ PostComments : "PostId (cascade)"
    PostComments |o--o{ PostComments : "ParentCommentId"
    CommunityPosts ||--o{ PostReactions : "PostId (cascade)"
    Accounts ||--o{ PostReactions : "UserId"
```

| Bảng | Ý nghĩa | Cột đáng chú ý |
|---|---|---|
| **CommunityPosts** | Bài viết | `MediaUrls` jsonb; `IsHidden` + `HiddenReason` (Admin ẩn); `LfgCardId` / `TournamentId` / `SportCategoryId` về null khi bản gốc bị xóa (`SetNull`) |
| **PostComments** | Bình luận, lồng 1 cấp | `ParentCommentId` (null = bình luận gốc); `IsHidden` |
| **PostReactions** | Lượt thích | unique `(PostId, UserId)` |

---

## 12. Nhóm Hệ thống

```mermaid
erDiagram
    Accounts ||--o{ NotificationLogs : "UserId"
    Accounts ||--o{ NotificationBroadcasts : "CreatedById"
    Accounts ||--o{ SystemReports : "ReporterId / TargetUserId / ResolvedByAdminId"
    Bookings |o--o{ SystemReports : "BookingId"
    Facilities |o--o{ SystemReports : "FacilityId"
    Accounts |o--o{ AuditLogs : "UserId"
```

| Bảng | Ý nghĩa | Cột đáng chú ý |
|---|---|---|
| **NotificationLogs** | Hộp thư thông báo của từng người | `Type` (BOOKING/LFG/TEAM/TOURNAMENT/REVIEW/COMMUNITY/WALLET/REPORT/SYSTEM); `ReferenceType` + `ReferenceId` (FE mở đúng màn hình); `MatchId` (trận được nhắc tới); `BroadcastId` (nếu từ đợt gửi của Admin, không FK); `IsRead`, `ReadAt`; index `(UserId, IsRead, CreatedAt)` |
| **NotificationBroadcasts** | Đợt thông báo hệ thống Admin gửi | `Target` ALL / EVERYONE (kể cả Admin khác) / theo role / danh sách (`TargetUserIds` jsonb); `Status` SCHEDULED/SENT/CANCELLED/RECALLED; `ScheduledAt`, `SentAt`, `RecipientCount`, `RecalledAt` |
| **PolicyDocuments** | Văn bản chính sách công khai (file PDF) | `Type` TERMS / PRIVACY (mỗi loại chỉ 1, unique index có điều kiện) / OTHER; `Title`, `FileUrl`. Không FK. Link bản cũ nằm trong `AuditLogs` |
| **SystemReports** | Khiếu nại / báo cáo | `TargetType` BOOKING/FACILITY/USER/COMMUNITY_POST; `BookingId`, `FacilityId`, `TargetUserId` (FK), `TargetObjectId` (bài viết / kèo, không FK); `RequestedRefundPercentage`; phần chủ sân: `OwnerResponse`, `OwnerEvidenceUrls`; phần Admin: `AdminNote`, `ResolvedByAdminId`, `AppliedRefundPercentage`, `RefundedAmount`; `Status` |
| **AuditLogs** | Nhật ký thay đổi dữ liệu (tự động) | `TableName`, `Action` (Added/Modified/Deleted), `OldValues`, `NewValues` jsonb. Phần lớn `UserId` null (interceptor không biết ai thao tác); một số luồng (xử lý khiếu nại) tự ghi kèm `UserId` |

---

## 13. Nhóm Trợ lý AI

| Bảng | Ý nghĩa | Cột đáng chú ý |
|---|---|---|
| **AiChatSessions** | Phiên chat của 1 người dùng | `UserId`; `BookingId` (tùy chọn); `SessionTitle` |
| **AiPromptLogs** | Từng tin nhắn trong phiên | `Sender` USER/BOT; `Message`; `IntentExtracted` jsonb (ý định Gemini trích ra). Tin BOT: `IsUnanswered` (không có thông tin để trả lời), `AnswerEntryId` (câu soạn sẵn đã dùng, không FK), `Feedback` LIKE / DISLIKE, `ReviewedAt` (Admin đã xử lý) |
| **AiKnowledgeEntries** | Nội dung Admin quản lý cho trợ lý AI | `Kind` KNOWLEDGE (kiến thức) / ANSWER (câu trả lời soạn sẵn) / GREETING (lời chào) / SUGGESTION (câu gợi ý); `Title`, `Content` (chèn số liệu bằng `{{Key}}`); `IsActive`, `DisplayOrder`; `DefaultKey` (nội dung có sẵn của hệ thống, unique). Không FK |

---

## 14. Tham chiếu "mềm" (không có khóa ngoại)

Các cột sau chứa Id của bảng khác nhưng **không có FK** trong DB (đa hình hoặc chỉ để ghi nhận). Khi join phải tự đảm bảo đúng bảng:

| Cột | Trỏ tới |
|---|---|
| `Transactions.ReferenceId` | `Bookings` / `LfgCards` / `Tournaments` / `WithdrawalRequests` / `Promotions` (tùy `Type + Status`, xem mục 6) |
| `FairPlayRatings.ContextId`, `FairPlayContextSettlements.ContextId` | `LfgCards.Id` hoặc `Bookings.Id` |
| `FairPlayAdjustments.ReferenceId` | Kèo / đơn / báo cáo gây ra thay đổi điểm |
| `NotificationLogs.ReferenceId` | Theo `ReferenceType` (BOOKING, LFG_CARD, TEAM, TEAM_INVITATION, TOURNAMENT, FACILITY_REVIEW, FACILITY, COMMUNITY_POST, REPORT, WALLET, POLICY = `PolicyDocuments.Id`) |
| `NotificationLogs.MatchId` | `BracketMatches.Id` (thông báo giải đấu nói về đúng 1 trận) |
| `NotificationLogs.BroadcastId` | `NotificationBroadcasts.Id` |
| `NotificationBroadcasts.ReferenceId` | Theo `ReferenceType` |
| `Promotions.TargetId` | `Facilities.Id` hoặc `Tournaments.Id` (theo `TargetType`) |
| `SystemReports.TargetObjectId` | `CommunityPosts.Id` / `LfgCards.Id`... |
| `Tournaments.CategoryId` | `SportCategories.Id` |
| `LfgParticipants.InvitedById`, `PaidById` | `Accounts.Id` |
| `Facilities.ReviewedById`, `LockedById`; `Teams.LockedById`; `FacilityReviews.HiddenById`; `OwnerVerifications.ReviewedById`; `WithdrawalRequests.ProcessedById`; `FairPlayAdjustments.CreatedById`; `SystemSettings.UpdatedById` | `Accounts.Id` (Admin thao tác) |
| `RefreshTokens.SessionId` | Id phiên (không phải bảng) |

---

## 15. Bảng giá trị trạng thái

| Bảng.Cột | Giá trị | Ghi chú |
|---|---|---|
| `Bookings.Status` | PENDING, PAID, CHECKED_IN, CANCELLED | PENDING chỉ dùng cho đơn chia tiền chờ góp. Hết giờ không đổi trạng thái; xem `SettledAt` |
| `BookingParticipants.PaymentStatus` | PENDING, HELD, RELEASED, REFUNDED, PAID | PAID: đơn vãng lai (tiền mặt) |
| `CourtSlots.Status` | Available, Locking, Booked, Maintenance, Reserved | Lưu đúng chữ hoa/thường như enum C# |
| `Courts.Status` | ACTIVE, MAINTENANCE, INACTIVE | |
| `Facilities.Status` | ACTIVE, INACTIVE | |
| `Facilities.ApprovalStatus` | PENDING, APPROVED, REJECTED | |
| `LfgCards.Status` | PENDING (đang gom), FILLED (đủ), CANCELLED | Kèo đã diễn ra vẫn là FILLED/PENDING; xem giờ ca |
| `LfgParticipants.Status` | PENDING, ACCEPTED, REJECTED, LEFT, REMOVED, CANCELLED, INVITED, DECLINED | Chỉ ACCEPTED là đang trong kèo; INVITED là đang được giữ chỗ |
| `LfgParticipants.PaymentStatus` | PENDING, HELD, RELEASED, REFUNDED | |
| `LfgCancelRequests.Status` | PENDING, APPROVED, REJECTED, EXPIRED | |
| `TeamInvitations.Status` | PENDING, ACCEPTED, DECLINED, CANCELLED | |
| `Tournaments.Status` | OPEN, IN_PROGRESS, FINISHED, CANCELLED | |
| `Tournaments.CategoryType` | SINGLES, PREMADE_TEAMS, RANDOM_DOUBLES | |
| `TournamentParticipants.PaymentStatus` | PENDING, PAID, REFUNDED, CHECKED_IN | |
| `BracketMatches.Status` | PENDING (chưa đủ 2 bên), SCHEDULED, FINISHED | |
| `CheckInLogs.CheckOutType` | AUTO, OWNER, MATCH_END (null = đang trong sân) | |
| `Transactions.Type` | DEPOSIT, FREEZE, PAYOUT, REFUND, RELEASE | |
| `WithdrawalRequests.Status` | PENDING, COMPLETED, REJECTED, CANCELLED | |
| `OwnerVerifications.Status` | PENDING, APPROVED, REJECTED | |
| `SystemReports.Status` | PENDING, OWNER_RESPONDED, RESOLVED_REFUNDED, RESOLVED_NO_REFUND, REJECTED, WITHDRAWN | |
| `SystemReports.TargetType` | BOOKING, FACILITY, USER, COMMUNITY_POST | |
| `OtpVerifications.Type` | REGISTER, FORGOT_PASSWORD, CHANGE_PHONE | |

---

## 16. Ma trận Tính năng × Bảng

**Đ** = đọc, **G** = ghi (thêm / sửa). Service chính trong ngoặc.

### Tài khoản, hồ sơ

| Tính năng | Bảng |
|---|---|
| Đăng ký (`AuthService`) | G: Accounts, Wallets, UserSportProfiles, OtpVerifications · Đ: Roles, SportCategories |
| Đăng nhập / refresh / đăng xuất | Đ/G: Accounts, RefreshTokens · G: DeviceTokens (đăng xuất) |
| Đăng nhập Google / Facebook | Đ/G: Accounts, Wallets, RefreshTokens |
| Quên mật khẩu, OTP | G: OtpVerifications, Accounts, RefreshTokens |
| Hồ sơ, đổi avatar, xóa tài khoản | G: Accounts, RefreshTokens, DeviceTokens |
| eKYC chủ sân (`UserProfileService`) | G: OwnerVerifications · Admin duyệt: G OwnerVerifications |
| Admin quản lý tài khoản (`AccountService`) | G: Accounts, RefreshTokens · Đ: Wallets |

### Cơ sở và sân

| Tính năng | Bảng |
|---|---|
| Tìm sân (`FacilityService`) | Đ: Facilities, Courts, CourtSlots, SportCategories, FacilityImages, FacilityAmenities, Amenities, FacilityReviews, Promotions |
| Tạo / sửa / đóng cơ sở | G: Facilities, FacilityImages, FacilityAmenities, Courts, CourtSlots · Đ: OwnerVerifications, Bookings, Tournaments |
| Admin duyệt / khóa cơ sở (`AdminFacilityService`) | G: Facilities, Bookings, BookingCancellations, BookingParticipants, Wallets, Transactions, NotificationLogs |
| Sân con (`CourtService`) | G: Courts, CourtSlots · Đ: Bookings, BracketMatches, SportCategories |
| Sinh ca / sửa ca / job tự sinh ca (`CourtSlotService`) | G: CourtSlots · Đ: Courts, Facilities, SportCategories, Bookings, BracketMatches, Tournaments |
| Master data (`AdminMasterDataService`) | G: SportCategories, Amenities |

### Đặt sân

| Tính năng | Bảng |
|---|---|
| Đặt sân / chia tiền / góp tiền / trả nốt (`BookingService`) | G: Bookings, BookingParticipants, CourtSlots, Wallets, Transactions, NotificationLogs · Đ: Courts, Facilities, Accounts |
| Hủy đơn (khách / chủ sân / Admin) | G: Bookings, BookingCancellations, BookingParticipants, CourtSlots, Wallets, Transactions, LfgCards, LfgParticipants, NotificationLogs |
| Đơn vãng lai | G: Bookings, BookingParticipants, CourtSlots, CheckInLogs |
| Xem đơn của tôi / của cơ sở / Admin thống kê | Đ: Bookings, BookingParticipants, CourtSlots, Courts, Facilities, Accounts, LfgCards, LfgParticipants, BookingCancellations |
| Job chốt tiền đơn (`BookingSettlementService.SettleDueAsync`) | G: Bookings, BookingParticipants, Wallets, Transactions · Đ: SystemSettings |
| Job hủy đơn chia tiền quá hạn | G: Bookings, BookingCancellations, BookingParticipants, CourtSlots, Wallets, Transactions |
| Job nhắc giờ chơi (`BookingReminderService`) | G: Bookings (`ReminderSentAt`), NotificationLogs · Đ: BookingParticipants, LfgParticipants |

### Check-in

| Tính năng | Bảng |
|---|---|
| Quét QR / điểm danh thủ công (`CheckInService`) | G: CheckInLogs, BookingParticipants, Bookings, LfgParticipants, TournamentParticipants, Wallets, Transactions (LFG), Accounts + FairPlayAdjustments (trễ) · Đ: Facilities, LfgCards |
| Kết thúc ca sớm, job tự check-out | G: CheckInLogs |
| Lịch sử check-in | Đ: CheckInLogs + các bảng vé, Facilities, Courts, SportCategories, Tournaments, TeamMembers |

### LFG

| Tính năng | Bảng |
|---|---|
| Tạo kèo (`LfgService`) | G: Bookings, BookingParticipants, CourtSlots, Wallets, Transactions (qua đặt sân), LfgCards, LfgParticipants (bạn mang theo) · Đ: Accounts, SystemSettings, Courts, SportCategories |
| Tìm / xem kèo | Đ: LfgCards, LfgParticipants, Bookings, CourtSlots, Courts, Facilities, Accounts |
| Nhận suất / xác nhận lời mời / rời kèo / loại người | G: LfgParticipants, LfgCards, Wallets, Transactions, Accounts + FairPlayAdjustments (hủy sát giờ) |
| Hủy kèo / yêu cầu hủy / bỏ phiếu | G: LfgCards, LfgParticipants, LfgCancelRequests, LfgCancelVotes, Bookings, BookingCancellations, CourtSlots, Wallets, Transactions, Accounts, FairPlayAdjustments |
| Job hủy kèo chưa đủ người / nhả lời mời quá hạn | G: LfgCards, LfgParticipants, Bookings, BookingCancellations, CourtSlots, Wallets, Transactions |
| Job chuyển tiền cho chủ kèo (`LfgSettlementService`) | G: LfgParticipants, Wallets, Transactions · Đ: LfgCards, Bookings, SystemReports |
| Admin LFG (`AdminLfgService`) | Đ: LfgCards, LfgParticipants, Transactions · G: như hủy kèo / hủy đơn |

### Fair Play

| Tính năng | Bảng |
|---|---|
| Chấm sao người chơi cùng | G: FairPlayRatings · Đ: LfgCards, LfgParticipants, BookingParticipants, Bookings, FairPlayContextSettlements |
| Job Fair Play (`FairPlayService`) | G: Accounts, FairPlayAdjustments, FairPlayContextSettlements, NotificationLogs · Đ: FairPlayRatings, LfgCards, LfgParticipants, Bookings, BookingParticipants |
| Admin Fair Play (`AdminFairPlayService`) | G: Accounts (điểm, cấm), FairPlayAdjustments, FairPlayRatings (ẩn), SystemSettings (ngưỡng) |

### Đội, giải

| Tính năng | Bảng |
|---|---|
| Đội (`TeamService`, `AdminTeamService`) | G: Teams, TeamMembers, TeamInvitations · Đ: TournamentParticipants, Tournaments |
| Tạo / sửa / hủy / xóa giải (`TournamentService`) | G: Tournaments, TournamentPrizes, Wallets, Transactions, CourtSlots · Đ: Facilities |
| Giữ khung giờ sân cho giải (`TournamentCourtService`) | G: CourtSlots · Đ: BracketMatches, Bookings |
| Đăng ký / rút đăng ký | G: TournamentParticipants, Wallets, Transactions · Đ: Teams, TeamMembers |
| Ghép đôi ngẫu nhiên | G: Teams, TeamMembers, TournamentParticipants |
| Sinh nhánh, xếp ca trận | G: BracketMatches, Tournaments, CourtSlots |
| Nhập tỉ số, trao giải, quyết toán | G: MatchScoreDetails, BracketMatches, Tournaments, Wallets, Transactions, CheckInLogs, CourtSlots, NotificationLogs · Đ: TournamentPrizes, SportCategories, TeamMembers |
| Admin giải (`AdminTournamentService`) | G: Tournaments (khóa) · Đ: TournamentParticipants, BracketMatches |

### Tiền

| Tính năng | Bảng |
|---|---|
| Xem ví / lịch sử giao dịch (`WalletService`) | Đ: Wallets, Transactions |
| Nạp tiền PayOS, webhook, job hết hạn | G: Transactions, PaymentGatewayLogs, Wallets, NotificationLogs |
| Rút tiền (`WithdrawalService`) | G: WithdrawalRequests, Wallets, Transactions · Đ: Accounts |
| Gói đẩy tin (`PromotionService`) | G: PromotionPackages (Admin), Promotions, Wallets, Transactions |
| Thu nhập chủ sân, dashboard chủ sân | Đ: Bookings, CourtSlots, Courts, Facilities, Tournaments, Transactions |
| Admin ví, điều chỉnh, đối soát (`AdminWalletService`, `WalletReconciliationService`) | Đ/G: Wallets, Transactions · Đ: Bookings, BookingParticipants, LfgParticipants, Tournaments, WithdrawalRequests |
| Phí nền tảng | Đ/G: SystemSettings |

### Khác

| Tính năng | Bảng |
|---|---|
| Khiếu nại (`ReportService`) | G: SystemReports, Bookings, BookingCancellations, BookingParticipants, CourtSlots, Wallets, Transactions, Accounts, FairPlayAdjustments, CommunityPosts, AuditLogs, NotificationLogs |
| Đánh giá cơ sở (`FacilityReviewService`, Owner/Admin) | G: FacilityReviews · Đ: CheckInLogs, Bookings, Facilities |
| Cộng đồng (`CommunityService`) | G: CommunityPosts, PostComments, PostReactions · Đ: LfgCards, Tournaments, SportCategories, Accounts |
| Thông báo (`NotificationService`) | G: NotificationLogs · Đ: Accounts (`DisabledNotificationTypes`), DeviceTokens |
| Thông báo hệ thống (`AdminNotificationService`) | G: NotificationBroadcasts, NotificationLogs · Đ: Accounts |
| Văn bản chính sách (`PolicyDocumentService`) | G: PolicyDocuments, NotificationBroadcasts, AuditLogs |
| Trợ lý AI (`AiAssistantService`) | G: AiChatSessions, AiPromptLogs · Đ: AiKnowledgeEntries, SystemSettings, Facilities, Courts, CourtSlots, SportCategories, LfgCards |
| Admin quản lý trợ lý AI (`AiKnowledgeService`) | G: AiKnowledgeEntries, AiPromptLogs (`ReviewedAt`), AuditLogs · Đ: SystemSettings, AiChatSessions |
| Dashboard Admin | Đ: hầu hết các bảng |
| Mọi thao tác ghi | G: AuditLogs (tự động) |

---

## 17. Truy vấn mẫu hay dùng

Tên bảng / cột trong PostgreSQL có chữ hoa nên phải đặt trong ngoặc kép.

```sql
-- Đơn đã chơi xong mà không ai check-in (khách không tới)
SELECT b."Id", b."HostId", s."StartTime", b."OwnerEarning"
FROM "Bookings" b JOIN "CourtSlots" s ON s."Id" = b."CourtSlotId"
WHERE NOT b."IsDeleted" AND b."Status" = 'PAID' AND b."SettledAt" IS NOT NULL
  AND NOT EXISTS (SELECT 1 FROM "BookingParticipants" p
                  WHERE p."BookingId" = b."Id" AND p."IsCheckedIn");

-- Lịch sử tiền của 1 đơn (người trả, chủ sân)
SELECT w."UserId", t."Type", t."Status", t."Amount", t."CreatedAt"
FROM "Transactions" t JOIN "Wallets" w ON w."Id" = t."WalletId"
WHERE t."ReferenceId" = '<bookingId>' ORDER BY t."CreatedAt";

-- Ca của 1 sân con trong 1 ngày (giờ VN) kèm đơn đang hiệu lực
SELECT s."StartTime" AT TIME ZONE 'Asia/Ho_Chi_Minh' AS gio, s."Status", b."Id" AS booking, b."Status"
FROM "CourtSlots" s
LEFT JOIN "Bookings" b ON b."CourtSlotId" = s."Id" AND b."Status" <> 'CANCELLED' AND NOT b."IsDeleted"
WHERE s."CourtId" = '<courtId>' AND NOT s."IsDeleted"
  AND (s."StartTime" AT TIME ZONE 'Asia/Ho_Chi_Minh')::date = '2026-11-01'
ORDER BY s."StartTime";

-- Người đang trong kèo và tình trạng tiền
SELECT p."UserId", p."Status", p."PaymentStatus", p."AmountPaid", p."IsCheckedIn", p."Side"
FROM "LfgParticipants" p WHERE p."LfgCardId" = '<cardId>' AND NOT p."IsDeleted";

-- Lịch sử điểm Fair Play của 1 người
SELECT "CreatedAt", "Delta", "ScoreAfter", "Source", "Reason"
FROM "FairPlayAdjustments" WHERE "UserId" = '<userId>' ORDER BY "CreatedAt" DESC;
```
