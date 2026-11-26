using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using System;
using System.Security.Claims;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.API.Controllers
{
    /// <summary>Shop tại cơ sở: đặt trước, nhận và trả tiền tại quầy (không qua ví)</summary>
    [Route("api/v1/shop")]
    [ApiController]
    public class ShopController : ControllerBase
    {
        private readonly IShopService _service;
        public ShopController(IShopService service) { _service = service; }

        private Guid? UserId => Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;

        /// <summary>Sản phẩm đang bán của cơ sở (chủ sân thêm includeInactive=true để xem cả sản phẩm ẩn)</summary>
        [HttpGet("facilities/{facilityId:guid}/products")]
        public async Task<IActionResult> Products(Guid facilityId, [FromQuery] bool includeInactive = false)
        {
            var res = await _service.GetProductsAsync(facilityId, includeInactive, UserId);
            return StatusCode(res.StatusCode, res);
        }

        [HttpPost("facilities/{facilityId:guid}/products")]
        [Authorize(Roles = "Owner")]
        public async Task<IActionResult> CreateProduct(Guid facilityId, [FromBody] UpsertProductRequest request)
        {
            var res = await _service.CreateProductAsync(UserId!.Value, facilityId, request);
            return StatusCode(res.StatusCode, res);
        }

        [HttpPut("products/{productId:guid}")]
        [Authorize(Roles = "Owner")]
        public async Task<IActionResult> UpdateProduct(Guid productId, [FromBody] UpsertProductRequest request)
        {
            var res = await _service.UpdateProductAsync(UserId!.Value, productId, request);
            return StatusCode(res.StatusCode, res);
        }

        [HttpDelete("products/{productId:guid}")]
        [Authorize(Roles = "Owner")]
        public async Task<IActionResult> DeleteProduct(Guid productId)
        {
            var res = await _service.DeleteProductAsync(UserId!.Value, productId);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Người chơi đặt trước sản phẩm (giữ tồn kho); nhận và trả tiền tại quầy</summary>
        [HttpPost("orders")]
        [Authorize]
        public async Task<IActionResult> CreateOrder([FromBody] CreateProductOrderRequest request)
        {
            var res = await _service.CreateOrderAsync(UserId!.Value, request);
            return StatusCode(res.StatusCode, res);
        }

        [HttpGet("orders/me")]
        [Authorize]
        public async Task<IActionResult> MyOrders([FromQuery] int page = 1, [FromQuery] int pageSize = 100)
        {
            var res = await _service.GetMyOrdersAsync(UserId!.Value, page, pageSize);
            return StatusCode(res.StatusCode, res);
        }

        [HttpPost("orders/{orderId:guid}/cancel")]
        [Authorize]
        public async Task<IActionResult> CancelMyOrder(Guid orderId)
        {
            var res = await _service.CancelMyOrderAsync(UserId!.Value, orderId);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Đơn của cơ sở (lọc status: PENDING | READY | PICKED_UP | CANCELLED)</summary>
        [HttpGet("facilities/{facilityId:guid}/orders")]
        [Authorize(Roles = "Owner")]
        public async Task<IActionResult> FacilityOrders(Guid facilityId, [FromQuery] string? status, [FromQuery] int page = 1, [FromQuery] int pageSize = 200)
        {
            var res = await _service.GetFacilityOrdersAsync(UserId!.Value, facilityId, status, page, pageSize);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Chủ sân cập nhật đơn: READY (đã chuẩn bị) → PICKED_UP (đã giao, đã thu tiền), hoặc CANCELLED</summary>
        [HttpPatch("orders/{orderId:guid}/status")]
        [Authorize(Roles = "Owner")]
        public async Task<IActionResult> UpdateOrderStatus(Guid orderId, [FromBody] UpdateProductOrderStatusRequest request)
        {
            var res = await _service.UpdateOrderStatusAsync(UserId!.Value, orderId, request);
            return StatusCode(res.StatusCode, res);
        }
    }
}
