using Microsoft.AspNetCore.Http;
using System.Linq;

namespace SEP490_SPORTNEXUS_BE.API
{
    /// <summary>Tên các chính sách giới hạn số lần gọi API</summary>
    public static class RateLimitPolicies
    {
        public const string Auth = "auth";
        public const string Otp = "otp";
        public const string Lookup = "lookup";
        /// <summary>Cộng đồng: đăng bài, tải ảnh bài viết</summary>
        public const string CommunityPost = "community-post";
        /// <summary>Cộng đồng: bình luận</summary>
        public const string CommunityComment = "community-comment";
        /// <summary>Cộng đồng: thích / bỏ thích</summary>
        public const string CommunityReact = "community-react";

        /// <summary>Khóa giới hạn theo tài khoản đã đăng nhập (không có thì theo IP)</summary>
        public static string UserOrIp(HttpContext context)
        {
            var userId = context.User?.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
            return string.IsNullOrEmpty(userId) ? ClientIp(context) : "u:" + userId;
        }

        /// <summary>
        /// IP của người gọi. Trên Render, request đi qua proxy nên lấy IP cuối trong X-Forwarded-For (do proxy của Render thêm vào,
        /// người dùng không tự sửa được); chạy trực tiếp thì lấy IP kết nối
        /// </summary>
        public static string ClientIp(HttpContext context)
        {
            var forwarded = context.Request.Headers["X-Forwarded-For"].ToString();
            if (!string.IsNullOrWhiteSpace(forwarded))
            {
                var last = forwarded.Split(',').Select(x => x.Trim()).LastOrDefault(x => x.Length > 0);
                if (!string.IsNullOrEmpty(last)) return last;
            }
            return context.Connection.RemoteIpAddress?.ToString() ?? "unknown";
        }
    }
}
