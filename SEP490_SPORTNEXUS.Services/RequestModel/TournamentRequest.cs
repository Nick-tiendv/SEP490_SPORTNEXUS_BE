using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using System;
using System.Collections.Generic;

namespace SEP490_SPORTNEXUS_BE.Services.RequestModel
{
    public class CreateTournamentRequest
    {
        public Guid FacilityId { get; set; }
        public Guid CategoryId { get; set; }
        public string Name { get; set; } = null!;
        public List<TournamentChildDto> Children { get; set; } = new List<TournamentChildDto>();
    }

    public class TournamentChildDto
    {
        public string Name { get; set; } = null!;
        public TournamentCategoryType CategoryType { get; set; }
        public int MaxParticipants { get; set; }
        public decimal EntryFee { get; set; }
        public List<PrizeDto> Prizes { get; set; } = new List<PrizeDto>();
        /// <summary>Chỉ dùng cho bảng đấu đội (categoryType = 1): số thành viên tối thiểu / tối đa mỗi đội. Bỏ trống = theo cấu hình môn</summary>
        public int? MinTeamSize { get; set; }
        public int? MaxTeamSize { get; set; }
    }

    public class PrizeDto
    {
        public string Position { get; set; } = null!;
        public decimal RewardAmount { get; set; }
    }

    public class UpdateMatchScoreRequest
    {
        /// <summary>
        /// Danh sách tỉ số từng hiệp (Set 1, Set 2, Set 3,...). 
        /// Hỗ trợ cả thể thức 1 set (BO1) hoặc nhiều set (BO3, BO5).
        /// </summary>
        public List<MatchSetScoreDto>? Sets { get; set; }

        /// <summary>
        /// Shortcut cho trận đấu 1 hiệp đơn giản
        /// </summary>
        public int? ScoreP1 { get; set; }
        public int? ScoreP2 { get; set; }

        /// <summary>
        /// ID đấu thủ chiến thắng (Tùy chọn: nếu để null hệ thống sẽ tự động tính dựa trên tổng tỉ số các hiệp)
        /// </summary>
        public Guid? WinnerId { get; set; }

        /// <summary>
        /// Loạt sút luân lưu (chỉ môn bóng đá / futsal, chỉ khi tổng tỉ số các hiệp hòa). Vd 5 - 4
        /// </summary>
        public int? TiebreakP1 { get; set; }
        public int? TiebreakP2 { get; set; }
    }

    public class MatchSetScoreDto
    {
        public int SetNumber { get; set; } = 1;
        public int ScoreP1 { get; set; }
        public int ScoreP2 { get; set; }
    }

    public class AssignMatchCourtRequest
    {
        public Guid CourtSlotId { get; set; }
    }

    public class AddTournamentParticipantRequest
    {
        public Guid? UserId { get; set; }
        public string? Phone { get; set; }
        public Guid? TeamId { get; set; }
    }

    public class CheckInTournamentRequest
    {
        public Guid? ParticipantId { get; set; }
        public string? QrCode { get; set; }
    }
}

