using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Finances;
using System;
using System.Collections.Generic;
using System.Text;

namespace SEP490_SPORTNEXUS_BE.Services.IServices
{
    public interface IVoucherService
    {
        // User
        Task<ApiResponse<List<VoucherResponse>?>> GetMyVouchersAsync(
            Guid userId, string? status);

        // BookingService: kiểm tra và sử dụng voucher.
        // Không SaveChanges để dùng chung transaction với BookingService.
        Task<(Voucher? Voucher, string? Error)> ValidateAndUseVoucherAsync(
            Guid voucherId,
            Guid userId,
            Guid facilityId
        );
        Task<List<Guid>> IssueOwnerCancellationVouchersAsync(
            Guid bookingId, IEnumerable<Guid> payerIds);

        // Admin
        Task<ApiResponse<AdminVoucherPageResponse?>> GetAllAsync(string? status, int page, int pageSize, string? keyword = null, Guid? userId = null, string? source = null);
        Task<ApiResponse<AdminVoucherResponse?>> GetByIdAsync(Guid id);
        Task<ApiResponse<AdminVoucherResponse?>> CreateAsync(AdminCreateVoucherRequest request, Guid? adminId = null);
        Task<ApiResponse<AdminVoucherResponse?>> UpdateAsync(Guid id, AdminUpdateVoucherRequest request);
        Task<ApiResponse<object?>> DeleteAsync(Guid id);
        Task<ApiResponse<VoucherSettingsResponse?>> GetSettingsAsync();
        Task<ApiResponse<VoucherSettingsResponse?>> UpdateSettingsAsync(Guid adminId, VoucherSettingsRequest request);
    }
}
