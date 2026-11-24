using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.IServices
{
    public interface IReportService
    {
        // Role Player / User (Part 1)
        ApiResponse<IEnumerable<ReportReasonOptionResponse>> GetReportReasons(string? targetType);
        Task<ApiResponse<ReportDetailResponse?>> CreateReportAsync(Guid reporterId, CreateReportRequest request);
        Task<ApiResponse<IEnumerable<ReportSummaryResponse>>> GetMyReportsAsync(Guid reporterId, string? status, string? targetType);
        Task<ApiResponse<ReportDetailResponse?>> GetReportDetailAsync(Guid userId, string userRole, Guid reportId);
        Task<ApiResponse<ReportDetailResponse?>> UpdateReportAsync(Guid reporterId, Guid reportId, UpdateReportRequest request);
        Task<ApiResponse<object?>> WithdrawReportAsync(Guid reporterId, Guid reportId, WithdrawReportRequest? request);

        // Role CourtOwner (Part 2)
        Task<ApiResponse<OwnerReportListResponse>> GetOwnerReportsAsync(Guid ownerId, OwnerReportFilterRequest filter);
        Task<ApiResponse<ReportDetailResponse?>> GetOwnerReportDetailAsync(Guid ownerId, Guid reportId);
        Task<ApiResponse<ReportDetailResponse?>> RespondToReportAsync(Guid ownerId, Guid reportId, OwnerRespondReportRequest request);
        Task<ApiResponse<object?>> OwnerAcceptRefundAsync(Guid ownerId, Guid reportId, OwnerAcceptRefundReportRequest? request);

        // Role Admin (Part 3)
        Task<ApiResponse<AdminReportListResponse>> GetAdminReportsAsync(AdminReportFilterRequest filter);
        Task<ApiResponse<AdminReportStatisticsResponse>> GetAdminReportStatisticsAsync(AdminReportStatisticsFilterRequest filter);
        Task<ApiResponse<ReportDetailResponse?>> GetAdminReportDetailAsync(Guid reportId);
        Task<ApiResponse<object?>> AdminResolveReportAsync(Guid adminId, Guid reportId, AdminResolveReportRequest request);

        /// <summary>Job hằng giờ: tạm ngưng cơ sở có khiếu nại BOOKING / FACILITY mở quá 48 giờ mà chủ sân chưa phản hồi; trả về số cơ sở vừa bị tạm ngưng</summary>
        Task<int> SuspendOverdueFacilitiesAsync(DateTimeOffset now, System.Threading.CancellationToken ct = default);

        // Khiếu nại trận giải đấu
        Task<ApiResponse<ReportDetailResponse?>> SubmitRefereeNoteAsync(Guid userId, Guid reportId, MatchRefereeNoteRequest request);
        Task<ApiResponse<ReportDetailResponse?>> DecideMatchComplaintAsync(Guid userId, Guid reportId, MatchComplaintDecisionRequest request);
        Task<ApiResponse<ReportDetailResponse?>> EscalateMatchComplaintAsync(Guid userId, Guid reportId, EscalateMatchComplaintRequest request);
    }
}

