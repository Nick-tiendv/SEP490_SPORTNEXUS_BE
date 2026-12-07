# Tài khoản demo (Demo Seed)

Nguồn: `SEP490_SPORTNEXUS.Services/Implementations/DemoSeed/` (`DemoSeedContent.cs`, `DemoDataSeedService*.cs`).
Chỉ có sau khi đã chạy demo seed (`DemoDataSeedService.SeedAsync`).

- **Mật khẩu chung cho tất cả:** `Demo@123`
- **Đăng nhập bằng:** username, email (`<username>@gmail.com`) hoặc SĐT
- Tất cả tài khoản: đang hoạt động, đã xác thực SĐT + email
- ⭐ = tài khoản gợi ý để demo (seed trả về trong `SampleLogins`)

**Số liệu lấy từ DB ngày 07/12/2026.** Fair Play, Elo, ví sẽ thay đổi khi dùng app (đánh giá, no-show, trận đấu, đặt sân…).

---

## Admin (1)

| Username | SĐT | Họ tên | Fair Play | Ghi chú | Ví khả dụng | Ví tạm giữ |
|---|---|---|---|---|---|---|
| ⭐ admin.demo | 0938000001 | Quản trị viên Demo | 100 | Quản trị hệ thống: duyệt cơ sở, khiếu nại, rút tiền, cài đặt Fair Play / check-in | 0đ | 0đ |

## Chủ sân / Owner (5)

Fair Play = 100. Ngân hàng nhận tiền: Vietcombank, STK `00710000xxxxx`, chủ TK = họ tên viết hoa không dấu.

| Username | SĐT | Họ tên | STK Vietcombank | Cơ sở sở hữu | Ví khả dụng | Ví tạm giữ |
|---|---|---|---|---|---|---|
| ⭐ owner.tuan | 0938100001 | Nguyễn Minh Tuấn | 0071000000001 | TP.HCM: Cầu Lông Tân Định, Pickleball Thảo Điền Club, TT Cầu Lông Bình Thạnh, Pickleball Thủ Đức Riverside | 29.963.175đ | 0đ |
| owner.ha | 0938100002 | Trần Thu Hà | 0071000000002 | TP.HCM: Sân Tennis Phú Thọ · Hà Nội: Cầu Lông Cầu Giấy Star, Sân Tennis Tây Hồ, Pickleball Ba Đình Club, Nhà Thi Đấu Đống Đa | 52.533.750đ | 0đ |
| ⭐ owner.bao | 0938100003 | Lê Quốc Bảo | 0071000000003 | TP.HCM: Sân Bóng Mini Phú Nhuận, Sân Bóng Gò Vấp Arena, Sân Bóng An Lạc | 75.066.000đ | 3.000.000đ |
| owner.lan | 0938100004 | Phạm Ngọc Lan | 0071000000004 | Hà Nội: Sân Bóng Thanh Xuân · Đà Nẵng: Pickleball Sơn Trà Beach, Cầu Lông Hải Châu, Sân Bóng Hòa Cường, Bóng Chuyền Bãi Biển Mỹ Khê (**đang chờ duyệt**) | 46.621.950đ | 0đ |
| owner.long | 0938100005 | Võ Hoàng Long | 0071000000005 | TP.HCM: Sân Bóng Rổ Tân Bình, Nhà Thi Đấu Hiệp Bình · Hà Nội: Sân Bóng Rổ Hoàng Mai | 31.885.800đ | 0đ |

## Người chơi / Player (40)

Fair Play lúc seed: phần lớn 92–99; một số người cố ý thấp (**82** hoặc **74**) để demo cảnh báo / xếp hạng Fair Play.
Khu vực = thành phố người chơi chọn trong sở thích, dùng để gợi ý sân / kèo gần.

| Username | SĐT | Họ tên | Fair Play | Khu vực | Môn · trình độ · Elo · số trận tính Elo | Ví khả dụng | Ví tạm giữ | Ghi chú |
|---|---|---|---|---|---|---|---|---|
| ⭐ khoa.nguyen | 0938200001 | Nguyễn Đăng Khoa | 92 | TP.HCM | Bóng rổ: ADVANCED (Khá) · Elo 1406 · 12 trận | 365.999đ | 0đ | Có TK Techcombank 190338200001, có yêu cầu rút tiền |
| huy.tran | 0938200002 | Trần Gia Huy | 93 | TP.HCM | Tennis: BEGINNER (Mới chơi) · Elo 984 · 1 trận | 670.665đ | 0đ | Có TK Techcombank 190338200002, có yêu cầu rút tiền |
| phuc.le | 0938200003 | Lê Hoàng Phúc | 94 | TP.HCM | Bóng chuyền: BEGINNER (Mới chơi) · Elo 995 · 12 trận<br>Bóng đá: BEGINNER (Mới chơi) · Elo 1048 · 11 trận | 714.002đ | 0đ | |
| nam.pham | 0938200004 | Phạm Hải Nam | 95 | TP.HCM | Tennis: BEGINNER (Mới chơi) · Elo 1031 · 11 trận | 682.330đ | 0đ | |
| minh.vo | 0938200005 | Võ Nhật Minh | **82** | TP.HCM | Bóng rổ: ADVANCED (Khá) · Elo 1446 · 7 trận<br>Bóng đá: ADVANCED (Khá) · Elo 1453 · 4 trận<br>Tennis: BEGINNER (Mới chơi) · Elo 1010 · 4 trận | 655.002đ | 0đ | Fair Play thấp |
| duc.dang | 0938200006 | Đặng Anh Đức | 97 | TP.HCM | Bóng rổ: INTERMEDIATE (Trung bình) · Elo 1223 · 5 trận<br>Bóng đá: PROFESSIONAL (Chuyên nghiệp) · Elo 1651 · 1 trận<br>Tennis: ADVANCED (Khá) · Elo 1390 · 8 trận | 986.002đ | 0đ | |
| thanh.bui | 0938200007 | Bùi Tiến Thành | 98 | TP.HCM | Bóng chuyền: BEGINNER (Mới chơi) · Elo 1033 · 0 trận<br>Pickleball: BEGINNER (Mới chơi) · Elo 1059 · 6 trận | 681.329đ | 100.000đ | |
| quang.do | 0938200008 | Đỗ Minh Quang | **74** | TP.HCM | Bóng chuyền: BEGINNER (Mới chơi) · Elo 986 · 9 trận<br>Bóng rổ: BEGINNER (Mới chơi) · Elo 994 · 2 trận | 702.333đ | 0đ | Fair Play thấp nhất |
| tung.ho | 0938200009 | Hồ Sơn Tùng | 92 | TP.HCM | Bóng chuyền: BEGINNER (Mới chơi) · Elo 982 · 5 trận | 658.003đ | 200.000đ | |
| hieu.ngo | 0938200010 | Ngô Trung Hiếu | 93 | TP.HCM | Bóng rổ: INTERMEDIATE (Trung bình) · Elo 1226 · 12 trận<br>Cầu lông: INTERMEDIATE (Trung bình) · Elo 1235 · 5 trận<br>Pickleball: INTERMEDIATE (Trung bình) · Elo 1202 · 2 trận | 653.666đ | 600.000đ | |
| vinh.duong | 0938200011 | Dương Quang Vinh | 94 | TP.HCM | Bóng rổ: BEGINNER (Mới chơi) · Elo 971 · 4 trận<br>Pickleball: INTERMEDIATE (Trung bình) · Elo 1267 · 2 trận | 956.667đ | 200.000đ | |
| kien.ly | 0938200012 | Lý Trung Kiên | 95 | TP.HCM | Bóng rổ: BEGINNER (Mới chơi) · Elo 1021 · 2 trận<br>Cầu lông: PROFESSIONAL (Chuyên nghiệp) · Elo 1606 · 5 trận<br>Tennis: INTERMEDIATE (Trung bình) · Elo 1235 · 4 trận | 749.667đ | 0đ | |
| long.mai | 0938200013 | Mai Thành Long | 96 | Hà Nội | Bóng đá: BEGINNER (Mới chơi) · Elo 1054 · 12 trận<br>Cầu lông: ADVANCED (Khá) · Elo 1399 · 6 trận<br>Tennis: ADVANCED (Khá) · Elo 1445 · 9 trận | 1.140.000đ | 150.000đ | |
| son.truong | 0938200014 | Trương Hoài Sơn | **82** | Hà Nội | Bóng chuyền: ADVANCED (Khá) · Elo 1429 · 1 trận<br>Bóng rổ: ADVANCED (Khá) · Elo 1447 · 7 trận | 676.334đ | 150.000đ | Fair Play thấp |
| an.phan | 0938200015 | Phan Thiên Ân | 98 | Hà Nội | Bóng đá: ADVANCED (Khá) · Elo 1414 · 1 trận<br>Cầu lông: ADVANCED (Khá) · Elo 1298 · 1 trận<br>Pickleball: INTERMEDIATE (Trung bình) · Elo 1238 · 5 trận<br>Tennis: ADVANCED (Khá) · Elo 1442 · 5 trận | 915.668đ | 150.000đ | |
| tai.huynh | 0938200016 | Huỳnh Tấn Tài | 99 | Hà Nội | Bóng chuyền: BEGINNER (Mới chơi) · Elo 976 · 8 trận<br>Bóng rổ: PROFESSIONAL (Chuyên nghiệp) · Elo 1613 · 5 trận<br>Cầu lông: ADVANCED (Khá) · Elo 1394 · 1 trận | 871.665đ | 0đ | |
| dat.vu | 0938200017 | Vũ Tiến Đạt | 92 | Hà Nội | Bóng chuyền: PROFESSIONAL (Chuyên nghiệp) · Elo 1581 · 7 trận<br>Bóng đá: INTERMEDIATE (Trung bình) · Elo 1240 · 1 trận<br>Cầu lông: ADVANCED (Khá) · Elo 1434 · 6 trận | 1.194.335đ | 150.000đ | |
| loc.chau | 0938200018 | Châu Phước Lộc | 93 | Đà Nẵng | Cầu lông: PROFESSIONAL (Chuyên nghiệp) · Elo 1619 · 12 trận | 656.000đ | 0đ | |
| hung.lam | 0938200019 | Lâm Quốc Hưng | 94 | Đà Nẵng | Pickleball: INTERMEDIATE (Trung bình) · Elo 1249 · 11 trận | 663.668đ | 0đ | |
| tri.kieu | 0938200020 | Kiều Minh Trí | 95 | Đà Nẵng | Cầu lông: BEGINNER (Mới chơi) · Elo 1012 · 2 trận | 672.999đ | 0đ | |
| bach.ta | 0938200021 | Tạ Xuân Bách | **74** | TP.HCM | Bóng chuyền: ADVANCED (Khá) · Elo 1414 · 7 trận<br>Bóng rổ: INTERMEDIATE (Trung bình) · Elo 1180 · 11 trận<br>Bóng đá: ADVANCED (Khá) · Elo 1379 · 2 trận | 704.667đ | 800.000đ | Fair Play thấp nhất |
| phong.cao | 0938200022 | Cao Thanh Phong | 97 | TP.HCM | Bóng chuyền: ADVANCED (Khá) · Elo 1454 · 3 trận<br>Bóng đá: INTERMEDIATE (Trung bình) · Elo 1179 · 4 trận<br>Cầu lông: ADVANCED (Khá) · Elo 1395 · 8 trận | 696.668đ | 0đ | |
| ⭐ linh.nguyen | 0938300001 | Nguyễn Khánh Linh | **82** | TP.HCM | Bóng chuyền: BEGINNER (Mới chơi) · Elo 978 · 12 trận<br>Bóng đá: ADVANCED (Khá) · Elo 1444 · 7 trận<br>Tennis: ADVANCED (Khá) · Elo 1376 · 3 trận | 455.665đ | 300.000đ | Fair Play thấp; có TK Techcombank 190338300001, có yêu cầu rút tiền |
| trang.tran | 0938300002 | Trần Thu Trang | 99 | TP.HCM | Bóng chuyền: BEGINNER (Mới chơi) · Elo 1067 · 11 trận<br>Bóng đá: BEGINNER (Mới chơi) · Elo 1040 · 12 trận | 660.333đ | 0đ | |
| mai.le | 0938300003 | Lê Ngọc Mai | 92 | TP.HCM | Bóng chuyền: BEGINNER (Mới chơi) · Elo 1056 · 13 trận<br>Bóng rổ: ADVANCED (Khá) · Elo 1445 · 11 trận<br>Pickleball: PROFESSIONAL (Chuyên nghiệp) · Elo 1612 · 11 trận | 775.001đ | 100.000đ | |
| vy.pham | 0938300004 | Phạm Tường Vy | 93 | TP.HCM | Pickleball: INTERMEDIATE (Trung bình) · Elo 1202 · 12 trận | 705.668đ | 0đ | |
| ngoc.hoang | 0938300005 | Hoàng Bảo Ngọc | 94 | TP.HCM | Bóng đá: INTERMEDIATE (Trung bình) · Elo 1183 · 9 trận<br>Cầu lông: ADVANCED (Khá) · Elo 1444 · 2 trận<br>Pickleball: INTERMEDIATE (Trung bình) · Elo 1249 · 6 trận | 650.668đ | 0đ | |
| thao.vo | 0938300006 | Võ Phương Thảo | 95 | TP.HCM | Cầu lông: INTERMEDIATE (Trung bình) · Elo 1176 · 7 trận | 740.334đ | 500.000đ | |
| anh.dang | 0938300007 | Đặng Quỳnh Anh | 96 | TP.HCM | Cầu lông: ADVANCED (Khá) · Elo 1400 · 0 trận<br>Pickleball: ADVANCED (Khá) · Elo 1390 · 12 trận | 826.000đ | 500.000đ | |
| ha.bui | 0938300008 | Bùi Thanh Hà | 97 | TP.HCM | Bóng chuyền: ADVANCED (Khá) · Elo 1375 · 9 trận<br>Cầu lông: ADVANCED (Khá) · Elo 1422 · 4 trận | 692.999đ | 100.000đ | |
| chi.do | 0938300009 | Đỗ Linh Chi | 98 | TP.HCM | Bóng chuyền: BEGINNER (Mới chơi) · Elo 982 · 13 trận<br>Cầu lông: ADVANCED (Khá) · Elo 1407 · 10 trận | 702.334đ | 0đ | |
| huong.ngo | 0938300010 | Ngô Thu Hương | **82** | TP.HCM | Bóng đá: ADVANCED (Khá) · Elo 1371 · 3 trận<br>Cầu lông: ADVANCED (Khá) · Elo 1416 · 1 trận<br>Pickleball: BEGINNER (Mới chơi) · Elo 1041 · 12 trận | 743.998đ | 0đ | Fair Play thấp |
| yen.duong | 0938300011 | Dương Hải Yến | 92 | Hà Nội | Tennis: INTERMEDIATE (Trung bình) · Elo 1201 · 7 trận | 657.667đ | 0đ | |
| nhi.ly | 0938300012 | Lý Tuyết Nhi | **74** | Hà Nội | Bóng rổ: INTERMEDIATE (Trung bình) · Elo 1223 · 13 trận<br>Cầu lông: PROFESSIONAL (Chuyên nghiệp) · Elo 1604 · 3 trận | 657.002đ | 0đ | Fair Play thấp nhất |
| my.truong | 0938300013 | Trương Diễm My | 94 | Hà Nội | Cầu lông: INTERMEDIATE (Trung bình) · Elo 1212 · 11 trận<br>Tennis: BEGINNER (Mới chơi) · Elo 1026 · 2 trận | 1.503.665đ | 0đ | |
| tam.phan | 0938300014 | Phan Minh Tâm | 95 | Hà Nội | Cầu lông: INTERMEDIATE (Trung bình) · Elo 1266 · 13 trận<br>Tennis: BEGINNER (Mới chơi) · Elo 1004 · 6 trận | 778.997đ | 0đ | |
| giang.huynh | 0938300015 | Huỳnh Trà Giang | 96 | Hà Nội | Bóng rổ: BEGINNER (Mới chơi) · Elo 1059 · 9 trận<br>Cầu lông: BEGINNER (Mới chơi) · Elo 1004 · 3 trận<br>Tennis: ADVANCED (Khá) · Elo 1393 · 1 trận | 786.667đ | 0đ | |
| thu.vu | 0938300016 | Vũ Hoài Thu | 97 | Đà Nẵng | Pickleball: PROFESSIONAL (Chuyên nghiệp) · Elo 1620 · 9 trận | 737.335đ | 0đ | |
| loan.chau | 0938300017 | Châu Kim Loan | 98 | Đà Nẵng | Bóng đá: BEGINNER (Mới chơi) · Elo 1009 · 0 trận | 691.335đ | 0đ | |
| uyen.lam | 0938300018 | Lâm Tú Uyên | 99 | Đà Nẵng | Bóng đá: ADVANCED (Khá) · Elo 1456 · 11 trận<br>Cầu lông: INTERMEDIATE (Trung bình) · Elo 1212 · 13 trận<br>Pickleball: PROFESSIONAL (Chuyên nghiệp) · Elo 1584 · 11 trận | 883.663đ | 0đ | |

### Cách đọc cột môn chơi / Elo

- **Trình độ:** BEGINNER (Mới chơi) · INTERMEDIATE (Trung bình) · ADVANCED (Khá) · PROFESSIONAL (Chuyên nghiệp)
- **Elo khởi đầu theo trình độ:** 1000 / 1200 / 1400 / 1600, seed cộng thêm ngẫu nhiên từ −30 đến +69
- **Số trận tính Elo:** dưới 10 trận là Elo tạm thời (provisional), còn dao động mạnh
- Nguồn: bảng `UserSportProfiles` (trình độ) và `SportRatings` (Elo cá nhân)

### Ví

- **Ví khả dụng:** số dư dùng được (`Wallets.Balance`)
- **Ví tạm giữ:** tiền đang bị giữ, ví dụ cọc kèo, đăng ký giải, yêu cầu rút tiền chờ duyệt (`Wallets.FrozenBalance`)
- Admin không có số dư. Chủ sân có doanh thu từ lịch sử đặt sân 45 ngày của seed.
