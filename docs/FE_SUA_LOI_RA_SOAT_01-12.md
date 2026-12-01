# Hướng dẫn FE: Sửa lỗi sau rà soát API ngày 01/12

> BE cập nhật ngày 01/12/2026, nhánh `feature/SCRUM-40-Fix-LFG-Cancel-Booking`.
> **Không có migration. Không đổi URL API, không xóa trường cũ.** Chỉ thêm 2 lỗi mới ở API giữ chỗ và 1 lỗi mới khi đội đăng ký giải.

## 1. Tóm tắt

| # | Lỗi | BE đã sửa | FE cần làm |
|---|---|---|---|
| 1 | Mật khẩu băm SHA-256 không salt (lộ DB là dò ra mật khẩu rất nhanh) | Băm PBKDF2 có salt; mật khẩu cũ vẫn đăng nhập được và tự băm lại | Không cần làm gì |
| 2 | Hủy đơn nhiều ca liền nhau thì sân còn 1 ca dài giá cộng dồn (vd 17:00–21:00, giá gấp đôi) | Hủy đơn thì tách lại đúng các ca ban đầu | Tải lại lịch sân sau khi hủy, không đặt lại bằng `courtSlotId` của đơn đã hủy (mục 2.2) |
| 3 | Giữ chỗ tạm không giới hạn: không cần tiền, không giới hạn số ca, gia hạn mãi được | Tối đa 24 ca mỗi lần; số dư phải đủ trả phần của người giữ | Xử lý lỗi thiếu tiền ở bước giữ chỗ, chặn chọn quá 24 ca (mục 2.3) |
| 4 | Một người được đăng ký cho 2 đội trong cùng một bảng đấu | Chặn khi đội đăng ký | Hiện `message` lỗi (mục 2.4) |

---

## 2. Chi tiết

### 2.1 Mật khẩu (không đổi API)

- Mật khẩu mới (đăng ký, đổi, đặt lại, đặt mật khẩu cho tài khoản Google / Facebook, Admin tạo tài khoản) băm bằng PBKDF2: HMAC-SHA512, 100.000 vòng, salt ngẫu nhiên. Code: `Helpers/PasswordHashing.cs`.
- Tài khoản cũ (SHA-256) vẫn đăng nhập bình thường. Lần đăng nhập đúng đầu tiên sẽ tự băm lại bằng PBKDF2.
- Tài khoản chưa đăng nhập lại thì vẫn giữ mã băm cũ tới lần đăng nhập đó. Dữ liệu demo (`DemoDataSeedService`) vẫn tạo mã băm cũ, vẫn đăng nhập được.
- **FE: không cần làm gì.**

### 2.2 Hủy đơn nhiều ca liền nhau

Khi đặt nhiều ca liền nhau trên 1 sân con, BE gộp thành 1 ca dài, 1 đơn, 1 QR (như cũ).

**Trước đây**, hủy đơn thì ca dài vẫn giữ nguyên. Ví dụ đặt 17:00–19:00 + 19:00–21:00 rồi hủy: sân còn đúng 1 ca 17:00–21:00, giá bằng tổng 2 ca. Khách muốn đặt 2 tiếng không đặt được.

**Bây giờ**, hủy đơn thì tách lại đúng các ca ban đầu, giữ giờ và giá cũ:

- Lịch sân có lại 2 ca: 17:00–19:00 (`courtSlotId` **mới**) và 19:00–21:00 (`courtSlotId` cũ của ca đó).
- Trạng thái các ca tách ra theo luồng hủy: `Available`. Nếu chủ sân / Admin chọn khóa ca (`lockSlotAfterCancel = true`) thì là `Maintenance`.
- Ca dài cũ bị xóa mềm nhưng đơn đã hủy vẫn trỏ tới nó. Chi tiết đơn và lịch sử vẫn hiện đủ giờ 17:00–21:00, số tiền giữ nguyên.

Áp dụng cho mọi luồng hủy:

- Khách hủy đơn, hủy gói định kỳ.
- Chủ sân hủy. Admin hủy (gồm Admin khóa cơ sở có hủy đơn, Admin hủy kèo).
- Đơn chia tiền hết hạn góp.
- Chủ kèo hủy kèo LFG, kèo không đủ người tới mốc chốt.
- Xử khiếu nại có hoàn tiền cho đơn chưa chơi.

Sửa thêm trong cùng chỗ: xử khiếu nại cho đơn **đã hủy từ trước** không còn đổi trạng thái ca nếu ca đó đã được người khác đặt lại. Trước đây có thể mở nhầm ca đang có đơn của người khác.

**FE cần làm:**

1. Sau khi hủy đơn, tải lại lịch sân (`GET /api/v1/courts/{courtId}/slots`, lịch cơ sở...) hoặc dựa vào SignalR `courtSlotsChanged` (đã có).
2. Không giữ `courtSlotId` của đơn đã hủy để "đặt lại". Ca đó đã bị xóa mềm, đặt bằng id cũ sẽ báo 404. Luôn lấy id từ lịch sân mới.
3. Ca dài bị gộp **trước bản sửa này** (dữ liệu cũ) không tự tách. Chủ sân dùng "Áp dụng lại từ ngày" (`POST /api/v1/courts/{courtId}/slots/regenerate-from`) hoặc xóa ca đó để hệ thống sinh lại.

### 2.3 Giữ chỗ tạm: `POST /api/v1/bookings/hold`

Body như cũ (giống `POST /api/v1/bookings`). Thêm 2 lỗi:

| HTTP | `errorCode` | `message` (ví dụ) | Khi nào |
|---|---|---|---|
| 400 | (không có) | `Mỗi lần giữ chỗ tối đa 24 ca (bạn đang chọn 30 ca).` | Lựa chọn quá 24 ca (tính cả `numberOfSlots`) |
| 400 | `INSUFFICIENT_BALANCE` | `Số dư không đủ để giữ chỗ (cần 250.000 Điểm, hiện có 100.000 Điểm). Vui lòng nạp thêm rồi chọn lại ca.` | Số dư ví nhỏ hơn số tiền cần trả |

`errorDetail` của lỗi thiếu tiền giống hệt lỗi thiếu tiền khi đặt sân:

```json
{ "required": 250000, "balance": 100000, "shortfall": 150000, "minDeposit": 10000, "topUpShortfall": 150000, "topUpFull": 250000 }
```

Số tiền cần được tính như khi đặt sân:

- Có giảm giá gói định kỳ nếu lựa chọn thành gói.
- Trừ voucher nếu body có `voucherId` (chỉ áp dụng cho 1 ca).
- Đơn chia tiền (`participantIds`) chỉ tính phần của người tạo đơn.

Gọi lại để gia hạn cũng kiểm tra số dư.

**FE cần làm:**

1. Thiếu tiền (`INSUFFICIENT_BALANCE`) ở bước giữ chỗ: hiện popup nạp tiền như khi đặt sân thiếu tiền (dùng `errorDetail`). Nạp xong thì gọi lại `hold` rồi mới sang trang thanh toán.
2. Gửi kèm `voucherId` / `participantIds` trong body `hold` nếu người dùng đã chọn, để BE tính đúng số tiền cần.
3. Chặn chọn quá 24 ca trong 1 lần ở màn chọn ca. Vẫn hiện `message` nếu BE trả 400.
4. Lỗi khi gọi lại để gia hạn: dừng đếm ngược, hiện `message`, cho người dùng chọn lại.

### 2.4 Đội đăng ký giải: `POST /api/v1/tournaments/{id}/join?teamId=...`

Bảng đấu theo đội (`PREMADE_TEAMS`): mỗi người chỉ thi đấu cho 1 đội trong một bảng. Nếu đội có thành viên đã ở trong bảng qua đội khác thì trả:

- HTTP 400, `message`: `Mỗi người chỉ thi đấu cho 1 đội trong một bảng đấu. Nguyễn Văn A (đội Rồng Lửa) đã đăng ký bảng đấu này nên đội chưa đăng ký được.`
- Không trừ lệ phí, không tạo vé.

Áp dụng cả khi đăng ký qua lời mời của Ban tổ chức.

**FE cần làm:** hiện `message`. Đội trưởng bỏ người đó khỏi đội hoặc dùng đội khác.

---

## 3. Kiểm thử BE

- Test mới: `SEP490_SPORTNEXUS.Tests/ReviewFix0112Tests.cs`.
  - 4 test băm mật khẩu không cần database: đã chạy, qua.
  - 10 test cần PostgreSQL test (đăng nhập nâng cấp mã băm, tách ca khi hủy / chủ sân khóa ca, đặt lại ca vừa tách, đơn 1 ca không đổi, giữ chỗ thiếu tiền / chia tiền / quá 24 ca, đội trùng / không trùng thành viên): **chưa chạy**, cần cụm PostgreSQL test cổng 5440 như `SEP490_SPORTNEXUS.Tests/README.md`.
- `SlotHoldTests.cs`: cho người giữ chỗ có số dư 500.000 Điểm (luật mới).

Chạy:

```bash
cd SEP490_SPORTNEXUS.Tests
dotnet test --filter "FullyQualifiedName~ReviewFix0112Tests|FullyQualifiedName~PasswordHashingTests|FullyQualifiedName~SlotHoldTests"
```

## 4. Chưa sửa (đã nêu trong báo cáo rà soát)

- Lời mời góp tiền chưa trả vẫn làm người được mời bị tính là "đã có lịch". Danh sách mời không giới hạn số người.
- Job chốt tiền không kiểm tra lại khiếu nại đang mở sau khi khóa đơn (khoảng chen rất hẹp ở mốc 24 giờ).
- Giới hạn tần suất lấy IP từ `X-Forwarded-For`. Hai request làm mới token cùng lúc đều được cấp token.
- Một số chỗ trong `SYSTEM_OVERVIEW.md` còn lệch code: công thức phí nền tảng, hoàn tiền khi kèo không đủ người, mốc hủy đơn, người chơi rút tiền, tự đăng ký chủ sân, mặc định `BookingSettlementHoldHours`.
