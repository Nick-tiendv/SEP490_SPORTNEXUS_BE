namespace SEP490_SPORTNEXUS_BE.Services.ResponseModel
{
    /// <summary>Kết quả GET /api/auth/check-phone: SĐT đã thuộc một tài khoản (chưa xóa) hay chưa</summary>
    public class PhoneCheckResponse
    {
        public bool Exists { get; set; }
    }
}
