# Hướng dẫn FE: Giữ ca và tiền thuê sân khi gửi form giải

> Cập nhật BE ngày 26/11/2026. Thay cho cách cũ "Admin duyệt xong mới khóa ca" trong `FE_CHON_CA_GIAI_DAU`. Cần migration mới `TournamentCourtRental`.

## 1. Luồng mới

| Bước | Ca sân | Tiền thuê sân (BTC không phải chủ sân) | Lệ phí người chơi |
|---|---|---|---|
| BTC gửi form | Giữ ngay các ca đã chọn (khách khác không đặt được) | Tạm giữ trong ví BTC (giá các ca lúc gửi) | Chưa có |
| Chờ Admin duyệt (tối đa 24h) | Vẫn giữ | Vẫn tạm giữ | Chưa có |
| Admin từ chối / quá 24h / BTC rút form | Trả ca | Hoàn 100% cho BTC | Chưa có |
| Admin duyệt | Vẫn giữ | Vẫn tạm giữ | Người chơi đăng ký: lệ phí tạm giữ trong ví người chơi |
| Đá xong từng ca | Ca đã dùng | Chuyển cho chủ sân, trừ 5% phí nền tảng | Vẫn tạm giữ |
| Nhập tỉ số chung kết (kết thúc sớm) | BTC không phải chủ sân: **không trả** ca thuê chưa đá, ca vẫn giữ cho giải. Giải chủ sân tự tổ chức: trả ca chưa đá cho khách đặt | Ca chưa đá: **không hoàn**, chuyển chủ sân khi ca qua giờ (trừ 5%) | Chuyển cho BTC, trừ 5% phí nền tảng |
| BTC tự hủy giải sau duyệt | Trả ca chưa đá | Hoàn BTC theo mốc hủy đặt sân, phần còn lại về chủ sân (trừ 5%) | Hoàn 100% cho người chơi |
| Hủy vì thiếu người (BTC chọn `CANCEL` hoặc quá hạn quyết định, hệ thống tự hủy) | Trả ca chưa đá | Hoàn BTC theo mốc hủy đặt sân nhưng **tối thiểu 50%**, phần còn lại về chủ sân (trừ 5%) | Hoàn 100% cho người chơi |
| Chủ sân tự trả ca (court-blocks/release) | Trả ca đó | Hoàn 100% tiền ca đó cho BTC | Không đổi |

**Mốc hủy đặt sân** (tính tới giờ bắt đầu từng ca): từ 7 ngày hoàn 100%; 3 đến dưới 7 ngày hoàn 80%; 48 giờ đến dưới 3 ngày hoàn 50%; dưới 48 giờ không hoàn.

**Chủ sân tự tổ chức tại sân mình:** vẫn giữ ca, không giữ tiền thuê.

## 2. Quy tắc khi gửi form

- Ca đầu tiên được chọn phải cách lúc gửi **ít nhất 96 giờ (4 ngày)**: 24h chờ duyệt + ít nhất 24h nhận đăng ký + 24h BTC quyết định khi thiếu người + 24h chuẩn bị. FE chặn ngày trước hôm nay + 4; trong ngày hôm nay + 4, ca nào chưa đủ 96 giờ thì API `court-availability` trả `reason` "Quá gần" (cập nhật 01/12/2026, trước đây 48 giờ).
- Mỗi BTC có **tối đa 2 giải đang chờ duyệt**.
- Ví BTC phải đủ tiền thuê các ca đã chọn (BTC không phải chủ sân).
- Admin phải duyệt trong **24 giờ**; quá hạn giải tự bị từ chối, trả ca, hoàn tiền.

## 3. Form tạo giải: POST /api/v1/tournaments

Body như cũ, mỗi dòng `requestedSchedule` gửi `courtSlotIds` (xem `FE_CHON_CA_GIAI_DAU`).

**FE nên hiện trước khi gửi:** tổng tiền thuê = tổng `price` các ca đã tick (lấy từ API lịch `availability`), và số dư ví hiện tại. Ghi chú: "Tiền thuê sân sẽ được tạm giữ, hoàn 100% nếu giải không được duyệt".

Response 201 `data` có thêm:

| Trường | Mô tả |
|---|---|
| `heldSlots` | Số ca đã giữ |
| `courtRentHeld` | Tiền thuê đang tạm giữ (0 nếu BTC là chủ sân) |
| `approvalDeadline` | Hạn Admin duyệt (giờ VN) |

### Lỗi mới khi gửi form

| Status | Message (rút gọn) | FE nên làm |
|---|---|---|
| 400 | Ca ... quá gần: ca thi đấu phải cách lúc gửi ít nhất 96 giờ | Không cho chọn ca trong 96 giờ tới |
| 400 | Bạn đang có N giải chờ duyệt (tối đa 2)... | Dẫn tới danh sách giải chờ duyệt để rút bớt |
| 400 | Số dư không đủ để giữ tiền thuê N ca sân (cần ..., số dư ...) | Dẫn tới nạp Điểm |
| 409 | N ca vừa có người đặt hoặc đang được giữ, chưa gửi giải... | Tải lại lịch, chọn ca khác; `data.conflicts` có danh sách ca |
| 400 | Ca ... không còn trống / không nằm trong buổi ... | Như cũ |

## 4. BTC rút form: POST /api/v1/tournaments/{id}/withdraw-request (mới)

- Chỉ BTC của giải, khi giải đang chờ duyệt.
- 200: "Đã rút yêu cầu tổ chức giải. Đã trả N ca sân, hoàn X Điểm tiền thuê sân về ví." `data`: `releasedSlots`, `refundedCourtRent`.
- 403 người khác gọi; 400 giải không còn chờ duyệt.
- **FE:** nút "Rút yêu cầu" ở màn giải của tôi khi `approvalStatus` = `PENDING_ADMIN`.

## 5. Chi tiết giải: GET /api/v1/tournaments/{id}

Thêm:

| Trường | Mô tả |
|---|---|
| `approvalDeadline` | Hạn Admin duyệt; hiện đồng hồ đếm ngược khi giải chờ duyệt |
| `courtRentHeld` | Tiền thuê sân BTC đang bị tạm giữ (chưa chốt) |

## 6. Admin

### Duyệt / từ chối

- `PATCH /api/v1/admin/tournaments/{id}/approve`: ca đã giữ từ lúc gửi nên `courtReservation.conflicts` thường rỗng. Quá hạn 24h thì 400 "Đã quá hạn duyệt 24 giờ...".
- `PATCH /api/v1/admin/tournaments/{id}/reject`: tự trả ca và hoàn 100% tiền thuê cho BTC.
- Danh sách giải Admin (`GET /api/v1/admin/tournaments`) có thêm `approvalDeadline`: **hiện đồng hồ đếm ngược 24h**, sắp xếp giải sắp hết hạn lên đầu.

### Giải quá ngày kết thúc chưa có kết quả

- Quá ngày kết thúc 24h mà chưa nhập chung kết: BTC nhận thông báo nhắc.
- Quá 48h: giải có `awaitingAdminSettlementAt` khác null (trong danh sách Admin), các ca còn giữ được trả, tiền thuê ca đã qua về chủ sân. Admin nhận thông báo.
- Admin chốt: `POST /api/v1/admin/tournaments/{id}/settle-overdue`, body `{ "action": "PAY_ORGANIZER" | "REFUND_PLAYERS", "note": "..." }`
  - `PAY_ORGANIZER`: chuyển lệ phí cho BTC (trừ 5%), giải `FINISHED`.
  - `REFUND_PLAYERS`: hoàn 100% lệ phí người chơi, giải `CANCELLED`.
  - 400 nếu giải không ở trạng thái chờ Admin chốt.
- **FE Admin:** tab / bộ lọc "Giải chờ chốt" (có `awaitingAdminSettlementAt`), 2 nút tương ứng 2 action.

## 7. Thông báo mới (SignalR + trong app)

| Người nhận | Tiêu đề | Khi nào |
|---|---|---|
| BTC | Yêu cầu tổ chức giải đã hết hạn | Quá 24h Admin chưa duyệt (kèm số ca trả, tiền hoàn) |
| BTC | Yêu cầu tổ chức giải bị từ chối | Admin từ chối (kèm số ca trả, tiền hoàn) |
| Chủ sân | Có giải đấu đăng ký tổ chức tại cơ sở của bạn | BTC gửi form (kèm tiền thuê tạm giữ) |
| Admin | Có giải đấu chờ duyệt | BTC gửi form (kèm hạn duyệt) |
| BTC | Giải đấu đã tự hủy do thiếu người | Hệ thống tự hủy khi BTC không quyết định trong 24h (kèm tiền thuê sân được hoàn) |
| Chủ sân | Giải đấu tại cơ sở của bạn đã hủy do thiếu người | Hủy vì thiếu người, BTC không phải chủ sân (kèm số ca mở lại, tiền thuê nhận được) |
| BTC | Giải đã quá ngày kết thúc | Quá ngày kết thúc 24h |
| Admin, BTC | Giải quá hạn chưa kết thúc cần xử lý / Giải đã chuyển cho Quản trị viên xử lý | Quá ngày kết thúc 48h |
| BTC hoặc người chơi | Giải đã được chốt / Giải đã bị hủy, hoàn lệ phí | Admin chốt giải quá hạn |

## 8. Lịch sử ví

Giao dịch tiền thuê sân có `referenceId` = id giải và `status` riêng để FE hiển thị đúng nhãn:

| status | type | Ý nghĩa | Ví |
|---|---|---|---|
| `TOURNAMENT_RENT` | FREEZE | Tạm giữ tiền thuê sân khi gửi form | BTC |
| `TOURNAMENT_RENT` | RELEASE | Tiền thuê chuyển cho chủ sân | BTC |
| `TOURNAMENT_RENT_REFUND` | REFUND | Hoàn tiền thuê sân | BTC |
| `TOURNAMENT_RENT_EARNING` | DEPOSIT | Nhận tiền thuê sân giải (đã trừ phí) | Chủ sân |

## 9. Checklist FE

- Form tạo giải: chặn ca trong 96 giờ tới; hiện tổng tiền thuê sẽ tạm giữ và số dư; xử lý lỗi 400 / 409 ở mục 3.
- Màn giải của tôi (BTC): đồng hồ hạn duyệt, nút "Rút yêu cầu", hiện `courtRentHeld`.
- Màn Admin: đồng hồ 24h, sắp xếp theo hạn; tab "Giải chờ chốt" với 2 nút chốt.
- Lịch sử ví: nhãn cho các `status` ở mục 8.
- Bỏ màn giữ ca thủ công của BTC (ca được giữ ngay khi gửi form).
