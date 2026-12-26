namespace SEP490_SPORTNEXUS_BE.Services.RequestModel
{
    public class PolicyDocumentRequest
    {
        /// <summary>TERMS (điều khoản dịch vụ) | PRIVACY (chính sách bảo mật) | OTHER (mặc định). Không đổi được khi sửa</summary>
        public string? Type { get; set; }
        public string? Title { get; set; }
        /// <summary>Link https của file PDF, lấy từ POST /api/v1/uploads/documents</summary>
        public string? FileUrl { get; set; }
        /// <summary>Tóm tắt nội dung thay đổi (tối đa 500 ký tự), đưa vào thông báo gửi mọi tài khoản</summary>
        public string? ChangeNote { get; set; }
    }
}
