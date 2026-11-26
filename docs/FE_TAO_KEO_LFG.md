# Luồng Tạo kèo LFG: mô tả, các case và việc FE cần làm

> BE cập nhật ngày 26/11/2026, nhánh `feature/SCRUM-40-Fix-LFG-Cancel-Booking`. Không có migration mới.
> API: `POST /api/v1/lfgs`. Code: `LfgService.CreateAsync`, đặt sân qua `BookingService.CreateBookingAsync`.

## 1. Tóm tắt thay đổi

| # | Thay đổi BE | FE cần làm? |
|---|---|---|
| 1 | Đặt sân xong mà lưu kèo lỗi: BE tự hủy đơn sân và hoàn 100% tiền sân (trước đây chủ kèo mất tiền mà không có kèo) | Không bắt buộc. Hiển thị message lỗi 500 |
| 2 | Kèo nhiều ca: gộp ca ngay trong transaction đặt sân (hết lỗi người khác đặt chen ca vừa gộp) | Không |
| 3 | **Mới:** chặn tạo kèo khi chủ kèo hoặc bạn đi cùng đã có lịch chơi trùng giờ, trả về **409** | **Có**: hiển thị lỗi 409, chống bấm 2 lần |
| 4 | **Mới:** bạn đi cùng phải là tài khoản người chơi và đã làm khảo sát (áp dụng cả khi nhận suất kèm bạn bè) | **Có**: hiển thị lỗi 400 |
| 5 | **Mới:** chỉ tài khoản người chơi (Player) được tạo kèo; chủ sân / admin nhận **403** | **Có**: ẩn nút "Tạo kèo" với chủ sân / admin |
| 6 | Lỗi validation tự động (DataAnnotation, sai kiểu JSON) của **mọi API** trả về cùng dạng `ApiResponse` | **Có (toàn hệ thống)**: đọc `message` |
| 7 | Sửa message `slotsNeeded`: "từ 0 đến 30" (trước ghi sai "từ 1 đến 30") | Không |

Không đổi: URL, request body, response 201, cách tính giá, mốc chốt 48 giờ.

## 2. Luồng xử lý (sau khi sửa)

1. Đăng nhập bắt buộc (401). DataAnnotation kiểm tra: `courtSlotId` bắt buộc, `numberOfSlots` 1–6, `slotsNeeded` 0–30, `skillLevelTag` ≤ 100 ký tự, `description` ≤ 1000 ký tự.
2. `friendIds`: bỏ id rỗng / trùng. Không chứa chính mình, tối đa 20 người. `friendPayMode`: `SELF` (mặc định) / `PAYER` (nhận cả tên cũ `SPLIT` / `ME`).
3. Kèo đội (`hostTeamId`): không kèm `friendIds`, bắt buộc `sideSize`.
4. Số người lạ cần tìm:
   - Kèo đối kháng (`sideSize` 1–15): phe chủ kèo gồm chủ kèo + bạn ≤ `sideSize`. Cần tìm đúng `2 × sideSize − 1 − số bạn`; để `slotsNeeded = 0` thì BE tự tính.
   - Kèo đội: cần `2 × sideSize − 1` (đội nhận kèo).
   - Phải có ít nhất 1 người lạ hoặc 1 bạn; tổng người lạ + bạn ≤ 30.
5. `skillLevelTag` chỉ nhận `BEGINNER`, `INTERMEDIATE`, `ADVANCED`, `PROFESSIONAL`.
6. **Chủ kèo phải là người chơi** (mới), không bị cấm ghép kèo, điểm Fair Play đủ mức tối thiểu, đã làm khảo sát.
7. Từng bạn đi cùng: tồn tại, không bị khóa, **là người chơi và đã làm khảo sát** (mới), không bị chặn Fair Play.
8. Ca sân tồn tại; tổng người chơi không vượt `MaxPlayers × 1.5` của sân.
9. Kèo đối kháng: `sideSize` đúng thể thức môn (bóng đá 5/7/11, bóng rổ 3/5, môn vợt 1/2) và đúng `TeamSize` của sân. Kèo đội: chủ kèo là đội trưởng, đội không khóa, đúng môn, có đúng `sideSize` thành viên đang hoạt động.
10. Ca bắt đầu sau ít nhất 48 giờ (mốc chốt `Lfg:LockMinutes`).
11. **Kiểm tra trùng giờ** (mới) trong khung từ giờ bắt đầu ca đầu tới giờ kết thúc ca cuối. Một người bị coi là bận khi:
    - là người đặt của đơn sân chưa hủy, hoặc người góp tiền (chưa hoàn) của đơn chia tiền chưa hủy;
    - hoặc đang trong kèo chưa hủy với trạng thái đã vào / chờ duyệt / được mời.
    - Hai khung nối tiếp nhau (ca này kết thúc đúng lúc ca kia bắt đầu) **không** tính là trùng. Đã rời kèo thì không còn bận.
12. Đặt sân bằng luồng đặt sân chuẩn với `numberOfSlots` ca liên tiếp: khóa ca, gộp thành 1 ca dài, 1 đơn, trừ 100% tiền sân từ ví chủ kèo, commit. Lỗi ở bước này (thiếu số dư, ca đã có người đặt…) thì không gộp ca, không trừ tiền.
13. Giá mỗi người = `floor(tiền sân / (1 + số bạn + số người lạ))`; phần lẻ chủ kèo chịu.
14. Lưu kèo + bạn bè (phe A): `PAYER` thì bạn vào luôn (có vé QR), `SELF` thì bạn ở trạng thái được mời, hạn xác nhận = min(24 giờ, mốc chốt). Kèo `FILLED` ngay nếu không cần người lạ, ngược lại `PENDING`.
    - **Lưu lỗi** (mới): hủy đơn sân vừa tạo, hoàn 100% tiền sân, trả 500.
15. Gửi thông báo: bạn bè được mời / được trả hộ; kèo thường còn suất thì báo những người chơi phù hợp nhất. Trả 201 + chi tiết kèo.

## 3. Happy case

| # | Case | Kết quả | Test |
|---|---|---|---|
| H1 | Kèo ghép lẻ, 1 ca | 201, `PENDING`, giá = tiền sân / (n + 1) | `CreateAsync_01` |
| H2 | Kèo đối kháng 2v2 | 201 | `CreateAsync_02` |
| H3 | Kèo đối kháng, bỏ trống `slotsNeeded` | 201, BE tự tính (2v2 → cần 3) | `CreateAsync_autoSlots` (mới) |
| H4 | Nhiều ca liên tiếp (`numberOfSlots = 2`) | 1 ca 4 tiếng, 1 đơn, giá theo tổng | `CreateAsync_multiSlot` |
| H5 | Kèo đội | 201, chờ đội khác nhận | `LfgTeamTests` |
| H6 | Kèo vừa đúng trần người của sân | 201 | `LfgTeamTests` |
| H7 | Mang bạn, `PAYER` | Bạn vào luôn, có QR | `CancelAsync_lockedSkipsHostPaidFriend` |
| H8 | Mang bạn, `SELF` | Bạn được mời, có hạn xác nhận; kèo còn đủ suất người lạ | `CreateAsync_selfFriend` (mới) |
| H9 | Chỉ đi cùng bạn, 0 người lạ | Kèo `FILLED` ngay, không hiện trên tìm kèo | `CreateAsync_onlyFriends` (mới) |
| H10 | Kèo mới nối tiếp ngay sau kèo cũ của chủ kèo | 201 (không tính trùng) | `CreateAsync_adjacentNoConflict` (mới) |
| H11 | Bạn đã rời một kèo khác cùng giờ | 201 | `CreateAsync_friendLeftNoConflict` (mới) |

## 4. Unhappy case

| Case | Mã | Message (rút gọn) | Trạng thái |
|---|---|---|---|
| Chưa đăng nhập | 401 | – | Đã có |
| Lỗi DataAnnotation (`numberOfSlots` 7, `slotsNeeded` 31, mô tả > 1000…) | 400 | Lỗi đầu tiên của field | **Đổi format** (mục 5.4) |
| `friendIds` chứa chính mình / quá 20 người | 400 | Không thể tự thêm chính mình… / Chỉ được mang theo tối đa 20 người. | Đã có |
| `friendPayMode` sai | 400 | friendPayMode chỉ nhận: SELF… hoặc PAYER… | Đã có |
| Kèo đội kèm `friendIds` / thiếu `sideSize` | 400 | Kèo đội không kèm bạn bè lẻ… / Kèo đội cần sideSize… | Đã có |
| `sideSize` ngoài 1–15; phe quá đông; `slotsNeeded` lệch | 400 | Số người mỗi bên phải từ 1 đến 15. / Phe của bạn tối đa… / cần tìm thêm đúng N người… | Đã có |
| Không có người lạ và không có bạn; tổng > 30 | 400 | Số người cần tìm phải từ 1 đến 30. / Tổng số người tham gia… tối đa 30. | Đã có |
| `skillLevelTag` sai | 400 | Trình độ kèo chỉ nhận: … | Đã có |
| **Người tạo không phải người chơi** | 403 | Chỉ tài khoản người chơi mới tạo được kèo. | **Mới** |
| Fair Play thấp / bị cấm ghép kèo | 403 | Điểm Fair Play của bạn… / Bạn đang bị cấm tham gia ghép kèo… | Đã có |
| Chưa làm khảo sát | 403 | `errorCode = ONBOARDING_REQUIRED` | Đã có |
| Bạn không tồn tại / bị khóa / bị chặn Fair Play | 400 | Có tài khoản bạn bè không tồn tại. / Tài khoản X đang bị khóa… / X không thể vào kèo: … | Đã có |
| **Bạn không phải người chơi** | 400 | X không phải tài khoản người chơi, không thể đi cùng. | **Mới** |
| **Bạn chưa làm khảo sát** | 400 | X chưa hoàn thành khảo sát người chơi nên chưa thể vào kèo. | **Mới** |
| Ca không tồn tại | 404 | Không tìm thấy ca sân. | Đã có |
| Vượt trần người của sân | 400 | Sân này tối đa N người nên kèo tối đa M người… | Đã có |
| Sai thể thức môn / `TeamSize` sân | 400 | … chỉ nhận số người mỗi đội: … / Sân này là sân N người mỗi đội… | Đã có |
| Không phải đội trưởng / sai số thành viên / đội khóa / khác môn | 403 / 400 | Chỉ đội trưởng mới tạo / nhận kèo… / Kèo NvN cần đội có đúng N thành viên… | Đã có |
| Ca bắt đầu trong vòng < 48 giờ | 400 | Kèo phải được tạo trước giờ chơi ít nhất 48 giờ… | Đã có |
| **Chủ kèo đã có lịch trùng giờ** | 409 | Bạn đã có lịch chơi khác (đơn đặt sân hoặc kèo) trùng khung giờ HH:mm - HH:mm ngày dd/MM/yyyy. | **Mới** |
| **Bạn đi cùng đã có lịch trùng giờ** | 409 | A, B đã có lịch chơi khác trùng khung giờ …, không thể đi cùng. | **Mới** |
| Không đủ ca liên tiếp / ca bị ngắt quãng / ca đã có người đặt | 400 | Không đủ N ca liên tiếp… / Các ca… không liên tiếp nhau… / Ca … đã có người đặt hoặc đang bảo trì | Đã có (message theo luồng đặt sân) |
| Không đủ số dư | 400 | Số dư không đủ để thanh toán… | Đã có |
| Bị cấm đặt sân do hủy đơn nhiều lần | 403 | Bạn đã hủy đơn đặt sân quá nhiều lần… | Đã có |
| Ca đã qua giờ / sân không đặt được / cơ sở tạm ngưng | 400 | Theo luồng đặt sân | Đã có |
| **Lưu kèo lỗi sau khi đã trừ tiền** | 500 | Tạo kèo thất bại do lỗi hệ thống. Đơn đặt sân vừa tạo đã được hủy và hoàn 100% tiền sân vào ví, vui lòng thử lại. | **Mới** |
| Hoàn tiền tự động cũng lỗi (rất hiếm) | 500 | … chưa hoàn được tiền sân tự động. Vui lòng liên hệ hỗ trợ… | **Mới** |

## 5. FE cần làm

### 5.1 Màn tạo kèo

- Ẩn nút / màn "Tạo kèo" với tài khoản chủ sân và admin. Nếu vẫn gọi API thì nhận 403.
- Khi gửi request: disable nút "Tạo kèo" tới khi có kết quả (tránh bấm 2 lần ra 2 đơn sân).
- Hiển thị nguyên `message` cho lỗi **409** (trùng giờ). Gợi ý: cho chọn ca khác hoặc bỏ người bạn bị trùng khỏi danh sách.
- Hiển thị nguyên `message` cho lỗi **400** về bạn đi cùng (chưa làm khảo sát, không phải người chơi). Ở ô chọn bạn bè, nên chỉ cho chọn tài khoản người chơi.
- Lỗi **500** khi tạo kèo: hiển thị `message` (đã báo hoàn tiền), rồi làm mới số dư ví.

### 5.2 Nhận suất kèm bạn bè (`POST /api/v1/lfgs/{id}/claim` với `friendIds`)

- Bạn kéo theo cũng phải là người chơi và đã làm khảo sát; nếu không thì nhận 400 với message như mục 4. FE chỉ cần hiển thị message.

### 5.3 Nên làm (khớp hành vi hiện có)

- Không gửi / không cho nhập `pricePerPerson` và `requireApproval` (BE bỏ qua). Giá xem trước = `floor(tổng giá các ca / (1 + số bạn + số người lạ))`; sau khi tạo lấy `pricePerPerson` từ response.
- Chỉ cho chọn ca bắt đầu sau ít nhất 48 giờ; `numberOfSlots` 1–6 và các ca phải liền nhau.
- `sideSize` theo thể thức môn và sân; khi có `sideSize` thì để trống `slotsNeeded` cho BE tự tính.
- Kèo đội: ẩn phần chọn bạn bè, chỉ hiện các đội user là đội trưởng.
- `skillLevelTag`: dropdown 4 giá trị.
- 403 kèm `errorCode = ONBOARDING_REQUIRED`: mở màn khảo sát. 400 "Số dư không đủ": hiện nút nạp ví. 403 Fair Play: hiển thị message.
- 201: dùng `data` (chi tiết kèo) để mở trang chi tiết luôn.

### 5.4 Format lỗi validation (toàn hệ thống)

Trước đây lỗi validation tự động trả về dạng `ValidationProblemDetails`:

```json
{ "type": "...", "title": "One or more validation errors occurred.", "status": 400,
  "errors": { "NumberOfSlots": ["Số ca liên tiếp phải từ 1 đến 6."] } }
```

Bây giờ cùng dạng với lỗi từ service:

```json
{ "statusCode": 400, "message": "Số ca liên tiếp phải từ 1 đến 6.",
  "errors": { "NumberOfSlots": ["Số ca liên tiếp phải từ 1 đến 6."] }, "data": null }
```

- FE chỉ cần đọc `message` như mọi lỗi khác. Trường `errors` vẫn giữ nguyên (theo từng field) để code cũ không hỏng.
- Không còn các trường `type`, `title`, `status`, `traceId`. Chỗ nào FE đang đọc các trường này thì chuyển sang `statusCode` / `message`.
- Áp dụng cho mọi API có `[ApiController]`, không riêng LFG.

## 6. Ghi chú còn lại

- Chủ kèo vẫn nhận thông báo "Đặt sân thành công" + email vé từ luồng đặt sân, ngoài message tạo kèo (giữ nguyên, không ảnh hưởng FE).
- Kiểm tra trùng giờ hiện chỉ áp dụng khi **tạo kèo**. Nhận suất (`claim`) và thành viên đội trong kèo đội chưa kiểm tra trùng giờ.
- Kèo đội: lúc tạo kèo chỉ kiểm tra Fair Play / khảo sát của chủ kèo (đội trưởng), chưa kiểm tra từng thành viên đội.
- Test DB (`LfgTests`) cần PostgreSQL test (`UT_PG`) để chạy; test `ValidationErrorResponseTests` chạy không cần DB.
