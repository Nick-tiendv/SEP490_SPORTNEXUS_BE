# SPORT NEXUS - TÀI LIỆU KỊCH BẢN KIỂM THỬ API (API TEST CASES SPECIFICATION)

> **Dự án**: Nền tảng Thể thao SportNexus (SEP490 - FPT University)  
> **Phiên bản Backend**: .NET 10.0 - Clean Architecture  
> **Mục đích**: Bảng ma trận kịch bản kiểm thử (Test Case Matrix) chi tiết cho toàn bộ các API Backend, bao gồm các trường hợp thành công (Happy Path), lỗi dữ liệu đầu vào (Validation / Negative), phân quyền & xác thực (Auth/Security), và các ràng buộc nghiệp vụ (Business Logic / Edge Cases).  
> **Cấu trúc Response chuẩn**:
> ```json
> {
>   "statusCode": 200,
>   "message": "...",
>   "data": { ... }
> }
> ```

---

## MỤC LỤC
1. [Module 1: Authentication (Xác thực & Đăng nhập)](#module-1-authentication)
2. [Module 2: Accounts & User Lookup (Quản lý & Tra cứu người dùng)](#module-2-accounts--user-lookup)
3. [Module 3: Facilities (Khu phức hợp thể thao)](#module-3-facilities)
4. [Module 4: Courts (Quản lý sân bãi lẻ)](#module-4-courts)
5. [Module 5: Court Slots (Khung giờ & Lịch ca sân)](#module-5-court-slots)
6. [Module 6: Bookings & Split Payment (Đặt sân, Chia tiền & Hủy ca)](#module-6-bookings--split-payment)
7. [Module 7: Wallet & Transactions (Ví điện tử & Nạp tiền)](#module-7-wallet--transactions)
8. [Module 8: Check-In & Reviews (Điểm danh QR & Đánh giá)](#module-8-check-in--reviews)
9. [Module 9: Tournaments & Matches (Giải đấu & Cây nhánh đấu)](#module-9-tournaments--matches)
10. [Module 10: Social, LFG & Community (Tìm nhóm ghép trận & Bài viết)](#module-10-social-lfg--community)
11. [Module 11: AI Assistant (Trợ lý thông minh)](#module-11-ai-assistant)
12. [Module 12: Payments & Notifications (Thanh toán Webhook & Thông báo)](#module-12-payments--notifications)
13. [Module 13: Master Data (Dữ liệu danh mục nền tảng)](#module-13-master-data)
14. [Module 14: System Seeder (Dữ liệu mẫu kiểm thử)](#module-14-system-seeder)

---

## MODULE 1: AUTHENTICATION
*Controller: `AuthController` | Base Route: `/api/auth`*

### 1.1 `POST /api/auth/register` - Đăng ký tài khoản người chơi (Role: Player)
- **Quyền hạn**: Công khai (Public / Anonymous)
- **Body Request**:
  ```json
  {
    "username": "player01",
    "password": "Password123!",
    "fullName": "Nguyễn Văn A",
    "phone": "0912345678",
    "email": "player01@gmail.com"
  }
  ```

| Test Case ID | Mục tiêu Test (Scenario) | Loại Test | Input Data | Kết quả mong đợi (Expected Output) | Trạng thái |
|---|---|---|---|---|---|
| `TC_AUTH_REG_01` | Đăng ký thành công với thông tin hợp lệ | Positive | Username hợp lệ, mật khẩu đủ mạnh, SĐT 10 số, Email đúng chuẩn | HTTP 201 Created. `message: "Đăng ký tài khoản thành công."`, Data trả về `userId`. | |
| `TC_AUTH_REG_02` | Đăng ký với SĐT định dạng quốc tế (`+84`) | Positive | `phone: "+84912345678"` | HTTP 201 Created. Hệ thống chấp nhận đầu số `+84`. | |
| `TC_AUTH_REG_03` | Thiếu trường bắt buộc (Username/Password/FullName/Phone) | Negative | Bỏ trống `username: ""` hoặc `phone: null` | HTTP 400 Bad Request. Thông báo lỗi trường tương ứng. | |
| `TC_AUTH_REG_04` | Số điện thoại sai định dạng | Negative | `phone: "012345"` (quá ngắn), `phone: "abc1234567"` hoặc bắt đầu bằng số không hợp lệ | HTTP 400 Bad Request. `message: "Số điện thoại không đúng định dạng Việt Nam..."` | |
| `TC_AUTH_REG_05` | Mật khẩu quá ngắn (< 6 ký tự) | Negative | `password: "123"` | HTTP 400 Bad Request. `message: "Mật khẩu phải từ 6 ký tự trở lên."` | |
| `TC_AUTH_REG_06` | Trùng Username đã tồn tại | Negative | `username` đã có trong Database | HTTP 400 Bad Request. `message: "Tên đăng nhập này đã tồn tại."` | |
| `TC_AUTH_REG_07` | Trùng Số điện thoại đã được đăng ký | Negative | `phone` đã được dùng bởi tài khoản khác | HTTP 400 Bad Request. `message: "Số điện thoại này đã được sử dụng."` | |
| `TC_AUTH_REG_08` | Trùng Email đã được đăng ký | Negative | `email` đã tồn tại trong DB | HTTP 400 Bad Request. `message: "Email này đã được sử dụng."` | |

---

### 1.2 `POST /api/auth/register-admin` - Đăng ký tài khoản Quản trị viên (Role: Admin)
- **Quyền hạn**: Công khai (Dùng cho môi trường Test / Khởi tạo)

| Test Case ID | Mục tiêu Test (Scenario) | Loại Test | Input Data | Kết quả mong đợi (Expected Output) | Trạng thái |
|---|---|---|---|---|---|
| `TC_AUTH_REGADMIN_01` | Đăng ký Admin thành công | Positive | Thông tin đầy đủ, hợp lệ, username mới | HTTP 201 Created. Tạo tài khoản với `RoleId` là Admin. | |
| `TC_AUTH_REGADMIN_02` | Đăng ký Admin trùng username/phone/email | Negative | Trùng thông tin với tài khoản khác (email viết hoa vẫn tính là trùng) | HTTP 400 Bad Request. `Tên đăng nhập đã tồn tại.` / `Số điện thoại này đã được sử dụng.` / `Email này đã được sử dụng.` | |
| `TC_AUTH_REGADMIN_03` | Đăng ký Admin sai định dạng | Negative | Username có dấu cách, email sai, mật khẩu < 6 ký tự | HTTP 400 Bad Request, thông báo giống `register`. | |

---

### 1.3 `POST /api/auth/login` - Đăng nhập hệ thống & Cấp JWT Token
- **Quyền hạn**: Công khai (Public / Anonymous)
- **Body Request**:
  ```json
  {
    "username": "player01",
    "password": "Password123!"
  }
  ```

| Test Case ID | Mục tiêu Test (Scenario) | Loại Test | Input Data | Kết quả mong đợi (Expected Output) | Trạng thái |
|---|---|---|---|---|---|
| `TC_AUTH_LOG_01` | Đăng nhập thành công với tài khoản đúng | Positive | Username và Password chính xác | HTTP 200 OK. Trả về `token` (JWT string), `userId`, `fullName`, `role`. | |
| `TC_AUTH_LOG_02` | Đăng nhập với username không tồn tại | Negative | `username: "non_existing_user"` | HTTP 401 Unauthorized. `message: "Invalid username or password"`. | |
| `TC_AUTH_LOG_03` | Đăng nhập sai mật khẩu | Negative | Đúng username, sai password | HTTP 401 Unauthorized. `message: "Invalid username or password"`. | |
| `TC_AUTH_LOG_04` | Bỏ trống Username hoặc Password | Negative | `username: ""` hoặc `password: ""` | HTTP 400 Bad Request hoặc 401 Unauthorized. | |
| `TC_AUTH_LOG_05` | Đăng nhập sai liên tục quá 10 lần trong 1 phút (cùng IP) | Security | Gọi login 11 lần liên tiếp | Lần 1-10 trả kết quả bình thường, lần 11 trả HTTP 429. `message: "Bạn thao tác quá nhiều lần, vui lòng thử lại sau ít phút."`. | |

---

## MODULE 2: ACCOUNTS & USER LOOKUP
*Controller: `AccountsController` | Base Route: `/api/accounts`*

### 2.1 `GET /api/accounts/lookup?phone={phone}` - Tra cứu người dùng bằng SĐT (Mời bạn bè / Chia tiền)
- **Quyền hạn**: Công khai (`[AllowAnonymous]`)

| Test Case ID | Mục tiêu Test (Scenario) | Loại Test | Input Data | Kết quả mong đợi (Expected Output) | Trạng thái |
|---|---|---|---|---|---|
| `TC_ACC_LOOKUP_01` | Tra cứu thành công với SĐT định dạng nội địa | Positive | `phone: "0912345678"` | HTTP 200 OK. Trả về `id`, `fullName`, `avatarUrl`, `phoneMasked: "******5678"`. | |
| `TC_ACC_LOOKUP_02` | Tra cứu thành công với đầu số quốc tế (`+84`) | Positive | `phone: "+84912345678"` (dù trong DB lưu `0912...`) | HTTP 200 OK. Thuật toán chuẩn hóa tìm đúng tài khoản. | |
| `TC_ACC_LOOKUP_03` | Tra cứu SĐT có chứa khoảng trắng hoặc dấu gạch ngang | Positive | `phone: "0912 345 678"` hoặc `phone: "0912-345-678"` | HTTP 200 OK. Làm sạch chuỗi và so khớp chính xác. | |
| `TC_ACC_LOOKUP_04` | Tự tra cứu chính số điện thoại của mình khi đã đăng nhập | Business Rule | Đã đăng nhập, truyền `phone` là SĐT của chính token hiện tại | HTTP 404 Not Found. Hệ thống loại trừ chính mình, không cho phép tự mời chính mình. | |
| `TC_ACC_LOOKUP_05` | Tra cứu khi chưa đăng nhập (Khách vãng lai / Test Swagger) | Positive | Không gửi kèm Header `Authorization` | HTTP 200 OK. Không bị chặn 401, vẫn trả về thông tin đã che. | |
| `TC_ACC_LOOKUP_06` | SĐT không tồn tại trong hệ thống | Negative | `phone: "0999999999"` | HTTP 404 Not Found. `message: "Không tìm thấy người dùng phù hợp với số điện thoại này"`. | |
| `TC_ACC_LOOKUP_07` | Bỏ trống tham số phone | Negative | `phone: ""` | HTTP 400 Bad Request. `message: "Số điện thoại không được để trống"`. | |

---

### 2.2 `GET /api/accounts/admin/by-phone?phone={phone}` - Admin tra cứu chi tiết tài khoản bằng SĐT
- **Quyền hạn**: Yêu cầu Role `Admin`

| Test Case ID | Mục tiêu Test (Scenario) | Loại Test | Input Data | Kết quả mong đợi (Expected Output) | Trạng thái |
|---|---|---|---|---|---|
| `TC_ACC_ADMINPHONE_01` | Admin tra cứu thành công | Positive | Header chứa Token Admin, `phone: "0912345678"` | HTTP 200 OK. Trả về danh sách chi tiết (Email, WalletBalance, RoleName, IsActive,...). | |
| `TC_ACC_ADMINPHONE_02` | Gọi API khi chưa đăng nhập | Auth | Không gửi Header `Authorization` | HTTP 401 Unauthorized dạng JSON. `message: "Bạn cần đăng nhập tài khoản Quản trị viên (Admin)..."`. | |
| `TC_ACC_ADMINPHONE_03` | Gọi API bằng Token của Player / CourtOwner | Auth | Gửi Token của tài khoản không có quyền Admin | HTTP 403 Forbidden dạng JSON. `message: "Bạn không có quyền Admin để tra cứu thông tin này"`. | |
| `TC_ACC_ADMINPHONE_04` | SĐT không tồn tại | Negative | Token Admin, SĐT không có trong DB | HTTP 200 OK với danh sách rỗng hoặc thông báo `message: "Không tìm thấy tài khoản nào"`. | |

---

### 2.3 `GET /api/accounts` - Lấy danh sách tài khoản
- **Quyền hạn**: Nội bộ / Quản trị

| Test Case ID | Mục tiêu Test (Scenario) | Loại Test | Input Data | Kết quả mong đợi (Expected Output) | Trạng thái |
|---|---|---|---|---|---|
| `TC_ACC_GETALL_01` | Lấy danh sách toàn bộ tài khoản | Positive | Không param | HTTP 200 OK. Trả về mảng danh sách tài khoản. | |

---

### 2.4 `GET /api/accounts/{id}` - Lấy chi tiết tài khoản theo GUID
| Test Case ID | Mục tiêu Test (Scenario) | Loại Test | Input Data | Kết quả mong đợi (Expected Output) | Trạng thái |
|---|---|---|---|---|---|
| `TC_ACC_GETBYID_01` | Lấy chi tiết tài khoản tồn tại | Positive | `id`: Guid hợp lệ | HTTP 200 OK. Chi tiết tài khoản. | |
| `TC_ACC_GETBYID_02` | Id không tồn tại trong hệ thống | Negative | `id`: Guid ngẫu nhiên | HTTP 404 Not Found. `message: "Không tìm thấy tài khoản"`. | |
| `TC_ACC_GETBYID_03` | Id sai định dạng Guid | Negative | `id: "12345-abc"` | HTTP 400 hoặc 404 Route Constraint mismatch. | |

---

### 2.5 `POST /api/accounts`, `PUT /api/accounts/{id}`, `DELETE /api/accounts/{id}` - CRUD tài khoản
| Test Case ID | Mục tiêu Test (Scenario) | Loại Test | Input Data | Kết quả mong đợi (Expected Output) | Trạng thái |
|---|---|---|---|---|---|
| `TC_ACC_CRUD_01` | Tạo mới tài khoản qua CRUD API | Positive | Body `CreateAccountRequest` đầy đủ | HTTP 201 Created. | |
| `TC_ACC_CRUD_02` | Cập nhật thông tin tài khoản | Positive | `PUT /api/accounts/{id}` với `fullName`, `phone`, `email` | HTTP 200 OK. Dữ liệu được cập nhật thành công. | |
| `TC_ACC_CRUD_03` | Cập nhật tài khoản với Id không tồn tại | Negative | `PUT /api/accounts/{randomGuid}` | HTTP 404 Not Found. | |
| `TC_ACC_CRUD_04` | Xóa tài khoản | Positive | `DELETE /api/accounts/{id}` (ví bằng 0, không sở hữu cơ sở) | HTTP 200 OK. Xóa mềm: `IsDeleted = true`, không đăng nhập được. | |
| `TC_ACC_CRUD_05` | Tạo / sửa tài khoản sai định dạng | Negative | SĐT `123`, email `abc`, Fair Play 150, role không tồn tại | HTTP 400 Bad Request, thông báo tiếng Việt tương ứng. | |
| `TC_ACC_CRUD_06` | Xóa tài khoản lần 2 | Negative | `DELETE` tài khoản đã xóa | HTTP 400. `Tài khoản đã bị xóa trước đó` | |

---

## MODULE 3: FACILITIES (KHU PHỨC HỢP THỂ THAO)
*Controller: `FacilityController` | Base Route: `/api/v1/facilities`*

### 3.1 `GET /api/v1/facilities` - Tìm kiếm khu phức hợp thể thao
- **Query Params**: `lat`, `lng`, `radius` (km), `categoryId` (môn thể thao), `amenityId`, `status`.

| Test Case ID | Mục tiêu Test (Scenario) | Loại Test | Input Data | Kết quả mong đợi (Expected Output) | Trạng thái |
|---|---|---|---|---|---|
| `TC_FAC_SEARCH_01` | Lấy danh sách mặc định không truyền bộ lọc | Positive | Rỗng | HTTP 200 OK. Trả về danh sách các cơ sở Active. | |
| `TC_FAC_SEARCH_02` | Lọc cơ sở theo tọa độ GPS và bán kính (`lat, lng, radius`) | Positive | `lat=10.841`, `lng=106.809`, `radius=5` (km) | HTTP 200 OK. Trả về các cơ sở nằm trong bán kính 5km tính từ tọa độ. | |
| `TC_FAC_SEARCH_03` | Lọc theo môn thể thao (`categoryId`) | Positive | `categoryId`: Guid môn Cầu lông | HTTP 200 OK. Chỉ trả về các cơ sở có sân Cầu lông. | |
| `TC_FAC_SEARCH_04` | Tìm kiếm không có kết quả phù hợp | Positive | Tọa độ ở vị trí xa không có sân | HTTP 200 OK với mảng rỗng `[]`. | |

---

### 3.2 `GET /api/v1/facilities/my-facilities` - Xem các cơ sở thuộc sở hữu của tôi
- **Quyền hạn**: Yêu cầu Bearer Token (`[Authorize]`)

| Test Case ID | Mục tiêu Test (Scenario) | Loại Test | Input Data | Kết quả mong đợi (Expected Output) | Trạng thái |
|---|---|---|---|---|---|
| `TC_FAC_MY_01` | CourtOwner xem danh sách cơ sở của mình | Positive | Token của CourtOwner đã tạo cơ sở | HTTP 200 OK. Danh sách các cơ sở do Owner này sở hữu. | |
| `TC_FAC_MY_02` | Tài khoản mới chưa tạo cơ sở nào | Positive | Token của tài khoản chưa sở hữu cơ sở | HTTP 200 OK. `message: "Bạn chưa có cơ sở nào"`, `data: []`. | |
| `TC_FAC_MY_03` | Gọi API khi chưa đăng nhập | Auth | Không gửi Header Token | HTTP 401 Unauthorized dạng JSON. | |

---

### 3.3 `GET /api/v1/facilities/{id}` - Xem chi tiết cơ sở thể thao
| Test Case ID | Mục tiêu Test (Scenario) | Loại Test | Input Data | Kết quả mong đợi (Expected Output) | Trạng thái |
|---|---|---|---|---|---|
| `TC_FAC_DETAIL_01` | Xem chi tiết cơ sở tồn tại | Positive | `id`: Guid cơ sở hợp lệ | HTTP 200 OK. Đầy đủ thông tin: Danh sách ảnh, Tiện ích (Amenities), Danh sách sân con (Courts). | |
| `TC_FAC_DETAIL_02` | Cơ sở không tồn tại | Negative | `id`: Guid ngẫu nhiên | HTTP 404 Not Found. | |

---

### 3.4 `GET /api/v1/facilities/{facilityId}/bookings` - Xem danh sách đơn đặt sân tại cơ sở
- **Quyền hạn**: Bearer Token của Chủ cơ sở sở hữu (`facility.OwnerId == currentUserId`)
- **Query Params**: `date` (DateTime), `status` (string)

| Test Case ID | Mục tiêu Test (Scenario) | Loại Test | Input Data | Kết quả mong đợi (Expected Output) | Trạng thái |
|---|---|---|---|---|---|
| `TC_FAC_BOOKINGS_01` | Chủ sân xem danh sách đặt sân thành công | Positive | Token Chủ sân, `facilityId` hợp lệ | HTTP 200 OK. Danh sách đặt sân, thông tin Host, người tham gia, thanh toán. | |
| `TC_FAC_BOOKINGS_02` | Lọc theo ngày cụ thể (`date`) | Positive | `date=2026-10-15` | HTTP 200 OK. Chỉ trả về các ca sân trong ngày 15/10/2026. | |
| `TC_FAC_BOOKINGS_03` | Lọc theo trạng thái đơn (`status`) | Positive | `status=Confirmed` hoặc `Cancelled` | HTTP 200 OK. Lọc đúng trạng thái yêu cầu. | |
| `TC_FAC_BOOKINGS_04` | Tài khoản khác (không phải chủ cơ sở này) cố tình xem | Security | Token của User A nhưng xem cơ sở của User B | HTTP 403 Forbidden. `message: "Bạn không có quyền quản lý cơ sở này"`. | |
| `TC_FAC_BOOKINGS_05` | FacilityId không tồn tại | Negative | `facilityId`: Guid không có trong DB | HTTP 404 Not Found. `message: "Không tìm thấy cơ sở thể thao"`. | |

---

### 3.5 `POST /api/v1/facilities` - Đăng ký cơ sở thể thao mới
- **Quyền hạn**: Yêu cầu Bearer Token (`[Authorize]`)
- **Body Request**:
  ```json
  {
    "name": "Sân Cầu Lông SportNexus Quận 9",
    "address": "Đường D1, Khu Công Nghệ Cao, TP. Thủ Đức",
    "latitude": 10.8415,
    "longitude": 106.8098,
    "hotline": "0901234567",
    "openTime": "06:00:00",
    "closeTime": "22:00:00",
    "amenityIds": ["guid-wifi", "guid-parking"]
  }
  ```

| Test Case ID | Mục tiêu Test (Scenario) | Loại Test | Input Data | Kết quả mong đợi (Expected Output) | Trạng thái |
|---|---|---|---|---|---|
| `TC_FAC_CREATE_01` | Tạo cơ sở mới thành công | Positive | Thông tin hợp lệ, đầy đủ tọa độ, giờ mở/đóng cửa | HTTP 201 Created. Tự động gán `OwnerId` theo token đăng nhập. | |
| `TC_FAC_CREATE_02` | Gọi API khi chưa đăng nhập | Auth | Không có Token | HTTP 401 Unauthorized. | |
| `TC_FAC_CREATE_03` | Thiếu tên hoặc địa chỉ cơ sở | Negative | `name: ""` hoặc `address: ""` | HTTP 400 Bad Request. | |
| `TC_FAC_CREATE_04` | Giờ mở cửa lớn hơn hoặc bằng giờ đóng cửa | Negative | `openTime: "22:00:00"`, `closeTime: "06:00:00"` | HTTP 400 Bad Request. | |

---

### 3.6 `PUT /api/v1/facilities/{id}` - Cập nhật thông tin cơ sở
| Test Case ID | Mục tiêu Test (Scenario) | Loại Test | Input Data | Kết quả mong đợi (Expected Output) | Trạng thái |
|---|---|---|---|---|---|
| `TC_FAC_UPDATE_01` | Chủ sân cập nhật thông tin thành công | Positive | Token chính chủ, thông tin mới | HTTP 200 OK. Dữ liệu cơ sở được cập nhật. | |
| `TC_FAC_UPDATE_02` | Tài khoản khác cố tình sửa cơ sở không phải của mình | Security | Token của người khác | HTTP 403 Forbidden hoặc 404. | |

---

## MODULE 4: COURTS (QUẢN LÝ SÂN BÃI LẺ)
*Controller: `CourtController` | Base Route: `/api/v1/facilities/{facilityId}/courts`*

### 4.1 `GET /api/v1/facilities/{facilityId}/courts` - Lấy danh sách sân của cơ sở
| Test Case ID | Mục tiêu Test (Scenario) | Loại Test | Input Data | Kết quả mong đợi (Expected Output) | Trạng thái |
|---|---|---|---|---|---|
| `TC_CRT_GET_01` | Lấy danh sách sân thành công | Positive | `facilityId` hợp lệ | HTTP 200 OK. Danh sách các sân (Sân 1, Sân 2, môn thể thao tương ứng). | |

---

### 4.2 `POST /api/v1/facilities/{facilityId}/courts` - Thêm sân lẻ vào cơ sở
- **Quyền hạn**: Bearer Token của Chủ cơ sở
- **Body Request**:
  ```json
  {
    "categoryId": "guid-mon-the-thao",
    "name": "Sân Cầu Lông Số 1 (Thảm Yonex)"
  }
  ```

| Test Case ID | Mục tiêu Test (Scenario) | Loại Test | Input Data | Kết quả mong đợi (Expected Output) | Trạng thái |
|---|---|---|---|---|---|
| `TC_CRT_CREATE_01` | Thêm sân thành công | Positive | Token chủ cơ sở, `categoryId` hợp lệ, tên sân | HTTP 201 Created. Sân mới được tạo thuộc cơ sở `facilityId`. | |
| `TC_CRT_CREATE_02` | Người không phải chủ cơ sở thêm sân | Security | Token của người khác | HTTP 403 Forbidden. | |
| `TC_CRT_CREATE_03` | Thiếu tên sân hoặc CategoryId | Negative | `name: ""` | HTTP 400 Bad Request. | |

---

### 4.3 `PUT` & `DELETE /api/v1/facilities/{facilityId}/courts/{courtId}` - Sửa & Xóa sân lẻ
| Test Case ID | Mục tiêu Test (Scenario) | Loại Test | Input Data | Kết quả mong đợi (Expected Output) | Trạng thái |
|---|---|---|---|---|---|
| `TC_CRT_UPDATE_01` | Sửa tên sân thành công | Positive | Token chủ cơ sở, tên mới | HTTP 200 OK. | |
| `TC_CRT_DELETE_01` | Xóa sân thành công | Positive | Token chủ cơ sở, `courtId` chưa có đặt sân | HTTP 200 OK. | |
| `TC_CRT_DELETE_02` | Xóa sân của cơ sở người khác | Security | Token không phải chủ sân | HTTP 403 Forbidden. | |

---

## MODULE 5: COURT SLOTS (KHUNG GIỜ & LỊCH CA SÂN)
*Controller: `CourtSlotController` | Base Route: `/api/v1/courts`*

### 5.1 `GET /api/v1/courts/{courtId}/slots?date={date}` - Xem các khung giờ của sân trong ngày
- **Quyền hạn**: Công khai (Người chơi xem để chọn giờ đặt sân)

| Test Case ID | Mục tiêu Test (Scenario) | Loại Test | Input Data | Kết quả mong đợi (Expected Output) | Trạng thái |
|---|---|---|---|---|---|
| `TC_SLOT_GET_01` | Lấy danh sách ca sân thành công trong ngày có ca | Positive | `courtId` hợp lệ, `date=2026-10-15` | HTTP 200 OK. Danh sách các slot (StartTime, EndTime, Price, Status: Available/Booked/Locked). | |
| `TC_SLOT_GET_02` | Xem ngày không có ca sân nào | Positive | `date=2030-01-01` | HTTP 200 OK. `message: "Không có ca trống nào trong ngày này"`, `data: []`. | |

---

### 5.2 `POST /api/v1/courts/{courtId}/slots/generate` - (Chủ sân) Tự động sinh lịch ca sân
- **Quyền hạn**: Bearer Token của Chủ cơ sở
- **Body Request**:
  ```json
  {
    "dateFrom": "2026-10-15T00:00:00Z",
    "dateTo": "2026-10-21T00:00:00Z",
    "openTime": "06:00:00",
    "closeTime": "22:00:00",
    "durationMinutes": 60,
    "price": 120000
  }
  ```

| Test Case ID | Mục tiêu Test (Scenario) | Loại Test | Input Data | Kết quả mong đợi (Expected Output) | Trạng thái |
|---|---|---|---|---|---|
| `TC_SLOT_GEN_01` | Sinh ca mới thành công cho 1 tuần | Positive | Thông số hợp lệ, khoảng ngày từ T2 đến CN, 60p/ca | HTTP 201 Created. `message: "Sinh ca thành công: tạo mới X, cập nhật Y, bỏ qua Z..."`, trả về thống kê số lượng. | |
| `TC_SLOT_GEN_02` | Chống trùng lặp & cập nhật giá khi sinh lại ca đã có | Business Rule | Sinh lại đúng khung giờ đã sinh trước đó với giá mới | HTTP 200/201. Cập nhật giá mới cho các ca `Available` hiện có, không nhân đôi số lượng slot (`updatedSlots > 0`). | |
| `TC_SLOT_GEN_03` | Không đè lên ca đã được khách đặt (`Booked`) | Business Rule | Trong khoảng giờ sinh có ca khách đã đặt | Ca đã `Booked` được bỏ qua an toàn (`skippedSlots > 0`), giữ nguyên trạng thái đặt sân của khách. | |
| `TC_SLOT_GEN_04` | DateFrom lớn hơn DateTo | Negative | `dateFrom: "2026-10-20"`, `dateTo: "2026-10-15"` | HTTP 400 Bad Request. `message: "DateFrom không được lớn hơn DateTo"`. | |
| `TC_SLOT_GEN_05` | DurationMinutes <= 0 | Negative | `durationMinutes: 0` hoặc âm | HTTP 400 Bad Request. `message: "DurationMinutes phải lớn hơn 0"`. | |
| `TC_SLOT_GEN_06` | OpenTime >= CloseTime | Negative | `openTime: "22:00:00"`, `closeTime: "06:00:00"` | HTTP 400 Bad Request. `message: "OpenTime phải nhỏ hơn CloseTime"`. | |
| `TC_SLOT_GEN_07` | Giá tiền Price âm | Negative | `price: -50000` | HTTP 400 Bad Request. `message: "Price không được âm"`. | |
| `TC_SLOT_GEN_08` | Người không phải chủ cơ sở gọi sinh ca | Security | Token của người khác | HTTP 403 Forbidden. | |

---

### 5.3 `PUT /api/v1/slots/{slotId}/status` - Đổi trạng thái ca sân (Khóa / Bảo trì / Mở lại)
- **Body Request**:
  ```json
  {
    "status": 2, // 0: Available, 1: Booked, 2: Locked
    "price": 150000
  }
  ```

| Test Case ID | Mục tiêu Test (Scenario) | Loại Test | Input Data | Kết quả mong đợi (Expected Output) | Trạng thái |
|---|---|---|---|---|---|
| `TC_SLOT_STATUS_01` | Khóa ca sân để bảo trì | Positive | Token chủ sân, `status: Locked` | HTTP 200 OK. Ca sân chuyển sang trạng thái Locked. | |
| `TC_SLOT_STATUS_02` | Mở khóa ca sân và cập nhật giá | Positive | Token chủ sân, `status: Available`, `price: 150000` | HTTP 200 OK. Giá và trạng thái được cập nhật. | |
| `TC_SLOT_STATUS_03` | Người không phải chủ sân đổi trạng thái | Security | Token người khác | HTTP 403 Forbidden. | |

---

## MODULE 6: BOOKINGS & SPLIT PAYMENT
*Controller: `BookingController` | Base Route: `/api/v1/bookings`*

### 6.1 `POST /api/v1/bookings` - Đặt sân (Bao gồm Đặt đơn lẻ & Chia tiền Split Payment)
- **Quyền hạn**: Yêu cầu Bearer Token (`[Authorize]`)
- **Body Request (Chia tiền)**:
  ```json
  {
    "courtSlotId": "guid-slot-hop-le",
    "totalAmount": 200000,
    "isSplitPayment": true,
    "participantIds": ["guid-user-ban-1", "guid-user-ban-2"]
  }
  ```

| Test Case ID | Mục tiêu Test (Scenario) | Loại Test | Input Data | Kết quả mong đợi (Expected Output) | Trạng thái |
|---|---|---|---|---|---|
| `TC_BOOK_CREATE_01` | Đặt sân đơn lẻ thành công (Host trả 100%) | Positive | `isSplitPayment: false`, ví Host đủ tiền | HTTP 201 Created. Trừ tiền ví Host, tạo Booking (Confirmed), tạo Ticket QR. Slot đổi sang `Booked`. | |
| `TC_BOOK_CREATE_02` | Đặt sân chia tiền thành công (Split Payment) | Positive | `isSplitPayment: true`, kèm 2 bạn bè. Ví Host đủ trả cọc ban đầu | HTTP 201 Created. Host được đánh dấu `PAID`, 2 bạn bè được tạo với trạng thái `PENDING` kèm số tiền chia đều. | |
| `TC_BOOK_CREATE_03` | Ví Host không đủ số dư thanh toán | Business Rule | Số dư ví Host < `totalAmount` | HTTP 400 Bad Request. `message: "Số dư không đủ..."`. | |
| `TC_BOOK_CREATE_04` | Đặt ca sân đã bị người khác đặt trước | Edge Case | Ca sân có `status != Available` | HTTP 400 Bad Request. `message: "Khung giờ này đã có người đặt hoặc đang khóa!"`. | |
| `TC_BOOK_CREATE_05` | Đặt ca sân trong quá khứ | Business Rule | `StartTime` của slot < thời gian hiện tại | HTTP 400 Bad Request. `message: "Không thể đặt ca sân trong quá khứ."`. | |
| `TC_BOOK_CREATE_06` | Chưa đăng nhập gọi đặt sân | Auth | Không gửi kèm Token | HTTP 401 Unauthorized dạng JSON. | |

---

### 6.2 `POST /api/v1/bookings/{bookingId}/join` - Bạn bè thanh toán phần tiền chia (Split Payment Contribution)
| Test Case ID | Mục tiêu Test (Scenario) | Loại Test | Input Data | Kết quả mong đợi (Expected Output) | Trạng thái |
|---|---|---|---|---|---|
| `TC_BOOK_JOIN_01` | Bạn bè thanh toán thành công phần tiền của mình | Positive | Token của người trong danh sách `participantIds`, ví đủ tiền | HTTP 200 OK. Trừ tiền ví người này, hoàn tiền về ví Host, cập nhật trạng thái `PAID`. | |
| `TC_BOOK_JOIN_02` | Người không có trong danh sách mời gọi Join | Security | Token của người lạ | HTTP 400 Bad Request. `message: "Không tìm thấy yêu cầu góp tiền hoặc bạn đã trả rồi"`. | |
| `TC_BOOK_JOIN_03` | Số dư ví bạn bè không đủ trả phần chia | Business Rule | Ví của bạn bè < `amountContributed` | HTTP 400 Bad Request. `message: "Số dư của bạn không đủ để góp tiền"`. | |
| `TC_BOOK_JOIN_04` | Thanh toán lại lần 2 (Đã trả rồi) | Business Rule | Trạng thái đã là `PAID` | HTTP 400 Bad Request. Báo đã thanh toán. | |

---

### 6.3 `GET /api/v1/bookings/{bookingId}/qr-ticket` - Lấy mã QR vé điện tử (Dynamic QR)
| Test Case ID | Mục tiêu Test (Scenario) | Loại Test | Input Data | Kết quả mong đợi (Expected Output) | Trạng thái |
|---|---|---|---|---|---|
| `TC_BOOK_QR_01` | Người tham gia hợp lệ lấy vé QR | Positive | Token của Host hoặc Bạn bè đã `PAID` | HTTP 200 OK. Trả về mã vé động `TICKET_{bookingId}_{userId}_{timestampWindow}`. | |
| `TC_BOOK_QR_02` | Chưa đăng nhập lấy mã QR | Auth | Không có Token | HTTP 401 Unauthorized. | |

---

### 6.4 `GET /api/v1/bookings/my-bookings?status={status}` - Lịch sử đặt sân của tôi
| Test Case ID | Mục tiêu Test (Scenario) | Loại Test | Input Data | Kết quả mong đợi (Expected Output) | Trạng thái |
|---|---|---|---|---|---|
| `TC_BOOK_MY_01` | Lấy danh sách tất cả các đơn đã đặt và được mời | Positive | Token người dùng hợp lệ | HTTP 200 OK. Danh sách đầy đủ: Tên sân, giờ, vai trò (Host/Participant), số tiền. | |
| `TC_BOOK_MY_02` | Lọc theo trạng thái `Confirmed`, `Completed`, `Cancelled` | Positive | `status=Confirmed` | HTTP 200 OK. Chỉ trả về các đơn có trạng thái tương ứng. | |

---

### 6.5 `GET /api/v1/bookings/{bookingId}` - Xem chi tiết đơn đặt sân
| Test Case ID | Mục tiêu Test (Scenario) | Loại Test | Input Data | Kết quả mong đợi (Expected Output) | Trạng thái |
|---|---|---|---|---|---|
| `TC_BOOK_DETAIL_01` | Xem chi tiết đơn đặt sân của mình | Positive | `bookingId` hợp lệ | HTTP 200 OK. Đầy đủ: Sân, Cơ sở, Giờ, Host, Danh sách bạn bè kèm trạng thái thanh toán (`PAID`/`PENDING`). | |
| `TC_BOOK_DETAIL_02` | Người ngoài không liên quan cố xem đơn | Security | Token của người không phải Host và không có trong Participant | HTTP 403 Forbidden. `message: "Bạn không có quyền xem thông tin đơn đặt sân này"`. | |

---

### 6.6 `GET /api/v1/bookings/cancellation-reasons` - Lấy danh sách lý do hủy sân có sẵn
| Test Case ID | Mục tiêu Test (Scenario) | Loại Test | Input Data | Kết quả mong đợi (Expected Output) | Trạng thái |
|---|---|---|---|---|---|
| `TC_BOOK_REASONS_01` | Lấy danh sách lý do hủy | Positive | Không param | HTTP 200 OK. Trả về 5 lý do mẫu định sẵn và chính sách hủy (trước 24h hoàn 100%, sau 24h phạt 100%). | |

---

### 6.7 `POST /api/v1/bookings/{bookingId}/cancel` - Hủy đặt sân & Xử lý hoàn tiền
- **Body Request**:
  ```json
  {
    "reason": "Bận việc đột xuất",
    "customReason": null
  }
  ```

| Test Case ID | Mục tiêu Test (Scenario) | Loại Test | Input Data | Kết quả mong đợi (Expected Output) | Trạng thái |
|---|---|---|---|---|---|
| `TC_BOOK_CANCEL_01` | Hủy trước giờ thi đấu > 24 giờ (Được hoàn tiền 100%) | Business Rule | Hủy trước giờ bắt đầu > 24h | HTTP 200 OK. Hoàn 100% tiền vào ví Host và bạn bè đã góp. Slot mở lại `Available`. Ghi log giao dịch `REFUND`. | |
| `TC_BOOK_CANCEL_02` | Hủy sát giờ (< 24 giờ trước khi diễn ra ca sân) | Business Rule | Hủy trước giờ bắt đầu < 24h | HTTP 200 OK. Không hoàn tiền (`refundAmount = 0`), phạt 100%. Ghi log giao dịch phạt. Slot mở lại `Available`. | |
| `TC_BOOK_CANCEL_03` | Người không phải Host cố tình hủy đơn | Security | Token của bạn bè hoặc người ngoài | HTTP 403 Forbidden. `message: "Chỉ người đặt sân (Host) mới có quyền hủy đơn đặt sân."`. | |
| `TC_BOOK_CANCEL_04` | Hủy đơn đã bị hủy trước đó | Negative | Đơn có trạng thái `Cancelled` | HTTP 400 Bad Request. `message: "Đơn đặt sân này đã bị hủy trước đó."`. | |
| `TC_BOOK_CANCEL_05` | Hủy đơn ca sân đã kết thúc / diễn ra xong | Business Rule | Đơn `Completed` | HTTP 400 Bad Request. `message: "Không thể hủy đơn đặt sân đã hoàn thành hoặc đã qua giờ thi đấu."`. | |

---

## MODULE 7: WALLET & TRANSACTIONS
*Controller: `WalletController` | Base Route: `/api/v1/wallet`*

### 7.1 `GET /api/v1/wallet` - Xem số dư ví tiền của tôi
- **Quyền hạn**: Yêu cầu Bearer Token (`[Authorize]`)

| Test Case ID | Mục tiêu Test (Scenario) | Loại Test | Input Data | Kết quả mong đợi (Expected Output) | Trạng thái |
|---|---|---|---|---|---|
| `TC_WAL_GET_01` | Xem số dư thành công | Positive | Token người dùng hợp lệ | HTTP 200 OK. Trả về `balance` (số dư khả dụng), `frozenBalance` (số dư bị đóng băng). | |
| `TC_WAL_GET_02` | Chưa đăng nhập gọi xem ví | Auth | Không có Token | HTTP 401 Unauthorized dạng JSON. | |

---

### 7.2 `POST /api/v1/wallet/deposit` - Nạp tiền vào ví
- **Body Request**:
  ```json
  {
    "amount": 500000
  }
  ```

| Test Case ID | Mục tiêu Test (Scenario) | Loại Test | Input Data | Kết quả mong đợi (Expected Output) | Trạng thái |
|---|---|---|---|---|---|
| `TC_WAL_DEP_01` | Tạo lệnh nạp tiền | Positive | `amount: 500000` | HTTP 201. Trả `orderCode`, `checkoutUrl`, `qrCode`, trạng thái `PENDING_PAYMENT`. Số dư chưa đổi cho tới khi PayOS gọi webhook. | |
| `TC_WAL_DEP_02` | Nạp số tiền <= 0 hoặc không phải số nguyên | Negative | `amount: 0`, `amount: -10000`, `amount: 100000.5` | HTTP 400 Bad Request. `message: "Số tiền nạp phải là số nguyên từ 10,000đ đến 50,000,000đ"`. | |
| `TC_WAL_DEP_03` | Nạp ngoài khoảng cho phép | Business Rule | `amount: 5000` hoặc `amount: 60000000` | HTTP 400 Bad Request. `message: "Số tiền nạp phải là số nguyên từ 10,000đ đến 50,000,000đ"`. | |
| `TC_WAL_DEP_04` | Nạp khi server chưa cấu hình PayOS | Negative | Thiếu `PayOS__ClientId` / `ApiKey` / `ChecksumKey` | HTTP 503. `message: "Chức năng nạp tiền tạm thời chưa sẵn sàng"`. Số dư không đổi. | |
| `TC_WAL_DEP_05` | Webhook PayOS xác nhận thanh toán | Positive | PayOS gọi webhook đúng chữ ký, đúng số tiền | Số dư tăng đúng số tiền, lệnh nạp `SUCCESS`; webhook gửi lại lần 2 không cộng thêm. | |

---

### 7.3 `GET /api/v1/wallet/transactions?page={p}&pageSize={ps}` - Lịch sử biến động số dư
| Test Case ID | Mục tiêu Test (Scenario) | Loại Test | Input Data | Kết quả mong đợi (Expected Output) | Trạng thái |
|---|---|---|---|---|---|
| `TC_WAL_TX_01` | Lấy lịch sử giao dịch có phân trang | Positive | `page=1, pageSize=10` | HTTP 200 OK. Danh sách biến động: Nạp tiền (DEPOSIT), Đặt sân (PAYMENT), Hoàn tiền (REFUND), Nhận thưởng (PAYOUT). | |

---

## MODULE 8: CHECK-IN & REVIEWS
*Controllers: `CheckInController`, `ReviewController` | Base Routes: `/api/v1/checkin`, `/api/v1/reviews`*

### 8.1 `POST /api/v1/checkin/scan?facilityId={fId}&qrCode={qrCode}` - Quét mã QR điểm danh tại sân
- **Quyền hạn**: Role `Owner`

| Test Case ID | Mục tiêu Test (Scenario) | Loại Test | Input Data | Kết quả mong đợi (Expected Output) | Trạng thái |
|---|---|---|---|---|---|
| `TC_CHK_SCAN_01` | Quét QR vé Booking hợp lệ | Positive | Token Owner, `qrCode` của BookingParticipant | HTTP 200 OK. Đổi `IsCheckedIn = true`, ghi log CheckInLog thành công. | |
| `TC_CHK_SCAN_02` | Quét lại mã QR đã điểm danh trước đó | Business Rule | Vé cá nhân này đã `IsCheckedIn = true` | HTTP 400 Bad Request. `message: "Vé cá nhân này đã được điểm danh!"`. | |
| `TC_CHK_SCAN_03` | Quét mã QR không tồn tại | Negative | `qrCode: "INVALID_CODE_123"` | HTTP 404 Not Found. `message: "Không tìm thấy mã QR hợp lệ."`. | |
| `TC_CHK_SCAN_04` | Tài khoản thường (Player) cố tình gọi API quét QR | Security | Token của Player | HTTP 403 Forbidden. Chỉ Owner mới được quét. | |
| `TC_CHK_SCAN_05` | Chủ sân khác quét vé tại cơ sở không phải của mình | Security | Token Owner B, `facilityId` của Owner A | HTTP 403 Forbidden. `message: "Bạn không phải chủ của cơ sở này nên không thể check-in tại đây."`. | |
| `TC_CHK_SCAN_06` | Quét vé đặt sân của cơ sở khác tại cơ sở của mình | Business Rule | Token Owner B, `facilityId` của Owner B, `qrCode` vé sân của A | HTTP 400 Bad Request. `message: "Vé đặt sân này không thuộc cụm sân hiện tại!"`. | |
| `TC_CHK_SCAN_07` | Check-in quá sớm (hơn 1 tiếng trước giờ chơi) | Business Rule | Vé có ca bắt đầu sau 5 ngày | HTTP 400 Bad Request. `message: "Chưa tới giờ check-in. Chỉ được check-in từ ... (trước giờ chơi 60 phút)."`. Vé vẫn `IsCheckedIn = false`. | |
| `TC_CHK_SCAN_08` | Check-in sau khi ca đã kết thúc | Business Rule | Vé có ca đã kết thúc | HTTP 400 Bad Request. `message: "Ca chơi đã kết thúc, không thể check-in."`. | |
| `TC_CHK_SCAN_09` | Quét vé giải đấu của cơ sở khác | Business Rule | `qrCode` vé giải tổ chức ở cơ sở khác | HTTP 400 Bad Request. `message: "Vé giải đấu này không thuộc cụm sân hiện tại!"`. | |

---

### 8.2 `POST /api/v1/reviews/fair-play` - Đánh giá điểm chơi đẹp (Fair Play)
- **Body Request**:
  ```json
  {
    "revieweeId": "guid-nguoi-choi",
    "contextId": "guid-booking",
    "score": 5,
    "comment": "Đánh bóng fair-play, đúng giờ!"
  }
  ```

| Test Case ID | Mục tiêu Test (Scenario) | Loại Test | Input Data | Kết quả mong đợi (Expected Output) | Trạng thái |
|---|---|---|---|---|---|
| `TC_REV_FAIR_01` | Đánh giá Fair-play hợp lệ | Positive | `score: 5` (1-5 sao) | HTTP 200 OK. Điểm trung bình FairPlayScore của người được đánh giá được cập nhật. | |
| `TC_REV_FAIR_02` | Tự đánh giá chính mình | Business Rule | `revieweeId` là Id của chính mình | HTTP 400 Bad Request. Không cho phép tự đánh giá mình. | |

---

### 8.3 `POST /api/v1/reviews/facility` - Đánh giá chất lượng cơ sở thể thao
- **Body Request**:
  ```json
  {
    "facilityId": "guid-co-so",
    "rating": 5,
    "comment": "Sân đẹp, đèn sáng, thảm êm!"
  }
  ```

| Test Case ID | Mục tiêu Test (Scenario) | Loại Test | Input Data | Kết quả mong đợi (Expected Output) | Trạng thái |
|---|---|---|---|---|---|
| `TC_REV_FAC_01` | Đánh giá cơ sở thành công | Positive | `rating: 5` | HTTP 200 OK. Lưu đánh giá cơ sở. | |

---

## MODULE 9: TOURNAMENTS & MATCHES
*Controllers: `TournamentController`, `MatchController` | Base Routes: `/api/v1/tournaments`, `/api/v1/matches`*

### 9.1 `POST /api/v1/tournaments` - Tạo giải đấu (Chủ sân)
- **Quyền hạn**: Role `Owner`
- **Body Request**:
  ```json
  {
    "facilityId": "guid-facility",
    "categoryId": "guid-category",
    "name": "Giải Mùa Thu SportNexus 2026",
    "children": [
      {
        "name": "Nội dung Đơn Nam",
        "categoryType": 0, // SINGLES
        "maxParticipants": 8,
        "entryFee": 100000,
        "prizes": [
          { "position": "1st", "rewardAmount": 500000 }
        ]
      }
    ]
  }
  ```

| Test Case ID | Mục tiêu Test (Scenario) | Loại Test | Input Data | Kết quả mong đợi (Expected Output) | Trạng thái |
|---|---|---|---|---|---|
| `TC_TOUR_CREATE_01` | Tạo giải đấu hợp lệ | Positive | Token Owner, đầy đủ các bảng đấu con và giải thưởng | HTTP 201 Created. `message: "Tạo Giải đấu thành công"`, trả về `parentId`. | |
| `TC_TOUR_CREATE_02` | Player gọi tạo giải đấu | Security | Token của Player | HTTP 403 Forbidden. | |

---

### 9.2 `GET /api/v1/tournaments` - Lấy danh sách các giải đấu đang mở
| Test Case ID | Mục tiêu Test (Scenario) | Loại Test | Input Data | Kết quả mong đợi (Expected Output) | Trạng thái |
|---|---|---|---|---|---|
| `TC_TOUR_GETALL_01` | Lấy danh sách giải đấu thành công | Positive | Không param | HTTP 200 OK. Danh sách các giải đấu mẹ. | |

---

### 9.3 `POST /api/v1/tournaments/{id}/join` - Đăng ký thi đấu
- **Quyền hạn**: Yêu cầu Bearer Token (`[Authorize]`)

| Test Case ID | Mục tiêu Test (Scenario) | Loại Test | Input Data | Kết quả mong đợi (Expected Output) | Trạng thái |
|---|---|---|---|---|---|
| `TC_TOUR_JOIN_01` | Đăng ký thành công (Ví đủ tiền) | Positive | `id`: Bảng đấu con đang OPEN, số dư ví >= entryFee | HTTP 200 OK. Trừ `Balance`, đóng băng vào `FrozenBalance`, tạo `TournamentParticipant` (PAID). | |
| `TC_TOUR_JOIN_02` | Ví không đủ tiền nộp lệ phí giải | Business Rule | Số dư ví < `entryFee` | HTTP 400 Bad Request. `message: "Số dư không đủ."`. | |
| `TC_TOUR_JOIN_03` | Giải đấu đã đóng cửa hoặc kết thúc | Business Rule | Giải đấu có `Status != OPEN` | HTTP 400 Bad Request. Báo giải đấu đã đóng. | |
| `TC_TOUR_JOIN_04` | Đăng ký giải ngẫu nhiên (RANDOM_DOUBLES) nhưng lại truyền kèm teamId | Business Rule | Giải Random đôi, truyền `teamId != null` | HTTP 400 Bad Request. `message: "Giải đấu ghép ngẫu nhiên bắt buộc phải đăng ký cá nhân!"`. | |

---

### 9.4 `POST /api/v1/tournaments/{id}/execute-random-pairing` - Bốc thăm chia cặp ngẫu nhiên
| Test Case ID | Mục tiêu Test (Scenario) | Loại Test | Input Data | Kết quả mong đợi (Expected Output) | Trạng thái |
|---|---|---|---|---|---|
| `TC_TOUR_PAIR_01` | Bốc thăm ghép đôi thành công | Positive | Giải `RANDOM_DOUBLES`, số lượng người chẵn | HTTP 200 OK. Tạo Team bốc thăm tự động, gán cặp đấu. | |
| `TC_TOUR_PAIR_02` | Số lượng người chơi bị lẻ | Negative | Số người đăng ký là số lẻ | HTTP 400 Bad Request. `message: "Số lượng người chơi lẻ, không thể ghép đôi."`. | |

---

### 9.5 `POST /api/v1/tournaments/{id}/generate-bracket` - Sinh sơ đồ nhánh đấu (Knockout)
| Test Case ID | Mục tiêu Test (Scenario) | Loại Test | Input Data | Kết quả mong đợi (Expected Output) | Trạng thái |
|---|---|---|---|---|---|
| `TC_TOUR_BRACKET_GEN_01` | Sinh nhánh đấu thành công | Positive | Số đội >= 2 (chuẩn lũy thừa của 2: 4, 8, 16) | HTTP 200 OK. Sinh các trận `BracketMatch` theo cấu trúc nhị phân. | |
| `TC_TOUR_BRACKET_GEN_02` | Số lượng người chơi < 2 | Negative | Giải chỉ có 0 hoặc 1 người đăng ký | HTTP 400 Bad Request. `message: "Không đủ số lượng để xếp lịch."`. | |

---

### 9.6 `GET /api/v1/tournaments/{id}/bracket` - Xem sơ đồ nhánh đấu
| Test Case ID | Mục tiêu Test (Scenario) | Loại Test | Input Data | Kết quả mong đợi (Expected Output) | Trạng thái |
|---|---|---|---|---|---|
| `TC_TOUR_BRACKET_VIEW_01` | Xem sơ đồ cây nhánh đấu | Positive | `id` giải đấu đã sinh nhánh | HTTP 200 OK. Danh sách các trận, RoundName, P1, P2, Scores, Status. | |

---

### 9.7 `PUT /api/v1/matches/{matchId}/score` - Nhập tỉ số & Đôn người thắng lên vòng trong
- **Params**: `scoreP1`, `scoreP2`, `winnerId`

| Test Case ID | Mục tiêu Test (Scenario) | Loại Test | Input Data | Kết quả mong đợi (Expected Output) | Trạng thái |
|---|---|---|---|---|---|
| `TC_MATCH_SCORE_01` | Nhập tỉ số vòng bảng / bán kết (Đôn lên vòng sau) | Positive | `matchIndex > 1`, nhập điểm và chọn người thắng | HTTP 200 OK. Cập nhật tỉ số, gán `winnerId` vào trận tiếp theo `MatchIndex / 2`. | |
| `TC_MATCH_SCORE_02` | Nhập tỉ số trận Chung kết (`matchIndex == 1`) & Trao thưởng | Business Rule | Trận chung kết kết thúc | HTTP 200 OK. Tự động trả thưởng (`firstPrize.RewardAmount`) trực tiếp vào ví của Quán quân. | |
| `TC_MATCH_SCORE_03` | Trận đấu không tồn tại | Negative | `matchId` ngẫu nhiên | HTTP 404 Not Found. | |

---

## MODULE 10: SOCIAL, LFG & COMMUNITY
*Controllers: `LfgController`, `CommunityController` | Base Routes: `/api/v1/lfgs`, `/api/v1/community`*

### 10.1 `POST /api/v1/lfgs` - Tạo thẻ Tìm nhóm (Looking For Group)
- **Quyền hạn**: Yêu cầu Bearer Token (`[Authorize]`)
- **Query / Params**: `courtSlotId`, `slotsNeeded`, `skillTag`, `totalAmount`

| Test Case ID | Mục tiêu Test (Scenario) | Loại Test | Input Data | Kết quả mong đợi (Expected Output) | Trạng thái |
|---|---|---|---|---|---|
| `TC_LFG_CREATE_01` | Tạo thẻ tìm người chơi ghép trận thành công | Positive | Ca sân hợp lệ, số lượng slot cần tìm > 0 | HTTP 200 OK. Thẻ LFG được tạo ở trạng thái OPEN. | |

---

### 10.2 `POST /api/v1/lfgs/{cardId}/claim` - Nhận slot vào nhóm ghép
| Test Case ID | Mục tiêu Test (Scenario) | Loại Test | Input Data | Kết quả mong đợi (Expected Output) | Trạng thái |
|---|---|---|---|---|---|
| `TC_LFG_CLAIM_01` | Tham gia vào nhóm ghép còn slot trống | Positive | `cardId` còn slot trống | HTTP 200 OK. Giảm slot còn lại, tạo `LfgParticipant`. | |
| `TC_LFG_CLAIM_02` | Thẻ tìm nhóm đã hết chỗ | Business Rule | `slotsNeeded` đã về 0 | HTTP 400 Bad Request. Báo thẻ đã đủ người. | |

---

### 10.3 `POST /api/v1/community/posts` & `POST /posts/{postId}/comments` - Bài viết & Bình luận Feed
| Test Case ID | Mục tiêu Test (Scenario) | Loại Test | Input Data | Kết quả mong đợi (Expected Output) | Trạng thái |
|---|---|---|---|---|---|
| `TC_COMM_POST_01` | Đăng bài viết cộng đồng thành công | Positive | `content: "Hôm nay đánh cầu rất vui!"`, kèm ảnh | HTTP 200 OK. Bài viết được đăng. | |
| `TC_COMM_COMMENT_01` | Bình luận vào bài viết | Positive | `postId` hợp lệ, nội dung bình luận | HTTP 200 OK. Bình luận được ghi nhận. | |

---

## MODULE 11: AI ASSISTANT (TRỢ LÝ THÔNG MINH)
*Controller: `AiAssistantController` | Base Route: `/api/v1/ai/sessions`*

### 11.1 Các endpoint Chatbot AI:
- `POST /api/v1/ai/sessions` : Tạo phiên chat mới
- `GET /api/v1/ai/sessions` : Lấy lịch sử các phiên chat của tôi
- `GET /api/v1/ai/sessions/{id}/messages` : Lấy các tin nhắn trong phiên chat
- `POST /api/v1/ai/sessions/{id}/chat` : Gửi tin nhắn hỏi đáp với AI Assistant

| Test Case ID | Mục tiêu Test (Scenario) | Loại Test | Input Data | Kết quả mong đợi (Expected Output) | Trạng thái |
|---|---|---|---|---|---|
| `TC_AI_SESSION_01` | Khởi tạo phiên chat mới | Positive | Token người dùng hợp lệ | HTTP 200 OK. Trả về `sessionId` mới. | |
| `TC_AI_HISTORY_01` | Lấy lịch sử các phiên chat | Positive | Token người dùng | HTTP 200 OK. Danh sách các phiên trò chuyện trước đây. | |
| `TC_AI_CHAT_01` | Gửi câu hỏi cho AI (Hỏi tìm sân, luật chơi) | Positive | `message: "Tìm sân cầu lông gần Quận 9 giúp tôi"` | HTTP 200 OK. Nhận câu trả lời thông minh từ AI Assistant. | |
| `TC_AI_CHAT_02` | Gửi tin nhắn rỗng cho AI | Negative | `message: ""` | HTTP 400 Bad Request. | |

---

## MODULE 12: PAYMENTS & NOTIFICATIONS
*Controllers: `PaymentController`, `NotificationController` | Base Routes: `/api/v1/payments`, `/api/v1/notifications`*

### 12.1 `POST /api/v1/payments/webhook` - Webhook nhận kết quả thanh toán từ cổng trung gian
| Test Case ID | Mục tiêu Test (Scenario) | Loại Test | Input Data | Kết quả mong đợi (Expected Output) | Trạng thái |
|---|---|---|---|---|---|
| `TC_PAY_WEBHOOK_01` | Webhook VNPay gửi dữ liệu hợp lệ | Positive | Chữ ký `X-Signature` hợp lệ, payload thanh toán thành công | HTTP 200 OK. Cập nhật trạng thái ví và đơn hàng. | |
| `TC_PAY_WEBHOOK_02` | Webhook chữ ký sai (Giả mạo dữ liệu) | Security | Chữ ký `X-Signature` không khớp | HTTP 400 hoặc 401 Unauthorized. Từ chối xử lý. | |

---

### 12.2 `GET /api/v1/notifications` & `PUT /api/v1/notifications/{id}/read` - Quản lý thông báo
| Test Case ID | Mục tiêu Test (Scenario) | Loại Test | Input Data | Kết quả mong đợi (Expected Output) | Trạng thái |
|---|---|---|---|---|---|
| `TC_NOTIF_GET_01` | Lấy danh sách thông báo của tôi | Positive | Token người dùng hợp lệ | HTTP 200 OK. Danh sách thông báo (đặt sân thành công, hủy ca, mời chia tiền). | |
| `TC_NOTIF_READ_01` | Đánh dấu thông báo đã đọc | Positive | `id` thông báo hợp lệ | HTTP 200 OK. Trạng thái đổi thành đã đọc. | |

---

## MODULE 13: MASTER DATA
*Controller: `MasterDataController` | Base Route: `/api/v1/master-data`*

### 13.1 `GET /api/v1/master-data/sports` & `GET /api/v1/master-data/amenities`
| Test Case ID | Mục tiêu Test (Scenario) | Loại Test | Input Data | Kết quả mong đợi (Expected Output) | Trạng thái |
|---|---|---|---|---|---|
| `TC_MD_SPORTS_01` | Lấy danh mục môn thể thao | Positive | Không param | HTTP 200 OK. Danh sách: Cầu lông, Bóng đá, Pickleball, Tennis, Bóng rổ,... | |
| `TC_MD_AMENITIES_01` | Lấy danh mục tiện ích sân | Positive | Không param | HTTP 200 OK. Danh sách: Wifi, Bãi đỗ xe, Điều hòa, Phòng tắm, Trà đá,... | |

---

## MODULE 14: SYSTEM SEEDER
*Controller: `SeederController` | Base Route: `/api/v1/seeder`*

### 14.1 `POST /api/v1/seeder/run` - Sinh dữ liệu mẫu thử nghiệm
- **Quyền hạn**: Role `Admin`, chỉ chạy ở môi trường Development (ẩn khỏi Swagger)

| Test Case ID | Mục tiêu Test (Scenario) | Loại Test | Input Data | Kết quả mong đợi (Expected Output) | Trạng thái |
|---|---|---|---|---|---|
| `TC_SEED_01` | Admin chạy Seeder ở môi trường Development | Positive | Token Admin, server `ASPNETCORE_ENVIRONMENT=Development` | HTTP 200 OK. Tự động sinh User mẫu, Sân mẫu, Lịch ca, Booking mẫu và Giải đấu mẫu. | |
| `TC_SEED_02` | Gọi Seeder khi chưa đăng nhập | Security | Không có Token | HTTP 401 Unauthorized. | |
| `TC_SEED_03` | Player / Owner gọi Seeder | Security | Token Player hoặc Owner | HTTP 403 Forbidden. | |
| `TC_SEED_04` | Admin gọi Seeder trên Production | Security | Token Admin, server Production | HTTP 404 Not Found. | |

