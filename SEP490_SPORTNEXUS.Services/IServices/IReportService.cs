using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.IServices
{
    public interface IReportService
    {
        // Role Player / User
        ApiResponse<IEnumerable<ReportReasonOptionResponse>> GetReportReasons(string? targetType);
        Task<ApiResponse<ReportDetailResponse?>> CreateReportAsync(Guid reporterId, CreateReportRequest request);
        Task<ApiResponse<IEnumerable<ReportSummaryResponse>>> GetMyReportsAsync(Guid reporterId, string? status, string? targetType);
        Task<ApiResponse<ReportDetailResponse?>> GetReportDetailAsync(Guid userId, string userRole, Guid reportId);
        Task<ApiResponse<ReportDetailResponse?>> UpdateReportAsync(Guid reporterId, Guid reportId, UpdateReportRequest request);
        Task<ApiResponse<object?>> WithdrawReportAsync(Guid reporterId, Guid reportId, WithdrawReportRequest? request);

        // Role CourtOwner
        Task<ApiResponse<OwnerReportListResponse>> GetOwnerReportsAsync(Guid ownerId, OwnerReportFilterRequest filter);
        Task<ApiResponse<ReportDetailResponse?>> GetOwnerReportDetailAsync(Guid ownerId, Guid reportId);
        Task<ApiResponse<ReportDetailResponse?>> RespondToReportAsync(Guid ownerId, Guid reportId, OwnerRespondReportRequest request);
        Task<ApiResponse<object?>> OwnerAcceptRefundAsync(Guid ownerId, Guid reportId, OwnerAcceptRefundReportRequest? request);
    }
}

