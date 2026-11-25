# Dữ liệu mẫu (seed) SportNexus

Seeder nằm trong BE: `SEP490_SPORTNEXUS.Services/Implementations/DemoSeed/` và được gọi qua API `POST /api/v1/seeder/run`.

## Chạy seed

1. Chạy BE ở môi trường **Development** (API seeder trả 404 ở môi trường khác), ví dụ `dotnet run --project SEP490_SPORTNEXUS_BE`.
2. Đăng nhập bằng một tài khoản **Admin** để lấy token.
3. Chạy thử trước. Seeder chạy toàn bộ trong 1 transaction, đối soát ví rồi **rollback**:

   ```
   POST /api/v1/seeder/run?dryRun=true
   Authorization: Bearer <token Admin>
   ```

4. Nếu `walletIssues = 0`, chạy thật:

   ```
   POST /api/v1/seeder/run
   ```

- Kết quả trả về số dòng đã tạo theo từng loại và số ví bị lệch khi đối soát (`walletIssues`, nếu khác 0 thì có chi tiết trong `walletIssueDetails`).
- **Chạy lại không tạo trùng.** Khi đã có tài khoản `owner.tuan@gmail.com`, API trả `409` và không làm gì. Muốn seed lại từ đầu thì cần một database mới (hoặc một branch Neon mới).
- Lỗi giữa chừng sẽ rollback toàn bộ, không để lại dữ liệu dở dang.
- Mọi mốc thời gian được tính theo thời điểm chạy: lịch sử 45 ngày trước, ca sân và đơn sắp tới trong 14 ngày sau. Ngày lễ (Black Friday, Giáng sinh, Tết Dương lịch, Tết Nguyên Đán) lấy theo lần gần nhất sắp tới.

> Lưu ý: `appsettings.Local.json` đang trỏ vào DB Neon dùng chung với BE trên Render. Seed vào đó thì mọi người (cả bản deploy) đều thấy dữ liệu mẫu.

## Tài khoản demo

Mọi tài khoản dùng chung mật khẩu **`Demo@123`**, email có dạng `<username>@gmail.com` (trước đây `@demo.sportnexus.vn`). Lưu ý: đây có thể là hộp thư thật của người khác, mail OTP / quên mật khẩu sẽ gửi tới đó.

| Vai trò | Username | Ghi chú |
|---|---|---|
| Admin | `admin.demo` | Duyệt cơ sở, xử lý khiếu nại, rút tiền |
| Chủ sân | `owner.tuan` | Cầu lông + pickleball ở TP.HCM (Tân Định, Thảo Điền, Bình Thạnh, Thủ Đức) |
| Chủ sân | `owner.ha` | Hà Nội + Tennis Phú Thọ |
| Chủ sân | `owner.bao` | Sân bóng đá mini TP.HCM, Ban tổ chức giải "Phú Nhuận Cup" |
| Chủ sân | `owner.lan` | Đà Nẵng + Sân bóng Thanh Xuân (có 1 cơ sở đang **chờ duyệt**) |
| Chủ sân | `owner.long` | Bóng rổ, bóng chuyền |
| Người chơi | `khoa.nguyen`, `huy.tran`, `linh.nguyen`, … (40 người) | 60% ở TP.HCM, 25% ở Hà Nội, 15% ở Đà Nẵng |

## Dữ liệu được tạo

- **46 tài khoản**: hồ sơ, avatar, môn yêu thích, trình độ, Elo, khu vực, lịch rảnh (đã xong khảo sát).
- **20 cơ sở** (19 đã duyệt, 1 chờ duyệt) ở các phường thật của TP.HCM, Hà Nội và Đà Nẵng (mã phường sau sáp nhập), có tọa độ, tiện ích, nội quy và 4 ảnh đúng môn.
- **84 sân con** cho 6 môn. Có bảng giá giờ vàng (17h–21h) và giá cuối tuần, 9 **đợt giá đặc biệt**. Ca sân 14 ngày tới do chính job tự sinh ca của hệ thống tạo nên đã áp đúng giá.
- **Khoảng 970 đơn đặt sân**: đã chơi và đã chuyển tiền cho chủ sân, đã chơi nhưng còn trong hạn khiếu nại, sắp tới, chia tiền với bạn, người đặt tự hủy theo chính sách hoàn tiền, 3 gói định kỳ 4 buổi.
- **45 kèo LFG**: đã chơi (có đánh giá Fair Play), đang gom người, đã đủ người, cần chủ kèo duyệt, kèo đối kháng 5v5, kèo bị hệ thống hủy và hoàn tiền.
- **10 đội** (bóng đá, pickleball đôi, cầu lông, bóng rổ, bóng chuyền) kèm lời mời vào đội.
- **4 giải đấu (5 bảng)**:
  - Cầu lông đơn nam: đã kết thúc và đã quyết toán lệ phí.
  - "Phú Nhuận Cup": đá xong bán kết, chung kết sắp tới. Có trọng tài, người nhập điểm và **2 khiếu nại kết quả trận** (1 đã chuyển Admin phân xử, 1 đang chờ BTC).
  - Pickleball Thủ Đức Open và Tennis Tây Hồ: đang mở đăng ký.
- **Cộng đồng**: 25 bài viết (có ảnh), khoảng 90 bình luận, khoảng 230 lượt thích. Có bài chia sẻ kèo và bài chia sẻ giải.
- **Ví**: nạp tiền, tạm giữ, chuyển chủ sân, phí nền tảng, hoàn tiền, mua gói đẩy tin, **rút tiền** (chủ sân không mất phí, người chơi mất phí cố định 5.000). Có yêu cầu rút đã xong, đang chờ và bị từ chối. Mọi thay đổi số dư đều có giao dịch tương ứng, đối soát ví khớp.
- **70 đánh giá cơ sở** (có phản hồi của chủ sân), 6 khiếu nại, sản phẩm bán tại quầy, khoảng 450 thông báo.

## Ảnh

- Ảnh lấy từ Unsplash (miễn phí bản quyền). Mình đã xem từng ảnh để chắc ảnh đúng môn: ảnh sân cầu lông cho cơ sở cầu lông, ảnh sân bóng cho sân bóng, v.v.
- Ảnh đã được tải lên Cloudinary của dự án qua `POST /api/v1/uploads/images`. Avatar và logo đội được cắt vuông 512px theo khuôn mặt.
- Danh sách URL nằm trong `DemoSeed/DemoSeedImages.cs`. Muốn thay ảnh thì sửa file này, không cần chạy lại bước upload.
- Ảnh được upload bằng tài khoản kỹ thuật `seed_uploader`. Tài khoản này đã được đặt lại vai trò Player và **bị khóa** (`IsActive = false`) sau khi upload.

## Chưa có trong bộ seed

- Hồ sơ eKYC của chủ sân (vì không có ảnh CCCD phù hợp). Chủ sân demo vẫn quản lý được các cơ sở có sẵn, nhưng muốn **tạo cơ sở mới** thì phải gửi eKYC rồi để Admin duyệt.
- Trợ lý AI, đơn mua sản phẩm tại quầy và voucher không được seed.
