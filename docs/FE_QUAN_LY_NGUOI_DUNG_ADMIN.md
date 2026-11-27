# Hướng dẫn FE: Thay đổi luồng Admin Quản lý người dùng và Quản lý chủ sân

> BE cập nhật ngày 27/11/2026, nhánh `feature/SCRUM-40-Fix-LFG-Cancel-Booking`. **Có 1 migration mới** (`AccountLockReason`: thêm cột `LockReason`, `LockedAt` vào `Accounts`) — chạy `dotnet ef database update` trước khi test.
> Không đổi URL API cũ. Có **1 thay đổi có thể làm FE cũ báo lỗi**: `PUT /api/accounts/{id}` không nhận đổi `fairPlayScore` nữa (mục 2.4).
> Phân tích đầy đủ (HappyCase / UnHappyCase, mã vấn đề AO-1, AU-1...): `docs/QUAN_LY_NGUOI_DUNG_ADMIN.md`.

## 1. Tóm tắt

**Bắt buộc rà soát (đổi hành vi):**

1. **Khóa chủ sân không còn đá chủ sân ra khỏi app.** Chủ sân bị khóa vẫn đăng nhập, quét QR, điểm danh, kết thúc ca, xem đơn cũ. Các cơ sở của họ **ngừng nhận đặt sân mới** (cả app lẫn walk-in), ẩn khỏi tìm kiếm; chủ sân không tạo được cơ sở / giải mới, không rút tiền (mục 2.1).
2. **Đổi vai trò = người dùng bị đăng xuất** mọi thiết bị (mục 2.2).
3. **Không hạ Owner → Player khi còn cơ sở; không nâng ai lên Admin qua `PUT` / `POST /api/accounts`** (mục 2.3).
4. **`PUT /api/accounts/{id}` không sửa `fairPlayScore`** (mục 2.4).
5. **Không xóa được tài khoản còn đơn đặt sân sắp tới; không khóa / mở / sửa được tài khoản đã xóa** (mục 2.5).

**Nên làm (trường / API mới, giúp giao diện tốt hơn):**

6. Lý do khóa: body `{ reason }` khi khóa, trả `lockReason`, `lockedAt` (mục 3.1).
7. Danh sách người dùng lọc / phân trang phía server (mục 3.2).
8. Trường mới của tài khoản: `isDeleted`, `verificationStatus`, `facilityCount` (mục 3.3).
9. Thu hồi xác minh eKYC đã duyệt: API mới, trạng thái `REVOKED` (mục 3.4).
10. Danh sách / chi tiết hồ sơ eKYC: `accountIsActive`; hồ sơ của tài khoản đã xóa không còn hiện (mục 3.5).

---

## 2. Thay đổi bắt buộc rà soát

### 2.1 Khóa chủ sân (AO-1)

API giữ nguyên: `PATCH /api/accounts/{id}/toggle-status` (hoặc `PUT /api/accounts/{id}` với `isActive: false`).

| | Người chơi bị khóa | **Chủ sân bị khóa** |
|---|---|---|
| Đăng nhập / refresh token | 403, mọi phiên bị thu hồi ngay | **200** – vẫn đăng nhập, phiên cũ vẫn dùng được |
| Quét QR, điểm danh tay, kết thúc ca, xem đơn / lịch | – | Bình thường |
| Đơn đã có của khách | – | Giữ nguyên, khách vẫn tới chơi, chủ sân vẫn được chốt tiền |
| Đặt sân mới tại các cơ sở (app + walk-in) | – | **400** "Sân này hiện đang tạm ngưng nhận đặt (sân con hoặc cơ sở đang bảo trì / ngưng hoạt động)" |
| Cơ sở trong tìm kiếm / bản đồ / lịch trống công khai / Pro Shop | – | **Ẩn** (lịch trống trả 404) |
| Chi tiết cơ sở `GET /api/v1/facilities/{id}` | – | Vẫn xem được, có `isOwnerLocked: true` |
| Tạo cơ sở mới | – | 403 (message bên dưới) |
| Tạo giải đấu tại cơ sở (cả Ban tổ chức ngoài) | – | 400 "Chủ cơ sở đang bị Quản trị viên khóa, cơ sở tạm ngừng nhận giải đấu mới." |
| Rút tiền | – | 403 (message bên dưới) |

Message dùng chung (`AccountRules.OwnerLockedMessage`):

> Tài khoản chủ sân đang bị Quản trị viên khóa: các cơ sở tạm ngừng nhận đặt sân mới, không tạo được cơ sở / giải đấu mới và không rút tiền được. Bạn vẫn vận hành được các đơn đã có (quét QR, điểm danh, kết thúc ca).

**Response khi Admin khóa chủ sân:** `message` = "Đã khóa chủ sân: các cơ sở ngừng nhận đặt sân mới; đơn đã có vẫn vận hành bình thường (chủ sân vẫn đăng nhập để quét QR, điểm danh)." Chủ sân nhận thông báo `SYSTEM` "Tài khoản chủ sân bị khóa".

**Login / refresh-token / Google / Facebook** trả thêm trường:

```json
{ "token": "...", "role": "Owner", "isOwnerLocked": true, ... }
```

`GET /api/auth/me` của chủ sân bị khóa: `isActive = false`.

**FE cần làm:**

- **Web Admin – Quản lý chủ sân / người dùng:** hộp xác nhận trước khi khóa chủ sân: "Các cơ sở của chủ sân sẽ ẩn khỏi tìm kiếm và ngừng nhận đặt sân mới. Đơn đã có vẫn diễn ra bình thường." Sau khi khóa hiện `message`.
- **Web Admin – Chi tiết cơ sở:** nhãn "Chủ sân đang bị khóa" theo `ownerIsActive = false` (trường đã có ở API admin).
- **App / Web chủ sân:** khi `isOwnerLocked = true` (login) hoặc `isActive = false` (`/me`) → banner đỏ cố định ở đầu màn hình với message trên. Ẩn / làm mờ nút "Tạo cơ sở", "Tạo giải", "Rút tiền", "Tạo đơn tại quầy"; nếu vẫn bấm thì hiện `message` của lỗi 403 / 400. **Không** chặn màn quét QR, điểm danh, danh sách đơn, lịch.
- **App người chơi – Chi tiết cơ sở:** `isOwnerLocked = true` → ẩn nút "Đặt sân", hiện "Cơ sở tạm ngừng nhận đặt sân". Màn vé / đơn đã đặt giữ nguyên.

### 2.2 Đổi vai trò làm người dùng phải đăng nhập lại (AU-1)

`PUT /api/accounts/{id}` với `roleId` khác vai trò hiện tại → BE thu hồi mọi phiên của người đó, gửi thông báo "Vai trò tài khoản đã thay đổi". Response 200, `message` = "Cập nhật tài khoản thành công. Người dùng cần đăng nhập lại để nhận vai trò mới."

**FE cần làm:**

- Web Admin: hiện `message` sau khi đổi vai trò (không cần làm gì thêm).
- App người dùng: request kế tiếp sẽ nhận **401**, refresh-token cũng 401 → chuyển về màn đăng nhập (kiểm tra luồng refresh không bị lặp vô hạn).

### 2.3 Chặn đổi vai trò sai (AU-2, AU-6)

| Request | Kết quả |
|---|---|
| `PUT` đổi Owner → Player khi chủ sân còn cơ sở chưa xóa | 400 "Tài khoản đang sở hữu cơ sở thể thao, hãy đóng hoặc chuyển cơ sở trước khi đổi vai trò." |
| `PUT` đổi `roleId` khi tài khoản đang bị khóa (hoặc khóa + đổi vai trò cùng lúc) | 400 "Tài khoản đang bị khóa, hãy mở khóa trước khi đổi vai trò." |
| `PUT` với `roleId` = Admin | 400 "Không thể nâng tài khoản lên Quản trị viên. Hãy tạo tài khoản Quản trị viên mới bằng chức năng Tạo Admin." |
| `POST /api/accounts` với `roleId` = Admin | 400 "Không tạo Quản trị viên tại đây. Hãy dùng chức năng Tạo Admin (POST /api/auth/register-admin)." |

**FE cần làm:**

- Bỏ "Quản trị viên" khỏi dropdown vai trò ở form tạo / sửa tài khoản. Tạo Admin chỉ qua màn riêng gọi `POST /api/auth/register-admin`.
- Form sửa: nếu `facilityCount > 0` (mục 3.3) thì khóa lựa chọn "Người chơi" kèm gợi ý "Chủ sân còn {facilityCount} cơ sở"; link sang `GET /api/v1/admin/facilities?ownerId={id}`.
- Tài khoản đang khóa (`isActive = false`): khóa dropdown vai trò, ghi chú "Mở khóa trước khi đổi vai trò".
- Mọi lỗi 400 ở trên: hiện `message`, không đóng form.

### 2.4 `PUT` không sửa điểm Fair Play (AU-4) — **có thể làm FE cũ lỗi**

`PUT /api/accounts/{id}` với `fairPlayScore` **khác điểm hiện tại** → 400 "Không sửa trực tiếp điểm Fair Play. Hãy dùng chức năng Điều chỉnh điểm Fair Play (có lý do và lưu lịch sử)." Gửi đúng điểm hiện tại hoặc không gửi thì bỏ qua.

**FE cần làm:**

- Form sửa tài khoản: **bỏ ô `fairPlayScore`** khỏi body (hoặc để chỉ đọc). Nếu FE đang gửi cả object tài khoản lên thì vẫn chạy vì điểm không đổi, nhưng nên bỏ hẳn.
- Thêm nút "Điều chỉnh điểm Fair Play" mở form gọi API có sẵn:

```http
POST /api/v1/admin/fair-play/users/{userId}/adjust
{ "delta": -10, "reason": "Bỏ kèo nhiều lần" }
```

  (`delta` ≠ 0, có giới hạn mỗi lần; `reason` bắt buộc ≤ 500 ký tự; người dùng nhận thông báo; lịch sử ghi lại.)

### 2.5 Xóa / sửa tài khoản (AU-3, AU-5)

| Request | Kết quả |
|---|---|
| `DELETE /api/accounts/{id}` khi người đó còn đơn `PENDING` / `PAID` chưa kết thúc (là người đặt) | 400 "Tài khoản còn lịch đặt sân chưa diễn ra, hãy hủy hoặc chờ hoàn tất trước khi xóa tài khoản." |
| `PATCH toggle-status` / `PUT` tài khoản đã xóa | 400 "Tài khoản đã bị xóa, không thể thay đổi." |

**FE cần làm:** hiện `message` khi xóa thất bại (không đóng hộp thoại). Tài khoản có `isDeleted = true` (mục 3.3): nhãn "Đã xóa", ẩn nút Khóa / Sửa / Xóa.

---

## 3. Thay đổi nên làm (không làm cũng không lỗi)

### 3.1 Lý do khóa (AU-7)

```http
PATCH /api/accounts/{id}/toggle-status
Content-Type: application/json

{ "reason": "Spam đặt sân rồi hủy" }
```

- Body **tùy chọn** (FE cũ không gửi body vẫn chạy). `reason` ≤ 500 ký tự (dài hơn → 400 "Lý do khóa tối đa 500 ký tự"). Chỉ dùng khi khóa; khi mở khóa BE bỏ qua.
- Người dùng nhận thông báo kèm lý do; mở khóa cũng có thông báo "Tài khoản đã được mở khóa".
- BE ghi `AuditLogs` (`LOCK_ACCOUNT`, `UNLOCK_ACCOUNT`, `CHANGE_ACCOUNT_ROLE`) kèm id Admin thao tác.
- Response tài khoản có `lockReason`, `lockedAt` (null khi đang hoạt động).

**FE nên làm:** hộp xác nhận khóa có ô "Lý do (không bắt buộc)"; danh sách / chi tiết hiện "Bị khóa lúc {lockedAt}: {lockReason}".

### 3.2 Lọc / phân trang danh sách người dùng (AU-8)

```http
GET /api/accounts?keyword=0912&roleId=22222222-2222-2222-2222-222222222222&isActive=false&page=1&pageSize=20
```

| Query | Ý nghĩa |
|---|---|
| `keyword` | Tìm theo tên đăng nhập, họ tên, email, SĐT (nhận cả `+84…`) |
| `roleId` | Player `1111…`, Owner `2222…`, Admin `3333…` |
| `isActive` | `true` / `false` |
| `page`, `pageSize` | Có `page` → trả phân trang (pageSize tối đa 100, mặc định 20) |

- **Không truyền `page`:** `data` vẫn là **mảng** như cũ (đã lọc theo các query trên, mới nhất trước).
- **Có `page`:** `data = { page, pageSize, totalItems, totalPages, items: [...] }`.

**FE nên làm:** chuyển bảng người dùng và tab "Chủ sân" (`roleId = Owner`) sang lọc / phân trang phía server.

### 3.3 Trường mới của tài khoản (AO-5, AU-5)

Mọi API trả tài khoản (`GET /api/accounts`, `/{id}`, `/admin/by-phone`, `POST`, `PUT`, `toggle-status`) có thêm:

| Trường | Kiểu | Ý nghĩa |
|---|---|---|
| `isDeleted` | bool | Đã xóa mềm (chỉ gặp ở `/{id}` và `/admin/by-phone`) |
| `lockReason` | string? | Lý do khóa |
| `lockedAt` | datetime? | Thời điểm khóa |
| `verificationStatus` | string? | eKYC mới nhất: `null` (chưa gửi) / `PENDING` / `APPROVED` / `REJECTED` / `REVOKED` |
| `facilityCount` | int | Số cơ sở chưa xóa đang sở hữu |

**FE nên làm (Quản lý chủ sân):** cột "eKYC" (badge theo `verificationStatus`), cột "Số cơ sở"; bỏ các lần gọi API phụ để ghép dữ liệu.

### 3.4 Thu hồi xác minh eKYC (AO-2)

```http
PATCH /api/v1/admin/owner-verifications/{id}/revoke
Content-Type: application/json

{ "reason": "Phát hiện giấy tờ giả" }
```

- Chỉ hồ sơ `APPROVED`. Khác → 400 "Chỉ thu hồi được hồ sơ đã duyệt". `reason` bắt buộc ≤ 500 → nếu thiếu 400 "Vui lòng nhập lý do thu hồi (tối đa 500 ký tự)".
- Thành công: 200 "Đã thu hồi xác minh", `data.status = "REVOKED"`, `data.rejectReason` = lý do thu hồi. Người dùng nhận thông báo "Xác minh danh tính đã bị thu hồi".
- Hệ quả: như chưa xác minh — chủ sân không tạo được cơ sở mới; người chơi không rút tiền / tổ chức giải ngoài. Cơ sở đang có **không** tự khóa (Admin khóa riêng nếu cần). Người dùng gửi lại hồ sơ được.
- `GET /api/v1/admin/owner-verifications?status=REVOKED` hợp lệ.

**FE cần làm khi dùng:**

- Web Admin – chi tiết hồ sơ `APPROVED`: nút "Thu hồi xác minh" + ô lý do bắt buộc. Bộ lọc / badge thêm `REVOKED` ("Đã thu hồi").
- App chủ sân / người chơi – màn eKYC (`GET /api/v1/me/verification`): `status = REVOKED` → hiện "Xác minh đã bị thu hồi. Lý do: {rejectReason}" + nút "Gửi lại hồ sơ" (như `REJECTED`).

### 3.5 Hồ sơ eKYC (AO-3, AO-4)

- Danh sách và chi tiết có thêm `accountIsActive` (false = tài khoản đang bị khóa) → nhãn "Tài khoản đang bị khóa".
- Hồ sơ của tài khoản đã xóa không còn trong danh sách; duyệt hồ sơ đó → 400 "Tài khoản đã bị xóa, không thể duyệt hồ sơ".
- 2 Admin duyệt / từ chối cùng lúc: chỉ 1 người thành công, người còn lại nhận 400 "Hồ sơ đã được xử lý trước đó" → FE hiện `message` và tải lại hồ sơ.
- `keyword` tìm SĐT nhận cả `+84…`.

---

## 4. Gợi ý giao diện

**Web Admin – Quản lý người dùng**
- Bộ lọc trên cùng: ô tìm kiếm (`keyword`), dropdown vai trò, dropdown trạng thái (Hoạt động / Bị khóa); phân trang server.
- Cột: Avatar + họ tên, tên đăng nhập, SĐT, email, vai trò, Fair Play, số dư ví, trạng thái (badge xanh "Hoạt động" / đỏ "Bị khóa" + tooltip `lockReason`), ngày tạo, thao tác.
- Tài khoản Admin: ẩn Khóa / Xóa / đổi vai trò.
- Menu thao tác: Xem chi tiết · Đổi vai trò · Khóa / Mở khóa (kèm lý do) · Điều chỉnh Fair Play · Xóa.

**Web Admin – Quản lý chủ sân**
- Tab hoặc bộ lọc `roleId = Owner`. Thêm cột "eKYC" (`verificationStatus`) và "Số cơ sở" (`facilityCount`, bấm mở danh sách cơ sở `?ownerId=`).
- Chi tiết chủ sân: khối thông tin tài khoản, khối eKYC (trạng thái, nút Duyệt / Từ chối / Thu hồi), khối danh sách cơ sở, khối "Lịch sử khóa" (`lockReason`, `lockedAt`).
- Hộp xác nhận khóa chủ sân nêu rõ hệ quả (mục 2.1).

**App / Web chủ sân**
- Banner khóa (mục 2.1) ở mọi màn, có thể thu gọn nhưng không tắt hẳn.

---

## 5. Checklist FE

- [ ] Hộp xác nhận + `message` khi khóa chủ sân; nhãn "Chủ sân đang bị khóa" ở chi tiết cơ sở admin (2.1)
- [ ] Banner chủ sân bị khóa theo `isOwnerLocked` / `isActive`; ẩn nút Tạo cơ sở / Tạo giải / Rút tiền / Walk-in; giữ màn quét QR (2.1)
- [ ] App người chơi: ẩn nút Đặt sân khi `isOwnerLocked` (2.1)
- [ ] Xử lý 401 sau đổi vai trò → về màn đăng nhập (2.2)
- [ ] Bỏ "Quản trị viên" khỏi dropdown vai trò; khóa "Người chơi" khi `facilityCount > 0`; khóa dropdown khi tài khoản bị khóa (2.3)
- [ ] Bỏ `fairPlayScore` khỏi `PUT`; thêm form Điều chỉnh Fair Play (2.4)
- [ ] Hiện lỗi xóa khi còn đơn sắp tới; nhãn "Đã xóa" theo `isDeleted` (2.5)
- [ ] (Nên) Ô lý do khóa, hiện `lockReason` / `lockedAt` (3.1)
- [ ] (Nên) Lọc / phân trang server cho danh sách người dùng (3.2)
- [ ] (Nên) Cột eKYC, Số cơ sở cho chủ sân (3.3)
- [ ] (Nên) Nút "Thu hồi xác minh", trạng thái `REVOKED` ở Admin và app (3.4)
- [ ] (Nên) Nhãn `accountIsActive`, xử lý 400 khi duyệt trùng (3.5)
