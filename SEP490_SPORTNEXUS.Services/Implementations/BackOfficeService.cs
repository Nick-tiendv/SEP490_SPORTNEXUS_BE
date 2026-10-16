using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Finances;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.System;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System;
using System.Linq;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.Implementations
{
    public class PaymentService : IPaymentService
    {
        private readonly ApplicationDbContext _context;
        public PaymentService(ApplicationDbContext context) { _context = context; }

        public async Task<ApiResponse<object?>> ProcessWebhookAsync(string gateway, string signature, string rawPayload)
        {
            using var tx = await _context.Database.BeginTransactionAsync();
            try {
                // Mock Signature Verification
                if (string.IsNullOrEmpty(signature)) return new ApiResponse<object?> { StatusCode = 401, Message = "Invalid Signature" };
                
                // Giả lập Webhook gọi tới báo thành công cho 1 TransactionId ngẫu nhiên (hoặc parse từ rawPayload)
                // Vì không có cục raw thật, ta chỉ log nó lại để đối soát
                var log = new PaymentGatewayLog { Id = Guid.NewGuid(), TransactionId = Guid.Empty, Gateway = gateway, RawPayload = rawPayload };
                _context.PaymentGatewayLogs.Add(log);
                await _context.SaveChangesAsync();
                await tx.CommitAsync();

                return new ApiResponse<object?> { StatusCode = 200, Message = "Webhook processed" };
            } catch (Exception ex) {
                await tx.RollbackAsync(); return new ApiResponse<object?> { StatusCode = 500, Message = ex.Message };
            }
        }
    }
}
