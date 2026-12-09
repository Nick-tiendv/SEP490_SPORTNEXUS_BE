# VALIDATION & BUSINESS RULES - SPORT NEXUS BACKEND

Tài liệu liệt kê **toàn bộ** những gì hệ thống kiểm tra: kiểm tra dữ liệu đầu vào (validation), phân quyền, và luật nghiệp vụ (business rule), theo từng API. Nội dung được trích trực tiếp từ code (service, controller, helper, job chạy nền), câu thông báo giữ nguyên văn để FE / tester đối chiếu.

**Cách đọc**
- Mỗi API có bảng: **Điều kiện kiểm tra → Mã HTTP → Thông báo (message)**. Các dòng xếp đúng **thứ tự** server kiểm tra; API chỉ trả về **lỗi đầu tiên** gặp phải.
- `{...}` trong thông báo là giá trị thật được điền vào (số tiền, giờ, tên...).
- Giờ trong thông báo là giờ Việt Nam (UTC+7).
- Các luật dùng chung cho mọi API (đăng nhập, phân quyền, phân trang, upload ảnh...) ở **Phần 1**, không lặp lại ở từng API.

**Mục lục**
1. [Luật chung toàn hệ thống](#1-luật-chung-toàn-hệ-thống)
2. [Xác thực & tài khoản cá nhân](#2-xác-thực--tài-khoản-cá-nhân)
3. [Quản lý tài khoản (Admin) & tra cứu](#3-quản-lý-tài-khoản-admin--tra-cứu)
4. [Môn thể thao yêu thích & xác minh chủ sân (eKYC)](#4-môn-thể-thao-yêu-thích--xác-minh-chủ-sân-ekyc)
5. [Cơ sở thể thao](#5-cơ-sở-thể-thao)
6. [Sân con](#6-sân-con)
7. [Ca sân](#7-ca-sân)
8. [Đặt sân](#8-đặt-sân)
9. [Check-in & Fair Play](#9-check-in--fair-play)
10. [Đánh giá cơ sở](#10-đánh-giá-cơ-sở)
11. [Ghép kèo (LFG)](#11-ghép-kèo-lfg)
12. [Đội](#12-đội)
13. [Giải đấu & trận đấu](#13-giải-đấu--trận-đấu)
14. [Cộng đồng](#14-cộng-đồng)
15. [Thông báo](#15-thông-báo)
16. [Ví, nạp tiền, rút tiền](#16-ví-nạp-tiền-rút-tiền)
17. [Gói đẩy tin](#17-gói-đẩy-tin)
18. [Khiếu nại / báo cáo](#18-khiếu-nại--báo-cáo)
19. [Trợ lý AI](#19-trợ-lý-ai)
20. [Thống kê](#20-thống-kê)
21. [Admin - quản trị](#21-admin---quản-trị)
22. [Luật tự động chạy nền (không gọi qua API)](#22-luật-tự-động-chạy-nền-không-gọi-qua-api)
23. [Bảng giới hạn & hằng số](#23-bảng-giới-hạn--hằng-số)
24. [Những chỗ kiểm tra còn lỏng (nên bổ sung)](#24-những-chỗ-kiểm-tra-còn-lỏng-nên-bổ-sung)

---

## 1. Luật chung toàn hệ thống

### 1.1. Đăng nhập (JWT)
| Kiểm tra | Mã | Thông báo |
|---|---|---|
| Không gửi token / token sai chữ ký / sai issuer, audience / hết hạn (không có thời gian bù, `ClockSkew = 0`) | 401 | Bạn chưa đăng nhập hoặc phiên làm việc đã hết hạn. Vui lòng đăng nhập để tiếp tục. |
| Tài khoản của token không còn tồn tại hoặc bị khóa (`IsActive = false`) | 401 | (token bị từ chối, trả thông báo 401 như trên) |
| Token được cấp **trước** lần đăng xuất / đặt lại mật khẩu gần nhất (`TokenRevokedAt`) | 401 | (token bị từ chối, trả thông báo 401 như trên) |
| Đúng token nhưng sai role (vd Player gọi API Owner / Admin) | 403 | Bạn không có quyền truy cập vào tài nguyên này. |

- Token sống **7 ngày**; refresh token sống 7 ngày, dùng 1 lần (gọi lại sẽ bị thu hồi).
- 3 role: `Player`, `Owner` (chủ sân), `Admin`. Cột **Quyền** ở từng API: *Công khai* = không cần đăng nhập, *Đăng nhập* = role nào cũng được.

### 1.2. Dữ liệu sai kiểu / thiếu trường bắt buộc (tự động)
- Body JSON sai cú pháp, sai kiểu (gửi chữ vào trường số, Guid sai định dạng...), hoặc vi phạm thuộc tính `[Required]`, `[MaxLength]`, `[Range]` trên request model → **400** dạng khác:
  `{ "title": "One or more validation errors occurred.", "status": 400, "errors": { "tênTrường": ["câu lỗi"] } }`
- Route có ràng buộc `{id:guid}` mà truyền chuỗi không phải Guid → **404** (không vào được API).
- Enum trong body (vd `categoryType`, `status` của ca sân) phải gửi **dạng số**.

### 1.3. Giới hạn số lần gọi (theo IP)
| API | Giới hạn | Vượt quá |
|---|---|---|
| `register`, `login`, `verify-otp`, `reset-password`, `refresh-token`, `google`, `facebook` | 10 lần / 1 phút | 429 `Bạn thao tác quá nhiều lần, vui lòng thử lại sau ít phút.` |
| `send-otp`, `forgot-password`, `me/email/send-otp` | 5 lần / 10 phút | 429 (như trên) |
| `me/email/verify` | 10 lần / 1 phút | 429 (như trên) |
| `send-otp`, `me/email/send-otp` (thêm luật riêng): gửi lại OTP cho cùng số / email trong vòng 60 giây | | 429 `Vui lòng chờ ít nhất 60 giây trước khi yêu cầu mã OTP mới.` |
| Trợ lý AI: mỗi người 5 câu hỏi / phút | | 429 `Bạn gửi câu hỏi quá nhanh, vui lòng đợi khoảng 1 phút rồi thử lại` |

### 1.4. Phân trang
- `page` < 1 được tự đổi thành 1. `pageSize` < 1 dùng mặc định (thường 20), lớn hơn 100 bị cắt về 100 (Cộng đồng: mặc định 10, tối đa 50). Không báo lỗi.

### 1.5. Upload ảnh (avatar, logo đội, ảnh bài viết, ảnh cơ sở, ảnh CCCD)
| Kiểm tra | Mã | Thông báo |
|---|---|---|
| Không gửi file (field `file`) | 400 | Vui lòng chọn ảnh để tải lên. (eKYC: `Vui lòng chọn ảnh`) |
| File rỗng | 400 | Vui lòng chọn ảnh để tải lên. |
| Lớn hơn 5MB | 400 | Avatar: `Ảnh đại diện không được vượt quá 5MB.` / Logo đội: `Logo không được vượt quá 5MB.` / Bài viết: `Ảnh không được vượt quá 5MB.` / eKYC: `Ảnh không được vượt quá 5MB` / Cơ sở: `Ảnh "{tên}" vượt quá 5MB` |
| Không phải JPG / PNG / WEBP (kiểm theo Content-Type) | 400 | Chỉ hỗ trợ ảnh định dạng JPG, PNG hoặc WEBP. (eKYC: `Chỉ hỗ trợ ảnh JPG, PNG hoặc WEBP`) |
| Cloudinary lỗi / chưa cấu hình | 500 | Tải ảnh lên thất bại, vui lòng thử lại sau. |

### 1.6. Mã OTP khi chưa có cổng SMS
- Hệ thống **chưa có cổng SMS**: OTP số điện thoại chỉ được lưu, chưa gửi tin nhắn thật.
- Mã OTP chỉ được trả trong response (`data.devOtp`) khi server bật cấu hình `Auth:ExposeDevOtp = true` (môi trường Development đã bật sẵn). Mặc định **tắt**: response vẫn có trường `devOtp` nhưng giá trị là `null`.
- Không bật trên server thật: ai biết số điện thoại / email của người khác sẽ lấy được mã để đặt lại mật khẩu của họ.

### 1.7. Luật hiển thị / nhận đặt dùng chung
- **Cơ sở công khai** (hiện trong tìm kiếm, danh sách): chưa xóa, đang hoạt động (`Active`), **đã được Admin duyệt**, không bị khóa. Cơ sở không công khai thì chỉ chủ sân và Admin xem được chi tiết (người khác nhận 404).
- **Sân con nhận đặt**: sân con chưa xóa và `Active`, cơ sở của nó chưa xóa, `Active`, đã duyệt, không bị khóa. Nếu không → `Sân này hiện đang tạm ngưng nhận đặt (sân con hoặc cơ sở đang bảo trì / ngưng hoạt động)`.
- **Ca được đặt** (`isBookable`): ca trống (`Available`), chưa tới giờ bắt đầu, sân con đang nhận đặt.
- Tham số ngày (`date`, `from`, `to`...) dạng `yyyy-MM-dd`, hiểu theo ngày Việt Nam.
- Xóa đa số là **xóa mềm** (`IsDeleted`), dữ liệu đã xóa không hiện và coi như không tồn tại (404).

### 1.8. Lỗi hệ thống
- Lỗi ngoài dự kiến trả **500** với câu chung (`... thất bại, vui lòng thử lại sau` hoặc `Hệ thống đang gặp sự cố, vui lòng thử lại sau.`), không trả nội dung lỗi kỹ thuật; chi tiết lỗi chỉ ghi vào log server.
- Dịch vụ ngoài chưa cấu hình → **503**; dịch vụ ngoài lỗi → **502** (PayOS, Google, Facebook, Gemini).

---

## 2. Xác thực & tài khoản cá nhân

### `POST /api/auth/register` - Đăng ký (Công khai)
| Điều kiện | Mã | Thông báo |
|---|---|---|
| `username` trống hoặc không khớp `^[a-zA-Z0-9._]{3,30}$` (3-30 ký tự, chỉ chữ không dấu, số, `.`, `_`, không dấu cách) | 400 | Tên đăng nhập không hợp lệ. Phải viết liền không dấu, từ 3-30 ký tự, chỉ chứa chữ cái, số, dấu chấm (.) hoặc gạch dưới (_). |
| `phone` (sau khi bỏ dấu cách, `-`, `.`; đổi `+84`/`84` thành `0`) không khớp `^0(3\|5\|7\|8\|9)[0-9]{8}$` | 400 | Số điện thoại không đúng định dạng Việt Nam (ví dụ: 0912345678 hoặc +84912345678). |
| `email` trống hoặc không khớp `^[a-zA-Z0-9._%+-]+@[a-zA-Z0-9.-]+\.[a-zA-Z]{2,}$` | 400 | Email không đúng định dạng (phải chứa ký tự '@' và tên miền hợp lệ như .com). |
| `fullName` trống / > 100 ký tự | 400 | Họ và tên không được để trống. / Họ và tên tối đa 100 ký tự. |
| `password` trống hoặc < 6 ký tự | 400 | Mật khẩu phải có ít nhất 6 ký tự. |
| `username` đã tồn tại (phân biệt hoa thường) | 400 | Tên đăng nhập đã tồn tại. |
| `phone` đã được dùng | 400 | Số điện thoại này đã được sử dụng. |
| `email` đã được dùng (không phân biệt hoa thường) | 400 | Email này đã được sử dụng. |
| Có gửi `otpCode` nhưng sai / hết hạn (OTP loại REGISTER của số đó) | 400 | Mã OTP xác thực số điện thoại không chính xác hoặc đã hết hạn. |
| `sports` (môn yêu thích): xem luật ở [mục 4](#put-apiauthmesports---cập-nhật-môn-yêu-thích-đăng-nhập) | 400 | (thông báo tương ứng) |
| Role không hợp lệ / chưa có trong hệ thống | 500 | Vai trò người dùng không hợp lệ hoặc chưa được cấu hình. |

- Email lưu dạng chữ thường, ở trạng thái **chưa xác thực** (`isEmailVerified = false`); xác thực sau bằng [`/api/auth/me/email/...`](#xác-thực-email-đăng-nhập). `otpCode` không bắt buộc; có OTP đúng thì số điện thoại được đánh dấu đã xác thực.
- Tự tạo ví khi đăng ký. Đăng ký thành công **chưa trả token**, phải gọi login.

### `POST /api/auth/register-admin` - Tạo tài khoản Admin (Admin)
| Điều kiện | Mã | Thông báo |
|---|---|---|
| Người gọi không phải Admin | 403 | Bạn không có quyền tạo tài khoản Quản trị viên (Chỉ Admin mới có thể thực hiện thao tác này). |
| Định dạng username / số điện thoại / email / họ tên / mật khẩu | 400 | (giống hệt `register`) |
| Trùng username / số điện thoại / email (email không phân biệt hoa thường) | 400 | Tên đăng nhập đã tồn tại. / Số điện thoại này đã được sử dụng. / Email này đã được sử dụng. |
| Role Admin chưa có trong DB | 500 | Cấu hình vai trò Admin không tồn tại. |

### `POST /api/auth/login` - Đăng nhập (Công khai)
| Điều kiện | Mã | Thông báo |
|---|---|---|
| Không có tài khoản khớp `username` (nhận username, email hoặc số điện thoại), tài khoản đã xóa, hoặc sai mật khẩu | 401 | Tên đăng nhập, email, số điện thoại hoặc mật khẩu không chính xác. |
| Tài khoản bị khóa (`IsActive = false`) | 403 | Tài khoản của bạn đã bị vô hiệu hóa hoặc tạm khóa. Vui lòng liên hệ Quản trị viên để được hỗ trợ. |

### `POST /api/auth/send-otp` - Gửi OTP (Công khai)
| Điều kiện | Mã | Thông báo |
|---|---|---|
| Thiếu `phone` / `type` | 400 | Số điện thoại là bắt buộc. / Loại yêu cầu OTP là bắt buộc. |
| Số điện thoại sai định dạng Việt Nam | 400 | Số điện thoại không đúng định dạng Việt Nam. |
| `type = REGISTER` mà số đã có tài khoản | 400 | Số điện thoại này đã được sử dụng bởi một tài khoản khác. |
| Đã gửi OTP cho số này trong 60 giây gần đây (`REGISTER`) | 429 | Vui lòng chờ ít nhất 60 giây trước khi yêu cầu mã OTP mới. |

- OTP có hiệu lực **5 phút**. `devOtp` chỉ có giá trị khi bật `Auth:ExposeDevOtp` ([1.6](#16-mã-otp-khi-chưa-có-cổng-sms)).
- `type = FORGOT_PASSWORD`: luôn trả **200** cùng một câu như `forgot-password` (dù số có tài khoản hay không, dù đang trong 60 giây chờ), để không ai dò được số nào đã đăng ký.

### `POST /api/auth/verify-otp` - Xác thực OTP (Công khai)
| Điều kiện | Mã | Thông báo |
|---|---|---|
| Thiếu `phone`, `otpCode`, `type` | 400 | Số điện thoại là bắt buộc. / Mã OTP là bắt buộc. / Loại OTP là bắt buộc. |
| OTP sai, hết hạn hoặc đã dùng | 400 | Mã OTP không chính xác hoặc đã hết hạn. |

- `type = FORGOT_PASSWORD`: trường `phone` nhận **số điện thoại hoặc email** đã nhập ở bước quên mật khẩu. Bước này chỉ kiểm tra mã, **không** làm mã hết hiệu lực (mã còn dùng ở `reset-password`).

### `POST /api/auth/forgot-password` - Quên mật khẩu (Công khai)
| Điều kiện | Mã | Thông báo |
|---|---|---|
| Thiếu `identifier` | 400 | Số điện thoại hoặc Email là bắt buộc. |
| Mọi trường hợp còn lại (có hay không có tài khoản khớp số điện thoại / email, đang trong 60 giây chờ) | 200 | Nếu thông tin khớp với một tài khoản, mã OTP đặt lại mật khẩu đã được gửi về số điện thoại của tài khoản đó. Mã có hiệu lực trong 5 phút. |

- Không tiết lộ tài khoản có tồn tại hay không. OTP gửi về số điện thoại của tài khoản. FE giữ lại thông tin người dùng đã nhập để dùng ở `verify-otp` / `reset-password`.

### `POST /api/auth/reset-password` - Đặt lại mật khẩu bằng OTP (Công khai)
| Điều kiện | Mã | Thông báo |
|---|---|---|
| Thiếu `phone`, `otpCode`, `newPassword`, `confirmPassword` | 400 | (câu "... là bắt buộc." tương ứng) |
| `newPassword` < 6 ký tự | 400 | Mật khẩu mới phải có ít nhất 6 ký tự. |
| `confirmPassword` khác `newPassword` | 400 | Xác nhận mật khẩu mới không trùng khớp. |
| OTP sai / hết hạn, hoặc không có tài khoản khớp | 400 | Mã OTP không chính xác hoặc đã hết hạn. |

- Trường `phone` nhận **số điện thoại hoặc email** (thông tin đã nhập ở `forgot-password`).
- Thành công: đăng xuất mọi phiên cũ (token cũ hết hiệu lực).

### `POST /api/auth/refresh-token` - Làm mới token (Công khai)
| Điều kiện | Mã | Thông báo |
|---|---|---|
| Thiếu `refreshToken` | 400 | Refresh Token là bắt buộc. |
| Refresh token không tồn tại, đã thu hồi hoặc hết hạn | 401 | Refresh Token không hợp lệ hoặc đã hết hạn. |
| Tài khoản bị khóa | 403 | Tài khoản của bạn đã bị khóa hoặc ngừng hoạt động. |

### `POST /api/auth/google` / `POST /api/auth/facebook` - Đăng nhập mạng xã hội (Công khai)
| Điều kiện | Mã | Thông báo |
|---|---|---|
| Thiếu token | 400 | Thiếu idToken của Google. / Thiếu accessToken của Facebook. |
| Server chưa cấu hình | 503 | Đăng nhập Google chưa được cấu hình (Auth:Google:ClientIds). / Đăng nhập Facebook chưa được cấu hình (Auth:Facebook:AppId / AppSecret). |
| Google: token sai / hết hạn | 401 | Token Google không hợp lệ hoặc đã hết hạn. / Token Google đã hết hạn. |
| Google: token cấp cho app khác (sai `aud`, sai `iss`) | 401 | Token Google không dành cho ứng dụng này. |
| Facebook: token sai / cấp cho app khác / không lấy được thông tin / user_id không khớp | 401 | Token Facebook không hợp lệ hoặc đã hết hạn. / Token Facebook không dành cho ứng dụng này. / Không lấy được thông tin tài khoản Facebook. / Token Facebook không hợp lệ. |
| Không kết nối được Google / Facebook | 502 | Không kết nối được tới Google, vui lòng thử lại. / Không kết nối được tới Facebook, vui lòng thử lại. |
| Email Google / Facebook trùng một tài khoản đăng ký thường **chưa xác thực email** | 409 | Email này đã được dùng để đăng ký tài khoản nhưng chưa được xác thực. Vui lòng đăng nhập bằng mật khẩu và xác thực email (POST /api/auth/me/email/send-otp) trước khi liên kết với Google / Facebook. |
| Tài khoản liên kết đã bị xóa | 403 | Tài khoản liên kết đã bị xóa. |
| Tài khoản bị khóa | 403 | Tài khoản của bạn đã bị vô hiệu hóa hoặc tạm khóa. Vui lòng liên hệ Quản trị viên để được hỗ trợ. |

- Lần đầu đăng nhập tự tạo tài khoản Player (`isNewUser = true`), chưa có số điện thoại (`needsPhone = true`) và chưa có mật khẩu (`hasPassword = false`). Email lấy từ Google (chỉ khi Google đã xác minh) / Facebook được coi là đã xác thực.
- Email trùng tài khoản đăng ký thường **đã xác thực email**: tự liên kết vào tài khoản đó. Chưa xác thực thì từ chối (409) để chống chiếm tài khoản bằng cách đăng ký trước email của người khác.

### `POST /api/auth/me/phone` - Bổ sung số điện thoại (Đăng nhập)
| Điều kiện | Mã | Thông báo |
|---|---|---|
| Số điện thoại sai định dạng Việt Nam | 400 | Số điện thoại không đúng định dạng Việt Nam. |
| Thiếu OTP | 400 | Vui lòng nhập mã OTP. |
| Tài khoản không tồn tại | 404 | Không tìm thấy thông tin tài khoản. |
| Tài khoản đã có số điện thoại đã xác thực | 400 | Tài khoản đã có số điện thoại đã xác thực. |
| Số đã thuộc tài khoản khác | 400 | Số điện thoại này đã được sử dụng. |
| OTP sai / hết hạn | 400 | Mã OTP không chính xác hoặc đã hết hạn. |

### Xác thực email (Đăng nhập)
| API | Điều kiện | Mã | Thông báo |
|---|---|---|---|
| `POST /api/auth/me/email/send-otp` | Tài khoản không tồn tại | 404 | Không tìm thấy thông tin tài khoản. |
| | Email đã xác thực | 400 | Email của tài khoản đã được xác thực. |
| | Tài khoản chưa có email thật (tài khoản Facebook không có email) | 400 | Tài khoản chưa có email hợp lệ để xác thực. |
| | Server chưa cấu hình SMTP (và không bật `Auth:ExposeDevOtp`) | 503 | Chức năng gửi email chưa được cấu hình, vui lòng thử lại sau. |
| | Gửi lại trong 60 giây | 429 | Vui lòng chờ ít nhất 60 giây trước khi yêu cầu mã OTP mới. |
| | SMTP lỗi | 502 | Không gửi được email, vui lòng thử lại sau. |
| `POST /api/auth/me/email/verify` `{ otpCode }` | Thiếu mã | 400 | Vui lòng nhập mã OTP. |
| | Email đã xác thực | 400 | Email của tài khoản đã được xác thực. |
| | Mã sai / hết hạn (10 phút) | 400 | Mã OTP không chính xác hoặc đã hết hạn. |

- Mã 6 số, hiệu lực **10 phút**, gửi về email của tài khoản (message trả email đã che, vd `n******@gmail.com`).
- Cấu hình gửi email (biến môi trường): `Email__SmtpHost`, `Email__SmtpPort` (mặc định 587), `Email__SmtpUser`, `Email__SmtpPassword`, `Email__FromAddress`, `Email__FromName`, `Email__EnableSsl` (mặc định true).
- `login`, `GET /api/auth/me` trả thêm `isEmailVerified`. Admin đổi email của tài khoản thì email về lại trạng thái chưa xác thực.

### `POST /api/auth/set-password` - Đặt mật khẩu lần đầu (Đăng nhập)
| Điều kiện | Mã | Thông báo |
|---|---|---|
| Mật khẩu mới trống hoặc < 6 ký tự | 400 | Mật khẩu mới phải có ít nhất 6 ký tự. |
| Xác nhận không khớp | 400 | Xác nhận mật khẩu mới không khớp. |
| Tài khoản không tồn tại | 404 | Không tìm thấy thông tin tài khoản. |
| Tài khoản đã có mật khẩu | 400 | Tài khoản đã có mật khẩu, vui lòng dùng chức năng đổi mật khẩu. |

### `POST /api/auth/change-password` - Đổi mật khẩu (Đăng nhập)
| Điều kiện | Mã | Thông báo |
|---|---|---|
| Thiếu `oldPassword` / `newPassword` / `confirmPassword` | 400 | (câu "... là bắt buộc." tương ứng) |
| Mật khẩu mới < 6 ký tự | 400 | Mật khẩu mới phải có ít nhất 6 ký tự. |
| Xác nhận không khớp | 400 | Xác nhận mật khẩu mới không khớp. |
| Tài khoản không tồn tại | 404 | Không tìm thấy thông tin tài khoản. |
| Tài khoản Google/Facebook chưa có mật khẩu | 400 | Tài khoản đăng nhập bằng Google/Facebook chưa có mật khẩu. Vui lòng dùng chức năng đặt mật khẩu. |
| Mật khẩu hiện tại sai | 400 | Mật khẩu hiện tại không chính xác. |
| Mật khẩu mới trùng mật khẩu cũ | 400 | Mật khẩu mới không được trùng với mật khẩu cũ. |

### Các API hồ sơ (Đăng nhập)
| API | Điều kiện | Mã | Thông báo |
|---|---|---|---|
| `GET /api/auth/me`, `PUT /api/auth/me` | Tài khoản không tồn tại | 404 | Không tìm thấy thông tin tài khoản. |
| `PUT /api/auth/me` | `fullName` có gửi mà trống / > 100 ký tự | 400 | Họ và tên không được để trống. / Họ và tên tối đa 100 ký tự. |
| | `avatarUrl` không phải link http/https (gửi chuỗi rỗng = xóa ảnh) | 400 | Link ảnh đại diện không hợp lệ (phải là link http/https). |
| `POST /api/auth/me/avatar` | Luật upload ảnh ([1.5](#15-upload-ảnh-avatar-logo-đội-ảnh-bài-viết-ảnh-cơ-sở-ảnh-cccd)) | 400 / 500 | |
| `POST /api/auth/logout` | Không có điều kiện riêng; thu hồi refresh token và mọi token đang dùng | | |

- `PUT /api/auth/me` chỉ sửa `fullName`, `avatarUrl`.

### `DELETE /api/auth/me` - Tự xóa tài khoản (Đăng nhập)
| Điều kiện | Mã | Thông báo |
|---|---|---|
| Tài khoản không tồn tại | 404 | Không tìm thấy thông tin tài khoản. |
| Là Admin | 400 | Tài khoản Quản trị viên không thể tự xóa. |
| Có mật khẩu mà gửi sai / không gửi mật khẩu xác nhận | 400 | Mật khẩu xác nhận không chính xác. |
| Còn đơn đặt sân chưa diễn ra | 400 | Bạn còn lịch đặt sân chưa diễn ra. Vui lòng hủy hoặc hoàn tất trước khi xóa tài khoản. |
| Ví còn tiền (số dư hoặc tiền đang giữ > 0) | 400 | Ví của bạn vẫn còn số dư. Vui lòng sử dụng hoặc rút hết tiền trước khi xóa tài khoản. |
| Đang sở hữu cơ sở thể thao | 400 | Bạn đang sở hữu cơ sở thể thao. Vui lòng liên hệ Quản trị viên để xử lý trước khi xóa tài khoản. |

---

## 3. Quản lý tài khoản (Admin) & tra cứu

### `GET /api/accounts/lookup?phone=` - Tra cứu bạn bè bằng SĐT (Công khai)
| Điều kiện | Mã | Thông báo |
|---|---|---|
| `phone` trống | 400 | Số điện thoại không được để trống |
| Không tìm thấy | 404 | Không tìm thấy người dùng phù hợp với số điện thoại này |

- Số điện thoại trả về đã che (`phoneMasked`), chấp nhận `+84`, dấu cách, dấu gạch.

### API `/api/accounts` khác (Admin)
| API | Điều kiện | Mã | Thông báo |
|---|---|---|---|
| `GET /admin/by-phone` | `phone` trống | 400 | Số điện thoại không được để trống |
| `GET /{id}`, `PUT /{id}`, `DELETE /{id}`, `PATCH /{id}/toggle-status` | Không tìm thấy | 404 | Không tìm thấy tài khoản |
| `POST /api/accounts` | Body rỗng | 400 | Dữ liệu tài khoản không hợp lệ |
| `POST`, `PUT` | Định dạng username / số điện thoại / email / họ tên / mật khẩu (`PUT`: chỉ kiểm trường có gửi; `POST`: mật khẩu bỏ trống thì hệ thống tự sinh) | 400 | (giống hệt `register`) |
| | Trùng username / số điện thoại / email với tài khoản khác | 400 | Tên đăng nhập đã tồn tại. / Số điện thoại này đã được sử dụng. / Email này đã được sử dụng. |
| | Điểm Fair Play ngoài 0-100 | 400 | Điểm Fair Play phải từ 0 đến 100 |
| | `avatarUrl` không phải link http/https | 400 | Link ảnh đại diện không hợp lệ (phải là link http/https). |
| | Role không hợp lệ | 400 | Vai trò không hợp lệ |
| `DELETE /{id}` | Đã xóa trước đó | 400 | Tài khoản đã bị xóa trước đó |
| | Ví còn số dư / tiền đang giữ | 400 | Ví của tài khoản vẫn còn số dư hoặc tiền đang giữ, hãy xử lý ví trước khi xóa tài khoản |
| | Đang sở hữu cơ sở | 400 | Tài khoản đang sở hữu cơ sở thể thao, hãy đóng hoặc chuyển cơ sở trước khi xóa tài khoản |

- `PUT`: đổi mật khẩu hoặc khóa tài khoản thì đăng xuất mọi phiên đang dùng; đổi số điện thoại / email thì trạng thái xác thực tương ứng về `false`.
- `DELETE` là **xóa mềm** (giữ lịch sử đặt sân, giao dịch), tài khoản không đăng nhập được nữa.

---

## 4. Môn thể thao yêu thích & xác minh chủ sân (eKYC)

### `PUT /api/auth/me/sports` - Cập nhật môn yêu thích (Đăng nhập)
| Điều kiện | Mã | Thông báo |
|---|---|---|
| Chọn quá 10 môn | 400 | Chỉ chọn tối đa 10 môn |
| Một môn chọn 2 lần | 400 | Mỗi môn chỉ chọn 1 lần |
| Trình độ không thuộc `BEGINNER, INTERMEDIATE, ADVANCED, PROFESSIONAL` | 400 | Trình độ chỉ nhận: BEGINNER, INTERMEDIATE, ADVANCED, PROFESSIONAL |
| Có môn không tồn tại / đã ngừng | 400 | Có môn thể thao không tồn tại hoặc đã ngừng sử dụng |
| Tài khoản không tồn tại | 404 | Không tìm thấy tài khoản |

### `POST /api/v1/owner/verification` - Gửi hồ sơ eKYC (Owner)
| Điều kiện | Mã | Thông báo |
|---|---|---|
| Body rỗng | 400 | Dữ liệu không hợp lệ |
| Họ tên trống hoặc > 100 ký tự | 400 | Vui lòng nhập họ tên đúng như trên CCCD (tối đa 100 ký tự) |
| Số CCCD không phải đúng 12 chữ số | 400 | Số CCCD phải gồm đúng 12 chữ số |
| Không có ngày sinh, dưới 18 tuổi hoặc trên 100 tuổi | 400 | Chủ sân phải từ 18 tuổi trở lên |
| Địa chỉ > 300 ký tự | 400 | Địa chỉ tối đa 300 ký tự |
| Thiếu link ảnh CCCD mặt trước / mặt sau / ảnh chân dung (phải là link http/https) | 400 | Vui lòng tải lên {tên ảnh} |
| Link giấy phép kinh doanh (nếu có) không phải http/https | 400 | Link giấy phép kinh doanh không hợp lệ |
| Đang có hồ sơ chờ duyệt | 400 | Hồ sơ của bạn đang chờ Quản trị viên duyệt |
| Đã được xác minh | 400 | Tài khoản đã được xác minh |
| CCCD đã được duyệt cho tài khoản khác | 409 | Số CCCD này đã được dùng để xác minh tài khoản khác |

- `POST /api/v1/owner/verification/images`: luật upload ảnh ([1.5](#15-upload-ảnh-avatar-logo-đội-ảnh-bài-viết-ảnh-cơ-sở-ảnh-cccd)).
- Bị từ chối thì được gửi lại hồ sơ mới.

---

## 5. Cơ sở thể thao

### `GET /api/v1/facilities/search` - Tìm kiếm nâng cao (Công khai)
| Điều kiện | Mã | Thông báo |
|---|---|---|
| Chỉ gửi 1 trong 2 `lat` / `lng` | 400 | Vui lòng truyền đủ cả lat và lng |
| `lat` ngoài [-90, 90] / `lng` ngoài [-180, 180] | 400 | lat phải nằm trong khoảng -90 đến 90 / lng phải nằm trong khoảng -180 đến 180 |
| Có `radiusKm` nhưng không có vị trí | 400 | Lọc theo bán kính cần truyền vị trí lat/lng |
| `radiusKm` ≤ 0 hoặc > 100 | 400 | Bán kính phải lớn hơn 0 và không quá 100 km |
| Giá âm | 400 | Giá không được âm |
| `minPrice` > `maxPrice` | 400 | minPrice không được lớn hơn maxPrice |
| `minRating` ngoài 1-5 | 400 | minRating phải từ 1 đến 5 |
| `sortBy` không thuộc `distance, price_asc, price_desc, rating, newest` | 400 | sortBy chỉ nhận: distance, price_asc, price_desc, rating, newest |
| `sortBy = distance` mà không có vị trí | 400 | Sắp xếp theo khoảng cách cần truyền vị trí lat/lng |

- Chỉ trả cơ sở công khai ([1.7](#17-luật-hiển-thị--nhận-đặt-dùng-chung)).

### `GET /api/v1/facilities/{id}` - Chi tiết (Công khai)
| Điều kiện | Mã | Thông báo |
|---|---|---|
| Không tồn tại; hoặc chưa duyệt / bị khóa / ngưng hoạt động mà người xem không phải chủ sân hay Admin | 404 | Không tìm thấy cơ sở thể thao |

### `GET /api/v1/facilities/{facilityId}/reviews` - Đánh giá của cơ sở (Công khai)
| Điều kiện | Mã | Thông báo |
|---|---|---|
| `rating` ngoài 1-5 | 400 | Số sao lọc phải từ 1 đến 5 |
| Cơ sở không tồn tại | 404 | Không tìm thấy cơ sở thể thao |

### `POST /api/v1/facilities` - Tạo cơ sở (Owner) / `PUT /api/v1/facilities/{id}` - Sửa (Owner, Admin)
| Điều kiện | Mã | Thông báo |
|---|---|---|
| Body rỗng | 400 | Dữ liệu cơ sở không hợp lệ / Dữ liệu cập nhật không hợp lệ |
| *(Tạo)* Chủ sân chưa được duyệt eKYC | 403 | Hồ sơ xác minh của bạn đang chờ duyệt, chưa thể tạo cơ sở / Vui lòng gửi hồ sơ xác minh danh tính (eKYC) và chờ Quản trị viên duyệt trước khi tạo cơ sở |
| *(Sửa)* Cơ sở không tồn tại | 404 | Không tìm thấy cơ sở thể thao |
| *(Sửa)* Không phải chủ cơ sở và không phải Admin | 403 | Bạn không có quyền chỉnh sửa cơ sở này |
| Tên trống | 400 | Vui lòng nhập tên cơ sở |
| Tên < 2 hoặc > 200 ký tự | 400 | Tên cơ sở phải từ 2 đến 200 ký tự |
| Địa chỉ trống / > 500 ký tự | 400 | Vui lòng nhập địa chỉ cơ sở / Địa chỉ không được vượt quá 500 ký tự |
| Mô tả > 2000 ký tự | 400 | Mô tả không được vượt quá 2000 ký tự |
| SĐT liên hệ không khớp `^(0\|\+84)[0-9]{8,10}$` | 400 | Số điện thoại không hợp lệ |
| Chỉ gửi 1 trong 2 giờ mở / đóng cửa | 400 | Vui lòng truyền đủ cả giờ mở cửa và giờ đóng cửa |
| Giờ ngoài 00:00 - 24:00 | 400 | Giờ mở / đóng cửa phải nằm trong khoảng 00:00 - 24:00 |
| Giờ mở ≥ giờ đóng | 400 | Giờ mở cửa phải trước giờ đóng cửa |
| Chỉ gửi 1 trong 2 `latitude` / `longitude`, hoặc ngoài khoảng | 400 | Vui lòng truyền đủ cả latitude và longitude / latitude phải nằm trong khoảng -90 đến 90 / longitude phải nằm trong khoảng -180 đến 180 |
| Quá 10 ảnh | 400 | Mỗi cơ sở tối đa 10 ảnh |
| Link ảnh > 1000 ký tự hoặc không phải http/https | 400 | Link ảnh không hợp lệ: {url} |
| Có tiện ích không tồn tại / đã xóa | 400 | Có tiện ích không tồn tại hoặc đã bị xóa |
| Chủ sân đã có cơ sở khác cùng tên (không phân biệt hoa thường) | 409 | Bạn đã có cơ sở tên "{name}" / Chủ sân đã có cơ sở khác tên "{name}" |

- Cơ sở mới tạo ở trạng thái **chờ Admin duyệt**, chưa hiện công khai và chưa nhận đặt.

### Ảnh & tiện ích của cơ sở (Owner, phải là chủ cơ sở)
| API | Điều kiện | Mã | Thông báo |
|---|---|---|---|
| `POST /{id}/images` | Không chọn ảnh | 400 | Vui lòng chọn ít nhất 1 ảnh |
| | Ảnh rỗng / > 5MB / sai định dạng | 400 | Ảnh "{tên}" bị rỗng / Ảnh "{tên}" vượt quá 5MB / Chỉ hỗ trợ ảnh định dạng JPG, PNG hoặc WEBP |
| | Vượt 10 ảnh tính cả ảnh đang có | 400 | Mỗi cơ sở tối đa 10 ảnh (hiện có {n} ảnh) |
| `DELETE /{id}/images/{imageId}`, `PATCH .../thumbnail` | Ảnh không thuộc cơ sở | 404 | Không tìm thấy ảnh của cơ sở |
| `PUT /{id}/amenities` | Có tiện ích không tồn tại | 400 | Có tiện ích không tồn tại hoặc đã bị xóa |
| Tất cả | Cơ sở không tồn tại / không phải chủ | 404 / 403 | Không tìm thấy cơ sở thể thao / (thông báo không có quyền) |

### `DELETE /api/v1/facilities/{id}` - Đóng cơ sở (Owner)
| Điều kiện | Mã | Thông báo |
|---|---|---|
| Còn đơn đặt sắp tới | 400 | Cơ sở đang có {n} đơn đặt sắp tới. Vui lòng hủy và hoàn tiền các đơn này trước khi đóng cơ sở |
| Còn giải đấu chưa kết thúc | 400 | Cơ sở đang có {n} giải đấu chưa kết thúc, không thể đóng |

### `GET /api/v1/facilities/{facilityId}/bookings` - Đơn đặt tại cơ sở (Owner, Admin)
| Điều kiện | Mã | Thông báo |
|---|---|---|
| Cơ sở không tồn tại | 404 | Không tìm thấy cơ sở thể thao |
| Không phải chủ và không phải Admin | 403 | Bạn không có quyền quản lý cơ sở này |
| `status` sai | 400 | Trạng thái đơn chỉ nhận: PENDING, PAID, CHECKED_IN, CANCELLED |

---

## 6. Sân con

### `POST /api/v1/facilities/{facilityId}/courts` (Owner) / `PUT .../courts/{courtId}` (Owner, Admin)
| Điều kiện | Mã | Thông báo |
|---|---|---|
| Body rỗng | 400 | Dữ liệu sân con không hợp lệ / Dữ liệu cập nhật không hợp lệ |
| Cơ sở / sân con không tồn tại | 404 | Không tìm thấy cơ sở thể thao / Không tìm thấy sân con trong cơ sở này |
| Không phải chủ cơ sở (sửa: và không phải Admin) | 403 | Bạn không có quyền thêm sân con cho cơ sở này / Bạn không có quyền chỉnh sửa sân con này |
| Tên trống / > 100 ký tự | 400 | Vui lòng nhập tên sân con / Tên sân con không được vượt quá 100 ký tự |
| Giá mặc định ≤ 0 / > 100.000.000đ | 400 | Giá mặc định phải lớn hơn 0 / Giá mặc định không được vượt quá 100,000,000đ |
| Chưa chọn môn / môn không tồn tại | 400 | Vui lòng chọn môn thể thao / Môn thể thao không tồn tại hoặc đã bị xóa |
| Loại sân / mặt sân > 50 ký tự | 400 | Loại sân tối đa 50 ký tự / Mặt sân tối đa 50 ký tự |
| Số người tối đa ngoài 1-100 | 400 | Số người chơi tối đa phải từ 1 đến 100 |
| Trùng tên sân con trong cơ sở (không phân biệt hoa thường) | 409 | Cơ sở đã có sân con tên "{name}" |
| *(Sửa)* Đổi môn khi sân còn đơn đặt sắp tới | 400 | Sân con đang có {n} đơn đặt sắp tới, không thể đổi môn thể thao |

### `DELETE .../courts/{courtId}` - Xóa sân con (Owner, Admin)
| Điều kiện | Mã | Thông báo |
|---|---|---|
| Không tồn tại / không có quyền | 404 / 403 | Không tìm thấy sân con trong cơ sở này / Bạn không có quyền xóa sân con này |
| Còn đơn đặt sắp tới | 400 | Sân con đang có {n} đơn đặt sắp tới. Vui lòng hủy và hoàn tiền các đơn này trước khi xóa |
| Đang được xếp cho trận đấu giải sắp tới | 400 | Sân con đang được xếp lịch cho trận đấu giải sắp tới, không thể xóa |
| Đang bị giữ khung giờ cho giải còn diễn ra | 400 | Sân con đang được giữ khung giờ cho giải đấu sắp tới, không thể xóa |

---

## 7. Ca sân

### `GET /api/v1/courts/{courtId}/slots?date=` - Lưới ca trong ngày (Công khai)
| Điều kiện | Mã | Thông báo |
|---|---|---|
| Sân con / cơ sở không tồn tại | 404 | Không tìm thấy sân con |

- Bỏ trống `date` = hôm nay. Không có ca → 200 với danh sách rỗng, message `Không có ca nào trong ngày này`.

### `POST /api/v1/courts/{courtId}/slots/generate` - Sinh ca (Owner, chủ cơ sở)
| Điều kiện | Mã | Thông báo |
|---|---|---|
| Body rỗng | 400 | Dữ liệu sinh ca không hợp lệ |
| Thiếu `dateFrom` / `dateTo` | 400 | Vui lòng chọn khoảng ngày (DateFrom, DateTo) |
| `dateFrom` > `dateTo` | 400 | DateFrom không được lớn hơn DateTo |
| `dateFrom` là ngày đã qua | 400 | Không thể sinh ca cho ngày đã qua |
| Khoảng ngày > 92 ngày | 400 | Mỗi lần chỉ được thao tác tối đa 92 ngày |
| Thời lượng ca ngoài 15-480 phút | 400 | Thời lượng mỗi ca phải từ 15 đến 480 phút |
| Giá ≤ 0 / > 100.000.000đ | 400 | Giá ca phải lớn hơn 0 và không vượt quá 100,000,000đ |
| Sân con không tồn tại / không phải chủ | 404 / 403 | Không tìm thấy sân con / Bạn không có quyền sinh ca cho sân con này |
| Không gửi giờ mà cơ sở cũng chưa cài giờ mở cửa | 400 | Vui lòng nhập giờ mở / đóng cửa (hoặc cài đặt giờ mở cửa cho cơ sở) |
| Giờ ngoài 00:00 - 24:00 / mở ≥ đóng | 400 | Giờ mở / đóng cửa phải nằm trong khoảng 00:00 - 24:00 / OpenTime phải nhỏ hơn CloseTime |
| Khoảng giờ mở cửa ngắn hơn 1 ca | 400 | Khoảng giờ mở cửa ngắn hơn thời lượng 1 ca |
| Tổng số ca sinh ra > 5000 | 400 | Mỗi lần chỉ được sinh tối đa 5000 ca, hãy chia nhỏ khoảng ngày |
| Bảng giá (`priceRules`): giờ sai / giá sai / thứ ngoài 0-6 | 400 | Khung giờ của bảng giá không hợp lệ (StartTime phải trước EndTime, trong khoảng 00:00 - 24:00) / Giá trong bảng giá phải lớn hơn 0 và không vượt quá 100,000,000đ / Thứ trong bảng giá chỉ nhận 0 (Chủ nhật) đến 6 (Thứ 7) |
| Đang có request sinh ca khác cho cùng sân | 409 | Đang có thao tác sinh ca khác cho sân này, vui lòng thử lại |

- Bỏ trống thời lượng = thời lượng mặc định của môn; bỏ trống giờ = giờ mở cửa cơ sở; bỏ trống giá = giá mặc định sân con.
- Ca đã qua giờ thì bỏ qua. Ca trùng khớp ca trống có sẵn chỉ cập nhật giá; ca đã đặt / bảo trì / lệch giờ được giữ nguyên.

### `POST /api/v1/facilities/{id}/slots/generate` - Sinh ca cho nhiều sân (Owner)
- Như trên, thêm: cơ sở không tồn tại 404 `Không tìm thấy cơ sở thể thao`; không phải chủ 403 `Bạn không có quyền sinh ca cho cơ sở này`; có sân con không thuộc cơ sở 400 `Có sân con không thuộc cơ sở này hoặc đã bị xóa`; cơ sở chưa có sân con 400 `Cơ sở chưa có sân con nào để sinh ca`.

### `PUT /api/v1/slots/{slotId}/status` - Đổi trạng thái / giá 1 ca (Owner, Admin)
| Điều kiện | Mã | Thông báo |
|---|---|---|
| Body rỗng | 400 | Dữ liệu cập nhật không hợp lệ |
| Ca không tồn tại / không phải chủ (trừ Admin) | 404 / 403 | Không tìm thấy ca sân / Bạn không có quyền chỉnh sửa ca sân này |
| `status` không phải `0 = Available` hoặc `3 = Maintenance` (enum: 0 Available, 1 Locking, 2 Booked, 3 Maintenance, 4 Reserved) | 400 | Chỉ được chuyển ca sang Available (mở) hoặc Maintenance (khóa / bảo trì) |
| Ca đã kết thúc | 400 | Ca sân đã qua, không thể chỉnh sửa |
| Giá ≤ 0 / > 100.000.000đ | 400 | Giá ca sân phải lớn hơn 0 và không vượt quá 100,000,000đ |
| Ca đang được giữ cho trận / giải còn diễn ra | 400 | Ca sân đang được giữ cho giải đấu / trận đấu. Hãy bỏ giữ khung giờ của giải hoặc phân trận sang ca khác trước khi khóa / mở ca này. |
| Ca đang có khách đặt | 400 | Ca sân này đang có khách đặt. Vui lòng hủy đơn đặt sân của khách (...) để hoàn tiền cho khách trước khi khóa/mở lại ca sân. |

### `DELETE /api/v1/slots/{slotId}` - Xóa 1 ca (Owner, Admin)
| Điều kiện | Mã | Thông báo |
|---|---|---|
| Không tồn tại / không có quyền | 404 / 403 | Không tìm thấy ca sân / Bạn không có quyền xóa ca sân này |
| Ca đã bắt đầu / đã qua | 400 | Ca sân đã bắt đầu hoặc đã qua, không thể xóa |
| Ca có khách đặt | 400 | Ca sân đang có khách đặt, không thể xóa |
| Ca được xếp cho trận đấu | 400 | Ca sân đang được xếp cho trận đấu giải, không thể xóa |

### `PUT /api/v1/facilities/{id}/slots/bulk` & `POST .../slots/bulk-delete` - Thao tác hàng loạt (Owner)
| Điều kiện | Mã | Thông báo |
|---|---|---|
| Body rỗng | 400 | Dữ liệu không hợp lệ |
| `action` không thuộc `LOCK, UNLOCK, SET_PRICE` | 400 | action chỉ nhận: LOCK, UNLOCK, SET_PRICE |
| `SET_PRICE` mà giá trống / ≤ 0 / > 100 triệu | 400 | Vui lòng nhập giá mới lớn hơn 0 và không vượt quá 100,000,000đ |
| Khoảng ngày (luật như sinh ca, nhưng cho phép ngày đã qua nếu `dateTo` chưa qua) | 400 | ... / Khoảng ngày đã qua, không còn ca nào để thao tác |
| Chỉ gửi 1 trong `startTime` / `endTime`, hoặc giờ sai | 400 | Vui lòng truyền đủ cả StartTime và EndTime / Khung giờ không hợp lệ (StartTime phải trước EndTime, trong khoảng 00:00 - 24:00) |
| Thứ ngoài 0-6 | 400 | Thứ chỉ nhận 0 (Chủ nhật) đến 6 (Thứ 7) |
| Cơ sở không tồn tại / không có quyền | 404 / 403 | Không tìm thấy cơ sở thể thao / Bạn không có quyền quản lý ca của cơ sở này |
| Sân con không thuộc cơ sở | 400 | Có sân con không thuộc cơ sở này hoặc đã bị xóa |

- Ca đã có người đặt được **giữ lại**, không bị khóa / xóa; kết quả trả số ca đã xử lý / tổng số ca khớp.

### Lịch của cơ sở
| API | Điều kiện | Mã | Thông báo |
|---|---|---|---|
| `GET /facilities/{id}/slots/range` (Owner, Admin) | `from` > `to` | 400 | Ngày bắt đầu không được sau ngày kết thúc |
| | Quá 31 ngày | 400 | Chỉ xem được tối đa 31 ngày mỗi lần |
| | Không có quyền | 403 | Bạn không có quyền xem lịch của cơ sở này |
| `GET /facilities/{id}/availability` (Công khai) | Ngày đã qua | 400 | Không xem được lịch trống của ngày đã qua |
| Cả hai | Cơ sở không tồn tại | 404 | Không tìm thấy cơ sở thể thao |

---

## 8. Đặt sân

### `POST /api/v1/bookings` - Đặt sân (Đăng nhập)
| Điều kiện | Mã | Thông báo |
|---|---|---|
| Body rỗng | 400 | Dữ liệu đặt sân không hợp lệ |
| Không gửi `courtSlotId` lẫn `courtSlotIds` | 400 | Vui lòng chọn ít nhất 1 ca sân (courtSlotId hoặc courtSlotIds) |
| `numberOfSlots` > 24 | 400 | Số lượng ca liên tiếp tối đa trong 1 lần đặt là 24 ca |
| Ca không tồn tại | 404 | Không tìm thấy ca sân ({id}) |
| Không đủ N ca liên tiếp từ ca đã chọn | 400 | Không đủ {N} ca liên tiếp từ khung giờ {giờ} (chỉ còn {n} ca được tạo trên sân này) |
| Các ca không nối liền nhau | 400 | Các ca từ {giờ} không liên tiếp nhau (bị ngắt quãng giữa {HH:mm} và {HH:mm}) |
| Ca đã qua giờ bắt đầu | 400 | Ca sân ({HH:mm} - {HH:mm} ngày {dd/MM/yyyy}) đã qua giờ bắt đầu, không thể đặt |
| Ca không còn trống (đã đặt, bảo trì, đang giữ) | 400 | Ca sân (...) đã có người đặt hoặc đang bảo trì |
| Giá ca ≤ 0 trong DB | 400 | Giá ca sân trong hệ thống không hợp lệ |
| Sân con / cơ sở không nhận đặt ([1.7](#17-luật-hiển-thị--nhận-đặt-dùng-chung)) | 400 | Sân này hiện đang tạm ngưng nhận đặt (sân con hoặc cơ sở đang bảo trì / ngưng hoạt động) |
| *(Chia tiền)* Có người được mời không tồn tại / bị khóa | 400 | Một hoặc nhiều người chơi được mời góp tiền không tồn tại hoặc tài khoản đang bị khóa |
| Số dư khả dụng không đủ | 400 | Số dư không đủ để thanh toán {n} ca sân (Cần {x}đ, số dư hiện tại {y}đ) / *(chia tiền)* Số dư không đủ để trả phần của bạn ({x}đ, số dư hiện tại {y}đ) |

- Nhiều người đặt cùng 1 ca cùng lúc: ca bị khóa dòng, chỉ 1 người đặt được.
- Giá do server tính từ giá ca trong DB; `totalAmount` client gửi bị bỏ qua.
- Tiền bị chuyển từ `balance` sang `frozenBalance` (giữ hộ) ngay khi đặt; tới khi hết giờ ca mới chuyển cho chủ sân ([22](#22-luật-tự-động-chạy-nền-không-gọi-qua-api)).
- **Chia tiền** (`isSplitPayment = true` + `participantIds`): mỗi người phần bằng nhau (làm tròn xuống), phần lẻ người đặt trả. Đơn ở `PENDING`, ca bị giữ; mọi người phải trả đủ trong **30 phút** (`paymentDeadline`), nếu không đơn tự hủy và hoàn 100%.

### `POST /api/v1/bookings/{bookingId}/join` - Bạn được mời trả phần của mình (Đăng nhập)
| Điều kiện | Mã | Thông báo |
|---|---|---|
| Đơn không tồn tại | 404 | Không tìm thấy đơn đặt sân |
| Đơn đã hủy | 400 | Đơn đặt sân này đã bị hủy, không thể góp tiền |
| Đơn không còn chờ góp tiền | 400 | Đơn đặt sân đã được xác nhận, không cần góp thêm |
| Quá hạn góp tiền | 400 | Đã quá hạn góp tiền, đơn sẽ tự hủy |
| Người gọi không có phần cần trả / đã trả rồi | 400 | Không tìm thấy yêu cầu góp tiền hoặc bạn đã trả rồi |
| Không đủ tiền | 400 | Số dư ví không đủ (cần {x}đ, hiện có {y}đ) |

### `POST /api/v1/bookings/{bookingId}/pay-remaining` - Người đặt trả thay phần còn thiếu (Đăng nhập)
| Điều kiện | Mã | Thông báo |
|---|---|---|
| Đơn không tồn tại | 404 | Không tìm thấy đơn đặt sân |
| Không phải người đặt | 403 | Chỉ người tạo đơn mới được trả thay |
| Đơn không ở `PENDING` | 400 | Đơn không ở trạng thái chờ góp tiền |
| Không đủ tiền | 400 | Số dư ví không đủ (...) |

### `POST /api/v1/bookings/{bookingId}/participants` - Mời thêm người góp tiền (Đăng nhập)
| Điều kiện | Mã | Thông báo |
|---|---|---|
| Danh sách rỗng | 400 | Vui lòng chọn ít nhất 1 người bạn để mời vào đơn đặt sân |
| Đơn không tồn tại / không phải người đặt | 404 / 403 | Không tìm thấy đơn đặt sân / Chỉ người tạo đơn (Host) mới có quyền mời thêm bạn bè |
| Đơn không ở `PENDING` / quá hạn | 400 | Chỉ mời thêm người góp tiền khi đơn chia tiền đang chờ góp / Đã quá hạn góp tiền |
| Đã có người góp tiền | 400 | Không thể chia lại tiền vì đã có thành viên góp tiền |
| Mọi người được chọn đã có trong đơn | 400 | Tất cả người chơi được chọn đều đã có trong danh sách tham gia |
| Có tài khoản không tồn tại / bị khóa | 400 | Một hoặc nhiều tài khoản được mời không tồn tại hoặc đã bị khóa |

### Xem đơn & vé (Đăng nhập)
| API | Điều kiện | Mã | Thông báo |
|---|---|---|---|
| `GET /my-bookings?status=` | `status` sai | 400 | Trạng thái không hợp lệ. Hỗ trợ: PENDING, PAID, CHECKED_IN, CANCELLED |
| `GET /{bookingId}` | Không tồn tại | 404 | Không tìm thấy đơn đặt sân |
| | Không phải người đặt, người tham gia hay chủ cơ sở (Admin xem được) | 403 | Bạn không có quyền xem đơn đặt sân này |
| `GET /{bookingId}/qr-ticket` | Không tồn tại | 404 | Không tìm thấy đơn đặt sân |
| | Đơn đã hủy | 400 | Đơn đặt sân đã bị hủy, không thể lấy vé QR |
| | Đơn chia tiền chưa đủ | 400 | Đơn chia tiền chưa góp đủ, vé QR sẽ có khi mọi người trả đủ |
| | Người gọi không có trong đơn | 403 | Bạn không có tên trong danh sách tham gia đơn đặt sân này |

### `POST /api/v1/bookings/{bookingId}/cancel` - Người đặt hủy đơn (Đăng nhập)
| Điều kiện | Mã | Thông báo |
|---|---|---|
| Không tồn tại | 404 | Không tìm thấy đơn đặt sân |
| Không phải người đặt | 403 | Chỉ người tạo đơn (Host) mới có quyền hủy đặt sân |
| Đã hủy | 400 | Đơn đặt sân này đã được hủy trước đó |
| Đã check-in | 400 | Đơn đặt sân đã check-in, không thể hủy |
| Đơn đang dùng cho kèo LFG còn hoạt động | 400 | Đơn đặt sân đang dùng cho kèo LFG. Vui lòng hủy kèo (POST /api/v1/lfgs/{id}/cancel) để hoàn tiền cho người tham gia. |

**Chính sách hoàn tiền**
- Hủy **trước giờ chơi ≥ 24 tiếng** → hoàn **100%**. Hủy **dưới 24 tiếng** → **không hoàn**, tiền chuyển cho chủ sân.
- Đơn chia tiền chưa đủ người trả (`PENDING`) → luôn hoàn 100%.
- Tiền hoàn chia lại cho từng người đã góp theo tỷ lệ góp.
- Lý do hủy: `reasonCode` từ `GET /api/v1/bookings/cancellation-reasons` (5 lý do có sẵn + "Khác (Tự nhập lý do)") hoặc `reason` tự nhập.

### API của chủ sân với đơn đặt (Owner)
| API | Điều kiện | Mã | Thông báo |
|---|---|---|---|
| `GET /owner` | Cơ sở lọc không tồn tại / không phải của mình | 404 / 403 | Không tìm thấy cơ sở thể thao / Bạn không có quyền xem đơn đặt sân của cơ sở này |
| | `status` sai | 400 | Trạng thái lọc không hợp lệ (PENDING, PAID, CHECKED_IN, CANCELLED) |
| `POST /owner/walk-in` (đặt hộ khách vãng lai) | Body rỗng | 400 | Dữ liệu đặt sân vãng lai không hợp lệ |
| | Ca không tồn tại / không thuộc cơ sở của mình | 404 / 403 | Không tìm thấy ca sân ({id}) / Bạn chỉ có quyền tạo đơn đặt sân vãng lai (Walk-in) trên các sân thuộc cơ sở của mình |
| | Ca không trống / sân không nhận đặt | 400 | Ca sân (...) đã có người đặt hoặc đang bảo trì / Sân này hiện đang tạm ngưng nhận đặt (...) |
| | `customerAccountId` không tồn tại | 404 | Không tìm thấy tài khoản khách hàng được chỉ định |
| `POST /owner/{id}/cancel` | Không tồn tại / không phải cơ sở của mình / đã hủy | 404 / 403 / 400 | Không tìm thấy đơn đặt sân / Bạn không có quyền hủy đơn đặt sân của cơ sở khác / Đơn đặt sân này đã được hủy trước đó |
| `POST /owner/{id}/check-in` (điểm danh thủ công) | Không tồn tại / không phải cơ sở của mình | 404 / 403 | Không tìm thấy đơn đặt sân / Bạn không có quyền điểm danh đơn đặt sân của cơ sở khác |
| | Đơn đã hủy / chia tiền chưa đủ | 400 | Đơn đặt sân đã bị hủy, không thể điểm danh / Đơn chia tiền chưa góp đủ, chưa thể check-in |
| | Ngoài khung giờ (giống quét QR: từ 1 tiếng trước giờ chơi tới khi hết ca) | 400 | Chưa tới giờ check-in. Chỉ được check-in từ {HH:mm dd/MM/yyyy} (trước giờ chơi 60 phút). / Ca chơi đã kết thúc, không thể check-in. |
| | `participantUserId` không có trong đơn | 404 | Người chơi này không nằm trong danh sách tham gia đơn đặt sân |

- Chủ sân hủy đơn → **luôn hoàn 100%** cho khách (bất kể còn bao lâu tới giờ chơi). Đơn của kèo LFG thì hủy luôn kèo và hoàn cho người tham gia.
- Đơn walk-in thu tiền tại quầy (không qua ví, ghi nhận luôn là đã trả), nên khi hủy không hoàn tiền qua ví. Khách chưa có tài khoản thì đơn đứng tên chủ sân.

### API của Admin với đơn đặt (Admin)
| API | Điều kiện | Mã | Thông báo |
|---|---|---|---|
| `GET /admin` | `status` sai | 400 | Trạng thái lọc không hợp lệ (PENDING, PAID, CHECKED_IN, CANCELLED) |
| `GET /admin/{id}` | Không tồn tại | 404 | Không tìm thấy đơn đặt sân |
| `POST /admin/{id}/cancel` | `refundPercentage` ngoài 0-100 | 400 | Tỷ lệ hoàn tiền (RefundPercentage) phải nằm trong khoảng từ 0 đến 100 |
| | Không tồn tại / đã hủy | 404 / 400 | Không tìm thấy đơn đặt sân / Đơn đặt sân này đã được hủy trước đó |

- Admin hủy: hoàn theo tỷ lệ tự chọn; nếu tiền đã về ví chủ sân thì trừ lại ví chủ sân để hoàn.

---

## 9. Check-in & Fair Play

### `POST /api/v1/checkin/scan?facilityId=&qrCode=` - Quét QR tại sân (Owner)
Nhận cả 3 loại vé: đặt sân, kèo LFG, giải đấu.

| Điều kiện | Mã | Thông báo |
|---|---|---|
| `qrCode` trống | 400 | Mã QR không được để trống. |
| Người quét không phải chủ của `facilityId` | 403 | Bạn không phải chủ của cơ sở này nên không thể check-in tại đây. |
| **Vé đặt sân:** đơn đã hủy | 400 | Đơn đặt sân này đã bị hủy, không thể check-in! |
| Đơn chia tiền chưa góp đủ | 400 | Đơn chia tiền chưa góp đủ, chưa thể check-in! |
| Sân của vé thuộc cơ sở khác | 400 | Vé đặt sân này không thuộc cụm sân hiện tại! |
| Vé đã check-in | 400 | Vé cá nhân này đã được điểm danh! |
| Quét sớm hơn 1 tiếng trước giờ chơi | 400 | Chưa tới giờ check-in. Chỉ được check-in từ {HH:mm dd/MM/yyyy} (trước giờ chơi 60 phút). |
| Quét sau khi hết ca | 400 | Ca chơi đã kết thúc, không thể check-in. |
| **Vé kèo LFG:** người chơi không còn trong kèo (rời / bị loại) hoặc kèo đã hủy | 400 | Vé LFG không còn hiệu lực (kèo đã hủy hoặc người chơi đã rời kèo)! |
| Kèo ở cơ sở khác | 400 | Vé LFG này không thuộc cụm sân hiện tại! |
| Vé đã check-in / sai giờ | 400 | (như vé đặt sân) |
| **Vé giải đấu:** giải ở cơ sở khác | 400 | Vé giải đấu này không thuộc cụm sân hiện tại! |
| Vé đã check-in | 400 | Vé cá nhân này đã được điểm danh! |
| Mã QR không khớp vé nào | 404 | Không tìm thấy mã QR hợp lệ. |

- Check-in vé kèo LFG = lúc tiền tạm giữ của người đó được chuyển cho chủ kèo.
- Vé giải đấu không bị giới hạn khung giờ.

### `POST /api/v1/checkin/fair-play` - Chấm điểm Fair Play (Đăng nhập)
| Điều kiện | Mã | Thông báo |
|---|---|---|
| `score` ngoài 1-5 | 400 | Điểm đánh giá phải từ 1 đến 5. |
| Tự chấm bản thân | 400 | Không thể tự đánh giá bản thân. |
| Đã chấm người này trong cùng trận (`contextId`) | 409 | Bạn đã đánh giá người chơi này trong trận này rồi. |
| Hai người không cùng check-in trong trận đó (`contextId` = id kèo LFG hoặc id đơn đặt sân) | 403 | Chỉ những người cùng Check-in tại sân mới được đánh giá thái độ nhau! |

- Điểm Fair Play = trung bình số sao × 20 (chưa có đánh giá = 100), cộng / trừ các lần Admin điều chỉnh, kết quả luôn giới hạn trong 0-100 (làm tròn 2 chữ số). Đánh giá bị Admin ẩn không được tính.

---

## 10. Đánh giá cơ sở

### `POST /api/v1/facility-reviews` (và `POST /api/v1/checkin/facility`) - Đánh giá sân (Đăng nhập)
Mỗi **lượt chơi** được đánh giá 1 lần (giống Shopee đánh giá theo đơn). Body truyền đúng 1 trong 3:
`bookingId` (chủ đơn / người góp tiền đơn đặt sân, gồm cả chủ kèo LFG), `lfgCardId` (người nhận suất kèo), `tournamentId` (người thi đấu giải).
Cơ sở và sân con lấy từ lượt chơi; đánh giá hiển thị kèm `courtName`, `playedAt` (giải: `tournamentName`).

| Điều kiện | Mã | Thông báo |
|---|---|---|
| Không truyền / truyền nhiều hơn 1 lượt chơi | 400 | Vui lòng chọn đúng 1 lượt chơi cần đánh giá (bookingId, lfgCardId hoặc tournamentId). |
| Số sao ngoài 1-5 | 400 | Số sao phải từ 1 đến 5. |
| Nội dung > 1000 ký tự | 400 | Nội dung đánh giá tối đa 1000 ký tự. |
| Lượt chơi không tồn tại | 404 | Không tìm thấy đơn đặt sân. / Không tìm thấy kèo. / Không tìm thấy giải đấu. |
| Cơ sở không tồn tại | 404 | Không tìm thấy cơ sở thể thao. |
| Là chủ cơ sở đó | 403 | Bạn không thể tự đánh giá cơ sở của mình. |
| Đã đánh giá lượt chơi này | 409 | Bạn đã đánh giá lượt chơi này rồi. |
| Đã xóa đánh giá của lượt chơi này | 400 | Bạn đã xóa đánh giá của lượt chơi này nên không thể đánh giá lại. |
| Chưa check-in ở lượt chơi này | 403 | Bạn cần check-in chơi lượt này trước khi đánh giá. |
| Đã check-in nhưng chưa check-out (chủ sân kết thúc ca / tự động khi hết giờ / hết trận giải) | 403 | Bạn chỉ được đánh giá sau khi đã check-out (kết thúc lượt chơi). |

- `GET /api/v1/facility-reviews/eligibility?bookingId=|lfgCardId=|tournamentId=` trả `canReview` + `reason` theo đúng các điều kiện trên (không báo lỗi).

### Sửa / xóa đánh giá (Đăng nhập)
| API | Điều kiện | Mã | Thông báo |
|---|---|---|---|
| `PUT /{reviewId}` | Không gửi cả số sao lẫn nội dung | 400 | Vui lòng nhập số sao hoặc nội dung cần sửa. |
| | Số sao / độ dài sai | 400 | (như khi tạo) |
| | Không phải đánh giá của mình | 403 | Bạn chỉ có thể sửa đánh giá của chính mình. |
| | Đã sửa 1 lần (chỉ được sửa 1 lần; gửi lại y nguyên không tính) | 400 | Bạn đã sửa đánh giá này 1 lần, không thể sửa thêm. |
| | Quá 48 giờ từ lúc đánh giá | 400 | Chỉ được sửa đánh giá trong 48 giờ kể từ lúc đánh giá. |
| `DELETE /{reviewId}` | Không phải của mình (Admin được xóa) | 403 | Bạn chỉ có thể xóa đánh giá của chính mình. |
| Cả hai, `GET /{reviewId}` | Không tồn tại | 404 | Không tìm thấy đánh giá. |

### Chủ sân phản hồi đánh giá (Owner)
| API | Điều kiện | Mã | Thông báo |
|---|---|---|---|
| Tất cả | Đánh giá không tồn tại / không thuộc cơ sở của mình | 404 / 403 | Không tìm thấy đánh giá. / Bạn chỉ có thể phản hồi đánh giá thuộc cơ sở của mình. |
| `POST .../reply` | Đã phản hồi rồi | 409 | Bạn đã phản hồi đánh giá này. Vui lòng dùng chức năng sửa phản hồi. |
| `POST`, `PUT .../reply` | Nội dung trống / > 1000 ký tự | 400 | Vui lòng nhập nội dung phản hồi. / Nội dung phản hồi tối đa 1000 ký tự. |
| `PUT`, `DELETE .../reply` | Chưa có phản hồi | 404 | Đánh giá này chưa có phản hồi để sửa. / Đánh giá này chưa có phản hồi để xóa. |
| `GET /owner/facility-reviews`, `/statistics` | `rating` ngoài 1-5 | 400 | Số sao lọc phải từ 1 đến 5. |
| | Lọc theo cơ sở không phải của mình | 404 / 403 | Không tìm thấy cơ sở thể thao. / Bạn không có quyền quản lý cơ sở này. |

---

## 11. Ghép kèo (LFG)

### `POST /api/v1/lfgs` - Tạo kèo (Đăng nhập)
Hệ thống tự đặt sân cho chủ kèo (gọi luồng đặt sân ở [mục 8](#post-apiv1bookings---đặt-sân-đăng-nhập)), nên mọi lỗi của đặt sân cũng có thể trả về ở đây.

| Điều kiện | Mã | Thông báo |
|---|---|---|
| Thiếu `courtSlotId` | 400 | Vui lòng chọn ca sân. |
| `skillLevelTag` > 100 / `description` > 1000 ký tự | 400 | Trình độ tối đa 100 ký tự. / Mô tả tối đa 1000 ký tự. |
| Tự thêm mình vào `friendIds` | 400 | Không thể tự thêm chính mình vào danh sách bạn bè đi cùng. |
| Mang theo quá 20 người | 400 | Chỉ được mang theo tối đa 20 người. |
| `friendPayMode` không phải `SELF` / `PAYER` | 400 | friendPayMode chỉ nhận: SELF (mỗi người tự trả) hoặc PAYER (chủ kèo trả hộ). |
| *(Kèo đối kháng)* `sideSize` ngoài 1-15 | 400 | Số người mỗi bên phải từ 1 đến 15. |
| Phe chủ kèo vượt `sideSize` | 400 | Phe của bạn tối đa {n} người (gồm bạn), nhưng bạn mang theo {m} người. |
| `slotsNeeded` không khớp số người còn thiếu của kèo `NvN` | 400 | Kèo {n}v{n} có {2n} người: bạn và {m} người đi cùng, cần tìm thêm đúng {k} người (hoặc bỏ trống slotsNeeded). |
| Không cần tìm ai và không mang ai | 400 | Số người cần tìm phải từ 1 đến 30. |
| Tổng người tham gia (không tính chủ kèo) > 30 | 400 | Tổng số người tham gia (không tính chủ kèo) tối đa 30. |
| Bạn đi cùng không tồn tại / bị khóa / không đủ điều kiện nhận suất | 400 | Có tài khoản bạn bè không tồn tại. / Tài khoản {tên} đang bị khóa, không thể đi cùng. / {tên} không thể vào kèo: {lý do} |
| Ca không tồn tại | 404 | Không tìm thấy ca sân. |
| Tạo kèo chưa tới 2 ngày trước giờ chơi | 400 | Kèo phải được tạo trước giờ chơi ít nhất 2 ngày để kịp gom người. |
| `pricePerPerson` âm | 400 | Giá mỗi người không được âm. |
| Tổng tiền thu từ người tham gia > tiền sân | 400 | Tổng tiền thu từ người tham gia ({x}đ) không được vượt quá tiền sân ({y}đ). |

- Bỏ trống `pricePerPerson` = chia đều tiền sân cho (số người cần + chủ kèo).
- Bạn đi cùng: `SELF` → mỗi người nhận lời mời, có **24 giờ** để xác nhận và trả phần mình (quá hạn tự nhả suất); `PAYER` → chủ kèo trả hộ luôn.

### `PUT /api/v1/lfgs/{cardId}` - Sửa kèo (chủ kèo)
| Điều kiện | Mã | Thông báo |
|---|---|---|
| Không tồn tại / không phải chủ kèo | 404 / 403 | Không tìm thấy kèo. / Chỉ chủ kèo mới có quyền sửa kèo. |
| Kèo đã hủy / đã tới giờ chơi | 400 | Kèo đã bị hủy. / Kèo đã tới giờ chơi, không thể sửa. |
| Không gửi trường nào | 400 | Vui lòng nhập thông tin cần sửa. |
| `totalSlots` ngoài 1-30 | 400 | Số người cần tìm phải từ 1 đến 30. |
| Kèo đối kháng mà đổi tổng suất | 400 | Kèo đối kháng {n}v{n} có số người cố định, không thể đổi tổng số suất. |
| Giảm tổng suất thấp hơn số người đã vào / được giữ chỗ | 400 | Kèo đã có {n} người tham gia / được giữ chỗ, không thể giảm xuống {m}. |
| Tổng tiền thu vượt tiền sân | 400 | Tổng tiền thu từ người tham gia sẽ vượt quá tiền sân. |

### `POST /api/v1/lfgs/{cardId}/cancel` - Chủ kèo hủy kèo
| Điều kiện | Mã | Thông báo |
|---|---|---|
| Không tồn tại / không phải chủ kèo / đã hủy | 404 / 403 / 400 | Không tìm thấy kèo. / Chỉ chủ kèo mới có quyền hủy kèo. / Kèo đã bị hủy trước đó. |
| Đã tới giờ chơi hoặc đơn sân đã check-in | 400 | Kèo đã tới giờ chơi hoặc đã check-in, không thể hủy. |
| Đã có người chơi check-in | 400 | Đã có người chơi check-in, không thể hủy kèo. |
| Hủy đơn sân bị lỗi | (mã của đơn) | Không thể hủy đặt sân của kèo: {lý do} |
| Tiền đã chuyển cho chủ kèo mà ví chủ kèo không đủ để hoàn | 400 | Tiền đã được chuyển cho chủ kèo và ví chủ kèo không đủ số dư để hoàn lại lúc này. |

- Người tham gia luôn được hoàn 100%. Tiền sân của chủ kèo hoàn theo chính sách hủy đơn ([mục 8](#post-apiv1bookingsbookingidcancel---người-đặt-hủy-đơn-đăng-nhập)).

### Nhận suất / tham gia kèo (Đăng nhập)
| Điều kiện | Mã | Thông báo |
|---|---|---|
| Kéo theo quá 20 người | 400 | Chỉ được kéo theo tối đa 20 người. |
| `friendPayMode` sai | 400 | friendPayMode chỉ nhận: SELF (mỗi người tự trả) hoặc PAYER (bạn trả hộ). |
| *(Kèo đối kháng)* `side` không phải `A` / `B` | 400 | side chỉ nhận A (cùng phe chủ kèo) hoặc B (đối thủ). |
| Kèo không tồn tại | 404 | Không tìm thấy kèo. |
| Là chủ kèo / kéo theo chủ kèo | 400 | Bạn là chủ kèo, không thể tự nhận suất. / Chủ kèo đã có trong kèo, không thể kéo theo. |
| Kèo đã hủy / đã đủ người | 400 | Kèo đã bị hủy. / Kèo đã đủ người. |
| Không đủ suất cho cả nhóm | 400 | Kèo chỉ còn {n} suất, không đủ cho nhóm {m} người. |
| Đơn sân của kèo đã hủy / đã tới giờ chơi | 400 | Đặt sân của kèo đã bị hủy. / Kèo đã tới giờ chơi, không thể tham gia. |
| Tài khoản bị khóa | 403 | Tài khoản của bạn đang bị khóa. |
| Bị Admin cấm nhận suất | 403 | Bạn đang bị cấm nhận suất ghép kèo{đến ngày}. Lý do: {lý do} |
| Điểm Fair Play thấp hơn mức tối thiểu (mặc định 50, Admin chỉnh được) | 403 | Điểm Fair Play của bạn ({x}) thấp hơn mức tối thiểu {y} để nhận suất ghép kèo. |
| Bạn kéo theo không đủ điều kiện | 400 | (như khi tạo kèo) |
| Phe đã chọn không đủ chỗ | 400 | Phe {A/B} chỉ còn {n} chỗ, không đủ cho nhóm {m} người. Phe {B/A} còn {k} chỗ. |
| Người trong nhóm đã vào kèo | 409 | {Bạn/tên} đã tham gia kèo này. |
| Đang chờ duyệt | 409 | Bạn đã gửi yêu cầu tham gia, vui lòng chờ chủ kèo duyệt. / {tên} đang chờ duyệt vào kèo này. |
| Đang được mời / giữ chỗ | 409 | Bạn đang được mời vào kèo này, hãy xác nhận lời mời. / {tên} đang được giữ chỗ trong kèo này. |
| Người trong nhóm từng bị chủ kèo loại | 403 | Bạn đã bị chủ kèo loại khỏi kèo này. / {tên} đã bị chủ kèo loại khỏi kèo này. |
| Không đủ tiền | 400 | Số dư ví không đủ (cần {x}đ, hiện có {y}đ). |

- Kèo `requireApproval = true`: vào trạng thái chờ duyệt, **chưa** trừ tiền. Kèo không cần duyệt: vào luôn và tạm giữ tiền.
- Tiền tạm giữ chỉ chuyển cho chủ kèo khi check-in hoặc sau giờ chơi ([22](#22-luật-tự-động-chạy-nền-không-gọi-qua-api)).

### Chủ kèo duyệt / từ chối / loại người
| API | Điều kiện | Mã | Thông báo |
|---|---|---|---|
| `POST .../participants/{userId}/approve` | Không phải chủ kèo | 403 | Chỉ chủ kèo mới có quyền duyệt. |
| | Kèo đã hủy / đủ người / tới giờ chơi | 400 | Kèo đã bị hủy. / Kèo đã đủ người. / Kèo đã tới giờ chơi. |
| | Người này không có yêu cầu đang chờ | 404 | Không có yêu cầu tham gia đang chờ duyệt của người này. |
| | Người này đi theo nhóm người khác | 400 | Người này đi cùng nhóm, hãy duyệt người đã gửi yêu cầu cho cả nhóm. |
| | Hết suất / phe hết chỗ | 400 | Kèo chỉ còn {n} suất, ... / Phe {X} chỉ còn {n} chỗ, ... |
| | Người xin vào không đủ tiền | 400 | Không thể duyệt vì người chơi không đủ tiền. {chi tiết} |
| `POST .../reject` | Không phải chủ kèo / không có yêu cầu chờ / đi theo nhóm | 403 / 404 / 400 | Chỉ chủ kèo mới có quyền từ chối. / ... / Người này đi cùng nhóm, hãy từ chối người đã gửi yêu cầu cho cả nhóm. |
| `DELETE .../participants/{userId}` (chủ kèo loại) | Không phải chủ kèo / kèo đã hủy | 403 / 400 | Chỉ chủ kèo mới có quyền loại người chơi. / Kèo đã bị hủy. |
| | Người này không có trong kèo | 404 | Người này không có trong kèo. Với yêu cầu đang chờ, hãy dùng chức năng từ chối. |
| | Đã check-in / đã tới giờ chơi | 400 | Người chơi đã check-in, không thể loại. / Kèo đã tới giờ chơi, không thể loại người chơi. |
| `DELETE .../group/{friendId}` (bỏ người mình kéo theo) | Người này không có trong nhóm | 404 | Người này không có trong nhóm của bạn ở kèo này. |
| | Không phải người mình mời | 403 | Bạn chỉ được bỏ những người do chính bạn mời đi cùng. |
| | Đã check-in / đã tới giờ chơi | 400 | Người chơi đã check-in, không thể loại. / Kèo đã tới giờ chơi, không thể loại người chơi. |
| | Trong vòng 2 tiếng trước giờ chơi | 400 | Không thể bỏ bớt người trong vòng 2 tiếng trước giờ chơi. |

### Người được mời đi cùng
| API | Điều kiện | Mã | Thông báo |
|---|---|---|---|
| `POST .../invitation/accept` | Kèo không tồn tại / đã hủy | 404 / 400 | Không tìm thấy kèo. / Kèo đã bị hủy. |
| | Không có lời mời đang chờ | 404 | Bạn không có lời mời đang chờ xác nhận trong kèo này. |
| | Quá 24 giờ | 400 | Lời mời đã quá hạn xác nhận. |
| | Tài khoản bị khóa / không đủ tiền | 403 / 400 | Tài khoản của bạn đang bị khóa. / Số dư ví không đủ (...) |
| `POST .../invitation/decline` | Không có lời mời đang chờ | 404 | Bạn không có lời mời đang chờ xác nhận trong kèo này. |

### `POST /api/v1/lfgs/{cardId}/leave` - Rời kèo
| Điều kiện | Mã | Thông báo |
|---|---|---|
| Là chủ kèo | 400 | Chủ kèo không thể rời kèo. Hãy hủy kèo nếu không chơi nữa. |
| Không tham gia kèo | 404 | Bạn không tham gia kèo này. |
| Đã check-in | 400 | Bạn đã check-in, không thể rời kèo. |
| Trong vòng 2 tiếng trước giờ chơi | 400 | Không thể rời kèo trong vòng 2 tiếng trước giờ chơi. |

- Rời kèo hợp lệ: hoàn lại phần tiền đã tạm giữ về ví người đó.
- Đang chờ chủ kèo duyệt mà rời (rút yêu cầu): chưa bị trừ tiền nên không có gì để hoàn; cả nhóm đi cùng rút theo.
- Người được trả hộ tự rời: phần tiền đó hoàn về người đã trả hộ. Người trả hộ rời: những người được trả hộ cũng rời theo.

### Vé & danh sách kèo
| API | Điều kiện | Mã | Thông báo |
|---|---|---|---|
| `GET /lfgs/{cardId}/qr-ticket` | Kèo không tồn tại / đã hủy | 404 / 400 | Không tìm thấy kèo. / Kèo đã bị hủy. |
| | Là chủ kèo | 400 | Chủ kèo dùng vé của đơn đặt sân: GET /api/v1/bookings/{bookingId}/qr-ticket |
| | Đang được mời chưa xác nhận | 403 | Bạn cần xác nhận lời mời và trả phần của mình trước khi nhận vé. |
| | Chưa được vào kèo | 403 | Bạn chưa được vào kèo này nên chưa có vé. |
| `GET /lfgs` (tìm kèo) | Thiếu 1 trong `lat`/`lng` / tọa độ sai | 400 | Vui lòng truyền đủ cả lat và lng. / Tọa độ không hợp lệ. |
| | Bán kính không có vị trí / ngoài (0, 100] km | 400 | Lọc theo bán kính cần truyền vị trí lat/lng. / Bán kính phải lớn hơn 0 và không quá 100 km. |
| | Giá âm | 400 | Giá không được âm. |
| | `minRemainingSlots` ngoài 1-30 / `sideSize` ngoài 1-15 | 400 | Số suất tối thiểu phải từ 1 đến 30. / Số người mỗi bên phải từ 1 đến 15. |
| | `fromTime` > `toTime` | 400 | Thời gian bắt đầu không được lớn hơn thời gian kết thúc. |
| | `sortBy` sai / `nearest` không có vị trí | 400 | sortBy chỉ nhận: soonest, nearest, price_asc, newest. / Sắp xếp theo khoảng cách cần truyền vị trí lat/lng. |
| `GET /lfgs/my-cards?status=` | `status` sai | 400 | status chỉ nhận: OPEN (hoặc PENDING), FILLED, CANCELLED. |
| `GET /lfgs/joined?status=` | `status` sai | 400 | status chỉ nhận: PENDING, ACCEPTED, INVITED, DECLINED, REJECTED, LEFT, REMOVED, CANCELLED. |
| `GET /lfgs/{cardId}` | Không tồn tại | 404 | Không tìm thấy kèo. |

---

## 12. Đội

### `POST /api/v1/teams` - Tạo đội (Đăng nhập)
| Điều kiện | Mã | Thông báo |
|---|---|---|
| Tên trống | 400 | Tên đội không được để trống. |
| Tên > 100 / mô tả > 1000 ký tự | 400 | Tên đội tối đa 100 ký tự. / Mô tả tối đa 1000 ký tự. |
| Người tạo không tồn tại | 404 | Người dùng không tồn tại. |
| Số người được mời + đội trưởng > 20 | 400 | Đội chỉ được tối đa 20 thành viên (bao gồm đội trưởng). |

- Người tạo là đội trưởng. Người trong `memberAccountIds` / `memberPhones` **nhận lời mời** (không bị thêm thẳng); tài khoản không tồn tại, bị khóa hoặc là chính đội trưởng bị bỏ qua.

### Quản lý đội (đội trưởng)
| API | Điều kiện | Mã | Thông báo |
|---|---|---|---|
| Tất cả | Đội không tồn tại | 404 | Đội không tồn tại. |
| `PUT /{id}` | Không phải đội trưởng | 403 | Chỉ đội trưởng mới có quyền sửa thông tin đội. |
| | Đội bị Admin khóa | 403 | Đội đang bị Quản trị viên khóa (lý do: ...). Không thể sửa thông tin đội. |
| | Không gửi trường nào / tên rỗng | 400 | Vui lòng nhập thông tin cần sửa. / Tên đội không được để trống. |
| | Tên > 100 / mô tả > 1000 ký tự | 400 | Tên đội tối đa 100 ký tự. / Mô tả tối đa 1000 ký tự. |
| `POST /{id}/logo` | Luật upload ảnh; không phải đội trưởng; đội bị khóa | 400 / 403 | Logo không được vượt quá 5MB. / Chỉ đội trưởng mới có quyền đổi logo đội. / Đội đang bị Quản trị viên khóa ... Không thể đổi logo. |
| `DELETE /{id}` (giải tán) | Không phải đội trưởng | 403 | Chỉ đội trưởng mới có quyền giải tán đội. |
| | Đội đang thi đấu giải chưa kết thúc | 400 | Đội đang tham gia giải đấu chưa kết thúc, không thể giải tán. Vui lòng hủy đăng ký giải trước. |
| `PUT /{id}/captain` | Thiếu `newCaptainId` | 400 | Vui lòng chọn thành viên nhận quyền đội trưởng. |
| | Không phải đội trưởng / chuyển cho chính mình | 403 / 400 | Chỉ đội trưởng mới có quyền chuyển giao quyền đội trưởng. / Bạn đang là đội trưởng của đội này. |
| | Người nhận không phải thành viên / bị khóa | 400 | Người nhận phải là thành viên hiện tại của đội. / Tài khoản nhận quyền đội trưởng đã bị khóa hoặc không tồn tại. |
| `DELETE /{id}/members/{accountId}` | Không phải đội trưởng / xóa đội trưởng | 403 / 400 | Chỉ đội trưởng mới có quyền xóa thành viên khỏi đội. / Không thể xóa đội trưởng khỏi đội. |
| | Không phải thành viên | 404 | Thành viên không tồn tại trong đội này. |
| | Đội đang thi đấu giải chưa kết thúc | 400 | Đội đang tham gia giải đấu chưa kết thúc, không thể xóa thành viên lúc này. |
| `POST /{id}/leave` (thành viên) | Là đội trưởng | 400 | Đội trưởng không thể rời đội. Hãy chuyển quyền đội trưởng (PUT /teams/{id}/captain) hoặc giải tán đội. |
| | Không phải thành viên | 404 | Bạn không phải là thành viên của đội này. |
| | Đội đang thi đấu giải chưa kết thúc | 400 | Đội đang tham gia giải đấu chưa kết thúc, bạn chưa thể rời đội lúc này. |

### Lời mời vào đội
| API | Điều kiện | Mã | Thông báo |
|---|---|---|---|
| `POST /{id}/invitations` | Không phải đội trưởng / đội bị khóa | 403 | Chỉ đội trưởng mới có quyền mời thành viên. / Đội đang bị Quản trị viên khóa ... Không thể mời thành viên. |
| | Không gửi `accountId` lẫn `phone` | 400 | Vui lòng cung cấp AccountId hoặc Phone. |
| | Không tìm thấy tài khoản | 404 | Không tìm thấy tài khoản. / Không tìm thấy tài khoản với số điện thoại '{sđt}'. |
| | Tài khoản bị khóa | 400 | Tài khoản này đang bị khóa, không thể thêm vào đội. |
| | Mời chính mình / đã là thành viên | 400 | Bạn không thể tự mời chính mình. / Người dùng này đã là thành viên của đội. |
| | Đang có lời mời chờ phản hồi | 409 | Người dùng này đang có lời mời chờ phản hồi từ đội. |
| | Đội đủ 20 người | 400 | Đội đã đủ tối đa 20 thành viên. |
| | Lời nhắn > 500 ký tự | 400 | Lời nhắn tối đa 500 ký tự. |
| `POST /invitations/{id}/accept`, `/decline` | Lời mời không tồn tại / đội đã giải tán | 404 | Không tìm thấy lời mời hoặc đội đã giải tán. |
| | Lời mời không phải của mình | 403 | Lời mời này không dành cho bạn. |
| | Đã xử lý / hết hạn (7 ngày) | 400 | Lời mời này đã được xử lý trước đó. / Lời mời đã hết hạn. |
| `.../accept` | Đội bị khóa / tài khoản bị khóa | 403 | Đội đang bị Quản trị viên khóa ... Chưa thể tham gia đội lúc này. / Tài khoản của bạn đang bị khóa. |
| | Đội đủ 20 người | 400 | Đội đã đủ tối đa 20 thành viên. |
| `DELETE /invitations/{id}` (hủy lời mời) | Không tồn tại / không phải đội trưởng / không còn chờ | 404 / 403 / 400 | Không tìm thấy lời mời. / Chỉ đội trưởng mới có quyền hủy lời mời. / Chỉ hủy được lời mời đang chờ phản hồi. |
| `GET /{id}/invitations`, `GET /invitations/me` | `status` sai | 400 | status chỉ nhận: ALL, PENDING, ACCEPTED, DECLINED, CANCELLED, EXPIRED. |
| `GET /{id}/invitations` | Không phải đội trưởng | 403 | Chỉ đội trưởng mới xem được danh sách lời mời của đội. |

### Xem đội (Công khai)
- `GET /{id}`, `GET /{id}/members`, `GET /{id}/tournaments`: đội không tồn tại → 404 `Đội không tồn tại.`
- Số điện thoại thành viên chỉ trả cho người trong đội và Admin; người khác nhận `null`.

---

## 13. Giải đấu & trận đấu

### `POST /api/v1/tournaments` - Tạo giải (Owner)
| Điều kiện | Mã | Thông báo |
|---|---|---|
| Cơ sở không tồn tại / không phải của mình | 404 / 403 | Cơ sở thể thao không tồn tại. / Bạn không có quyền tạo giải đấu cho cơ sở này. |
| Cơ sở chưa duyệt / bị khóa | 400 | Cơ sở chưa được Quản trị viên duyệt, không thể tạo giải đấu. / Cơ sở đang bị khóa, không thể tạo giải đấu. |
| Không có bảng con nào | 400 | Giải đấu cần ít nhất một bảng đấu con (hạng mục thi đấu). |
| Bảng con: `maxParticipants` < 2 | 400 | Bảng đấu '{tên}' phải có số lượng người/đội tham gia tối đa từ 2 trở lên. |
| Bảng con: lệ phí âm / tiền thưởng âm | 400 | Phí tham gia của bảng đấu '{tên}' không được âm. / Tiền thưởng của bảng đấu '{tên}' không được âm. |
| Bảng con: số thành viên mỗi đội ngoài 1-50 / tối thiểu > tối đa | 400 | Số thành viên mỗi đội của bảng đấu '{tên}' phải từ 1 đến 50. / Bảng đấu '{tên}': số thành viên tối thiểu không được lớn hơn tối đa. |
| Ví chủ sân không đủ quỹ thưởng | 400 | Số dư ví không đủ để đặt quỹ giải thưởng. Cần {x}đ, số dư hiện tại {y}đ. |

- Tổng tiền thưởng bị **giữ trong ví chủ sân** ngay khi tạo; giải hủy thì trả lại phần chưa dùng.

### Đăng ký & rút lui (Đăng nhập)
| API | Điều kiện | Mã | Thông báo |
|---|---|---|---|
| `POST /{id}/join` | Giải không tồn tại | 404 | Giải đấu không tồn tại. |
| | Đăng ký vào giải mẹ | 400 | Đây là giải đấu tổng. Vui lòng chọn một bảng đấu con cụ thể (...) để đăng ký! |
| | Giải bị Admin khóa | 403 | Giải đấu đang bị Quản trị viên tạm khóa, chưa thể đăng ký. |
| | Giải không ở `OPEN` | 400 | Giải đấu không ở trạng thái mở đăng ký (đã chốt danh sách hoặc đã diễn ra). |
| | `SINGLES` mà gửi `teamId` | 400 | Bảng đấu đơn (SINGLES) chỉ dành cho cá nhân đăng ký tham gia. Vui lòng không chọn Đội! |
| | `PREMADE_TEAMS` mà thiếu `teamId` | 400 | Bảng đấu này là thể thức đấu đội / đôi cố định (PREMADE_TEAMS). Vui lòng chọn hoặc tạo Đội (teamId) để đại diện tham gia! |
| | `RANDOM_DOUBLES` mà gửi `teamId` | 400 | Bảng đấu ghép đôi ngẫu nhiên bắt buộc phải đăng ký cá nhân! (BTC sẽ chia cặp sau khi chốt danh sách). |
| | Đội không tồn tại / bị khóa | 404 / 403 | Đội được chọn không tồn tại. / Đội của bạn đang bị Quản trị viên khóa, không thể đăng ký giải đấu. Lý do: ... |
| | Người gọi không thuộc đội | 403 | Bạn không phải là đội trưởng hoặc thành viên của đội này, không thể đại diện đội đăng ký! |
| | Số thành viên đội ngoài giới hạn của bảng / của môn | 400 | Đội '{tên}' mới có {n} thành viên, bảng đấu {môn} này yêu cầu tối thiểu {m} thành viên mỗi đội. / Đội '{tên}' có {n} thành viên, vượt quá tối đa {m} thành viên mỗi đội của bảng đấu này. |
| | Đã đăng ký (cá nhân / đội) | 400 | Bạn đã đăng ký tham gia bảng đấu này rồi! / Đội '{tên}' đã đăng ký tham gia bảng đấu này rồi! / Đội đã đăng ký tham gia bảng đấu này rồi! (khi kiểm tra lại lúc nhiều người đăng ký cùng lúc) |
| | Bảng đủ người / đủ đội | 400 | Bảng đấu đã đủ số lượng {người/đội} đăng ký tối đa! |
| | Không đủ tiền lệ phí | 400 | Số dư ví không đủ. Cần {x} VNĐ nhưng số dư hiện tại là {y} VNĐ. |
| `POST /{id}/cancel` (rút lui) | Chưa đăng ký | 404 | Không tìm thấy thông tin đăng ký giải đấu của bạn. |
| | Giải không còn `OPEN` | 400 | Không thể hủy đăng ký vì giải đấu đã chốt sơ đồ nhánh hoặc đang diễn ra. |
| `GET /{id}/qr-ticket` | Chưa đăng ký / vé đã hủy | 404 | Bạn chưa đăng ký tham gia giải đấu này hoặc vé đã bị hủy. |

- Đăng ký cùng lúc: bảng đấu bị khóa dòng, kiểm tra lại trùng và số suất bên trong transaction → không vượt suất, không trùng; người không vào được không bị giữ tiền.
- Lệ phí bị giữ trong ví tới khi giải kết thúc; rút lui khi còn `OPEN` được hoàn 100%.
- `phone` / `qrCode` trong `GET /{id}/participants` chỉ trả cho người có liên quan (chủ sân của giải, Admin, chính người đó / đồng đội).

### Ban tổ chức quản lý giải (Owner của cơ sở tổ chức, Admin)
| API | Điều kiện | Mã | Thông báo |
|---|---|---|---|
| Tất cả | Giải / bảng không tồn tại | 404 | Giải đấu không tồn tại. / Bảng đấu không tồn tại. |
| | Không phải chủ cơ sở tổ chức (trừ Admin) | 403 | Bạn không có quyền thao tác trên giải đấu của cơ sở này. / Bạn không có quyền quản lý giải đấu của cơ sở này. |
| `POST /{id}/execute-random-pairing` | Không ở `OPEN` / không phải `RANDOM_DOUBLES` | 400 | Giải đấu không ở trạng thái mở đăng ký. / Bảng đấu này không phải thể thức ghép đôi ngẫu nhiên (RANDOM_DOUBLES). |
| | Dưới 2 người / số người lẻ | 400 | Cần tối thiểu 2 người chơi để ghép đôi. / Số lượng người chơi lẻ, không thể ghép đôi hoàn hảo. |
| `POST /{id}/generate-bracket` | Không ở `OPEN` / đã sinh nhánh | 400 | Giải đấu không ở trạng thái mở đăng ký (đã chốt nhánh hoặc kết thúc). / Giải đấu này đã sinh sơ đồ nhánh đấu trước đó. |
| | Dưới 2 VĐV / đội | 400 | Không đủ số lượng VĐV / đội để xếp lịch thi đấu (tối thiểu 2). |
| `POST /{id}/participants` (thêm tay) | Không ở `OPEN` / là giải mẹ | 400 | Bảng đấu không ở trạng thái mở đăng ký. / Vui lòng thêm vận động viên vào bảng đấu con cụ thể. |
| | Bảng đội thiếu `teamId` / đội không tồn tại / đội bị khóa | 400 / 404 / 403 | Vui lòng chọn Đội (teamId) để thêm vào bảng đấu thể thức đội/đôi cố định. / Đội thi đấu không tồn tại. / Đội '{tên}' đang bị Quản trị viên khóa, không thể thêm vào giải đấu. |
| | Số thành viên đội sai / đội đã có | 400 | (luật số thành viên như trên) / Đội '{tên}' đã có trong danh sách bảng đấu này. |
| | VĐV không tìm thấy / đã có | 404 / 400 | Không tìm thấy thông tin vận động viên (vui lòng cung cấp userId hoặc phone hợp lệ). / Vận động viên '{tên}' đã có trong danh sách bảng đấu này. |
| `DELETE /{id}/participants/{pid}` | Giải không còn `OPEN` | 400 | Không thể xóa người tham gia khi giải đấu đã chốt sơ đồ nhánh hoặc đang diễn ra. |
| | Không có người này | 404 | Không tìm thấy người tham gia trong bảng đấu này. |
| `POST /{id}/check-in` (bàn giải) | Thiếu QR / `participantId` | 400 | Vui lòng cung cấp mã QR vé hoặc ID người tham gia (participantId) hợp lệ để điểm danh. |
| | Không tìm thấy đăng ký | 404 | Không tìm thấy thông tin đăng ký hợp lệ trong bảng đấu này. |
| | Đã điểm danh / chưa trả lệ phí | 400 | Người tham gia này đã được điểm danh trước đó. / Trạng thái thanh toán của người tham gia là '{x}', chưa thể điểm danh thi đấu. |
| `PATCH /{id}/cancel-tournament` | Lý do trống / > 500 ký tự | 400 | Vui lòng nhập lý do hủy giải. / Lý do tối đa 500 ký tự. |
| | Đã hủy / đã kết thúc / mọi bảng đã xong | 400 | Giải đấu đã bị hủy trước đó. / Giải đấu đã kết thúc, không thể hủy. / Mọi bảng đấu đã kết thúc, không còn gì để hủy. |
| `DELETE /{id}` | Đã diễn ra / kết thúc | 400 | Giải đã diễn ra hoặc kết thúc, không thể xóa. Hãy dùng chức năng hủy giải. |
| | Đã có người đăng ký | 400 | Giải đã có người đăng ký. Hãy hủy giải (hoàn lệ phí cho người chơi) trước khi xóa. |

- Hủy giải: hoàn lệ phí cho mọi người, trả quỹ thưởng chưa dùng, trả các ca sân đang giữ.

**Chốt tiền khi bảng đấu kết thúc** (nhập điểm trận chung kết):
- Giải Nhất trả cho đội / VĐV thắng chung kết, giải Nhì trả cho bên thua chung kết, lấy từ quỹ thưởng chủ sân đã giữ khi tạo giải. Đấu đội: chia đều cho các thành viên của đội (làm tròn 2 chữ số). Mỗi giải chỉ trả 1 lần.
- Các giải khác (vd giải Ba) **không** được trả tự động; phần quỹ thưởng chưa dùng trả lại vào số dư của chủ sân.
- Lệ phí đang giữ của người chơi chuyển toàn bộ cho chủ sân (không trừ phí nền tảng, khác với tiền đặt sân).

### Giữ khung giờ sân cho giải (Owner, Admin)
| API | Điều kiện | Mã | Thông báo |
|---|---|---|---|
| `POST /{id}/court-blocks` | Body rỗng / không chọn sân | 400 | Dữ liệu không hợp lệ / Vui lòng chọn ít nhất 1 sân con |
| | Thiếu `dateFrom` / `dateFrom` > `dateTo` / ngày đã qua / quá 14 ngày | 400 | Vui lòng chọn ngày (DateFrom) / DateFrom không được lớn hơn DateTo / Không thể giữ sân cho ngày đã qua / Mỗi lần chỉ được chọn tối đa 14 ngày |
| | Giờ thiếu 1 trong 2 / sai | 400 | Vui lòng truyền đủ cả StartTime và EndTime / Khung giờ không hợp lệ (...) |
| | Giải không tồn tại / không có quyền | 404 / 403 | Giải đấu không tồn tại / Bạn không có quyền quản lý sân của giải đấu này |
| | Giải đã kết thúc | 400 | Giải đấu đã kết thúc, không thể giữ sân |
| | Sân con không thuộc cơ sở tổ chức | 400 | Có sân con không thuộc cơ sở tổ chức giải hoặc đã bị xóa |
| `POST /{id}/court-blocks/release` | Luật ngày giờ như trên (cho phép ngày đã qua) | 400 | |

- Chỉ giữ được ca đang trống; ca đã có khách đặt được giữ nguyên.

### Trận đấu (`/api/v1/matches`)
| API | Điều kiện | Mã | Thông báo |
|---|---|---|---|
| `GET /{matchId}` (Công khai) | Không tồn tại | 404 | Trận đấu không tồn tại. |
| `PUT /{matchId}/score` (Owner, Admin) | Không tồn tại / không có quyền | 404 / 403 | Trận đấu không tồn tại. / Bạn không có quyền cập nhật điểm cho trận đấu của giải cơ sở này. |
| | Giải đã hủy / bị Admin khóa (chủ sân) | 400 / 403 | Giải đấu đã bị hủy. / Giải đấu đang bị Quản trị viên tạm khóa. |
| | Chưa đủ 2 đấu thủ | 400 | Trận đấu chưa sẵn sàng để nhập điểm vì chưa xác định đủ 2 đấu thủ từ vòng trước. |
| | Trận sau đã kết thúc | 400 | Không thể chỉnh sửa điểm vì vòng đấu tiếp theo đã diễn ra và kết thúc. |
| | Chung kết đã xong và đã trao thưởng | 400 | Trận Chung kết đã kết thúc và giải đấu đã trao thưởng hoàn tất. |
| | Không nhập điểm | 400 | Vui lòng nhập điểm số các hiệp đấu (Sets hoặc ScoreP1, ScoreP2). |
| | Tỉ số sai luật môn (bảng dưới) | 400 | (thông báo theo môn) |
| | `winnerId` gửi lên không khớp tỉ số | 400 | Đấu thủ thắng được chỉ định không hợp lệ. Theo tỉ số {x}, bên chiến thắng phải là '{tên}'. |
| `PUT /{matchId}/assign-court` (Owner, Admin) | Không tồn tại / không có quyền | 404 / 403 | Trận đấu không tồn tại. / Bạn không có quyền phân sân cho trận đấu của cơ sở này. |
| | Giải đã hủy / bị khóa / trận đã kết thúc | 400 / 403 / 400 | Giải đấu đã bị hủy. / Giải đấu đang bị Quản trị viên tạm khóa. / Trận đấu đã kết thúc, không thể phân sân. |
| | Đã phân vào ca này | 400 | Trận đấu đã được phân vào ca sân này. |
| | Ca không tồn tại / thuộc cơ sở khác / đã bắt đầu | 404 / 400 | Khung giờ / Sân đấu không tồn tại. / Sân đấu được chọn không thuộc cơ sở tổ chức giải này. / Ca sân đã bắt đầu hoặc đã qua, hãy chọn ca khác. |
| | Ca bị giải khác giữ / có khách / trận khác giữ / bảo trì | 400 | Khung giờ này đã được giữ cho giải đấu khác. / Ca sân đã có khách đặt, hãy chọn ca khác hoặc hủy đơn của khách trước. / Ca sân đã được giữ cho trận đấu khác. / Ca sân đang khóa / bảo trì, ... |
| | Ca vừa bị người khác lấy mất | 409 | Ca sân vừa được người khác đặt / giữ, hãy chọn ca khác. |

**Luật tỉ số theo môn**

| Môn | Kiểu tính | Số hiệp tối đa | Luật mỗi hiệp / ván |
|---|---|---|---|
| Cầu lông | Ván thắng | 3 | Thắng tối thiểu 21; từ 20-20 phải hơn đúng 2 điểm; trần 30 (30-28 hoặc 30-29) |
| Pickleball | Ván thắng | 3 | Thắng tối thiểu 11; hòa 10-10 phải hơn 2 điểm; trần 30 |
| Bóng bàn | Ván thắng | 7 | Thắng tối thiểu 11; hòa 10-10 phải hơn 2 điểm; trần 30 |
| Tennis | Set thắng | 5 | Hợp lệ: 6-0 đến 6-4, 7-5, 7-6 |
| Bóng chuyền | Set thắng | 5 | Thắng tối thiểu 25 (set 5: 15), hơn 2 điểm; trần 60 |
| Bóng đá | Tổng bàn | 4 hiệp | Mỗi hiệp tối đa 30 bàn; hòa tổng thì phải nhập loạt sút luân lưu (`tiebreakP1`, `tiebreakP2`) và phải có bên thắng |
| Bóng rổ | Tổng điểm | 8 hiệp | Mỗi hiệp tối đa 100 điểm; hòa thì phải nhập thêm hiệp phụ |
| Môn khác | Hiệp thắng | | Mỗi hiệp không được hòa |

Mẫu thông báo khi tỉ số sai (`{Ván/Set/Hiệp} {n}` là thứ tự hiệp):
- `Ván {n}: điểm hai bên không thể bằng nhau ({a} - {b}), mỗi ván phải có bên thắng.`
- `Ván {n}: môn {môn} điểm tối đa một ván là {trần} ({a} - {b}).`
- `Ván {n}: môn {môn} bên thắng phải đạt tối thiểu {mốc} điểm ({a} - {b}).`
- `Ván {n}: môn {môn} khi hòa {mốc-1} - {mốc-1} phải cách biệt 2 điểm mới thắng ({a} - {b}).`
- `Ván {n}: môn {môn} sau {mốc-1} - {mốc-1}, bên thắng phải hơn đúng 2 điểm ({a} - {b}).`
- `Ván {n}: môn {môn} chỉ kết thúc ở {trần} điểm khi tỉ số sát nút (...) ({a} - {b}).`
- `Set {n}: số game hai bên không thể bằng nhau ({a} - {b}).` / `Set {n}: tỉ số game tennis không hợp lệ ({a} - {b}). Hợp lệ: 6-0 đến 6-4, 7-5 hoặc 7-6.`
- `Hiệp {n}: môn {môn} {số bàn thắng/điểm} một hiệp không vượt quá {tối đa} ({a} - {b}).`
- `Môn {môn} tối đa {n} {ván/set/hiệp} mỗi trận (bạn nhập {m}).` / `{Hiệp} {n}: điểm số không được là số âm ({a} - {b}).`
- `Số {ván} thắng của hai bên đang bằng nhau ({x} - {y}). Đấu loại trực tiếp phải có bên thắng, vui lòng nhập thêm {ván} quyết định.`
- `Tổng tỉ số đang hòa ({x} - {y}). Vui lòng nhập kết quả loạt sút luân lưu (tiebreakP1, tiebreakP2).` / `Tổng điểm đang hòa ({x} - {y}). Môn {môn} phải đấu thêm hiệp phụ, vui lòng nhập thêm hiệp phụ vào danh sách hiệp.`
- `Kết quả loạt sút luân lưu không hợp lệ (...)` / `Loạt sút luân lưu phải có bên thắng (...)` / `Tổng tỉ số không hòa (...) nên không cần loạt sút luân lưu.` / `Môn {môn} không dùng loạt sút luân lưu; kết quả tính theo số {ván} thắng.`

Luật chung: điểm không âm; mỗi hiệp / ván phải có bên thắng (với môn tính theo ván); số ván thắng hai bên bằng nhau thì phải nhập thêm ván quyết định; môn không phải bóng đá không dùng loạt luân lưu; tổng không hòa thì không được nhập luân lưu.

---

## 14. Cộng đồng

| API | Điều kiện | Mã | Thông báo |
|---|---|---|---|
| `GET /community/posts` | `sortBy` không phải `newest`, `hot` | 400 | sortBy chỉ nhận: newest, hot. |
| `POST /posts` | Nội dung trống / > 5000 ký tự | 400 | Nội dung bài viết không được để trống. / Nội dung bài viết tối đa 5000 ký tự. |
| `POST`, `PUT /posts` | Quá 10 ảnh / link ảnh không phải http(s) | 400 | Mỗi bài viết tối đa 10 ảnh. / Link ảnh không hợp lệ (phải là http/https). |
| | Môn thể thao không tồn tại | 404 | Không tìm thấy môn thể thao. |
| `POST /posts` (chia sẻ kèo) | Kèo không tồn tại | 404 | Không tìm thấy kèo LFG. |
| | Kèo không còn mở / hết suất / đã tới giờ | 400 | Chỉ chia sẻ được kèo đang mở, còn suất và chưa tới giờ chơi. |
| `POST /posts` (chia sẻ giải) | Giải không tồn tại | 404 | Không tìm thấy giải đấu. |
| `PUT /posts/{id}` | Không gửi trường nào / nội dung rỗng | 400 | Vui lòng nhập thông tin cần sửa. / Nội dung bài viết không được để trống. |
| `PUT`, `DELETE /posts/{id}` | Không phải bài của mình | 403 | Bạn chỉ có thể sửa bài viết của chính mình. / Bạn chỉ có thể xóa bài viết của chính mình. |
| `DELETE /posts/{id}` | Bài không tồn tại | 404 | Không tìm thấy bài viết. |
| `PUT`, `DELETE /comments/{id}` | Bình luận không tồn tại | 404 | Không tìm thấy bình luận. |
| `GET`, `PUT`, `DELETE`, like, comment | Bài không tồn tại / đã bị gỡ | 404 | Không tìm thấy bài viết hoặc bài đã bị gỡ. |
| `POST /posts/{id}/like` | Đã thích rồi | 409 | Bạn đã thích bài viết này. |
| `DELETE /posts/{id}/like` | Chưa thích | 404 | Bạn chưa thích bài viết này. |
| `POST /posts/{id}/comments`, `PUT /comments/{id}` | Nội dung trống / > 1000 ký tự | 400 | Nội dung bình luận không được để trống. / Bình luận tối đa 1000 ký tự. |
| | Trả lời bình luận không tồn tại | 404 | Không tìm thấy bình luận cần trả lời. |
| `PUT /comments/{id}` | Không phải bình luận của mình | 403 | Bạn chỉ có thể sửa bình luận của chính mình. |
| `DELETE /comments/{id}` | Không phải bình luận của mình và không phải chủ bài viết | 403 | Bạn chỉ có thể xóa bình luận của mình hoặc bình luận trong bài viết của mình. |
| `POST /posts/images` | Luật upload ảnh | 400 / 500 | |

---

## 15. Thông báo

| API | Điều kiện | Mã | Thông báo |
|---|---|---|---|
| `GET /notifications?type=`, `PUT /read-all?type=` | `type` không thuộc `BOOKING, LFG, TEAM, TOURNAMENT, REVIEW, COMMUNITY, WALLET, REPORT, SYSTEM` | 400 | type chỉ nhận: ... |
| `PUT /{id}/read`, `DELETE /{id}` | Không phải thông báo của mình / không tồn tại | 404 | Không tìm thấy thông báo. |
| `PUT /settings` | Nhóm không hợp lệ | 400 | Nhóm thông báo không hợp lệ: {x}. Hợp lệ: ... |
| | Tắt nhóm bắt buộc `BOOKING, WALLET, REPORT, SYSTEM` | 400 | Không thể tắt nhóm thông báo bắt buộc: {x}. |

---

## 16. Ví, nạp tiền, rút tiền

### Ví (Đăng nhập)
| API | Điều kiện | Mã | Thông báo |
|---|---|---|---|
| `POST /wallet/deposit` | `amount` không phải số nguyên, < 10.000đ hoặc > 50.000.000đ | 400 | Số tiền nạp phải là số nguyên từ 10,000đ đến 50,000,000đ |
| | `platform` khác `web` / `mobile` (không phân biệt hoa thường; bỏ trống = `web`) | 400 | platform không hợp lệ, chỉ nhận "web" hoặc "mobile". |
| | Server chưa cấu hình PayOS | 503 | Chức năng nạp tiền tạm thời chưa sẵn sàng |
| | PayOS không tạo được link | 502 | Không tạo được link thanh toán, vui lòng thử lại sau |
| `GET /wallet/deposits/{orderCode}` | Không phải lệnh nạp của mình | 404 | Không tìm thấy yêu cầu nạp tiền |
| `POST /wallet/deposits/{orderCode}/cancel` | Lệnh không còn chờ thanh toán | 400 | Không có yêu cầu nạp tiền đang chờ thanh toán |
| `GET /wallet/transactions` | `type` sai / `from` > `to` | 400 | type chỉ nhận: {các loại} / Ngày bắt đầu không được sau ngày kết thúc |
| `GET /wallet/owner/earnings` (Owner) | `from` > `to` / quá 366 ngày | 400 | Ngày bắt đầu không được sau ngày kết thúc / Chỉ xem được tối đa 366 ngày mỗi lần |

- Webhook PayOS (`POST /api/v1/payments/payos/webhook`): sai cấu trúc 400 `Dữ liệu webhook không hợp lệ`; sai chữ ký 400 `Sai chữ ký webhook`; số tiền không khớp lệnh 400 `Số tiền không khớp với giao dịch nạp`. Webhook gửi lại nhiều lần chỉ cộng tiền 1 lần.
- **Chỉ nạp tiền thật qua PayOS**, không có nạp giả lập. Thành công trả **201** kèm `orderCode`, `checkoutUrl`, `qrCode`; tiền chỉ vào ví khi PayOS gọi webhook xác nhận đã chuyển khoản. Body chỉ cần `{ "amount": ... }` (trường cũ `useMock` nếu còn gửi sẽ bị bỏ qua); app mobile gửi thêm `"platform": "mobile"` để PayOS quay về deep link `PayOS:MobileReturnUrl` / `PayOS:MobileCancelUrl` do server cấu hình (thiếu thì dùng link web). Client không tự gửi URL tùy ý; `returnUrl` / `cancelUrl` (nếu gửi) vẫn phải nằm trong `PayOS:AllowedReturnUrlPrefixes` và được ưu tiên hơn `platform`.
- Số dư khả dụng = `balance`; tiền đang giữ (đặt sân, kèo, lệ phí giải, quỹ thưởng) nằm ở `frozenBalance`.

### Rút tiền (Owner)
| API | Điều kiện | Mã | Thông báo |
|---|---|---|---|
| `PUT /wallet/bank-account` | Tên ngân hàng trống / > 100 ký tự | 400 | Vui lòng nhập tên ngân hàng (tối đa 100 ký tự) |
| | Số tài khoản không phải 6-20 chữ số | 400 | Số tài khoản chỉ gồm 6 đến 20 chữ số |
| | Tên chủ tài khoản trống / > 100 ký tự | 400 | Vui lòng nhập tên chủ tài khoản (tối đa 100 ký tự) |
| `POST /wallet/withdrawals` | Số tiền không nguyên hoặc < mức tối thiểu (mặc định 50.000đ, cấu hình `Wallet:MinWithdrawal`) | 400 | Số tiền rút phải là số nguyên, tối thiểu 50,000đ |
| | Chưa lưu tài khoản ngân hàng | 400 | Vui lòng lưu tài khoản ngân hàng trước khi rút tiền |
| | Đang có 1 yêu cầu chờ xử lý | 400 | Bạn đang có 1 yêu cầu rút tiền chờ xử lý |
| | Ví đang âm | 400 | Ví đang âm (còn nợ do hoàn tiền cho khách), chưa thể rút tiền |
| | Không đủ số dư | 400 | Số dư không đủ (hiện có {x}đ) |
| `POST /wallet/withdrawals/{id}/cancel` | Không phải của mình / không còn chờ | 404 / 400 | Không tìm thấy yêu cầu rút tiền / Chỉ hủy được yêu cầu đang chờ xử lý |

- Tạo yêu cầu rút: tiền bị trừ khỏi `balance` ngay; Admin từ chối hoặc chủ sân tự hủy thì cộng lại.

---

## 17. Gói đẩy tin

| API | Điều kiện | Mã | Thông báo |
|---|---|---|---|
| `GET /promotions/packages?targetType=` (Công khai) | `targetType` không phải `FACILITY`, `TOURNAMENT` | 400 | targetType chỉ nhận: FACILITY, TOURNAMENT |
| `POST /promotions` (Owner mua gói) | Thiếu gói / đối tượng | 400 | Vui lòng chọn gói và cơ sở / giải đấu cần đẩy tin |
| | Gói không tồn tại / ngừng bán | 404 | Gói đẩy tin không tồn tại hoặc đã ngừng bán |
| | Cơ sở / giải không tồn tại | 404 | Không tìm thấy cơ sở / Không tìm thấy giải đấu |
| | Không phải của mình | 403 | Bạn chỉ đẩy tin được cơ sở của mình / Bạn chỉ đẩy tin được giải đấu của mình |
| | Cơ sở chưa duyệt / bị khóa | 400 | Cơ sở chưa được duyệt hoặc đang bị khóa, không thể đẩy tin |
| | Giải đã kết thúc / bị hủy | 400 | Giải đấu đã kết thúc hoặc bị hủy, không thể đẩy tin |
| | Không đủ tiền | 400 | Số dư ví không đủ (cần {x}đ, hiện có {y}đ) |
| Admin tạo / sửa gói | Tên trống / > 100 ký tự | 400 | Vui lòng nhập tên gói (tối đa 100 ký tự) |
| | `targetType` sai | 400 | targetType chỉ nhận: FACILITY, TOURNAMENT |
| | Thời hạn ngoài 1-365 ngày | 400 | Thời hạn gói phải từ 1 đến 365 ngày |
| | Giá ≤ 0 / > 100.000.000đ | 400 | Giá gói phải lớn hơn 0 và không vượt quá 100.000.000đ |
| | Mô tả > 500 ký tự | 400 | Mô tả tối đa 500 ký tự |
| Admin sửa / xóa gói | Không tồn tại | 404 | Không tìm thấy gói đẩy tin |

---

## 18. Khiếu nại / báo cáo

### `POST /api/v1/reports` - Gửi báo cáo (Đăng nhập)
| Điều kiện | Mã | Thông báo |
|---|---|---|
| Thiếu lý do / mô tả | 400 | Vui lòng chọn hoặc nhập lý do báo cáo (Reason). / Vui lòng nhập mô tả chi tiết sự việc (Description). |
| `targetType` không thuộc `BOOKING, FACILITY, USER, COMMUNITY_POST` | 400 | TargetType không hợp lệ. Các giá trị hỗ trợ: ... |
| **BOOKING**: thiếu `bookingId` / đơn không tồn tại | 400 / 404 | BookingId là bắt buộc khi khiếu nại đơn đặt sân (TargetType = BOOKING). / Không tìm thấy đơn đặt sân (Booking not found). |
| Không phải người đặt hay người tham gia đơn | 403 | Bạn chỉ có thể khiếu nại đơn đặt sân mà bạn là người đặt (Host) hoặc thành viên tham gia (Participant). |
| Đã có khiếu nại đang xử lý cho đơn này | 400 | Bạn đã có một đơn khiếu nại đang chờ xử lý cho đơn đặt sân này. |
| `requestedRefundPercentage` ngoài 0-100 | 400 | RequestedRefundPercentage phải nằm trong khoảng từ 0 đến 100. |
| **FACILITY**: thiếu / không tồn tại | 400 / 404 | FacilityId là bắt buộc khi báo cáo cụm sân (TargetType = FACILITY). / Không tìm thấy cụm sân (Facility not found). |
| **USER**: thiếu / tự báo cáo mình / không tồn tại | 400 / 400 / 404 | TargetUserId là bắt buộc khi báo cáo người chơi (TargetType = USER). / Bạn không thể tự báo cáo chính mình. / Không tìm thấy người dùng bị báo cáo (Target user not found). |
| **COMMUNITY_POST**: thiếu / không tồn tại | 400 / 404 | TargetObjectId (CommunityPostId) là bắt buộc khi báo cáo bài viết cộng đồng. / Không tìm thấy bài viết cộng đồng (Community post not found). |

### Xử lý báo cáo
| API | Điều kiện | Mã | Thông báo |
|---|---|---|---|
| `GET /{id}` | Không tồn tại / không phải người báo cáo, chủ sân liên quan hay Admin | 404 / 403 | Không tìm thấy đơn báo cáo/khiếu nại (Report not found). / Bạn không có quyền xem chi tiết đơn khiếu nại này. |
| Các API xử lý khác (`PUT`, `withdraw`, `owner/...`, `admin/...`) | Không tồn tại | 404 | Không tìm thấy đơn báo cáo/khiếu nại. |
| `PUT /{id}` (người báo cáo sửa) | Không phải của mình / không còn `PENDING` | 403 / 400 | Bạn chỉ có thể chỉnh sửa đơn báo cáo do chính mình tạo. / Chỉ có thể chỉnh sửa đơn báo cáo khi đang ở trạng thái PENDING (...) |
| `POST /{id}/withdraw` (rút đơn) | Không phải của mình / không ở `PENDING`, `OWNER_RESPONDED` | 403 / 400 | Bạn chỉ có thể rút đơn báo cáo do chính mình tạo. / Không thể rút đơn khiếu nại ở trạng thái {x}. |
| `GET /owner`, `GET /admin` | `status` / `targetType` lọc sai | 400 | Trạng thái lọc không hợp lệ. Hỗ trợ: ... / TargetType không hợp lệ. Hỗ trợ: ... |
| `GET /owner/{id}` | Không thuộc cơ sở của mình | 403 | Đơn khiếu nại này không thuộc cụm sân do bạn quản lý. |
| `POST /owner/{id}/respond` | Thiếu nội dung giải trình | 400 | Vui lòng nhập nội dung phản hồi / giải trình của chủ sân (OwnerResponse). |
| | Không thuộc cơ sở của mình / không ở `PENDING`, `OWNER_RESPONDED` | 403 / 400 | Bạn không có quyền gửi giải trình cho đơn khiếu nại không thuộc cụm sân của mình. / Chỉ có thể gửi hoặc cập nhật giải trình khi đơn đang ở trạng thái PENDING hoặc OWNER_RESPONDED (...) |
| `POST /owner/{id}/accept-refund` | Không thuộc cơ sở của mình | 403 | Bạn không có quyền xử lý đơn khiếu nại không thuộc cụm sân của mình. |
| | Đã đóng / không phải khiếu nại đơn đặt sân | 400 | Đơn khiếu nại này đã được giải quyết hoặc đóng (...) / Chức năng đồng ý hoàn tiền chỉ áp dụng cho khiếu nại gắn với đơn đặt sân (TargetType = BOOKING). |
| | % hoàn ngoài 1-100 | 400 | Mức phần trăm hoàn tiền (RefundPercentage) phải nằm trong khoảng từ 1 đến 100. |
| `POST /admin/{id}/resolve` | Thiếu `adminNote` | 400 | Vui lòng nhập kết luận / ghi chú phân xử của Admin (AdminNote). |
| | `decision` không thuộc `REFUND, RESOLVE_NO_REFUND, REJECT` | 400 | Decision không hợp lệ. Chỉ hỗ trợ: REFUND, RESOLVE_NO_REFUND, REJECT. |
| | Đơn đã đóng | 400 | Đơn khiếu nại này đã được giải quyết hoặc đã đóng trước đó (...) |
| | `REFUND` cho báo cáo không phải đơn đặt sân / % ngoài 1-100 | 400 | Phán quyết REFUND (hoàn tiền) chỉ áp dụng cho khiếu nại gắn với đơn đặt sân (...) / RefundPercentage phải nằm trong khoảng từ 1 đến 100 khi chọn Decision = REFUND. |

- Đang có khiếu nại mở về kèo / đơn thì tiền tạm giữ của kèo **chưa** được chuyển cho chủ kèo cho tới khi xử lý xong.

---

## 19. Trợ lý AI

| API | Điều kiện | Mã | Thông báo |
|---|---|---|---|
| `POST /ai/chat`, `POST /ai/sessions/{id}/chat` | Câu hỏi trống / > 1000 ký tự | 400 | Vui lòng nhập câu hỏi / Câu hỏi tối đa 1000 ký tự |
| | Chưa cấu hình Gemini | 503 | Trợ lý AI chưa được cấu hình, vui lòng thử lại sau |
| | Cuộc trò chuyện không phải của mình | 404 | Không tìm thấy cuộc trò chuyện |
| | Quá 5 câu / phút | 429 | Bạn gửi câu hỏi quá nhanh, vui lòng đợi khoảng 1 phút rồi thử lại |
| | Gemini quá tải / lỗi | 503 / 502 | Trợ lý AI đang quá tải, vui lòng thử lại sau ít phút / Trợ lý AI tạm thời không phản hồi, vui lòng thử lại sau |
| `GET /sessions/{id}/messages`, `DELETE /sessions/{id}` | Không phải của mình | 404 | Không tìm thấy cuộc trò chuyện |

- Câu hỏi lỗi không bị tính vào giới hạn 5 câu / phút. Mỗi lần trả lời dùng 10 lượt hội thoại gần nhất làm ngữ cảnh.

---

## 20. Thống kê

| API | Điều kiện | Mã | Thông báo |
|---|---|---|---|
| `GET /owner/dashboard` (Owner) | `from` > `to` / quá 366 ngày | 400 | Ngày bắt đầu không được sau ngày kết thúc / Chỉ xem được tối đa 366 ngày mỗi lần |
| | Cơ sở không tồn tại / không phải của mình | 404 / 403 | Không tìm thấy cơ sở thể thao / Bạn không có quyền xem thống kê của cơ sở này |
| `GET /admin/dashboard`, `GET /admin/wallets/statistics` (Admin) | `from` > `to` / quá 366 ngày | 400 | (như trên) |
| `GET /admin/notifications/statistics` | `days` ngoài 1-90 | 400 | days phải từ 1 đến 90. |

---

## 21. Admin - quản trị

| API | Điều kiện | Mã | Thông báo |
|---|---|---|---|
| **Cơ sở** `GET /admin/facilities` | `status` / `approvalStatus` / `sortBy` sai | 400 | status chỉ nhận: ... / approvalStatus chỉ nhận: ... / sortBy chỉ nhận: newest, oldest, name, rating, bookings |
| `PATCH .../approve` | Đã duyệt | 400 | Cơ sở đã được duyệt trước đó |
| `PATCH .../reject` | Thiếu lý do / > 500 ký tự | 400 | Vui lòng nhập lý do từ chối / Lý do tối đa 500 ký tự. |
| | Không còn chờ duyệt | 400 | Cơ sở đã được duyệt, nếu vi phạm hãy dùng chức năng khóa cơ sở / Cơ sở đã bị từ chối trước đó |
| `PATCH .../lock` | Thiếu lý do / đang bị khóa | 400 | Vui lòng nhập lý do khóa cơ sở / Cơ sở đang bị khóa |
| `PATCH .../unlock` | Không bị khóa | 400 | Cơ sở không bị khóa |
| **Đánh giá cơ sở** `GET /admin/facility-reviews` | `rating` ngoài 1-5 / `from` > `to` / `status` không thuộc `all, visible, hidden` | 400 | Số sao lọc phải từ 1 đến 5. / Ngày bắt đầu không được lớn hơn ngày kết thúc. / status chỉ nhận: all, visible, hidden. |
| `PATCH .../hide` / `unhide` | Thiếu lý do / đã ẩn / đang hiện | 400 / 409 | Vui lòng nhập lý do ẩn đánh giá. / Đánh giá này đã bị ẩn trước đó. / Đánh giá này đang hiển thị. |
| **Fair Play** `POST .../users/{id}/adjust` | `delta` = 0 / \|delta\| > 100 | 400 | Số điểm điều chỉnh phải khác 0 / Mỗi lần chỉ điều chỉnh tối đa 100 điểm |
| | Thiếu lý do / > 500 ký tự / là Admin | 400 | Vui lòng nhập lý do điều chỉnh / Lý do tối đa 500 ký tự / Không áp dụng điểm Fair Play cho Quản trị viên |
| `PATCH .../claim-ban` | Thiếu lý do / > 500 / số ngày ngoài 1-365 | 400 | Vui lòng nhập lý do cấm / Lý do tối đa 500 ký tự / Số ngày cấm từ 1 đến 365 (bỏ trống = vô thời hạn) |
| `PATCH .../claim-unban` | Không bị cấm | 400 | Tài khoản không bị cấm nhận suất |
| `PATCH .../ratings/{id}/hide` / `unhide` | Thiếu lý do / trạng thái không đổi | 400 | Vui lòng nhập lý do ẩn đánh giá / Đánh giá đã bị ẩn / Đánh giá đang hiển thị |
| `PUT .../settings` | Điểm tối thiểu ngoài 0-100 | 400 | Điểm tối thiểu phải từ 0 đến 100 (0 = không chặn) |
| **Kèo** `GET /admin/lfgs` | `status` không thuộc `all, open, filled, cancelled, expired` / `from` > `to` | 400 | status chỉ nhận: all, open, filled, cancelled, expired. / Ngày bắt đầu không được lớn hơn ngày kết thúc. |
| `POST /admin/lfgs/{id}/cancel` | Thiếu lý do / % hoàn ngoài 0-100 / đã hủy | 400 | Vui lòng nhập lý do hủy kèo. / Tỷ lệ hoàn tiền phải từ 0 đến 100. / Kèo đã bị hủy trước đó. |
| **Danh mục** môn thể thao | Tên trống / > 100 ký tự / trùng | 400 / 409 | Vui lòng nhập tên môn thể thao / Tên môn tối đa 100 ký tự. / Môn "{tên}" đã tồn tại |
| | Luật chơi > 5000 ký tự | 400 | Luật chơi tối đa 5000 ký tự. |
| | Thời lượng ca mặc định ngoài 15-480 phút | 400 | Thời lượng ca mặc định phải từ 15 đến 480 phút |
| | Số người mỗi đội ngoài 1-50 / tối thiểu > tối đa | 400 | Số người tối thiểu mỗi đội phải từ 1 đến 50 / Số người tối đa mỗi đội phải từ 1 đến 50 / Số người tối thiểu không được lớn hơn số người tối đa mỗi đội |
| | Xóa khi còn sân con / giải chưa kết thúc dùng môn này | 400 | Đang có {n} sân con dùng môn này, không thể xóa / Đang có {n} giải đấu chưa kết thúc dùng môn này, không thể xóa |
| | Khôi phục mà đã có môn khác trùng tên | 409 | Đã có môn khác tên "{tên}", hãy đổi tên môn đó trước |
| **Danh mục** tiện ích | Tên trống / > 100 / icon > 50 / trùng | 400 / 409 | Vui lòng nhập tên tiện ích / Tên tiện ích tối đa 100 ký tự. / Mã icon tối đa 50 ký tự. / Tiện ích "{tên}" đã tồn tại |
| | Khôi phục mà đã có tiện ích khác trùng tên | 409 | Đã có tiện ích khác tên "{tên}", hãy đổi tên tiện ích đó trước |
| | Không tồn tại / khôi phục cái chưa xóa | 404 | Không tìm thấy tiện ích / Không tìm thấy tiện ích đã xóa (môn: `Không tìm thấy môn thể thao` / `Không tìm thấy môn thể thao đã xóa`) |
| **Thông báo hàng loạt** `POST /admin/notifications/broadcast` | Thiếu tiêu đề / nội dung; tiêu đề > 255, nội dung > 2000 ký tự | 400 | Vui lòng nhập tiêu đề và nội dung. / Tiêu đề tối đa 255 ký tự. / Nội dung tối đa 2000 ký tự. |
| | `target` không thuộc `ALL, PLAYER, OWNER, USERS` | 400 | target chỉ nhận: ALL, PLAYER, OWNER, USERS. |
| | `USERS` mà không có / quá 1000 người nhận / có người không tồn tại hoặc bị khóa | 400 | Vui lòng chọn ít nhất 1 người nhận (userIds). / Tối đa 1000 người nhận cho mỗi đợt. / Một hoặc nhiều người nhận không tồn tại hoặc đã bị khóa. |
| | `referenceType` sai / thiếu 1 trong 2 `referenceType`, `referenceId` | 400 | referenceType chỉ nhận: ... / referenceType và referenceId phải đi cùng nhau. |
| | Hẹn giờ gửi chưa tới 1 phút sau hiện tại / quá 30 ngày | 400 | Thời gian hẹn gửi phải sau thời điểm hiện tại ít nhất 1 phút. / Chỉ hẹn gửi trong vòng 30 ngày. |
| `GET .../broadcasts` | `status` sai | 400 | status chỉ nhận: SCHEDULED, SENT, CANCELLED, RECALLED. |
| `DELETE .../broadcasts/{id}` | Đã hủy / thu hồi | 400 | Đợt thông báo này đã bị hủy hoặc thu hồi trước đó. |
| **eKYC** `PATCH .../reject` | Thiếu lý do / > 500 ký tự | 400 | Vui lòng nhập lý do từ chối (tối đa 500 ký tự) |
| `PATCH .../approve`, `reject` | Đã xử lý / CCCD đã duyệt cho người khác | 400 / 409 | Hồ sơ đã được xử lý trước đó / Số CCCD này đã được dùng để xác minh tài khoản khác |
| `GET /admin/owner-verifications` | `status` sai | 400 | status chỉ nhận: PENDING, APPROVED, REJECTED |
| **Đội** `GET /admin/teams` | `status` không thuộc `all, active, locked, disbanded` | 400 | status chỉ nhận: all, active, locked, disbanded. |
| `PATCH .../lock` | Thiếu lý do / > 500 / đã khóa | 400 / 409 | Vui lòng nhập lý do khóa đội. / Lý do tối đa 500 ký tự. / Đội này đã bị khóa trước đó. |
| `PATCH .../unlock` | Không bị khóa | 409 | Đội này không bị khóa. |
| `DELETE /admin/teams/{id}` | Đội đang thi đấu giải chưa kết thúc | 400 | Đội đang tham gia giải đấu chưa kết thúc, không thể giải tán. Hãy khóa đội và loại đội khỏi giải trước. |
| **Giải** `GET /admin/tournaments` | `status` sai | 400 | status chỉ nhận: OPEN, IN_PROGRESS, FINISHED, CANCELLED |
| `PATCH .../lock` | Là bảng con / đã khóa / thiếu lý do / > 500 | 400 | Chỉ khóa được giải tổng (giải mẹ); các bảng con bị khóa theo / Giải đã bị khóa / Vui lòng nhập lý do khóa giải / Lý do tối đa 500 ký tự |
| `PATCH .../unlock` | Không bị khóa | 400 | Giải không bị khóa |
| **Ví** `GET /admin/wallets` | `sortBy` không thuộc `balance_desc, balance_asc, frozen_desc, recent` | 400 | sortBy chỉ nhận: balance_desc, balance_asc, frozen_desc, recent |
| `POST .../{userId}/adjust` | Thiếu lý do / số tiền = 0 hoặc \|số tiền\| > 100.000.000đ | 400 | Vui lòng nhập lý do điều chỉnh / Số tiền điều chỉnh phải khác 0 và không vượt quá 100,000,000đ |
| | Trừ quá số dư | 400 | Số dư hiện tại ({x}đ) không đủ để trừ {y}đ |
| `PUT .../settings/commission` | % hoa hồng ngoài 0-50 | 400 | % hoa hồng phải từ 0 đến 50 |
| **Rút tiền** `GET /admin/withdrawals` | `status` sai | 400 | status chỉ nhận: PENDING, COMPLETED, REJECTED, CANCELLED |
| `PATCH .../complete` | Thiếu mã giao dịch ngân hàng / > 100 ký tự / đã xử lý | 400 | Vui lòng nhập mã giao dịch ngân hàng (tối đa 100 ký tự) / Yêu cầu đã được xử lý trước đó |
| `PATCH .../reject` | Thiếu lý do / > 500 / đã xử lý | 400 | Vui lòng nhập lý do từ chối (tối đa 500 ký tự) / Yêu cầu đã được xử lý trước đó |
| **Seeder** `POST /api/v1/seeder/run` | Không phải Admin / server không ở Development | 403 / 404 | |

- Các API Admin có `{id}` không tồn tại trả 404 với câu tương ứng, ví dụ: `Không tìm thấy cơ sở thể thao`, `Không tìm thấy đánh giá.`, `Không tìm thấy tài khoản`, `Không tìm thấy kèo.`, `Không tìm thấy đợt thông báo.`, `Không tìm thấy hồ sơ xác minh`, `Đội không tồn tại hoặc đã giải tán.`, `Giải đấu không tồn tại`, `Không tìm thấy yêu cầu rút tiền`.

---

## 22. Luật tự động chạy nền (không gọi qua API)

| Job | Chu kỳ | Luật |
|---|---|---|
| Chốt tiền đặt sân | 5 phút | Ca đã **kết thúc** (cộng thêm `Wallet:BookingSettlementHoldHours`, mặc định 0): chuyển tiền đang giữ của người chơi sang ví chủ sân, **trừ phí nền tảng** (mặc định 5%, Admin chỉnh 0-50%). Khiếu nại hợp lệ sau đó thì trừ lại ví chủ sân để hoàn. |
| Hủy đơn chia tiền quá hạn | 5 phút | Đơn chia tiền quá 30 phút chưa góp đủ: hủy đơn, hoàn 100%, nhả ca. |
| Nhả lời mời kèo quá hạn | 5 phút | Lời mời đi cùng (`INVITED`) quá 24 giờ chưa xác nhận: nhả suất cho người khác, kèo đang đầy thì mở lại. |
| Hủy kèo không đủ người | 5 phút | Kèo còn thiếu người khi chỉ còn **2 ngày** tới giờ chơi: hủy kèo, hủy đơn sân, hoàn 100% cho mọi người đã trả. |
| Chuyển tiền kèo cho chủ kèo | 5 phút | Sau giờ chơi + **2 giờ** chờ (`Lfg:EscrowReleaseGraceHours`): chuyển tiền tạm giữ của người không check-in cho chủ kèo. Đang có khiếu nại mở về kèo / đơn thì giữ tiền tới khi xử lý xong. |
| Nhắc lịch | 5 phút | Gửi thông báo trước giờ chơi **120 phút**. |
| Gửi thông báo hẹn giờ | 60 giây | Gửi các đợt thông báo Admin đã hẹn giờ. |

Không chạy theo lịch nhưng tự động khi nhập điểm trận chung kết: trả giải Nhất / Nhì, chuyển lệ phí cho chủ sân, trả lại quỹ thưởng thừa ([mục 13](#13-giải-đấu--trận-đấu)).

---

## 23. Bảng giới hạn & hằng số

| Giới hạn | Giá trị |
|---|---|
| Username | 3-30 ký tự, `a-z A-Z 0-9 . _` |
| Họ tên | không trống, tối đa 100 ký tự |
| Mật khẩu | tối thiểu 6 ký tự |
| Số điện thoại Việt Nam | `0` + (3/5/7/8/9) + 8 số; chấp nhận `+84`/`84`, dấu cách, `-`, `.` |
| OTP số điện thoại / email | hiệu lực 5 phút / 10 phút, gửi lại sau 60 giây |
| Access token / refresh token | 7 ngày / 7 ngày, refresh dùng 1 lần |
| Ảnh upload | ≤ 5MB, JPG / PNG / WEBP |
| Ảnh cơ sở | ≤ 10 ảnh |
| Ảnh bài viết | ≤ 10 ảnh |
| Môn yêu thích | ≤ 10 môn |
| Giá sân / ca / gói đẩy tin | > 0 và ≤ 100.000.000đ |
| Thời lượng ca | 15-480 phút |
| Sinh ca 1 lần | ≤ 92 ngày và ≤ 5000 ca |
| Đặt liên tiếp 1 lần | ≤ 24 ca |
| Hạn góp tiền chia đơn | 30 phút |
| Hủy đơn được hoàn 100% | trước giờ chơi ≥ 24 tiếng |
| Check-in vé đặt sân / kèo | từ 1 tiếng trước giờ chơi tới khi hết ca |
| Tạo kèo LFG | trước giờ chơi ≥ 2 ngày |
| Kèo LFG | ≤ 30 người tham gia, ≤ 15 người / phe, mang theo ≤ 20 người |
| Rời kèo / bỏ người đi cùng | trước giờ chơi > 2 tiếng |
| Lời mời đi cùng kèo | 24 giờ |
| Điểm Fair Play tối thiểu để nhận suất | mặc định 50 (Admin chỉnh 0-100) |
| Đội | ≤ 20 thành viên, lời mời hết hạn sau 7 ngày |
| Thành viên mỗi đội trong giải | 1-50 |
| Giữ sân cho giải 1 lần | ≤ 14 ngày |
| Nạp tiền | 10.000đ - 50.000.000đ, số nguyên |
| Rút tiền | ≥ 50.000đ (cấu hình được), số nguyên, 1 yêu cầu chờ tại 1 thời điểm |
| Phí nền tảng | mặc định 5%, tối đa 50% |
| Admin điều chỉnh ví | ≤ 100.000.000đ / lần |
| Admin điều chỉnh Fair Play | ≤ 100 điểm / lần |
| Thông báo hàng loạt | ≤ 1000 người nhận, hẹn giờ ≤ 30 ngày |
| Xem thống kê / thu nhập | ≤ 366 ngày; lịch cơ sở ≤ 31 ngày |
| Trợ lý AI | câu hỏi ≤ 1000 ký tự, 5 câu / phút |
| Độ dài văn bản | bài viết 5000, bình luận 1000, đánh giá 1000, phản hồi đánh giá 1000, mô tả cơ sở 2000, mô tả kèo 1000, lý do (khóa / hủy / từ chối) 500 |

---

## 24. Những chỗ kiểm tra còn lỏng (nên bổ sung)

Các mục phát hiện khi rà code đã được sửa ở branch `feature/SCRUM-32-Validation-Hardening`:

| Vấn đề | Cách sửa |
|---|---|
| Mã OTP trả thẳng trong response (`devOtp`) trên mọi môi trường, ai biết số điện thoại / email của người khác cũng đặt lại được mật khẩu của họ | Chỉ trả khi bật `Auth:ExposeDevOtp` (chỉ Development) |
| Quên mật khẩu báo 404 khi không có tài khoản (dò được số / email đã đăng ký) | Luôn trả 200 cùng một câu |
| `verify-otp` làm mã quên mật khẩu hết hiệu lực, `reset-password` sau đó luôn báo sai mã | `verify-otp` chỉ kiểm tra mã quên mật khẩu, không tiêu mã |
| Email không được xác thực; đăng nhập Google / Facebook tự liên kết vào tài khoản có email trùng (chiếm được tài khoản bằng cách đăng ký trước email của người khác) | Thêm xác thực email bằng OTP (`isEmailVerified`); chỉ tự liên kết với tài khoản đã xác thực email |
| Điểm danh thủ công không giới hạn giờ | Áp cùng khung giờ với quét QR |
| `register-admin` và API `/api/accounts` của Admin kiểm tra lỏng, thông báo tiếng Anh, `DELETE` xóa hẳn | Dùng chung luật với `register`, thông báo tiếng Việt, xóa mềm |
| Lỗi 500 trả nguyên nội dung exception | Trả câu chung, ghi log |
| `PUT /api/auth/me` không giới hạn họ tên, không kiểm tra link ảnh | Họ tên ≤ 100 ký tự, ảnh phải là link http/https |
| Tạo đội không giới hạn độ dài | Tên ≤ 100, mô tả ≤ 1000 ký tự |

Còn lại:
1. **Chưa có cổng SMS:** OTP số điện thoại chưa thật sự được gửi. Khi `Auth:ExposeDevOtp` tắt (server thật), chức năng quên mật khẩu và xác thực số điện thoại chưa dùng được cho tới khi tích hợp nhà cung cấp SMS.
2. **Gửi email cần cấu hình SMTP** (`Email__...`), chưa cấu hình thì `me/email/send-otp` trả 503.
