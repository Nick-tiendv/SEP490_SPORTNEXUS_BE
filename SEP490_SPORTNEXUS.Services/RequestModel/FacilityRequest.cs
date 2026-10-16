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
        public List<Guid> AmenityIds { get; set; } = new List<Guid>();
        public List<string> ImageUrls { get; set; } = new List<string>();
    }
    
    public class UpdateFacilityRequest
    {
        public string? Name { get; set; }
        public string? Address { get; set; }
        public double? Latitude { get; set; }
        public double? Longitude { get; set; }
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
        /// <summary>Lọc theo giá sân (DefaultPrice của sân con đang hoạt động)</summary>
        public decimal? MinPrice { get; set; }
        public decimal? MaxPrice { get; set; }
        /// <summary>Điểm đánh giá trung bình tối thiểu (1-5)</summary>
        public double? MinRating { get; set; }
        /// <summary>distance | price_asc | price_desc | rating | newest (mặc định: distance nếu có lat/lng, ngược lại newest)</summary>
        public string? SortBy { get; set; }
        public int Page { get; set; } = 1;
        public int PageSize { get; set; } = 10;
    }
}
