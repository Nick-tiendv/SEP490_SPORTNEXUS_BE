# Ghi chú cho FE: Trọng tài, quyền ghi điểm và chấm Fair Play

> Cập nhật BE ngày 25/11/2026. Không đổi URL, chỉ thêm trường và siết quyền ghi điểm.

## 1. Tóm tắt

| Hạng mục | Kết quả kiểm tra | BE đã làm | FE cần làm |
|---|---|---|---|
| Xếp lịch tự động có chia trọng tài | Đã có từ trước | Không đổi | Đọc thêm `refereesAssigned`, `missingReferee` trong response |
| Quyền ghi điểm trận | Trước đây trọng tài nào của giải cũng ghi được mọi trận; Admin bị chặn | Chỉ BTC, Admin, trọng tài được phân công đúng trận | Dùng `canScore` để ẩn / hiện nút ghi điểm, hiện message khi 403 |
| Danh sách trọng tài của trận | Chưa có trong response | Thêm `officials` vào bracket, court-schedule, chi tiết trận | Hiển thị tên trọng tài |
| Chấm Fair Play sau ca chơi | BE chạy đúng, có test | Không đổi | Hiện message lỗi, gọi đúng URL, lấy `contextId` từ pending-ratings |

## 2. Xếp lịch tự động: POST /api/v1/tournaments/{id}/auto-schedule

Đã kiểm tra, BE có chia trọng tài:

- Sau khi xếp trận vào ca, mỗi trận được gán 1 trọng tài (vai trò REFEREE trong danh sách nhân sự của giải).
- Cách chọn: trọng tài rảnh trong giờ trận, ưu tiên người đang có ít trận nhất, nên số trận chia gần đều.
- Response `data`: `scheduled`, `unscheduled`, `refereesAssigned`, `missingReferee`.
- `message` báo khi giải chưa có trọng tài hoặc có trận chưa tìm được trọng tài rảnh.

Lưu ý: chỉ trận vừa được xếp trong lần gọi đó mới được gán trọng tài. Trận đã có ca từ trước thì BTC phân tay bằng `PUT /api/v1/matches/{id}/officials` với body `{ "staffIds": ["..."] }`.

## 3. Quyền ghi điểm: PUT /api/v1/matches/{id}/score (đã sửa)

Người được ghi điểm:

- Ban tổ chức của giải.
- Admin (trước đây bị chặn, nay đã mở).
- Trọng tài có tài khoản và được phân công đúng trận đó.

Người khác nhận **403** với message:

```
Bạn không có quyền cập nhật điểm cho trận đấu của giải cơ sở này. Chỉ Ban tổ chức, Quản trị viên và trọng tài được phân công trận này mới được ghi điểm.
```

- Trọng tài của giải nhưng không được phân công trận đó: 403.
- Trận chưa phân công trọng tài: chỉ BTC và Admin ghi được.
- Giải đã kết thúc / bị hủy: trọng tài hết quyền, BTC vẫn theo luật cũ.

**FE nên:** ẩn nút ghi điểm khi `canScore = false` (mục 4), và vẫn hiện toast theo `message` khi gặp 403.

## 4. Danh sách trọng tài trong response (đã thêm)

Mỗi trận có thêm `officials` (mảng, rỗng nếu chưa phân công):

| Trường | Mô tả |
|---|---|
| `staffId` | Id nhân sự của giải |
| `fullName` | Họ tên trọng tài |
| `accountId` | Tài khoản SportNexus (null = trọng tài không có tài khoản, không tự ghi điểm được) |

Có ở 3 API:

| API | Vị trí |
|---|---|
| `GET /api/v1/tournaments/{id}/bracket` | Mỗi phần tử trận: `officials` |
| `GET /api/v1/tournaments/{id}/court-schedule` | `data.matches[].officials` |
| `GET /api/v1/matches/{id}` | `data.officials` và thêm `data.canScore` |

`canScore` (chỉ ở chi tiết trận): `true` nếu người đang đăng nhập là BTC, Admin hoặc trọng tài được phân công trận. Chưa đăng nhập thì luôn `false`.

## 5. Chấm Fair Play sau ca chơi

Đã kiểm tra: logic BE đúng, test pass. Mọi trường hợp không chấm được đều trả status + message rõ ràng, nên "bấm không có phản ứng" nhiều khả năng do FE không hiện lỗi hoặc gọi sai URL.

### Endpoint

| Method | URL | Ghi chú |
|---|---|---|
| GET | `/api/v1/fair-play/pending-ratings` | Các trận đang chờ mình chấm, kèm `contextId` và danh sách người chơi (`players[]`) |
| GET | `/api/v1/reviews/fair-play/reasons` | Lý do cho đánh giá 1-2 sao |
| POST | `/api/v1/reviews/fair-play` | Body: `{ revieweeId, contextId, score, comment, reasonId }` |

`contextId` lấy từ pending-ratings: là id thẻ kèo LFG (kèo ghép) hoặc id đơn đặt sân (đơn thường). Không dùng id ca sân hay id khác.

### Điều kiện chấm được và lỗi BE trả

| Điều kiện | Lỗi nếu sai |
|---|---|
| Cả người chấm và người được chấm đều đã check-in tại sân ở ca đó | 403 "Chỉ những người cùng Check-in tại sân mới được đánh giá thái độ nhau!" |
| Từ giờ bắt đầu ca tới 24 giờ sau khi ca kết thúc | 400 "Trận chưa bắt đầu…" / "Đã hết hạn đánh giá cho trận này." |
| Điểm 1-5 | 400 "Điểm đánh giá phải từ 1 đến 5." |
| Chấm 1-2 sao phải có `reasonId`; `reasonId = 4` (Khác) phải có `comment` | 400 |
| Không tự chấm mình | 400 |
| Mỗi người chỉ chấm 1 lần / người / trận | 409 "Bạn đã đánh giá người chơi này trong trận này rồi." |
| `contextId` đúng | 404 "Không tìm thấy trận đấu." |

Thành công: **201** "Đánh giá thành công! Điểm Fair Play của người chơi sẽ được cập nhật khi hết hạn đánh giá của trận." Điểm không đổi ngay mà cộng / trừ một lần khi hết hạn đánh giá.

### FE nên kiểm tra

- Hiện toast theo `message` cho mọi response khác 201 (403, 400, 404, 409).
- Gọi đúng `POST /api/v1/reviews/fair-play` (không phải `/fair-play/...`).
- Chỉ hiện nút chấm cho trận có trong `pending-ratings`; nếu API trả rỗng thì nghĩa là chưa đủ điều kiện (thường do chưa check-in).
- Khi test: cả 2 tài khoản phải được chủ sân quét QR check-in trước.

## 6. Điểm BE chưa xử lý

- `GET /api/v1/tournaments/my-staff-matches` vẫn trả mọi trận của các giải mà tài khoản là trọng tài, chỉ đánh dấu trận được phân công bằng `isAssignedOfficial`. Theo quyền mới, trọng tài chỉ ghi điểm được trận có `isAssignedOfficial = true`; trận khác sẽ bị 403. **FE nên lọc / chỉ hiện nút ghi điểm cho trận có isAssignedOfficial = true** cho tới khi BE lọc sẵn.
- **Auto-schedule không gán trọng tài cho trận đã có ca từ trước** (chỉ trận vừa xếp). BTC phân tay bằng `PUT /matches/{id}/officials`.
- **Admin vẫn chưa gọi được** `auto-schedule` và `PUT /matches/{id}/officials` (2 route này chỉ cho Owner, Player). Chỉ route ghi điểm đã mở cho Admin.

## 7. Liên quan (đã gửi riêng)

Chọn ca cụ thể khi tạo giải và tự khóa ca khi Admin duyệt: xem file `FE_CHON_CA_GIAI_DAU.docx`.
