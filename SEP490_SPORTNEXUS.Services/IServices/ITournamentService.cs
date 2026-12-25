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
        Task<ApiResponse<object?>> GenerateBracketAsync(Guid tournamentId, Guid ownerId, bool isAdmin = false, string? format = null, string? seeding = null);
        Task<ApiResponse<object?>> GetStandingsAsync(Guid tournamentId);
        Task<ApiResponse<object?>> AddStaffAsync(Guid actorId, Guid tournamentId, AddTournamentStaffRequest request, bool isAdmin = false);
        Task<ApiResponse<object?>> GetStaffAsync(Guid actorId, Guid tournamentId, bool isAdmin = false);
        Task<ApiResponse<object?>> UpdateStaffAsync(Guid actorId, Guid tournamentId, Guid staffId, AddTournamentStaffRequest request, bool isAdmin = false);
        Task<ApiResponse<object?>> RemoveStaffAsync(Guid actorId, Guid tournamentId, Guid staffId, bool isAdmin = false);
        Task<ApiResponse<object?>> SetMatchOfficialsAsync(Guid actorId, Guid matchId, SetMatchOfficialsRequest request, bool isAdmin = false);
        Task<ApiResponse<object?>> AutoScheduleAsync(Guid actorId, Guid tournamentId, bool isAdmin = false, int? matchMinutes = null, DateTimeOffset? startFrom = null, int? breakMinutes = null,
            int? minRestMinutes = null, bool includeLaterRounds = false);
        /// <summary>Xung đột của lịch hiện tại (trùng người trên mọi giải, nghỉ không đủ, trùng sân, trọng tài...)</summary>
        Task<ApiResponse<object?>> GetScheduleConflictsAsync(Guid actorId, Guid tournamentId, bool isAdmin = false);
        /// <summary>So số trận cần đá với giờ sân giải đang giữ</summary>
        Task<ApiResponse<object?>> GetCapacityAsync(Guid actorId, Guid tournamentId, int? competitors = null, int? matchMinutes = null, string? format = null, bool isAdmin = false);
        ApiResponse<object?> EstimateCapacity(int competitors, int? matchMinutes, int heldMinutes, string? format = null);

        /// <summary>Tự điều phối sân: AUTO (tự gọi) | SUGGEST (đề xuất) | MANUAL (bảng điều phối) | OFF</summary>
        Task<ApiResponse<object?>> SetAutoRunAsync(Guid actorId, Guid tournamentId, string? mode, int? matchMinutes, bool isAdmin = false);
        Task<ApiResponse<object?>> GetAutoRunBoardAsync(Guid actorId, Guid tournamentId, bool isAdmin = false);
        Task<ApiResponse<object?>> CallMatchAsync(Guid actorId, Guid matchId, Guid? courtId = null, bool isAdmin = false);
        Task<ApiResponse<object?>> UncallMatchAsync(Guid actorId, Guid matchId, int? holdMinutes = null, bool isAdmin = false);
        Task<ApiResponse<object?>> StartMatchAsync(Guid actorId, Guid matchId, bool isAdmin = false);
        /// <summary>Job 30 giây: gọi / đề xuất trận kế tiếp cho các sân trống</summary>
        Task<int> ProcessAutoRunAsync(DateTimeOffset now);
        Task<bool> IsPublicTournamentAsync(Guid tournamentId);

        /// <summary>Hạt giống xếp tay và biên bản bốc thăm công khai</summary>
        Task<ApiResponse<object?>> GetSeedsAsync(Guid actorId, Guid tournamentId, bool isAdmin = false);
        Task<ApiResponse<object?>> SetSeedsAsync(Guid actorId, Guid tournamentId, List<Guid>? participantIds, bool isAdmin = false);
        Task<ApiResponse<object?>> GetDrawAsync(Guid tournamentId, Guid? viewerId = null);

        /// <summary>Livescore: ghi từng sự kiện, hoàn tác, chốt trận</summary>
        Task<ApiResponse<object?>> AddLiveEventAsync(Guid actorId, Guid matchId, LiveEventRequest request, bool isAdmin = false);
        Task<ApiResponse<object?>> UndoLiveEventAsync(Guid actorId, Guid matchId, bool isAdmin = false);
        Task<ApiResponse<object?>> FinishLiveAsync(Guid actorId, Guid matchId, LiveFinishRequest? request = null, bool isAdmin = false);
        Task<ApiResponse<object?>> GetLiveScoreAsync(Guid matchId, Guid? viewerId = null);
        Task<ApiResponse<object?>> GetLiveMatchesAsync(Guid? tournamentId = null);

        /// <summary>Sự cố trong ngày thi đấu và thao tác xử lý trên sân</summary>
        Task<int> ProcessIncidentsAsync(DateTimeOffset now);
        Task<ApiResponse<object?>> GetIncidentsAsync(Guid actorId, Guid tournamentId, bool includeResolved = false, bool isAdmin = false);
        Task<ApiResponse<object?>> CloseCourtAsync(Guid actorId, Guid tournamentId, Guid courtId, bool isAdmin = false);
        Task<ApiResponse<object?>> ReopenCourtAsync(Guid actorId, Guid tournamentId, Guid courtId, bool isAdmin = false);
        Task<ApiResponse<object?>> ShiftCourtAsync(Guid actorId, Guid tournamentId, Guid courtId, DateTimeOffset? resumeAt = null, bool isAdmin = false);

        /// <summary>Giải ở nhiều cơ sở: xin thuê, trả lời, rút yêu cầu cơ sở phụ</summary>
        Task<ApiResponse<object?>> RequestFacilityAsync(Guid actorId, Guid tournamentId, RequestFacilityRequest request);
        Task<ApiResponse<object?>> RespondFacilityAsync(Guid ownerId, Guid requestId, bool approve, string? note);
        Task<ApiResponse<object?>> WithdrawFacilityAsync(Guid actorId, Guid requestId);
        Task<ApiResponse<object?>> GetFacilitiesAsync(Guid tournamentId, Guid? viewerId = null, bool isAdmin = false);
        Task<ApiResponse<object?>> GetFacilityRequestsAsync(Guid ownerId, string? status = null);

        /// <summary>Chấm trọng tài sau trận</summary>
        Task<ApiResponse<object?>> GetMatchRefereesAsync(Guid userId, Guid matchId);
        Task<ApiResponse<object?>> RateRefereeAsync(Guid userId, Guid matchId, RateRefereeRequest request);

        /// <summary>Báo cáo sau giải</summary>
        Task<ApiResponse<object?>> GetAthleteCardAsync(Guid tournamentId, Guid userId, Guid? viewerId = null);
        Task<ApiResponse<object?>> GetOperationsReportAsync(Guid actorId, Guid tournamentId, bool isAdmin = false);

        /// <summary>Ngày hội thể thao đa môn</summary>
        Task<ApiResponse<object?>> CreateFestivalAsync(Guid actorId, FestivalRequest request);
        Task<ApiResponse<object?>> UpdateFestivalAsync(Guid actorId, Guid festivalId, FestivalRequest request, bool isAdmin = false);
        Task<ApiResponse<object?>> DeleteFestivalAsync(Guid actorId, Guid festivalId, bool isAdmin = false);
        Task<ApiResponse<object?>> SetFestivalTournamentAsync(Guid actorId, Guid festivalId, Guid tournamentId, bool attach, bool isAdmin = false);
        Task<ApiResponse<object?>> GetFestivalMembersAsync(Guid actorId, Guid festivalId, bool isAdmin = false);
        Task<ApiResponse<object?>> SetFestivalUnitsAsync(Guid actorId, Guid festivalId, List<FestivalUnitItem>? members, bool isAdmin = false);
        Task<ApiResponse<object?>> GetFestivalsAsync(Guid? organizerId = null);
        Task<ApiResponse<object?>> GetFestivalAsync(Guid festivalId, Guid? viewerId = null, bool isAdmin = false);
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