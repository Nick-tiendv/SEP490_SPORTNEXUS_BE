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
    }
}
