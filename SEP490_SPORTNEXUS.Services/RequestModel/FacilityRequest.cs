using System;
using System.Collections.Generic;

namespace SEP490_SPORTNEXUS_BE.Services.RequestModel
{
    public class CreateFacilityRequest
    {
        public string Name { get; set; } = null!;
        public string? Address { get; set; }
        public double? Latitude { get; set; }
        public double? Longitude { get; set; }
        /// <summary>Giới thiệu cơ sở (tối đa 2000 ký tự)</summary>
        public string? Description { get; set; }
        /// <summary>SĐT liên hệ của cơ sở</summary>
        public string? Phone { get; set; }
        /// <summary>Giờ mở cửa (giờ Việt Nam), vd "06:00:00". Truyền cùng CloseTime</summary>
        public TimeSpan? OpenTime { get; set; }
        /// <summary>Giờ đóng cửa (giờ Việt Nam), vd "22:00:00"; "1.00:00:00" = 24:00</summary>
        public TimeSpan? CloseTime { get; set; }
        /// <summary>Tỉnh / thành phố (tối đa 100 ký tự), vd "TP. Hồ Chí Minh"</summary>
        public string? Province { get; set; }
        /// <summary>Quận / huyện (tối đa 100 ký tự), vd "Quận 1"</summary>
        public string? District { get; set; }
        /// <summary>Nội quy riêng của cơ sở (tối đa 4000 ký tự)</summary>
        public string? Rules { get; set; }
        /// <summary>Tự sinh ca cho các ngày sắp tới (mặc định bật)</summary>
        public bool? AutoGenerateSlots { get; set; }
        /// <summary>Bật ưu đãi gói định kỳ (từ 4 buổi hằng tuần giảm 10%, chủ sân chịu). Mặc định tắt</summary>
        public bool? IsBulkDiscountEnabled { get; set; }
        public List<Guid> AmenityIds { get; set; } = new List<Guid>();
        public List<string> ImageUrls { get; set; } = new List<string>();
    }
    
    public class UpdateFacilityRequest
    {
        public string? Name { get; set; }
        public string? Address { get; set; }
        public double? Latitude { get; set; }
        public double? Longitude { get; set; }
        /// <summary>Giới thiệu cơ sở (tối đa 2000 ký tự). Chuỗi rỗng = xóa</summary>
        public string? Description { get; set; }
        /// <summary>SĐT liên hệ của cơ sở. Chuỗi rỗng = xóa</summary>
        public string? Phone { get; set; }
        /// <summary>Giờ mở cửa (giờ Việt Nam), vd "06:00:00". Truyền cùng CloseTime</summary>
        public TimeSpan? OpenTime { get; set; }
        /// <summary>Giờ đóng cửa (giờ Việt Nam), vd "22:00:00"; "1.00:00:00" = 24:00</summary>
        public TimeSpan? CloseTime { get; set; }
        /// <summary>Tỉnh / thành phố. Chuỗi rỗng = xóa</summary>
        public string? Province { get; set; }
        /// <summary>Quận / huyện. Chuỗi rỗng = xóa</summary>
        public string? District { get; set; }
        /// <summary>Nội quy riêng của cơ sở (tối đa 4000 ký tự). Chuỗi rỗng = xóa</summary>
        public string? Rules { get; set; }
        /// <summary>Bật / tắt tự sinh ca cho các ngày sắp tới</summary>
        public bool? AutoGenerateSlots { get; set; }
        /// <summary>Bật ưu đãi gói định kỳ (từ 4 buổi hằng tuần giảm 10%, chủ sân chịu). Mặc định tắt</summary>
        public bool? IsBulkDiscountEnabled { get; set; }
        /// <summary>ACTIVE | INACTIVE</summary>
        public string? Status { get; set; }
        public List<Guid>? AmenityIds { get; set; }
        public List<string>? ImageUrls { get; set; }
    }

    public class FacilitySearchRequest
    {
        /// <summary>Từ khóa tìm theo tên hoặc địa chỉ (khu vực: quận, phường, thành phố...)</summary>
        public string? Keyword { get; set; }
        /// <summary>Vĩ độ vị trí người dùng (dùng cho "gần tôi" và sắp xếp theo khoảng cách)</summary>
        public double? Lat { get; set; }
        public double? Lng { get; set; }
        /// <summary>Bán kính tìm kiếm (km). Chỉ áp dụng khi có Lat/Lng</summary>
        public double? RadiusKm { get; set; }
        /// <summary>Môn thể thao (SportCategory)</summary>
        public Guid? CategoryId { get; set; }
        /// <summary>Tiện ích bắt buộc phải có (có thể truyền nhiều: amenityIds=..&amp;amenityIds=..)</summary>
        public List<Guid>? AmenityIds { get; set; }
        /// <summary>Tỉnh / thành phố (khớp đúng tên, không phân biệt hoa thường). Danh sách: GET /api/v1/facilities/locations</summary>
        public string? Province { get; set; }
        /// <summary>Quận / huyện (khớp đúng tên, không phân biệt hoa thường)</summary>
        public string? District { get; set; }
        /// <summary>
        /// Lọc theo giá sân (giá mặc định của sân con đang hoạt động, đúng môn nếu có lọc môn).
        /// minPrice / maxPrice của kết quả cũng tính trên các sân đúng môn
        /// </summary>
        public decimal? MinPrice { get; set; }
        public decimal? MaxPrice { get; set; }
        /// <summary>Điểm đánh giá trung bình tối thiểu (1-5)</summary>
        public double? MinRating { get; set; }
        /// <summary>
        /// Lọc theo khung giờ còn trống (giờ Việt Nam): chỉ trả cơ sở có ít nhất 1 ca sân còn trống (đúng môn nếu có lọc môn)
        /// nằm trọn trong [fromTime, toTime] của ngày date. Bỏ trống date khi có fromTime / toTime = hôm nay
        /// </summary>
        public DateTime? Date { get; set; }
        /// <summary>Giờ bắt đầu khung cần tìm, dạng HH:mm (vd 18:00)</summary>
        public string? FromTime { get; set; }
        /// <summary>Giờ kết thúc khung cần tìm, dạng HH:mm (tối đa 24:00)</summary>
        public string? ToTime { get; set; }
        /// <summary>distance | price_asc | price_desc | rating | newest (mặc định: distance nếu có lat/lng, ngược lại newest)</summary>
        public string? SortBy { get; set; }
        public int Page { get; set; } = 1;
        public int PageSize { get; set; } = 10;
    }
}
