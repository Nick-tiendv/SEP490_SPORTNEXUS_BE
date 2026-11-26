# Luồng Pro-Shop (Shop tại sân): mô tả, các case và việc FE cần làm

> BE cập nhật ngày 26/11/2026, nhánh `feature/SCRUM-40-Fix-LFG-Cancel-Booking`. **Không có migration mới.**
> BE: `ShopController` (`/api/v1/shop`), `ShopService`, job mới `ShopOrderExpiryWorker`, bảng `Products`, `ProductOrders`.
> FE web: `src/api/shopApi.js`, `CourtOwner/Shop/OwnerShop.jsx` (`/owner/shop`), `Player/Shop/FacilityShop.jsx` (trong trang chi tiết sân), `Player/Shop/MyShopOrders.jsx` (`/shop-orders`). Mobile: chưa có màn hình.

## 1. Tóm tắt thay đổi

| # | Thay đổi BE | FE cần làm? |
|---|---|---|
| 1 | Hủy / đổi trạng thái đơn **chống thao tác trùng**: chỉ ghi khi đơn vẫn ở trạng thái lúc đọc, trả về **409** nếu vừa bị người khác đổi. Tồn kho chỉ trả lại đúng 1 lần (trước đây bấm Hủy 2 lần thì tồn bị cộng 2 lần) | **Có**: xử lý 409, tải lại danh sách khi lỗi, khóa nút khi đang gọi |
| 2 | Đặt hàng và hủy đơn chạy trong **transaction** (lỗi giữa chừng không làm mất / dư tồn kho) | Không |
| 3 | **Mới:** cơ sở bị khóa, chưa duyệt, ngừng hoạt động, đã đóng **không nhận đơn** (400) và khách xem shop nhận danh sách rỗng | Không bắt buộc (shop tự ẩn khi rỗng) |
| 4 | **Mới:** chỉ tài khoản **người chơi** được đặt; chủ sân / admin nhận **403** | **Có**: ẩn nút "Đặt" với chủ sân / admin |
| 5 | **Mới:** đơn `PENDING` / `READY` quá **24 giờ** (tính từ lúc đặt) **tự hủy**, trả tồn kho, báo khách | **Có (nhẹ)**: ghi chú hạn nhận hàng |
| 6 | **Mới:** sửa sản phẩm nhận thêm `expectedStock`; tồn kho đã đổi so với lúc mở form thì **409**, không ghi đè | **Có**: gửi `expectedStock` khi sửa |
| 7 | **Mới:** chủ sân hủy đơn kèm `reason` (tùy chọn, ≤ 500 ký tự), lý do đi kèm thông báo cho khách | **Có (tùy chọn)**: ô nhập lý do |
| 8 | **Mới:** phân trang `page`, `pageSize` cho danh sách đơn (mặc định giữ như cũ: 100 đơn của tôi, 200 đơn của cơ sở; tối đa 200/trang) | Tùy chọn |
| 9 | **Mới:** không đóng được cơ sở khi còn đơn mua tại sân chưa giao (400) | Không (hiện `message`) |
| 10 | Message đặt hàng thành công thêm hạn "…tại quầy trong 24 giờ." | Không |

Không đổi: URL, các trường response, mã trạng thái đơn, quy tắc chuyển trạng thái, việc **không đi qua ví**.

## 2. API

| # | Method | URL | Quyền | Body / Query | Mô tả |
|---|---|---|---|---|---|
| 1 | GET | `/api/v1/shop/facilities/{facilityId}/products` | Công khai | `includeInactive` | Khách: sản phẩm đang bán, cơ sở phải đang mở. Chủ cơ sở + `includeInactive=true`: cả sản phẩm ẩn, kể cả khi cơ sở bị khóa |
| 2 | POST | `/api/v1/shop/facilities/{facilityId}/products` | Owner | `{ name, description, price, stock, imageUrl, isActive }` | Thêm sản phẩm |
| 3 | PUT | `/api/v1/shop/products/{productId}` | Owner | như trên + **`expectedStock`** (mới, tùy chọn) | Sửa sản phẩm |
| 4 | DELETE | `/api/v1/shop/products/{productId}` | Owner | — | Xóa mềm |
| 5 | POST | `/api/v1/shop/orders` | Đăng nhập (**Player**) | `{ productId, quantity, note }` | Đặt trước |
| 6 | GET | `/api/v1/shop/orders/me` | Đăng nhập | **`page`, `pageSize`** (mới) | Đơn của tôi, mới nhất trước |
| 7 | POST | `/api/v1/shop/orders/{orderId}/cancel` | Đăng nhập | — | Khách hủy (chỉ khi `PENDING`) |
| 8 | GET | `/api/v1/shop/facilities/{facilityId}/orders` | Owner | `status`, **`page`, `pageSize`** (mới) | Đơn của cơ sở |
| 9 | PATCH | `/api/v1/shop/orders/{orderId}/status` | Owner | `{ status, reason }` (**`reason` mới**) | `READY` / `PICKED_UP` / `CANCELLED` |

Response luôn là `ApiResponse { statusCode, message, data }`. Danh sách (`data`) vẫn là **mảng**, không bọc `items`.

## 3. Luồng xử lý (sau khi sửa)

### 3.1 Chủ sân quản lý sản phẩm
1. Kiểm tra chủ sân sở hữu cơ sở (chưa đóng), sai → 403.
2. Validate: tên bắt buộc, ≤ 100 ký tự (sau trim); mô tả ≤ 1000; giá > 0 và ≤ 100.000.000; tồn kho 0–100.000. Sai → 400.
3. Thêm → 201 `{ id }`.
4. Sửa → ghi đè các trường. Có gửi `expectedStock` mà tồn kho hiện tại khác → **409** "Tồn kho vừa thay đổi do có khách đặt / hủy đơn, hãy tải lại sản phẩm rồi sửa lại.", không ghi gì. Không gửi `expectedStock` → ghi đè như cũ.
5. `isActive = false` = ẩn: khách không thấy, không đặt được; đơn cũ vẫn xử lý bình thường.
6. Xóa: còn đơn `PENDING` / `READY` → 400. Không thì xóa mềm, lịch sử đơn giữ tên sản phẩm.

### 3.2 Người chơi đặt trước
1. `quantity` 1–50, `note` ≤ 500 → sai thì 400.
2. **Tài khoản phải là người chơi** → không thì 403 "Chỉ tài khoản người chơi mới đặt được sản phẩm."
3. Sản phẩm tồn tại, chưa xóa, đang bán → không thì 404.
4. **Cơ sở đang mở** (chưa đóng, đang hoạt động, đã duyệt, không bị Admin khóa) → không thì 400 "Cơ sở hiện không nhận đơn." Cơ sở bị *tạm ngưng tự động* do khiếu nại vẫn bán được vì tiền trả tại quầy, không qua ví.
5. Trong 1 transaction: trừ tồn kho có điều kiện (`Stock >= qty`, không đủ → 400 "Sản phẩm không đủ số lượng.") và lưu đơn `PENDING`, chốt giá tại lúc đặt.
6. Báo chủ sân "Có đơn mua tại sân mới". Trả 201 `{ id, status, totalAmount }`, message "…Nhận hàng và thanh toán tại quầy trong 24 giờ."

### 3.3 Xử lý đơn

```
           khách hủy / chủ sân hủy / tự hủy sau 24h (trả tồn kho)
PENDING ─────────────────────────────────────────────────────► CANCELLED
   │  chủ sân READY            ▲ chủ sân hủy / tự hủy sau 24h (trả tồn kho)
   ▼                           │
 READY ────────────────────────┘
   │  chủ sân PICKED_UP (đã thu tiền tại quầy)
   ▼
PICKED_UP   (PENDING cũng nhảy thẳng sang PICKED_UP được)
```

- **Khách hủy**: đơn của mình (khác → 404), chỉ khi `PENDING` (khác → 400).
- **Chủ sân** chỉ được: `PENDING → READY`, `PENDING | READY → PICKED_UP`, `PENDING | READY → CANCELLED`. Chuyển khác → 400 "Không chuyển được đơn từ X sang Y…". `reason` > 500 ký tự → 400.
- **Chống thao tác trùng** (mới): mọi lần đổi trạng thái chỉ ghi khi đơn vẫn ở trạng thái lúc đọc. Đơn vừa bị đổi trong cùng khoảnh khắc (bấm 2 lần, khách hủy đúng lúc chủ sân giao) → **409** "Đơn vừa được cập nhật bởi người khác, hãy tải lại để xem trạng thái mới." Hủy thì cộng lại tồn kho trong cùng transaction, đúng 1 lần.
- Nếu đơn **đã** đổi trước khi request tới (vd khách đã hủy rồi chủ sân mới bấm Hủy) thì BE trả **400** như cũ, vì trạng thái đọc được đã khác.
- Sau mỗi lần đổi, khách nhận "Cập nhật đơn mua tại sân". Chủ sân hủy có `reason` thì thông báo thêm "Lý do: …".
- **Tự hủy** (mới): job chạy mỗi 30 phút, hủy đơn `PENDING` / `READY` đặt quá 24 giờ, trả tồn kho, báo khách "…đã tự hủy do quá 24 giờ chưa nhận hàng."

### 3.4 Đóng cơ sở
Cơ sở còn đơn mua tại sân `PENDING` / `READY` → 400 "Cơ sở còn N đơn mua tại sân chưa giao. Vui lòng giao hoặc hủy các đơn này trước khi đóng cơ sở".

## 4. Happy case

| # | Case | Kết quả | Test |
|---|---|---|---|
| H1 | Chủ sân thêm sản phẩm hợp lệ | 201 | `ShopServiceTests.Stocked` |
| H2 | Chủ sân sửa, `expectedStock` khớp | 200, tồn theo form | `UpdateProduct_matchingExpectedStock` (mới) |
| H3 | Chủ sân xem cả sản phẩm ẩn, kể cả khi cơ sở bị khóa | Thấy đủ | `GetProducts_lockedFacility_hiddenForCustomer` (mới) |
| H4 | Khách đặt 2 × 10.000, tồn 5 | 201, tổng 20.000, tồn 3, ví không đổi | `CreateOrderAsync_01` |
| H5 | Khách hủy đơn `PENDING` | 200, tồn trả lại | `CancelMyOrderAsync_01` |
| H6 | Chủ sân READY → PICKED_UP | 200 | `UpdateOrderStatusAsync_01` |
| H7 | Chủ sân hủy kèm lý do | 200, tồn trả lại, thông báo có lý do | `OwnerCancel_withReason_notifies` (mới) |
| H8 | Đơn quá 24 giờ chưa nhận | Tự hủy, tồn trả lại, khách được báo; đơn mới không bị đụng | `ExpireStaleOrders_cancelsOnlyOld` (mới) |
| H9 | Phân trang đơn của tôi | `page=2&pageSize=2` với 3 đơn → 1 đơn | `GetMyOrders_paging` (mới) |
| H10 | Thông báo chủ sân khi có đơn, khách khi đổi trạng thái | Có | `Order_notifies_owner_and_customer` |

## 5. Unhappy case

| # | Case | Kết quả | Test |
|---|---|---|---|
| U1 | Chủ sân thao tác cơ sở / sản phẩm / đơn của người khác | 403 | `CreateProductAsync_notOwner` |
| U2 | Giá ≤ 0 / > 100.000.000, tên rỗng / > 100, mô tả > 1000, tồn < 0 / > 100.000 | 400 | `CreateProductAsync_badPrice` |
| U3 | Sửa sản phẩm khi khách vừa đặt (`expectedStock` lệch) | **409**, tồn không bị ghi đè | `UpdateProduct_staleExpectedStock_conflict` (mới) |
| U4 | Xóa sản phẩm còn đơn chưa giao | 400 | `DeleteProduct_withPendingOrder` (mới) |
| U5 | Số lượng < 1 / > 50, ghi chú > 500 | 400 | — |
| U6 | Sản phẩm sai id / đã xóa / đang ẩn | 404 | — |
| U7 | Đặt quá tồn kho | 400 | `CreateOrderAsync_noStock` |
| U8 | 2 khách tranh món cuối | 1 người 201, 1 người 400, tồn 0 | `CreateOrder_lastItemRace` (mới) |
| U9 | Chủ sân / admin đặt hàng | **403** | `CreateOrder_ownerForbidden` (mới) |
| U10 | Đặt ở cơ sở bị khóa / chưa duyệt | **400** "Cơ sở hiện không nhận đơn.", tồn không đổi | `CreateOrder_lockedFacility`, `CreateOrder_unapprovedFacility` (mới) |
| U11 | Khách xem shop của cơ sở bị khóa | 200, mảng rỗng | `GetProducts_lockedFacility_hiddenForCustomer` (mới) |
| U12 | Khách bấm Hủy 2 lần cùng lúc | 1 lần 200, lần kia 409 hoặc 400; tồn chỉ trả 1 lần | `CancelMyOrder_doubleClick_restoresStockOnce` (mới) |
| U13 | Khách hủy cùng lúc chủ sân báo đã giao | Chỉ 1 bên thành công, tồn khớp trạng thái cuối | `Cancel_vs_pickup_consistent` (mới) |
| U14 | Khách đã hủy, chủ sân bấm hủy tiếp | 400, tồn không cộng thêm | `OwnerCancel_afterCustomerCancel_noDoubleRestore` (mới) |
| U15 | Khách hủy đơn đã `READY` | 400 | `CancelMyOrder_ready_rejected` (mới) |
| U16 | Chuyển trạng thái sai (`PICKED_UP → CANCELLED`…) | 400 | `UpdateOrderStatusAsync_01` |
| U17 | `reason` > 500 ký tự | 400 | `OwnerCancel_reasonTooLong` (mới) |
| U18 | Đóng cơ sở khi còn đơn chưa giao | 400 | `CloseFacility_blockedByShopOrders` (mới) |
| U19 | Sai kiểu JSON | 400 dạng `ApiResponse` | — |

## 6. Việc FE cần làm

### 6.1 `src/api/shopApi.js`
```js
// Sửa: thêm expectedStock (truyền tồn kho lúc mở form)
export const updateShopProduct = (productId, payload) => put(`/api/v1/shop/products/${path(productId)}`, payload)
// payload: { name, description, price, stock, imageUrl, isActive, expectedStock }

// Hủy kèm lý do (tùy chọn)
export const updateShopOrderStatus = (orderId, status, reason) =>
  patch(`/api/v1/shop/orders/${path(orderId)}/status`, { status, reason: reason || null })

// Phân trang (tùy chọn, không truyền thì như cũ)
export const getMyShopOrders = async (page, pageSize) => asList(await get('/api/v1/shop/orders/me', { page, pageSize }))
export const getFacilityShopOrders = async (facilityId, status, page, pageSize) =>
  asList(await get(`/api/v1/shop/facilities/${path(facilityId)}/orders`, { status, page, pageSize }))
```

### 6.2 `CourtOwner/Shop/OwnerShop.jsx`
1. **Validation khớp BE** (đang lệch):
   - Ô Tên: `maxLength={200}` → `maxLength={100}`.
   - Ô Giá: `min="0"` → `min="1"`; kiểm tra `price > 0 && price <= 100000000` (hiện cho giá 0 → BE 400).
   - Ô Tồn kho: thêm `max="100000"`, kiểm tra ≤ 100.000.
   - Nhãn "Giá (đ)" → "Giá (Điểm)" cho đồng bộ hiển thị.
2. **`expectedStock`**: trong `ProductModal`, khi sửa gửi `expectedStock: product.stock` (giá trị lúc mở form). Gặp **409** → toast `message`, gọi `products.refresh()` và đóng form (hoặc nạp lại số tồn mới vào form).
3. **Xử lý đơn**: các nút "Báo đã chuẩn bị xong", "Khách đã nhận & trả tiền", "Hủy", "Xóa" phải **khóa khi đang gọi API** (busy theo `order.id` / `product.id`).
4. Hàm `act`: **gọi `orders.refresh()` cả khi lỗi** (hiện chỉ refresh khi thành công) để 409 / 400 hiện ngay trạng thái mới.
5. (Tùy chọn) Hộp xác nhận hủy có ô "Lý do" ≤ 500 ký tự, gửi `updateShopOrderStatus(o.id, 'CANCELLED', reason)`.
6. (Tùy chọn) Phân trang / "Xem thêm" nếu cơ sở > 200 đơn. Gợi ý: còn trang sau khi số đơn trả về = `pageSize`.
7. Đóng cơ sở: BE có thể trả 400 "Cơ sở còn N đơn mua tại sân chưa giao…" → chỉ cần hiện `message` (đang hiện sẵn nếu dùng toast lỗi chung).

### 6.3 `Player/Shop/FacilityShop.jsx`
1. **Ẩn nút "Đặt"** khi người xem không phải người chơi (chủ sân / admin / chưa đăng nhập → chuyển sang đăng nhập). BE trả 403 nếu vẫn gọi.
2. Thêm ghi chú: "Nhận hàng và trả tiền tại quầy trong 24 giờ, quá hạn đơn tự hủy."
3. Cơ sở bị khóa / chưa duyệt: BE trả mảng rỗng → component đã tự ẩn, **không cần sửa**. Nếu đặt đúng lúc cơ sở vừa bị khóa → 400, toast `message` đang có sẵn.

### 6.4 `Player/Shop/MyShopOrders.jsx`
1. Nút "Hủy" **khóa khi đang gọi API**.
2. Khi hủy lỗi (409 / 400): toast `message` **và gọi `orders.refresh()`**.
3. Đơn tự hủy hiện "Đã hủy" sẵn (không cần sửa). Có thể thêm dòng phụ "Hạn nhận: {createdAt + 24 giờ}" cho đơn `PENDING` / `READY`.
4. (Tùy chọn) Phân trang / "Xem thêm".

### 6.5 Mobile
Chưa có màn hình Shop. Nếu làm, dùng 4 API người chơi (#1, #5, #6, #7) và áp dụng các mục 6.3, 6.4.

## 7. Checklist kiểm thử FE

- [ ] Chủ sân nhập giá 0 → FE chặn trước, không gọi API.
- [ ] Mở form sửa, ở tab khác dùng tài khoản khách đặt 1 món, quay lại bấm Lưu → hiện 409, tồn kho được tải lại.
- [ ] Bấm nhanh 2 lần "Báo đã chuẩn bị xong" → chỉ 1 request (nút bị khóa).
- [ ] Khách hủy, chủ sân (chưa tải lại) bấm Hủy → hiện lỗi, danh sách tự tải lại thấy "Đã hủy".
- [ ] Đăng nhập tài khoản chủ sân, mở trang chi tiết sân của người khác → không thấy nút "Đặt".
- [ ] Chủ sân hủy kèm lý do → khách nhận thông báo có "Lý do: …".
- [ ] Đơn đặt quá 24 giờ → tự chuyển "Đã hủy" (chạy job tối đa 30 phút sau).
