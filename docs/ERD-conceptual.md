# SportNexus – Conceptual ERD

Business-level view of the data model: entities and relationships only. Technical tables
(tokens, OTP, logs, settings) and technical columns are left out, and many-to-many links are
shown directly instead of through junction tables. The physical model is in [ERD.md](ERD.md).

Notation (crow's foot): `||` exactly one, `|o` zero or one, `}o` / `o{` zero or many.

```mermaid
erDiagram
    %% Accounts & finance
    ROLE ||--o{ USER : "is assigned to"
    USER ||--|| WALLET : "owns"
    WALLET ||--o{ TRANSACTION : "records"
    USER ||--o{ WITHDRAWAL_REQUEST : "submits"
    USER ||--o{ OWNER_VERIFICATION : "submits"
    USER }o--o{ SPORT_CATEGORY : "plays"

    %% Teams
    USER ||--o{ TEAM : "creates"
    USER }o--o{ TEAM : "is member of"

    %% Facilities & booking
    USER ||--o{ FACILITY : "owns"
    FACILITY }o--o{ AMENITY : "provides"
    FACILITY ||--o{ COURT : "has"
    SPORT_CATEGORY ||--o{ COURT : "classifies"
    COURT ||--o{ TIME_SLOT : "offers"
    TIME_SLOT ||--o{ BOOKING : "is booked in"
    USER ||--o{ BOOKING : "hosts"
    USER }o--o{ BOOKING : "plays in"
    USER ||--o{ FACILITY_REVIEW : "writes"
    FACILITY ||--o{ FACILITY_REVIEW : "receives"
    FACILITY ||--o{ CHECK_IN : "records"
    BOOKING |o--o{ CHECK_IN : "is checked in by"

    %% Looking for group
    BOOKING ||--o{ LFG_POST : "opens"
    USER ||--o{ LFG_POST : "hosts"
    USER }o--o{ LFG_POST : "joins"
    TEAM }o--o{ LFG_POST : "joins"
    LFG_POST |o--o{ CHECK_IN : "is checked in by"

    %% Tournaments
    FACILITY ||--o{ TOURNAMENT : "hosts"
    TOURNAMENT |o--o{ TOURNAMENT : "contains"
    TIME_SLOT }o--o| TOURNAMENT : "is reserved for"
    TOURNAMENT ||--o{ TOURNAMENT_PARTICIPANT : "registers"
    USER |o--o{ TOURNAMENT_PARTICIPANT : "registers as"
    TEAM |o--o{ TOURNAMENT_PARTICIPANT : "registers as"
    TOURNAMENT ||--o{ MATCH : "schedules"
    TOURNAMENT_PARTICIPANT }o--o{ MATCH : "competes in"
    MATCH }o--o| TIME_SLOT : "is played on"
    TOURNAMENT ||--o{ PRIZE : "offers"
    TOURNAMENT_PARTICIPANT |o--o{ CHECK_IN : "is checked in by"

    %% Community
    USER ||--o{ POST : "writes"
    USER }o--o{ POST : "reacts to"
    POST ||--o{ COMMENT : "has"
    USER ||--o{ COMMENT : "writes"
    COMMENT |o--o{ COMMENT : "is replied by"
    POST }o--o| LFG_POST : "shares"
    POST }o--o| TOURNAMENT : "shares"
    POST }o--o| SPORT_CATEGORY : "is tagged with"
    USER ||--o{ FAIR_PLAY_RATING : "gives"
    USER ||--o{ FAIR_PLAY_RATING : "receives"

    %% Promotion
    PROMOTION_PACKAGE ||--o{ PROMOTION : "defines"
    USER ||--o{ PROMOTION : "purchases"
    PROMOTION }o--o| FACILITY : "promotes"
    PROMOTION }o--o| TOURNAMENT : "promotes"

    %% Reports, notifications, AI
    USER ||--o{ REPORT : "files"
    USER |o--o{ REPORT : "resolves"
    REPORT }o--o| USER : "targets"
    REPORT }o--o| BOOKING : "concerns"
    REPORT }o--o| FACILITY : "concerns"
    USER ||--o{ NOTIFICATION : "receives"
    USER ||--o{ AI_CHAT_SESSION : "starts"
    AI_CHAT_SESSION }o--o| BOOKING : "refers to"
```

## Entity → table mapping

| Entity | Tables |
|---|---|
| USER, ROLE | `Accounts`, `Roles` |
| WALLET, TRANSACTION, WITHDRAWAL_REQUEST | `Wallets`, `Transactions` (+ `PaymentGatewayLogs`), `WithdrawalRequests` |
| OWNER_VERIFICATION | `OwnerVerifications` |
| USER plays SPORT_CATEGORY | `UserSportProfiles`, `SportCategories` |
| TEAM, is member of | `Teams`, `TeamMembers` (+ `TeamInvitations`) |
| FACILITY, AMENITY, provides | `Facilities`, `Amenities`, `FacilityAmenities` (+ `FacilityImages`) |
| COURT, TIME_SLOT | `Courts`, `CourtSlots` |
| BOOKING, plays in | `Bookings` (+ `BookingCancellations`), `BookingParticipants` |
| FACILITY_REVIEW | `FacilityReviews` |
| CHECK_IN | `CheckInLogs` (linked through booking / LFG / tournament participants) |
| LFG_POST, joins | `LfgCards`, `LfgParticipants` (+ `LfgCancelRequests`, `LfgCancelVotes`) |
| TOURNAMENT, TOURNAMENT_PARTICIPANT, PRIZE | `Tournaments`, `TournamentParticipants`, `TournamentPrizes` |
| MATCH | `BracketMatches` (+ `MatchScoreDetails`) |
| POST, COMMENT, reacts to | `CommunityPosts`, `PostComments`, `PostReactions` |
| FAIR_PLAY_RATING | `FairPlayRatings` (+ `FairPlayAdjustments`, `FairPlayContextSettlements`) |
| PROMOTION, PROMOTION_PACKAGE | `Promotions`, `PromotionPackages` |
| REPORT | `SystemReports` |
| NOTIFICATION | `NotificationLogs` (+ `NotificationBroadcasts`) |
| AI_CHAT_SESSION | `AiChatSessions` (+ `AiPromptLogs`) |

Not shown (technical): `RefreshTokens`, `DeviceTokens`, `OtpVerifications`, `AuditLogs`, `SystemSettings`.

Relationships without a database FK (stored as type + id): PROMOTION → FACILITY / TOURNAMENT,
REPORT → POST, FAIR_PLAY_RATING → BOOKING / LFG_POST (context of the rating).
