using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.IServices
{
    public interface ITournamentService
    {
        // CourtOwner Flow
        Task<ApiResponse<object?>> CreateTournamentAsync(Guid ownerId, CreateTournamentRequest request);
        Task<ApiResponse<object?>> GetCourtAvailabilityAsync(Guid facilityId, Guid categoryId, DateTime date, string? session);
        Task<ApiResponse<object?>> GetMyTournamentsAsync(Guid ownerId, bool atMyFacilities = false);
        Task<ApiResponse<object?>> ExecuteRandomPairingAsync(Guid tournamentId, Guid ownerId, bool isAdmin = false);
        Task<ApiResponse<object?>> GenerateBracketAsync(Guid tournamentId, Guid ownerId, bool isAdmin = false, string? format = null);
        Task<ApiResponse<object?>> GetStandingsAsync(Guid tournamentId);
        Task<ApiResponse<object?>> AddStaffAsync(Guid actorId, Guid tournamentId, AddTournamentStaffRequest request, bool isAdmin = false);
        Task<ApiResponse<object?>> GetStaffAsync(Guid actorId, Guid tournamentId, bool isAdmin = false);
        Task<ApiResponse<object?>> UpdateStaffAsync(Guid actorId, Guid tournamentId, Guid staffId, AddTournamentStaffRequest request, bool isAdmin = false);
        Task<ApiResponse<object?>> RemoveStaffAsync(Guid actorId, Guid tournamentId, Guid staffId, bool isAdmin = false);
        Task<ApiResponse<object?>> SetMatchOfficialsAsync(Guid actorId, Guid matchId, SetMatchOfficialsRequest request, bool isAdmin = false);
        Task<ApiResponse<object?>> AutoScheduleAsync(Guid actorId, Guid tournamentId, bool isAdmin = false, int? matchMinutes = null, DateTimeOffset? startFrom = null, int? breakMinutes = null);
        Task<ApiResponse<object?>> DecideRegistrationAsync(Guid actorId, Guid tournamentId, RegistrationDecisionRequest request, bool isAdmin = false);
        /// <summary>Job định kỳ: bảng đấu hết hạn đăng ký mà thiếu người, trận quá giờ mà 1 bên vắng</summary>
        Task<int> ProcessDueAsync(DateTimeOffset now, System.Threading.CancellationToken ct = default);
        /// <summary>Tính Elo cho trận đã hết hạn khiếu nại kết quả (cũng chạy trong ProcessDueAsync)</summary>
        Task<int> ProcessPendingRatingsAsync(DateTimeOffset now);
        Task<ApiResponse<object?>> AddParticipantAsync(Guid ownerId, Guid tournamentId, AddTournamentParticipantRequest request, bool isAdmin = false);
        Task<ApiResponse<TournamentInvitationResponse?>> InviteAsync(Guid organizerId, Guid tournamentId, AddTournamentParticipantRequest request);
        Task<ApiResponse<List<TournamentInvitationResponse>?>> GetInvitationsAsync(Guid organizerId, Guid tournamentId);
        Task<ApiResponse<List<TournamentInvitationResponse>?>> GetMyInvitationsAsync(Guid userId, string? status);
        Task<ApiResponse<object?>> RespondInvitationAsync(Guid userId, Guid invitationId, bool accept);
        Task<ApiResponse<object?>> CancelInvitationAsync(Guid organizerId, Guid invitationId);
        Task<ApiResponse<object?>> RemoveParticipantAsync(Guid ownerId, Guid tournamentId, Guid participantId, string? reason, bool isAdmin = false);
        Task<ApiResponse<object?>> CheckInParticipantAsync(Guid ownerId, Guid tournamentId, CheckInTournamentRequest request, bool isAdmin = false);
        /// <summary>Kiểm tra mã điểm danh (không ghi): chủ vé (họ tên, ảnh), trận sẽ điểm danh, canCheckIn / reason</summary>
        Task<ApiResponse<object?>> PreviewCheckInParticipantAsync(Guid ownerId, Guid tournamentId, CheckInTournamentRequest request, bool isAdmin = false);

        /// <summary>Trận người đăng nhập được nhập tỉ số với tư cách trọng tài / người nhập điểm</summary>
        Task<ApiResponse<object?>> GetMyStaffMatchesAsync(Guid userId);
        Task<ApiResponse<object?>> GetMatchComplaintsAsync(Guid actorId, Guid tournamentId, string? status, bool isAdmin = false);
        Task<ApiResponse<object?>> ResolveMatchComplaintAsync(Guid actorId, Guid complaintId, ResolveMatchComplaintRequest request, bool isAdmin = false);

        // General & Player Flow
        Task<ApiResponse<object?>> GetTournamentsAsync(Guid? facilityId = null, Guid? categoryId = null, string? status = null);
        /// <summary>viewerId / isAdmin: chỉ Admin, Ban tổ chức, chủ sân của cơ sở mới thấy contractFileUrl</summary>
        Task<ApiResponse<object?>> GetTournamentDetailAsync(Guid tournamentId, Guid? viewerId = null, bool isAdmin = false);
        Task<ApiResponse<object?>> GetTournamentParticipantsAsync(Guid tournamentId, Guid? currentUserId = null, bool isAdmin = false);
        Task<ApiResponse<object?>> RegisterTournamentAsync(Guid userId, Guid tournamentId, Guid? teamId);
        Task<ApiResponse<object?>> GetQrTicketAsync(Guid userId, Guid tournamentId);
        Task<ApiResponse<object?>> CancelRegistrationAsync(Guid userId, Guid tournamentId);
        Task<ApiResponse<object?>> GetMyRegistrationsAsync(Guid userId);
        Task<ApiResponse<object?>> GetMyMatchesAsync(Guid userId, DateTime? from, DateTime? to);
        Task<ApiResponse<object?>> SearchTournamentsAsync(TournamentSearchRequest request);
        Task<ApiResponse<object?>> UpdateTournamentInfoAsync(Guid actorId, Guid tournamentId, UpdateTournamentInfoRequest request, bool isAdmin = false);

        // Match & Bracket
        Task<ApiResponse<object?>> GetBracketAsync(Guid tournamentId);
        Task<ApiResponse<object?>> GetMatchDetailAsync(Guid matchId, Guid? currentUserId = null, bool isAdmin = false);
        Task<ApiResponse<object?>> UpdateScoreAndAdvanceAsync(Guid ownerId, Guid matchId, UpdateMatchScoreRequest request, bool isAdmin = false);
        /// <summary>Trận không có trọng tài: đấu thủ / đội trưởng tự báo tỉ số, chờ đối thủ xác nhận</summary>
        Task<ApiResponse<object?>> ReportScoreAsync(Guid userId, Guid matchId, UpdateMatchScoreRequest request);
        Task<ApiResponse<object?>> ConfirmScoreReportAsync(Guid userId, Guid matchId);
        Task<ApiResponse<object?>> DisputeScoreReportAsync(Guid userId, Guid matchId, string? reason);
        /// <summary>Job 30 giây: tự chốt tỉ số tự báo quá hạn xác nhận</summary>
        Task<int> ProcessScoreReportsAsync(DateTimeOffset now);
        Task<ApiResponse<object?>> AssignMatchCourtAsync(Guid ownerId, Guid matchId, Guid courtSlotId, bool isAdmin = false);
        Task<ApiResponse<object?>> ScheduleMatchTimeAsync(Guid actorId, Guid matchId, Guid courtId, DateTimeOffset startTime, DateTimeOffset endTime, bool isAdmin = false);
        Task<ApiResponse<object?>> RescheduleMatchAsync(Guid actorId, Guid matchId, DateTimeOffset startTime, DateTimeOffset? endTime, Guid? courtId, bool isAdmin = false);
        Task<ApiResponse<object?>> CancelTournamentAsync(Guid actorId, Guid tournamentId, string? reason, bool isAdmin = false, decimal? rentRefundPercent = null);
        /// <summary>Ban tổ chức rút yêu cầu tổ chức giải đang chờ duyệt: trả ca, hoàn 100% tiền thuê sân</summary>
        Task<ApiResponse<object?>> WithdrawRequestAsync(Guid actorId, Guid tournamentId);
        /// <summary>Admin chốt giải quá hạn chưa kết thúc: PAY_ORGANIZER (chuyển lệ phí cho Ban tổ chức) | REFUND_PLAYERS (hoàn người chơi)</summary>
        Task<ApiResponse<object?>> SettleOverdueAsync(Guid adminId, Guid tournamentId, string? action, string? note);
        Task<ApiResponse<object?>> DeleteTournamentAsync(Guid actorId, Guid tournamentId, bool isAdmin = false);
    }
}