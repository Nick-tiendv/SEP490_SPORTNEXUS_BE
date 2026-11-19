using System;
using System.Collections.Generic;

namespace SEP490_SPORTNEXUS_BE.Services.RequestModel
{
    public class CreateFacilityRequest
    {
        public string Name { get; set; } = null!;

        /// <summary>Số nhà, tên đường (tối đa 250 ký tự)</summary>
        public string? StreetAddress { get; set; }

        /// <summary>Mã tỉnh/thành phố (bắt buộc, VD: "79")</summary>
        public string ProvinceCode { get; set; } = null!;

        /// <summary>Mã phường/xã (bắt buộc, VD: "26734")</summary>
        public string WardCode { get; set; } = null!;

        public double? Latitude { get; set; }
        public double? Longitude { get; set; }
        public string? Description { get; set; }
        public string? Phone { get; set; }
        public TimeSpan? OpenTime { get; set; }
        public TimeSpan? CloseTime { get; set; }
        public string? Rules { get; set; }
        public bool? AutoGenerateSlots { get; set; }
        /// <summary>[Cũ, giữ để tương thích] true = giảm 10%, false = không giảm. Dùng RecurringDiscountPercent thay thế</summary>
        public bool? IsBulkDiscountEnabled { get; set; }
        /// <summary>% giảm mỗi buổi cho gói định kỳ (từ 4 buổi hằng tuần, chủ sân chịu), 0 - 50. 0 = không giảm. Ưu tiên hơn IsBulkDiscountEnabled</summary>
        public int? RecurringDiscountPercent { get; set; }
        public List<Guid> AmenityIds { get; set; } = new List<Guid>();
        public List<string> ImageUrls { get; set; } = new List<string>();
    }

    public class UpdateFacilityRequest
    {
        public string? Name { get; set; }

        /// <summary>Số nhà, tên đường (tối đa 250 ký tự). Null = không đổi, không được để trống</summary>
        public string? StreetAddress { get; set; }

        /// <summary>Mã tỉnh/thành phố. Null = không đổi</summary>
        public string? ProvinceCode { get; set; }

        /// <summary>Mã phường/xã. Null = không đổi</summary>
        public string? WardCode { get; set; }

        public double? Latitude { get; set; }
        public double? Longitude { get; set; }
        public string? Description { get; set; }
        public string? Phone { get; set; }
        public TimeSpan? OpenTime { get; set; }
        public TimeSpan? CloseTime { get; set; }
        public string? Rules { get; set; }
        public bool? AutoGenerateSlots { get; set; }
        /// <summary>[Cũ, giữ để tương thích] true = giảm 10% (nếu đang 0%), false = không giảm. Dùng RecurringDiscountPercent thay thế</summary>
        public bool? IsBulkDiscountEnabled { get; set; }
        /// <summary>% giảm mỗi buổi cho gói định kỳ, 0 - 50. 0 = không giảm. Ưu tiên hơn IsBulkDiscountEnabled</summary>
        public int? RecurringDiscountPercent { get; set; }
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
        /// <summary>Mã tỉnh/thành phố (VD: "79")</summary>
        public string? ProvinceCode { get; set; }

        /// <summary>Mã phường/xã (VD: "26734")</summary>
        public string? WardCode { get; set; }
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
