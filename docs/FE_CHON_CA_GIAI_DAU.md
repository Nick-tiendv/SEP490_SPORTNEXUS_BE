# Hướng dẫn FE: Chọn ca sân khi tạo giải và tự khóa ca khi Admin duyệt

> Cập nhật BE ngày 25/11/2026. Không đổi endpoint, chỉ thêm trường mới. FE cũ (không gửi trường mới) vẫn chạy như trước.

## 1. Luồng mới tóm tắt

- **Trước:** BTC chỉ gửi "ngày X, buổi Y, cần N sân". Sau khi Admin duyệt, chủ sân phải tự vào giữ ca (court-blocks) thì ca mới bị khóa.
- **Bây giờ:** BTC tick chọn đúng các ca trống trong form tạo giải. Khi Admin bấm duyệt, BE tự khóa các ca đó cho giải (ca còn trống), chủ sân không cần thao tác.
- Ca nào bị khách đặt mất trong lúc chờ duyệt thì BE bỏ qua (không chặn việc duyệt) và trả danh sách ca đó để FE hiển thị.

## 2. Form tạo giải: lấy ca để BTC chọn

Dùng API lịch trống có sẵn (không cần đăng nhập):

| Method | URL | Ghi chú |
|---|---|---|
| GET | `/api/v1/facilities/{facilityId}/availability?date=yyyy-MM-dd&categoryId={sportId}` | Lịch 1 ngày của mọi sân con cùng môn, giờ Việt Nam |

Response `data.courts[]` gồm `courtId`, `courtName`, `isBookable` (sân con đang nhận đặt) và `slots[]`. Mỗi ca có `id`, `startTime`, `endTime`, `status`, `isPast`, `isBookable`.

- Chỉ cho tick ca có `slot.isBookable = true` (ca trống, chưa qua giờ, sân đang nhận đặt).
- Ca phải nằm trọn trong buổi của dòng lịch: MORNING 06:00-12:00, AFTERNOON 12:00-18:00, EVENING 18:00-22:00, FULL_DAY 06:00-22:00.
- Nên gọi lại API khi người dùng đổi ngày để thấy trạng thái mới nhất.

## 3. Body tạo giải: POST /api/v1/tournaments

Mỗi dòng `requestedSchedule` thêm trường tùy chọn `courtSlotIds` (mảng `id` của các ca đã tick):

| Trường | Bắt buộc | Mô tả |
|---|---|---|
| `date` | Có | Ngày thi đấu (giờ VN), trong khoảng `startDate` - `endDate` |
| `session` | Có | `MORNING` / `AFTERNOON` / `EVENING` / `FULL_DAY` |
| `courtCount` | Khi không gửi `courtSlotIds` | Số sân cần. Có gửi `courtSlotIds` thì BE tự tính = số sân con có ca được chọn, FE có thể gửi 0 |
| `courtSlotIds` | Không (mới) | Id các ca BTC chọn trong ngày + buổi này |

Ví dụ:

```
"requestedSchedule": [
  { "date": "2026-12-20", "session": "MORNING",
    "courtSlotIds": ["9b1c...-sân 1 08:00", "4e7a...-sân 1 09:00", "c2d0...-sân 2 08:00"] },
  { "date": "2026-12-21", "session": "AFTERNOON", "courtCount": 2 }
]
```

Dòng 2 trong ví dụ là cách cũ (chỉ số sân): ca của dòng này không tự khóa, chủ sân vẫn phải giữ tay bằng court-blocks.

### Lỗi 400 BE có thể trả khi tạo giải

| Message (rút gọn) | Nguyên nhân | FE nên làm |
|---|---|---|
| Có ca sân bị chọn trùng. | 1 ca nằm ở 2 dòng | Bỏ trùng trước khi gửi |
| Chỉ được chọn tối đa 500 ca sân. | Quá nhiều ca | Giới hạn trên form |
| Có ca sân không tồn tại, không thuộc sân con cùng môn... | Ca của cơ sở / môn khác, sân bảo trì, ca bị xóa | Tải lại lịch |
| Ca HH:mm dd/MM/yyyy đã qua giờ... | Ca đã bắt đầu | Tải lại lịch, chọn ca khác |
| Ca ... không còn trống (đã có khách đặt / đang được giữ)... | Có người vừa đặt ca | Tải lại lịch, bỏ tick ca đó |
| Ca ... không nằm trong buổi X ngày ... | Ca ngoài khung giờ của buổi hoặc khác ngày | Chỉ hiện ca thuộc buổi đang chọn |

## 4. Xem lại ca đã chọn (chi tiết giải)

`GET /api/v1/tournaments/{id}`: mỗi dòng `requestedSchedule[]` có thêm `courtSlotIds` (rỗng nếu dòng chỉ yêu cầu số sân). Ngoài ra vẫn có `date`, `session`, `startTime`, `endTime`, `courtCount` như cũ.

Để hiện tên sân và giờ của từng ca, FE gọi API lịch ở mục 2 theo `date` rồi đối chiếu `id` ca.

## 5. Admin duyệt: PATCH /api/v1/admin/tournaments/{id}/approve

Không đổi request. Response `data` có thêm `courtReservation` (chỉ có ở response duyệt, null ở danh sách):

| Trường | Mô tả |
|---|---|
| `matchedSlots` | Số ca BTC đã chọn mà BE tìm thấy |
| `blockedSlots` | Số ca vừa khóa cho giải |
| `alreadyBlockedSlots` | Số ca đã khóa cho giải từ trước |
| `conflicts[]` | Ca không khóa được: `slotId`, `courtId`, `courtName`, `startTime`, `endTime`, `reason`, `bookingId` |

`reason` có thể là: "Đã có khách đặt", "Đã được giữ cho giải / trận đấu khác", "Sân đang bảo trì", "Ca đã qua giờ", "Ca đã bị xóa".

`message` ví dụ: `Đã duyệt yêu cầu tổ chức giải. Đã khóa 3 ca sân Ban tổ chức chọn, 1 ca không khóa được (đã có khách đặt / bị giữ).`

**FE Admin nên:** hiện toast theo `message`. Nếu `conflicts` khác rỗng thì hiện bảng các ca đó để Admin báo BTC / chủ sân xử lý (đổi ca bằng court-blocks hoặc liên hệ khách qua `bookingId`).

Từ chối giải (`/reject`) thì không khóa ca nào.

## 6. Sau khi duyệt

- Ca đã khóa có `status = Reserved`, khách không đặt được và hiện là "giữ cho giải" trên lịch chủ sân.
- `GET /api/v1/tournaments/{id}/court-schedule` (lịch sân của giải) trả luôn các ca này trong `blocks`.
- BTC và chủ sân nhận thông báo kèm số ca đã khóa. Chủ sân vẫn có thể giữ thêm / trả bớt ca bằng court-blocks như trước.

## 7. Checklist FE

- Form tạo giải: chọn ngày + buổi, gọi availability, cho tick ca `isBookable`, gửi `courtSlotIds`.
- Bắt lỗi 400 ở mục 3 và tải lại lịch.
- Màn chi tiết giải: hiện các ca đã chọn từ `courtSlotIds`.
- Màn Admin duyệt: đọc `courtReservation`, hiện danh sách `conflicts` nếu có.
