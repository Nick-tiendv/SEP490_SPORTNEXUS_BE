using NetTopologySuite.Geometries;
using System;

namespace SEP490_SPORTNEXUS_BE.Repositories
{
    /// <summary>
    /// Hàm PostGIS dùng trong truy vấn LINQ cho cột geography (Facilities.Location). ST_X / ST_Y không nhận geography nên phải ép
    /// về geometry trước: Latitude(p) = ST_Y(geometry(p)), Longitude(p) = ST_X(geometry(p)). null nếu p null.
    /// Chỉ dùng được trong truy vấn EF (đăng ký ở ApplicationDbContext), không gọi trực tiếp
    /// </summary>
    public static class GeoSql
    {
        public static double? Latitude(Point? point) => throw new NotSupportedException("Chỉ dùng trong truy vấn EF");
        public static double? Longitude(Point? point) => throw new NotSupportedException("Chỉ dùng trong truy vấn EF");

        /// <summary>
        /// Khoảng cách (mét, trên mặt cầu) từ điểm geography tới tọa độ lưu dạng 2 cột số (vd vị trí khảo sát UserPreferences):
        /// ST_Distance(location, geography(ST_SetSRID(ST_MakePoint(lng, lat), 4326))). null nếu thiếu điểm hoặc tọa độ
        /// </summary>
        public static double? DistanceMeters(Point? location, double? latitude, double? longitude) => throw new NotSupportedException("Chỉ dùng trong truy vấn EF");
    }
}
