# Tài khoản & dữ liệu test cho Frontend

Dữ liệu test trên DB Neon dùng chung (Render và local). **Không có dữ liệu liên quan tới tiền**: ví đều 0đ, chưa có đơn đặt sân, kèo, đánh giá, nạp / rút tiền.

**Mật khẩu chung cho mọi tài khoản dưới đây:** `Sn@IVI6oVE19`

Đăng nhập: `POST /api/auth/login` với `username` là tên đăng nhập, email hoặc số điện thoại. Email có dạng `<username>@sportnexus.test`.

## Admin

Dùng tài khoản Admin sẵn có của nhóm (`admin1`, `admin2`).

## Chủ sân

| Username | Họ tên | SĐT | eKYC | Cơ sở |
|---|---|---|---|---|
| `owner.minhquan` | Nguyễn Minh Quân | 0978781947 | APPROVED | SportNexus Arena Quận 1 (ACTIVE); Sân Bóng Phú Mỹ Hưng (ACTIVE); Sân Tennis Tân Bình (REJECTED) |
| `owner.thuha` | Trần Thu Hà | 0986568727 | APPROVED | Thủ Đức Sports Hub (ACTIVE); Sân Bình Thạnh Center (LOCKED) |
| `owner.ducthinh` | Lê Đức Thịnh | 0902229164 | APPROVED | Hà Nội Badminton Center (ACTIVE); Gò Vấp Pickleball Club (PENDING) |
| `owner.baongoc` | Phạm Bảo Ngọc | 0958644035 | PENDING | — |
| `owner.vankhoa` | Võ Văn Khoa | 0938638457 | REJECTED | — |

eKYC: APPROVED = tạo được cơ sở; PENDING = đang chờ Admin duyệt; REJECTED = bị từ chối (có lý do), có thể gửi lại.

## Người chơi

| Username | Họ tên | SĐT | Fair Play | Ghi chú |
|---|---|---|---|---|
| `player.an01` | Nguyễn An | 0931681036 | 100.00 |  |
| `player.binh02` | Trần Bình | 0917931540 | 100.00 |  |
| `player.chau03` | Lê Châu | 0905364150 | 100.00 |  |
| `player.dung04` | Phạm Dũng | 0988724908 | 100.00 |  |
| `player.giang05` | Hoàng Giang | 0995988467 | 100.00 | chưa chọn môn yêu thích |
| `player.hai06` | Huỳnh Hải | 0945242452 | 100.00 |  |
| `player.huong07` | Phan Hương | 0970269082 | 100.00 |  |
| `player.khanh08` | Vũ Khánh | 0974328952 | 100.00 |  |
| `player.linh09` | Đặng Linh | 0964218768 | 100.00 |  |
| `player.long10` | Bùi Long | 0906476923 | 100.00 | chưa chọn môn yêu thích |
| `player.mai11` | Nguyễn Mai | 0951867774 | 100.00 |  |
| `player.nam12` | Trần Nam | 0958432799 | 100.00 |  |
| `player.ngan13` | Lê Ngân | 0922366141 | 100.00 |  |
| `player.phuc14` | Phạm Phúc | 0918166006 | 100.00 |  |
| `player.quynh15` | Hoàng Quỳnh | 0972425565 | 35.00 | điểm Fair Play 40 (dưới ngưỡng 50, không nhận được suất) |
| `player.son16` | Huỳnh Sơn | 0992806719 | 40.00 | điểm Fair Play 40 (dưới ngưỡng 50, không nhận được suất) |
| `player.tam17` | Phan Tâm | 0913441126 | 100.00 | bị cấm nhận suất ghép kèo 30 ngày |
| `player.thao18` | Vũ Thảo | 0988694792 | 100.00 | TÀI KHOẢN BỊ KHÓA (không đăng nhập được) |
| `player.tuan19` | Đặng Tuấn | 0906916120 | 100.00 | chưa xác thực số điện thoại |
| `player.vy20` | Bùi Vy | 0995480068 | 100.00 | chưa xác thực số điện thoại |

## Dữ liệu đã tạo

| Nhóm | Nội dung |
|---|---|
| Môn thể thao | Cầu lông, Bóng đá, Pickleball, Tennis, Bóng rổ, Bóng chuyền |
| Tiện ích | 8 tiện ích (wifi, gửi xe, phòng tắm, nước uống, thuê dụng cụ, đèn đêm, căng tin, máy lạnh) |
| Cơ sở | 4 hoạt động (Quận 1, Quận 7, Thủ Đức, Hà Nội), 1 bị Admin khóa (Bình Thạnh), 1 chờ duyệt (Gò Vấp), 1 bị từ chối (Tân Bình). Mô tả cơ sở test có chữ `[TEST]` |
| Sân con | 14 sân; Phú Mỹ Hưng có 1 sân bóng rổ đang bảo trì, Thủ Đức có 1 sân bóng chuyền ngưng hoạt động |
| Ca sân | 18/10 – 20/10/2026, 6h–22h, mỗi ngày 176 ca; giờ vàng 17h–21h giá cao hơn ~30%; 2 ca bảo trì. Chủ sân tự sinh thêm ngày bằng `POST /api/v1/facilities/{id}/slots/generate` |
| Đội | Smash Brothers, Phú Mỹ Hưng FC, Pickle Rockers, Thủ Đức Warriors, Hà Nội Shuttlers, Đôi Song Kiếm; có lời mời đang chờ / đã từ chối / đã hủy |
| Giải đấu (miễn phí) | Cầu lông Mùa Thu (OPEN: đơn nam, đôi cố định, bốc thăm đôi); Thủ Đức Open Tennis (IN_PROGRESS, đã xong vòng 1); Pickleball Cup Quận 1 (FINISHED); Cầu lông Hà Nội mở rộng (CANCELLED); Bóng đá phong trào Quận 7 (bị Admin khóa) |
| Cộng đồng | 10 bài viết, 35 bình luận (có trả lời lồng), 53 lượt thích |
| Khiếu nại | 8 đơn: cơ sở (PENDING, OWNER_RESPONDED), người chơi (RESOLVED_NO_REFUND, REJECTED, WITHDRAWN), bài viết (PENDING, REJECTED) |
| Gói đẩy tin | 4 gói (1 gói ngừng bán), chưa ai mua |
| Thông báo hệ thống | 1 đã gửi cho người chơi test, 1 hẹn gửi |

Ngưỡng điểm Fair Play để nhận suất ghép kèo mặc định là 50.
