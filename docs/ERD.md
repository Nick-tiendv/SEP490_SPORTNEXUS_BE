# SportNexus – Entity Relationship Diagram

Generated from `Migrations/ApplicationDbContextModelSnapshot.cs` (latest migration state).
50 tables, 83 foreign keys. Notation: crow's foot — `||` exactly one, `|o` zero or one, `o{` zero or many.

Regenerate after adding migrations:

```bash
python docs/gen_erd.py SEP490_SPORTNEXUS.Repositories/Migrations/ApplicationDbContextModelSnapshot.cs docs/ERD.md
```

## 1. Overview (keys only)

```mermaid
erDiagram
    AiChatSession {
        uuid Id PK
        uuid BookingId FK
        uuid UserId FK
    }
    AiPromptLog {
        uuid Id PK
        uuid SessionId FK
    }
    Booking {
        uuid Id PK
        uuid CourtSlotId FK
        uuid HostId FK
    }
    BookingCancellation {
        uuid Id PK
        uuid BookingId FK,UK
        uuid CancelledBy FK
    }
    BookingParticipant {
        uuid Id PK
        uuid BookingId FK
        uuid UserId FK
    }
    CheckInLog {
        uuid Id PK
        uuid BookingParticipantId FK
        uuid FacilityId FK
        uuid LfgParticipantId FK
        uuid TournamentParticipantId FK
    }
    Court {
        uuid Id PK
        uuid CategoryId FK
        uuid FacilityId FK
    }
    CourtSlot {
        uuid Id PK
        uuid CourtId FK
        uuid TournamentId FK
    }
    Facility {
        uuid Id PK
        uuid OwnerId FK
    }
    FacilityAmenity {
        uuid FacilityId PK,FK
        uuid AmenityId PK,FK
    }
    FacilityImage {
        uuid Id PK
        uuid FacilityId FK
    }
    FacilityReview {
        uuid Id PK
        uuid FacilityId FK
        uuid UserId FK
    }
    PaymentGatewayLog {
        uuid Id PK
        uuid TransactionId FK
    }
    Promotion {
        uuid Id PK
        uuid OwnerId FK
        uuid PackageId FK
    }
    PromotionPackage {
        uuid Id PK
    }
    SystemSetting {
        varchar100 Key PK
    }
    Transaction {
        uuid Id PK
        uuid WalletId FK
    }
    Wallet {
        uuid Id PK
        uuid UserId FK,UK
    }
    WithdrawalRequest {
        uuid Id PK
        uuid UserId FK
    }
    Account {
        uuid Id PK
        uuid RoleId FK
    }
    DeviceToken {
        uuid Id PK
        uuid AccountId FK
    }
    OtpVerification {
        uuid Id PK
    }
    OwnerVerification {
        uuid Id PK
        uuid UserId FK
    }
    RefreshToken {
        uuid Id PK
        uuid AccountId FK
    }
    Role {
        uuid Id PK
    }
    Team {
        uuid Id PK
        uuid CreatedById FK
    }
    TeamInvitation {
        uuid Id PK
        uuid InvitedById FK
        uuid InviteeId FK
        uuid TeamId FK
    }
    TeamMember {
        uuid Id PK
        uuid AccountId FK
        uuid TeamId FK
    }
    UserSportProfile {
        uuid Id PK
        uuid SportCategoryId FK
        uuid UserId FK
    }
    Amenity {
        uuid Id PK
    }
    SportCategory {
        uuid Id PK
    }
    CommunityPost {
        uuid Id PK
        uuid AuthorId FK
        uuid LfgCardId FK
        uuid SportCategoryId FK
        uuid TournamentId FK
    }
    FairPlayAdjustment {
        uuid Id PK
        uuid UserId FK
    }
    FairPlayContextSettlement {
        uuid Id PK
    }
    FairPlayRating {
        uuid Id PK
        uuid RevieweeId FK
        uuid ReviewerId FK
    }
    LfgCancelRequest {
        uuid Id PK
        uuid LfgCardId FK
        uuid RequestedById FK
    }
    LfgCancelVote {
        uuid Id PK
        uuid RequestId FK
        uuid UserId FK
    }
    LfgCard {
        uuid Id PK
        uuid BookingId FK
        uuid HostId FK
        uuid TeamId FK
    }
    LfgParticipant {
        uuid Id PK
        uuid LfgCardId FK
        uuid TeamId FK
        uuid UserId FK
    }
    PostComment {
        uuid Id PK
        uuid ParentCommentId FK
        uuid PostId FK
        uuid UserId FK
    }
    PostReaction {
        uuid Id PK
        uuid PostId FK
        uuid UserId FK
    }
    AuditLog {
        uuid Id PK
        uuid UserId FK
    }
    NotificationBroadcast {
        uuid Id PK
        uuid CreatedById FK
    }
    NotificationLog {
        uuid Id PK
        uuid UserId FK
    }
    SystemReport {
        uuid Id PK
        uuid BookingId FK
        uuid FacilityId FK
        uuid ReporterId FK
        uuid ResolvedByAdminId FK
        uuid TargetUserId FK
    }
    BracketMatch {
        uuid Id PK
        uuid CourtSlotId FK
        uuid Participant1Id FK
        uuid Participant2Id FK
        uuid TournamentId FK
        uuid WinnerId FK
    }
    MatchScoreDetail {
        uuid Id PK
        uuid BracketMatchId FK
    }
    Tournament {
        uuid Id PK
        uuid FacilityId FK
        uuid ParentTournamentId FK
    }
    TournamentParticipant {
        uuid Id PK
        uuid TeamId FK
        uuid TournamentId FK
        uuid UserId FK
    }
    TournamentPrize {
        uuid Id PK
        uuid TournamentId FK
    }
    Booking |o--o{ AiChatSession : "BookingId"
    Account ||--o{ AiChatSession : "UserId"
    AiChatSession ||--o{ AiPromptLog : "SessionId"
    CourtSlot ||--o{ Booking : "CourtSlotId"
    Account ||--o{ Booking : "HostId"
    Booking ||--|| BookingCancellation : "BookingId"
    Account ||--o{ BookingCancellation : "CancelledBy"
    Booking ||--o{ BookingParticipant : "BookingId"
    Account ||--o{ BookingParticipant : "UserId"
    BookingParticipant |o--o{ CheckInLog : "BookingParticipantId"
    Facility ||--o{ CheckInLog : "FacilityId"
    LfgParticipant |o--o{ CheckInLog : "LfgParticipantId"
    TournamentParticipant |o--o{ CheckInLog : "TournamentParticipantId"
    SportCategory ||--o{ Court : "CategoryId"
    Facility ||--o{ Court : "FacilityId"
    Court ||--o{ CourtSlot : "CourtId"
    Tournament |o--o{ CourtSlot : "TournamentId"
    Account ||--o{ Facility : "OwnerId"
    Amenity ||--o{ FacilityAmenity : "AmenityId"
    Facility ||--o{ FacilityAmenity : "FacilityId"
    Facility ||--o{ FacilityImage : "FacilityId"
    Facility ||--o{ FacilityReview : "FacilityId"
    Account ||--o{ FacilityReview : "UserId"
    Transaction ||--o{ PaymentGatewayLog : "TransactionId"
    Account ||--o{ Promotion : "OwnerId"
    PromotionPackage ||--o{ Promotion : "PackageId"
    Wallet ||--o{ Transaction : "WalletId"
    Account ||--|| Wallet : "UserId"
    Account ||--o{ WithdrawalRequest : "UserId"
    Role ||--o{ Account : "RoleId"
    Account ||--o{ DeviceToken : "AccountId"
    Account ||--o{ OwnerVerification : "UserId"
    Account ||--o{ RefreshToken : "AccountId"
    Account ||--o{ Team : "CreatedById"
    Account ||--o{ TeamInvitation : "InvitedById"
    Account ||--o{ TeamInvitation : "InviteeId"
    Team ||--o{ TeamInvitation : "TeamId"
    Account ||--o{ TeamMember : "AccountId"
    Team ||--o{ TeamMember : "TeamId"
    SportCategory ||--o{ UserSportProfile : "SportCategoryId"
    Account ||--o{ UserSportProfile : "UserId"
    Account ||--o{ CommunityPost : "AuthorId"
    LfgCard |o--o{ CommunityPost : "LfgCardId"
    SportCategory |o--o{ CommunityPost : "SportCategoryId"
    Tournament |o--o{ CommunityPost : "TournamentId"
    Account ||--o{ FairPlayAdjustment : "UserId"
    Account ||--o{ FairPlayRating : "RevieweeId"
    Account ||--o{ FairPlayRating : "ReviewerId"
    LfgCard ||--o{ LfgCancelRequest : "LfgCardId"
    Account ||--o{ LfgCancelRequest : "RequestedById"
    LfgCancelRequest ||--o{ LfgCancelVote : "RequestId"
    Account ||--o{ LfgCancelVote : "UserId"
    Booking ||--o{ LfgCard : "BookingId"
    Account ||--o{ LfgCard : "HostId"
    Team |o--o{ LfgCard : "TeamId"
    LfgCard ||--o{ LfgParticipant : "LfgCardId"
    Team |o--o{ LfgParticipant : "TeamId"
    Account |o--o{ LfgParticipant : "UserId"
    PostComment |o--o{ PostComment : "ParentCommentId"
    CommunityPost ||--o{ PostComment : "PostId"
    Account ||--o{ PostComment : "UserId"
    CommunityPost ||--o{ PostReaction : "PostId"
    Account ||--o{ PostReaction : "UserId"
    Account |o--o{ AuditLog : "UserId"
    Account ||--o{ NotificationBroadcast : "CreatedById"
    Account ||--o{ NotificationLog : "UserId"
    Booking |o--o{ SystemReport : "BookingId"
    Facility |o--o{ SystemReport : "FacilityId"
    Account ||--o{ SystemReport : "ReporterId"
    Account |o--o{ SystemReport : "ResolvedByAdminId"
    Account |o--o{ SystemReport : "TargetUserId"
    CourtSlot |o--o{ BracketMatch : "CourtSlotId"
    TournamentParticipant |o--o{ BracketMatch : "Participant1Id"
    TournamentParticipant |o--o{ BracketMatch : "Participant2Id"
    Tournament ||--o{ BracketMatch : "TournamentId"
    TournamentParticipant |o--o{ BracketMatch : "WinnerId"
    BracketMatch ||--o{ MatchScoreDetail : "BracketMatchId"
    Facility ||--o{ Tournament : "FacilityId"
    Tournament |o--o{ Tournament : "ParentTournamentId"
    Team |o--o{ TournamentParticipant : "TeamId"
    Tournament ||--o{ TournamentParticipant : "TournamentId"
    Account |o--o{ TournamentParticipant : "UserId"
    Tournament ||--o{ TournamentPrize : "TournamentId"
```

## 2. AiAssistant

Tables: `AiChatSessions`, `AiPromptLogs`

Related tables from other modules (shown without columns): Account, Booking

```mermaid
erDiagram
    AiChatSession {
        uuid Id PK
        uuid BookingId FK "nullable"
        timestamptz CreatedAt
        boolean IsDeleted
        varchar255 SessionTitle
        uuid UserId FK
    }
    AiPromptLog {
        uuid Id PK
        timestamptz CreatedAt
        jsonb IntentExtracted "nullable"
        boolean IsDeleted
        text Message
        varchar10 Sender
        uuid SessionId FK
    }
    Booking |o--o{ AiChatSession : "BookingId"
    Account ||--o{ AiChatSession : "UserId"
    AiChatSession ||--o{ AiPromptLog : "SessionId"
```

## 3. Bookings

Tables: `Bookings`, `BookingCancellations`, `BookingParticipants`

Related tables from other modules (shown without columns): Account, AiChatSession, CheckInLog, CourtSlot, LfgCard, SystemReport

```mermaid
erDiagram
    Booking {
        uuid Id PK
        uuid CourtSlotId FK
        timestamptz CreatedAt
        text DynamicQRCode "nullable"
        uuid HostId FK
        boolean IsDeleted
        decimal OwnerEarning
        decimal PaidAmount
        timestamptz PaymentDeadline "nullable"
        decimal PlatformFee
        decimal RefundedAmount
        timestamptz ReminderSentAt "nullable"
        timestamptz SettledAt "nullable"
        varchar20 Status
        decimal TotalAmount
    }
    BookingCancellation {
        uuid Id PK
        uuid BookingId FK,UK
        uuid CancelledBy FK
        timestamptz CreatedAt
        boolean IsDeleted
        decimal PenaltyAmount
        text Reason
        decimal RefundAmount
    }
    BookingParticipant {
        uuid Id PK
        decimal AmountContributed
        uuid BookingId FK
        boolean IsCheckedIn
        boolean IsDeleted
        varchar20 PaymentStatus
        text QrCode "nullable"
        uuid UserId FK
    }
    Booking |o--o{ AiChatSession : "BookingId"
    CourtSlot ||--o{ Booking : "CourtSlotId"
    Account ||--o{ Booking : "HostId"
    Booking ||--|| BookingCancellation : "BookingId"
    Account ||--o{ BookingCancellation : "CancelledBy"
    Booking ||--o{ BookingParticipant : "BookingId"
    Account ||--o{ BookingParticipant : "UserId"
    BookingParticipant |o--o{ CheckInLog : "BookingParticipantId"
    Booking ||--o{ LfgCard : "BookingId"
    Booking |o--o{ SystemReport : "BookingId"
```

## 4. Facilities

Tables: `CheckInLogs`, `Courts`, `CourtSlots`, `Facilities`, `FacilityAmenities`, `FacilityImages`, `FacilityReviews`

Related tables from other modules (shown without columns): Account, Amenity, Booking, BookingParticipant, BracketMatch, LfgParticipant, SportCategory, SystemReport, Tournament, TournamentParticipant

```mermaid
erDiagram
    CheckInLog {
        uuid Id PK
        uuid BookingParticipantId FK "nullable"
        text CheckOutType "nullable"
        timestamptz CheckedInAt
        timestamptz CheckedOutAt "nullable"
        uuid FacilityId FK
        boolean IsDeleted
        uuid LfgParticipantId FK "nullable"
        uuid TournamentParticipantId FK "nullable"
    }
    Court {
        uuid Id PK
        uuid CategoryId FK
        varchar50 CourtType "nullable"
        decimal DefaultPrice
        uuid FacilityId FK
        boolean IsDeleted
        boolean IsIndoor "nullable"
        integer MaxPlayers "nullable"
        varchar100 Name
        varchar50 Status
        varchar50 SurfaceType "nullable"
        integer TeamSize "nullable"
    }
    CourtSlot {
        uuid Id PK
        uuid CourtId FK
        timestamptz EndTime
        boolean IsDeleted
        decimal Price
        timestamptz StartTime
        varchar20 Status
        uuid TournamentId FK "nullable"
    }
    Facility {
        uuid Id PK
        text Address "nullable"
        varchar20 ApprovalStatus
        boolean AutoGenerateSlots
        time CloseTime "nullable"
        timestamptz CreateAt
        varchar2000 Description "nullable"
        varchar100 District "nullable"
        boolean IsDeleted
        boolean IsLocked
        geometry Location "nullable"
        timestamptz LockedAt "nullable"
        uuid LockedById "nullable"
        varchar500 LockedReason "nullable"
        timestamptz ModifiedAt "nullable"
        varchar200 Name
        time OpenTime "nullable"
        uuid OwnerId FK
        varchar20 Phone "nullable"
        varchar100 Province "nullable"
        varchar500 RejectReason "nullable"
        timestamptz ReviewedAt "nullable"
        uuid ReviewedById "nullable"
        varchar4000 Rules "nullable"
        varchar50 Status
    }
    FacilityAmenity {
        uuid FacilityId PK,FK
        uuid AmenityId PK,FK
    }
    FacilityImage {
        uuid Id PK
        uuid FacilityId FK
        text ImageUrl
        boolean IsDeleted
        boolean IsThumbnail
    }
    FacilityReview {
        uuid Id PK
        text Comment "nullable"
        timestamptz CreatedAt
        uuid FacilityId FK
        timestamptz HiddenAt "nullable"
        uuid HiddenById "nullable"
        varchar500 HiddenReason "nullable"
        boolean IsDeleted
        boolean IsHidden
        varchar1000 OwnerReply "nullable"
        integer Rating
        timestamptz RepliedAt "nullable"
        uuid UserId FK
    }
    CourtSlot ||--o{ Booking : "CourtSlotId"
    BookingParticipant |o--o{ CheckInLog : "BookingParticipantId"
    Facility ||--o{ CheckInLog : "FacilityId"
    LfgParticipant |o--o{ CheckInLog : "LfgParticipantId"
    TournamentParticipant |o--o{ CheckInLog : "TournamentParticipantId"
    SportCategory ||--o{ Court : "CategoryId"
    Facility ||--o{ Court : "FacilityId"
    Court ||--o{ CourtSlot : "CourtId"
    Tournament |o--o{ CourtSlot : "TournamentId"
    Account ||--o{ Facility : "OwnerId"
    Amenity ||--o{ FacilityAmenity : "AmenityId"
    Facility ||--o{ FacilityAmenity : "FacilityId"
    Facility ||--o{ FacilityImage : "FacilityId"
    Facility ||--o{ FacilityReview : "FacilityId"
    Account ||--o{ FacilityReview : "UserId"
    Facility |o--o{ SystemReport : "FacilityId"
    CourtSlot |o--o{ BracketMatch : "CourtSlotId"
    Facility ||--o{ Tournament : "FacilityId"
```

## 5. Finances

Tables: `PaymentGatewayLogs`, `Promotions`, `PromotionPackages`, `SystemSettings`, `Transactions`, `Wallets`, `WithdrawalRequests`

Related tables from other modules (shown without columns): Account

```mermaid
erDiagram
    PaymentGatewayLog {
        uuid Id PK
        timestamptz CreatedAt
        varchar50 Gateway
        boolean IsDeleted
        jsonb RawPayload
        uuid TransactionId FK
    }
    Promotion {
        uuid Id PK
        timestamptz CreatedAt
        timestamptz EndAt
        boolean IsDeleted
        uuid OwnerId FK
        uuid PackageId FK
        decimal Price
        timestamptz StartAt
        uuid TargetId
        varchar20 TargetType
    }
    PromotionPackage {
        uuid Id PK
        timestamptz CreatedAt
        varchar500 Description "nullable"
        integer DurationDays
        boolean IsActive
        boolean IsDeleted
        varchar100 Name
        decimal Price
        varchar20 TargetType
    }
    SystemSetting {
        varchar100 Key PK "nullable"
        timestamptz UpdatedAt
        uuid UpdatedById "nullable"
        varchar500 Value
    }
    Transaction {
        uuid Id PK
        decimal Amount
        timestamptz CreatedAt
        varchar100 ExternalRef UK "nullable"
        boolean IsDeleted
        varchar500 Note "nullable"
        uuid ReferenceId "nullable"
        varchar50 Status
        varchar20 Type
        uuid WalletId FK
    }
    Wallet {
        uuid Id PK
        decimal Balance
        decimal FrozenBalance
        boolean IsDeleted
        uuid UserId FK,UK
    }
    WithdrawalRequest {
        uuid Id PK
        decimal Amount
        varchar100 BankAccountHolder
        varchar50 BankAccountNumber
        varchar100 BankName
        varchar100 BankTransactionRef "nullable"
        timestamptz CreatedAt
        boolean IsDeleted
        timestamptz ProcessedAt "nullable"
        uuid ProcessedById "nullable"
        varchar500 RejectReason "nullable"
        varchar20 Status
        uuid UserId FK
    }
    Transaction ||--o{ PaymentGatewayLog : "TransactionId"
    Account ||--o{ Promotion : "OwnerId"
    PromotionPackage ||--o{ Promotion : "PackageId"
    Wallet ||--o{ Transaction : "WalletId"
    Account ||--|| Wallet : "UserId"
    Account ||--o{ WithdrawalRequest : "UserId"
```

## 6. Identities

Tables: `Accounts`, `DeviceTokens`, `OtpVerifications`, `OwnerVerifications`, `RefreshTokens`, `Roles`, `Teams`, `TeamInvitations`, `TeamMembers`, `UserSportProfiles`

Related tables from other modules (shown without columns): AiChatSession, AuditLog, Booking, BookingCancellation, BookingParticipant, CommunityPost, Facility, FacilityReview, FairPlayAdjustment, FairPlayRating, LfgCancelRequest, LfgCancelVote, LfgCard, LfgParticipant, NotificationBroadcast, NotificationLog, PostComment, PostReaction, Promotion, SportCategory, SystemReport, TournamentParticipant, Wallet, WithdrawalRequest

```mermaid
erDiagram
    Account {
        uuid Id PK
        text AvatarUrl "nullable"
        varchar100 BankAccountHolder "nullable"
        varchar50 BankAccountNumber "nullable"
        varchar100 BankName "nullable"
        varchar500 ClaimBanReason "nullable"
        timestamptz ClaimBannedUntil "nullable"
        timestamptz CreateAt
        varchar100 Email
        varchar100 FacebookId UK "nullable"
        decimal FairPlayScore
        varchar100 FullName
        varchar100 GoogleId UK "nullable"
        boolean HasPassword
        boolean IsActive
        boolean IsClaimBanned
        boolean IsDeleted
        boolean IsEmailVerified
        boolean IsPhoneVerified
        timestamptz ModifiedAt "nullable"
        text PasswordHash
        varchar20 Phone
        uuid RoleId FK
        timestamptz TokenRevokedAt "nullable"
        varchar50 Username UK
        decimal WalletBalance
    }
    DeviceToken {
        uuid Id PK
        uuid AccountId FK
        timestamptz CreatedAt
        boolean IsDeleted
        timestamptz LastSeenAt
        varchar10 Platform
        varchar512 Token UK
    }
    OtpVerification {
        uuid Id PK
        timestamptz CreatedAt
        varchar100 Email "nullable"
        timestamptz ExpiredAt
        boolean IsDeleted
        boolean IsUsed
        varchar10 OtpCode
        varchar20 PhoneNumber
        varchar50 Type
    }
    OwnerVerification {
        uuid Id PK
        varchar300 Address "nullable"
        varchar1000 BusinessLicenseUrl "nullable"
        timestamptz CreatedAt
        timestamptz DateOfBirth
        varchar100 FullName
        varchar1000 IdBackImageUrl
        varchar1000 IdFrontImageUrl
        varchar20 IdNumber
        boolean IsDeleted
        varchar500 RejectReason "nullable"
        timestamptz ReviewedAt "nullable"
        uuid ReviewedById "nullable"
        varchar1000 SelfieImageUrl
        varchar20 Status
        uuid UserId FK
    }
    RefreshToken {
        uuid Id PK
        uuid AccountId FK
        timestamptz CreatedAt
        timestamptz ExpiresAt
        boolean IsDeleted
        boolean IsRevoked
        uuid SessionId
        varchar255 Token
    }
    Role {
        uuid Id PK
        boolean IsDeleted
        varchar50 Name UK
    }
    Team {
        uuid Id PK
        timestamptz CreateAt
        uuid CreatedById FK
        text Description "nullable"
        boolean IsDeleted
        boolean IsLocked
        timestamptz LockedAt "nullable"
        uuid LockedById "nullable"
        varchar500 LockedReason "nullable"
        text LogoUrl "nullable"
        timestamptz ModifiedAt "nullable"
        varchar100 Name
    }
    TeamInvitation {
        uuid Id PK
        timestamptz CreatedAt
        timestamptz ExpiresAt
        uuid InvitedById FK
        uuid InviteeId FK
        boolean IsDeleted
        varchar500 Message "nullable"
        timestamptz RespondedAt "nullable"
        integer Status
        uuid TeamId FK
    }
    TeamMember {
        uuid Id PK
        uuid AccountId FK
        boolean IsDeleted
        timestamptz JoinedAt
        uuid TeamId FK
    }
    UserSportProfile {
        uuid Id PK
        timestamptz CreatedAt
        boolean IsDeleted
        varchar20 SkillLevel
        uuid SportCategoryId FK
        timestamptz UpdatedAt "nullable"
        uuid UserId FK
    }
    Account ||--o{ AiChatSession : "UserId"
    Account ||--o{ Booking : "HostId"
    Account ||--o{ BookingCancellation : "CancelledBy"
    Account ||--o{ BookingParticipant : "UserId"
    Account ||--o{ Facility : "OwnerId"
    Account ||--o{ FacilityReview : "UserId"
    Account ||--o{ Promotion : "OwnerId"
    Account ||--|| Wallet : "UserId"
    Account ||--o{ WithdrawalRequest : "UserId"
    Role ||--o{ Account : "RoleId"
    Account ||--o{ DeviceToken : "AccountId"
    Account ||--o{ OwnerVerification : "UserId"
    Account ||--o{ RefreshToken : "AccountId"
    Account ||--o{ Team : "CreatedById"
    Account ||--o{ TeamInvitation : "InvitedById"
    Account ||--o{ TeamInvitation : "InviteeId"
    Team ||--o{ TeamInvitation : "TeamId"
    Account ||--o{ TeamMember : "AccountId"
    Team ||--o{ TeamMember : "TeamId"
    SportCategory ||--o{ UserSportProfile : "SportCategoryId"
    Account ||--o{ UserSportProfile : "UserId"
    Account ||--o{ CommunityPost : "AuthorId"
    Account ||--o{ FairPlayAdjustment : "UserId"
    Account ||--o{ FairPlayRating : "RevieweeId"
    Account ||--o{ FairPlayRating : "ReviewerId"
    Account ||--o{ LfgCancelRequest : "RequestedById"
    Account ||--o{ LfgCancelVote : "UserId"
    Account ||--o{ LfgCard : "HostId"
    Team |o--o{ LfgCard : "TeamId"
    Team |o--o{ LfgParticipant : "TeamId"
    Account |o--o{ LfgParticipant : "UserId"
    Account ||--o{ PostComment : "UserId"
    Account ||--o{ PostReaction : "UserId"
    Account |o--o{ AuditLog : "UserId"
    Account ||--o{ NotificationBroadcast : "CreatedById"
    Account ||--o{ NotificationLog : "UserId"
    Account ||--o{ SystemReport : "ReporterId"
    Account |o--o{ SystemReport : "ResolvedByAdminId"
    Account |o--o{ SystemReport : "TargetUserId"
    Team |o--o{ TournamentParticipant : "TeamId"
    Account |o--o{ TournamentParticipant : "UserId"
```

## 7. MasterData

Tables: `Amenities`, `SportCategories`

Related tables from other modules (shown without columns): CommunityPost, Court, FacilityAmenity, UserSportProfile

```mermaid
erDiagram
    Amenity {
        uuid Id PK
        varchar50 IconCode "nullable"
        boolean IsDeleted
        varchar100 Name
    }
    SportCategory {
        uuid Id PK
        integer DefaultSlotMinutes
        boolean IsDeleted
        integer MaxTeamSize "nullable"
        integer MinTeamSize "nullable"
        varchar100 Name
        text RulesDescription "nullable"
        varchar30 ScoringRule "nullable"
    }
    SportCategory ||--o{ Court : "CategoryId"
    Amenity ||--o{ FacilityAmenity : "AmenityId"
    SportCategory ||--o{ UserSportProfile : "SportCategoryId"
    SportCategory |o--o{ CommunityPost : "SportCategoryId"
```

## 8. Socials

Tables: `CommunityPosts`, `FairPlayAdjustments`, `FairPlayContextSettlements`, `FairPlayRatings`, `LfgCancelRequests`, `LfgCancelVotes`, `LfgCards`, `LfgParticipants`, `PostComments`, `PostReactions`

Related tables from other modules (shown without columns): Account, Booking, CheckInLog, SportCategory, Team, Tournament

```mermaid
erDiagram
    CommunityPost {
        uuid Id PK
        uuid AuthorId FK
        text Content
        timestamptz CreatedAt
        varchar500 HiddenReason "nullable"
        boolean IsDeleted
        boolean IsHidden
        uuid LfgCardId FK "nullable"
        uuid SportCategoryId FK "nullable"
        uuid TournamentId FK "nullable"
        timestamptz UpdatedAt "nullable"
    }
    FairPlayAdjustment {
        uuid Id PK
        timestamptz CreatedAt
        uuid CreatedById "nullable"
        decimal Delta
        boolean IsDeleted
        varchar500 Reason
        uuid ReferenceId "nullable"
        decimal ScoreAfter "nullable"
        varchar20 Source
        uuid UserId FK
    }
    FairPlayContextSettlement {
        uuid Id PK
        uuid ContextId UK
        varchar20 ContextType
        boolean IsDeleted
        timestamptz NoShowProcessedAt "nullable"
        timestamptz RatingsSettledAt "nullable"
        timestamptz ReminderSentAt "nullable"
    }
    FairPlayRating {
        uuid Id PK
        varchar500 Comment "nullable"
        uuid ContextId
        timestamptz CreatedAt
        varchar500 HiddenReason "nullable"
        boolean IsDeleted
        boolean IsHidden
        uuid RevieweeId FK
        uuid ReviewerId FK
        integer Score
    }
    LfgCancelRequest {
        uuid Id PK
        timestamptz CreatedAt
        timestamptz ExpiresAt
        boolean IsDeleted
        uuid LfgCardId FK
        varchar500 Reason
        uuid RequestedById FK
        timestamptz ResolvedAt "nullable"
        varchar20 Status
    }
    LfgCancelVote {
        uuid Id PK
        boolean Approve
        timestamptz CreatedAt
        boolean IsDeleted
        varchar500 Note "nullable"
        uuid RequestId FK
        uuid UserId FK
    }
    LfgCard {
        uuid Id PK
        uuid BookingId FK
        varchar500 CancelReason "nullable"
        timestamptz CancelledAt "nullable"
        timestamptz CreatedAt
        varchar1000 Description "nullable"
        uuid HostId FK
        boolean IsDeleted
        decimal PricePerPerson
        boolean RequireApproval
        integer SideSize "nullable"
        varchar100 SkillLevelTag "nullable"
        integer SlotsNeeded
        varchar20 Status
        uuid TeamId FK "nullable"
        integer TotalSlots
    }
    LfgParticipant {
        uuid Id PK
        decimal AmountPaid
        varchar500 CancelReason "nullable"
        timestamptz InviteExpiresAt "nullable"
        uuid InvitedById "nullable"
        boolean IsCheckedIn
        boolean IsDeleted
        timestamptz JoinedAt
        uuid LfgCardId FK
        uuid PaidById "nullable"
        varchar20 PaymentStatus
        text QrCode "nullable"
        timestamptz RespondedAt "nullable"
        timestamptz SettledAt "nullable"
        varchar1 Side "nullable"
        varchar20 Status
        uuid TeamId FK "nullable"
        uuid UserId FK "nullable"
    }
    PostComment {
        uuid Id PK
        text Content
        timestamptz CreatedAt
        boolean IsDeleted
        boolean IsHidden
        uuid ParentCommentId FK "nullable"
        uuid PostId FK
        timestamptz UpdatedAt "nullable"
        uuid UserId FK
    }
    PostReaction {
        uuid Id PK
        timestamptz CreatedAt
        boolean IsDeleted
        uuid PostId FK
        uuid UserId FK
    }
    LfgParticipant |o--o{ CheckInLog : "LfgParticipantId"
    Account ||--o{ CommunityPost : "AuthorId"
    LfgCard |o--o{ CommunityPost : "LfgCardId"
    SportCategory |o--o{ CommunityPost : "SportCategoryId"
    Tournament |o--o{ CommunityPost : "TournamentId"
    Account ||--o{ FairPlayAdjustment : "UserId"
    Account ||--o{ FairPlayRating : "RevieweeId"
    Account ||--o{ FairPlayRating : "ReviewerId"
    LfgCard ||--o{ LfgCancelRequest : "LfgCardId"
    Account ||--o{ LfgCancelRequest : "RequestedById"
    LfgCancelRequest ||--o{ LfgCancelVote : "RequestId"
    Account ||--o{ LfgCancelVote : "UserId"
    Booking ||--o{ LfgCard : "BookingId"
    Account ||--o{ LfgCard : "HostId"
    Team |o--o{ LfgCard : "TeamId"
    LfgCard ||--o{ LfgParticipant : "LfgCardId"
    Team |o--o{ LfgParticipant : "TeamId"
    Account |o--o{ LfgParticipant : "UserId"
    PostComment |o--o{ PostComment : "ParentCommentId"
    CommunityPost ||--o{ PostComment : "PostId"
    Account ||--o{ PostComment : "UserId"
    CommunityPost ||--o{ PostReaction : "PostId"
    Account ||--o{ PostReaction : "UserId"
```

## 9. System

Tables: `AuditLogs`, `NotificationBroadcasts`, `NotificationLogs`, `SystemReports`

Related tables from other modules (shown without columns): Account, Booking, Facility

```mermaid
erDiagram
    AuditLog {
        uuid Id PK
        varchar50 Action
        timestamptz CreatedAt
        varchar50 IpAddress "nullable"
        boolean IsDeleted
        jsonb NewValues "nullable"
        jsonb OldValues "nullable"
        varchar100 TableName
        uuid UserId FK "nullable"
    }
    NotificationBroadcast {
        uuid Id PK
        text Body
        timestamptz CreatedAt
        uuid CreatedById FK
        boolean IsDeleted
        timestamptz RecalledAt "nullable"
        integer RecipientCount
        uuid ReferenceId "nullable"
        varchar50 ReferenceType "nullable"
        timestamptz ScheduledAt "nullable"
        timestamptz SentAt "nullable"
        varchar20 Status
        varchar20 Target
        varchar255 Title
    }
    NotificationLog {
        uuid Id PK
        text Body
        uuid BroadcastId "nullable"
        timestamptz CreatedAt
        boolean IsDeleted
        boolean IsRead
        timestamptz ReadAt "nullable"
        uuid ReferenceId "nullable"
        varchar50 ReferenceType "nullable"
        varchar255 Title
        varchar50 Type
        uuid UserId FK
    }
    SystemReport {
        uuid Id PK
        varchar2000 AdminNote "nullable"
        integer AppliedRefundPercentage "nullable"
        uuid BookingId FK "nullable"
        timestamptz CreatedAt
        varchar2000 Description
        text EvidenceImageUrls "nullable"
        uuid FacilityId FK "nullable"
        boolean IsDeleted
        text OwnerEvidenceUrls "nullable"
        timestamptz OwnerRespondedAt "nullable"
        varchar2000 OwnerResponse "nullable"
        varchar100 Reason
        decimal RefundedAmount "nullable"
        uuid ReporterId FK
        integer RequestedRefundPercentage "nullable"
        timestamptz ResolvedAt "nullable"
        uuid ResolvedByAdminId FK "nullable"
        text Status
        uuid TargetObjectId "nullable"
        text TargetType
        uuid TargetUserId FK "nullable"
        timestamptz UpdatedAt "nullable"
    }
    Account |o--o{ AuditLog : "UserId"
    Account ||--o{ NotificationBroadcast : "CreatedById"
    Account ||--o{ NotificationLog : "UserId"
    Booking |o--o{ SystemReport : "BookingId"
    Facility |o--o{ SystemReport : "FacilityId"
    Account ||--o{ SystemReport : "ReporterId"
    Account |o--o{ SystemReport : "ResolvedByAdminId"
    Account |o--o{ SystemReport : "TargetUserId"
```

## 10. Tournaments

Tables: `BracketMatches`, `MatchScoreDetails`, `Tournaments`, `TournamentParticipants`, `TournamentPrizes`

Related tables from other modules (shown without columns): Account, CheckInLog, CommunityPost, CourtSlot, Facility, Team

```mermaid
erDiagram
    BracketMatch {
        uuid Id PK
        uuid CourtSlotId FK "nullable"
        boolean IsDeleted
        integer MatchIndex
        uuid Participant1Id FK "nullable"
        uuid Participant2Id FK "nullable"
        varchar50 RoundName
        varchar50 Status
        uuid TournamentId FK
        uuid WinnerId FK "nullable"
    }
    MatchScoreDetail {
        uuid Id PK
        uuid BracketMatchId FK
        boolean IsDeleted
        integer ScoreP1
        integer ScoreP2
        integer SetNumber
    }
    Tournament {
        uuid Id PK
        varchar500 CancelReason "nullable"
        timestamptz CancelledAt "nullable"
        uuid CategoryId
        varchar20 CategoryType
        timestamptz CreatedAt
        timestamptz EndDate "nullable"
        decimal EntryFee
        uuid FacilityId FK
        varchar50 Format
        varchar1000 ImageUrl "nullable"
        boolean IsDeleted
        boolean IsLocked
        varchar500 LockReason "nullable"
        integer MaxParticipants
        integer MaxTeamSize "nullable"
        integer MinTeamSize "nullable"
        varchar255 Name
        uuid ParentTournamentId FK "nullable"
        decimal PrizeFundAmount
        decimal PrizePaidAmount
        timestamptz RegistrationDeadline "nullable"
        varchar8000 Rules "nullable"
        timestamptz SettledAt "nullable"
        timestamptz StartDate "nullable"
        varchar20 Status
    }
    TournamentParticipant {
        uuid Id PK
        boolean IsCheckedIn
        boolean IsDeleted
        varchar20 PaymentStatus
        text QrCode "nullable"
        uuid TeamId FK "nullable"
        uuid TournamentId FK
        uuid UserId FK "nullable"
    }
    TournamentPrize {
        uuid Id PK
        boolean IsDeleted
        varchar50 Position
        decimal RewardAmount
        uuid TournamentId FK
    }
    TournamentParticipant |o--o{ CheckInLog : "TournamentParticipantId"
    Tournament |o--o{ CourtSlot : "TournamentId"
    Tournament |o--o{ CommunityPost : "TournamentId"
    CourtSlot |o--o{ BracketMatch : "CourtSlotId"
    TournamentParticipant |o--o{ BracketMatch : "Participant1Id"
    TournamentParticipant |o--o{ BracketMatch : "Participant2Id"
    Tournament ||--o{ BracketMatch : "TournamentId"
    TournamentParticipant |o--o{ BracketMatch : "WinnerId"
    BracketMatch ||--o{ MatchScoreDetail : "BracketMatchId"
    Facility ||--o{ Tournament : "FacilityId"
    Tournament |o--o{ Tournament : "ParentTournamentId"
    Team |o--o{ TournamentParticipant : "TeamId"
    Tournament ||--o{ TournamentParticipant : "TournamentId"
    Account |o--o{ TournamentParticipant : "UserId"
    Tournament ||--o{ TournamentPrize : "TournamentId"
```
