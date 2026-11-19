using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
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

        // BookingService: thêm voucher vào DbContext hiện tại.
        // Không SaveChanges để dùng chung transaction với BookingService.
        Task<List<Guid>> IssueOwnerCancellationVouchersAsync(
            Guid bookingId, IEnumerable<Guid> payerIds);

        // Admin
        Task<ApiResponse<List<AdminVoucherResponse>?>> GetAllAsync(string? status);
        Task<ApiResponse<AdminVoucherResponse?>> GetByIdAsync(Guid id);
        Task<ApiResponse<AdminVoucherResponse?>> CreateAsync(AdminCreateVoucherRequest request);
        Task<ApiResponse<AdminVoucherResponse?>> UpdateAsync(Guid id, AdminUpdateVoucherRequest request);
        Task<ApiResponse<object?>> DeleteAsync(Guid id);
    }
}
