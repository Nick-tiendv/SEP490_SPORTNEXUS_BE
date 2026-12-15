namespace SEP490_SPORTNEXUS_BE.Repositories.Enums
{
    /// <summary>Cách một lượt check-in được kết thúc</summary>
    public enum CheckOutType
    {
        /// <summary>Hệ thống tự check-out khi hết giờ ca sân</summary>
        AUTO = 0,
        /// <summary>Chủ sân bấm kết thúc ca sớm</summary>
        OWNER = 1,
        /// <summary>Vé giải đấu: bị loại sau trận, giải kết thúc hoặc giải bị hủy</summary>
        MATCH_END = 2,
        /// <summary>Chủ sân quét mã QR vé khi khách rời sân (ghi nhận giờ ra thực tế, tính phụ phí chơi lố)</summary>
        QR = 3
    }
}
