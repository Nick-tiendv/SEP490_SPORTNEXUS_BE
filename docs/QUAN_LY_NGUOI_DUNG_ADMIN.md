# Luồng Người dùng của Admin: Quản lý người dùng và Quản lý chủ sân

> Rà soát code nhánh `feature/SCRUM-40-Fix-LFG-Cancel-Booking` ngày 27/11/2026.
> **Cập nhật 27/11/2026: BE đã sửa toàn bộ 13 mục ở mục 4** (test: `SEP490_SPORTNEXUS.Tests/AdminUserManagementFixTests.cs`; migration `AccountLockReason`). Đã chốt nghiệp vụ: **khóa chủ sân = chủ sân vẫn đăng nhập, vận hành đơn đã có (quét QR, điểm danh, kết thúc ca); cơ sở ngừng nhận đặt mới, không tạo cơ sở / giải mới, không rút tiền**; **không cho nâng tài khoản lên Admin qua `PUT` / `POST /api/accounts`**. Hướng dẫn FE: `docs/FE_QUAN_LY_NGUOI_DUNG_ADMIN.md`.
> Các bảng case ở mục 2, 3 mô tả hiện trạng **trước khi sửa**; cột trạng thái sau sửa ở mục 4.
> Code chính: `AccountsController` + `AccountService` (quản lý tài khoản), `AdminOwnerVerificationController` + `UserProfileService` phần eKYC (duyệt chủ sân), `Program.cs` `OnTokenValidated` (chặn phiên khi khóa), `FacilityRules` (cơ sở nào được nhận đặt).
> Test hiện có: `SEP490_SPORTNEXUS.Tests/AccountProfileTests.cs` (`AccountServiceTests`), `Review3AdminTests.cs` (bảo vệ tài khoản Admin).
> Tài liệu liên quan: `docs/FE_CHANGES_REVIEW2.md` (luật bảo vệ Admin), `docs/API_RESPONSES.md` mục AccountsController.

## Mục lục

1. [Tổng quan màn hình và API](#1-tổng-quan-màn-hình-và-api)
2. [Quản lý người dùng](#2-quản-lý-người-dùng)
3. [Quản lý chủ sân (duyệt eKYC, khóa chủ sân)](#3-quản-lý-chủ-sân-duyệt-ekyc-khóa-chủ-sân)
4. [Tổng hợp vấn đề và đề xuất sửa](#4-tổng-hợp-vấn-đề-và-đề-xuất-sửa)
5. [Ảnh hưởng FE và việc FE cần làm sau khi BE sửa](#5-ảnh-hưởng-fe-và-việc-fe-cần-làm-sau-khi-be-sửa)

---

## 1. Tổng quan màn hình và API

| Màn hình Admin | API | Ghi chú |
|---|---|---|
| Danh sách người dùng | `GET /api/accounts` | Trả **toàn bộ** tài khoản chưa xóa (cả Admin), **không phân trang / lọc / tìm kiếm** – FE tự lọc |
| Chi tiết người dùng | `GET /api/accounts/{id}` | |
| Tra cứu theo SĐT | `GET /api/accounts/admin/by-phone?phone=` | Chấp nhận `0…`, `+84…`, `84…`, có dấu cách / gạch |
| Tạo tài khoản | `POST /api/accounts` | `roleId` Player / Owner / Admin; `password` bỏ trống = tự sinh |
| Tạo Admin | `POST /api/auth/register-admin` | Admin mới tạo được |
| Sửa tài khoản | `PUT /api/accounts/{id}` | Chỉ đổi `roleId`, `fairPlayScore`, `isActive` |
| Khóa / mở khóa | `PATCH /api/accounts/{id}/toggle-status` | Khóa = thu hồi mọi phiên |
| Xóa | `DELETE /api/accounts/{id}` | Xóa mềm |
| Danh sách hồ sơ eKYC | `GET /api/v1/admin/owner-verifications?status&keyword&page&pageSize` | PENDING lên đầu, CCCD che còn 4 số cuối, không trả ảnh |
| Chi tiết hồ sơ eKYC | `GET /api/v1/admin/owner-verifications/{id}` | Đủ số CCCD + link ảnh có chữ ký; mỗi lần mở ghi `AuditLogs` (`VIEW_KYC`) |
| Duyệt / từ chối | `PATCH …/{id}/approve`, `PATCH …/{id}/reject` body `{ reason }` | Gửi thông báo cho người dùng |
| Cơ sở của một chủ sân | `GET /api/v1/admin/facilities?ownerId=` | Chi tiết cơ sở có `ownerIsActive` |
| Điểm Fair Play (đúng luồng) | `POST /api/v1/admin/fair-play/users/{userId}/adjust` | Có lý do, ghi lịch sử, báo người dùng |

Vòng đời tài khoản nhìn từ phía Admin:

```mermaid
flowchart LR
    A[Đăng ký / Google / Facebook<br/>hoặc Admin tạo] --> B[ACTIVE]
    B -->|toggle-status / PUT isActive=false| C[LOCKED<br/>thu hồi mọi phiên]
    C -->|toggle-status| B
    B -->|DELETE: ví = 0, không sở hữu cơ sở| D[DELETED - xóa mềm<br/>nhả SĐT / email, bỏ liên kết MXH]
    C -->|DELETE| D
    B -->|Chủ sân gửi eKYC| E[eKYC PENDING]
    E -->|approve| F[APPROVED<br/>được tạo cơ sở]
    E -->|reject + lý do| G[REJECTED<br/>gửi lại được]
    G --> E
```

---

## 2. Quản lý người dùng

### 2.1 Đang xử lý như nào

**Danh sách / chi tiết / tra SĐT** (`AccountService.GetAllAsync`, `GetByIdAsync`, `GetByPhoneAsync`)
- Trả `id, username, fullName, phone, email, avatarUrl, fairPlayScore, isActive, roleId, roleName, walletBalance, createAt, modifiedAt`.
- `GetAll` bỏ tài khoản đã xóa; `GetById` và `by-phone` **không** bỏ (trả cả tài khoản đã xóa, không có cờ `isDeleted`).

**Tạo** (`CreateAsync`)
1. Kiểm tra định dạng như đăng ký (`AccountRules.ValidateNewAccount`): username 3–30 ký tự `[a-zA-Z0-9._]`, SĐT Việt Nam, email, họ tên 2–100, mật khẩu 6–64 (bỏ trống thì bỏ qua).
2. `fairPlayScore` 0–100, `avatarUrl` http/https.
3. Trùng username / SĐT / email (bỏ qua tài khoản đã xóa với SĐT, email).
4. `roleId` phải tồn tại. Mật khẩu trống → hash một Guid ngẫu nhiên. Ví được tạo lười khi phát sinh giao dịch đầu tiên.

**Sửa** (`UpdateAsync`)
1. Nếu body đổi bất kỳ thông tin cá nhân nào (username, password, fullName, phone, email, avatarUrl) → **403**. Gửi lại đúng giá trị cũ thì không bị chặn.
2. Tài khoản đích là Admin: không cho `isActive=false` hoặc đổi `roleId` khác Admin → 403.
3. Đổi `roleId` (phải tồn tại), `fairPlayScore` (0–100, **gán thẳng**), `isActive`. `isActive=false` → `TokenRevokedAt = now` + thu hồi refresh token.

**Khóa / mở khóa** (`ToggleStatusAsync`): đảo `IsActive`. Chặn khóa Admin đang hoạt động (mở lại Admin đang bị khóa thì được). Khi khóa: thu hồi mọi phiên. Không lý do, không thông báo.

**Xóa** (`DeleteAsync`): 404 / 400 nếu đã xóa / 403 nếu Admin / 400 nếu ví còn `Balance` hoặc `FrozenBalance` ≠ 0 / 400 nếu còn sở hữu cơ sở chưa xóa. Sau đó `AccountRules.MarkDeleted` (IsDeleted, IsActive=false, TokenRevokedAt, bỏ GoogleId / FacebookId) + thu hồi refresh token.

**Chặn phiên sau khi khóa / xóa** (`Program.cs` `OnTokenValidated`): mọi request có JWT đều đọc DB: `!IsActive` → 401; phiên (`sid`) không còn refresh token → 401; token cấp trước `TokenRevokedAt` → 401. Đăng nhập lại: tài khoản khóa → 403 "Tài khoản của bạn đã bị vô hiệu hóa…", đã xóa → 401.

### 2.2 Happy case

| # | Tình huống | Kết quả |
|---|---|---|
| U1 | Admin mở danh sách người dùng | 200, mọi tài khoản chưa xóa kèm vai trò, số dư ví, điểm Fair Play |
| U2 | Xem chi tiết 1 người | 200 |
| U3 | Tra SĐT dạng `+84 912 345 678` | 200, tìm ra tài khoản `0912345678` |
| U4 | Tạo người chơi / chủ sân đủ thông tin | 201 "Tạo tài khoản thành công" |
| U5 | Tạo tài khoản không nhập mật khẩu | 201, mật khẩu ngẫu nhiên |
| U6 | Khóa người chơi | 200 "Đã khóa tài khoản thành công và thu hồi phiên đăng nhập."; app người đó bị 401 ngay request kế tiếp |
| U7 | Mở khóa | 200 "Đã kích hoạt tài khoản.", người dùng đăng nhập lại được |
| U8 | Đổi vai trò Player ↔ Owner | 200 |
| U9 | Xóa tài khoản ví = 0, không có cơ sở | 200 "Đã xóa tài khoản"; SĐT / email đăng ký lại được |

### 2.3 Unhappy case

| # | Tình huống | Đã xử lý | Kết quả hiện tại |
|---|---|---|---|
| U10 | Id không tồn tại (xem / sửa / khóa / xóa) | Có | 404 "Không tìm thấy tài khoản" |
| U11 | Tra SĐT rỗng | Có | 400 "Số điện thoại không được để trống" |
| U12 | Tạo trùng username / SĐT / email | Có | 400 "Tên đăng nhập đã tồn tại." / "Số điện thoại này đã được sử dụng." / "Email này đã được sử dụng." |
| U13 | Tạo sai định dạng, Fair Play ngoài 0–100, avatar không phải http(s), roleId sai | Có | 400 kèm câu lỗi tương ứng |
| U14 | Sửa họ tên / SĐT / email / mật khẩu / avatar của người dùng | Có | 403 "Admin không có quyền thay đổi thông tin cá nhân…" |
| U15 | Khóa / xóa / hạ vai trò Admin (kể cả chính mình) | Có | 403 "Không thể khóa, xóa hoặc đổi vai trò tài khoản Quản trị viên." |
| U16 | Xóa khi ví còn tiền / tiền đang giữ | Có | 400 "Ví của tài khoản vẫn còn số dư…" |
| U17 | Xóa chủ sân còn cơ sở | Có | 400 "Tài khoản đang sở hữu cơ sở thể thao…" |
| U18 | Xóa tài khoản đã xóa | Có | 400 "Tài khoản đã bị xóa trước đó" |
| U19 | Người dùng bị khóa đang dùng app / đăng nhập lại | Có | 401 mọi API / 403 khi đăng nhập |
| U20 | Gọi API quản lý bằng tài khoản không phải Admin | Có | 403 (`[Authorize(Roles="Admin")]`) |
| U21 | **Xóa người chơi còn lịch đặt sân sắp tới** | **Không** | 200, xóa được. Đơn PAID / PENDING vẫn giữ ca, người góp tiền vẫn chờ. Trong khi tự xóa tài khoản (`DeleteMyAccountAsync`) thì chặn case này → **AU-3** |
| U22 | **Khóa chủ sân đang có cơ sở hoạt động** | **Không** | Cơ sở vẫn hiện công khai và **vẫn nhận đặt sân** (`FacilityRules.IsPublic / IsBookable` không xét `Owner.IsActive`); chủ sân không đăng nhập được để quét QR / điểm danh / phản hồi khiếu nại → khiếu nại quá 48h làm cơ sở bị tạm ngưng dây chuyền → **AO-1** |
| U23 | **Đổi vai trò Owner → Player khi đang có cơ sở** | **Không** | 200. Cơ sở vẫn chạy nhưng chủ là "Người chơi": các API `[Authorize(Roles="Owner")]` trả 403 → chủ sân mất quyền quản lý cơ sở của mình → **AU-2** |
| U24 | **Đổi vai trò nhưng phiên cũ vẫn mang vai trò cũ** | **Không** | Không thu hồi token khi đổi `roleId`; access token mặc định sống `Jwt:ExpireDays = 7` ngày (nếu môi trường không cấu hình `Jwt:AccessTokenMinutes`) → người bị hạ quyền vẫn dùng quyền cũ tới khi token hết hạn / refresh → **AU-1** |
| U25 | **Nâng Player / Owner lên Admin qua `PUT`** | Một phần | Được phép, nhưng sau đó luật U15 làm việc này **không đảo ngược được** (không hạ, không khóa, không xóa được nữa). Không xác nhận, không ghi log → **AU-6** |
| U26 | **Sửa `fairPlayScore` qua `PUT`** | Một phần | Gán thẳng điểm, **không** ghi `FairPlayAdjustments`, không lý do, không báo người dùng; áp được cả cho Admin. Luồng đúng là `POST /admin/fair-play/users/{id}/adjust` → **AU-4** |
| U27 | Khóa / mở khóa / sửa tài khoản **đã xóa** | **Không** | `ToggleStatus` / `Update` không xét `IsDeleted` → "mở khóa" được tài khoản đã xóa (IsActive = true, IsDeleted = true). Không đăng nhập được nên không nguy hiểm nhưng dữ liệu mâu thuẫn; `GetById` / `by-phone` vẫn trả tài khoản đã xóa không có cờ → FE hiển thị như tài khoản thường → **AU-5** |
| U28 | Khóa không lý do, người dùng không biết vì sao | **Không** | Không lưu lý do, không gửi thông báo / email, không ghi `AuditLogs` ai khóa lúc nào → **AU-7** |
| U29 | Danh sách người dùng lớn | **Không** | Trả hết một lần, có subquery số dư ví cho từng dòng; FE phải lọc / phân trang phía client → **AU-8** |
| U30 | Tạo tài khoản không mật khẩu – người dùng đăng nhập bằng gì? | Một phần | Mật khẩu ngẫu nhiên không ai biết, `IsPhoneVerified = false`, không gửi thông tin đăng nhập. Người dùng chỉ vào được qua "Quên mật khẩu" (OTP SĐT) hoặc Google / Facebook cùng email → ghi rõ cho FE (không đề xuất sửa BE) |

---

## 3. Quản lý chủ sân (duyệt eKYC, khóa chủ sân)

### 3.1 Đang xử lý như nào

Không có API "danh sách chủ sân" riêng: FE lấy `GET /api/accounts` lọc `roleName = "Owner"`, ghép với `GET /api/v1/admin/owner-verifications` và `GET /api/v1/admin/facilities?ownerId=`.

**Người dùng gửi hồ sơ** (`SubmitVerificationAsync`, cả Owner và Player): họ tên ≤ 100, CCCD đúng 12 số, ≥ 18 tuổi, đủ 3 ảnh (CCCD trước / sau, chân dung cầm CCCD), giấy phép KD tùy chọn. Chặn gửi khi đang PENDING / đã APPROVED, chặn CCCD đã duyệt cho tài khoản khác (409). CCCD được mã hóa + hash, ảnh lưu riêng tư.

**Admin duyệt** (`ReviewVerificationAsync`):
1. Từ chối bắt buộc lý do ≤ 500 ký tự.
2. Hồ sơ phải tồn tại (404) và đang PENDING (400 "Hồ sơ đã được xử lý trước đó").
3. Duyệt: kiểm tra lại CCCD chưa được duyệt cho tài khoản khác (409).
4. Lưu `Status`, `RejectReason`, `ReviewedById`, `ReviewedAt`; gửi thông báo SYSTEM (chủ sân: "có thể tạo cơ sở ngay"; người chơi: "có thể gửi yêu cầu tổ chức giải tại cơ sở"). **Không đổi vai trò.**
5. Tác dụng: `FacilityService` chỉ cho tạo cơ sở khi eKYC mới nhất = APPROVED.

**Khóa chủ sân**: dùng chung `toggle-status` (mục 2). Chỉ chặn đăng nhập, không đụng tới cơ sở / đơn / giải.

### 3.2 Happy case

| # | Tình huống | Kết quả |
|---|---|---|
| O1 | Mở danh sách hồ sơ | 200, PENDING trước, mới nhất trước, CCCD `********1234` |
| O2 | Lọc `status=PENDING`, tìm theo tên / email / SĐT | 200, phân trang |
| O3 | Mở chi tiết hồ sơ | 200, đủ CCCD + ảnh; ghi `AuditLogs VIEW_KYC` |
| O4 | Duyệt hồ sơ | 200 "Đã duyệt hồ sơ"; chủ sân nhận thông báo, tạo cơ sở được |
| O5 | Từ chối kèm lý do | 200 "Đã từ chối hồ sơ"; chủ sân nhận lý do, gửi lại được (hồ sơ mới quay về PENDING) |
| O6 | Xem cơ sở của 1 chủ sân | `GET /admin/facilities?ownerId=` 200 |

### 3.3 Unhappy case

| # | Tình huống | Đã xử lý | Kết quả hiện tại |
|---|---|---|---|
| O7 | `status` sai giá trị | Có | 400 "status chỉ nhận: PENDING, APPROVED, REJECTED" |
| O8 | Hồ sơ không tồn tại | Có | 404 "Không tìm thấy hồ sơ xác minh" |
| O9 | Từ chối không lý do / lý do > 500 | Có | 400 "Vui lòng nhập lý do từ chối (tối đa 500 ký tự)" |
| O10 | Duyệt / từ chối hồ sơ đã xử lý | Có | 400 "Hồ sơ đã được xử lý trước đó" |
| O11 | Duyệt hồ sơ có CCCD đã duyệt cho người khác | Có | 409 "Số CCCD này đã được dùng để xác minh tài khoản khác" |
| O12 | Lỗi gửi thông báo | Có | Bỏ qua, chỉ ghi log; kết quả duyệt vẫn lưu |
| O13 | **Hai Admin bấm duyệt / từ chối cùng lúc** | **Không** | Cả hai cùng qua kiểm tra PENDING (không khóa dòng / không điều kiện khi update) → người sau ghi đè, người dùng nhận 2 thông báo trái ngược → **AO-3** |
| O14 | **Duyệt hồ sơ của tài khoản đã bị khóa / đã xóa** | **Không** | Vẫn duyệt được; hồ sơ PENDING của tài khoản đã xóa vẫn nằm trong hàng chờ → **AO-4** |
| O15 | **Phát hiện gian lận sau khi đã duyệt** | **Không** | Không có API thu hồi xác minh (APPROVED → REVOKED); cách duy nhất là khóa tài khoản → **AO-2** |
| O16 | **Khóa chủ sân → cơ sở vẫn nhận khách** | **Không** | Xem U22 → **AO-1** |
| O17 | Danh sách chủ sân không biết trạng thái eKYC / số cơ sở | **Không** | `AccountReponse` không có `verificationStatus`, `facilityCount` → FE phải gọi N+1 API → **AO-5** |
| O18 | Tìm hồ sơ theo SĐT dạng `+84…` | Một phần | `keyword` so SĐT bằng `Contains` thô, không chuẩn hóa đầu số → không ra kết quả. Thấp, gộp vào **AO-5** |

---

## 4. Tổng hợp vấn đề và đề xuất sửa

| Mã | Khu vực | Vấn đề | Mức | Đã sửa như nào | Đổi API? | FE ảnh hưởng | Trạng thái |
|---|---|---|---|---|---|---|---|
| **AO-1** | Khóa chủ sân | Chủ sân bị khóa, cơ sở vẫn công khai + nhận đặt | **Cao** | `FacilityRules.IsPublic` / `IsBookable` (+ 2 truy vấn của trợ lý AI) xét `Owner.IsActive` → ẩn khỏi tìm kiếm, chặn đặt mới (cả walk-in). `AccountRules.CanSignIn`: chủ sân bị khóa vẫn đăng nhập / refresh / giữ phiên (`Program.cs`), khóa chủ sân không thu hồi phiên. Chặn tạo cơ sở, tạo giải tại cơ sở, rút tiền. Login trả `isOwnerLocked`, chi tiết cơ sở trả `isOwnerLocked` | Thêm trường, đổi hành vi | Có | Đã sửa |
| **AU-2** | Đổi vai trò | Hạ Owner → Player khi còn cơ sở | **Cao** | 400 "Tài khoản đang sở hữu cơ sở thể thao…"; thêm: tài khoản đang khóa không đổi vai trò được (tránh người chơi bị khóa thành chủ sân để đăng nhập lại) | Thêm lỗi 400 | Có – hiện lỗi | Đã sửa |
| **AU-1** | Đổi vai trò | Phiên cũ giữ vai trò cũ tới 7 ngày | **Cao** | Đổi `roleId`: `TokenRevokedAt = now` + thu hồi refresh token, ghi `AuditLogs CHANGE_ACCOUNT_ROLE`, báo người dùng | Đổi hành vi | Có – xử lý 401 | Đã sửa |
| **AU-3** | Xóa | Admin xóa được tài khoản còn đơn đặt sân sắp tới | Trung bình | Kiểm tra như `DeleteMyAccountAsync`: 400 "Tài khoản còn lịch đặt sân chưa diễn ra…" | Thêm lỗi 400 | Có – hiện lỗi | Đã sửa |
| **AU-4** | Fair Play | `PUT` gán thẳng điểm, không log / lý do | Trung bình | `fairPlayScore` khác điểm hiện tại → 400 "Không sửa trực tiếp điểm Fair Play…"; dùng `/admin/fair-play/users/{id}/adjust` | **Có (breaking nhẹ)** | Có – đổi màn sửa | Đã sửa |
| **AO-3** | eKYC | Tranh chấp 2 Admin duyệt cùng lúc | Trung bình | `ExecuteUpdateAsync … WHERE Status = expected`; 0 dòng → 400 "Hồ sơ đã được xử lý trước đó" | Không | Không | Đã sửa |
| **AO-2** | eKYC | Không thu hồi được xác minh đã duyệt | Trung bình | `PATCH /api/v1/admin/owner-verifications/{id}/revoke` body `{ reason }` → `REVOKED` (lý do ở `rejectReason`) + thông báo; gửi lại hồ sơ được | Thêm API + trạng thái mới | Có – nút mới, nhãn mới | Đã sửa |
| **AU-7** | Khóa | Không lý do, không thông báo, không audit | Trung bình | `toggle-status` nhận body tùy chọn `{ reason }`; cột mới `Accounts.LockReason`, `LockedAt`; `AuditLogs LOCK_ACCOUNT / UNLOCK_ACCOUNT`; thông báo khi khóa / mở khóa | Thêm trường (tùy chọn) | Có – thêm ô lý do | Đã sửa |
| **AU-5** | Tài khoản đã xóa | Khóa / mở / sửa được tài khoản đã xóa; GET trả không cờ | Thấp | `Update` / `Toggle`: 400 "Tài khoản đã bị xóa, không thể thay đổi."; thêm `isDeleted` | Thêm trường + lỗi 400 | Có – hiện nhãn | Đã sửa |
| **AO-4** | eKYC | Duyệt hồ sơ của tài khoản khóa / xóa | Thấp | Đã xóa → 400 + ẩn khỏi danh sách; trả `accountIsActive` ở danh sách / chi tiết | Thêm trường | Tùy chọn | Đã sửa |
| **AU-6** | Nâng Admin | Nâng lên Admin qua `PUT` không đảo ngược được | Thấp | Chặn `roleId = Admin` ở `PUT` và `POST /api/accounts`; Admin chỉ tạo qua `register-admin` | Thêm lỗi 400 | Có – bỏ lựa chọn Admin | Đã sửa |
| **AU-8** | Danh sách | Không phân trang / lọc | Thấp | Query tùy chọn `keyword, roleId, isActive, page, pageSize`; không có `page` thì vẫn trả mảng | Thêm query | Tùy chọn | Đã sửa |
| **AO-5** | Danh sách chủ sân | Thiếu `verificationStatus`, `facilityCount`; tìm SĐT `+84` | Thấp | Thêm 2 trường (và `lockReason`, `lockedAt`) vào `AccountReponse`; chuẩn hóa SĐT trong `keyword` | Thêm trường | Tùy chọn | Đã sửa |

Không phát hiện lỗi về quyền: mọi API quản lý đều `[Authorize(Roles="Admin")]`, Admin không sửa được thông tin cá nhân người dùng, tài khoản Admin được bảo vệ, xem chi tiết eKYC có ghi log, khóa / xóa thu hồi phiên ngay.

Đã chốt nghiệp vụ: AO-1 giữ nguyên đơn đã có, chỉ ngừng nhận đặt mới; AU-6 không cho nâng Admin qua `PUT`. Migration duy nhất: `AccountLockReason` (AU-7). AO-2 dùng lại cột `Status` (thêm giá trị `REVOKED`) và `RejectReason`, không cần cột mới.

---

## 5. Ảnh hưởng FE và việc FE cần làm sau khi BE sửa

> BE đã sửa. Hướng dẫn chi tiết cho FE (request / response, gợi ý giao diện): `docs/FE_QUAN_LY_NGUOI_DUNG_ADMIN.md` (và `.docx`). **Lưu ý AO-1 đã đổi theo nghiệp vụ chốt:** chủ sân bị khóa vẫn đăng nhập, không có `upcomingBookingCount`; FE dùng `isOwnerLocked` để hiện banner. Bảng dưới giữ lại bản tóm tắt.

### 5.1 Bắt buộc khi BE làm

| Đề xuất BE | FE cần làm |
|---|---|
| **AO-1** | Màn khóa chủ sân: trước khi khóa hiện hộp xác nhận "Các cơ sở của chủ sân sẽ bị ẩn và ngừng nhận đặt sân mới, đơn đã có vẫn diễn ra". Sau khóa hiện `message`. App chủ sân: banner theo `isOwnerLocked`, ẩn nút Tạo cơ sở / Tạo giải / Rút tiền / Walk-in, giữ màn quét QR. Phía người chơi: cơ sở của chủ sân bị khóa sẽ biến khỏi tìm kiếm, đặt sân trả 400 `CourtNotBookableMessage` → màn đặt sân hiện `message` (thường đã có). Màn chi tiết cơ sở của Admin: hiện nhãn "Chủ sân đang bị khóa" theo `ownerIsActive` (trường đã có). |
| **AU-2** | Màn sửa vai trò: khi đổi Owner → Player nhận 400 → hiện `message`, gợi ý link sang danh sách cơ sở (`/admin/facilities?ownerId=`). Nên ẩn lựa chọn "Người chơi" nếu chủ sân còn cơ sở (khi có `facilityCount` từ AO-5). |
| **AU-1** | Sau khi đổi vai trò, hiện thông báo cho Admin: "Người dùng sẽ phải đăng nhập lại". App người dùng: khi nhận 401 phải chuyển về màn đăng nhập (chắc đã có, kiểm tra lại không bị lặp refresh-token). |
| **AU-3** | Nút Xóa: nhận 400 "Tài khoản còn lịch đặt sân chưa diễn ra…" → hiện `message`, không đóng hộp thoại. |
| **AU-4** | Form sửa tài khoản: **bỏ ô `fairPlayScore`** khỏi body `PUT /api/accounts/{id}` (hoặc gửi đúng giá trị cũ). Thêm nút "Điều chỉnh điểm" mở form `delta` (± tối đa theo `MaxDelta`) + `reason` gọi `POST /api/v1/admin/fair-play/users/{id}/adjust`. |
| **AO-2** | Chi tiết hồ sơ APPROVED: thêm nút "Thu hồi xác minh" (bắt buộc lý do). Bộ lọc / nhãn trạng thái thêm `REVOKED`. App chủ sân: màn eKYC hiện trạng thái `REVOKED` + lý do, cho gửi lại. |
| **AU-5** | Đọc `isDeleted`: hiện nhãn "Đã xóa", ẩn các nút Khóa / Sửa / Xóa khi tra SĐT hoặc mở chi tiết tài khoản đã xóa. |
| **AU-6** (nếu chốt chặn) | Bỏ lựa chọn "Quản trị viên" trong dropdown vai trò của form tạo / sửa; tạo Admin chỉ qua màn riêng gọi `POST /api/auth/register-admin`. |

### 5.2 Nên làm khi BE thêm trường (không làm cũng không lỗi)

| Đề xuất BE | FE nên làm |
|---|---|
| **AU-7** | Hộp xác nhận khóa có ô "Lý do" (tùy chọn) gửi `{ reason }`; chi tiết tài khoản hiện `lockReason`. |
| **AU-8** | Chuyển danh sách người dùng sang lọc / phân trang phía server (`keyword, roleId, isActive, page, pageSize`). |
| **AO-5** | Danh sách chủ sân: cột "eKYC" theo `verificationStatus`, cột "Số cơ sở" theo `facilityCount`, bỏ các lần gọi API phụ. |
| **AO-4** | Chi tiết hồ sơ eKYC: nhãn "Tài khoản đang bị khóa" khi `accountIsActive = false`. |

### 5.3 Việc FE nên kiểm tra ngay (không cần chờ BE)

- Nút Khóa / Xóa / đổi vai trò phải ẩn với tài khoản Admin (đã có luật 403 – xem `docs/FE_CHANGES_REVIEW2.md`).
- Form sửa tài khoản **không được gửi** họ tên / SĐT / email / avatar / mật khẩu đã đổi (sẽ 403). Nên để các ô này chỉ đọc.
- Tạo tài khoản không mật khẩu: hiện ghi chú "Người dùng đăng nhập bằng Quên mật khẩu (OTP SĐT) hoặc Google / Facebook cùng email" (U30).

### 5.4 Checklist FE (sau khi BE sửa)

- [ ] Xác nhận + thông báo khi khóa chủ sân; nhãn "Chủ sân đang bị khóa" (AO-1)
- [ ] Hiện lỗi đổi vai trò khi chủ sân còn cơ sở (AU-2)
- [ ] Thông báo "người dùng phải đăng nhập lại" sau đổi vai trò (AU-1)
- [ ] Hiện lỗi xóa khi còn đơn sắp tới (AU-3)
- [ ] Bỏ `fairPlayScore` khỏi `PUT`, dùng API điều chỉnh Fair Play (AU-4)
- [ ] Nút + trạng thái "Thu hồi xác minh" `REVOKED` (AO-2)
- [ ] Nhãn "Đã xóa" theo `isDeleted` (AU-5)
- [ ] (Tùy chọn) Lý do khóa, phân trang server, cột eKYC / số cơ sở (AU-7, AU-8, AO-5)
