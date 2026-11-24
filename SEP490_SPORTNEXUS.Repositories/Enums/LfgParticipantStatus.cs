namespace SEP490_SPORTNEXUS_BE.Repositories.Enums
{
    public enum LfgParticipantStatus
    {
        /// <summary>Đang chờ chủ kèo duyệt (kèo bật duyệt thành viên)</summary>
        PENDING = 0,
        /// <summary>Đã vào kèo và đã thanh toán phần của mình</summary>
        ACCEPTED = 1,
        /// <summary>Chủ kèo từ chối yêu cầu tham gia</summary>
        REJECTED = 2,
        /// <summary>Người chơi tự rời kèo (đã được hoàn tiền)</summary>
        LEFT = 3,
        /// <summary>Bị chủ kèo loại khỏi kèo (đã được hoàn tiền)</summary>
        REMOVED = 4,
        /// <summary>Kèo bị hủy hoặc người chơi tự hủy yêu cầu đang chờ</summary>
        CANCELLED = 5,
        /// <summary>Được bạn (chủ kèo / người nhận suất) mời đi cùng, đang chờ tự xác nhận và trả phần của mình (suất đang được giữ chỗ)</summary>
        INVITED = 6,
        /// <summary>Từ chối lời mời đi cùng hoặc quá hạn không xác nhận</summary>
        DECLINED = 7
    }
}