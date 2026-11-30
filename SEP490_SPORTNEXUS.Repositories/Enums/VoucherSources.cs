namespace SEP490_SPORTNEXUS_BE.Repositories.Enums
{
    /// <summary>Nguồn cấp mã giảm giá (lưu dạng chuỗi trong Vouchers.Source)</summary>
    public static class VoucherSources
    {
        /// <summary>Đền bù khi chủ sân hủy đơn</summary>
        public const string OwnerCancel = "OWNER_CANCEL";
        /// <summary>Bù đắp khi Admin phân xử khiếu nại là bất khả kháng do thời tiết</summary>
        public const string ForceMajeure = "FORCE_MAJEURE";
        /// <summary>Bù đắp cho người tham gia khi chủ kèo LFG hủy kèo</summary>
        public const string LfgHostCancel = "LFG_HOST_CANCEL";
        /// <summary>Admin tạo tay</summary>
        public const string Admin = "ADMIN";
    }
}
