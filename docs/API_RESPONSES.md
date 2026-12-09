# SportNexus API – Dữ liệu trả về (Response) của toàn bộ API

> Tự sinh từ code ngày 22/10/2026 (branch hiện tại). Mọi API đều trả cùng một vỏ:

```json
{ "statusCode": 200, "message": "Success", "data": <xem từng API> }
```

- Tên field là **camelCase**. Enum trả về dạng **số** (bảng giá trị ở cuối file).
- Ví dụ chỉ minh họa kiểu dữ liệu: `"string"`, `0`, `false`, Guid, ngày giờ ISO 8601. Field nullable có thể là `null`.
- Lỗi (4xx/5xx) trả cùng vỏ với `data: null` và `message` là câu báo lỗi tiếng Việt.
- Danh sách phân trang có dạng `{ page, pageSize, totalItems, totalPages, items: [...] }`.

## Mục lục

- [AccountsController](#accountscontroller) – `/api/accounts` (8)
- [AdminDashboardController](#admindashboardcontroller) – `/api/v1/admin/dashboard` (1)
- [AdminFacilityController](#adminfacilitycontroller) – `/api/v1/admin/facilities` (7)
- [AdminFacilityReviewController](#adminfacilityreviewcontroller) – `/api/v1/admin/facility-reviews` (5)
- [AdminFairPlayController](#adminfairplaycontroller) – `/api/v1/admin/fair-play` (11)
- [AdminLfgController](#adminlfgcontroller) – `/api/v1/admin/lfgs` (4)
- [AdminMasterDataController](#adminmasterdatacontroller) – `/api/v1/admin/master-data` (10)
- [AdminNotificationController](#adminnotificationcontroller) – `/api/v1/admin/notifications` (5)
- [AdminOwnerVerificationController](#adminownerverificationcontroller) – `/api/v1/admin/owner-verifications` (4)
- [AdminPromotionController](#adminpromotioncontroller) – `/api/v1/admin/promotions` (5)
- [AdminTeamController](#adminteamcontroller) – `/api/v1/admin/teams` (6)
- [AdminTournamentController](#admintournamentcontroller) – `/api/v1/admin/tournaments` (5)
- [AdminWalletController](#adminwalletcontroller) – `/api/v1/admin/wallets` (9)
- [AdminWithdrawalController](#adminwithdrawalcontroller) – `/api/v1/admin/withdrawals` (3)
- [AiAssistantController](#aiassistantcontroller) – `/api/v1/ai` (6)
- [AuthController](#authcontroller) – `/api/auth` (21)
- [BookingController](#bookingcontroller) – `/api/v1/bookings` (19)
- [CheckInController](#checkincontroller) – `/api/v1/checkin` (1)
- [CommunityController](#communitycontroller) – `/api/v1/community` (14)
- [CourtController](#courtcontroller) – `/api/v1/facilities/{facilityId:guid}/courts` (5)
- [CourtSlotController](#courtslotcontroller) – `/api/v1/courts` (4)
- [FacilityController](#facilitycontroller) – `/api/v1/facilities` (20)
- [FacilityReviewController](#facilityreviewcontroller) – `/api/v1/facility-reviews` (6)
- [FairPlayController](#fairplaycontroller) – `/api/v1/fair-play` (2)
- [LfgController](#lfgcontroller) – `/api/v1/lfgs` (20)
- [MasterDataController](#masterdatacontroller) – `/api/v1/master-data` (2)
- [MatchController](#matchcontroller) – `/api/v1/matches` (3)
- [NotificationController](#notificationcontroller) – `/api/v1/notifications` (10)
- [OwnerDashboardController](#ownerdashboardcontroller) – `/api/v1/owner/dashboard` (1)
- [OwnerFacilityReviewController](#ownerfacilityreviewcontroller) – `/api/v1/owner/facility-reviews` (5)
- [OwnerVerificationController](#ownerverificationcontroller) – `/api/v1/owner/verification` (3)
- [PaymentController](#paymentcontroller) – `/api/v1/payments` (1)
- [PromotionController](#promotioncontroller) – `/api/v1/promotions` (3)
- [ReportController](#reportcontroller) – `/api/v1/reports` (14)
- [ReviewController](#reviewcontroller) – `/api/v1/reviews` (2)
- [SeederController](#seedercontroller) – `/api/v1/seeder` (1)
- [TeamController](#teamcontroller) – `/api/v1/teams` (18)
- [TournamentController](#tournamentcontroller) – `/api/v1/tournaments` (24)
- [UploadController](#uploadcontroller) – `/api/v1/uploads` (1)
- [UserSportController](#usersportcontroller) – `/api/auth/me/sports` (2)
- [WalletController](#walletcontroller) – `/api/v1/wallet` (7)
- [WithdrawalController](#withdrawalcontroller) – `/api/v1/wallet` (5)

## AccountsController

### GET `/api/accounts`

- Quyền: Đăng nhập, role `Admin`
- Mô tả: Admin: Lấy danh sách toàn bộ tài khoản
- Response `data` (`IEnumerable<AccountReponse>`):

```json
[
  {
    "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
    "username": "string",
    "fullName": "string",
    "phone": "string",
    "email": "string",
    "avatarUrl": "string",
    "fairPlayScore": 0,
    "isActive": false,
    "roleId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
    "roleName": "string",
    "walletBalance": 0,
    "createAt": "2026-10-22T08:00:00Z",
    "modifiedAt": "2026-10-22T08:00:00Z"
  }
]
```

### GET `/api/accounts/{id:guid}`

- Quyền: Đăng nhập, role `Admin`
- Mô tả: Admin: Xem chi tiết tài khoản theo ID
- Response `data` (`AccountReponse`):

```json
{
  "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "username": "string",
  "fullName": "string",
  "phone": "string",
  "email": "string",
  "avatarUrl": "string",
  "fairPlayScore": 0,
  "isActive": false,
  "roleId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "roleName": "string",
  "walletBalance": 0,
  "createAt": "2026-10-22T08:00:00Z",
  "modifiedAt": "2026-10-22T08:00:00Z"
}
```

### GET `/api/accounts/admin/by-phone`

- Quyền: Đăng nhập, role `Admin`
- Mô tả: Admin: Tra cứu đầy đủ thông tin tài khoản bằng SĐT (Chỉ Admin mới có quyền)
- Query: `phone` (String)
- Response `data` (`IEnumerable<AccountReponse>`):

```json
[
  {
    "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
    "username": "string",
    "fullName": "string",
    "phone": "string",
    "email": "string",
    "avatarUrl": "string",
    "fairPlayScore": 0,
    "isActive": false,
    "roleId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
    "roleName": "string",
    "walletBalance": 0,
    "createAt": "2026-10-22T08:00:00Z",
    "modifiedAt": "2026-10-22T08:00:00Z"
  }
]
```

### GET `/api/accounts/lookup`

- Quyền: Đăng nhập
- Mô tả: Người dùng đã đăng nhập: Tra cứu người dùng bằng SĐT để mời vào đội, chia tiền đặt sân (SĐT đã được che PhoneMasked để bảo mật). Bắt buộc đăng nhập và giới hạn số lần gọi để không bị dò hàng loạt SĐT ra họ tên
- Query: `phone` (String)
- Response `data` (`AccountLookupResponse`):

```json
{
  "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "fullName": "string",
  "avatarUrl": "string",
  "phoneMasked": "string"
}
```

### POST `/api/accounts`

- Quyền: Đăng nhập, role `Admin`
- Mô tả: Admin: Tạo tài khoản mới trực tiếp
- Body (`CreateAccountRequest`):

```json
{
  "username": "string",
  "password": "string",
  "fullName": "string",
  "phone": "string",
  "email": "string",
  "avatarUrl": "string",
  "fairPlayScore": 0,
  "isActive": false,
  "roleId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "walletBalance": 0
}
```
- Response `data` (`AccountReponse`):

```json
{
  "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "username": "string",
  "fullName": "string",
  "phone": "string",
  "email": "string",
  "avatarUrl": "string",
  "fairPlayScore": 0,
  "isActive": false,
  "roleId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "roleName": "string",
  "walletBalance": 0,
  "createAt": "2026-10-22T08:00:00Z",
  "modifiedAt": "2026-10-22T08:00:00Z"
}
```

### PUT `/api/accounts/{id:guid}`

- Quyền: Đăng nhập, role `Admin`
- Mô tả: Admin: Cập nhật thông tin tài khoản (Vai trò, Số dư, Trạng thái hoạt động,...)
- Body (`UpdateAccountRequest`):

```json
{
  "username": "string",
  "password": "string",
  "fullName": "string",
  "phone": "string",
  "email": "string",
  "avatarUrl": "string",
  "fairPlayScore": 0,
  "isActive": false,
  "roleId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "walletBalance": 0
}
```
- Response `data` (`AccountReponse`):

```json
{
  "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "username": "string",
  "fullName": "string",
  "phone": "string",
  "email": "string",
  "avatarUrl": "string",
  "fairPlayScore": 0,
  "isActive": false,
  "roleId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "roleName": "string",
  "walletBalance": 0,
  "createAt": "2026-10-22T08:00:00Z",
  "modifiedAt": "2026-10-22T08:00:00Z"
}
```

### DELETE `/api/accounts/{id:guid}`

- Quyền: Đăng nhập, role `Admin`
- Mô tả: Admin: Xóa tài khoản
- Response: `data`: luôn `null` (chỉ cần xem `statusCode` / `message`)

### PATCH `/api/accounts/{id:guid}/toggle-status`

- Quyền: Đăng nhập, role `Admin`
- Mô tả: Admin: Khóa hoặc Mở khóa tài khoản (Khi khóa sẽ lập tức thu hồi mọi phiên đăng nhập)
- Response `data` (`AccountReponse`):

```json
{
  "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "username": "string",
  "fullName": "string",
  "phone": "string",
  "email": "string",
  "avatarUrl": "string",
  "fairPlayScore": 0,
  "isActive": false,
  "roleId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "roleName": "string",
  "walletBalance": 0,
  "createAt": "2026-10-22T08:00:00Z",
  "modifiedAt": "2026-10-22T08:00:00Z"
}
```

## AdminDashboardController

_Dashboard tổng của Admin_

### GET `/api/v1/admin/dashboard`

- Quyền: Đăng nhập, role `Admin`
- Mô tả: Tổng quan hệ thống trong kỳ (mặc định 30 ngày gần nhất, ngày theo giờ Việt Nam, yyyy-MM-dd)
- Query: `fromDate` (DateTime?), `toDate` (DateTime?)
- Response `data` (`AdminDashboardResponse`):

```json
{
  "from": "2026-10-22T08:00:00Z",
  "to": "2026-10-22T08:00:00Z",
  "users": {
    "total": 0,
    "players": 0,
    "owners": 0,
    "admins": 0,
    "locked": 0,
    "newInRange": 0,
    "claimBanned": 0,
    "belowFairPlayThreshold": 0
  },
  "facilities": {
    "total": 0,
    "approved": 0,
    "pending": 0,
    "rejected": 0,
    "courts": 0
  },
  "bookings": {
    "inRange": 0,
    "paid": 0,
    "checkedIn": 0,
    "cancelled": 0,
    "pending": 0,
    "cancelRate": 0
  },
  "revenue": {
    "bookingGrossValue": 0,
    "platformRevenue": 0,
    "bookingCommissionRevenue": 0,
    "promotionRevenue": 0,
    "ownerBookingEarnings": 0,
    "totalDeposits": 0,
    "withdrawalsCompleted": 0,
    "totalWalletBalance": 0,
    "totalFrozenBalance": 0,
    "currentBookingFeePercent": 0
  },
  "tournaments": {
    "total": 0,
    "open": 0,
    "inProgress": 0,
    "finished": 0,
    "cancelled": 0,
    "locked": 0
  },
  "lfg": {
    "createdInRange": 0,
    "open": 0,
    "filled": 0,
    "cancelled": 0
  },
  "pending": {
    "facilityApprovals": 0,
    "ownerVerifications": 0,
    "withdrawals": 0,
    "withdrawalAmount": 0,
    "openReports": 0
  },
  "byDay": [
    {
      "date": "2026-10-22T08:00:00Z",
      "newUsers": 0,
      "bookings": 0,
      "bookingGrossValue": 0
    }
  ]
}
```

## AdminFacilityController

_Admin quản lý cơ sở thể thao: xem toàn bộ, duyệt / từ chối cơ sở mới, khóa / mở khóa cơ sở vi phạm, thống kê_

### GET `/api/v1/admin/facilities`

- Quyền: Đăng nhập, role `Admin`
- Mô tả: Danh sách toàn bộ cơ sở. Lọc: keyword (tên / địa chỉ cơ sở, tên / SĐT / email chủ sân), ownerId, status (ACTIVE | INACTIVE), approvalStatus (PENDING | APPROVED | REJECTED), isLocked, isDeleted. sortBy: newest | oldest | name | rating | bookings. Có phân trang
- Query: `keyword` (String), `ownerId` (Guid?), `status` (String), `approvalStatus` (String), `isLocked` (Boolean?), `isDeleted` (Boolean), `sortBy` (String), `page` (Int32), `pageSize` (Int32)
- Response `data` (`PagedResponse<AdminFacilityListItemResponse>`):

```json
{
  "page": 0,
  "pageSize": 0,
  "totalItems": 0,
  "totalPages": 0,
  "items": [
    {
      "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "name": "string",
      "address": "string",
      "thumbnailUrl": "string",
      "ownerId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "ownerName": "string",
      "ownerPhone": "string",
      "status": "string",
      "approvalStatus": "string",
      "isLocked": false,
      "lockedReason": "string",
      "isDeleted": false,
      "createAt": "2026-10-22T08:00:00Z",
      "courtCount": 0,
      "averageRating": 0,
      "reviewCount": 0,
      "totalBookings": 0,
      "openReportCount": 0
    }
  ]
}
```

### GET `/api/v1/admin/facilities/statistics`

- Quyền: Đăng nhập, role `Admin`
- Mô tả: Thống kê cơ sở: số lượng theo trạng thái / kiểm duyệt / khóa, cơ sở mới trong tháng, phân bố khu vực, top doanh thu, top đánh giá, bị khiếu nại nhiều nhất
- Response `data` (`AdminFacilityStatisticsResponse`):

```json
{
  "totalFacilities": 0,
  "publicFacilities": 0,
  "inactiveFacilities": 0,
  "pendingApproval": 0,
  "rejected": 0,
  "locked": 0,
  "deleted": 0,
  "newThisMonth": 0,
  "totalCourts": 0,
  "totalOwners": 0,
  "byArea": [
    {
      "area": "string",
      "count": 0
    }
  ],
  "topByRevenue": [
    {
      "facilityId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "facilityName": "string",
      "ownerName": "string",
      "revenue": 0,
      "averageRating": 0,
      "reviewCount": 0,
      "reportCount": 0
    }
  ],
  "topRated": [
    {
      "facilityId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "facilityName": "string",
      "ownerName": "string",
      "revenue": 0,
      "averageRating": 0,
      "reviewCount": 0,
      "reportCount": 0
    }
  ],
  "mostReported": [
    {
      "facilityId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "facilityName": "string",
      "ownerName": "string",
      "revenue": 0,
      "averageRating": 0,
      "reviewCount": 0,
      "reportCount": 0
    }
  ]
}
```

### GET `/api/v1/admin/facilities/{facilityId:guid}`

- Quyền: Đăng nhập, role `Admin`
- Mô tả: Chi tiết cơ sở (kể cả đã xóa): chủ sân, sân con, tiện ích, ảnh, thông tin duyệt / khóa, thống kê đơn đặt, doanh thu, khiếu nại, giải đấu
- Response `data` (`AdminFacilityDetailResponse`):

```json
{
  "isDeleted": false,
  "modifiedAt": "2026-10-22T08:00:00Z",
  "ownerName": "string",
  "ownerEmail": "string",
  "ownerPhone": "string",
  "ownerAvatarUrl": "string",
  "ownerIsActive": false,
  "reviewedAt": "2026-10-22T08:00:00Z",
  "reviewedById": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "reviewedByName": "string",
  "lockedAt": "2026-10-22T08:00:00Z",
  "lockedById": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "lockedByName": "string",
  "stats": {
    "totalBookings": 0,
    "upcomingBookings": 0,
    "cancelledBookings": 0,
    "revenue": 0,
    "totalReports": 0,
    "openReports": 0,
    "totalTournaments": 0
  },
  "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "ownerId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "name": "string",
  "address": "string",
  "province": "string",
  "district": "string",
  "latitude": 0,
  "longitude": 0,
  "description": "string",
  "rules": "string",
  "autoGenerateSlots": false,
  "phone": "string",
  "openTime": "08:00:00",
  "closeTime": "08:00:00",
  "status": "string",
  "approvalStatus": "string",
  "rejectReason": "string",
  "isLocked": false,
  "lockedReason": "string",
  "createAt": "2026-10-22T08:00:00Z",
  "images": [
    "string"
  ],
  "imageItems": [
    {
      "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "url": "string",
      "isThumbnail": false
    }
  ],
  "amenities": [
    {
      "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "name": "string",
      "iconCode": "string"
    }
  ],
  "courts": [
    {
      "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "facilityId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "categoryId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "categoryName": "string",
      "name": "string",
      "status": "string",
      "defaultPrice": 0,
      "courtType": "string",
      "isIndoor": false,
      "surfaceType": "string",
      "maxPlayers": 0,
      "teamSize": 0
    }
  ],
  "averageRating": 0,
  "reviewCount": 0
}
```

### PATCH `/api/v1/admin/facilities/{facilityId:guid}/approve`

- Quyền: Đăng nhập, role `Admin`
- Mô tả: Duyệt cơ sở: cơ sở hiện công khai và nhận đặt sân; chủ sân nhận thông báo
- Response: `data`:

Object ẩn danh (tên field viết camelCase):

```csharp
new { facility.Id, facility.ApprovalStatus }
```

### PATCH `/api/v1/admin/facilities/{facilityId:guid}/reject`

- Quyền: Đăng nhập, role `Admin`
- Mô tả: Từ chối cơ sở đang chờ duyệt (bắt buộc lý do). Chủ sân nhận thông báo; khi chủ sân sửa lại thông tin, cơ sở tự động về trạng thái chờ duyệt
- Body (`RejectFacilityRequest`):

```json
{
  "reason": "string"
}
```
- Response: `data`:

Object ẩn danh (tên field viết camelCase):

```csharp
new { facility.Id, facility.ApprovalStatus, facility.RejectReason }
```

### PATCH `/api/v1/admin/facilities/{facilityId:guid}/lock`

- Quyền: Đăng nhập, role `Admin`
- Mô tả: Khóa cơ sở vi phạm (bắt buộc lý do): ẩn khỏi tìm kiếm, chặn đặt mới, chủ sân không tự mở lại được. cancelUpcomingBookings = true: hủy và hoàn tiền 100% mọi đơn sắp tới
- Body (`LockFacilityRequest`):

```json
{
  "reason": "string",
  "cancelUpcomingBookings": false
}
```
- Response: `data`:

Object ẩn danh (tên field viết camelCase):

```csharp
new { facility.Id, facility.IsLocked, facility.LockedReason, UpcomingBookings = upcomingIds.Count, CancelledBookings = cancelled, FailedCancellations = failed }
```

### PATCH `/api/v1/admin/facilities/{facilityId:guid}/unlock`

- Quyền: Đăng nhập, role `Admin`
- Mô tả: Mở khóa cơ sở; chủ sân nhận thông báo
- Response: `data`:

Object ẩn danh (tên field viết camelCase):

```csharp
new { facility.Id, facility.IsLocked }
```

## AdminFacilityReviewController

_Admin kiểm duyệt đánh giá cơ sở: xem toàn bộ, thống kê, ẩn/hiện đánh giá vi phạm. Xóa hẳn đánh giá: DELETE /api/v1/facility-reviews/{reviewId}_

### GET `/api/v1/admin/facility-reviews`

- Quyền: Đăng nhập, role `Admin`
- Mô tả: Danh sách toàn bộ đánh giá. Lọc: facilityId, userId, rating, keyword, fromDate, toDate, status (all | visible | hidden), replied (true/false); có phân trang
- Query: `facilityId` (Guid?), `userId` (Guid?), `rating` (Int32?), `keyword` (String), `fromDate` (DateTimeOffset?), `toDate` (DateTimeOffset?), `status` (String), `replied` (Boolean?), `page` (Int32), `pageSize` (Int32)
- Response `data` (`PagedResponse<AdminFacilityReviewResponse>`):

```json
{
  "page": 0,
  "pageSize": 0,
  "totalItems": 0,
  "totalPages": 0,
  "items": [
    {
      "userEmail": "string",
      "facilityOwnerId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "facilityOwnerName": "string",
      "hiddenAt": "2026-10-22T08:00:00Z",
      "hiddenById": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "hiddenByName": "string",
      "facilityId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "facilityName": "string",
      "facilityAddress": "string",
      "facilityThumbnailUrl": "string",
      "isHidden": false,
      "hiddenReason": "string",
      "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "userId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "userFullName": "string",
      "userAvatarUrl": "string",
      "rating": 0,
      "comment": "string",
      "createdAt": "2026-10-22T08:00:00Z",
      "ownerReply": "string",
      "repliedAt": "2026-10-22T08:00:00Z"
    }
  ]
}
```

### GET `/api/v1/admin/facility-reviews/statistics`

- Quyền: Đăng nhập, role `Admin`
- Mô tả: Thống kê đánh giá toàn hệ thống: tổng / đang hiện / đã ẩn, điểm trung bình, phân bố số sao, tỷ lệ chủ sân phản hồi, review mới 30 ngày, top 5 cơ sở điểm cao nhất / thấp nhất
- Response `data` (`AdminReviewStatisticsResponse`):

```json
{
  "totalReviews": 0,
  "visibleReviews": 0,
  "hiddenReviews": 0,
  "averageRating": 0,
  "newReviewsLast30Days": 0,
  "ownerReplyRate": 0,
  "ratingDistribution": {
    "0": 0
  },
  "topRatedFacilities": [
    {
      "facilityId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "facilityName": "string",
      "totalReviews": 0,
      "averageRating": 0,
      "unrepliedCount": 0,
      "ratingDistribution": {
        "0": 0
      }
    }
  ],
  "lowestRatedFacilities": [
    {
      "facilityId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "facilityName": "string",
      "totalReviews": 0,
      "averageRating": 0,
      "unrepliedCount": 0,
      "ratingDistribution": {
        "0": 0
      }
    }
  ]
}
```

### GET `/api/v1/admin/facility-reviews/{reviewId:guid}`

- Quyền: Đăng nhập, role `Admin`
- Mô tả: Xem chi tiết 1 đánh giá (kể cả đã ẩn), kèm thông tin người viết, chủ sân và người ẩn
- Response `data` (`AdminFacilityReviewResponse`):

```json
{
  "userEmail": "string",
  "facilityOwnerId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "facilityOwnerName": "string",
  "hiddenAt": "2026-10-22T08:00:00Z",
  "hiddenById": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "hiddenByName": "string",
  "facilityId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "facilityName": "string",
  "facilityAddress": "string",
  "facilityThumbnailUrl": "string",
  "isHidden": false,
  "hiddenReason": "string",
  "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "userId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "userFullName": "string",
  "userAvatarUrl": "string",
  "rating": 0,
  "comment": "string",
  "createdAt": "2026-10-22T08:00:00Z",
  "ownerReply": "string",
  "repliedAt": "2026-10-22T08:00:00Z"
}
```

### PATCH `/api/v1/admin/facility-reviews/{reviewId:guid}/hide`

- Quyền: Đăng nhập, role `Admin`
- Mô tả: Ẩn đánh giá vi phạm (bắt buộc nhập lý do). Đánh giá bị ẩn không hiển thị công khai, không tính vào điểm trung bình và người viết sẽ nhận được thông báo
- Body (`HideFacilityReviewRequest`):

```json
{
  "reason": "string"
}
```
- Response `data` (`AdminFacilityReviewResponse`):

```json
{
  "userEmail": "string",
  "facilityOwnerId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "facilityOwnerName": "string",
  "hiddenAt": "2026-10-22T08:00:00Z",
  "hiddenById": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "hiddenByName": "string",
  "facilityId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "facilityName": "string",
  "facilityAddress": "string",
  "facilityThumbnailUrl": "string",
  "isHidden": false,
  "hiddenReason": "string",
  "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "userId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "userFullName": "string",
  "userAvatarUrl": "string",
  "rating": 0,
  "comment": "string",
  "createdAt": "2026-10-22T08:00:00Z",
  "ownerReply": "string",
  "repliedAt": "2026-10-22T08:00:00Z"
}
```

### PATCH `/api/v1/admin/facility-reviews/{reviewId:guid}/unhide`

- Quyền: Đăng nhập, role `Admin`
- Mô tả: Hiển thị lại đánh giá đã ẩn (khi xử lý nhầm hoặc khiếu nại được chấp nhận)
- Response `data` (`AdminFacilityReviewResponse`):

```json
{
  "userEmail": "string",
  "facilityOwnerId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "facilityOwnerName": "string",
  "hiddenAt": "2026-10-22T08:00:00Z",
  "hiddenById": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "hiddenByName": "string",
  "facilityId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "facilityName": "string",
  "facilityAddress": "string",
  "facilityThumbnailUrl": "string",
  "isHidden": false,
  "hiddenReason": "string",
  "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "userId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "userFullName": "string",
  "userAvatarUrl": "string",
  "rating": 0,
  "comment": "string",
  "createdAt": "2026-10-22T08:00:00Z",
  "ownerReply": "string",
  "repliedAt": "2026-10-22T08:00:00Z"
}
```

## AdminFairPlayController

_Admin quản lý điểm Fair Play (thang 0-100 = trung bình sao x20 + điều chỉnh của Admin / phạt khiếu nại). Người dưới ngưỡng tối thiểu hoặc bị cấm sẽ không nhận được suất Flash Claim_

### GET `/api/v1/admin/fair-play/statistics`

- Quyền: Đăng nhập, role `Admin`
- Response `data` (`FairPlayStatisticsResponse`):

```json
{
  "minClaimScore": 0,
  "averageScore": 0,
  "totalUsers": 0,
  "belowThresholdUsers": 0,
  "claimBannedUsers": 0,
  "totalRatings": 0,
  "hiddenRatings": 0,
  "ratingsLast30Days": 0,
  "scoreDistribution": {
    "string": 0
  }
}
```

### GET `/api/v1/admin/fair-play/users`

- Quyền: Đăng nhập, role `Admin`
- Mô tả: Danh sách người dùng theo điểm. sortBy: score_asc (mặc định) | score_desc | ratings_desc | name; claimBlocked: true/false
- Query: `keyword` (String), `maxScore` (Decimal?), `claimBlocked` (Boolean?), `sortBy` (String), `page` (Int32), `pageSize` (Int32)
- Response `data` (`PagedResponse<FairPlayUserItemResponse>`):

```json
{
  "page": 0,
  "pageSize": 0,
  "totalItems": 0,
  "totalPages": 0,
  "items": [
    {
      "userId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "fullName": "string",
      "username": "string",
      "avatarUrl": "string",
      "role": "string",
      "fairPlayScore": 0,
      "ratingCount": 0,
      "lowRatingCount": 0,
      "isClaimBlocked": false,
      "isClaimBanned": false,
      "claimBanReason": "string",
      "claimBannedUntil": "2026-10-22T08:00:00Z",
      "isActive": false
    }
  ]
}
```

### GET `/api/v1/admin/fair-play/users/{userId:guid}`

- Quyền: Đăng nhập, role `Admin`
- Mô tả: Chi tiết điểm: các đánh giá nhận được (kể cả đã ẩn) và lịch sử điều chỉnh
- Response `data` (`FairPlayUserDetailResponse`):

```json
{
  "averageRating": 0,
  "ratingScore": 0,
  "totalAdjustment": 0,
  "minClaimScore": 0,
  "ratingsGiven": 0,
  "ratings": [
    {
      "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "reviewerId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "reviewerName": "string",
      "revieweeId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "revieweeName": "string",
      "contextId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "score": 0,
      "comment": "string",
      "isHidden": false,
      "hiddenReason": "string",
      "createdAt": "2026-10-22T08:00:00Z"
    }
  ],
  "adjustments": [
    {
      "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "delta": 0,
      "reason": "string",
      "source": "string",
      "referenceId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "createdById": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "createdByName": "string",
      "createdAt": "2026-10-22T08:00:00Z"
    }
  ],
  "userId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "fullName": "string",
  "username": "string",
  "avatarUrl": "string",
  "role": "string",
  "fairPlayScore": 0,
  "ratingCount": 0,
  "lowRatingCount": 0,
  "isClaimBlocked": false,
  "isClaimBanned": false,
  "claimBanReason": "string",
  "claimBannedUntil": "2026-10-22T08:00:00Z",
  "isActive": false
}
```

### POST `/api/v1/admin/fair-play/users/{userId:guid}/adjust`

- Quyền: Đăng nhập, role `Admin`
- Mô tả: Cộng (delta dương) / trừ (delta âm) điểm, bắt buộc lý do; người chơi nhận thông báo
- Body (`AdjustFairPlayRequest`):

```json
{
  "delta": 0,
  "reason": "string"
}
```
- Response `data` (`FairPlayUserDetailResponse`):

```json
{
  "averageRating": 0,
  "ratingScore": 0,
  "totalAdjustment": 0,
  "minClaimScore": 0,
  "ratingsGiven": 0,
  "ratings": [
    {
      "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "reviewerId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "reviewerName": "string",
      "revieweeId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "revieweeName": "string",
      "contextId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "score": 0,
      "comment": "string",
      "isHidden": false,
      "hiddenReason": "string",
      "createdAt": "2026-10-22T08:00:00Z"
    }
  ],
  "adjustments": [
    {
      "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "delta": 0,
      "reason": "string",
      "source": "string",
      "referenceId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "createdById": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "createdByName": "string",
      "createdAt": "2026-10-22T08:00:00Z"
    }
  ],
  "userId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "fullName": "string",
  "username": "string",
  "avatarUrl": "string",
  "role": "string",
  "fairPlayScore": 0,
  "ratingCount": 0,
  "lowRatingCount": 0,
  "isClaimBlocked": false,
  "isClaimBanned": false,
  "claimBanReason": "string",
  "claimBannedUntil": "2026-10-22T08:00:00Z",
  "isActive": false
}
```

### PATCH `/api/v1/admin/fair-play/users/{userId:guid}/claim-ban`

- Quyền: Đăng nhập, role `Admin`
- Mô tả: Cấm nhận suất Flash Claim (days bỏ trống = vô thời hạn)
- Body (`ClaimBanRequest`):

```json
{
  "reason": "string",
  "days": 0
}
```
- Response `data` (`FairPlayUserDetailResponse`):

```json
{
  "averageRating": 0,
  "ratingScore": 0,
  "totalAdjustment": 0,
  "minClaimScore": 0,
  "ratingsGiven": 0,
  "ratings": [
    {
      "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "reviewerId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "reviewerName": "string",
      "revieweeId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "revieweeName": "string",
      "contextId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "score": 0,
      "comment": "string",
      "isHidden": false,
      "hiddenReason": "string",
      "createdAt": "2026-10-22T08:00:00Z"
    }
  ],
  "adjustments": [
    {
      "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "delta": 0,
      "reason": "string",
      "source": "string",
      "referenceId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "createdById": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "createdByName": "string",
      "createdAt": "2026-10-22T08:00:00Z"
    }
  ],
  "userId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "fullName": "string",
  "username": "string",
  "avatarUrl": "string",
  "role": "string",
  "fairPlayScore": 0,
  "ratingCount": 0,
  "lowRatingCount": 0,
  "isClaimBlocked": false,
  "isClaimBanned": false,
  "claimBanReason": "string",
  "claimBannedUntil": "2026-10-22T08:00:00Z",
  "isActive": false
}
```

### PATCH `/api/v1/admin/fair-play/users/{userId:guid}/claim-unban`

- Quyền: Đăng nhập, role `Admin`
- Response `data` (`FairPlayUserDetailResponse`):

```json
{
  "averageRating": 0,
  "ratingScore": 0,
  "totalAdjustment": 0,
  "minClaimScore": 0,
  "ratingsGiven": 0,
  "ratings": [
    {
      "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "reviewerId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "reviewerName": "string",
      "revieweeId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "revieweeName": "string",
      "contextId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "score": 0,
      "comment": "string",
      "isHidden": false,
      "hiddenReason": "string",
      "createdAt": "2026-10-22T08:00:00Z"
    }
  ],
  "adjustments": [
    {
      "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "delta": 0,
      "reason": "string",
      "source": "string",
      "referenceId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "createdById": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "createdByName": "string",
      "createdAt": "2026-10-22T08:00:00Z"
    }
  ],
  "userId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "fullName": "string",
  "username": "string",
  "avatarUrl": "string",
  "role": "string",
  "fairPlayScore": 0,
  "ratingCount": 0,
  "lowRatingCount": 0,
  "isClaimBlocked": false,
  "isClaimBanned": false,
  "claimBanReason": "string",
  "claimBannedUntil": "2026-10-22T08:00:00Z",
  "isActive": false
}
```

### GET `/api/v1/admin/fair-play/ratings`

- Quyền: Đăng nhập, role `Admin`
- Mô tả: Danh sách đánh giá để kiểm duyệt. userId: người đánh giá hoặc được đánh giá; maxStars: lọc đánh giá thấp
- Query: `userId` (Guid?), `maxStars` (Int32?), `hidden` (Boolean?), `page` (Int32), `pageSize` (Int32)
- Response `data` (`PagedResponse<FairPlayRatingItemResponse>`):

```json
{
  "page": 0,
  "pageSize": 0,
  "totalItems": 0,
  "totalPages": 0,
  "items": [
    {
      "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "reviewerId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "reviewerName": "string",
      "revieweeId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "revieweeName": "string",
      "contextId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "score": 0,
      "comment": "string",
      "isHidden": false,
      "hiddenReason": "string",
      "createdAt": "2026-10-22T08:00:00Z"
    }
  ]
}
```

### PATCH `/api/v1/admin/fair-play/ratings/{ratingId:guid}/hide`

- Quyền: Đăng nhập, role `Admin`
- Mô tả: Ẩn đánh giá ác ý (không tính vào điểm), bắt buộc lý do
- Body (`ReasonRequest`):

```json
{
  "reason": "string"
}
```
- Response `data` (`FairPlayRatingItemResponse`):

```json
{
  "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "reviewerId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "reviewerName": "string",
  "revieweeId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "revieweeName": "string",
  "contextId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "score": 0,
  "comment": "string",
  "isHidden": false,
  "hiddenReason": "string",
  "createdAt": "2026-10-22T08:00:00Z"
}
```

### PATCH `/api/v1/admin/fair-play/ratings/{ratingId:guid}/unhide`

- Quyền: Đăng nhập, role `Admin`
- Response `data` (`FairPlayRatingItemResponse`):

```json
{
  "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "reviewerId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "reviewerName": "string",
  "revieweeId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "revieweeName": "string",
  "contextId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "score": 0,
  "comment": "string",
  "isHidden": false,
  "hiddenReason": "string",
  "createdAt": "2026-10-22T08:00:00Z"
}
```

### GET `/api/v1/admin/fair-play/settings`

- Quyền: Đăng nhập, role `Admin`
- Mô tả: Ngưỡng điểm tối thiểu để nhận suất Flash Claim (mặc định 50)
- Response `data` (`FairPlaySettingsRequest`):

```json
{
  "minClaimScore": 0
}
```

### PUT `/api/v1/admin/fair-play/settings`

- Quyền: Đăng nhập, role `Admin`
- Body (`FairPlaySettingsRequest`):

```json
{
  "minClaimScore": 0
}
```
- Response `data` (`FairPlaySettingsRequest`):

```json
{
  "minClaimScore": 0
}
```

## AdminLfgController

_Admin quản lý kèo LFG: xem toàn bộ, chi tiết (người tham gia, booking, giao dịch), thống kê, hủy kèo vi phạm_

### GET `/api/v1/admin/lfgs`

- Quyền: Đăng nhập, role `Admin`
- Mô tả: Danh sách toàn bộ kèo. Lọc: status (all | open | filled | cancelled | expired), hostId, facilityId, categoryId, fromDate / toDate (giờ chơi), keyword (tên / SĐT chủ kèo, tên cơ sở, mô tả); có phân trang
- Query: `status` (String), `hostId` (Guid?), `facilityId` (Guid?), `categoryId` (Guid?), `fromDate` (DateTimeOffset?), `toDate` (DateTimeOffset?), `keyword` (String), `page` (Int32), `pageSize` (Int32)
- Response `data` (`PagedResponse<AdminLfgListItemResponse>`):

```json
{
  "page": 0,
  "pageSize": 0,
  "totalItems": 0,
  "totalPages": 0,
  "items": [
    {
      "hostPhone": "string",
      "acceptedCount": 0,
      "pendingCount": 0,
      "totalCollected": 0,
      "heldAmount": 0,
      "releasedAmount": 0,
      "bookingStatus": "string",
      "isExpired": false,
      "cancelledAt": "2026-10-22T08:00:00Z",
      "cancelReason": "string",
      "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "bookingId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "hostId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "hostName": "string",
      "hostAvatarUrl": "string",
      "hostFairPlayScore": 0,
      "facilityId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "facilityName": "string",
      "facilityAddress": "string",
      "latitude": 0,
      "longitude": 0,
      "distanceKm": 0,
      "courtId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "courtName": "string",
      "sportCategoryId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "sportName": "string",
      "startTime": "2026-10-22T08:00:00Z",
      "endTime": "2026-10-22T08:00:00Z",
      "skillLevelTag": "string",
      "description": "string",
      "totalSlots": 0,
      "remainingSlots": 0,
      "sideSize": 0,
      "format": "string",
      "pricePerPerson": 0,
      "requireApproval": false,
      "status": "string",
      "isStarted": false,
      "lockAt": "2026-10-22T08:00:00Z",
      "isLocked": false,
      "createdAt": "2026-10-22T08:00:00Z"
    }
  ]
}
```

### GET `/api/v1/admin/lfgs/statistics`

- Quyền: Đăng nhập, role `Admin`
- Mô tả: Thống kê kèo: tổng / đang mở / đủ người / bị hủy / quá hạn, tỷ lệ lấp đầy, tiền đang giữ, môn được ghép nhiều nhất
- Response `data` (`AdminLfgStatisticsResponse`):

```json
{
  "totalCards": 0,
  "openCards": 0,
  "filledCards": 0,
  "cancelledCards": 0,
  "expiredCards": 0,
  "fillRate": 0,
  "slotFillRate": 0,
  "activeParticipants": 0,
  "totalCollected": 0,
  "totalHeld": 0,
  "totalReleased": 0,
  "newCardsThisMonth": 0,
  "topSports": [
    {
      "sportCategoryId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "sportName": "string",
      "cardCount": 0,
      "filledCount": 0
    }
  ]
}
```

### GET `/api/v1/admin/lfgs/{cardId:guid}`

- Quyền: Đăng nhập, role `Admin`
- Mô tả: Chi tiết kèo: chủ kèo, người tham gia (mọi trạng thái), đơn đặt sân và toàn bộ giao dịch liên quan
- Response `data` (`AdminLfgDetailResponse`):

```json
{
  "hostEmail": "string",
  "bookingTotalAmount": 0,
  "participants": [
    {
      "userId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "fullName": "string",
      "avatarUrl": "string",
      "fairPlayScore": 0,
      "status": "string",
      "paymentStatus": "string",
      "amountPaid": 0,
      "settledAt": "2026-10-22T08:00:00Z",
      "isCheckedIn": false,
      "joinedAt": "2026-10-22T08:00:00Z",
      "side": "string",
      "invitedById": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "invitedByName": "string",
      "paidById": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "paidByName": "string",
      "inviteExpiresAt": "2026-10-22T08:00:00Z"
    }
  ],
  "transactions": [
    {
      "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "userId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "userName": "string",
      "type": "string",
      "amount": 0,
      "status": "string",
      "source": "string",
      "createdAt": "2026-10-22T08:00:00Z"
    }
  ],
  "hostPhone": "string",
  "acceptedCount": 0,
  "pendingCount": 0,
  "totalCollected": 0,
  "heldAmount": 0,
  "releasedAmount": 0,
  "bookingStatus": "string",
  "isExpired": false,
  "cancelledAt": "2026-10-22T08:00:00Z",
  "cancelReason": "string",
  "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "bookingId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "hostId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "hostName": "string",
  "hostAvatarUrl": "string",
  "hostFairPlayScore": 0,
  "facilityId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "facilityName": "string",
  "facilityAddress": "string",
  "latitude": 0,
  "longitude": 0,
  "distanceKm": 0,
  "courtId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "courtName": "string",
  "sportCategoryId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "sportName": "string",
  "startTime": "2026-10-22T08:00:00Z",
  "endTime": "2026-10-22T08:00:00Z",
  "skillLevelTag": "string",
  "description": "string",
  "totalSlots": 0,
  "remainingSlots": 0,
  "sideSize": 0,
  "format": "string",
  "pricePerPerson": 0,
  "requireApproval": false,
  "status": "string",
  "isStarted": false,
  "lockAt": "2026-10-22T08:00:00Z",
  "isLocked": false,
  "createdAt": "2026-10-22T08:00:00Z"
}
```

### POST `/api/v1/admin/lfgs/{cardId:guid}/cancel`

- Quyền: Đăng nhập, role `Admin`
- Mô tả: Hủy kèo vi phạm (bắt buộc lý do): người tham gia được hoàn 100%, mọi người nhận thông báo. cancelBooking = true để hủy luôn đơn đặt sân của chủ kèo (hoàn tiền sân theo bookingRefundPercentage)
- Body (`AdminCancelLfgRequest`):

```json
{
  "reason": "string",
  "cancelBooking": false,
  "bookingRefundPercentage": 0
}
```
- Response: `data` (tùy trường hợp):

`AdminCancelBookingRequest`:

```json
{
  "reason": "string",
  "refundPercentage": 0,
  "lockSlotAfterCancel": false
}
```

Object ẩn danh (tên field viết camelCase):

```csharp
new { lfgCardId = cardId, refundedParticipants = result.RefundedCount, totalRefunded = result.TotalRefunded, bookingCancelled = false }
```

## AdminMasterDataController

_Admin quản lý danh mục dùng chung: môn thể thao và tiện ích. Xóa là xóa mềm, có thể khôi phục_

### GET `/api/v1/admin/master-data/sports`

- Quyền: Đăng nhập, role `Admin`
- Mô tả: Danh sách môn thể thao kèm số sân con / giải đấu đang dùng (includeDeleted = true để xem cả môn đã xóa)
- Query: `includeDeleted` (Boolean)
- Response `data` (`IEnumerable<AdminSportCategoryResponse>`):

```json
[
  {
    "isDeleted": false,
    "courtCount": 0,
    "tournamentCount": 0,
    "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
    "name": "string",
    "rulesDescription": "string",
    "scoringRule": "string",
    "scoringMode": "string",
    "defaultSlotMinutes": 0,
    "minTeamSize": 0,
    "maxTeamSize": 0
  }
]
```

### POST `/api/v1/admin/master-data/sports`

- Quyền: Đăng nhập, role `Admin`
- Mô tả: Thêm môn thể thao (tên không trùng)
- Body (`SportCategoryRequest`):

```json
{
  "name": "string",
  "rulesDescription": "string",
  "scoringRule": "string",
  "defaultSlotMinutes": 0,
  "minTeamSize": 0,
  "maxTeamSize": 0
}
```
- Response `data` (`AdminSportCategoryResponse`):

```json
{
  "isDeleted": false,
  "courtCount": 0,
  "tournamentCount": 0,
  "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "name": "string",
  "rulesDescription": "string",
  "scoringRule": "string",
  "scoringMode": "string",
  "defaultSlotMinutes": 0,
  "minTeamSize": 0,
  "maxTeamSize": 0
}
```

### PUT `/api/v1/admin/master-data/sports/{id:guid}`

- Quyền: Đăng nhập, role `Admin`
- Body (`SportCategoryRequest`):

```json
{
  "name": "string",
  "rulesDescription": "string",
  "scoringRule": "string",
  "defaultSlotMinutes": 0,
  "minTeamSize": 0,
  "maxTeamSize": 0
}
```
- Response `data` (`AdminSportCategoryResponse`):

```json
{
  "isDeleted": false,
  "courtCount": 0,
  "tournamentCount": 0,
  "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "name": "string",
  "rulesDescription": "string",
  "scoringRule": "string",
  "scoringMode": "string",
  "defaultSlotMinutes": 0,
  "minTeamSize": 0,
  "maxTeamSize": 0
}
```

### DELETE `/api/v1/admin/master-data/sports/{id:guid}`

- Quyền: Đăng nhập, role `Admin`
- Mô tả: Xóa môn thể thao; bị chặn nếu còn sân con hoặc giải đấu chưa kết thúc đang dùng
- Response: `data`: luôn `null` (chỉ cần xem `statusCode` / `message`)

### PATCH `/api/v1/admin/master-data/sports/{id:guid}/restore`

- Quyền: Đăng nhập, role `Admin`
- Response `data` (`AdminSportCategoryResponse`):

```json
{
  "isDeleted": false,
  "courtCount": 0,
  "tournamentCount": 0,
  "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "name": "string",
  "rulesDescription": "string",
  "scoringRule": "string",
  "scoringMode": "string",
  "defaultSlotMinutes": 0,
  "minTeamSize": 0,
  "maxTeamSize": 0
}
```

### GET `/api/v1/admin/master-data/amenities`

- Quyền: Đăng nhập, role `Admin`
- Mô tả: Danh sách tiện ích kèm số cơ sở đang gắn (includeDeleted = true để xem cả tiện ích đã xóa)
- Query: `includeDeleted` (Boolean)
- Response `data` (`IEnumerable<AdminAmenityResponse>`):

```json
[
  {
    "isDeleted": false,
    "facilityCount": 0,
    "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
    "name": "string",
    "iconCode": "string"
  }
]
```

### POST `/api/v1/admin/master-data/amenities`

- Quyền: Đăng nhập, role `Admin`
- Body (`AmenityRequest`):

```json
{
  "name": "string",
  "iconCode": "string"
}
```
- Response `data` (`AdminAmenityResponse`):

```json
{
  "isDeleted": false,
  "facilityCount": 0,
  "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "name": "string",
  "iconCode": "string"
}
```

### PUT `/api/v1/admin/master-data/amenities/{id:guid}`

- Quyền: Đăng nhập, role `Admin`
- Body (`AmenityRequest`):

```json
{
  "name": "string",
  "iconCode": "string"
}
```
- Response `data` (`AdminAmenityResponse`):

```json
{
  "isDeleted": false,
  "facilityCount": 0,
  "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "name": "string",
  "iconCode": "string"
}
```

### DELETE `/api/v1/admin/master-data/amenities/{id:guid}`

- Quyền: Đăng nhập, role `Admin`
- Mô tả: Xóa tiện ích và gỡ khỏi các cơ sở đang gắn
- Response: `data`:

Object ẩn danh (tên field viết camelCase):

```csharp
new { RemovedFromFacilities = removed }
```

### PATCH `/api/v1/admin/master-data/amenities/{id:guid}/restore`

- Quyền: Đăng nhập, role `Admin`
- Response `data` (`AdminAmenityResponse`):

```json
{
  "isDeleted": false,
  "facilityCount": 0,
  "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "name": "string",
  "iconCode": "string"
}
```

## AdminNotificationController

_Admin gửi thông báo hệ thống (ngay / hẹn giờ), xem lịch sử, thu hồi, thống kê thông báo_

### POST `/api/v1/admin/notifications/broadcast`

- Quyền: Đăng nhập, role `Admin`
- Mô tả: Gửi thông báo hệ thống. target: ALL (Player + Owner) | PLAYER | OWNER | USERS (kèm userIds). Có thể gắn referenceType + referenceId; scheduledAt để hẹn giờ gửi (bỏ trống = gửi ngay)
- Body (`CreateBroadcastRequest`):

```json
{
  "title": "string",
  "body": "string",
  "target": "string",
  "userIds": [
    "3fa85f64-5717-4562-b3fc-2c963f66afa6"
  ],
  "referenceType": "string",
  "referenceId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "scheduledAt": "2026-10-22T08:00:00Z"
}
```
- Response `data` (`BroadcastResponse`):

```json
{
  "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "title": "string",
  "body": "string",
  "target": "string",
  "targetUserCount": 0,
  "referenceType": "string",
  "referenceId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "status": "string",
  "scheduledAt": "2026-10-22T08:00:00Z",
  "sentAt": "2026-10-22T08:00:00Z",
  "recalledAt": "2026-10-22T08:00:00Z",
  "recipientCount": 0,
  "readCount": 0,
  "readRate": 0,
  "createdById": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "createdByName": "string",
  "createdAt": "2026-10-22T08:00:00Z"
}
```

### GET `/api/v1/admin/notifications/broadcasts`

- Quyền: Đăng nhập, role `Admin`
- Mô tả: Lịch sử các đợt thông báo: số người nhận, số đã đọc, tỷ lệ đọc. Lọc status: SCHEDULED | SENT | CANCELLED | RECALLED
- Query: `status` (String), `page` (Int32), `pageSize` (Int32)
- Response `data` (`PagedResponse<BroadcastResponse>`):

```json
{
  "page": 0,
  "pageSize": 0,
  "totalItems": 0,
  "totalPages": 0,
  "items": [
    {
      "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "title": "string",
      "body": "string",
      "target": "string",
      "targetUserCount": 0,
      "referenceType": "string",
      "referenceId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "status": "string",
      "scheduledAt": "2026-10-22T08:00:00Z",
      "sentAt": "2026-10-22T08:00:00Z",
      "recalledAt": "2026-10-22T08:00:00Z",
      "recipientCount": 0,
      "readCount": 0,
      "readRate": 0,
      "createdById": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "createdByName": "string",
      "createdAt": "2026-10-22T08:00:00Z"
    }
  ]
}
```

### GET `/api/v1/admin/notifications/broadcasts/{id:guid}`

- Quyền: Đăng nhập, role `Admin`
- Mô tả: Chi tiết một đợt thông báo
- Response `data` (`BroadcastResponse`):

```json
{
  "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "title": "string",
  "body": "string",
  "target": "string",
  "targetUserCount": 0,
  "referenceType": "string",
  "referenceId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "status": "string",
  "scheduledAt": "2026-10-22T08:00:00Z",
  "sentAt": "2026-10-22T08:00:00Z",
  "recalledAt": "2026-10-22T08:00:00Z",
  "recipientCount": 0,
  "readCount": 0,
  "readRate": 0,
  "createdById": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "createdByName": "string",
  "createdAt": "2026-10-22T08:00:00Z"
}
```

### DELETE `/api/v1/admin/notifications/broadcasts/{id:guid}`

- Quyền: Đăng nhập, role `Admin`
- Mô tả: Hủy đợt hẹn giờ chưa gửi, hoặc thu hồi đợt đã gửi (ẩn khỏi hộp thư của người nhận)
- Response: `data`:

Object ẩn danh (tên field viết camelCase):

```csharp
new { recalled }
```

### GET `/api/v1/admin/notifications/statistics`

- Quyền: Đăng nhập, role `Admin`
- Mô tả: Thống kê thông báo trong days ngày gần nhất (mặc định 30): tổng gửi / đã đọc, tỷ lệ đọc theo nhóm, theo ngày
- Query: `days` (Int32)
- Response `data` (`AdminNotificationStatisticsResponse`):

```json
{
  "days": 0,
  "totalSent": 0,
  "totalRead": 0,
  "readRate": 0,
  "broadcastsSent": 0,
  "broadcastsScheduled": 0,
  "byType": [
    {
      "type": "string",
      "total": 0,
      "read": 0,
      "readRate": 0
    }
  ],
  "daily": [
    {
      "date": "string",
      "sent": 0,
      "read": 0
    }
  ]
}
```

## AdminOwnerVerificationController

_Admin duyệt hồ sơ xác minh danh tính (eKYC) của chủ sân_

### GET `/api/v1/admin/owner-verifications`

- Quyền: Đăng nhập, role `Admin`
- Mô tả: Danh sách hồ sơ (chờ duyệt lên trước; CCCD chỉ hiện 4 số cuối). Lọc: status, keyword
- Query: `status` (String), `keyword` (String), `page` (Int32), `pageSize` (Int32)
- Response `data` (`PagedResponse<OwnerVerificationResponse>`):

```json
{
  "page": 0,
  "pageSize": 0,
  "totalItems": 0,
  "totalPages": 0,
  "items": [
    {
      "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "userId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "accountName": "string",
      "accountEmail": "string",
      "accountPhone": "string",
      "fullName": "string",
      "idNumber": "string",
      "dateOfBirth": "2026-10-22T08:00:00Z",
      "address": "string",
      "idFrontImageUrl": "string",
      "idBackImageUrl": "string",
      "selfieImageUrl": "string",
      "businessLicenseUrl": "string",
      "status": "string",
      "rejectReason": "string",
      "reviewedAt": "2026-10-22T08:00:00Z",
      "createdAt": "2026-10-22T08:00:00Z"
    }
  ]
}
```

### GET `/api/v1/admin/owner-verifications/{id:guid}`

- Quyền: Đăng nhập, role `Admin`
- Mô tả: Chi tiết hồ sơ kèm ảnh CCCD, ảnh chân dung
- Response `data` (`OwnerVerificationResponse`):

```json
{
  "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "userId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "accountName": "string",
  "accountEmail": "string",
  "accountPhone": "string",
  "fullName": "string",
  "idNumber": "string",
  "dateOfBirth": "2026-10-22T08:00:00Z",
  "address": "string",
  "idFrontImageUrl": "string",
  "idBackImageUrl": "string",
  "selfieImageUrl": "string",
  "businessLicenseUrl": "string",
  "status": "string",
  "rejectReason": "string",
  "reviewedAt": "2026-10-22T08:00:00Z",
  "createdAt": "2026-10-22T08:00:00Z"
}
```

### PATCH `/api/v1/admin/owner-verifications/{id:guid}/approve`

- Quyền: Đăng nhập, role `Admin`
- Response `data` (`OwnerVerificationResponse`):

```json
{
  "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "userId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "accountName": "string",
  "accountEmail": "string",
  "accountPhone": "string",
  "fullName": "string",
  "idNumber": "string",
  "dateOfBirth": "2026-10-22T08:00:00Z",
  "address": "string",
  "idFrontImageUrl": "string",
  "idBackImageUrl": "string",
  "selfieImageUrl": "string",
  "businessLicenseUrl": "string",
  "status": "string",
  "rejectReason": "string",
  "reviewedAt": "2026-10-22T08:00:00Z",
  "createdAt": "2026-10-22T08:00:00Z"
}
```

### PATCH `/api/v1/admin/owner-verifications/{id:guid}/reject`

- Quyền: Đăng nhập, role `Admin`
- Mô tả: Từ chối kèm lý do; chủ sân sửa và gửi lại hồ sơ
- Body (`RejectOwnerVerificationRequest`):

```json
{
  "reason": "string"
}
```
- Response `data` (`OwnerVerificationResponse`):

```json
{
  "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "userId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "accountName": "string",
  "accountEmail": "string",
  "accountPhone": "string",
  "fullName": "string",
  "idNumber": "string",
  "dateOfBirth": "2026-10-22T08:00:00Z",
  "address": "string",
  "idFrontImageUrl": "string",
  "idBackImageUrl": "string",
  "selfieImageUrl": "string",
  "businessLicenseUrl": "string",
  "status": "string",
  "rejectReason": "string",
  "reviewedAt": "2026-10-22T08:00:00Z",
  "createdAt": "2026-10-22T08:00:00Z"
}
```

## AdminPromotionController

_Admin quản lý gói đẩy tin và xem các lượt đã bán_

### GET `/api/v1/admin/promotions/packages`

- Quyền: Đăng nhập, role `Admin`
- Query: `targetType` (String)
- Response `data` (`IEnumerable<PromotionPackageResponse>`):

```json
[
  {
    "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
    "name": "string",
    "description": "string",
    "targetType": "string",
    "durationDays": 0,
    "price": 0,
    "isActive": false,
    "createdAt": "2026-10-22T08:00:00Z"
  }
]
```

### POST `/api/v1/admin/promotions/packages`

- Quyền: Đăng nhập, role `Admin`
- Body (`PromotionPackageRequest`):

```json
{
  "name": "string",
  "description": "string",
  "targetType": "string",
  "durationDays": 0,
  "price": 0,
  "isActive": false
}
```
- Response `data` (`PromotionPackageResponse`):

```json
{
  "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "name": "string",
  "description": "string",
  "targetType": "string",
  "durationDays": 0,
  "price": 0,
  "isActive": false,
  "createdAt": "2026-10-22T08:00:00Z"
}
```

### PUT `/api/v1/admin/promotions/packages/{id:guid}`

- Quyền: Đăng nhập, role `Admin`
- Body (`PromotionPackageRequest`):

```json
{
  "name": "string",
  "description": "string",
  "targetType": "string",
  "durationDays": 0,
  "price": 0,
  "isActive": false
}
```
- Response `data` (`PromotionPackageResponse`):

```json
{
  "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "name": "string",
  "description": "string",
  "targetType": "string",
  "durationDays": 0,
  "price": 0,
  "isActive": false,
  "createdAt": "2026-10-22T08:00:00Z"
}
```

### DELETE `/api/v1/admin/promotions/packages/{id:guid}`

- Quyền: Đăng nhập, role `Admin`
- Response: `data`: luôn `null` (chỉ cần xem `statusCode` / `message`)

### GET `/api/v1/admin/promotions`

- Quyền: Đăng nhập, role `Admin`
- Mô tả: Các lượt đẩy tin đã bán (lọc targetType, activeOnly)
- Query: `targetType` (String), `activeOnly` (Boolean), `page` (Int32), `pageSize` (Int32)
- Response `data` (`PagedResponse<PromotionResponse>`):

```json
{
  "page": 0,
  "pageSize": 0,
  "totalItems": 0,
  "totalPages": 0,
  "items": [
    {
      "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "packageId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "packageName": "string",
      "ownerId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "ownerName": "string",
      "targetType": "string",
      "targetId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "targetName": "string",
      "price": 0,
      "startAt": "2026-10-22T08:00:00Z",
      "endAt": "2026-10-22T08:00:00Z",
      "status": "string"
    }
  ]
}
```

## AdminTeamController

_Admin quản lý / kiểm duyệt đội thi đấu: xem toàn bộ, thống kê, khóa / mở khóa, giải tán_

### GET `/api/v1/admin/teams`

- Quyền: Đăng nhập, role `Admin`
- Mô tả: Danh sách toàn bộ đội. Lọc: keyword (tên đội, tên / SĐT đội trưởng), captainId, status (all | active | locked | disbanded); có phân trang
- Query: `keyword` (String), `captainId` (Guid?), `status` (String), `page` (Int32), `pageSize` (Int32)
- Response `data` (`PagedResponse<AdminTeamListItemResponse>`):

```json
{
  "page": 0,
  "pageSize": 0,
  "totalItems": 0,
  "totalPages": 0,
  "items": [
    {
      "captainPhone": "string",
      "lockedReason": "string",
      "lockedAt": "2026-10-22T08:00:00Z",
      "isDisbanded": false,
      "activeTournamentCount": 0,
      "totalTournaments": 0,
      "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "name": "string",
      "description": "string",
      "logoUrl": "string",
      "captainId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "captainName": "string",
      "totalMembers": 0,
      "createAt": "2026-10-22T08:00:00Z",
      "isLocked": false
    }
  ]
}
```

### GET `/api/v1/admin/teams/statistics`

- Quyền: Đăng nhập, role `Admin`
- Mô tả: Thống kê đội: tổng số, đang hoạt động, bị khóa, đã giải tán, đội mới trong tháng, số đội đang thi đấu
- Response `data` (`AdminTeamStatisticsResponse`):

```json
{
  "totalTeams": 0,
  "activeTeams": 0,
  "lockedTeams": 0,
  "disbandedTeams": 0,
  "newTeamsThisMonth": 0,
  "teamsInActiveTournaments": 0,
  "averageMembersPerTeam": 0
}
```

### GET `/api/v1/admin/teams/{teamId:guid}`

- Quyền: Đăng nhập, role `Admin`
- Mô tả: Chi tiết đội (kể cả đã giải tán): đội trưởng, thành viên, các giải đã tham gia, thông tin khóa
- Response `data` (`AdminTeamDetailResponse`):

```json
{
  "captainEmail": "string",
  "lockedById": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "lockedByName": "string",
  "modifiedAt": "2026-10-22T08:00:00Z",
  "pendingInvitations": 0,
  "members": [
    {
      "accountId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "fullName": "string",
      "phone": "string",
      "avatarUrl": "string",
      "joinedAt": "2026-10-22T08:00:00Z"
    }
  ],
  "tournaments": [
    {
      "participantId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "tournamentId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "tournamentName": "string",
      "parentTournamentId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "parentTournamentName": "string",
      "facilityId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "facilityName": "string",
      "tournamentStatus": "string",
      "paymentStatus": "string",
      "isCheckedIn": false,
      "entryFee": 0
    }
  ],
  "captainPhone": "string",
  "lockedReason": "string",
  "lockedAt": "2026-10-22T08:00:00Z",
  "isDisbanded": false,
  "activeTournamentCount": 0,
  "totalTournaments": 0,
  "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "name": "string",
  "description": "string",
  "logoUrl": "string",
  "captainId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "captainName": "string",
  "totalMembers": 0,
  "createAt": "2026-10-22T08:00:00Z",
  "isLocked": false
}
```

### PATCH `/api/v1/admin/teams/{teamId:guid}/lock`

- Quyền: Đăng nhập, role `Admin`
- Mô tả: Khóa đội vi phạm (bắt buộc lý do). Đội bị khóa không đăng ký giải, không mời / nhận thành viên, không sửa thông tin; lời mời đang chờ bị hủy và đội trưởng nhận thông báo
- Body (`LockTeamRequest`):

```json
{
  "reason": "string"
}
```
- Response `data` (`AdminTeamDetailResponse`):

```json
{
  "captainEmail": "string",
  "lockedById": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "lockedByName": "string",
  "modifiedAt": "2026-10-22T08:00:00Z",
  "pendingInvitations": 0,
  "members": [
    {
      "accountId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "fullName": "string",
      "phone": "string",
      "avatarUrl": "string",
      "joinedAt": "2026-10-22T08:00:00Z"
    }
  ],
  "tournaments": [
    {
      "participantId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "tournamentId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "tournamentName": "string",
      "parentTournamentId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "parentTournamentName": "string",
      "facilityId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "facilityName": "string",
      "tournamentStatus": "string",
      "paymentStatus": "string",
      "isCheckedIn": false,
      "entryFee": 0
    }
  ],
  "captainPhone": "string",
  "lockedReason": "string",
  "lockedAt": "2026-10-22T08:00:00Z",
  "isDisbanded": false,
  "activeTournamentCount": 0,
  "totalTournaments": 0,
  "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "name": "string",
  "description": "string",
  "logoUrl": "string",
  "captainId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "captainName": "string",
  "totalMembers": 0,
  "createAt": "2026-10-22T08:00:00Z",
  "isLocked": false
}
```

### PATCH `/api/v1/admin/teams/{teamId:guid}/unlock`

- Quyền: Đăng nhập, role `Admin`
- Mô tả: Mở khóa đội
- Response `data` (`AdminTeamDetailResponse`):

```json
{
  "captainEmail": "string",
  "lockedById": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "lockedByName": "string",
  "modifiedAt": "2026-10-22T08:00:00Z",
  "pendingInvitations": 0,
  "members": [
    {
      "accountId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "fullName": "string",
      "phone": "string",
      "avatarUrl": "string",
      "joinedAt": "2026-10-22T08:00:00Z"
    }
  ],
  "tournaments": [
    {
      "participantId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "tournamentId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "tournamentName": "string",
      "parentTournamentId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "parentTournamentName": "string",
      "facilityId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "facilityName": "string",
      "tournamentStatus": "string",
      "paymentStatus": "string",
      "isCheckedIn": false,
      "entryFee": 0
    }
  ],
  "captainPhone": "string",
  "lockedReason": "string",
  "lockedAt": "2026-10-22T08:00:00Z",
  "isDisbanded": false,
  "activeTournamentCount": 0,
  "totalTournaments": 0,
  "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "name": "string",
  "description": "string",
  "logoUrl": "string",
  "captainId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "captainName": "string",
  "totalMembers": 0,
  "createAt": "2026-10-22T08:00:00Z",
  "isLocked": false
}
```

### DELETE `/api/v1/admin/teams/{teamId:guid}`

- Quyền: Đăng nhập, role `Admin`
- Mô tả: Giải tán đội (xóa mềm, giữ lịch sử giải). Bị chặn nếu đội đang tham gia giải chưa kết thúc; toàn bộ thành viên nhận thông báo
- Body (`AdminDisbandTeamRequest`):

```json
{
  "reason": "string"
}
```
- Response: `data`: luôn `null` (chỉ cần xem `statusCode` / `message`)

## AdminTournamentController

_Admin quản lý giải đấu toàn hệ thống (xem chi tiết / bracket dùng API công khai /tournaments/{id})_

### GET `/api/v1/admin/tournaments`

- Quyền: Đăng nhập, role `Admin`
- Mô tả: Danh sách giải tổng (kể cả giải bị khóa / đã hủy). Lọc: keyword, status, facilityId, ownerId, isLocked
- Query: `keyword` (String), `status` (String), `facilityId` (Guid?), `ownerId` (Guid?), `isLocked` (Boolean?), `page` (Int32), `pageSize` (Int32)
- Response `data` (`PagedResponse<AdminTournamentItemResponse>`):

```json
{
  "page": 0,
  "pageSize": 0,
  "totalItems": 0,
  "totalPages": 0,
  "items": [
    {
      "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "name": "string",
      "status": "string",
      "format": "string",
      "categoryType": "string",
      "facilityId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "facilityName": "string",
      "ownerId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "ownerName": "string",
      "categoryId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "categoryName": "string",
      "subTournamentCount": 0,
      "participantCount": 0,
      "prizeFundAmount": 0,
      "prizePaidAmount": 0,
      "isLocked": false,
      "lockReason": "string",
      "cancelledAt": "2026-10-22T08:00:00Z",
      "cancelReason": "string",
      "settledAt": "2026-10-22T08:00:00Z"
    }
  ]
}
```

### GET `/api/v1/admin/tournaments/statistics`

- Quyền: Đăng nhập, role `Admin`
- Response `data` (`AdminTournamentStatisticsResponse`):

```json
{
  "totalTournaments": 0,
  "open": 0,
  "inProgress": 0,
  "finished": 0,
  "cancelled": 0,
  "locked": 0,
  "subTournaments": 0,
  "totalParticipants": 0,
  "entryFeesToOwners": 0,
  "entryFeesRefunded": 0,
  "prizeFundsHeld": 0,
  "prizesPaid": 0,
  "topFacilities": [
    {
      "facilityId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "facilityName": "string",
      "tournamentCount": 0
    }
  ]
}
```

### PATCH `/api/v1/admin/tournaments/{id:guid}/lock`

- Quyền: Đăng nhập, role `Admin`
- Mô tả: Khóa giải vi phạm: ẩn khỏi danh sách công khai, ngừng nhận đăng ký, chủ sân không thao tác được
- Body (`ReasonRequest`):

```json
{
  "reason": "string"
}
```
- Response `data` (`AdminTournamentItemResponse`):

```json
{
  "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "name": "string",
  "status": "string",
  "format": "string",
  "categoryType": "string",
  "facilityId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "facilityName": "string",
  "ownerId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "ownerName": "string",
  "categoryId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "categoryName": "string",
  "subTournamentCount": 0,
  "participantCount": 0,
  "prizeFundAmount": 0,
  "prizePaidAmount": 0,
  "isLocked": false,
  "lockReason": "string",
  "cancelledAt": "2026-10-22T08:00:00Z",
  "cancelReason": "string",
  "settledAt": "2026-10-22T08:00:00Z"
}
```

### PATCH `/api/v1/admin/tournaments/{id:guid}/unlock`

- Quyền: Đăng nhập, role `Admin`
- Response `data` (`AdminTournamentItemResponse`):

```json
{
  "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "name": "string",
  "status": "string",
  "format": "string",
  "categoryType": "string",
  "facilityId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "facilityName": "string",
  "ownerId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "ownerName": "string",
  "categoryId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "categoryName": "string",
  "subTournamentCount": 0,
  "participantCount": 0,
  "prizeFundAmount": 0,
  "prizePaidAmount": 0,
  "isLocked": false,
  "lockReason": "string",
  "cancelledAt": "2026-10-22T08:00:00Z",
  "cancelReason": "string",
  "settledAt": "2026-10-22T08:00:00Z"
}
```

### PATCH `/api/v1/admin/tournaments/{id:guid}/cancel`

- Quyền: Đăng nhập, role `Admin`
- Mô tả: Admin hủy giải: hoàn lệ phí, trả quỹ thưởng chưa dùng cho chủ sân, thông báo mọi người
- Body (`ReasonRequest`):

```json
{
  "reason": "string"
}
```
- Response: `data`:

Object ẩn danh (tên field viết camelCase):

```csharp
new { cancelledTournaments = targetIds, refundedEntryFees = refunded, prizeFundReturned = prizeReturned, notifiedUsers = userIds.Count }
```

## AdminWalletController

_Admin quản lý ví: xem mọi ví và giao dịch, điều chỉnh số dư (bắt buộc lý do), thống kê dòng tiền, chạy ngay việc chuyển tiền đặt sân đến hạn cho chủ sân_

### GET `/api/v1/admin/wallets`

- Quyền: Đăng nhập, role `Admin`
- Mô tả: Danh sách ví. Lọc: keyword (tên / email / SĐT), role (Player | Owner | Admin), negative (ví âm). sortBy: balance_desc | balance_asc | frozen_desc | recent
- Query: `keyword` (String), `role` (String), `negative` (Boolean?), `sortBy` (String), `page` (Int32), `pageSize` (Int32)
- Response `data` (`PagedResponse<AdminWalletListItemResponse>`):

```json
{
  "page": 0,
  "pageSize": 0,
  "totalItems": 0,
  "totalPages": 0,
  "items": [
    {
      "walletId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "userId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "fullName": "string",
      "email": "string",
      "phone": "string",
      "roleName": "string",
      "isActive": false,
      "balance": 0,
      "frozenBalance": 0,
      "transactionCount": 0,
      "lastTransactionAt": "2026-10-22T08:00:00Z"
    }
  ]
}
```

### GET `/api/v1/admin/wallets/statistics`

- Quyền: Đăng nhập, role `Admin`
- Mô tả: Thống kê dòng tiền (from / to theo giờ Việt Nam, mặc định 30 ngày): tổng số dư / tiền tạm giữ, tiền đặt sân đang giữ, nạp tiền, giá trị đặt sân, hoàn tiền, tiền chủ sân nhận, doanh thu nền tảng, phí giải, tiền thưởng, theo ngày và theo loại giao dịch
- Query: `from` (DateTime?), `to` (DateTime?)
- Response `data` (`AdminCashFlowStatisticsResponse`):

```json
{
  "from": "2026-10-22T08:00:00Z",
  "to": "2026-10-22T08:00:00Z",
  "walletCount": 0,
  "totalBalance": 0,
  "totalFrozenBalance": 0,
  "negativeWallets": 0,
  "negativeAmount": 0,
  "bookingEscrowHeld": 0,
  "prizeFundsHeld": 0,
  "totalDeposits": 0,
  "bookingGrossValue": 0,
  "bookingRefunds": 0,
  "ownerBookingEarnings": 0,
  "platformRevenue": 0,
  "bookingCommissionRevenue": 0,
  "promotionRevenue": 0,
  "currentBookingFeePercent": 0,
  "withdrawalsCompleted": 0,
  "withdrawalsPending": 0,
  "pendingDeposits": 0,
  "tournamentFeesToOwners": 0,
  "prizesPaid": 0,
  "adminAdjustments": 0,
  "byDay": [
    {
      "date": "2026-10-22T08:00:00Z",
      "deposits": 0,
      "bookingGrossValue": 0,
      "refunds": 0,
      "ownerEarnings": 0
    }
  ],
  "byTransactionType": [
    {
      "type": "string",
      "status": "string",
      "description": "string",
      "count": 0,
      "amount": 0
    }
  ]
}
```

### GET `/api/v1/admin/wallets/transactions`

- Quyền: Đăng nhập, role `Admin`
- Mô tả: Mọi giao dịch. Lọc: userId, referenceId (mã đơn / giải / kèo), type, status, minAmount, from / to
- Query: `userId` (Guid?), `referenceId` (Guid?), `minAmount` (Decimal?), `type` (String), `status` (String), `from` (DateTime?), `to` (DateTime?), `page` (Int32), `pageSize` (Int32)
- Response `data` (`PagedResponse<AdminWalletTransactionResponse>`):

```json
{
  "page": 0,
  "pageSize": 0,
  "totalItems": 0,
  "totalPages": 0,
  "items": [
    {
      "walletId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "userId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "fullName": "string",
      "roleName": "string",
      "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "type": "string",
      "amount": 0,
      "status": "string",
      "description": "string",
      "balanceChange": 0,
      "note": "string",
      "referenceId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "orderCode": "string",
      "createdAt": "2026-10-22T08:00:00Z"
    }
  ]
}
```

### GET `/api/v1/admin/wallets/settings/commission`

- Quyền: Đăng nhập, role `Admin`
- Mô tả: % hoa hồng nền tảng trên đơn đặt sân (mặc định 5%)
- Response `data` (`CommissionSettingResponse`):

```json
{
  "bookingFeePercent": 0,
  "updatedAt": "2026-10-22T08:00:00Z"
}
```

### PUT `/api/v1/admin/wallets/settings/commission`

- Quyền: Đăng nhập, role `Admin`
- Mô tả: Đổi % hoa hồng (0 - 50); áp dụng cho các đơn được chuyển tiền cho chủ sân từ thời điểm này
- Body (`CommissionSettingRequest`):

```json
{
  "bookingFeePercent": 0
}
```
- Response `data` (`CommissionSettingResponse`):

```json
{
  "bookingFeePercent": 0,
  "updatedAt": "2026-10-22T08:00:00Z"
}
```

### POST `/api/v1/admin/wallets/settlements/run`

- Quyền: Đăng nhập, role `Admin`
- Mô tả: Chạy ngay việc chuyển tiền đặt sân đến hạn cho chủ sân (worker vẫn tự chạy định kỳ)
- Response: `data`:

Object ẩn danh (tên field viết camelCase):

```csharp
new { SettledBookings = settled, ExpiredSplitBookings = expiredSplit, ExpiredLfgCards = expiredLfg, HoldHours = _settlementService.HoldTime.TotalHours }
```

### GET `/api/v1/admin/wallets/reconciliation`

- Quyền: Đăng nhập, role `Admin`
- Mô tả: Đối soát ví, **chỉ đọc, không sửa dữ liệu**. Query: `userId` (không bắt buộc, chỉ kiểm 1 ví), `includeAll` (mặc định `false`: chỉ trả ví có vấn đề; `true`: trả mọi ví). Các bất biến:
  1. `BALANCE_LEDGER_MISMATCH` (ERROR): `balance` ≠ `ledgerBalance` = tổng ảnh hưởng số dư của mọi giao dịch (DEPOSIT +, trừ nạp PENDING_PAYMENT / CANCELLED / FAILED / EXPIRED; REFUND +; FREEZE −; PAYOUT − trừ PAYOUT `PRIZE_*` là tiền thưởng nhận +; RELEASE 0), trừ thêm phần tiền thưởng giải vượt quỹ đã giữ (trả thẳng từ Balance chủ sân).
  2. `FROZEN_HOLDINGS_MISMATCH` (ERROR): `frozenBalance` ≠ `expectedFrozenBalance` = tổng `holdings`: phần góp đặt sân HELD của đơn chưa chốt + suất kèo LFG HELD + lệ phí giải (FREEZE − REFUND trạng thái SUCCESS) của bảng chưa quyết toán + quỹ thưởng còn lại của bảng chưa quyết toán + yêu cầu rút tiền PENDING.
  3. `NEGATIVE_BALANCE` (ERROR) / `NEGATIVE_BALANCE_ALLOWED` (WARNING, ví từng bị trừ lại do hoàn tiền: PAYOUT `BOOKING_CLAWBACK` / `LFG_REFUND`); `NEGATIVE_FROZEN` (ERROR).
  4. `STUCK_HOLD` (WARNING): suất HELD đã bị xóa mềm, luồng chốt / hoàn bỏ qua nên tiền nằm lại trong FrozenBalance.
- `difference` = thực tế − kỳ vọng. Danh sách sắp xếp ví có ERROR trước, rồi theo độ lệch.
- Response `data` (`WalletReconciliationResponse`):

```json
{
  "checkedAt": "2026-10-27T08:00:00Z",
  "totalWallets": 38,
  "mismatchedWallets": 0,
  "warningWallets": 0,
  "totalBalanceDifference": 0,
  "totalFrozenDifference": 0,
  "wallets": [
    {
      "walletId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "userId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "fullName": "string",
      "email": "string",
      "roleName": "string",
      "balance": 0,
      "ledgerBalance": 0,
      "balanceDifference": 0,
      "frozenBalance": 0,
      "expectedFrozenBalance": 0,
      "frozenDifference": 0,
      "holdings": {
        "bookingHeld": 0,
        "lfgHeld": 0,
        "tournamentFeesHeld": 0,
        "prizeFundHeld": 0,
        "pendingWithdrawals": 0
      },
      "transactionCount": 0,
      "issues": [
        {
          "code": "FROZEN_HOLDINGS_MISMATCH",
          "severity": "ERROR",
          "message": "string",
          "expected": 0,
          "actual": 0,
          "difference": 0
        }
      ]
    }
  ]
}
```

### GET `/api/v1/admin/wallets/{userId:guid}`

- Quyền: Đăng nhập, role `Admin`
- Mô tả: Chi tiết ví của 1 tài khoản: số dư, tổng nạp, tổng tiền vào / ra, 20 giao dịch gần nhất
- Response `data` (`AdminWalletDetailResponse`):

```json
{
  "totalDeposited": 0,
  "totalIn": 0,
  "totalOut": 0,
  "recentTransactions": [
    {
      "walletId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "userId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "fullName": "string",
      "roleName": "string",
      "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "type": "string",
      "amount": 0,
      "status": "string",
      "description": "string",
      "balanceChange": 0,
      "note": "string",
      "referenceId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "orderCode": "string",
      "createdAt": "2026-10-22T08:00:00Z"
    }
  ],
  "walletId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "userId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "fullName": "string",
  "email": "string",
  "phone": "string",
  "roleName": "string",
  "isActive": false,
  "balance": 0,
  "frozenBalance": 0,
  "transactionCount": 0,
  "lastTransactionAt": "2026-10-22T08:00:00Z"
}
```

### POST `/api/v1/admin/wallets/{userId:guid}/adjust`

- Quyền: Đăng nhập, role `Admin`
- Mô tả: Điều chỉnh số dư (amount dương = cộng, âm = trừ), bắt buộc lý do; người dùng nhận thông báo
- Body (`AdjustWalletRequest`):

```json
{
  "amount": 0,
  "reason": "string"
}
```
- Response `data` (`WalletResponse`):

```json
{
  "walletId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "balance": 0,
  "frozenBalance": 0,
  "availableBalance": 0,
  "totalBalance": 0
}
```

## AdminWithdrawalController

_Admin xử lý yêu cầu rút tiền: chuyển khoản thủ công rồi xác nhận, hoặc từ chối kèm lý do_

### GET `/api/v1/admin/withdrawals`

- Quyền: Đăng nhập, role `Admin`
- Mô tả: Danh sách yêu cầu rút (đang chờ lên trước). Lọc: status, keyword, userId
- Query: `status` (String), `keyword` (String), `userId` (Guid?), `page` (Int32), `pageSize` (Int32)
- Response `data` (`PagedResponse<WithdrawalResponse>`):

```json
{
  "page": 0,
  "pageSize": 0,
  "totalItems": 0,
  "totalPages": 0,
  "items": [
    {
      "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "userId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "fullName": "string",
      "email": "string",
      "phone": "string",
      "amount": 0,
      "bankName": "string",
      "bankAccountNumber": "string",
      "bankAccountHolder": "string",
      "status": "string",
      "rejectReason": "string",
      "bankTransactionRef": "string",
      "processedAt": "2026-10-22T08:00:00Z",
      "createdAt": "2026-10-22T08:00:00Z"
    }
  ]
}
```

### PATCH `/api/v1/admin/withdrawals/{id:guid}/complete`

- Quyền: Đăng nhập, role `Admin`
- Mô tả: Xác nhận đã chuyển khoản (bắt buộc mã giao dịch ngân hàng)
- Body (`CompleteWithdrawalRequest`):

```json
{
  "bankTransactionRef": "string"
}
```
- Response `data` (`WithdrawalResponse`):

```json
{
  "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "userId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "fullName": "string",
  "email": "string",
  "phone": "string",
  "amount": 0,
  "bankName": "string",
  "bankAccountNumber": "string",
  "bankAccountHolder": "string",
  "status": "string",
  "rejectReason": "string",
  "bankTransactionRef": "string",
  "processedAt": "2026-10-22T08:00:00Z",
  "createdAt": "2026-10-22T08:00:00Z"
}
```

### PATCH `/api/v1/admin/withdrawals/{id:guid}/reject`

- Quyền: Đăng nhập, role `Admin`
- Mô tả: Từ chối kèm lý do, tiền trả lại ví người rút
- Body (`RejectWithdrawalRequest`):

```json
{
  "reason": "string"
}
```
- Response `data` (`WithdrawalResponse`):

```json
{
  "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "userId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "fullName": "string",
  "email": "string",
  "phone": "string",
  "amount": 0,
  "bankName": "string",
  "bankAccountNumber": "string",
  "bankAccountHolder": "string",
  "status": "string",
  "rejectReason": "string",
  "bankTransactionRef": "string",
  "processedAt": "2026-10-22T08:00:00Z",
  "createdAt": "2026-10-22T08:00:00Z"
}
```

## AiAssistantController

_Trợ lý AI (Google Gemini): hỏi bằng tiếng Việt tự nhiên để tìm sân trống, tìm kèo ghép, hoặc hỏi cách dùng ứng dụng. Gợi ý sân / kèo là dữ liệu thật của hệ thống_

### POST `/api/v1/ai/chat`

- Quyền: Đăng nhập
- Mô tả: Gửi câu hỏi. sessionId bỏ trống = tạo cuộc trò chuyện mới (lấy sessionId trong kết quả để hỏi tiếp). Kết quả có reply.facilities (sân còn ca trống, dùng courtSlotId để đặt) và reply.lfgCards (kèo còn suất)
- Body (`AiChatRequest`):

```json
{
  "message": "string",
  "sessionId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "lat": 0,
  "lng": 0
}
```
- Response `data` (`AiChatResponse`):

```json
{
  "sessionId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "sessionTitle": "string",
  "userMessage": {
    "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
    "sessionId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
    "sender": "string",
    "message": "string",
    "intent": {
      "intent": "string",
      "sportCategoryId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "sport": "string",
      "location": "string",
      "date": "string",
      "timeFrom": "string",
      "timeTo": "string",
      "maxPrice": 0
    },
    "facilities": [
      {
        "facilityId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
        "facilityName": "string",
        "address": "string",
        "sportName": "string",
        "minPrice": 0,
        "slots": [
          {
            "courtSlotId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
            "courtId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
            "courtName": "string",
            "startTime": "2026-10-22T08:00:00Z",
            "endTime": "2026-10-22T08:00:00Z",
            "price": 0
          }
        ]
      }
    ],
    "lfgCards": [
      {
        "lfgCardId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
        "facilityName": "string",
        "facilityAddress": "string",
        "sportName": "string",
        "hostName": "string",
        "startTime": "2026-10-22T08:00:00Z",
        "endTime": "2026-10-22T08:00:00Z",
        "remainingSlots": 0,
        "pricePerPerson": 0,
        "skillLevelTag": "string"
      }
    ],
    "createdAt": "2026-10-22T08:00:00Z"
  },
  "reply": {
    "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
    "sessionId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
    "sender": "string",
    "message": "string",
    "intent": {
      "intent": "string",
      "sportCategoryId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "sport": "string",
      "location": "string",
      "date": "string",
      "timeFrom": "string",
      "timeTo": "string",
      "maxPrice": 0
    },
    "facilities": [
      {
        "facilityId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
        "facilityName": "string",
        "address": "string",
        "sportName": "string",
        "minPrice": 0,
        "slots": [
          {
            "courtSlotId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
            "courtId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
            "courtName": "string",
            "startTime": "2026-10-22T08:00:00Z",
            "endTime": "2026-10-22T08:00:00Z",
            "price": 0
          }
        ]
      }
    ],
    "lfgCards": [
      {
        "lfgCardId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
        "facilityName": "string",
        "facilityAddress": "string",
        "sportName": "string",
        "hostName": "string",
        "startTime": "2026-10-22T08:00:00Z",
        "endTime": "2026-10-22T08:00:00Z",
        "remainingSlots": 0,
        "pricePerPerson": 0,
        "skillLevelTag": "string"
      }
    ],
    "createdAt": "2026-10-22T08:00:00Z"
  }
}
```

### POST `/api/v1/ai/sessions`

- Quyền: Đăng nhập
- Mô tả: Tạo cuộc trò chuyện trống
- Response `data` (`AiSessionResponse`):

```json
{
  "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "title": "string",
  "createdAt": "2026-10-22T08:00:00Z",
  "messageCount": 0,
  "lastMessage": "string",
  "lastMessageAt": "2026-10-22T08:00:00Z"
}
```

### GET `/api/v1/ai/sessions`

- Quyền: Đăng nhập
- Mô tả: Danh sách cuộc trò chuyện của tôi (mới nhất trước, kèm tin nhắn cuối)
- Response `data` (`List<AiSessionResponse>`):

```json
[
  {
    "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
    "title": "string",
    "createdAt": "2026-10-22T08:00:00Z",
    "messageCount": 0,
    "lastMessage": "string",
    "lastMessageAt": "2026-10-22T08:00:00Z"
  }
]
```

### GET `/api/v1/ai/sessions/{id:guid}/messages`

- Quyền: Đăng nhập
- Mô tả: Toàn bộ tin nhắn của một cuộc trò chuyện (chỉ chủ cuộc trò chuyện xem được)
- Response `data` (`List<AiMessageResponse>`):

```json
[
  {
    "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
    "sessionId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
    "sender": "string",
    "message": "string",
    "intent": {
      "intent": "string",
      "sportCategoryId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "sport": "string",
      "location": "string",
      "date": "string",
      "timeFrom": "string",
      "timeTo": "string",
      "maxPrice": 0
    },
    "facilities": [
      {
        "facilityId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
        "facilityName": "string",
        "address": "string",
        "sportName": "string",
        "minPrice": 0,
        "slots": [
          {
            "courtSlotId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
            "courtId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
            "courtName": "string",
            "startTime": "2026-10-22T08:00:00Z",
            "endTime": "2026-10-22T08:00:00Z",
            "price": 0
          }
        ]
      }
    ],
    "lfgCards": [
      {
        "lfgCardId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
        "facilityName": "string",
        "facilityAddress": "string",
        "sportName": "string",
        "hostName": "string",
        "startTime": "2026-10-22T08:00:00Z",
        "endTime": "2026-10-22T08:00:00Z",
        "remainingSlots": 0,
        "pricePerPerson": 0,
        "skillLevelTag": "string"
      }
    ],
    "createdAt": "2026-10-22T08:00:00Z"
  }
]
```

### POST `/api/v1/ai/sessions/{id:guid}/chat`

- Quyền: Đăng nhập
- Mô tả: Gửi câu hỏi trong một cuộc trò chuyện đã có. Body giống POST /api/v1/ai/chat (bỏ qua sessionId)
- Body (`AiChatRequest`):

```json
{
  "message": "string",
  "sessionId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "lat": 0,
  "lng": 0
}
```
- Response `data` (`AiChatResponse`):

```json
{
  "sessionId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "sessionTitle": "string",
  "userMessage": {
    "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
    "sessionId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
    "sender": "string",
    "message": "string",
    "intent": {
      "intent": "string",
      "sportCategoryId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "sport": "string",
      "location": "string",
      "date": "string",
      "timeFrom": "string",
      "timeTo": "string",
      "maxPrice": 0
    },
    "facilities": [
      {
        "facilityId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
        "facilityName": "string",
        "address": "string",
        "sportName": "string",
        "minPrice": 0,
        "slots": [
          {
            "courtSlotId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
            "courtId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
            "courtName": "string",
            "startTime": "2026-10-22T08:00:00Z",
            "endTime": "2026-10-22T08:00:00Z",
            "price": 0
          }
        ]
      }
    ],
    "lfgCards": [
      {
        "lfgCardId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
        "facilityName": "string",
        "facilityAddress": "string",
        "sportName": "string",
        "hostName": "string",
        "startTime": "2026-10-22T08:00:00Z",
        "endTime": "2026-10-22T08:00:00Z",
        "remainingSlots": 0,
        "pricePerPerson": 0,
        "skillLevelTag": "string"
      }
    ],
    "createdAt": "2026-10-22T08:00:00Z"
  },
  "reply": {
    "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
    "sessionId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
    "sender": "string",
    "message": "string",
    "intent": {
      "intent": "string",
      "sportCategoryId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "sport": "string",
      "location": "string",
      "date": "string",
      "timeFrom": "string",
      "timeTo": "string",
      "maxPrice": 0
    },
    "facilities": [
      {
        "facilityId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
        "facilityName": "string",
        "address": "string",
        "sportName": "string",
        "minPrice": 0,
        "slots": [
          {
            "courtSlotId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
            "courtId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
            "courtName": "string",
            "startTime": "2026-10-22T08:00:00Z",
            "endTime": "2026-10-22T08:00:00Z",
            "price": 0
          }
        ]
      }
    ],
    "lfgCards": [
      {
        "lfgCardId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
        "facilityName": "string",
        "facilityAddress": "string",
        "sportName": "string",
        "hostName": "string",
        "startTime": "2026-10-22T08:00:00Z",
        "endTime": "2026-10-22T08:00:00Z",
        "remainingSlots": 0,
        "pricePerPerson": 0,
        "skillLevelTag": "string"
      }
    ],
    "createdAt": "2026-10-22T08:00:00Z"
  }
}
```

### DELETE `/api/v1/ai/sessions/{id:guid}`

- Quyền: Đăng nhập
- Mô tả: Xóa một cuộc trò chuyện
- Response: `data`: luôn `null` (chỉ cần xem `statusCode` / `message`)

## AuthController

### POST `/api/auth/register`

- Quyền: Công khai
- Mô tả: Đăng ký tài khoản mới (Player / CourtOwner). **Bắt buộc xác thực SĐT**: gửi `firebaseIdToken` (Firebase Phone Auth) hoặc `otpCode` (luồng cũ: `send-otp` type REGISTER). Thiếu cả hai trả 400 "Vui lòng xác thực số điện thoại trước khi đăng ký."
- Body (`RegisterRequest`):

```json
{
  "username": "string",
  "password": "string",
  "fullName": "string",
  "phone": "string",
  "email": "string",
  "role": "string",
  "otpCode": "string",
  "firebaseIdToken": "string",
  "sports": [
    {
      "sportCategoryId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "skillLevel": "string"
    }
  ]
}
```
- Response: `data`: luôn `null` (chỉ cần xem `statusCode` / `message`)

### POST `/api/auth/register-admin`

- Quyền: Đăng nhập, role `Admin`
- Mô tả: Tạo tài khoản Quản trị viên (Chỉ Admin mới có quyền thực hiện)
- Body (`RegisterRequest`):

```json
{
  "username": "string",
  "password": "string",
  "fullName": "string",
  "phone": "string",
  "email": "string",
  "role": "string",
  "otpCode": "string",
  "firebaseIdToken": "string",
  "sports": [
    {
      "sportCategoryId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "skillLevel": "string"
    }
  ]
}
```
- Response: `data`: luôn `null` (chỉ cần xem `statusCode` / `message`)

### POST `/api/auth/login`

- Quyền: Công khai
- Mô tả: Đăng nhập (Hỗ trợ Username / Email / Số điện thoại)
- Body (`LoginRequest`):

```json
{
  "username": "string",
  "password": "string"
}
```
- Response `data` (`LoginResponse`):

```json
{
  "token": "string",
  "refreshToken": "string",
  "expiresIn": 0,
  "userId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "username": "string",
  "fullName": "string",
  "role": "string",
  "phone": "string",
  "email": "string",
  "isPhoneVerified": false,
  "isEmailVerified": false,
  "isNewUser": false,
  "needsPhone": false,
  "hasPassword": false
}
```

### POST `/api/auth/send-otp`

- Quyền: Công khai
- Mô tả: Gửi mã OTP xác thực số điện thoại (cho REGISTER hoặc FORGOT_PASSWORD)
- Body (`SendOtpRequest`):

```json
{
  "phone": "string",
  "type": "string"
}
```
- Response: `data`:

Object ẩn danh (tên field viết camelCase):

```csharp
new {
        phone = cleanPhone,
        type = type,
        expiresInSeconds = 300,
        devOtp = ExposeDevOtp ? otpCode : null
    }
```

### POST `/api/auth/verify-otp`

- Quyền: Công khai
- Mô tả: Kiểm tra và xác thực mã OTP
- Body (`VerifyOtpRequest`):

```json
{
  "phone": "string",
  "otpCode": "string",
  "firebaseIdToken": "string",
  "type": "string"
}
```
- Response `data` (`VerifyOtpResponse`):

```json
{
  "verified": false,
  "phone": "string",
  "verificationToken": "string",
  "message": "string"
}
```

### POST `/api/auth/forgot-password`

- Quyền: Công khai
- Mô tả: Yêu cầu quên mật khẩu (gửi mã OTP về Số điện thoại / Email)
- Body (`ForgotPasswordRequest`):

```json
{
  "identifier": "string"
}
```
- Response: `data`: luôn `null` (chỉ cần xem `statusCode` / `message`)

### POST `/api/auth/reset-password`

- Quyền: Công khai
- Mô tả: Đặt lại mật khẩu mới bằng mã OTP
- Body (`ResetPasswordRequest`):

```json
{
  "phone": "string",
  "otpCode": "string",
  "firebaseIdToken": "string",
  "newPassword": "string",
  "confirmPassword": "string"
}
```
- Response: `data`: luôn `null` (chỉ cần xem `statusCode` / `message`)

### POST `/api/auth/refresh-token`

- Quyền: Công khai
- Mô tả: Làm mới Access Token bằng Refresh Token
- Body (`RefreshTokenRequest`):

```json
{
  "refreshToken": "string"
}
```
- Response `data` (`LoginResponse`):

```json
{
  "token": "string",
  "refreshToken": "string",
  "expiresIn": 0,
  "userId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "username": "string",
  "fullName": "string",
  "role": "string",
  "phone": "string",
  "email": "string",
  "isPhoneVerified": false,
  "isEmailVerified": false,
  "isNewUser": false,
  "needsPhone": false,
  "hasPassword": false
}
```

### POST `/api/auth/google`

- Quyền: Công khai
- Mô tả: Đăng nhập / đăng ký bằng Google: gửi idToken lấy từ Google Sign-In. NeedsPhone = true thì cần bổ sung SĐT
- Lần đầu (chưa có tài khoản liên kết): BE **không tạo tài khoản**, trả `needsConfirmation = true` (`token` = null, kèm `fullName`, `email`, `avatarUrl`). FE hiện hộp xác nhận; người dùng đồng ý thì gọi lại cùng token với `confirmCreate = true`. Huỷ thì không gọi gì.
- Body (`SocialLoginRequest`):

```json
{
  "token": "string",
  "role": "string",
  "confirmCreate": false
}
```
- Response `data` (`LoginResponse`):

```json
{
  "token": "string",
  "refreshToken": "string",
  "expiresIn": 0,
  "userId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "username": "string",
  "fullName": "string",
  "role": "string",
  "phone": "string",
  "email": "string",
  "isPhoneVerified": false,
  "isEmailVerified": false,
  "isNewUser": false,
  "needsPhone": false,
  "hasPassword": false,
  "needsConfirmation": false,
  "avatarUrl": "string"
}
```

### POST `/api/auth/facebook`

- Quyền: Công khai
- Mô tả: Đăng nhập / đăng ký bằng Facebook: gửi accessToken lấy từ Facebook Login
- Lần đầu (chưa có tài khoản liên kết): BE **không tạo tài khoản**, trả `needsConfirmation = true` (`token` = null, kèm `fullName`, `email`, `avatarUrl`). FE hiện hộp xác nhận; người dùng đồng ý thì gọi lại cùng token với `confirmCreate = true`. Huỷ thì không gọi gì.
- Body (`SocialLoginRequest`):

```json
{
  "token": "string",
  "role": "string",
  "confirmCreate": false
}
```
- Response `data` (`LoginResponse`):

```json
{
  "token": "string",
  "refreshToken": "string",
  "expiresIn": 0,
  "userId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "username": "string",
  "fullName": "string",
  "role": "string",
  "phone": "string",
  "email": "string",
  "isPhoneVerified": false,
  "isEmailVerified": false,
  "isNewUser": false,
  "needsPhone": false,
  "hasPassword": false,
  "needsConfirmation": false,
  "avatarUrl": "string"
}
```

### POST `/api/auth/me/phone`

- Quyền: Đăng nhập
- Mô tả: Tài khoản Google/Facebook bổ sung số điện thoại: gọi send-otp (type REGISTER) trước rồi gửi mã OTP
- Body (`AddPhoneRequest`):

```json
{
  "phone": "string",
  "otpCode": "string",
  "firebaseIdToken": "string"
}
```
- Response: `data`:

Object ẩn danh (tên field viết camelCase):

```csharp
new { phone = cleanPhone }
```

### POST `/api/auth/set-password`

- Quyền: Đăng nhập
- Mô tả: Tài khoản Google/Facebook đặt mật khẩu lần đầu (HasPassword = false)
- Body (`SetPasswordRequest`):

```json
{
  "newPassword": "string",
  "confirmPassword": "string"
}
```
- Response: `data`: luôn `null` (chỉ cần xem `statusCode` / `message`)

### POST `/api/auth/me/email/send-otp`

- Quyền: Đăng nhập
- Mô tả: Gửi mã OTP xác thực về email của tài khoản đang đăng nhập (hiệu lực 10 phút)
- Response: `data`:

Object ẩn danh (tên field viết camelCase):

```csharp
new { email = MaskEmail(account.Email), expiresInSeconds = 600, devOtp = ExposeDevOtp ? otpCode : null }
```

### POST `/api/auth/me/email/verify`

- Quyền: Đăng nhập
- Mô tả: Xác thực email bằng mã OTP đã gửi
- Body (`VerifyEmailRequest`):

```json
{
  "otpCode": "string"
}
```
- Response: `data`:

Object ẩn danh (tên field viết camelCase):

```csharp
new { email = account.Email, isEmailVerified = true }
```

### POST `/api/auth/change-password`

- Quyền: Đăng nhập
- Mô tả: Đổi mật khẩu cho người dùng hiện tại đang đăng nhập
- Body (`ChangePasswordRequest`):

```json
{
  "oldPassword": "string",
  "newPassword": "string",
  "confirmPassword": "string"
}
```
- Response: `data`: luôn `null` (chỉ cần xem `statusCode` / `message`)

### POST `/api/auth/logout`

- Quyền: Đăng nhập
- Mô tả: Đăng xuất máy hiện tại: thu hồi phiên đăng nhập của access token đang dùng (các máy khác vẫn đăng nhập). Body không bắt buộc; token cấp trước bản cập nhật (chưa có claim sid) thì gửi kèm refreshToken
- Body (`LogoutRequest`):

```json
{
  "refreshToken": "string",
  "deviceToken": "string"
}
```
- Response: `data`: luôn `null` (chỉ cần xem `statusCode` / `message`)

### POST `/api/auth/logout-all`

- Quyền: Đăng nhập
- Mô tả: Đăng xuất khỏi tất cả thiết bị: thu hồi mọi phiên đăng nhập của tài khoản
- Response: `data`: luôn `null` (chỉ cần xem `statusCode` / `message`)

### GET `/api/auth/me`

- Quyền: Đăng nhập
- Mô tả: Lấy thông tin cá nhân của tài khoản đang đăng nhập
- Response `data` (`UserProfileResponse`):

```json
{
  "hasPassword": false,
  "hasGoogle": false,
  "hasFacebook": false,
  "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "username": "string",
  "fullName": "string",
  "phone": "string",
  "email": "string",
  "avatarUrl": "string",
  "fairPlayScore": 0,
  "walletBalance": 0,
  "roleId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "roleName": "string",
  "isActive": false,
  "isPhoneVerified": false,
  "isEmailVerified": false,
  "createdAt": "2026-10-22T08:00:00Z",
  "modifiedAt": "2026-10-22T08:00:00Z",
  "sports": [
    {
      "sportCategoryId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "sportName": "string",
      "skillLevel": "string"
    }
  ],
  "ownerVerificationStatus": "string"
}
```

### PUT `/api/auth/me`

- Quyền: Đăng nhập
- Mô tả: Cập nhật thông tin cá nhân (FullName, AvatarUrl)
- Body (`UpdateProfileRequest`):

```json
{
  "fullName": "string",
  "avatarUrl": "string"
}
```
- Response `data` (`UserProfileResponse`):

```json
{
  "hasPassword": false,
  "hasGoogle": false,
  "hasFacebook": false,
  "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "username": "string",
  "fullName": "string",
  "phone": "string",
  "email": "string",
  "avatarUrl": "string",
  "fairPlayScore": 0,
  "walletBalance": 0,
  "roleId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "roleName": "string",
  "isActive": false,
  "isPhoneVerified": false,
  "isEmailVerified": false,
  "createdAt": "2026-10-22T08:00:00Z",
  "modifiedAt": "2026-10-22T08:00:00Z",
  "sports": [
    {
      "sportCategoryId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "sportName": "string",
      "skillLevel": "string"
    }
  ],
  "ownerVerificationStatus": "string"
}
```

### POST `/api/auth/me/avatar`

- Quyền: Đăng nhập
- Mô tả: Tải ảnh đại diện lên (multipart/form-data, field "file"; JPG/PNG/WEBP, tối đa 5MB)
- Form-data: `file` (file)
- Response `data` (`UserProfileResponse`):

```json
{
  "hasPassword": false,
  "hasGoogle": false,
  "hasFacebook": false,
  "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "username": "string",
  "fullName": "string",
  "phone": "string",
  "email": "string",
  "avatarUrl": "string",
  "fairPlayScore": 0,
  "walletBalance": 0,
  "roleId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "roleName": "string",
  "isActive": false,
  "isPhoneVerified": false,
  "isEmailVerified": false,
  "createdAt": "2026-10-22T08:00:00Z",
  "modifiedAt": "2026-10-22T08:00:00Z",
  "sports": [
    {
      "sportCategoryId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "sportName": "string",
      "skillLevel": "string"
    }
  ],
  "ownerVerificationStatus": "string"
}
```

### DELETE `/api/auth/me`

- Quyền: Đăng nhập
- Mô tả: Tự xóa tài khoản (xóa mềm). Yêu cầu nhập lại mật khẩu; bị chặn nếu còn booking sắp tới, còn số dư ví hoặc đang sở hữu cơ sở
- Body (`DeleteMyAccountRequest`):

```json
{
  "password": "string",
  "reason": "string"
}
```
- Response: `data`: luôn `null` (chỉ cần xem `statusCode` / `message`)

## BookingController

### POST `/api/v1/bookings`

- Quyền: Đăng nhập
- Body (`CreateBookingRequest`):

```json
{
  "courtSlotId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "numberOfSlots": 0,
  "courtSlotIds": [
    "3fa85f64-5717-4562-b3fc-2c963f66afa6"
  ],
  "totalAmount": 0,
  "isSplitPayment": false,
  "participantIds": [
    "3fa85f64-5717-4562-b3fc-2c963f66afa6"
  ]
}
```
- Response: `data`:

Object ẩn danh (tên field viết camelCase):

```csharp
new {
        id = firstBooking.Id,
        bookingIds = createdBookings.Select(b => b.Id).ToList(),
        totalSlots = lockedSlots.Count,
        totalAmount = grandTotalAmount,
        totalAmountPaid = hostTotal,
        isSplitPayment = isSplit,
        paymentDeadline = firstBooking.PaymentDeadline.HasValue ? VietnamTime.ToVietnam(firstBooking.PaymentDeadline.Value) : (DateTimeOffset?)null,
        remainingBalance = wallet.Balance,
        bookings = createdBookings.Select((b, idx) => new
        {
            bookingId = b.Id,
            courtSlotId = lockedSlots[idx].Id,
            courtId = lockedSlots[idx].CourtId,
            startTime = lockedSlots[idx].StartTime,
            endTime = lockedSlots[idx].EndTime,
            slotPrice = lockedSlots[idx].Price,
            status = b.Status.ToString()
        }).ToList()
    }
```

### POST `/api/v1/bookings/{bookingId:guid}/pay-remaining`

- Quyền: Đăng nhập
- Mô tả: Người tạo đơn chia tiền trả nốt phần của những người chưa góp để xác nhận đơn ngay (những người chưa góp được bỏ khỏi đơn)
- Response: `data`:

Object ẩn danh (tên field viết camelCase):

```csharp
new { bookingId = booking.Id, status = booking.Status.ToString(), extraPaid = amount }
```

### POST `/api/v1/bookings/{bookingId}/join`

- Quyền: Đăng nhập
- Mô tả: Người được mời trả phần của mình cho đơn chia tiền (tiền tạm giữ trong ví của chính họ tới khi chơi xong). Đủ người trả thì đơn được xác nhận; quá hạn 30 phút mà chưa đủ thì đơn tự hủy và hoàn tiền
- Response: `data`:

Object ẩn danh (tên field viết camelCase):

```csharp
new { bookingId = booking.Id, status = booking.Status.ToString(), amountPaid = participant.AmountContributed, remainingParticipants = remaining }
```

### POST `/api/v1/bookings/{bookingId}/participants`

- Quyền: Đăng nhập
- Body (`AddBookingParticipantsRequest`):

```json
{
  "participantIds": [
    "3fa85f64-5717-4562-b3fc-2c963f66afa6"
  ]
}
```
- Response: `data`:

Object ẩn danh (tên field viết camelCase):

```csharp
new { bookingId = booking.Id, totalParticipants = totalPeople, amountPerPerson = perFriend, hostShare, hostRefunded = Math.Max(0, hostRefund) }
```

### GET `/api/v1/bookings/{bookingId}/qr-ticket`

- Quyền: Đăng nhập
- Response `data` (`String`):

```json
"string"
```

### GET `/api/v1/bookings/my-bookings`

- Quyền: Đăng nhập
- Query: `status` (String)
- Response `data` (`IEnumerable<BookingSummaryResponse>`):

```json
[
  {
    "bookingId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
    "myRole": "string",
    "bookingStatus": "string",
    "facilityName": "string",
    "facilityAddress": "string",
    "courtName": "string",
    "sportName": "string",
    "startTime": "2026-10-22T08:00:00Z",
    "endTime": "2026-10-22T08:00:00Z",
    "totalAmount": 0,
    "myAmount": 0,
    "myPaymentStatus": "string",
    "participantCount": 0,
    "createdAt": "2026-10-22T08:00:00Z"
  }
]
```

### GET `/api/v1/bookings/upcoming`

- Quyền: Đăng nhập
- Response `data` (`IEnumerable<BookingSummaryResponse>`):

```json
[
  {
    "bookingId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
    "myRole": "string",
    "bookingStatus": "string",
    "facilityName": "string",
    "facilityAddress": "string",
    "courtName": "string",
    "sportName": "string",
    "startTime": "2026-10-22T08:00:00Z",
    "endTime": "2026-10-22T08:00:00Z",
    "totalAmount": 0,
    "myAmount": 0,
    "myPaymentStatus": "string",
    "participantCount": 0,
    "createdAt": "2026-10-22T08:00:00Z"
  }
]
```

### GET `/api/v1/bookings/{bookingId:guid}`

- Quyền: Đăng nhập
- Response `data` (`BookingDetailResponse`):

```json
{
  "bookingId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "bookingStatus": "string",
  "myRole": "string",
  "isWalkIn": false,
  "customerNote": "string",
  "hostId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "hostName": "string",
  "hostPhone": "string",
  "facilityId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "facilityName": "string",
  "facilityAddress": "string",
  "courtId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "courtName": "string",
  "sportName": "string",
  "courtSlotId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "startTime": "2026-10-22T08:00:00Z",
  "endTime": "2026-10-22T08:00:00Z",
  "totalAmount": 0,
  "paidAmount": 0,
  "pendingAmount": 0,
  "createdAt": "2026-10-22T08:00:00Z",
  "participants": [
    {
      "userId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "fullName": "string",
      "phone": "string",
      "avatarUrl": "string",
      "isHost": false,
      "amountContributed": 0,
      "paymentStatus": "string",
      "isCheckedIn": false
    }
  ],
  "cancellation": {
    "reason": "string",
    "refundAmount": 0,
    "penaltyAmount": 0,
    "cancelledAt": "2026-10-22T08:00:00Z"
  },
  "lfg": {
    "lfgCardId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
    "status": "string",
    "totalSlots": 0,
    "remainingSlots": 0,
    "pricePerPerson": 0,
    "requireApproval": false,
    "acceptedCount": 0,
    "checkedInCount": 0,
    "cancelReason": "string",
    "participants": [
      {
        "userId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
        "fullName": "string",
        "phone": "string",
        "avatarUrl": "string",
        "status": "string",
        "paymentStatus": "string",
        "amountPaid": 0,
        "isCheckedIn": false,
        "joinedAt": "2026-10-22T08:00:00Z"
      }
    ]
  }
}
```

### GET `/api/v1/bookings/cancellation-reasons`

- Quyền: Công khai
- Response: `data`:

Biến `reasons`:

```csharp
PresetCancellationReasons
    .Select(kvp => new { code = kvp.Key, label = kvp.Value, isCustom = false })
    .Append(new { code = 6, label = "Khác (Tự nhập lý do)", isCustom = true })
    .ToList()
```

### POST `/api/v1/bookings/{bookingId}/cancel`

- Quyền: Đăng nhập
- Body (`CancelBookingRequest`):

```json
{
  "reasonCode": 0,
  "reason": "string"
}
```
- Response: `data`:

Object ẩn danh (tên field viết camelCase):

```csharp
new {
        bookingId = booking.Id,
        status = booking.Status.ToString(),
        reason = finalReason,
        refundStatus = refundTransactionStatus,
        refundAmount = isWalkIn ? 0m : refundAmount,
        penaltyAmount = isWalkIn ? 0m : penaltyAmount
    }
```

### GET `/api/v1/bookings/owner`

- Quyền: Đăng nhập, role `Owner`
- Query: `facilityId` (Guid?), `courtId` (Guid?), `date` (DateTime?), `dateFrom` (DateTime?), `dateTo` (DateTime?), `status` (String), `search` (String), `page` (Int32), `pageSize` (Int32)
- Response `data` (`OwnerBookingListResponse`):

```json
{
  "totalCount": 0,
  "page": 0,
  "pageSize": 0,
  "totalPages": 0,
  "totalActiveRevenue": 0,
  "paidCount": 0,
  "checkedInCount": 0,
  "cancelledCount": 0,
  "items": [
    {
      "bookingId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "bookingStatus": "string",
      "isWalkIn": false,
      "facilityId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "facilityName": "string",
      "courtId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "courtName": "string",
      "sportName": "string",
      "courtSlotId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "startTime": "2026-10-22T08:00:00Z",
      "endTime": "2026-10-22T08:00:00Z",
      "totalAmount": 0,
      "hostId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "customerName": "string",
      "customerPhone": "string",
      "customerNote": "string",
      "participantCount": 0,
      "checkedInCount": 0,
      "createdAt": "2026-10-22T08:00:00Z"
    }
  ]
}
```

### GET `/api/v1/bookings/owner/{bookingId:guid}`

- Quyền: Đăng nhập, role `Owner`
- Response `data` (`BookingDetailResponse`):

```json
{
  "bookingId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "bookingStatus": "string",
  "myRole": "string",
  "isWalkIn": false,
  "customerNote": "string",
  "hostId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "hostName": "string",
  "hostPhone": "string",
  "facilityId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "facilityName": "string",
  "facilityAddress": "string",
  "courtId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "courtName": "string",
  "sportName": "string",
  "courtSlotId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "startTime": "2026-10-22T08:00:00Z",
  "endTime": "2026-10-22T08:00:00Z",
  "totalAmount": 0,
  "paidAmount": 0,
  "pendingAmount": 0,
  "createdAt": "2026-10-22T08:00:00Z",
  "participants": [
    {
      "userId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "fullName": "string",
      "phone": "string",
      "avatarUrl": "string",
      "isHost": false,
      "amountContributed": 0,
      "paymentStatus": "string",
      "isCheckedIn": false
    }
  ],
  "cancellation": {
    "reason": "string",
    "refundAmount": 0,
    "penaltyAmount": 0,
    "cancelledAt": "2026-10-22T08:00:00Z"
  },
  "lfg": {
    "lfgCardId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
    "status": "string",
    "totalSlots": 0,
    "remainingSlots": 0,
    "pricePerPerson": 0,
    "requireApproval": false,
    "acceptedCount": 0,
    "checkedInCount": 0,
    "cancelReason": "string",
    "participants": [
      {
        "userId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
        "fullName": "string",
        "phone": "string",
        "avatarUrl": "string",
        "status": "string",
        "paymentStatus": "string",
        "amountPaid": 0,
        "isCheckedIn": false,
        "joinedAt": "2026-10-22T08:00:00Z"
      }
    ]
  }
}
```

### POST `/api/v1/bookings/owner/walk-in`

- Quyền: Đăng nhập, role `Owner`
- Body (`CreateWalkInBookingRequest`):

```json
{
  "courtSlotId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "numberOfSlots": 0,
  "courtSlotIds": [
    "3fa85f64-5717-4562-b3fc-2c963f66afa6"
  ],
  "customerAccountId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "customerName": "string",
  "customerPhone": "string",
  "note": "string",
  "autoCheckIn": false
}
```
- Response: `data`:

Object ẩn danh (tên field viết camelCase):

```csharp
new {
        id = createdBookings.First().Id,
        bookingIds = createdBookings.Select(b => b.Id).ToList(),
        isWalkIn = true,
        linkedCustomerAccountId = customerAccount?.Id,
        customerName = safeName,
        customerPhone = safePhone,
        note = safeNote,
        autoCheckedIn = request.AutoCheckIn,
        totalSlots = lockedSlots.Count,
        totalAmount = grandTotalAmount,
        bookings = createdBookings.Select((b, idx) => new
        {
            bookingId = b.Id,
            courtSlotId = lockedSlots[idx].Id,
            courtId = lockedSlots[idx].CourtId,
            startTime = lockedSlots[idx].StartTime,
            endTime = lockedSlots[idx].EndTime,
            slotPrice = lockedSlots[idx].Price,
            status = b.Status.ToString()
        }).ToList()
    }
```

### GET `/api/v1/bookings/owner/cancellation-reasons`

- Quyền: Đăng nhập, role `Owner`
- Mô tả: Danh sách lý do chủ sân hủy đơn, `id` dùng cho `cancelReasonId`. `isJustified = false`: lý do không chính đáng (trừ Fair Play nặng hơn); `isCustom = true`: bắt buộc nhập `reason`.
- Response: `data`: mảng

```json
[
  { "id": 1, "label": "Sự cố kỹ thuật sân bãi (Mất điện, hỏng đèn, ngập sân)", "isJustified": true, "isCustom": false },
  { "id": 6, "label": "Đóng cửa sớm", "isJustified": false, "isCustom": false },
  { "id": 8, "label": "Khác (Tự nhập lý do)", "isJustified": false, "isCustom": true }
]
```

### POST `/api/v1/bookings/owner/{bookingId:guid}/cancel`

- Quyền: Đăng nhập, role `Owner`
- Body (`OwnerCancelBookingRequest`):
- `cancelReasonId` bắt buộc, lấy từ `GET /api/v1/bookings/owner/cancellation-reasons`. Chính đáng: 1 Sự cố kỹ thuật, 2 Thời tiết xấu, 3 Bảo trì khẩn cấp, 4 Khách vãng lai gọi hủy. Không chính đáng: 5 Trùng lịch giải đấu / sự kiện, 6 Đóng cửa sớm, 7 Sân có người khác đá, 8 Khác (bắt buộc `reason`). Tiền phạt 10% (≥48h) / 20% (<48h); Fair Play: chính đáng -10 (<48h) / 0 (≥48h), không chính đáng -20 (<48h) / -10 (≥48h).

```json
{
  "cancelReasonId": 1,
  "reason": "string",
  "lockSlotAfterCancel": false
}
```
- Response: `data`:

Object ẩn danh (tên field viết camelCase):

```csharp
new {
        bookingId = booking.Id,
        status = booking.Status.ToString(),
        slotStatus = booking.CourtSlot.Status.ToString(),
        isWalkIn,
        reason = finalReason,
        refundStatus,
        refundAmount,
        penaltyAmount,
        lfgRefundedParticipants = lfg?.RefundedCount ?? 0,
        lfgTotalRefunded = lfg?.TotalRefunded ?? 0m
    }
```

### POST `/api/v1/bookings/owner/{bookingId:guid}/check-in`

- Quyền: Đăng nhập, role `Owner`
- Body (`OwnerManualCheckInRequest`):

```json
{
  "participantUserId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "checkInAllParticipants": false
}
```
- Response: `data`:

Object ẩn danh (tên field viết camelCase):

```csharp
new {
        bookingId = booking.Id,
        bookingStatus = booking.Status.ToString(),
        newlyCheckedInCount = newlyCheckedIn,
        totalCheckedInCount = booking.Participants.Count(p => p.IsCheckedIn),
        totalParticipants = booking.Participants.Count
    }
```

### GET `/api/v1/bookings/admin`

- Quyền: Đăng nhập, role `Admin`
- Query: `facilityId` (Guid?), `ownerId` (Guid?), `courtId` (Guid?), `hostId` (Guid?), `isWalkIn` (Boolean?), `date` (DateTime?), `dateFrom` (DateTime?), `dateTo` (DateTime?), `status` (String), `search` (String), `page` (Int32), `pageSize` (Int32)
- Response `data` (`AdminBookingListResponse`):

```json
{
  "totalCount": 0,
  "page": 0,
  "pageSize": 0,
  "totalPages": 0,
  "totalActiveRevenue": 0,
  "paidCount": 0,
  "checkedInCount": 0,
  "cancelledCount": 0,
  "items": [
    {
      "bookingId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "bookingStatus": "string",
      "isWalkIn": false,
      "facilityId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "facilityName": "string",
      "ownerId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "ownerName": "string",
      "ownerPhone": "string",
      "courtId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "courtName": "string",
      "sportName": "string",
      "courtSlotId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "startTime": "2026-10-22T08:00:00Z",
      "endTime": "2026-10-22T08:00:00Z",
      "totalAmount": 0,
      "hostId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "customerName": "string",
      "customerPhone": "string",
      "customerNote": "string",
      "participantCount": 0,
      "checkedInCount": 0,
      "cancellationReason": "string",
      "refundAmount": 0,
      "penaltyAmount": 0,
      "createdAt": "2026-10-22T08:00:00Z"
    }
  ]
}
```

### GET `/api/v1/bookings/admin/statistics`

- Quyền: Đăng nhập, role `Admin`
- Query: `facilityId` (Guid?), `ownerId` (Guid?), `dateFrom` (DateTime?), `dateTo` (DateTime?)
- Response `data` (`AdminBookingStatisticsResponse`):

```json
{
  "totalBookings": 0,
  "onlineBookingsCount": 0,
  "walkInBookingsCount": 0,
  "paidBookingsCount": 0,
  "checkedInBookingsCount": 0,
  "cancelledBookingsCount": 0,
  "cancellationRatePercent": 0,
  "checkInRatePercent": 0,
  "grossBookingVolume": 0,
  "activeRevenue": 0,
  "onlineAppRevenue": 0,
  "walkInCounterRevenue": 0,
  "totalRefundedAmount": 0,
  "totalPenaltyRetainedAmount": 0,
  "topFacilities": [
    {
      "facilityId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "facilityName": "string",
      "ownerId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "ownerName": "string",
      "totalBookings": 0,
      "activeBookings": 0,
      "cancelledBookings": 0,
      "activeRevenue": 0
    }
  ],
  "cancellationBreakdown": [
    {
      "reason": "string",
      "count": 0,
      "totalRefunded": 0,
      "totalPenalty": 0
    }
  ]
}
```

### GET `/api/v1/bookings/admin/{bookingId:guid}`

- Quyền: Đăng nhập, role `Admin`
- Response `data` (`BookingDetailResponse`):

```json
{
  "bookingId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "bookingStatus": "string",
  "myRole": "string",
  "isWalkIn": false,
  "customerNote": "string",
  "hostId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "hostName": "string",
  "hostPhone": "string",
  "facilityId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "facilityName": "string",
  "facilityAddress": "string",
  "courtId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "courtName": "string",
  "sportName": "string",
  "courtSlotId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "startTime": "2026-10-22T08:00:00Z",
  "endTime": "2026-10-22T08:00:00Z",
  "totalAmount": 0,
  "paidAmount": 0,
  "pendingAmount": 0,
  "createdAt": "2026-10-22T08:00:00Z",
  "participants": [
    {
      "userId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "fullName": "string",
      "phone": "string",
      "avatarUrl": "string",
      "isHost": false,
      "amountContributed": 0,
      "paymentStatus": "string",
      "isCheckedIn": false
    }
  ],
  "cancellation": {
    "reason": "string",
    "refundAmount": 0,
    "penaltyAmount": 0,
    "cancelledAt": "2026-10-22T08:00:00Z"
  },
  "lfg": {
    "lfgCardId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
    "status": "string",
    "totalSlots": 0,
    "remainingSlots": 0,
    "pricePerPerson": 0,
    "requireApproval": false,
    "acceptedCount": 0,
    "checkedInCount": 0,
    "cancelReason": "string",
    "participants": [
      {
        "userId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
        "fullName": "string",
        "phone": "string",
        "avatarUrl": "string",
        "status": "string",
        "paymentStatus": "string",
        "amountPaid": 0,
        "isCheckedIn": false,
        "joinedAt": "2026-10-22T08:00:00Z"
      }
    ]
  }
}
```

### POST `/api/v1/bookings/admin/{bookingId:guid}/cancel`

- Quyền: Đăng nhập, role `Admin`
- Body (`AdminCancelBookingRequest`):

```json
{
  "reason": "string",
  "refundPercentage": 0,
  "lockSlotAfterCancel": false
}
```
- Response: `data`:

Object ẩn danh (tên field viết camelCase):

```csharp
new {
        bookingId = booking.Id,
        status = booking.Status.ToString(),
        slotStatus = booking.CourtSlot?.Status.ToString(),
        isWalkIn,
        reason = reasonText,
        refundPercentage = refundPctInput,
        refundStatus,
        refundAmount,
        penaltyAmount,
        lfgRefundedParticipants = lfg?.RefundedCount ?? 0,
        lfgTotalRefunded = lfg?.TotalRefunded ?? 0m
    }
```

## CheckInController

### POST `/api/v1/checkin/scan`

- Quyền: Đăng nhập, role `Owner`
- Query: `facilityId` (Guid), `qrCode` (String)
- Response: `data`: luôn `null` (chỉ cần xem `statusCode` / `message`)

## CommunityController

_Cộng đồng: bài viết (có thể chia sẻ kèo LFG / giải đấu), bình luận lồng 1 cấp, lượt thích_

### GET `/api/v1/community/posts`

- Quyền: Công khai
- Mô tả: News feed. Lọc: sportCategoryId, authorId, keyword (nội dung / tên tác giả). sortBy: newest (mặc định) | hot (nhiều tương tác trong 7 ngày). Có phân trang
- Query: `sportCategoryId` (Guid?), `authorId` (Guid?), `keyword` (String), `sortBy` (String), `page` (Int32), `pageSize` (Int32)
- Response `data` (`PagedResponse<PostResponse>`):

```json
{
  "page": 0,
  "pageSize": 0,
  "totalItems": 0,
  "totalPages": 0,
  "items": [
    {
      "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "authorId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "authorName": "string",
      "authorAvatarUrl": "string",
      "content": "string",
      "mediaUrls": [
        "string"
      ],
      "sportCategoryId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "sportName": "string",
      "createdAt": "2026-10-22T08:00:00Z",
      "updatedAt": "2026-10-22T08:00:00Z",
      "likeCount": 0,
      "commentCount": 0,
      "isLikedByMe": false,
      "isMine": false,
      "sharedLfg": {
        "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
        "facilityName": "string",
        "courtName": "string",
        "sportName": "string",
        "startTime": "2026-10-22T08:00:00Z",
        "endTime": "2026-10-22T08:00:00Z",
        "totalSlots": 0,
        "remainingSlots": 0,
        "pricePerPerson": 0,
        "skillLevelTag": "string",
        "status": "string",
        "isJoinable": false
      },
      "sharedTournament": {
        "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
        "name": "string",
        "facilityName": "string",
        "status": "string",
        "entryFee": 0,
        "maxParticipants": 0
      }
    }
  ]
}
```

### GET `/api/v1/community/my-posts`

- Quyền: Đăng nhập
- Mô tả: Bài viết của tôi (có phân trang)
- Query: `page` (Int32), `pageSize` (Int32)
- Response `data` (`PagedResponse<PostResponse>`):

```json
{
  "page": 0,
  "pageSize": 0,
  "totalItems": 0,
  "totalPages": 0,
  "items": [
    {
      "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "authorId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "authorName": "string",
      "authorAvatarUrl": "string",
      "content": "string",
      "mediaUrls": [
        "string"
      ],
      "sportCategoryId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "sportName": "string",
      "createdAt": "2026-10-22T08:00:00Z",
      "updatedAt": "2026-10-22T08:00:00Z",
      "likeCount": 0,
      "commentCount": 0,
      "isLikedByMe": false,
      "isMine": false,
      "sharedLfg": {
        "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
        "facilityName": "string",
        "courtName": "string",
        "sportName": "string",
        "startTime": "2026-10-22T08:00:00Z",
        "endTime": "2026-10-22T08:00:00Z",
        "totalSlots": 0,
        "remainingSlots": 0,
        "pricePerPerson": 0,
        "skillLevelTag": "string",
        "status": "string",
        "isJoinable": false
      },
      "sharedTournament": {
        "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
        "name": "string",
        "facilityName": "string",
        "status": "string",
        "entryFee": 0,
        "maxParticipants": 0
      }
    }
  ]
}
```

### GET `/api/v1/community/users/{userId:guid}/posts`

- Quyền: Công khai
- Mô tả: Bài viết của một người dùng (có phân trang)
- Query: `page` (Int32), `pageSize` (Int32)
- Response `data` (`PagedResponse<PostResponse>`):

```json
{
  "page": 0,
  "pageSize": 0,
  "totalItems": 0,
  "totalPages": 0,
  "items": [
    {
      "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "authorId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "authorName": "string",
      "authorAvatarUrl": "string",
      "content": "string",
      "mediaUrls": [
        "string"
      ],
      "sportCategoryId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "sportName": "string",
      "createdAt": "2026-10-22T08:00:00Z",
      "updatedAt": "2026-10-22T08:00:00Z",
      "likeCount": 0,
      "commentCount": 0,
      "isLikedByMe": false,
      "isMine": false,
      "sharedLfg": {
        "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
        "facilityName": "string",
        "courtName": "string",
        "sportName": "string",
        "startTime": "2026-10-22T08:00:00Z",
        "endTime": "2026-10-22T08:00:00Z",
        "totalSlots": 0,
        "remainingSlots": 0,
        "pricePerPerson": 0,
        "skillLevelTag": "string",
        "status": "string",
        "isJoinable": false
      },
      "sharedTournament": {
        "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
        "name": "string",
        "facilityName": "string",
        "status": "string",
        "entryFee": 0,
        "maxParticipants": 0
      }
    }
  ]
}
```

### GET `/api/v1/community/posts/{postId:guid}`

- Quyền: Công khai
- Mô tả: Chi tiết bài viết: số lượt thích, số bình luận, tôi đã thích chưa, kèo / giải đấu được chia sẻ
- Response `data` (`PostResponse`):

```json
{
  "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "authorId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "authorName": "string",
  "authorAvatarUrl": "string",
  "content": "string",
  "mediaUrls": [
    "string"
  ],
  "sportCategoryId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "sportName": "string",
  "createdAt": "2026-10-22T08:00:00Z",
  "updatedAt": "2026-10-22T08:00:00Z",
  "likeCount": 0,
  "commentCount": 0,
  "isLikedByMe": false,
  "isMine": false,
  "sharedLfg": {
    "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
    "facilityName": "string",
    "courtName": "string",
    "sportName": "string",
    "startTime": "2026-10-22T08:00:00Z",
    "endTime": "2026-10-22T08:00:00Z",
    "totalSlots": 0,
    "remainingSlots": 0,
    "pricePerPerson": 0,
    "skillLevelTag": "string",
    "status": "string",
    "isJoinable": false
  },
  "sharedTournament": {
    "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
    "name": "string",
    "facilityName": "string",
    "status": "string",
    "entryFee": 0,
    "maxParticipants": 0
  }
}
```

### POST `/api/v1/community/posts`

- Quyền: Đăng nhập
- Mô tả: Đăng bài (nội dung tối đa 5000 ký tự, tối đa 10 ảnh). Có thể gắn môn thể thao, chia sẻ một kèo LFG đang mở (lfgCardId) hoặc một giải đấu (tournamentId)
- Body (`CreatePostRequest`):

```json
{
  "content": "string",
  "mediaUrls": [
    "string"
  ],
  "sportCategoryId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "lfgCardId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "tournamentId": "3fa85f64-5717-4562-b3fc-2c963f66afa6"
}
```
- Response `data` (`PostResponse`):

```json
{
  "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "authorId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "authorName": "string",
  "authorAvatarUrl": "string",
  "content": "string",
  "mediaUrls": [
    "string"
  ],
  "sportCategoryId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "sportName": "string",
  "createdAt": "2026-10-22T08:00:00Z",
  "updatedAt": "2026-10-22T08:00:00Z",
  "likeCount": 0,
  "commentCount": 0,
  "isLikedByMe": false,
  "isMine": false,
  "sharedLfg": {
    "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
    "facilityName": "string",
    "courtName": "string",
    "sportName": "string",
    "startTime": "2026-10-22T08:00:00Z",
    "endTime": "2026-10-22T08:00:00Z",
    "totalSlots": 0,
    "remainingSlots": 0,
    "pricePerPerson": 0,
    "skillLevelTag": "string",
    "status": "string",
    "isJoinable": false
  },
  "sharedTournament": {
    "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
    "name": "string",
    "facilityName": "string",
    "status": "string",
    "entryFee": 0,
    "maxParticipants": 0
  }
}
```

### PUT `/api/v1/community/posts/{postId:guid}`

- Quyền: Đăng nhập
- Mô tả: Sửa bài viết của mình (gửi field nào sửa field đó)
- Body (`UpdatePostRequest`):

```json
{
  "content": "string",
  "mediaUrls": [
    "string"
  ],
  "sportCategoryId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "clearSportCategory": false
}
```
- Response `data` (`PostResponse`):

```json
{
  "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "authorId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "authorName": "string",
  "authorAvatarUrl": "string",
  "content": "string",
  "mediaUrls": [
    "string"
  ],
  "sportCategoryId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "sportName": "string",
  "createdAt": "2026-10-22T08:00:00Z",
  "updatedAt": "2026-10-22T08:00:00Z",
  "likeCount": 0,
  "commentCount": 0,
  "isLikedByMe": false,
  "isMine": false,
  "sharedLfg": {
    "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
    "facilityName": "string",
    "courtName": "string",
    "sportName": "string",
    "startTime": "2026-10-22T08:00:00Z",
    "endTime": "2026-10-22T08:00:00Z",
    "totalSlots": 0,
    "remainingSlots": 0,
    "pricePerPerson": 0,
    "skillLevelTag": "string",
    "status": "string",
    "isJoinable": false
  },
  "sharedTournament": {
    "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
    "name": "string",
    "facilityName": "string",
    "status": "string",
    "entryFee": 0,
    "maxParticipants": 0
  }
}
```

### DELETE `/api/v1/community/posts/{postId:guid}`

- Quyền: Đăng nhập
- Mô tả: Xóa bài viết của mình
- Response: `data`: luôn `null` (chỉ cần xem `statusCode` / `message`)

### POST `/api/v1/community/posts/images`

- Quyền: Đăng nhập
- Mô tả: Tải 1 ảnh lên để đính kèm bài viết (multipart/form-data, field "file"; JPG/PNG/WEBP, tối đa 5MB). Trả về url để đưa vào mediaUrls khi đăng / sửa bài
- Form-data: `file` (file)
- Response `data` (`UploadImageResponse`):

```json
{
  "url": "string"
}
```

### POST `/api/v1/community/posts/{postId:guid}/like`

- Quyền: Đăng nhập
- Mô tả: Thích bài viết
- Response: `data`:

Object ẩn danh (tên field viết camelCase):

```csharp
new { likeCount = await CountLikesAsync(postId) }
```

### DELETE `/api/v1/community/posts/{postId:guid}/like`

- Quyền: Đăng nhập
- Mô tả: Bỏ thích bài viết
- Response: `data`:

Object ẩn danh (tên field viết camelCase):

```csharp
new { likeCount = await CountLikesAsync(postId) }
```

### GET `/api/v1/community/posts/{postId:guid}/comments`

- Quyền: Công khai
- Mô tả: Bình luận của bài viết: phân trang theo bình luận gốc (cũ trước), mỗi bình luận kèm các câu trả lời
- Query: `page` (Int32), `pageSize` (Int32)
- Response `data` (`PagedResponse<CommentResponse>`):

```json
{
  "page": 0,
  "pageSize": 0,
  "totalItems": 0,
  "totalPages": 0,
  "items": [
    {
      "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "postId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "parentCommentId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "userId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "userName": "string",
      "userAvatarUrl": "string",
      "content": "string",
      "createdAt": "2026-10-22T08:00:00Z",
      "updatedAt": "2026-10-22T08:00:00Z",
      "isMine": false,
      "replies": [
        "\u003CCommentResponse (l\u1ED3ng nhau, xem \u1EDF tr\u00EAn)\u003E"
      ]
    }
  ]
}
```

### POST `/api/v1/community/posts/{postId:guid}/comments`

- Quyền: Đăng nhập
- Mô tả: Bình luận bài viết. Truyền parentCommentId để trả lời một bình luận (lồng 1 cấp)
- Body (`CreateCommentRequest`):

```json
{
  "content": "string",
  "parentCommentId": "3fa85f64-5717-4562-b3fc-2c963f66afa6"
}
```
- Response `data` (`CommentResponse`):

```json
{
  "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "postId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "parentCommentId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "userId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "userName": "string",
  "userAvatarUrl": "string",
  "content": "string",
  "createdAt": "2026-10-22T08:00:00Z",
  "updatedAt": "2026-10-22T08:00:00Z",
  "isMine": false,
  "replies": [
    "\u003CCommentResponse (l\u1ED3ng nhau, xem \u1EDF tr\u00EAn)\u003E"
  ]
}
```

### PUT `/api/v1/community/comments/{commentId:guid}`

- Quyền: Đăng nhập
- Mô tả: Sửa bình luận của mình
- Body (`UpdateCommentRequest`):

```json
{
  "content": "string"
}
```
- Response `data` (`CommentResponse`):

```json
{
  "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "postId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "parentCommentId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "userId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "userName": "string",
  "userAvatarUrl": "string",
  "content": "string",
  "createdAt": "2026-10-22T08:00:00Z",
  "updatedAt": "2026-10-22T08:00:00Z",
  "isMine": false,
  "replies": [
    "\u003CCommentResponse (l\u1ED3ng nhau, xem \u1EDF tr\u00EAn)\u003E"
  ]
}
```

### DELETE `/api/v1/community/comments/{commentId:guid}`

- Quyền: Đăng nhập
- Mô tả: Xóa bình luận của mình, hoặc bình luận trong bài viết của mình (xóa kèm các câu trả lời)
- Response: `data`: luôn `null` (chỉ cần xem `statusCode` / `message`)

## CourtController

### GET `/api/v1/facilities/{facilityId:guid}/courts`

- Quyền: Công khai
- Response `data` (`IEnumerable<CourtResponse>`):

```json
[
  {
    "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
    "facilityId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
    "categoryId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
    "categoryName": "string",
    "name": "string",
    "status": "string",
    "defaultPrice": 0,
    "courtType": "string",
    "isIndoor": false,
    "surfaceType": "string",
    "maxPlayers": 0,
    "teamSize": 0
  }
]
```

### GET `/api/v1/facilities/{facilityId:guid}/courts/{courtId:guid}`

- Quyền: Công khai
- Mô tả: Chi tiết 1 sân con: thông tin cơ sở, số ca trống 7 ngày tới, khoảng giá các ca sắp tới
- Response `data` (`CourtDetailResponse`):

```json
{
  "facilityName": "string",
  "facilityAddress": "string",
  "facilityOpenTime": "08:00:00",
  "facilityCloseTime": "08:00:00",
  "availableSlotsNext7Days": 0,
  "minUpcomingPrice": 0,
  "maxUpcomingPrice": 0,
  "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "facilityId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "categoryId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "categoryName": "string",
  "name": "string",
  "status": "string",
  "defaultPrice": 0,
  "courtType": "string",
  "isIndoor": false,
  "surfaceType": "string",
  "maxPlayers": 0,
  "teamSize": 0
}
```

### POST `/api/v1/facilities/{facilityId:guid}/courts`

- Quyền: Đăng nhập, role `Owner`
- Body (`CreateCourtRequest`):

```json
{
  "categoryId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "name": "string",
  "defaultPrice": 0,
  "courtType": "string",
  "isIndoor": false,
  "surfaceType": "string",
  "maxPlayers": 0,
  "teamSize": 0
}
```
- Response `data` (`CourtResponse`):

```json
{
  "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "facilityId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "categoryId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "categoryName": "string",
  "name": "string",
  "status": "string",
  "defaultPrice": 0,
  "courtType": "string",
  "isIndoor": false,
  "surfaceType": "string",
  "maxPlayers": 0,
  "teamSize": 0
}
```

### PUT `/api/v1/facilities/{facilityId:guid}/courts/{courtId:guid}`

- Quyền: Đăng nhập, role `Owner,Admin`
- Body (`UpdateCourtRequest`):

```json
{
  "categoryId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "name": "string",
  "status": "string",
  "defaultPrice": 0,
  "courtType": "string",
  "isIndoor": false,
  "clearIsIndoor": false,
  "surfaceType": "string",
  "maxPlayers": 0,
  "teamSize": 0
}
```
- Response `data` (`CourtResponse`):

```json
{
  "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "facilityId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "categoryId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "categoryName": "string",
  "name": "string",
  "status": "string",
  "defaultPrice": 0,
  "courtType": "string",
  "isIndoor": false,
  "surfaceType": "string",
  "maxPlayers": 0,
  "teamSize": 0
}
```

### DELETE `/api/v1/facilities/{facilityId:guid}/courts/{courtId:guid}`

- Quyền: Đăng nhập, role `Owner,Admin`
- Response: `data`:

Object ẩn danh (tên field viết camelCase):

```csharp
new { CourtId = courtId, RemovedFutureSlots = removedSlots }
```

## CourtSlotController

### GET `/api/v1/courts/{courtId:guid}/slots`

- Quyền: Công khai
- Mô tả: Lưới ca của sân con trong 1 ngày (ngày theo giờ Việt Nam, mặc định hôm nay)
- Query: `date` (DateTime?)
- Response `data` (`IEnumerable<CourtSlotResponse>`):

```json
[
  {
    "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
    "courtId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
    "startTime": "2026-10-22T08:00:00Z",
    "endTime": "2026-10-22T08:00:00Z",
    "price": 0,
    "status": "string",
    "isPast": false,
    "isBookable": false
  }
]
```

### POST `/api/v1/courts/{courtId:guid}/slots/generate`

- Quyền: Đăng nhập, role `Owner`
- Mô tả: Sinh ca hàng loạt theo giờ Việt Nam. OpenTime / CloseTime bỏ trống = giờ mở cửa của cơ sở; Price bỏ trống = giá mặc định của sân con; priceRules = giá riêng theo khung giờ / thứ
- Body (`GenerateCourtSlotsRequest`):

```json
{
  "dateFrom": "2026-10-22T08:00:00Z",
  "dateTo": "2026-10-22T08:00:00Z",
  "openTime": "08:00:00",
  "closeTime": "08:00:00",
  "durationMinutes": 0,
  "price": 0,
  "priceRules": [
    {
      "daysOfWeek": [
        0
      ],
      "startTime": "08:00:00",
      "endTime": "08:00:00",
      "price": 0
    }
  ]
}
```
- Response: `data`:

Object ẩn danh (tên field viết camelCase):

```csharp
new {
        CreatedSlots = createdCount,
        UpdatedSlots = updatedCount,
        SkippedSlots = skippedCount,
        PastSlots = pastCount,
        TotalProcessed = createdCount + updatedCount + skippedCount + pastCount,
        Price = basePrice,
        OpenTime = openTime,
        CloseTime = closeTime
    }
```

### DELETE `/api/v1/slots/{slotId:guid}`

- Quyền: Đăng nhập, role `Owner,Admin`
- Mô tả: Xóa 1 ca chưa bắt đầu và chưa có người đặt
- Response: `data`: luôn `null` (chỉ cần xem `statusCode` / `message`)

### PUT `/api/v1/slots/{slotId:guid}/status`

- Quyền: Đăng nhập, role `Owner,Admin`
- Body (`UpdateSlotStatusRequest`):

```json
{
  "status": 0,
  "price": 0
}
```
- Response `data` (`CourtSlotResponse`):

```json
{
  "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "courtId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "startTime": "2026-10-22T08:00:00Z",
  "endTime": "2026-10-22T08:00:00Z",
  "price": 0,
  "status": "string",
  "isPast": false,
  "isBookable": false
}
```

## FacilityController

### GET `/api/v1/facilities`

- Quyền: Công khai
- Query: `lat` (Double?), `lng` (Double?), `radius` (Double?), `categoryId` (Guid?), `amenityId` (Guid?), `status` (String)
- Response `data` (`IEnumerable<FacilityResponse>`):

```json
[
  {
    "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
    "ownerId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
    "name": "string",
    "address": "string",
    "province": "string",
    "district": "string",
    "latitude": 0,
    "longitude": 0,
    "description": "string",
    "rules": "string",
    "autoGenerateSlots": false,
    "phone": "string",
    "openTime": "08:00:00",
    "closeTime": "08:00:00",
    "status": "string",
    "approvalStatus": "string",
    "rejectReason": "string",
    "isLocked": false,
    "lockedReason": "string",
    "createAt": "2026-10-22T08:00:00Z",
    "images": [
      "string"
    ],
    "imageItems": [
      {
        "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
        "url": "string",
        "isThumbnail": false
      }
    ],
    "amenities": [
      {
        "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
        "name": "string",
        "iconCode": "string"
      }
    ],
    "courts": [
      {
        "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
        "facilityId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
        "categoryId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
        "categoryName": "string",
        "name": "string",
        "status": "string",
        "defaultPrice": 0,
        "courtType": "string",
        "isIndoor": false,
        "surfaceType": "string",
        "maxPlayers": 0,
        "teamSize": 0
      }
    ],
    "averageRating": 0,
    "reviewCount": 0
  }
]
```

### GET `/api/v1/facilities/search`

- Quyền: Công khai
- Mô tả: Tìm kiếm / lọc sân: từ khóa (tên, khu vực), môn, tiện ích, khoảng giá, điểm đánh giá, "gần tôi" (lat/lng + radiusKm). sortBy: distance | price_asc | price_desc | rating | newest. Có phân trang.
- Query: `keyword` (String), `lat` (Double?), `lng` (Double?), `radiusKm` (Double?), `categoryId` (Guid?), `amenityIds` (List<Guid>), `province` (String), `district` (String), `minPrice` (Decimal?), `maxPrice` (Decimal?), `minRating` (Double?), `sortBy` (String), `page` (Int32), `pageSize` (Int32)
- Response `data` (`PagedResponse<FacilitySearchItemResponse>`):

```json
{
  "page": 0,
  "pageSize": 0,
  "totalItems": 0,
  "totalPages": 0,
  "items": [
    {
      "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "name": "string",
      "address": "string",
      "province": "string",
      "district": "string",
      "latitude": 0,
      "longitude": 0,
      "status": "string",
      "thumbnailUrl": "string",
      "isPromoted": false,
      "openTime": "08:00:00",
      "closeTime": "08:00:00",
      "distanceKm": 0,
      "minPrice": 0,
      "maxPrice": 0,
      "averageRating": 0,
      "reviewCount": 0,
      "courtCount": 0,
      "sports": [
        {
          "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
          "name": "string",
          "rulesDescription": "string",
          "scoringRule": "string",
          "scoringMode": "string",
          "defaultSlotMinutes": 0,
          "minTeamSize": 0,
          "maxTeamSize": 0
        }
      ],
      "amenities": [
        {
          "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
          "name": "string",
          "iconCode": "string"
        }
      ]
    }
  ]
}
```

### GET `/api/v1/facilities/locations`

- Quyền: Công khai
- Mô tả: Các tỉnh / thành đang có cơ sở hoạt động, kèm quận / huyện (dùng cho bộ lọc khu vực)
- Response `data` (`List<FacilityLocationResponse>`):

```json
[
  {
    "province": "string",
    "facilityCount": 0,
    "districts": [
      "string"
    ]
  }
]
```

### GET `/api/v1/facilities/{facilityId:guid}/reviews`

- Quyền: Công khai
- Mô tả: Xem danh sách đánh giá của sân (kèm điểm trung bình và phân bố số sao). Lọc theo số sao bằng ?rating=1..5
- Query: `rating` (Int32?), `page` (Int32), `pageSize` (Int32)
- Response `data` (`FacilityReviewPageResponse`):

```json
{
  "averageRating": 0,
  "totalReviews": 0,
  "ratingDistribution": {
    "0": 0
  },
  "page": 0,
  "pageSize": 0,
  "totalItems": 0,
  "totalPages": 0,
  "items": [
    {
      "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "userId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "userFullName": "string",
      "userAvatarUrl": "string",
      "rating": 0,
      "comment": "string",
      "createdAt": "2026-10-22T08:00:00Z",
      "ownerReply": "string",
      "repliedAt": "2026-10-22T08:00:00Z"
    }
  ]
}
```

### GET `/api/v1/facilities/my-facilities`

- Quyền: Đăng nhập, role `Owner`
- Response `data` (`IEnumerable<FacilityResponse>`):

```json
[
  {
    "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
    "ownerId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
    "name": "string",
    "address": "string",
    "province": "string",
    "district": "string",
    "latitude": 0,
    "longitude": 0,
    "description": "string",
    "rules": "string",
    "autoGenerateSlots": false,
    "phone": "string",
    "openTime": "08:00:00",
    "closeTime": "08:00:00",
    "status": "string",
    "approvalStatus": "string",
    "rejectReason": "string",
    "isLocked": false,
    "lockedReason": "string",
    "createAt": "2026-10-22T08:00:00Z",
    "images": [
      "string"
    ],
    "imageItems": [
      {
        "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
        "url": "string",
        "isThumbnail": false
      }
    ],
    "amenities": [
      {
        "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
        "name": "string",
        "iconCode": "string"
      }
    ],
    "courts": [
      {
        "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
        "facilityId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
        "categoryId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
        "categoryName": "string",
        "name": "string",
        "status": "string",
        "defaultPrice": 0,
        "courtType": "string",
        "isIndoor": false,
        "surfaceType": "string",
        "maxPlayers": 0,
        "teamSize": 0
      }
    ],
    "averageRating": 0,
    "reviewCount": 0
  }
]
```

### GET `/api/v1/facilities/{id:guid}`

- Quyền: Công khai
- Response `data` (`FacilityResponse`):

```json
{
  "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "ownerId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "name": "string",
  "address": "string",
  "province": "string",
  "district": "string",
  "latitude": 0,
  "longitude": 0,
  "description": "string",
  "rules": "string",
  "autoGenerateSlots": false,
  "phone": "string",
  "openTime": "08:00:00",
  "closeTime": "08:00:00",
  "status": "string",
  "approvalStatus": "string",
  "rejectReason": "string",
  "isLocked": false,
  "lockedReason": "string",
  "createAt": "2026-10-22T08:00:00Z",
  "images": [
    "string"
  ],
  "imageItems": [
    {
      "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "url": "string",
      "isThumbnail": false
    }
  ],
  "amenities": [
    {
      "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "name": "string",
      "iconCode": "string"
    }
  ],
  "courts": [
    {
      "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "facilityId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "categoryId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "categoryName": "string",
      "name": "string",
      "status": "string",
      "defaultPrice": 0,
      "courtType": "string",
      "isIndoor": false,
      "surfaceType": "string",
      "maxPlayers": 0,
      "teamSize": 0
    }
  ],
  "averageRating": 0,
  "reviewCount": 0
}
```

### GET `/api/v1/facilities/{facilityId:guid}/bookings`

- Quyền: Đăng nhập, role `Owner,Admin`
- Query: `date` (DateTime?), `status` (String)
- Response `data` (`IEnumerable<FacilityBookingResponse>`):

```json
[
  {
    "bookingId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
    "courtId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
    "courtName": "string",
    "sportName": "string",
    "startTime": "2026-10-22T08:00:00Z",
    "endTime": "2026-10-22T08:00:00Z",
    "totalAmount": 0,
    "status": "string",
    "isWalkIn": false,
    "customerNote": "string",
    "hostId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
    "hostName": "string",
    "hostPhone": "string",
    "participantCount": 0,
    "participants": [
      {
        "userId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
        "fullName": "string",
        "phone": "string",
        "amountContributed": 0,
        "paymentStatus": "string",
        "isCheckedIn": false
      }
    ],
    "createdAt": "2026-10-22T08:00:00Z"
  }
]
```

### POST `/api/v1/facilities`

- Quyền: Đăng nhập, role `Owner`
- Body (`CreateFacilityRequest`):

```json
{
  "name": "string",
  "address": "string",
  "latitude": 0,
  "longitude": 0,
  "description": "string",
  "phone": "string",
  "openTime": "08:00:00",
  "closeTime": "08:00:00",
  "province": "string",
  "district": "string",
  "rules": "string",
  "autoGenerateSlots": false,
  "amenityIds": [
    "3fa85f64-5717-4562-b3fc-2c963f66afa6"
  ],
  "imageUrls": [
    "string"
  ]
}
```
- Response `data` (`FacilityResponse`):

```json
{
  "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "ownerId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "name": "string",
  "address": "string",
  "province": "string",
  "district": "string",
  "latitude": 0,
  "longitude": 0,
  "description": "string",
  "rules": "string",
  "autoGenerateSlots": false,
  "phone": "string",
  "openTime": "08:00:00",
  "closeTime": "08:00:00",
  "status": "string",
  "approvalStatus": "string",
  "rejectReason": "string",
  "isLocked": false,
  "lockedReason": "string",
  "createAt": "2026-10-22T08:00:00Z",
  "images": [
    "string"
  ],
  "imageItems": [
    {
      "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "url": "string",
      "isThumbnail": false
    }
  ],
  "amenities": [
    {
      "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "name": "string",
      "iconCode": "string"
    }
  ],
  "courts": [
    {
      "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "facilityId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "categoryId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "categoryName": "string",
      "name": "string",
      "status": "string",
      "defaultPrice": 0,
      "courtType": "string",
      "isIndoor": false,
      "surfaceType": "string",
      "maxPlayers": 0,
      "teamSize": 0
    }
  ],
  "averageRating": 0,
  "reviewCount": 0
}
```

### PUT `/api/v1/facilities/{id:guid}`

- Quyền: Đăng nhập, role `Owner,Admin`
- Body (`UpdateFacilityRequest`):

```json
{
  "name": "string",
  "address": "string",
  "latitude": 0,
  "longitude": 0,
  "description": "string",
  "phone": "string",
  "openTime": "08:00:00",
  "closeTime": "08:00:00",
  "province": "string",
  "district": "string",
  "rules": "string",
  "autoGenerateSlots": false,
  "status": "string",
  "amenityIds": [
    "3fa85f64-5717-4562-b3fc-2c963f66afa6"
  ],
  "imageUrls": [
    "string"
  ]
}
```
- Response `data` (`FacilityResponse`):

```json
{
  "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "ownerId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "name": "string",
  "address": "string",
  "province": "string",
  "district": "string",
  "latitude": 0,
  "longitude": 0,
  "description": "string",
  "rules": "string",
  "autoGenerateSlots": false,
  "phone": "string",
  "openTime": "08:00:00",
  "closeTime": "08:00:00",
  "status": "string",
  "approvalStatus": "string",
  "rejectReason": "string",
  "isLocked": false,
  "lockedReason": "string",
  "createAt": "2026-10-22T08:00:00Z",
  "images": [
    "string"
  ],
  "imageItems": [
    {
      "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "url": "string",
      "isThumbnail": false
    }
  ],
  "amenities": [
    {
      "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "name": "string",
      "iconCode": "string"
    }
  ],
  "courts": [
    {
      "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "facilityId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "categoryId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "categoryName": "string",
      "name": "string",
      "status": "string",
      "defaultPrice": 0,
      "courtType": "string",
      "isIndoor": false,
      "surfaceType": "string",
      "maxPlayers": 0,
      "teamSize": 0
    }
  ],
  "averageRating": 0,
  "reviewCount": 0
}
```

### DELETE `/api/v1/facilities/{id:guid}`

- Quyền: Đăng nhập, role `Owner`
- Mô tả: Chủ sân đóng (xóa mềm) cơ sở. Bị chặn khi còn đơn đặt sắp tới hoặc giải đấu chưa kết thúc. Sân con và các ca tương lai chưa đặt bị xóa theo; lịch sử đặt sân, đánh giá được giữ lại
- Response: `data`:

Object ẩn danh (tên field viết camelCase):

```csharp
new { FacilityId = facilityId, RemovedCourts = removedCourts, RemovedFutureSlots = removedSlots }
```

### POST `/api/v1/facilities/{id:guid}/images`

- Quyền: Đăng nhập, role `Owner`
- Mô tả: Tải ảnh cơ sở lên (multipart/form-data, field "files", nhiều ảnh; JPG/PNG/WEBP, mỗi ảnh tối đa 5MB, tối đa 10 ảnh / cơ sở). Cơ sở chưa có ảnh đại diện thì ảnh đầu tiên được chọn làm ảnh đại diện
- Form-data: `files` (file)
- Response `data` (`List<FacilityImageResponse>`):

```json
[
  {
    "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
    "url": "string",
    "isThumbnail": false
  }
]
```

### DELETE `/api/v1/facilities/{id:guid}/images/{imageId:guid}`

- Quyền: Đăng nhập, role `Owner`
- Mô tả: Xóa 1 ảnh của cơ sở (xóa ảnh đại diện thì ảnh kế tiếp được chọn làm ảnh đại diện)
- Response `data` (`List<FacilityImageResponse>`):

```json
[
  {
    "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
    "url": "string",
    "isThumbnail": false
  }
]
```

### PATCH `/api/v1/facilities/{id:guid}/images/{imageId:guid}/thumbnail`

- Quyền: Đăng nhập, role `Owner`
- Mô tả: Đặt ảnh đại diện cho cơ sở
- Response `data` (`List<FacilityImageResponse>`):

```json
[
  {
    "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
    "url": "string",
    "isThumbnail": false
  }
]
```

### PUT `/api/v1/facilities/{id:guid}/amenities`

- Quyền: Đăng nhập, role `Owner`
- Mô tả: Cập nhật danh sách tiện ích của cơ sở (thay thế toàn bộ)
- Body (`UpdateFacilityAmenitiesRequest`):

```json
{
  "amenityIds": [
    "3fa85f64-5717-4562-b3fc-2c963f66afa6"
  ]
}
```
- Response `data` (`List<AmenityResponse>`):

```json
[
  {
    "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
    "name": "string",
    "iconCode": "string"
  }
]
```

### GET `/api/v1/facilities/{id:guid}/slots`

- Quyền: Đăng nhập, role `Owner,Admin`
- Mô tả: Lịch trong ngày của toàn bộ sân con thuộc cơ sở (ngày theo giờ Việt Nam, mặc định hôm nay), kèm thông tin đơn / khách của từng ca đã đặt
- Query: `date` (DateTime?)
- Response `data` (`FacilityCalendarResponse`):

```json
{
  "facilityId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "facilityName": "string",
  "date": "2026-10-22T08:00:00Z",
  "totalSlots": 0,
  "bookedSlots": 0,
  "availableSlots": 0,
  "lockedSlots": 0,
  "reservedSlots": 0,
  "courts": [
    {
      "courtId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "courtName": "string",
      "sportName": "string",
      "status": "string",
      "slots": [
        {
          "bookingId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
          "bookingStatus": "string",
          "customerName": "string",
          "customerPhone": "string",
          "isWalkIn": false,
          "tournamentId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
          "tournamentName": "string",
          "matchId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
          "matchName": "string",
          "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
          "courtId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
          "startTime": "2026-10-22T08:00:00Z",
          "endTime": "2026-10-22T08:00:00Z",
          "price": 0,
          "status": "string",
          "isPast": false,
          "isBookable": false
        }
      ]
    }
  ]
}
```

### GET `/api/v1/facilities/{id:guid}/slots/range`

- Quyền: Đăng nhập, role `Owner,Admin`
- Mô tả: Lịch nhiều ngày (dạng tuần) của cơ sở: from / to theo giờ Việt Nam, mặc định 7 ngày từ hôm nay, tối đa 31 ngày
- Query: `from` (DateTime?), `to` (DateTime?)
- Response `data` (`FacilityCalendarRangeResponse`):

```json
{
  "facilityId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "facilityName": "string",
  "from": "2026-10-22T08:00:00Z",
  "to": "2026-10-22T08:00:00Z",
  "totalSlots": 0,
  "bookedSlots": 0,
  "availableSlots": 0,
  "lockedSlots": 0,
  "reservedSlots": 0,
  "days": [
    {
      "facilityId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "facilityName": "string",
      "date": "2026-10-22T08:00:00Z",
      "totalSlots": 0,
      "bookedSlots": 0,
      "availableSlots": 0,
      "lockedSlots": 0,
      "reservedSlots": 0,
      "courts": [
        {
          "courtId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
          "courtName": "string",
          "sportName": "string",
          "status": "string",
          "slots": [
            {
              "bookingId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
              "bookingStatus": "string",
              "customerName": "string",
              "customerPhone": "string",
              "isWalkIn": false,
              "tournamentId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
              "tournamentName": "string",
              "matchId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
              "matchName": "string",
              "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
              "courtId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
              "startTime": "2026-10-22T08:00:00Z",
              "endTime": "2026-10-22T08:00:00Z",
              "price": 0,
              "status": "string",
              "isPast": false,
              "isBookable": false
            }
          ]
        }
      ]
    }
  ]
}
```

### GET `/api/v1/facilities/{id:guid}/availability`

- Quyền: Công khai
- Mô tả: Lịch trống của mọi sân con trong cơ sở theo ngày (giờ Việt Nam, mặc định hôm nay) để người chơi chọn sân. Lọc môn bằng categoryId. Mỗi ca có isBookable = đặt được ngay
- Query: `date` (DateTime?), `categoryId` (Guid?)
- Response `data` (`FacilityAvailabilityResponse`):

```json
{
  "facilityId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "facilityName": "string",
  "date": "2026-10-22T08:00:00Z",
  "openTime": "08:00:00",
  "closeTime": "08:00:00",
  "availableSlots": 0,
  "courts": [
    {
      "courtId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "courtName": "string",
      "categoryId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "sportName": "string",
      "status": "string",
      "defaultPrice": 0,
      "isBookable": false,
      "availableSlots": 0,
      "slots": [
        {
          "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
          "courtId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
          "startTime": "2026-10-22T08:00:00Z",
          "endTime": "2026-10-22T08:00:00Z",
          "price": 0,
          "status": "string",
          "isPast": false,
          "isBookable": false
        }
      ]
    }
  ]
}
```

### POST `/api/v1/facilities/{id:guid}/slots/generate`

- Quyền: Đăng nhập, role `Owner`
- Mô tả: Sinh ca cho nhiều sân con cùng lúc (courtIds bỏ trống = mọi sân con đang dùng). Tham số giống sinh ca 1 sân; Price bỏ trống = giá mặc định của từng sân con. Trả kết quả theo từng sân con
- Body (`GenerateFacilitySlotsRequest`):

```json
{
  "courtIds": [
    "3fa85f64-5717-4562-b3fc-2c963f66afa6"
  ],
  "dateFrom": "2026-10-22T08:00:00Z",
  "dateTo": "2026-10-22T08:00:00Z",
  "openTime": "08:00:00",
  "closeTime": "08:00:00",
  "durationMinutes": 0,
  "price": 0,
  "priceRules": [
    {
      "daysOfWeek": [
        0
      ],
      "startTime": "08:00:00",
      "endTime": "08:00:00",
      "price": 0
    }
  ]
}
```
- Response `data` (`List<FacilityGenerateResultItem>`):

```json
[
  {
    "courtId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
    "courtName": "string",
    "success": false,
    "message": "string",
    "createdSlots": 0,
    "updatedSlots": 0,
    "skippedSlots": 0,
    "pastSlots": 0
  }
]
```

### PUT `/api/v1/facilities/{id:guid}/slots/bulk`

- Quyền: Đăng nhập, role `Owner`
- Mô tả: Thao tác hàng loạt trên ca chưa bắt đầu: action = LOCK (khóa ca trống, vd nghỉ lễ / bảo trì), UNLOCK (mở lại ca đã khóa), SET_PRICE (đổi giá ca chưa đặt, vd giờ vàng / cuối tuần). Lọc theo courtIds (bỏ trống = mọi sân con), khoảng ngày, khung giờ, thứ. Ca đã có khách đặt luôn được giữ nguyên
- Body (`BulkUpdateSlotsRequest`):

```json
{
  "action": "string",
  "price": 0,
  "courtIds": [
    "3fa85f64-5717-4562-b3fc-2c963f66afa6"
  ],
  "dateFrom": "2026-10-22T08:00:00Z",
  "dateTo": "2026-10-22T08:00:00Z",
  "startTime": "08:00:00",
  "endTime": "08:00:00",
  "daysOfWeek": [
    0
  ]
}
```
- Response `data` (`BulkSlotResultResponse`):

```json
{
  "matchedSlots": 0,
  "affectedSlots": 0,
  "skippedSlots": 0
}
```

### POST `/api/v1/facilities/{id:guid}/slots/bulk-delete`

- Quyền: Đăng nhập, role `Owner`
- Mô tả: Xóa hàng loạt các ca chưa bắt đầu và chưa có người đặt (vd sinh nhầm). Bộ lọc giống bulk
- Body (`BulkSlotFilterRequest`):

```json
{
  "courtIds": [
    "3fa85f64-5717-4562-b3fc-2c963f66afa6"
  ],
  "dateFrom": "2026-10-22T08:00:00Z",
  "dateTo": "2026-10-22T08:00:00Z",
  "startTime": "08:00:00",
  "endTime": "08:00:00",
  "daysOfWeek": [
    0
  ]
}
```
- Response `data` (`BulkSlotResultResponse`):

```json
{
  "matchedSlots": 0,
  "affectedSlots": 0,
  "skippedSlots": 0
}
```

## FacilityReviewController

_Đánh giá cơ sở thể thao (Player). Danh sách review công khai của 1 sân: GET /api/v1/facilities/{facilityId}/reviews_

### GET `/api/v1/facility-reviews/eligibility`

- Quyền: Đăng nhập
- Mô tả: Kiểm tra user hiện tại có được đánh giá 1 lượt chơi không (đã check-in và check-out, lượt chơi chưa đánh giá, không phải chủ sân)
- Query: đúng 1 trong `bookingId` | `lfgCardId` | `tournamentId` (Guid)
- Response `data` (`FacilityReviewEligibilityResponse`):

```json
{
  "canReview": false,
  "reason": "string",
  "existingReviewId": "3fa85f64-5717-4562-b3fc-2c963f66afa6"
}
```

### POST `/api/v1/facility-reviews`

- Quyền: Đăng nhập
- Mô tả: Tạo đánh giá sân cho 1 lượt chơi đã check-out (1-5 sao, nội dung tối đa 1000 ký tự). Truyền đúng 1 trong bookingId / lfgCardId / tournamentId; mỗi lượt chơi chỉ được đánh giá 1 lần
- Body (`CreateFacilityReviewRequest`):

```json
{
  "bookingId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "lfgCardId": null,
  "tournamentId": null,
  "rating": 0,
  "comment": "string"
}
```
- Response `data` (`MyFacilityReviewResponse`):

```json
{
  "facilityId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "facilityName": "string",
  "facilityAddress": "string",
  "facilityThumbnailUrl": "string",
  "isHidden": false,
  "hiddenReason": "string",
  "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "userId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "userFullName": "string",
  "userAvatarUrl": "string",
  "rating": 0,
  "comment": "string",
  "createdAt": "2026-10-22T08:00:00Z",
  "ownerReply": "string",
  "repliedAt": "2026-10-22T08:00:00Z",
  "courtName": "string",
  "tournamentName": null,
  "playedAt": "2026-10-22T08:00:00Z",
  "bookingId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "lfgCardId": null,
  "tournamentId": null,
  "courtId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "editedAt": null,
  "editableUntil": "2026-10-24T08:00:00Z"
}
```

### GET `/api/v1/facility-reviews/my-reviews`

- Quyền: Đăng nhập
- Mô tả: Danh sách đánh giá của tôi (có phân trang)
- Query: `page` (Int32), `pageSize` (Int32)
- Response `data` (`PagedResponse<MyFacilityReviewResponse>`):

```json
{
  "page": 0,
  "pageSize": 0,
  "totalItems": 0,
  "totalPages": 0,
  "items": [
    {
      "facilityId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "facilityName": "string",
      "facilityAddress": "string",
      "facilityThumbnailUrl": "string",
      "isHidden": false,
      "hiddenReason": "string",
      "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "userId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "userFullName": "string",
      "userAvatarUrl": "string",
      "rating": 0,
      "comment": "string",
      "createdAt": "2026-10-22T08:00:00Z",
      "ownerReply": "string",
      "repliedAt": "2026-10-22T08:00:00Z",
      "courtName": "string",
      "tournamentName": null,
      "playedAt": "2026-10-22T08:00:00Z",
      "bookingId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "lfgCardId": null,
      "tournamentId": null,
      "courtId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "editedAt": null,
      "editableUntil": "2026-10-24T08:00:00Z"
    }
  ]
}
```

### GET `/api/v1/facility-reviews/{reviewId:guid}`

- Quyền: Công khai
- Mô tả: Xem chi tiết 1 đánh giá
- Response `data` (`MyFacilityReviewResponse`):

```json
{
  "facilityId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "facilityName": "string",
  "facilityAddress": "string",
  "facilityThumbnailUrl": "string",
  "isHidden": false,
  "hiddenReason": "string",
  "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "userId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "userFullName": "string",
  "userAvatarUrl": "string",
  "rating": 0,
  "comment": "string",
  "createdAt": "2026-10-22T08:00:00Z",
  "ownerReply": "string",
  "repliedAt": "2026-10-22T08:00:00Z",
  "courtName": "string",
  "tournamentName": null,
  "playedAt": "2026-10-22T08:00:00Z",
  "bookingId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "lfgCardId": null,
  "tournamentId": null,
  "courtId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "editedAt": null,
  "editableUntil": "2026-10-24T08:00:00Z"
}
```

### PUT `/api/v1/facility-reviews/{reviewId:guid}`

- Quyền: Đăng nhập
- Mô tả: Sửa đánh giá của chính mình (gửi field nào thì sửa field đó). Chỉ được sửa 1 lần, trong 48 giờ từ lúc đánh giá
- Body (`UpdateFacilityReviewRequest`):

```json
{
  "rating": 0,
  "comment": "string"
}
```
- Response `data` (`MyFacilityReviewResponse`):

```json
{
  "facilityId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "facilityName": "string",
  "facilityAddress": "string",
  "facilityThumbnailUrl": "string",
  "isHidden": false,
  "hiddenReason": "string",
  "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "userId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "userFullName": "string",
  "userAvatarUrl": "string",
  "rating": 0,
  "comment": "string",
  "createdAt": "2026-10-22T08:00:00Z",
  "ownerReply": "string",
  "repliedAt": "2026-10-22T08:00:00Z",
  "courtName": "string",
  "tournamentName": null,
  "playedAt": "2026-10-22T08:00:00Z",
  "bookingId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "lfgCardId": null,
  "tournamentId": null,
  "courtId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "editedAt": null,
  "editableUntil": "2026-10-24T08:00:00Z"
}
```

### DELETE `/api/v1/facility-reviews/{reviewId:guid}`

- Quyền: Đăng nhập
- Mô tả: Xóa đánh giá (chủ review hoặc Admin gỡ đánh giá vi phạm)
- Response: `data`: luôn `null` (chỉ cần xem `statusCode` / `message`)

## FairPlayController

_Fair Play của người chơi: điểm, lịch sử điểm, trận đang chờ đánh giá. Gửi đánh giá: POST /api/v1/reviews/fair-play_

### GET `/api/v1/fair-play/me`

- Quyền: Đăng nhập
- Mô tả: Điểm Fair Play hiện tại, mức tối thiểu để chơi LFG và lịch sử cộng / trừ điểm (mới nhất trước)
- Query: `page` (Int32), `pageSize` (Int32)
- Response `data` (`FairPlayHistoryResponse`):

```json
{
  "fairPlayScore": 0,
  "minClaimScore": 0,
  "recoveryCap": 0,
  "isLfgBlocked": false,
  "claimBanReason": "string",
  "claimBannedUntil": "2026-10-22T08:00:00Z",
  "ratingCount": 0,
  "averageRating": 0,
  "history": {
    "page": 0,
    "pageSize": 0,
    "totalItems": 0,
    "totalPages": 0,
    "items": [
      {
        "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
        "delta": 0,
        "scoreAfter": 0,
        "source": "string",
        "reason": "string",
        "referenceId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
        "createdAt": "2026-10-22T08:00:00Z"
      }
    ]
  }
}
```

### GET `/api/v1/fair-play/pending-ratings`

- Quyền: Đăng nhập
- Mô tả: Các trận tôi đã check-in, còn trong hạn đánh giá, kèm những người chơi cùng tôi chưa đánh giá
- Response `data` (`List<PendingRatingResponse>`):

```json
[
  {
    "contextId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
    "contextType": "string",
    "facilityName": "string",
    "courtName": "string",
    "sportName": "string",
    "startTime": "2026-10-22T08:00:00Z",
    "endTime": "2026-10-22T08:00:00Z",
    "ratingDeadline": "2026-10-22T08:00:00Z",
    "players": [
      {
        "userId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
        "fullName": "string",
        "avatarUrl": "string"
      }
    ]
  }
]
```

## LfgController

_LFG - Ghép kèo: chủ kèo đặt sân và tìm thêm người chơi; người chơi trả phần tiền của mình qua ví_

### GET `/api/v1/lfgs`

- Quyền: Công khai
- Mô tả: Danh sách kèo đang mở (còn suất, chưa tới giờ). Lọc: categoryId, keyword (tên sân / khu vực / mô tả), lat + lng + radiusKm (gần tôi), fromTime / toTime, skillLevelTag, maxPricePerPerson. sortBy: soonest (mặc định) | nearest | price_asc | newest. Có phân trang
- Query: `categoryId` (Guid?), `keyword` (String), `lat` (Double?), `lng` (Double?), `radiusKm` (Double?), `fromTime` (DateTimeOffset?), `toTime` (DateTimeOffset?), `skillLevelTag` (String), `maxPricePerPerson` (Decimal?), `sideSize` (Int32?), `minRemainingSlots` (Int32?), `sortBy` (String), `page` (Int32), `pageSize` (Int32)
- Response `data` (`PagedResponse<LfgCardSummaryResponse>`):

```json
{
  "page": 0,
  "pageSize": 0,
  "totalItems": 0,
  "totalPages": 0,
  "items": [
    {
      "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "bookingId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "hostId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "hostName": "string",
      "hostAvatarUrl": "string",
      "hostFairPlayScore": 0,
      "facilityId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "facilityName": "string",
      "facilityAddress": "string",
      "latitude": 0,
      "longitude": 0,
      "distanceKm": 0,
      "courtId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "courtName": "string",
      "sportCategoryId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "sportName": "string",
      "startTime": "2026-10-22T08:00:00Z",
      "endTime": "2026-10-22T08:00:00Z",
      "skillLevelTag": "string",
      "description": "string",
      "totalSlots": 0,
      "remainingSlots": 0,
      "sideSize": 0,
      "format": "string",
      "pricePerPerson": 0,
      "requireApproval": false,
      "status": "string",
      "isStarted": false,
      "lockAt": "2026-10-22T08:00:00Z",
      "isLocked": false,
      "createdAt": "2026-10-22T08:00:00Z"
    }
  ]
}
```

### GET `/api/v1/lfgs/my-cards`

- Quyền: Đăng nhập
- Mô tả: Kèo tôi tạo. status: OPEN | FILLED | CANCELLED (bỏ trống = tất cả)
- Query: `status` (String)
- Response `data` (`IEnumerable<LfgCardSummaryResponse>`):

```json
[
  {
    "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
    "bookingId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
    "hostId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
    "hostName": "string",
    "hostAvatarUrl": "string",
    "hostFairPlayScore": 0,
    "facilityId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
    "facilityName": "string",
    "facilityAddress": "string",
    "latitude": 0,
    "longitude": 0,
    "distanceKm": 0,
    "courtId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
    "courtName": "string",
    "sportCategoryId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
    "sportName": "string",
    "startTime": "2026-10-22T08:00:00Z",
    "endTime": "2026-10-22T08:00:00Z",
    "skillLevelTag": "string",
    "description": "string",
    "totalSlots": 0,
    "remainingSlots": 0,
    "sideSize": 0,
    "format": "string",
    "pricePerPerson": 0,
    "requireApproval": false,
    "status": "string",
    "isStarted": false,
    "lockAt": "2026-10-22T08:00:00Z",
    "isLocked": false,
    "createdAt": "2026-10-22T08:00:00Z"
  }
]
```

### GET `/api/v1/lfgs/joined`

- Quyền: Đăng nhập
- Mô tả: Kèo tôi đã tham gia / xin tham gia. status: PENDING | ACCEPTED | REJECTED | LEFT | REMOVED | CANCELLED
- Query: `status` (String)
- Response `data` (`IEnumerable<LfgJoinedCardResponse>`):

```json
[
  {
    "myStatus": "string",
    "myPaymentStatus": "string",
    "myAmountPaid": 0,
    "mySettledAt": "2026-10-22T08:00:00Z",
    "myIsCheckedIn": false,
    "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
    "bookingId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
    "hostId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
    "hostName": "string",
    "hostAvatarUrl": "string",
    "hostFairPlayScore": 0,
    "facilityId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
    "facilityName": "string",
    "facilityAddress": "string",
    "latitude": 0,
    "longitude": 0,
    "distanceKm": 0,
    "courtId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
    "courtName": "string",
    "sportCategoryId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
    "sportName": "string",
    "startTime": "2026-10-22T08:00:00Z",
    "endTime": "2026-10-22T08:00:00Z",
    "skillLevelTag": "string",
    "description": "string",
    "totalSlots": 0,
    "remainingSlots": 0,
    "sideSize": 0,
    "format": "string",
    "pricePerPerson": 0,
    "requireApproval": false,
    "status": "string",
    "isStarted": false,
    "lockAt": "2026-10-22T08:00:00Z",
    "isLocked": false,
    "createdAt": "2026-10-22T08:00:00Z"
  }
]
```

### GET `/api/v1/lfgs/{cardId:guid}`

- Quyền: Công khai
- Mô tả: Chi tiết kèo: sân, giờ, chủ kèo, người tham gia, số suất còn lại, giá mỗi người. Chủ kèo thấy thêm người đang chờ duyệt / đã rời
- Response `data` (`LfgCardDetailResponse`):

```json
{
  "bookingTotalAmount": 0,
  "acceptedCount": 0,
  "pendingCount": 0,
  "cancelledAt": "2026-10-22T08:00:00Z",
  "cancelReason": "string",
  "isHost": false,
  "myStatus": "string",
  "participants": [
    {
      "userId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "fullName": "string",
      "avatarUrl": "string",
      "fairPlayScore": 0,
      "status": "string",
      "paymentStatus": "string",
      "amountPaid": 0,
      "settledAt": "2026-10-22T08:00:00Z",
      "isCheckedIn": false,
      "joinedAt": "2026-10-22T08:00:00Z",
      "side": "string",
      "invitedById": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "invitedByName": "string",
      "paidById": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "paidByName": "string",
      "inviteExpiresAt": "2026-10-22T08:00:00Z"
    }
  ],
  "invitedCount": 0,
  "remainingSideA": 0,
  "remainingSideB": 0,
  "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "bookingId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "hostId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "hostName": "string",
  "hostAvatarUrl": "string",
  "hostFairPlayScore": 0,
  "facilityId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "facilityName": "string",
  "facilityAddress": "string",
  "latitude": 0,
  "longitude": 0,
  "distanceKm": 0,
  "courtId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "courtName": "string",
  "sportCategoryId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "sportName": "string",
  "startTime": "2026-10-22T08:00:00Z",
  "endTime": "2026-10-22T08:00:00Z",
  "skillLevelTag": "string",
  "description": "string",
  "totalSlots": 0,
  "remainingSlots": 0,
  "sideSize": 0,
  "format": "string",
  "pricePerPerson": 0,
  "requireApproval": false,
  "status": "string",
  "isStarted": false,
  "lockAt": "2026-10-22T08:00:00Z",
  "isLocked": false,
  "createdAt": "2026-10-22T08:00:00Z"
}
```

### POST `/api/v1/lfgs`

- Quyền: Đăng nhập
- Mô tả: Tạo kèo: hệ thống đặt ca sân (trừ 100% tiền sân từ ví chủ kèo) rồi mở kèo tìm người. pricePerPerson bỏ trống = chia đều tiền sân cho (slotsNeeded + chủ kèo)
- Body (`CreateLfgRequest`):

```json
{
  "courtSlotId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "slotsNeeded": 0,
  "sideSize": 0,
  "friendIds": [
    "3fa85f64-5717-4562-b3fc-2c963f66afa6"
  ],
  "friendPayMode": "string",
  "pricePerPerson": 0,
  "skillLevelTag": "string",
  "description": "string",
  "requireApproval": false
}
```
- Response `data` (`LfgCardDetailResponse`):

```json
{
  "bookingTotalAmount": 0,
  "acceptedCount": 0,
  "pendingCount": 0,
  "cancelledAt": "2026-10-22T08:00:00Z",
  "cancelReason": "string",
  "isHost": false,
  "myStatus": "string",
  "participants": [
    {
      "userId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "fullName": "string",
      "avatarUrl": "string",
      "fairPlayScore": 0,
      "status": "string",
      "paymentStatus": "string",
      "amountPaid": 0,
      "settledAt": "2026-10-22T08:00:00Z",
      "isCheckedIn": false,
      "joinedAt": "2026-10-22T08:00:00Z",
      "side": "string",
      "invitedById": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "invitedByName": "string",
      "paidById": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "paidByName": "string",
      "inviteExpiresAt": "2026-10-22T08:00:00Z"
    }
  ],
  "invitedCount": 0,
  "remainingSideA": 0,
  "remainingSideB": 0,
  "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "bookingId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "hostId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "hostName": "string",
  "hostAvatarUrl": "string",
  "hostFairPlayScore": 0,
  "facilityId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "facilityName": "string",
  "facilityAddress": "string",
  "latitude": 0,
  "longitude": 0,
  "distanceKm": 0,
  "courtId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "courtName": "string",
  "sportCategoryId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "sportName": "string",
  "startTime": "2026-10-22T08:00:00Z",
  "endTime": "2026-10-22T08:00:00Z",
  "skillLevelTag": "string",
  "description": "string",
  "totalSlots": 0,
  "remainingSlots": 0,
  "sideSize": 0,
  "format": "string",
  "pricePerPerson": 0,
  "requireApproval": false,
  "status": "string",
  "isStarted": false,
  "lockAt": "2026-10-22T08:00:00Z",
  "isLocked": false,
  "createdAt": "2026-10-22T08:00:00Z"
}
```

### PUT `/api/v1/lfgs/{cardId:guid}`

- Quyền: Đăng nhập
- Mô tả: Sửa kèo: tổng số người cần (không nhỏ hơn số người đã vào), trình độ, mô tả, bật/tắt duyệt
- Body (`UpdateLfgRequest`):

```json
{
  "totalSlots": 0,
  "skillLevelTag": "string",
  "description": "string",
  "requireApproval": false
}
```
- Response `data` (`LfgCardDetailResponse`):

```json
{
  "bookingTotalAmount": 0,
  "acceptedCount": 0,
  "pendingCount": 0,
  "cancelledAt": "2026-10-22T08:00:00Z",
  "cancelReason": "string",
  "isHost": false,
  "myStatus": "string",
  "participants": [
    {
      "userId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "fullName": "string",
      "avatarUrl": "string",
      "fairPlayScore": 0,
      "status": "string",
      "paymentStatus": "string",
      "amountPaid": 0,
      "settledAt": "2026-10-22T08:00:00Z",
      "isCheckedIn": false,
      "joinedAt": "2026-10-22T08:00:00Z",
      "side": "string",
      "invitedById": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "invitedByName": "string",
      "paidById": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "paidByName": "string",
      "inviteExpiresAt": "2026-10-22T08:00:00Z"
    }
  ],
  "invitedCount": 0,
  "remainingSideA": 0,
  "remainingSideB": 0,
  "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "bookingId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "hostId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "hostName": "string",
  "hostAvatarUrl": "string",
  "hostFairPlayScore": 0,
  "facilityId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "facilityName": "string",
  "facilityAddress": "string",
  "latitude": 0,
  "longitude": 0,
  "distanceKm": 0,
  "courtId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "courtName": "string",
  "sportCategoryId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "sportName": "string",
  "startTime": "2026-10-22T08:00:00Z",
  "endTime": "2026-10-22T08:00:00Z",
  "skillLevelTag": "string",
  "description": "string",
  "totalSlots": 0,
  "remainingSlots": 0,
  "sideSize": 0,
  "format": "string",
  "pricePerPerson": 0,
  "requireApproval": false,
  "status": "string",
  "isStarted": false,
  "lockAt": "2026-10-22T08:00:00Z",
  "isLocked": false,
  "createdAt": "2026-10-22T08:00:00Z"
}
```

### POST `/api/v1/lfgs/{cardId:guid}/cancel`

- Quyền: Đăng nhập
- Mô tả: Chủ kèo tự hủy kèo khi kèo chưa chốt (trước 48 giờ so với giờ chơi): hoàn 100% cho người tham gia và 100% tiền sân, chủ kèo bị trừ 10 điểm Fair Play. Kèo đã chốt (từ 48 giờ trở xuống): vẫn hủy bằng endpoint này (không còn bỏ phiếu); người tham gia được hoàn 100% và nhận thêm bồi thường = 50% tiền sân chia đều cho những người tự trả tiền suất của mình (người được trả hộ không nhận phần chia), chủ kèo bị trừ 20 điểm Fair Play
- Body (`CancelLfgRequest`):

```json
{
  "reason": "string"
}
```
- Response: `data`:

Object ẩn danh (tên field viết camelCase):

```csharp
new
{
    lfgCardId = card.Id, refundedParticipants = result?.RefundedCount ?? 0, totalRefundedToParticipants = result?.TotalRefunded ?? 0,
    hostRefund, isLocked = locked, compensationTotal = compensation, compensationPerJoiner = share, fairPlayPenalty = penalty
}
```

### POST `/api/v1/lfgs/{cardId:guid}/participants/{userId:guid}/approve`

- Quyền: Đăng nhập
- Mô tả: Duyệt người chơi đang chờ (kèo bật duyệt): trừ tiền người chơi và cấp vé QR
- Response: `data`:

Object ẩn danh (tên field viết camelCase):

```csharp
new { remainingSlots = card.SlotsNeeded }
```

### POST `/api/v1/lfgs/{cardId:guid}/participants/{userId:guid}/reject`

- Quyền: Đăng nhập
- Mô tả: Từ chối người chơi đang chờ duyệt
- Response: `data`: luôn `null` (chỉ cần xem `statusCode` / `message`)

### DELETE `/api/v1/lfgs/{cardId:guid}/participants/{userId:guid}`

- Quyền: Đăng nhập
- Mô tả: Chủ kèo loại người chơi đã vào kèo (hoàn 100% tiền, mở lại 1 suất)
- Response: `data`: luôn `null` (chỉ cần xem `statusCode` / `message`)

### POST `/api/v1/lfgs/{cardId:guid}/claim`

- Quyền: Đăng nhập
- Mô tả: Nhận suất trong kèo (body không bắt buộc). Có thể kéo theo bạn bè (friendIds): friendPayMode SELF = mỗi bạn tự xác nhận và trả trong 24 giờ; PAYER = bạn trả hộ cả nhóm. Kèo đối kháng chọn phe A / B (side). Kèo không cần duyệt: trừ tiền ngay và có vé QR. Kèo cần duyệt: gửi yêu cầu cho cả nhóm, chỉ trừ tiền khi chủ kèo duyệt
- Body (`ClaimLfgRequest`):

```json
{
  "friendIds": [
    "3fa85f64-5717-4562-b3fc-2c963f66afa6"
  ],
  "friendPayMode": "string",
  "side": "string"
}
```
- Response: `data`:

Object ẩn danh (tên field viết camelCase):

```csharp
new {
        lfgCardId = card.Id, status = participant.Status.ToString(), amountPaid = participant.AmountPaid, side,
        groupSize, friendPayMode = friendIds.Count > 0 ? payMode : null, remainingSlots = card.SlotsNeeded
    }
```

### POST `/api/v1/lfgs/{cardId:guid}/invitation/accept`

- Quyền: Đăng nhập
- Mô tả: Người được mời đi cùng xác nhận vào kèo: tạm giữ phần tiền của mình và nhận vé QR
- Response: `data`:

Object ẩn danh (tên field viết camelCase):

```csharp
new { lfgCardId = cardId, status = participant.Status.ToString(), amountPaid = participant.AmountPaid, side = participant.Side }
```

### POST `/api/v1/lfgs/{cardId:guid}/invitation/decline`

- Quyền: Đăng nhập
- Mô tả: Người được mời đi cùng từ chối: suất giữ chỗ được mở lại cho người khác
- Response: `data`: luôn `null` (chỉ cần xem `statusCode` / `message`)

### DELETE `/api/v1/lfgs/{cardId:guid}/group/{friendId:guid}`

- Quyền: Đăng nhập
- Mô tả: Người đã mời bạn bè (chủ kèo hoặc người nhận nhiều suất) bỏ bớt một người trong nhóm của mình: đang chờ xác nhận thì hủy lời mời; đã vào thì hoàn tiền (cho người trả hộ hoặc cho chính người đó)
- Response: `data`: luôn `null` (chỉ cần xem `statusCode` / `message`)

### POST `/api/v1/lfgs/{cardId:guid}/leave`

- Quyền: Đăng nhập
- Mô tả: Hủy suất (bắt buộc lý do: chọn từ GET /cancel-reasons hoặc tự nhập), hoặc rút yêu cầu đang chờ duyệt / từ chối lời mời. Kèo chưa chốt (trước 48 giờ): hoàn 100%, suất được mở lại. Kèo đã chốt: không hoàn tiền (tiền chuyển cho chủ kèo); trong 24 giờ trước giờ chơi còn bị trừ 10 điểm Fair Play
- Body (`LeaveLfgRequest`):

```json
{
  "reason": "string"
}
```
- Response: `data`: luôn `null` (chỉ cần xem `statusCode` / `message`)

### GET `/api/v1/lfgs/cancel-reasons`

- Quyền: Công khai
- Mô tả: Lý do hủy có sẵn (hủy suất, xin hủy kèo)
- Response `data` (`IReadOnlyList<String>`):

```json
[
  "string"
]
```

### ~~Yêu cầu hủy kèo + bỏ phiếu~~ (Removed)

> **Deprecated / Removed.** Các endpoint sau đã bị gỡ, không còn route nào trong backend (gọi sẽ nhận 404):
> - ~~`POST /api/v1/lfgs/{cardId:guid}/cancel-requests`~~
> - ~~`GET /api/v1/lfgs/{cardId:guid}/cancel-requests/latest`~~
> - ~~`POST /api/v1/lfgs/{cardId:guid}/cancel-requests/{requestId:guid}/vote`~~
>
> Chủ kèo hủy kèo (cả trước và sau mốc chốt) chỉ dùng `POST /api/v1/lfgs/{cardId:guid}/cancel`. Bảng `LfgCancelRequests` / `LfgCancelVotes` vẫn còn trong DB (dữ liệu cũ) nhưng không còn được đọc / ghi.

### GET `/api/v1/lfgs/{cardId:guid}/qr-ticket`

- Quyền: Đăng nhập
- Mô tả: Vé QR check-in của người tham gia kèo (chủ kèo dùng vé của đơn đặt sân)
- Response `data` (`LfgQrTicketResponse`):

```json
{
  "lfgCardId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "qrCode": "string",
  "facilityName": "string",
  "courtName": "string",
  "startTime": "2026-10-22T08:00:00Z",
  "endTime": "2026-10-22T08:00:00Z",
  "isCheckedIn": false
}
```

## MasterDataController

### GET `/api/v1/master-data/sports`

- Quyền: Công khai
- Response `data` (`IEnumerable<SportCategoryResponse>`):

```json
[
  {
    "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
    "name": "string",
    "rulesDescription": "string",
    "scoringRule": "string",
    "scoringMode": "string",
    "defaultSlotMinutes": 0,
    "minTeamSize": 0,
    "maxTeamSize": 0
  }
]
```

### GET `/api/v1/master-data/amenities`

- Quyền: Công khai
- Response `data` (`IEnumerable<AmenityResponse>`):

```json
[
  {
    "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
    "name": "string",
    "iconCode": "string"
  }
]
```

## MatchController

### GET `/api/v1/matches/{matchId:guid}`

- Quyền: Công khai
- Mô tả: Xem chi tiết trận đấu (đối thủ, tỉ số các hiệp, sân đấu, người chiến thắng)
- Response: `data`:

`List<MatchDetailResponse>`:

```json
[
  {
    "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
    "tournamentId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
    "tournamentName": "string",
    "sportName": "string",
    "matchIndex": 0,
    "roundName": "string",
    "status": "string",
    "courtSlotId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
    "startTime": "2026-10-22T08:00:00Z",
    "endTime": "2026-10-22T08:00:00Z",
    "courtId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
    "courtName": "string",
    "participant1Id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
    "participant1Name": "string",
    "participant1Avatar": "string",
    "participant1Phone": "string",
    "participant2Id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
    "participant2Name": "string",
    "participant2Avatar": "string",
    "participant2Phone": "string",
    "winnerId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
    "winnerName": "string",
    "scores": [
      {
        "setNumber": 0,
        "scoreP1": 0,
        "scoreP2": 0,
        "isTiebreak": false
      }
    ]
  }
]
```

### PUT `/api/v1/matches/{matchId:guid}/score`

- Quyền: Đăng nhập, role `Owner,Admin`
- Mô tả: Nhập điểm trận đấu và tự động tiến đội thắng lên vòng tiếp theo (dành cho CourtOwner sở hữu cơ sở) Hỗ trợ cả Request Body (nhiều hiệp/sets) hoặc Query Params (1 hiệp) Áp dụng bộ thẩm định luật điểm cho từng môn (Cầu lông max 30 theo BWF, Pickleball, Bóng bàn, Tennis,...)
- Body (`UpdateMatchScoreRequest`):

```json
{
  "sets": [
    {
      "setNumber": 0,
      "scoreP1": 0,
      "scoreP2": 0
    }
  ],
  "scoreP1": 0,
  "scoreP2": 0,
  "winnerId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "tiebreakP1": 0,
  "tiebreakP2": 0
}
```
- Query: `scoreP1` (Int32?), `scoreP2` (Int32?), `winnerId` (Guid?)
- Response: `data`:

Object ẩn danh (tên field viết camelCase):

```csharp
new {
        matchId = match.Id,
        roundName = match.RoundName,
        status = "FINISHED",
        winnerId = actualWinnerId,
        winnerName = winnerStr,
        scoreSummary = $"{p1Str} {outcome.Summary} {p2Str}",
        scoringMode = rules.Mode == SportScoringRules.ScoringMode.Sets ? "SETS" : "TOTAL_SCORE",
        scoreP1 = outcome.ScoreP1,
        scoreP2 = outcome.ScoreP2,
        sets = sets.Select(s => new { s.SetNumber, s.ScoreP1, s.ScoreP2 }),
        tiebreak = hasTiebreak ? new { scoreP1 = request.TiebreakP1, scoreP2 = request.TiebreakP2 } : null,
        isTournamentFinished = (match.MatchIndex == 1)
    }
```

### PUT `/api/v1/matches/{matchId:guid}/assign-court`

- Quyền: Đăng nhập, role `Owner,Admin`
- Mô tả: Phân sân đấu và khung giờ cho trận đấu (CourtSlot)
- Body (`AssignMatchCourtRequest`):

```json
{
  "courtSlotId": "3fa85f64-5717-4562-b3fc-2c963f66afa6"
}
```
- Response: `data`:

Object ẩn danh (tên field viết camelCase):

```csharp
new {
        matchId = match.Id,
        courtSlotId = courtSlot.Id,
        courtName = courtSlot.Court.Name,
        startTime = courtSlot.StartTime,
        endTime = courtSlot.EndTime
    }
```

## NotificationController

_Thông báo của người dùng đang đăng nhập (Player / Owner / Admin dùng chung)_

### GET `/api/v1/notifications`

- Quyền: Đăng nhập
- Mô tả: Thông báo của tôi (mới nhất trước). Lọc: type (BOOKING | LFG | TEAM | TOURNAMENT | REVIEW | COMMUNITY | WALLET | REPORT | SYSTEM), unreadOnly. Mỗi thông báo có referenceType + referenceId để FE mở đúng màn hình
- Query: `type` (String), `unreadOnly` (Boolean), `page` (Int32), `pageSize` (Int32)
- Response `data` (`PagedResponse<NotificationResponse>`):

```json
{
  "page": 0,
  "pageSize": 0,
  "totalItems": 0,
  "totalPages": 0,
  "items": [
    {
      "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "title": "string",
      "body": "string",
      "type": "string",
      "referenceType": "string",
      "referenceId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "isRead": false,
      "readAt": "2026-10-22T08:00:00Z",
      "createdAt": "2026-10-22T08:00:00Z"
    }
  ]
}
```

### POST `/api/v1/notifications/devices`

- Quyền: Đăng nhập
- Mô tả: Số thông báo chưa đọc (tổng và theo từng nhóm) - dùng cho chấm đỏ trên chuông
- Body (`RegisterDeviceTokenRequest`):

```json
{
  "token": "string",
  "platform": "string"
}
```
- Response: `data`: luôn `null` (chỉ cần xem `statusCode` / `message`)

### DELETE `/api/v1/notifications/devices`

- Quyền: Đăng nhập
- Mô tả: Hủy nhận push trên thiết bị (hoặc gửi deviceToken khi gọi POST /api/auth/logout)
- Body (`UnregisterDeviceTokenRequest`):

```json
{
  "token": "string"
}
```
- Response: `data`: luôn `null` (chỉ cần xem `statusCode` / `message`)

### GET `/api/v1/notifications/unread-count`

- Quyền: Đăng nhập
- Response `data` (`UnreadCountResponse`):

```json
{
  "total": 0,
  "byType": {
    "string": 0
  }
}
```

### PUT `/api/v1/notifications/{id:guid}/read`

- Quyền: Đăng nhập
- Mô tả: Đánh dấu một thông báo của tôi là đã đọc
- Response: `data`: luôn `null` (chỉ cần xem `statusCode` / `message`)

### PUT `/api/v1/notifications/read-all`

- Quyền: Đăng nhập
- Mô tả: Đánh dấu tất cả thông báo là đã đọc (truyền type để chỉ đánh dấu một nhóm)
- Query: `type` (String)
- Response: `data`:

Object ẩn danh (tên field viết camelCase):

```csharp
new { updated }
```

### DELETE `/api/v1/notifications/{id:guid}`

- Quyền: Đăng nhập
- Mô tả: Xóa một thông báo của tôi
- Response: `data`: luôn `null` (chỉ cần xem `statusCode` / `message`)

### DELETE `/api/v1/notifications`

- Quyền: Đăng nhập
- Mô tả: Xóa tất cả thông báo đã đọc
- Response: `data`:

Object ẩn danh (tên field viết camelCase):

```csharp
new { deleted }
```

### GET `/api/v1/notifications/settings`

- Quyền: Đăng nhập
- Mô tả: Cài đặt nhận thông báo: nhóm nào đang bật / tắt (BOOKING, WALLET, REPORT, SYSTEM luôn bật)
- Response `data` (`NotificationSettingsResponse`):

```json
{
  "types": [
    {
      "type": "string",
      "enabled": false,
      "mandatory": false
    }
  ]
}
```

### PUT `/api/v1/notifications/settings`

- Quyền: Đăng nhập
- Mô tả: Cập nhật cài đặt: truyền danh sách nhóm muốn tắt (thay toàn bộ cài đặt cũ; gửi [] để bật lại tất cả)
- Body (`UpdateNotificationSettingsRequest`):

```json
{
  "disabledTypes": [
    "string"
  ]
}
```
- Response `data` (`NotificationSettingsResponse`):

```json
{
  "types": [
    {
      "type": "string",
      "enabled": false,
      "mandatory": false
    }
  ]
}
```

## OwnerDashboardController

### GET `/api/v1/owner/dashboard`

- Quyền: Đăng nhập, role `Owner`
- Mô tả: Thống kê kinh doanh của chủ sân trong khoảng ngày (giờ Việt Nam, mặc định 30 ngày gần nhất, tối đa 366 ngày): doanh thu (đơn đã thanh toán + phí hủy, online / tại quầy), số đơn, tỷ lệ hủy, tỷ lệ lấp đầy ca, doanh thu theo ngày / sân con / cơ sở, khung giờ và thứ đông khách. facilityId bỏ trống = gộp mọi cơ sở
- Query: `facilityId` (Guid?), `from` (DateTime?), `to` (DateTime?)
- Response `data` (`OwnerDashboardResponse`):

```json
{
  "facilityId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "from": "2026-10-22T08:00:00Z",
  "to": "2026-10-22T08:00:00Z",
  "totalBookings": 0,
  "completedBookings": 0,
  "checkedInBookings": 0,
  "cancelledBookings": 0,
  "cancellationRate": 0,
  "bookingRevenue": 0,
  "cancellationFeeRevenue": 0,
  "totalRevenue": 0,
  "onlineRevenue": 0,
  "walkInRevenue": 0,
  "sellableSlots": 0,
  "bookedSlots": 0,
  "occupancyRate": 0,
  "averageRating": 0,
  "reviewCount": 0,
  "upcomingTodayBookings": 0,
  "openReports": 0,
  "revenueByDay": [
    {
      "date": "2026-10-22T08:00:00Z",
      "bookings": 0,
      "revenue": 0
    }
  ],
  "revenueByCourt": [
    {
      "courtId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "courtName": "string",
      "facilityName": "string",
      "bookings": 0,
      "revenue": 0,
      "sellableSlots": 0,
      "bookedSlots": 0,
      "occupancyRate": 0
    }
  ],
  "revenueByFacility": [
    {
      "facilityId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "facilityName": "string",
      "bookings": 0,
      "revenue": 0
    }
  ],
  "bookingsByHour": [
    {
      "hour": 0,
      "bookings": 0
    }
  ],
  "bookingsByWeekday": [
    {
      "dayOfWeek": 0,
      "bookings": 0
    }
  ]
}
```

## OwnerFacilityReviewController

_Chủ sân quản lý đánh giá các cơ sở của mình: xem, thống kê, phản hồi_

### GET `/api/v1/owner/facility-reviews`

- Quyền: Đăng nhập, role `Owner`
- Mô tả: Danh sách đánh giá của các cơ sở tôi sở hữu. Lọc: facilityId, rating (1-5), replied (true/false); có phân trang
- Query: `facilityId` (Guid?), `rating` (Int32?), `replied` (Boolean?), `page` (Int32), `pageSize` (Int32)
- Response `data` (`PagedResponse<MyFacilityReviewResponse>`):

```json
{
  "page": 0,
  "pageSize": 0,
  "totalItems": 0,
  "totalPages": 0,
  "items": [
    {
      "facilityId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "facilityName": "string",
      "facilityAddress": "string",
      "facilityThumbnailUrl": "string",
      "isHidden": false,
      "hiddenReason": "string",
      "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "userId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "userFullName": "string",
      "userAvatarUrl": "string",
      "rating": 0,
      "comment": "string",
      "createdAt": "2026-10-22T08:00:00Z",
      "ownerReply": "string",
      "repliedAt": "2026-10-22T08:00:00Z"
    }
  ]
}
```

### GET `/api/v1/owner/facility-reviews/statistics`

- Quyền: Đăng nhập, role `Owner`
- Mô tả: Thống kê đánh giá: điểm trung bình, phân bố số sao, tỷ lệ đã phản hồi, review mới 30 ngày, chi tiết từng cơ sở
- Query: `facilityId` (Guid?)
- Response `data` (`OwnerReviewStatisticsResponse`):

```json
{
  "totalReviews": 0,
  "averageRating": 0,
  "repliedCount": 0,
  "unrepliedCount": 0,
  "replyRate": 0,
  "newReviewsLast30Days": 0,
  "ratingDistribution": {
    "0": 0
  },
  "facilities": [
    {
      "facilityId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "facilityName": "string",
      "totalReviews": 0,
      "averageRating": 0,
      "unrepliedCount": 0,
      "ratingDistribution": {
        "0": 0
      }
    }
  ]
}
```

### POST `/api/v1/owner/facility-reviews/{reviewId:guid}/reply`

- Quyền: Đăng nhập, role `Owner`
- Mô tả: Phản hồi một đánh giá (mỗi đánh giá chỉ có 1 phản hồi)
- Body (`ReplyFacilityReviewRequest`):

```json
{
  "reply": "string"
}
```
- Response `data` (`MyFacilityReviewResponse`):

```json
{
  "facilityId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "facilityName": "string",
  "facilityAddress": "string",
  "facilityThumbnailUrl": "string",
  "isHidden": false,
  "hiddenReason": "string",
  "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "userId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "userFullName": "string",
  "userAvatarUrl": "string",
  "rating": 0,
  "comment": "string",
  "createdAt": "2026-10-22T08:00:00Z",
  "ownerReply": "string",
  "repliedAt": "2026-10-22T08:00:00Z"
}
```

### PUT `/api/v1/owner/facility-reviews/{reviewId:guid}/reply`

- Quyền: Đăng nhập, role `Owner`
- Mô tả: Sửa phản hồi đã gửi
- Body (`ReplyFacilityReviewRequest`):

```json
{
  "reply": "string"
}
```
- Response `data` (`MyFacilityReviewResponse`):

```json
{
  "facilityId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "facilityName": "string",
  "facilityAddress": "string",
  "facilityThumbnailUrl": "string",
  "isHidden": false,
  "hiddenReason": "string",
  "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "userId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "userFullName": "string",
  "userAvatarUrl": "string",
  "rating": 0,
  "comment": "string",
  "createdAt": "2026-10-22T08:00:00Z",
  "ownerReply": "string",
  "repliedAt": "2026-10-22T08:00:00Z"
}
```

### DELETE `/api/v1/owner/facility-reviews/{reviewId:guid}/reply`

- Quyền: Đăng nhập, role `Owner`
- Mô tả: Xóa phản hồi (không xóa được đánh giá của khách)
- Response: `data`: luôn `null` (chỉ cần xem `statusCode` / `message`)

## OwnerVerificationController

_Chủ sân gửi hồ sơ xác minh danh tính (eKYC): ảnh CCCD 2 mặt, ảnh chân dung cầm CCCD. Phải được Admin duyệt mới tạo được cơ sở_

### GET `/api/v1/owner/verification`

- Quyền: Đăng nhập, role `Owner`
- Mô tả: Hồ sơ xác minh gần nhất (null = chưa gửi)
- Response `data` (`OwnerVerificationResponse`):

```json
{
  "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "userId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "accountName": "string",
  "accountEmail": "string",
  "accountPhone": "string",
  "fullName": "string",
  "idNumber": "string",
  "dateOfBirth": "2026-10-22T08:00:00Z",
  "address": "string",
  "idFrontImageUrl": "string",
  "idBackImageUrl": "string",
  "selfieImageUrl": "string",
  "businessLicenseUrl": "string",
  "status": "string",
  "rejectReason": "string",
  "reviewedAt": "2026-10-22T08:00:00Z",
  "createdAt": "2026-10-22T08:00:00Z"
}
```

### POST `/api/v1/owner/verification/images`

- Quyền: Đăng nhập, role `Owner`
- Mô tả: Tải 1 ảnh hồ sơ lên (multipart/form-data, field "file"; JPG/PNG/WEBP, tối đa 5MB), trả về url
- Form-data: `file` (file)
- Response `data` (`UploadImageResponse`):

```json
{
  "url": "string"
}
```

### POST `/api/v1/owner/verification`

- Quyền: Đăng nhập, role `Owner`
- Mô tả: Gửi hồ sơ xác minh (gửi lại được khi bị từ chối)
- Body (`SubmitOwnerVerificationRequest`):

```json
{
  "fullName": "string",
  "idNumber": "string",
  "dateOfBirth": "2026-10-22T08:00:00Z",
  "address": "string",
  "idFrontImageUrl": "string",
  "idBackImageUrl": "string",
  "selfieImageUrl": "string",
  "businessLicenseUrl": "string"
}
```
- Response `data` (`OwnerVerificationResponse`):

```json
{
  "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "userId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "accountName": "string",
  "accountEmail": "string",
  "accountPhone": "string",
  "fullName": "string",
  "idNumber": "string",
  "dateOfBirth": "2026-10-22T08:00:00Z",
  "address": "string",
  "idFrontImageUrl": "string",
  "idBackImageUrl": "string",
  "selfieImageUrl": "string",
  "businessLicenseUrl": "string",
  "status": "string",
  "rejectReason": "string",
  "reviewedAt": "2026-10-22T08:00:00Z",
  "createdAt": "2026-10-22T08:00:00Z"
}
```

## PaymentController

### POST `/api/v1/payments/payos/webhook`

- Quyền: Công khai
- Mô tả: Webhook PayOS (đăng ký URL này trong trang quản lý PayOS). Kiểm tra chữ ký, cộng tiền vào ví khi chuyển khoản thành công
- Response: `data`:

Object ẩn danh (tên field viết camelCase):

```csharp
new { orderCode, amount = tx.Amount }
```

## PromotionController

_Chủ sân mua gói đẩy cơ sở / giải đấu lên đầu danh sách (trả bằng ví)_

### GET `/api/v1/promotions/packages`

- Quyền: Công khai
- Mô tả: Các gói đang bán (targetType: FACILITY | TOURNAMENT)
- Query: `targetType` (String)
- Response `data` (`IEnumerable<PromotionPackageResponse>`):

```json
[
  {
    "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
    "name": "string",
    "description": "string",
    "targetType": "string",
    "durationDays": 0,
    "price": 0,
    "isActive": false,
    "createdAt": "2026-10-22T08:00:00Z"
  }
]
```

### POST `/api/v1/promotions`

- Quyền: Đăng nhập, role `Owner`
- Mô tả: Mua gói cho 1 cơ sở / giải đấu của mình; đang có lượt chạy thì nối thêm thời hạn
- Body (`PurchasePromotionRequest`):

```json
{
  "packageId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "targetId": "3fa85f64-5717-4562-b3fc-2c963f66afa6"
}
```
- Response `data` (`PromotionResponse`):

```json
{
  "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "packageId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "packageName": "string",
  "ownerId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "ownerName": "string",
  "targetType": "string",
  "targetId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "targetName": "string",
  "price": 0,
  "startAt": "2026-10-22T08:00:00Z",
  "endAt": "2026-10-22T08:00:00Z",
  "status": "string"
}
```

### GET `/api/v1/promotions/mine`

- Quyền: Đăng nhập, role `Owner`
- Mô tả: Các lượt đẩy tin đã mua
- Query: `activeOnly` (Boolean), `page` (Int32), `pageSize` (Int32)
- Response `data` (`PagedResponse<PromotionResponse>`):

```json
{
  "page": 0,
  "pageSize": 0,
  "totalItems": 0,
  "totalPages": 0,
  "items": [
    {
      "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "packageId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "packageName": "string",
      "ownerId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "ownerName": "string",
      "targetType": "string",
      "targetId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "targetName": "string",
      "price": 0,
      "startAt": "2026-10-22T08:00:00Z",
      "endAt": "2026-10-22T08:00:00Z",
      "status": "string"
    }
  ]
}
```

## ReportController

### GET `/api/v1/reports/reasons`

- Quyền: Công khai
- Mô tả: Lấy danh sách các lý do báo cáo / khiếu nại mẫu (có thể lọc theo targetType: BOOKING, FACILITY, USER, COMMUNITY_POST).
- Query: `targetType` (String)
- Response `data` (`IEnumerable<ReportReasonOptionResponse>`):

```json
[
  {
    "code": "string",
    "targetType": "string",
    "title": "string",
    "description": "string",
    "suggestedRefundPercentage": 0
  }
]
```

### POST `/api/v1/reports`

- Quyền: Đăng nhập
- Mô tả: Người chơi gửi đơn báo cáo / khiếu nại mới (đơn đặt sân, cụm sân, người chơi khác hoặc bài viết cộng đồng).
- Body (`CreateReportRequest`):

```json
{
  "targetType": "string",
  "bookingId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "facilityId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "targetUserId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "targetObjectId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "reason": "string",
  "description": "string",
  "evidenceImageUrls": [
    "string"
  ],
  "requestedRefundPercentage": 0
}
```
- Response `data` (`ReportDetailResponse`):

```json
{
  "reporterEmail": "string",
  "reporterPhone": "string",
  "bookingStatus": "string",
  "facilityAddress": "string",
  "ownerResponse": "string",
  "ownerEvidenceUrls": [
    "string"
  ],
  "ownerRespondedAt": "2026-10-22T08:00:00Z",
  "adminNote": "string",
  "resolvedByAdminId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "resolvedByAdminName": "string",
  "resolvedAt": "2026-10-22T08:00:00Z",
  "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "reporterId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "reporterName": "string",
  "targetType": "string",
  "bookingId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "facilityId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "facilityName": "string",
  "courtName": "string",
  "bookingStartTime": "2026-10-22T08:00:00Z",
  "bookingEndTime": "2026-10-22T08:00:00Z",
  "bookingTotalAmount": 0,
  "targetUserId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "targetUserName": "string",
  "targetObjectId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "reason": "string",
  "description": "string",
  "evidenceImageUrls": [
    "string"
  ],
  "requestedRefundPercentage": 0,
  "status": "string",
  "hasOwnerResponded": false,
  "appliedRefundPercentage": 0,
  "refundedAmount": 0,
  "createdAt": "2026-10-22T08:00:00Z",
  "updatedAt": "2026-10-22T08:00:00Z"
}
```

### GET `/api/v1/reports/my-reports`

- Quyền: Đăng nhập
- Mô tả: Xem danh sách các đơn báo cáo / khiếu nại do chính mình đã gửi.
- Query: `status` (String), `targetType` (String)
- Response `data` (`IEnumerable<ReportSummaryResponse>`):

```json
[
  {
    "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
    "reporterId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
    "reporterName": "string",
    "targetType": "string",
    "bookingId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
    "facilityId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
    "facilityName": "string",
    "courtName": "string",
    "bookingStartTime": "2026-10-22T08:00:00Z",
    "bookingEndTime": "2026-10-22T08:00:00Z",
    "bookingTotalAmount": 0,
    "targetUserId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
    "targetUserName": "string",
    "targetObjectId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
    "reason": "string",
    "description": "string",
    "evidenceImageUrls": [
      "string"
    ],
    "requestedRefundPercentage": 0,
    "status": "string",
    "hasOwnerResponded": false,
    "appliedRefundPercentage": 0,
    "refundedAmount": 0,
    "createdAt": "2026-10-22T08:00:00Z",
    "updatedAt": "2026-10-22T08:00:00Z"
  }
]
```

### GET `/api/v1/reports/{reportId:guid}`

- Quyền: Đăng nhập
- Mô tả: Xem chi tiết một đơn báo cáo / khiếu nại (bao gồm tiến độ xử lý, giải trình của chủ sân và kết luận của Admin).
- Response `data` (`ReportDetailResponse`):

```json
{
  "reporterEmail": "string",
  "reporterPhone": "string",
  "bookingStatus": "string",
  "facilityAddress": "string",
  "ownerResponse": "string",
  "ownerEvidenceUrls": [
    "string"
  ],
  "ownerRespondedAt": "2026-10-22T08:00:00Z",
  "adminNote": "string",
  "resolvedByAdminId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "resolvedByAdminName": "string",
  "resolvedAt": "2026-10-22T08:00:00Z",
  "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "reporterId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "reporterName": "string",
  "targetType": "string",
  "bookingId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "facilityId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "facilityName": "string",
  "courtName": "string",
  "bookingStartTime": "2026-10-22T08:00:00Z",
  "bookingEndTime": "2026-10-22T08:00:00Z",
  "bookingTotalAmount": 0,
  "targetUserId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "targetUserName": "string",
  "targetObjectId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "reason": "string",
  "description": "string",
  "evidenceImageUrls": [
    "string"
  ],
  "requestedRefundPercentage": 0,
  "status": "string",
  "hasOwnerResponded": false,
  "appliedRefundPercentage": 0,
  "refundedAmount": 0,
  "createdAt": "2026-10-22T08:00:00Z",
  "updatedAt": "2026-10-22T08:00:00Z"
}
```

### PUT `/api/v1/reports/{reportId:guid}`

- Quyền: Đăng nhập
- Mô tả: Cập nhật nội dung mô tả, hình ảnh bằng chứng hoặc mức hoàn tiền mong muốn (chỉ khi đơn đang ở trạng thái PENDING).
- Body (`UpdateReportRequest`):

```json
{
  "reason": "string",
  "description": "string",
  "evidenceImageUrls": [
    "string"
  ],
  "requestedRefundPercentage": 0
}
```
- Response `data` (`ReportDetailResponse`):

```json
{
  "reporterEmail": "string",
  "reporterPhone": "string",
  "bookingStatus": "string",
  "facilityAddress": "string",
  "ownerResponse": "string",
  "ownerEvidenceUrls": [
    "string"
  ],
  "ownerRespondedAt": "2026-10-22T08:00:00Z",
  "adminNote": "string",
  "resolvedByAdminId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "resolvedByAdminName": "string",
  "resolvedAt": "2026-10-22T08:00:00Z",
  "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "reporterId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "reporterName": "string",
  "targetType": "string",
  "bookingId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "facilityId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "facilityName": "string",
  "courtName": "string",
  "bookingStartTime": "2026-10-22T08:00:00Z",
  "bookingEndTime": "2026-10-22T08:00:00Z",
  "bookingTotalAmount": 0,
  "targetUserId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "targetUserName": "string",
  "targetObjectId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "reason": "string",
  "description": "string",
  "evidenceImageUrls": [
    "string"
  ],
  "requestedRefundPercentage": 0,
  "status": "string",
  "hasOwnerResponded": false,
  "appliedRefundPercentage": 0,
  "refundedAmount": 0,
  "createdAt": "2026-10-22T08:00:00Z",
  "updatedAt": "2026-10-22T08:00:00Z"
}
```

### POST `/api/v1/reports/{reportId:guid}/withdraw`

- Quyền: Đăng nhập
- Mô tả: Người chơi chủ động rút lại đơn khiếu nại (khi đã tự thương lượng / giải quyết xong với chủ sân).
- Body (`WithdrawReportRequest`):

```json
{
  "note": "string"
}
```
- Response: `data`:

Object ẩn danh (tên field viết camelCase):

```csharp
new {
        ReportId = report.Id,
        Status = report.Status.ToString(),
        UpdatedAt = report.UpdatedAt
    }
```

### GET `/api/v1/reports/owner`

- Quyền: Đăng nhập, role `Owner,Admin`
- Mô tả: [CourtOwner] Xem danh sách các đơn khiếu nại / báo cáo của khách tại các cụm sân thuộc sở hữu của mình (hỗ trợ lọc theo FacilityId, CourtId, Status, TargetType, Từ khóa).
- Query: `facilityId` (Guid?), `courtId` (Guid?), `status` (String), `targetType` (String), `fromDate` (DateTimeOffset?), `toDate` (DateTimeOffset?), `searchKeyword` (String), `pageIndex` (Int32), `pageSize` (Int32)
- Response `data` (`OwnerReportListResponse`):

```json
{
  "totalCount": 0,
  "pendingCount": 0,
  "ownerRespondedCount": 0,
  "resolvedRefundedCount": 0,
  "resolvedNoRefundCount": 0,
  "rejectedOrWithdrawnCount": 0,
  "pageIndex": 0,
  "pageSize": 0,
  "items": [
    {
      "reporterEmail": "string",
      "reporterPhone": "string",
      "bookingStatus": "string",
      "facilityAddress": "string",
      "ownerResponse": "string",
      "ownerEvidenceUrls": [
        "string"
      ],
      "ownerRespondedAt": "2026-10-22T08:00:00Z",
      "adminNote": "string",
      "resolvedByAdminId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "resolvedByAdminName": "string",
      "resolvedAt": "2026-10-22T08:00:00Z",
      "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "reporterId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "reporterName": "string",
      "targetType": "string",
      "bookingId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "facilityId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "facilityName": "string",
      "courtName": "string",
      "bookingStartTime": "2026-10-22T08:00:00Z",
      "bookingEndTime": "2026-10-22T08:00:00Z",
      "bookingTotalAmount": 0,
      "targetUserId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "targetUserName": "string",
      "targetObjectId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "reason": "string",
      "description": "string",
      "evidenceImageUrls": [
        "string"
      ],
      "requestedRefundPercentage": 0,
      "status": "string",
      "hasOwnerResponded": false,
      "appliedRefundPercentage": 0,
      "refundedAmount": 0,
      "createdAt": "2026-10-22T08:00:00Z",
      "updatedAt": "2026-10-22T08:00:00Z"
    }
  ]
}
```

### GET `/api/v1/reports/owner/{reportId:guid}`

- Quyền: Đăng nhập, role `Owner,Admin`
- Mô tả: [CourtOwner] Xem chi tiết một đơn khiếu nại gửi tới cụm sân của mình.
- Response `data` (`ReportDetailResponse`):

```json
{
  "reporterEmail": "string",
  "reporterPhone": "string",
  "bookingStatus": "string",
  "facilityAddress": "string",
  "ownerResponse": "string",
  "ownerEvidenceUrls": [
    "string"
  ],
  "ownerRespondedAt": "2026-10-22T08:00:00Z",
  "adminNote": "string",
  "resolvedByAdminId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "resolvedByAdminName": "string",
  "resolvedAt": "2026-10-22T08:00:00Z",
  "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "reporterId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "reporterName": "string",
  "targetType": "string",
  "bookingId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "facilityId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "facilityName": "string",
  "courtName": "string",
  "bookingStartTime": "2026-10-22T08:00:00Z",
  "bookingEndTime": "2026-10-22T08:00:00Z",
  "bookingTotalAmount": 0,
  "targetUserId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "targetUserName": "string",
  "targetObjectId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "reason": "string",
  "description": "string",
  "evidenceImageUrls": [
    "string"
  ],
  "requestedRefundPercentage": 0,
  "status": "string",
  "hasOwnerResponded": false,
  "appliedRefundPercentage": 0,
  "refundedAmount": 0,
  "createdAt": "2026-10-22T08:00:00Z",
  "updatedAt": "2026-10-22T08:00:00Z"
}
```

### POST `/api/v1/reports/owner/{reportId:guid}/respond`

- Quyền: Đăng nhập, role `Owner,Admin`
- Mô tả: [CourtOwner] Chủ sân gửi nội dung giải trình và đính kèm hình ảnh bằng chứng đối với khiếu nại của khách (chuyển trạng thái sang OWNER_RESPONDED để Admin xem xét).
- Body (`OwnerRespondReportRequest`):

```json
{
  "ownerResponse": "string",
  "ownerEvidenceUrls": [
    "string"
  ]
}
```
- Response `data` (`ReportDetailResponse`):

```json
{
  "reporterEmail": "string",
  "reporterPhone": "string",
  "bookingStatus": "string",
  "facilityAddress": "string",
  "ownerResponse": "string",
  "ownerEvidenceUrls": [
    "string"
  ],
  "ownerRespondedAt": "2026-10-22T08:00:00Z",
  "adminNote": "string",
  "resolvedByAdminId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "resolvedByAdminName": "string",
  "resolvedAt": "2026-10-22T08:00:00Z",
  "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "reporterId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "reporterName": "string",
  "targetType": "string",
  "bookingId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "facilityId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "facilityName": "string",
  "courtName": "string",
  "bookingStartTime": "2026-10-22T08:00:00Z",
  "bookingEndTime": "2026-10-22T08:00:00Z",
  "bookingTotalAmount": 0,
  "targetUserId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "targetUserName": "string",
  "targetObjectId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "reason": "string",
  "description": "string",
  "evidenceImageUrls": [
    "string"
  ],
  "requestedRefundPercentage": 0,
  "status": "string",
  "hasOwnerResponded": false,
  "appliedRefundPercentage": 0,
  "refundedAmount": 0,
  "createdAt": "2026-10-22T08:00:00Z",
  "updatedAt": "2026-10-22T08:00:00Z"
}
```

### POST `/api/v1/reports/owner/{reportId:guid}/accept-refund`

- Quyền: Đăng nhập, role `Owner,Admin`
- Mô tả: [CourtOwner] Chủ sân chủ động đồng ý giải quyết khiếu nại và hoàn tiền ngay cho khách (không cần chờ Admin phân xử).
- Body (`OwnerAcceptRefundReportRequest`):

```json
{
  "ownerResponse": "string",
  "ownerEvidenceUrls": [
    "string"
  ],
  "refundPercentage": 0,
  "lockSlotForMaintenance": false
}
```
- Response: `data`:

Object ẩn danh (tên field viết camelCase):

```csharp
new {
        ReportId = report.Id,
        BookingId = report.BookingId,
        Status = report.Status.ToString(),
        BookingStatus = report.Booking?.Status.ToString(),
        SlotStatus = report.Booking?.CourtSlot?.Status.ToString(),
        AppliedRefundPercentage = refundPct,
        RefundedAmount = refundedAmount,
        ResolvedAt = report.ResolvedAt
    }
```

### GET `/api/v1/reports/admin`

- Quyền: Đăng nhập, role `Admin`
- Mô tả: [Admin] Xem và tra cứu toàn bộ đơn khiếu nại / báo cáo trên toàn hệ thống (hỗ trợ lọc theo FacilityId, OwnerId, ReporterId, TargetUserId, Status, TargetType, HasOwnerResponded, Từ khóa).
- Query: `facilityId` (Guid?), `ownerId` (Guid?), `reporterId` (Guid?), `targetUserId` (Guid?), `status` (String), `targetType` (String), `hasOwnerResponded` (Boolean?), `fromDate` (DateTimeOffset?), `toDate` (DateTimeOffset?), `searchKeyword` (String), `pageIndex` (Int32), `pageSize` (Int32)
- Response `data` (`AdminReportListResponse`):

```json
{
  "totalCount": 0,
  "pendingCount": 0,
  "ownerRespondedCount": 0,
  "resolvedRefundedCount": 0,
  "resolvedNoRefundCount": 0,
  "rejectedCount": 0,
  "withdrawnCount": 0,
  "totalRefundedAmount": 0,
  "pageIndex": 0,
  "pageSize": 0,
  "items": [
    {
      "reporterEmail": "string",
      "reporterPhone": "string",
      "bookingStatus": "string",
      "facilityAddress": "string",
      "ownerResponse": "string",
      "ownerEvidenceUrls": [
        "string"
      ],
      "ownerRespondedAt": "2026-10-22T08:00:00Z",
      "adminNote": "string",
      "resolvedByAdminId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "resolvedByAdminName": "string",
      "resolvedAt": "2026-10-22T08:00:00Z",
      "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "reporterId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "reporterName": "string",
      "targetType": "string",
      "bookingId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "facilityId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "facilityName": "string",
      "courtName": "string",
      "bookingStartTime": "2026-10-22T08:00:00Z",
      "bookingEndTime": "2026-10-22T08:00:00Z",
      "bookingTotalAmount": 0,
      "targetUserId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "targetUserName": "string",
      "targetObjectId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "reason": "string",
      "description": "string",
      "evidenceImageUrls": [
        "string"
      ],
      "requestedRefundPercentage": 0,
      "status": "string",
      "hasOwnerResponded": false,
      "appliedRefundPercentage": 0,
      "refundedAmount": 0,
      "createdAt": "2026-10-22T08:00:00Z",
      "updatedAt": "2026-10-22T08:00:00Z"
    }
  ]
}
```

### GET `/api/v1/reports/admin/statistics`

- Quyền: Đăng nhập, role `Admin`
- Mô tả: [Admin] Thống kê tổng quan khiếu nại toàn sàn (tỷ lệ giải quyết, tổng tiền hoàn trả do tranh chấp, thống kê theo lý do & Top cụm sân bị khiếu nại nhiều nhất).
- Query: `facilityId` (Guid?), `fromDate` (DateTimeOffset?), `toDate` (DateTimeOffset?)
- Response `data` (`AdminReportStatisticsResponse`):

```json
{
  "totalReports": 0,
  "pendingReports": 0,
  "ownerRespondedReports": 0,
  "resolvedRefundedReports": 0,
  "resolvedNoRefundReports": 0,
  "rejectedReports": 0,
  "withdrawnReports": 0,
  "resolutionRatePercent": 0,
  "totalDisputeRefundAmount": 0,
  "byTargetType": [
    {
      "targetType": "string",
      "count": 0
    }
  ],
  "byReason": [
    {
      "reason": "string",
      "count": 0
    }
  ],
  "topReportedFacilities": [
    {
      "facilityId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "facilityName": "string",
      "ownerId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "totalReportCount": 0,
      "pendingOrRespondedCount": 0,
      "resolvedRefundedCount": 0,
      "totalRefundedAmount": 0
    }
  ]
}
```

### GET `/api/v1/reports/admin/{reportId:guid}`

- Quyền: Đăng nhập, role `Admin`
- Mô tả: [Admin] Xem chi tiết đầy đủ một đơn khiếu nại bất kỳ trên hệ thống.
- Response `data` (`ReportDetailResponse`):

```json
{
  "reporterEmail": "string",
  "reporterPhone": "string",
  "bookingStatus": "string",
  "facilityAddress": "string",
  "ownerResponse": "string",
  "ownerEvidenceUrls": [
    "string"
  ],
  "ownerRespondedAt": "2026-10-22T08:00:00Z",
  "adminNote": "string",
  "resolvedByAdminId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "resolvedByAdminName": "string",
  "resolvedAt": "2026-10-22T08:00:00Z",
  "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "reporterId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "reporterName": "string",
  "targetType": "string",
  "bookingId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "facilityId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "facilityName": "string",
  "courtName": "string",
  "bookingStartTime": "2026-10-22T08:00:00Z",
  "bookingEndTime": "2026-10-22T08:00:00Z",
  "bookingTotalAmount": 0,
  "targetUserId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "targetUserName": "string",
  "targetObjectId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "reason": "string",
  "description": "string",
  "evidenceImageUrls": [
    "string"
  ],
  "requestedRefundPercentage": 0,
  "status": "string",
  "hasOwnerResponded": false,
  "appliedRefundPercentage": 0,
  "refundedAmount": 0,
  "createdAt": "2026-10-22T08:00:00Z",
  "updatedAt": "2026-10-22T08:00:00Z"
}
```

### POST `/api/v1/reports/admin/{reportId:guid}/resolve`

- Quyền: Đăng nhập, role `Admin`
- Mô tả: [Admin] Ra phán quyết giải quyết khiếu nại/báo cáo (REFUND: Hoàn tiền tự động về ví khách theo %, RESOLVE_NO_REFUND: Xử lý vi phạm / trừ điểm FairPlay / xóa bài viết không hoàn tiền, REJECT: Bác bỏ khiếu nại, FORCE_MAJEURE: Bất khả kháng do thời tiết, chủ sân giữ tiền, người khiếu nại nhận mã giảm 5%, không trừ Fair Play).
- Body (`AdminResolveReportRequest`):

```json
{
  "decision": "string",
  "adminNote": "string",
  "refundPercentage": 0,
  "lockSlotForMaintenance": false,
  "deductTargetUserFairPlayPoints": 0,
  "deleteCommunityPost": false
}
```
- Response: `data`:

Object ẩn danh (tên field viết camelCase):

```csharp
new {
        ReportId = report.Id,
        BookingId = report.BookingId,
        Decision = decision,
        Status = report.Status.ToString(),
        AppliedRefundPercentage = report.AppliedRefundPercentage,
        RefundedAmount = report.RefundedAmount,
        DeductedFairPlayPoints = deductedFairPlay,
        CommunityPostDeleted = postDeleted,
        AdminNote = report.AdminNote,
        ResolvedByAdminId = adminId,
        ResolvedAt = report.ResolvedAt
    }
```

## ReviewController

### POST `/api/v1/reviews/fair-play`

- Quyền: Đăng nhập
- Body (`RateFairPlayDto`):

```json
{
  "revieweeId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "contextId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "score": 0,
  "comment": "string"
}
```
- Response: `data`: luôn `null` (chỉ cần xem `statusCode` / `message`)

### POST `/api/v1/reviews/facility`

- Quyền: Đăng nhập
- Mô tả: [Giữ để tương thích] Tạo đánh giá sân. Nên dùng POST /api/v1/facility-reviews
- Body (`RateFacilityDto`):

```json
{
  "facilityId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "rating": 0,
  "comment": "string"
}
```
- Response `data` (`MyFacilityReviewResponse`):

```json
{
  "facilityId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "facilityName": "string",
  "facilityAddress": "string",
  "facilityThumbnailUrl": "string",
  "isHidden": false,
  "hiddenReason": "string",
  "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "userId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "userFullName": "string",
  "userAvatarUrl": "string",
  "rating": 0,
  "comment": "string",
  "createdAt": "2026-10-22T08:00:00Z",
  "ownerReply": "string",
  "repliedAt": "2026-10-22T08:00:00Z"
}
```

## SeederController

_Sinh dữ liệu giả để test: chỉ chạy ở môi trường Development và chỉ Admin được gọi_

### POST `/api/v1/seeder/run`

- Quyền: Đăng nhập, role `Admin`
- Response: object tự tạo trong controller:

```csharp
if (!_env.IsDevelopment()) return NotFound();
try
    var rand = new Random();
    var roles = await _context.Roles.ToListAsync();
    if (roles.Count == 0) return BadRequest("No roles.");
    var playerRole = roles.First(r => r.Name == "Player");
    var ownerRole = roles.First(r => r.Name == "Owner");
    // 1. ACCOUNTS & WALLETS
    var accounts = new List<Account>();
    var wallets = new List<Wallet>();
    string uniqueSuffix = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds().ToString();
    for (int i = 0; i < 10; i++)
        var acc = new Account {
            Id = Guid.NewGuid(),
            Username = "user" + i + "_" + uniqueSuffix,
            Phone = "090" + rand.Next(1000000, 9999999),
            Email = $"user{i}_{uniqueSuffix}@test.com",
            PasswordHash = "hash",
            FullName = "Test User " + i,
            RoleId = i < 3 ? ownerRole.Id : playerRole.Id,
            FairPlayScore = 5.0m
        };
        accounts.Add(acc);
        wallets.Add(new Wallet { Id = Guid.NewGuid(), UserId = acc.Id, Balance = 1000000m });
    await _context.Accounts.AddRangeAsync(accounts);
    await _context.Wallets.AddRangeAsync(wallets);
    // 3. MASTER DATA CATEGORIES
    var categories = new List<SportCategory>();
    string[] sports = { "Cầu Lông", "Bóng Đá", "Tennis", "Bóng Rổ", "Pickleball" };
    for (int i = 0; i < 10; i++)
        categories.Add(new SportCategory { Id = Guid.NewGuid(), Name = sports[i % 5] + " " + i });
    await _context.Set<SportCategory>().AddRangeAsync(categories);
    // 4. FACILITIES & IMAGES & REVIEWS
    var facilities = new List<Facility>();
    var images = new List<FacilityImage>();
    var reviews = new List<FacilityReview>();
    var owners = accounts.Where(a => a.RoleId == ownerRole.Id).ToList();
    if (owners.Count == 0) owners = accounts;
    for (int i = 0; i < 10; i++)
        var fac = new Facility {
            Id = Guid.NewGuid(),
            OwnerId = owners[i % owners.Count].Id,
            Name = "Sân " + i,
            Address = "Hồ Chí Minh",
            Location = new Point(106.6 + rand.NextDouble(), 10.7 + rand.NextDouble()) { SRID = 4326 },
            Status = FacilityStatuses.Active
        };
        facilities.Add(fac);
        images.Add(new FacilityImage { Id = Guid.NewGuid(), FacilityId = fac.Id, ImageUrl = "url" });
        reviews.Add(new FacilityReview { Id = Guid.NewGuid(), FacilityId = fac.Id, UserId = accounts[i].Id, Rating = 5, Comment = "Good" });
    await _context.Facilities.AddRangeAsync(facilities);
    await _context.Set<FacilityImage>().AddRangeAsync(images);
    await _context.Set<FacilityReview>().AddRangeAsync(reviews);
    // 7. COURTS & SLOTS
    var courts = new List<Court>();
    var slots = new List<CourtSlot>();
    for (int i = 0; i < 10; i++)
        var c = new Court { Id = Guid.NewGuid(), FacilityId = facilities[i].Id, CategoryId = categories[i].Id, Name = "Cụm " + i, DefaultPrice = 100000m };
        courts.Add(c);
        slots.Add(new CourtSlot { Id = Guid.NewGuid(), CourtId = c.Id, StartTime = DateTime.UtcNow.AddHours(i), EndTime = DateTime.UtcNow.AddHours(i+1), Price = 100000m, Status = CourtSlotStatus.Booked });
    await _context.Courts.AddRangeAsync(courts);
    await _context.CourtSlots.AddRangeAsync(slots);
    // 9. BOOKINGS & PARTICIPANTS & CANCELLATIONS
    var bookings = new List<Booking>();
    var bps = new List<BookingParticipant>();
    var cancellations = new List<BookingCancellation>();
    var players = accounts.Where(a => a.RoleId == playerRole.Id).ToList();
    for (int i = 0; i < 10; i++)
        var b = new Booking { Id = Guid.NewGuid(), HostId = players[i % players.Count].Id, CourtSlotId = slots[i].Id, TotalAmount = 100000m, Status = BookingStatus.PAID, DynamicQRCode = "qr" };
        bookings.Add(b);
        bps.Add(new BookingParticipant { Id = Guid.NewGuid(), BookingId = b.Id, UserId = players[i % players.Count].Id, AmountContributed = 100000m, PaymentStatus = PaymentStatus.PAID, QrCode = "qr" });
        cancellations.Add(new BookingCancellation { Id = Guid.NewGuid(), BookingId = b.Id, CancelledBy = players[i % players.Count].Id, Reason = "Bận", RefundAmount = 0, PenaltyAmount = 100000m });
    await _context.Bookings.AddRangeAsync(bookings);
    await _context.BookingParticipants.AddRangeAsync(bps);
    await _context.BookingCancellations.AddRangeAsync(cancellations);
    // TRANSACTIONS
    var txs = new List<Transaction>();
    var pgLogs = new List<PaymentGatewayLog>();
    for (int i = 0; i < 10; i++)
        var tx = new Transaction { Id = Guid.NewGuid(), WalletId = wallets[i].Id, Amount = 100000m, Type = TransactionType.DEPOSIT, Status = "SUCCESS", ReferenceId = bookings[i].Id };
        txs.Add(tx);
        pgLogs.Add(new PaymentGatewayLog { Id = Guid.NewGuid(), TransactionId = tx.Id, Gateway = "VNPay", RawPayload = "{}" });
    await _context.Transactions.AddRangeAsync(txs);
    await _context.PaymentGatewayLogs.AddRangeAsync(pgLogs);
    // TEAMS
    var teams = new List<Team>();
    var tms = new List<TeamMember>();
    for (int i = 0; i < 10; i++)
        var t = new Team { Id = Guid.NewGuid(), Name = "Team " + i, CreatedById = players[i % players.Count].Id };
        teams.Add(t);
        tms.Add(new TeamMember { Id = Guid.NewGuid(), TeamId = t.Id, AccountId = players[i % players.Count].Id });
    await _context.Teams.AddRangeAsync(teams);
    await _context.TeamMembers.AddRangeAsync(tms);
    // LFG
    var lfgs = new List<LfgCard>();
    var lfgPs = new List<LfgParticipant>();
    for (int i = 0; i < 10; i++)
        var lfg = new LfgCard { Id = Guid.NewGuid(), BookingId = bookings[i].Id, SlotsNeeded = 1, SkillLevelTag = "PRO", Status = LfgCardStatus.PENDING };
        lfgs.Add(lfg);
        lfgPs.Add(new LfgParticipant { Id = Guid.NewGuid(), LfgCardId = lfg.Id, UserId = players[i % players.Count].Id, Status = LfgParticipantStatus.ACCEPTED, QrCode = "qr" });
    await _context.LfgCards.AddRangeAsync(lfgs);
    await _context.LfgParticipants.AddRangeAsync(lfgPs);
    // COMMUNITY
    var posts = new List<CommunityPost>();
    var cmts = new List<PostComment>();
    for (int i = 0; i < 10; i++)
        var p = new CommunityPost { Id = Guid.NewGuid(), AuthorId = players[i % players.Count].Id, Content = "Hello" };
        posts.Add(p);
        cmts.Add(new PostComment { Id = Guid.NewGuid(), PostId = p.Id, UserId = players[i % players.Count].Id, Content = "Hi" });
    await _context.CommunityPosts.AddRangeAsync(posts);
    await _context.PostComments.AddRangeAsync(cmts);
    // TOURNAMENTS
    var tours = new List<Tournament>();
    var tPrizes = new List<TournamentPrize>();
    var tParts = new List<TournamentParticipant>();
    var matches = new List<BracketMatch>();
    var scores = new List<MatchScoreDetail>();
    for (int i = 0; i < 10; i++)
        var tour = new Tournament { Id = Guid.NewGuid(), FacilityId = facilities[i].Id, CategoryId = categories[i].Id, Name = "Cup " + i, CategoryType = TournamentCategoryType.SINGLES, Status = TournamentStatus.OPEN };
        tours.Add(tour);
        tPrizes.Add(new TournamentPrize { Id = Guid.NewGuid(), TournamentId = tour.Id, Position = "1st", RewardAmount = 1000000m });
        var p1 = new TournamentParticipant { Id = Guid.NewGuid(), TournamentId = tour.Id, UserId = players[i % players.Count].Id, PaymentStatus = PaymentStatus.PAID, QrCode = "qr" };
        var p2 = new TournamentParticipant { Id = Guid.NewGuid(), TournamentId = tour.Id, UserId = players[(i+1) % players.Count].Id, PaymentStatus = PaymentStatus.PAID, QrCode = "qr2" };
        tParts.Add(p1); tParts.Add(p2);
        var m = new BracketMatch { Id = Guid.NewGuid(), TournamentId = tour.Id, MatchIndex = i+1, RoundName = "Chung Kết", Participant1Id = p1.Id, Participant2Id = p2.Id, Status = "PENDING" };
        matches.Add(m);
        scores.Add(new MatchScoreDetail { Id = Guid.NewGuid(), BracketMatchId = m.Id, SetNumber = 1, ScoreP1 = 21, ScoreP2 = 19 });
    await _context.Tournaments.AddRangeAsync(tours);
    await _context.TournamentPrizes.AddRangeAsync(tPrizes);
    await _context.TournamentParticipants.AddRangeAsync(tParts);
    await _context.BracketMatches.AddRangeAsync(matches);
    await _context.MatchScoreDetails.AddRangeAsync(scores);
    // AI CHAT
    var sessions = new List<AiChatSession>();
    var aiLogs = new List<AiPromptLog>();
    for (int i = 0; i < 10; i++)
        var s = new AiChatSession { Id = Guid.NewGuid(), UserId = players[i % players.Count].Id, SessionTitle = "Chat " + i };
        sessions.Add(s);
        aiLogs.Add(new AiPromptLog { Id = Guid.NewGuid(), SessionId = s.Id, Sender = "USER", Message = "Hi" });
    await _context.AiChatSessions.AddRangeAsync(sessions);
    await _context.AiPromptLogs.AddRangeAsync(aiLogs);
    // LOGS & SYSTEM
    var ciLogs = new List<CheckInLog>();
    var fpRatings = new List<FairPlayRating>();
    var nfLogs = new List<NotificationLog>();
    for (int i = 0; i < 10; i++)
        ciLogs.Add(new CheckInLog { Id = Guid.NewGuid(), FacilityId = facilities[i].Id, BookingParticipantId = bps[i].Id });
        fpRatings.Add(new FairPlayRating { Id = Guid.NewGuid(), ReviewerId = players[i % players.Count].Id, RevieweeId = players[(i+1) % players.Count].Id, ContextId = bookings[i].Id, Score = 5, Comment = "Good" });
        nfLogs.Add(new NotificationLog { Id = Guid.NewGuid(), UserId = players[i % players.Count].Id, Title = "Thong bao", Body = "Noi dung" });
    await _context.CheckInLogs.AddRangeAsync(ciLogs);
    await _context.FairPlayRatings.AddRangeAsync(fpRatings);
    await _context.NotificationLogs.AddRangeAsync(nfLogs);
    await _context.SaveChangesAsync();
    return Ok(new { message = "Seeded successfully. 29 tables populated with 10 rows each!" });
catch (Exception ex)
    return StatusCode(500, new { error = ex.Message, inner = ex.InnerException?.Message });
```

## TeamController

### POST `/api/v1/teams`

- Quyền: Đăng nhập
- Mô tả: Tạo Đội / Cặp đôi mới để tham gia các giải đấu đôi hoặc đồng đội (Bóng đá, Bóng rổ, Cầu lông đôi,...). Người tạo là đội trưởng; những người trong memberAccountIds / memberPhones sẽ nhận lời mời và phải chấp nhận mới vào đội
- Body (`CreateTeamRequest`):

```json
{
  "name": "string",
  "description": "string",
  "logoUrl": "string",
  "memberAccountIds": [
    "3fa85f64-5717-4562-b3fc-2c963f66afa6"
  ],
  "memberPhones": [
    "string"
  ]
}
```
- Response `data` (`TeamResponse`):

```json
{
  "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "name": "string",
  "description": "string",
  "logoUrl": "string",
  "createdById": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "createdByName": "string",
  "createAt": "2026-10-22T08:00:00Z",
  "isLocked": false,
  "lockedReason": "string",
  "totalMembers": 0,
  "members": [
    {
      "accountId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "fullName": "string",
      "phone": "string",
      "avatarUrl": "string",
      "joinedAt": "2026-10-22T08:00:00Z"
    }
  ]
}
```

### GET `/api/v1/teams/my-teams`

- Quyền: Đăng nhập
- Mô tả: Lấy danh sách các Đội mà người chơi đang đăng nhập sở hữu hoặc là thành viên
- Response `data` (`IEnumerable<TeamResponse>`):

```json
[
  {
    "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
    "name": "string",
    "description": "string",
    "logoUrl": "string",
    "createdById": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
    "createdByName": "string",
    "createAt": "2026-10-22T08:00:00Z",
    "isLocked": false,
    "lockedReason": "string",
    "totalMembers": 0,
    "members": [
      {
        "accountId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
        "fullName": "string",
        "phone": "string",
        "avatarUrl": "string",
        "joinedAt": "2026-10-22T08:00:00Z"
      }
    ]
  }
]
```

### GET `/api/v1/teams/{id:guid}`

- Quyền: Công khai
- Mô tả: Xem chi tiết thông tin Đội và danh sách các thành viên
- Response `data` (`TeamResponse`):

```json
{
  "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "name": "string",
  "description": "string",
  "logoUrl": "string",
  "createdById": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "createdByName": "string",
  "createAt": "2026-10-22T08:00:00Z",
  "isLocked": false,
  "lockedReason": "string",
  "totalMembers": 0,
  "members": [
    {
      "accountId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "fullName": "string",
      "phone": "string",
      "avatarUrl": "string",
      "joinedAt": "2026-10-22T08:00:00Z"
    }
  ]
}
```

### GET `/api/v1/teams/{id:guid}/members`

- Quyền: Công khai
- Mô tả: Lấy danh sách thành viên của Đội
- Response `data` (`IEnumerable<TeamMemberResponse>`):

```json
[
  {
    "accountId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
    "fullName": "string",
    "phone": "string",
    "avatarUrl": "string",
    "joinedAt": "2026-10-22T08:00:00Z"
  }
]
```

### DELETE `/api/v1/teams/{id:guid}/members/{accountId:guid}`

- Quyền: Đăng nhập
- Mô tả: Đội trưởng xóa thành viên khỏi đội (bị chặn khi đội đang thi đấu giải chưa kết thúc). Thành viên tự truyền ID của mình = rời đội (nên dùng POST /teams/{id}/leave)
- Response: `data`: luôn `null` (chỉ cần xem `statusCode` / `message`)

### GET `/api/v1/teams`

- Quyền: Công khai
- Mô tả: Tìm kiếm đội theo tên đội hoặc tên đội trưởng (có phân trang)
- Query: `keyword` (String), `page` (Int32), `pageSize` (Int32)
- Response `data` (`PagedResponse<TeamSummaryResponse>`):

```json
{
  "page": 0,
  "pageSize": 0,
  "totalItems": 0,
  "totalPages": 0,
  "items": [
    {
      "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "name": "string",
      "description": "string",
      "logoUrl": "string",
      "captainId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "captainName": "string",
      "totalMembers": 0,
      "createAt": "2026-10-22T08:00:00Z",
      "isLocked": false
    }
  ]
}
```

### PUT `/api/v1/teams/{id:guid}`

- Quyền: Đăng nhập
- Mô tả: Sửa thông tin đội: tên, mô tả, logo (chỉ đội trưởng; gửi field nào sửa field đó)
- Body (`UpdateTeamRequest`):

```json
{
  "name": "string",
  "description": "string",
  "logoUrl": "string"
}
```
- Response `data` (`TeamResponse`):

```json
{
  "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "name": "string",
  "description": "string",
  "logoUrl": "string",
  "createdById": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "createdByName": "string",
  "createAt": "2026-10-22T08:00:00Z",
  "isLocked": false,
  "lockedReason": "string",
  "totalMembers": 0,
  "members": [
    {
      "accountId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "fullName": "string",
      "phone": "string",
      "avatarUrl": "string",
      "joinedAt": "2026-10-22T08:00:00Z"
    }
  ]
}
```

### DELETE `/api/v1/teams/{id:guid}`

- Quyền: Đăng nhập
- Mô tả: Giải tán đội (chỉ đội trưởng). Bị chặn nếu đội đang đăng ký giải chưa kết thúc; lịch sử giải vẫn được giữ
- Response: `data`: luôn `null` (chỉ cần xem `statusCode` / `message`)

### PUT `/api/v1/teams/{id:guid}/captain`

- Quyền: Đăng nhập
- Mô tả: Chuyển quyền đội trưởng cho một thành viên khác trong đội
- Body (`TransferCaptainRequest`):

```json
{
  "newCaptainId": "3fa85f64-5717-4562-b3fc-2c963f66afa6"
}
```
- Response `data` (`TeamResponse`):

```json
{
  "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "name": "string",
  "description": "string",
  "logoUrl": "string",
  "createdById": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "createdByName": "string",
  "createAt": "2026-10-22T08:00:00Z",
  "isLocked": false,
  "lockedReason": "string",
  "totalMembers": 0,
  "members": [
    {
      "accountId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "fullName": "string",
      "phone": "string",
      "avatarUrl": "string",
      "joinedAt": "2026-10-22T08:00:00Z"
    }
  ]
}
```

### POST `/api/v1/teams/{id:guid}/leave`

- Quyền: Đăng nhập
- Mô tả: Rời đội (thành viên). Đội trưởng phải chuyển quyền trước; bị chặn khi đội đang thi đấu giải chưa kết thúc
- Response: `data`: luôn `null` (chỉ cần xem `statusCode` / `message`)

### POST `/api/v1/teams/{id:guid}/logo`

- Quyền: Đăng nhập
- Mô tả: Tải logo đội lên (multipart/form-data, field "file"; JPG/PNG/WEBP, tối đa 5MB) - chỉ đội trưởng
- Form-data: `file` (file)
- Response `data` (`TeamResponse`):

```json
{
  "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "name": "string",
  "description": "string",
  "logoUrl": "string",
  "createdById": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "createdByName": "string",
  "createAt": "2026-10-22T08:00:00Z",
  "isLocked": false,
  "lockedReason": "string",
  "totalMembers": 0,
  "members": [
    {
      "accountId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "fullName": "string",
      "phone": "string",
      "avatarUrl": "string",
      "joinedAt": "2026-10-22T08:00:00Z"
    }
  ]
}
```

### GET `/api/v1/teams/{id:guid}/tournaments`

- Quyền: Công khai
- Mô tả: Lịch sử giải đấu của đội (giải đang diễn ra hiển thị trước)
- Response `data` (`IEnumerable<TeamTournamentHistoryResponse>`):

```json
[
  {
    "participantId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
    "tournamentId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
    "tournamentName": "string",
    "parentTournamentId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
    "parentTournamentName": "string",
    "facilityId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
    "facilityName": "string",
    "tournamentStatus": "string",
    "paymentStatus": "string",
    "isCheckedIn": false,
    "entryFee": 0
  }
]
```

### POST `/api/v1/teams/{id:guid}/invitations`

- Quyền: Đăng nhập
- Mô tả: Đội trưởng gửi lời mời tham gia đội (theo accountId hoặc phone). Lời mời hết hạn sau 7 ngày, người được mời nhận thông báo
- Body (`CreateTeamInvitationRequest`):

```json
{
  "accountId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "phone": "string",
  "message": "string"
}
```
- Response `data` (`TeamInvitationResponse`):

```json
{
  "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "teamId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "teamName": "string",
  "teamLogoUrl": "string",
  "inviteeId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "inviteeName": "string",
  "inviteeAvatarUrl": "string",
  "invitedById": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "invitedByName": "string",
  "message": "string",
  "status": "string",
  "createdAt": "2026-10-22T08:00:00Z",
  "expiresAt": "2026-10-22T08:00:00Z",
  "respondedAt": "2026-10-22T08:00:00Z"
}
```

### GET `/api/v1/teams/{id:guid}/invitations`

- Quyền: Đăng nhập
- Mô tả: Đội trưởng xem các lời mời đội đã gửi. status: ALL (mặc định) | PENDING | ACCEPTED | DECLINED | CANCELLED | EXPIRED
- Query: `status` (String)
- Response `data` (`IEnumerable<TeamInvitationResponse>`):

```json
[
  {
    "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
    "teamId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
    "teamName": "string",
    "teamLogoUrl": "string",
    "inviteeId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
    "inviteeName": "string",
    "inviteeAvatarUrl": "string",
    "invitedById": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
    "invitedByName": "string",
    "message": "string",
    "status": "string",
    "createdAt": "2026-10-22T08:00:00Z",
    "expiresAt": "2026-10-22T08:00:00Z",
    "respondedAt": "2026-10-22T08:00:00Z"
  }
]
```

### GET `/api/v1/teams/invitations/me`

- Quyền: Đăng nhập
- Mô tả: Lời mời tôi nhận được. status: PENDING (mặc định) | ALL | ACCEPTED | DECLINED | CANCELLED | EXPIRED
- Query: `status` (String)
- Response `data` (`IEnumerable<TeamInvitationResponse>`):

```json
[
  {
    "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
    "teamId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
    "teamName": "string",
    "teamLogoUrl": "string",
    "inviteeId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
    "inviteeName": "string",
    "inviteeAvatarUrl": "string",
    "invitedById": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
    "invitedByName": "string",
    "message": "string",
    "status": "string",
    "createdAt": "2026-10-22T08:00:00Z",
    "expiresAt": "2026-10-22T08:00:00Z",
    "respondedAt": "2026-10-22T08:00:00Z"
  }
]
```

### POST `/api/v1/teams/invitations/{invitationId:guid}/accept`

- Quyền: Đăng nhập
- Mô tả: Chấp nhận lời mời và tham gia đội
- Response `data` (`TeamResponse`):

```json
{
  "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "name": "string",
  "description": "string",
  "logoUrl": "string",
  "createdById": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "createdByName": "string",
  "createAt": "2026-10-22T08:00:00Z",
  "isLocked": false,
  "lockedReason": "string",
  "totalMembers": 0,
  "members": [
    {
      "accountId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "fullName": "string",
      "phone": "string",
      "avatarUrl": "string",
      "joinedAt": "2026-10-22T08:00:00Z"
    }
  ]
}
```

### POST `/api/v1/teams/invitations/{invitationId:guid}/decline`

- Quyền: Đăng nhập
- Mô tả: Từ chối lời mời
- Response: `data`: luôn `null` (chỉ cần xem `statusCode` / `message`)

### DELETE `/api/v1/teams/invitations/{invitationId:guid}`

- Quyền: Đăng nhập
- Mô tả: Đội trưởng hủy lời mời đang chờ phản hồi
- Response: `data`: luôn `null` (chỉ cần xem `statusCode` / `message`)

## TournamentController

### POST `/api/v1/tournaments`

- Quyền: Đăng nhập, role `Owner`
- Mô tả: Tạo giải đấu mới (Giải mẹ kèm các bảng đấu con và cơ cấu giải thưởng)
- Body (`CreateTournamentRequest`):

```json
{
  "facilityId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "categoryId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "name": "string",
  "startDate": "2026-10-22T08:00:00Z",
  "endDate": "2026-10-22T08:00:00Z",
  "registrationDeadline": "2026-10-22T08:00:00Z",
  "imageUrl": "string",
  "rules": "string",
  "children": [
    {
      "name": "string",
      "categoryType": 0,
      "maxParticipants": 0,
      "entryFee": 0,
      "prizes": [
        {
          "position": "string",
          "rewardAmount": 0
        }
      ],
      "minTeamSize": 0,
      "maxTeamSize": 0
    }
  ]
}
```
- Response: `data`:

Object ẩn danh (tên field viết camelCase):

```csharp
new { parentId, prizeFund = totalPrizeFund }
```

### POST `/api/v1/tournaments/{id:guid}/court-blocks`

- Quyền: Đăng nhập, role `Owner,Admin`
- Mô tả: Lấy danh sách các giải đấu do CourtOwner đang đăng nhập tổ chức
- Body (`TournamentCourtBlockRequest`):

```json
{
  "courtIds": [
    "3fa85f64-5717-4562-b3fc-2c963f66afa6"
  ],
  "dateFrom": "2026-10-22T08:00:00Z",
  "dateTo": "2026-10-22T08:00:00Z",
  "startTime": "08:00:00",
  "endTime": "08:00:00"
}
```
- Response `data` (`TournamentCourtBlockResultResponse`):

```json
{
  "matchedSlots": 0,
  "blockedSlots": 0,
  "alreadyBlockedSlots": 0,
  "conflicts": [
    {
      "slotId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "courtId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "courtName": "string",
      "startTime": "2026-10-22T08:00:00Z",
      "endTime": "2026-10-22T08:00:00Z",
      "reason": "string",
      "bookingId": "3fa85f64-5717-4562-b3fc-2c963f66afa6"
    }
  ]
}
```

### POST `/api/v1/tournaments/{id:guid}/court-blocks/release`

- Quyền: Đăng nhập, role `Owner,Admin`
- Mô tả: Bỏ giữ khung giờ sân của giải (trả ca cho khách đặt). Bỏ trống bộ lọc = mọi ca chưa tới giờ đang giữ cho giải. Ca đã xếp cho trận chưa đá vẫn giữ cho trận đó
- Body (`TournamentCourtReleaseRequest`):

```json
{
  "courtIds": [
    "3fa85f64-5717-4562-b3fc-2c963f66afa6"
  ],
  "dateFrom": "2026-10-22T08:00:00Z",
  "dateTo": "2026-10-22T08:00:00Z",
  "startTime": "08:00:00",
  "endTime": "08:00:00"
}
```
- Response `data` (`TournamentCourtBlockResultResponse`):

```json
{
  "matchedSlots": 0,
  "blockedSlots": 0,
  "alreadyBlockedSlots": 0,
  "conflicts": [
    {
      "slotId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "courtId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "courtName": "string",
      "startTime": "2026-10-22T08:00:00Z",
      "endTime": "2026-10-22T08:00:00Z",
      "reason": "string",
      "bookingId": "3fa85f64-5717-4562-b3fc-2c963f66afa6"
    }
  ]
}
```

### GET `/api/v1/tournaments/{id:guid}/court-schedule`

- Quyền: Công khai
- Mô tả: Lịch sân của giải: các khung giờ đã giữ (gộp theo sân con) và các trận đã xếp sân
- Response `data` (`TournamentCourtScheduleResponse`):

```json
{
  "tournamentId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "tournamentName": "string",
  "blocks": [
    {
      "courtId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "courtName": "string",
      "startTime": "2026-10-22T08:00:00Z",
      "endTime": "2026-10-22T08:00:00Z",
      "slotCount": 0
    }
  ],
  "matches": [
    {
      "matchId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "roundName": "string",
      "status": "string",
      "courtId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "courtName": "string",
      "startTime": "2026-10-22T08:00:00Z",
      "endTime": "2026-10-22T08:00:00Z"
    }
  ]
}
```

### GET `/api/v1/tournaments/my-tournaments`

- Quyền: Đăng nhập, role `Owner`
- Response: `data`:

`List<MyTournamentOwnerResponse>`:

```json
[
  {
    "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
    "name": "string",
    "status": "string",
    "facilityId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
    "facilityName": "string",
    "categoryId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
    "categoryName": "string",
    "totalChildren": 0,
    "totalParticipants": 0,
    "startDate": "2026-10-22T08:00:00Z",
    "endDate": "2026-10-22T08:00:00Z",
    "registrationDeadline": "2026-10-22T08:00:00Z",
    "isRegistrationOpen": false,
    "imageUrl": "string",
    "children": [
      {
        "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
        "name": "string",
        "categoryType": "string",
        "categoryTypeName": "string",
        "registrationGuide": "string",
        "format": "string",
        "maxParticipants": 0,
        "minTeamSize": 0,
        "maxTeamSize": 0,
        "currentParticipants": 0,
        "availableSlots": 0,
        "entryFee": 0,
        "status": "string",
        "isRegistrationOpen": false,
        "prizes": [
          {
            "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
            "position": "string",
            "rewardAmount": 0
          }
        ]
      }
    ]
  }
]
```

### GET `/api/v1/facilities/{facilityId:guid}/tournaments`

- Quyền: Công khai
- Mô tả: Lấy danh sách giải đấu theo cơ sở thể thao
- Response: `data`:

`List<TournamentListResponse>`:

```json
[
  {
    "isPromoted": false,
    "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
    "name": "string",
    "status": "string",
    "format": "string",
    "facilityId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
    "facilityName": "string",
    "facilityAddress": "string",
    "categoryId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
    "categoryName": "string",
    "totalSubTournaments": 0,
    "startDate": "2026-10-22T08:00:00Z",
    "endDate": "2026-10-22T08:00:00Z",
    "registrationDeadline": "2026-10-22T08:00:00Z",
    "isRegistrationOpen": false,
    "imageUrl": "string"
  }
]
```

### POST `/api/v1/tournaments/{id:guid}/execute-random-pairing`

- Quyền: Đăng nhập, role `Owner,Admin`
- Mô tả: Bốc thăm ghép cặp ngẫu nhiên cho bảng đấu RANDOM_DOUBLES
- Response: `data`: luôn `null` (chỉ cần xem `statusCode` / `message`)

### POST `/api/v1/tournaments/{id:guid}/generate-bracket`

- Quyền: Đăng nhập, role `Owner,Admin`
- Mô tả: Chốt danh sách VĐV, sinh sơ đồ nhánh đấu loại trực tiếp và chuyển giải sang IN_PROGRESS
- Response: `data`: luôn `null` (chỉ cần xem `statusCode` / `message`)

### POST `/api/v1/tournaments/{id:guid}/participants`

- Quyền: Đăng nhập, role `Owner,Admin`
- Mô tả: Ban tổ chức / Chủ sân thêm VĐV hoặc Đội vào danh sách bảng đấu thủ công
- Body (`AddTournamentParticipantRequest`):

```json
{
  "userId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "phone": "string",
  "teamId": "3fa85f64-5717-4562-b3fc-2c963f66afa6"
}
```
- Response: `data` (tùy trường hợp):

Object ẩn danh (tên field viết camelCase):

```csharp
new {
        teamId = team.Id,
        teamName = team.Name,
        totalMembers = addedParticipants.Count
    }
```

Object ẩn danh (tên field viết camelCase):

```csharp
new {
        participantId = pId,
        userId = user.Id,
        fullName = user.FullName,
        phone = user.Phone
    }
```

### DELETE `/api/v1/tournaments/{id:guid}/participants/{participantId:guid}`

- Quyền: Đăng nhập, role `Owner,Admin`
- Mô tả: Ban tổ chức / Chủ sân xóa VĐV hoặc Đội khỏi danh sách bảng đấu (khi giải còn OPEN)
- Response: `data`: luôn `null` (chỉ cần xem `statusCode` / `message`)

### POST `/api/v1/tournaments/{id:guid}/check-in`

- Quyền: Đăng nhập, role `Owner,Admin`
- Mô tả: Điểm danh VĐV / Đội vào ngày thi đấu (quét QR code hoặc nhập participantId)
- Body (`CheckInTournamentRequest`):

```json
{
  "participantId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "qrCode": "string"
}
```
- Response: `data`:

Object ẩn danh (tên field viết camelCase):

```csharp
new {
        participantId = participant.Id,
        userId = participant.UserId,
        fullName = participant.User?.FullName,
        phone = participant.User?.Phone,
        teamId = participant.TeamId,
        teamName = participant.Team?.Name,
        tournamentId = participant.TournamentId,
        tournamentName = participant.Tournament.Name,
        isCheckedIn = true,
        checkedInAt = DateTimeOffset.UtcNow
    }
```

### GET `/api/v1/tournaments`

- Quyền: Công khai
- Mô tả: Lấy danh sách giải đấu công khai (hỗ trợ lọc theo facilityId, categoryId, status)
- Query: `facilityId` (Guid?), `categoryId` (Guid?), `status` (String)
- Response: `data`:

`List<TournamentListResponse>`:

```json
[
  {
    "isPromoted": false,
    "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
    "name": "string",
    "status": "string",
    "format": "string",
    "facilityId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
    "facilityName": "string",
    "facilityAddress": "string",
    "categoryId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
    "categoryName": "string",
    "totalSubTournaments": 0,
    "startDate": "2026-10-22T08:00:00Z",
    "endDate": "2026-10-22T08:00:00Z",
    "registrationDeadline": "2026-10-22T08:00:00Z",
    "isRegistrationOpen": false,
    "imageUrl": "string"
  }
]
```

### GET `/api/v1/tournaments/search`

- Quyền: Công khai
- Mô tả: Tìm giải đấu công khai: keyword (tên giải / tên bảng), facilityId, categoryId, status, registrationOpen=true, sortBy = upcoming (sắp diễn ra) | deadline (sắp hết hạn đăng ký) | newest. Có phân trang (page, pageSize)
- Query: `keyword` (String), `facilityId` (Guid?), `categoryId` (Guid?), `status` (String), `registrationOpen` (Boolean?), `sortBy` (String), `page` (Int32), `pageSize` (Int32)
- Response: `data`:

`PagedResponse<TournamentListResponse>`:

```json
{
  "page": 0,
  "pageSize": 0,
  "totalItems": 0,
  "totalPages": 0,
  "items": [
    {
      "isPromoted": false,
      "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "name": "string",
      "status": "string",
      "format": "string",
      "facilityId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "facilityName": "string",
      "facilityAddress": "string",
      "categoryId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "categoryName": "string",
      "totalSubTournaments": 0,
      "startDate": "2026-10-22T08:00:00Z",
      "endDate": "2026-10-22T08:00:00Z",
      "registrationDeadline": "2026-10-22T08:00:00Z",
      "isRegistrationOpen": false,
      "imageUrl": "string"
    }
  ]
}
```

### GET `/api/v1/tournaments/my-matches`

- Quyền: Đăng nhập
- Mô tả: Lịch thi đấu của tôi (cá nhân / đội), sắp theo giờ thi đấu; lọc from / to theo ngày (giờ Việt Nam)
- Query: `from` (DateTime?), `to` (DateTime?)
- Response: `data`:

`List<MyMatchResponse>`:

```json
[
  {
    "matchId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
    "tournamentId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
    "tournamentName": "string",
    "parentTournamentId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
    "parentTournamentName": "string",
    "roundName": "string",
    "status": "string",
    "startTime": "2026-10-22T08:00:00Z",
    "endTime": "2026-10-22T08:00:00Z",
    "courtName": "string",
    "facilityId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
    "facilityName": "string",
    "facilityAddress": "string",
    "mySideName": "string",
    "opponentName": "string",
    "winnerName": "string"
  }
]
```

### PUT `/api/v1/tournaments/{id:guid}`

- Quyền: Đăng nhập, role `Owner,Admin`
- Mô tả: Chủ sân / Admin sửa thông tin chung của giải (tên, ngày thi đấu, hạn đăng ký, ảnh, điều lệ). Truyền id giải mẹ hoặc bảng con đều được
- Body (`UpdateTournamentInfoRequest`):

```json
{
  "name": "string",
  "startDate": "2026-10-22T08:00:00Z",
  "endDate": "2026-10-22T08:00:00Z",
  "registrationDeadline": "2026-10-22T08:00:00Z",
  "imageUrl": "string",
  "rules": "string"
}
```
- Response: `data`: luôn `null` (chỉ cần xem `statusCode` / `message`)

### GET `/api/v1/tournaments/my-registrations`

- Quyền: Đăng nhập
- Mô tả: Lấy danh sách các giải đấu mà Player đang đăng nhập đã đăng ký tham gia
- Response: `data`:

`List<MyTournamentRegistrationResponse>`:

```json
[
  {
    "participantId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
    "tournamentId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
    "tournamentName": "string",
    "parentTournamentId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
    "parentTournamentName": "string",
    "categoryType": "string",
    "facilityId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
    "facilityName": "string",
    "entryFee": 0,
    "paymentStatus": "string",
    "tournamentStatus": "string",
    "qrCode": "string",
    "teamId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
    "teamName": "string",
    "startDate": "2026-10-22T08:00:00Z",
    "endDate": "2026-10-22T08:00:00Z",
    "registrationDeadline": "2026-10-22T08:00:00Z",
    "isRegistrationOpen": false,
    "imageUrl": "string"
  }
]
```

### GET `/api/v1/tournaments/{id:guid}`

- Quyền: Công khai
- Mô tả: Xem chi tiết giải đấu (giải mẹ & các bảng con hoặc bảng con cụ thể)
- Response: `data`:

`List<TournamentDetailResponse>`:

```json
[
  {
    "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
    "name": "string",
    "status": "string",
    "format": "string",
    "facilityId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
    "facilityName": "string",
    "facilityAddress": "string",
    "categoryId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
    "categoryName": "string",
    "sportRulesDescription": "string",
    "parentTournamentId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
    "parentTournamentName": "string",
    "categoryType": "string",
    "categoryTypeName": "string",
    "registrationGuide": "string",
    "maxParticipants": 0,
    "minTeamSize": 0,
    "maxTeamSize": 0,
    "currentParticipants": 0,
    "availableSlots": 0,
    "entryFee": 0,
    "startDate": "2026-10-22T08:00:00Z",
    "endDate": "2026-10-22T08:00:00Z",
    "registrationDeadline": "2026-10-22T08:00:00Z",
    "isRegistrationOpen": false,
    "imageUrl": "string",
    "rules": "string",
    "prizes": [
      {
        "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
        "position": "string",
        "rewardAmount": 0
      }
    ],
    "children": [
      {
        "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
        "name": "string",
        "categoryType": "string",
        "categoryTypeName": "string",
        "registrationGuide": "string",
        "format": "string",
        "maxParticipants": 0,
        "minTeamSize": 0,
        "maxTeamSize": 0,
        "currentParticipants": 0,
        "availableSlots": 0,
        "entryFee": 0,
        "status": "string",
        "isRegistrationOpen": false,
        "prizes": [
          {
            "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
            "position": "string",
            "rewardAmount": 0
          }
        ]
      }
    ]
  }
]
```

### GET `/api/v1/tournaments/{id:guid}/participants`

- Quyền: Công khai
- Mô tả: Xem danh sách VĐV đã đăng ký tham gia giải đấu
- Response: `data`:

`List<TournamentParticipantResponse>`:

```json
[
  {
    "participantId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
    "tournamentId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
    "userId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
    "fullName": "string",
    "username": "string",
    "phone": "string",
    "avatarUrl": "string",
    "teamId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
    "teamName": "string",
    "paymentStatus": "string",
    "qrCode": "string",
    "isCheckedIn": false,
    "teamMembers": [
      {
        "accountId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
        "fullName": "string",
        "phone": "string",
        "avatarUrl": "string",
        "joinedAt": "2026-10-22T08:00:00Z"
      }
    ]
  }
]
```

### GET `/api/v1/tournaments/{id:guid}/qr-ticket`

- Quyền: Đăng nhập
- Mô tả: Lấy mã QR vé tham dự của VĐV để quét điểm danh tại cơ sở thi đấu
- Response: `data`:

`TournamentQrTicketResponse`:

```json
{
  "tournamentId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "tournamentName": "string",
  "categoryType": "string",
  "facilityId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "facilityName": "string",
  "facilityAddress": "string",
  "participantId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "userId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "fullName": "string",
  "teamName": "string",
  "qrCode": "string",
  "paymentStatus": "string",
  "tournamentStatus": "string"
}
```

### POST `/api/v1/tournaments/{id:guid}/join`

- Quyền: Đăng nhập
- Mô tả: Đăng ký tham gia bảng đấu (khấu trừ lệ phí và đóng băng vào ví)
- Query: `teamId` (Guid?)
- Response: `data`:

Object ẩn danh (tên field viết camelCase):

```csharp
new {
        participantId = callerParticipantId,
        tournamentId = tour.Id,
        tournamentName = tour.Name,
        entryFee = tour.EntryFee,
        qrCode,
        paymentStatus = PaymentStatus.PAID.ToString()
    }
```

### POST `/api/v1/tournaments/{id:guid}/cancel`

- Quyền: Đăng nhập
- Mô tả: Hủy đăng ký / Rút lui khỏi giải đấu và hoàn lại lệ phí về ví (khi giải còn OPEN)
- Response: `data`: luôn `null` (chỉ cần xem `statusCode` / `message`)

### PATCH `/api/v1/tournaments/{id:guid}/cancel-tournament`

- Quyền: Đăng nhập, role `Owner,Admin`
- Mô tả: Chủ sân / Admin hủy giải (giải mẹ thì hủy mọi bảng con chưa kết thúc): hoàn lệ phí, trả quỹ thưởng chưa dùng, trả ca sân, thông báo người tham gia
- Body (`ReasonRequest`):

```json
{
  "reason": "string"
}
```
- Response: `data`:

Object ẩn danh (tên field viết camelCase):

```csharp
new { cancelledTournaments = targetIds, refundedEntryFees = refunded, prizeFundReturned = prizeReturned, notifiedUsers = userIds.Count }
```

### DELETE `/api/v1/tournaments/{id:guid}`

- Quyền: Đăng nhập, role `Owner,Admin`
- Mô tả: Xóa giải (kèm bảng con) khi chưa có ai đăng ký hoặc giải đã bị hủy
- Response: `data`:

Object ẩn danh (tên field viết camelCase):

```csharp
new { deletedTournaments = ids, prizeFundReturned = prizeReturned }
```

### GET `/api/v1/tournaments/{id:guid}/bracket`

- Quyền: Công khai
- Mô tả: Xem sơ đồ nhánh đấu trực tiếp
- Response: `data`:

Biến `result`:

```csharp
bracket.Select(m => new
    {
        m.Id,
        m.MatchIndex,
        m.RoundName,
        m.Status,
        m.CourtSlotId,
        StartTime = m.CourtSlot?.StartTime,
        EndTime = m.CourtSlot?.EndTime,
        CourtId = m.CourtSlot?.CourtId,
        CourtName = m.CourtSlot?.Court?.Name,
        P1 = m.Participant1?.Team?.Name ?? m.Participant1?.User?.FullName ?? "TBD",
        P2 = m.Participant2?.Team?.Name ?? m.Participant2?.User?.FullName ?? "TBD",
        Winner = m.Winner?.Team?.Name ?? m.Winner?.User?.FullName,
        Scores = m.Scores.OrderBy(s => s.SetNumber).Select(s => new { s.SetNumber, s.ScoreP1, s.ScoreP2, IsTiebreak = s.SetNumber == SportScoringRules.TiebreakSetNumber })
    })
```

## UploadController

_Tải ảnh dùng chung (ảnh bằng chứng khiếu nại, ảnh đánh giá, ảnh bìa giải đấu...): trả về url để gửi kèm các API khác (vd evidenceImageUrls khi tạo khiếu nại, imageUrl khi tạo giải)_

### POST `/api/v1/uploads/images`

- Quyền: Đăng nhập
- Mô tả: Tải 1 ảnh (multipart/form-data, field "file"; JPG / PNG / WEBP, tối đa 5MB). purpose: report (bằng chứng khiếu nại) | review | tournament | general (mặc định)
- Form-data: `file` (file)
- Query: `purpose` (String)
- Response `data` (`UploadImageResponse`):

```json
{
  "url": "string"
}
```

## UserSportController

_Môn yêu thích + trình độ tự đánh giá của người dùng_

### GET `/api/auth/me/sports`

- Quyền: Đăng nhập
- Response `data` (`List<UserSportResponse>`):

```json
[
  {
    "sportCategoryId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
    "sportName": "string",
    "skillLevel": "string"
  }
]
```

### PUT `/api/auth/me/sports`

- Quyền: Đăng nhập
- Mô tả: Thay toàn bộ môn yêu thích (tối đa 10). skillLevel: BEGINNER | INTERMEDIATE | ADVANCED | PROFESSIONAL
- Body (`UpdateUserSportsRequest`):

```json
{
  "sports": [
    {
      "sportCategoryId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "skillLevel": "string"
    }
  ]
}
```
- Response `data` (`List<UserSportResponse>`):

```json
[
  {
    "sportCategoryId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
    "sportName": "string",
    "skillLevel": "string"
  }
]
```

## WalletController

### GET `/api/v1/wallet`

- Quyền: Đăng nhập
- Response `data` (`WalletResponse`):

```json
{
  "walletId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "balance": 0,
  "frozenBalance": 0,
  "availableBalance": 0,
  "totalBalance": 0
}
```

### GET `/api/v1/wallet/deposits/{orderCode}`

- Quyền: Đăng nhập
- Mô tả: Trạng thái 1 lần nạp tiền qua PayOS (PENDING_PAYMENT | SUCCESS | CANCELLED | EXPIRED | FAILED)
- Response: `data`:

Object ẩn danh (tên field viết camelCase):

```csharp
new { orderCode, amount = tx.Amount, status = tx.Status, createdAt = tx.CreatedAt, expiresAt }
```

### POST `/api/v1/wallet/deposits/{orderCode}/cancel`

- Quyền: Đăng nhập
- Mô tả: Hủy yêu cầu nạp tiền chưa thanh toán
- Response: `data`: luôn `null` (chỉ cần xem `statusCode` / `message`)

### POST `/api/v1/wallet/deposit`

- Quyền: Đăng nhập
- Mô tả: Nạp tiền thật qua PayOS: trả về link / mã VietQR, tiền vào ví khi chuyển khoản xong (PayOS gọi webhook). Chưa cấu hình PayOS thì trả 503
- Body (`DepositRequest`):

```json
{
  "amount": 0,
  "returnUrl": "string",
  "cancelUrl": "string"
}
```
- Response: `data`:

Object ẩn danh (tên field viết camelCase):

```csharp
new { orderCode, amount = request.Amount, status = tx.Status, checkoutUrl = link.CheckoutUrl, qrCode = link.QrCode, expiresAt }
```

### GET `/api/v1/wallet/transactions`

- Quyền: Đăng nhập
- Mô tả: Lịch sử giao dịch của tôi. Lọc: type (DEPOSIT | FREEZE | PAYOUT | REFUND | RELEASE), status, from / to (giờ Việt Nam). Mỗi giao dịch có balanceChange: + tiền vào, - tiền ra, 0 nếu chỉ dịch chuyển tiền đang tạm giữ
- Query: `type` (String), `status` (String), `from` (DateTime?), `to` (DateTime?), `page` (Int32), `pageSize` (Int32)
- Response `data` (`WalletTransactionPageResponse`):

```json
{
  "page": 0,
  "pageSize": 0,
  "totalItems": 0,
  "items": [
    {
      "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "type": "string",
      "amount": 0,
      "status": "string",
      "description": "string",
      "balanceChange": 0,
      "note": "string",
      "referenceId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "orderCode": "string",
      "createdAt": "2026-10-22T08:00:00Z"
    }
  ]
}
```

### GET `/api/v1/wallet/transactions/{transactionId:guid}`

- Quyền: Đăng nhập
- Mô tả: Chi tiết 1 giao dịch trong ví của tôi
- Response `data` (`WalletTransactionResponse`):

```json
{
  "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "type": "string",
  "amount": 0,
  "status": "string",
  "description": "string",
  "balanceChange": 0,
  "note": "string",
  "referenceId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "orderCode": "string",
  "createdAt": "2026-10-22T08:00:00Z"
}
```

### GET `/api/v1/wallet/owner/earnings`

- Quyền: Đăng nhập, role `Owner`
- Mô tả: Thu nhập của chủ sân trong kỳ (from / to theo giờ Việt Nam, mặc định 30 ngày): tiền đặt sân đang giữ (chưa tới hạn chuyển), tiền đặt sân / phí hủy đã nhận, phí nền tảng, phí tham gia giải, tiền thưởng đã trả, quỹ thưởng đang giữ, doanh thu tiền mặt tại quầy
- Query: `from` (DateTime?), `to` (DateTime?)
- Response `data` (`OwnerEarningsResponse`):

```json
{
  "from": "2026-10-22T08:00:00Z",
  "to": "2026-10-22T08:00:00Z",
  "balance": 0,
  "frozenBalance": 0,
  "pendingBookingAmount": 0,
  "pendingBookings": 0,
  "settlementHoldHours": 0,
  "bookingEarnings": 0,
  "cancellationFeeEarnings": 0,
  "platformFees": 0,
  "tournamentFeeEarnings": 0,
  "prizesPaid": 0,
  "prizeFundsHeld": 0,
  "walkInCashRevenue": 0,
  "promotionSpending": 0,
  "withdrawn": 0,
  "netIncome": 0,
  "byFacility": [
    {
      "facilityId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "facilityName": "string",
      "bookingEarnings": 0,
      "cancellationFeeEarnings": 0,
      "pendingBookingAmount": 0
    }
  ]
}
```

## WithdrawalController

_Chủ sân và người chơi lưu tài khoản ngân hàng, rút tiền từ ví (Admin duyệt thủ công). Người chơi có tiền trong ví từ hoàn tiền, tiền chủ kèo LFG nhận về..._

### GET `/api/v1/wallet/bank-account`

- Quyền: Đăng nhập, role `Owner,Player`
- Response `data` (`BankAccountResponse`):

```json
{
  "bankName": "string",
  "bankAccountNumber": "string",
  "bankAccountHolder": "string"
}
```

### PUT `/api/v1/wallet/bank-account`

- Quyền: Đăng nhập, role `Owner,Player`
- Mô tả: Lưu tài khoản ngân hàng nhận tiền (số tài khoản 6-20 chữ số; tên chủ tài khoản được viết hoa)
- Body (`BankAccountRequest`):

```json
{
  "bankName": "string",
  "bankAccountNumber": "string",
  "bankAccountHolder": "string"
}
```
- Response `data` (`BankAccountResponse`):

```json
{
  "bankName": "string",
  "bankAccountNumber": "string",
  "bankAccountHolder": "string"
}
```

### POST `/api/v1/wallet/withdrawals`

- Quyền: Đăng nhập, role `Owner,Player`
- Mô tả: Gửi yêu cầu rút tiền về tài khoản đã lưu: tối thiểu 50.000đ, không rút khi ví âm, mỗi lúc chỉ 1 yêu cầu chờ xử lý. Tiền bị giữ tạm ngay tới khi Admin xác nhận đã chuyển hoặc từ chối
- Body (`CreateWithdrawalRequest`):

```json
{
  "amount": 0
}
```
- Response `data` (`WithdrawalResponse`):

```json
{
  "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "userId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "fullName": "string",
  "email": "string",
  "phone": "string",
  "amount": 0,
  "bankName": "string",
  "bankAccountNumber": "string",
  "bankAccountHolder": "string",
  "status": "string",
  "rejectReason": "string",
  "bankTransactionRef": "string",
  "processedAt": "2026-10-22T08:00:00Z",
  "createdAt": "2026-10-22T08:00:00Z"
}
```

### GET `/api/v1/wallet/withdrawals`

- Quyền: Đăng nhập, role `Owner,Player`
- Query: `page` (Int32), `pageSize` (Int32)
- Response `data` (`PagedResponse<WithdrawalResponse>`):

```json
{
  "page": 0,
  "pageSize": 0,
  "totalItems": 0,
  "totalPages": 0,
  "items": [
    {
      "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "userId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "fullName": "string",
      "email": "string",
      "phone": "string",
      "amount": 0,
      "bankName": "string",
      "bankAccountNumber": "string",
      "bankAccountHolder": "string",
      "status": "string",
      "rejectReason": "string",
      "bankTransactionRef": "string",
      "processedAt": "2026-10-22T08:00:00Z",
      "createdAt": "2026-10-22T08:00:00Z"
    }
  ]
}
```

### POST `/api/v1/wallet/withdrawals/{id:guid}/cancel`

- Quyền: Đăng nhập, role `Owner,Player`
- Mô tả: Hủy yêu cầu rút tiền đang chờ xử lý (tiền trả lại ví)
- Response `data` (`WithdrawalResponse`):

```json
{
  "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "userId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "fullName": "string",
  "email": "string",
  "phone": "string",
  "amount": 0,
  "bankName": "string",
  "bankAccountNumber": "string",
  "bankAccountHolder": "string",
  "status": "string",
  "rejectReason": "string",
  "bankTransactionRef": "string",
  "processedAt": "2026-10-22T08:00:00Z",
  "createdAt": "2026-10-22T08:00:00Z"
}
```

## Bảng giá trị Enum

### CourtSlotStatus

| Giá trị | Tên |
|---|---|
| 0 | Available |
| 1 | Locking |
| 2 | Booked |
| 3 | Maintenance |
| 4 | Reserved |

### DayOfWeek

| Giá trị | Tên |
|---|---|
| 0 | Sunday |
| 1 | Monday |
| 2 | Tuesday |
| 3 | Wednesday |
| 4 | Thursday |
| 5 | Friday |
| 6 | Saturday |

### TournamentCategoryType

| Giá trị | Tên |
|---|---|
| 0 | SINGLES |
| 1 | PREMADE_TEAMS |
| 2 | RANDOM_DOUBLES |

