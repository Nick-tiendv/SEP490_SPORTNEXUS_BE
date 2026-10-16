using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.System;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.Implementations
{
    public class ReportService : IReportService
    {
        private readonly ApplicationDbContext _context;

        public ReportService(ApplicationDbContext context)
        {
            _context = context;
        }

        private static readonly List<ReportReasonOptionResponse> _presetReasons = new()
        {
            // BOOKING reasons
            new ReportReasonOptionResponse
            {
                Code = "FACILITY_CLOSED",
                TargetType = "BOOKING",
                Title = "Đến nơi nhưng sân đóng cửa / không có người trực",
                Description = "Người chơi đến đúng giờ đặt sân nhưng cơ sở đóng cửa hoặc không có nhân viên mở sân.",
                SuggestedRefundPercentage = 100
            },
            new ReportReasonOptionResponse
            {
                Code = "DOUBLE_BOOKING_OFFLINE",
                TargetType = "BOOKING",
                Title = "Chủ sân nhận trùng lịch khách ngoài (Double-booking)",
                Description = "Đã đặt và thanh toán trên hệ thống nhưng đến nơi sân đã có khách khác đánh.",
                SuggestedRefundPercentage = 100
            },
            new ReportReasonOptionResponse
            {
                Code = "POOR_COURT_CONDITION",
                TargetType = "BOOKING",
                Title = "Chất lượng sân / đèn / lưới không đảm bảo thi đấu",
                Description = "Mặt sân hỏng, mất điện, đèn hỏng hoặc ngập nước không thể thi đấu bình thường.",
                SuggestedRefundPercentage = 50
            },
            new ReportReasonOptionResponse
            {
                Code = "OWNER_UNFAIR_CANCELLATION",
                TargetType = "BOOKING",
                Title = "Chủ sân yêu cầu hủy / đổi giờ không thỏa đáng",
                Description = "Chủ sân tự ý từ chối phục vụ hoặc ép đổi sang khung giờ khác không phù hợp.",
                SuggestedRefundPercentage = 100
            },
            // FACILITY reasons
            new ReportReasonOptionResponse
            {
                Code = "WRONG_FACILITY_INFO",
                TargetType = "FACILITY",
                Title = "Thông tin / hình ảnh cụm sân sai sự thật",
                Description = "Địa chỉ, tiện ích hoặc hình ảnh đăng tải trên hệ thống khác biệt hoàn toàn với thực tế.",
                SuggestedRefundPercentage = null
            },
            new ReportReasonOptionResponse
            {
                Code = "OWNER_BAD_ATTITUDE",
                TargetType = "FACILITY",
                Title = "Thái độ phục vụ thiếu chuẩn mực / thu phụ phí vô lý",
                Description = "Chủ sân hoặc nhân viên có thái độ không đúng mực, tự ý thu thêm phí ngoài quy định.",
                SuggestedRefundPercentage = null
            },
            // USER reasons
            new ReportReasonOptionResponse
            {
                Code = "NO_SHOW_LFG",
                TargetType = "USER",
                Title = "Người chơi bùng kèo / không đến sân (No-show)",
                Description = "Đã xác nhận tham gia kèo ghép đội hoặc trận đấu nhưng tự ý vắng mặt không báo trước.",
                SuggestedRefundPercentage = null
            },
            new ReportReasonOptionResponse
            {
                Code = "TOXIC_BEHAVIOR",
                TargetType = "USER",
                Title = "Hành vi phi thể thao / gian lận / xúc phạm người khác",
                Description = "Có lời lẽ xúc phạm, bạo lực trên sân hoặc gian lận kết quả thi đấu.",
                SuggestedRefundPercentage = null
            },
            // COMMUNITY_POST reasons
            new ReportReasonOptionResponse
            {
                Code = "SPAM_OR_INAPPROPRIATE_POST",
                TargetType = "COMMUNITY_POST",
                Title = "Bài viết spam / quảng cáo trái phép / nội dung phản cảm",
                Description = "Bài đăng cộng đồng vi phạm tiêu chuẩn cộng đồng, lừa đảo hoặc spam.",
                SuggestedRefundPercentage = null
            },
            // OTHER
            new ReportReasonOptionResponse
            {
                Code = "OTHER",
                TargetType = "ALL",
                Title = "Lý do khác",
                Description = "Các vấn đề phát sinh khác cần Ban quản trị hỗ trợ giải quyết.",
                SuggestedRefundPercentage = null
            }
        };

        public ApiResponse<IEnumerable<ReportReasonOptionResponse>> GetReportReasons(string? targetType)
        {
            IEnumerable<ReportReasonOptionResponse> query = _presetReasons;
            if (!string.IsNullOrWhiteSpace(targetType))
            {
                var normalized = targetType.Trim().ToUpperInvariant();
                query = _presetReasons.Where(r => r.TargetType == normalized || r.TargetType == "ALL");
            }

            return new ApiResponse<IEnumerable<ReportReasonOptionResponse>>
            {
                StatusCode = 200,
                Message = "Report reasons retrieved successfully.",
                Data = query.ToList()
            };
        }

        public async Task<ApiResponse<ReportDetailResponse?>> CreateReportAsync(Guid reporterId, CreateReportRequest request)
        {
            if (string.IsNullOrWhiteSpace(request.Reason))
                return new ApiResponse<ReportDetailResponse?> { StatusCode = 400, Message = "Vui lòng chọn hoặc nhập lý do báo cáo (Reason)." };

            if (string.IsNullOrWhiteSpace(request.Description))
                return new ApiResponse<ReportDetailResponse?> { StatusCode = 400, Message = "Vui lòng nhập mô tả chi tiết sự việc (Description)." };

            if (!Enum.TryParse<ReportTargetType>(request.TargetType?.Trim(), true, out var parsedTargetType))
            {
                return new ApiResponse<ReportDetailResponse?>
                {
                    StatusCode = 400,
                    Message = $"TargetType không hợp lệ. Các giá trị hỗ trợ: {string.Join(", ", Enum.GetNames<ReportTargetType>())}"
                };
            }

            Guid? resolvedFacilityId = request.FacilityId;
            Guid? ownerUserIdToNotify = null;
            int? requestedRefundPct = request.RequestedRefundPercentage;

            if (parsedTargetType == ReportTargetType.BOOKING)
            {
                if (!request.BookingId.HasValue)
                {
                    return new ApiResponse<ReportDetailResponse?>
                    {
                        StatusCode = 400,
                        Message = "BookingId là bắt buộc khi khiếu nại đơn đặt sân (TargetType = BOOKING)."
                    };
                }

                var booking = await _context.Bookings
                    .Include(b => b.CourtSlot)
                        .ThenInclude(cs => cs.Court)
                            .ThenInclude(c => c.Facility)
                    .Include(b => b.Participants)
                    .FirstOrDefaultAsync(b => b.Id == request.BookingId.Value);

                if (booking == null)
                {
                    return new ApiResponse<ReportDetailResponse?>
                    {
                        StatusCode = 404,
                        Message = "Không tìm thấy đơn đặt sân (Booking not found)."
                    };
                }

                bool isHostOrParticipant = booking.HostId == reporterId ||
                                           booking.Participants.Any(p => p.UserId == reporterId);

                if (!isHostOrParticipant)
                {
                    return new ApiResponse<ReportDetailResponse?>
                    {
                        StatusCode = 403,
                        Message = "Bạn chỉ có thể khiếu nại đơn đặt sân mà bạn là người đặt (Host) hoặc thành viên tham gia (Participant)."
                    };
                }

                // Prevent duplicate active reports on the same booking by the same user
                var existingActiveReport = await _context.SystemReports
                    .AnyAsync(r => r.BookingId == booking.Id
                                && r.ReporterId == reporterId
                                && (r.Status == ReportStatus.PENDING || r.Status == ReportStatus.OWNER_RESPONDED));

                if (existingActiveReport)
                {
                    return new ApiResponse<ReportDetailResponse?>
                    {
                        StatusCode = 400,
                        Message = "Bạn đã có một đơn khiếu nại đang chờ xử lý cho đơn đặt sân này."
                    };
                }

                resolvedFacilityId = booking.CourtSlot?.Court?.FacilityId;
                ownerUserIdToNotify = booking.CourtSlot?.Court?.Facility?.OwnerId;

                if (requestedRefundPct.HasValue)
                {
                    if (requestedRefundPct.Value < 0 || requestedRefundPct.Value > 100)
                    {
                        return new ApiResponse<ReportDetailResponse?>
                        {
                            StatusCode = 400,
                            Message = "RequestedRefundPercentage phải nằm trong khoảng từ 0 đến 100."
                        };
                    }
                }
                else
                {
                    var preset = _presetReasons.FirstOrDefault(r => r.Code.Equals(request.Reason.Trim(), StringComparison.OrdinalIgnoreCase));
                    requestedRefundPct = preset?.SuggestedRefundPercentage ?? 100;
                }
            }
            else if (parsedTargetType == ReportTargetType.FACILITY)
            {
                if (!request.FacilityId.HasValue)
                {
                    return new ApiResponse<ReportDetailResponse?>
                    {
                        StatusCode = 400,
                        Message = "FacilityId là bắt buộc khi báo cáo cụm sân (TargetType = FACILITY)."
                    };
                }

                var facility = await _context.Facilities.FirstOrDefaultAsync(f => f.Id == request.FacilityId.Value);
                if (facility == null)
                {
                    return new ApiResponse<ReportDetailResponse?>
                    {
                        StatusCode = 404,
                        Message = "Không tìm thấy cụm sân (Facility not found)."
                    };
                }

                resolvedFacilityId = facility.Id;
                ownerUserIdToNotify = facility.OwnerId;
                requestedRefundPct = null;
            }
            else if (parsedTargetType == ReportTargetType.USER)
            {
                if (!request.TargetUserId.HasValue)
                {
                    return new ApiResponse<ReportDetailResponse?>
                    {
                        StatusCode = 400,
                        Message = "TargetUserId là bắt buộc khi báo cáo người chơi (TargetType = USER)."
                    };
                }

                if (request.TargetUserId.Value == reporterId)
                {
                    return new ApiResponse<ReportDetailResponse?>
                    {
                        StatusCode = 400,
                        Message = "Bạn không thể tự báo cáo chính mình."
                    };
                }

                var targetUserExists = await _context.Accounts.AnyAsync(a => a.Id == request.TargetUserId.Value);
                if (!targetUserExists)
                {
                    return new ApiResponse<ReportDetailResponse?>
                    {
                        StatusCode = 404,
                        Message = "Không tìm thấy người dùng bị báo cáo (Target user not found)."
                    };
                }

                requestedRefundPct = null;
            }
            else if (parsedTargetType == ReportTargetType.COMMUNITY_POST)
            {
                if (!request.TargetObjectId.HasValue)
                {
                    return new ApiResponse<ReportDetailResponse?>
                    {
                        StatusCode = 400,
                        Message = "TargetObjectId (CommunityPostId) là bắt buộc khi báo cáo bài viết cộng đồng."
                    };
                }

                var postExists = await _context.CommunityPosts.AnyAsync(p => p.Id == request.TargetObjectId.Value);
                if (!postExists)
                {
                    return new ApiResponse<ReportDetailResponse?>
                    {
                        StatusCode = 404,
                        Message = "Không tìm thấy bài viết cộng đồng (Community post not found)."
                    };
                }

                requestedRefundPct = null;
            }

            var cleanEvidenceUrls = request.EvidenceImageUrls?
                .Where(u => !string.IsNullOrWhiteSpace(u))
                .Select(u => u.Trim())
                .ToList() ?? new List<string>();

            var report = new SystemReport
            {
                Id = Guid.NewGuid(),
                ReporterId = reporterId,
                TargetType = parsedTargetType,
                BookingId = parsedTargetType == ReportTargetType.BOOKING ? request.BookingId : null,
                FacilityId = resolvedFacilityId,
                TargetUserId = parsedTargetType == ReportTargetType.USER ? request.TargetUserId : null,
                TargetObjectId = request.TargetObjectId,
                Reason = request.Reason.Trim(),
                Description = request.Description.Trim(),
                EvidenceImageUrls = cleanEvidenceUrls.Any() ? JsonSerializer.Serialize(cleanEvidenceUrls) : null,
                RequestedRefundPercentage = requestedRefundPct,
                Status = ReportStatus.PENDING,
                CreatedAt = DateTimeOffset.UtcNow
            };

            _context.SystemReports.Add(report);

            // Log notification to CourtOwner if the report involves a Booking or Facility
            if (ownerUserIdToNotify.HasValue && ownerUserIdToNotify.Value != reporterId)
            {
                _context.NotificationLogs.Add(new NotificationLog
                {
                    Id = Guid.NewGuid(),
                    UserId = ownerUserIdToNotify.Value,
                    Title = "Có khiếu nại / báo cáo mới từ người chơi",
                    Body = $"Cụm sân của bạn vừa nhận được một báo cáo mới (Mã: {report.Id}, Lý do: {report.Reason}). Vui lòng kiểm tra và gửi phản hồi giải trình.",
                    Type = "REPORT",
                    IsRead = false,
                    CreatedAt = DateTimeOffset.UtcNow
                });
            }

            await _context.SaveChangesAsync();

            var detailRes = await GetReportDetailAsync(reporterId, "Player", report.Id);
            detailRes.StatusCode = 201;
            detailRes.Message = "Gửi đơn báo cáo / khiếu nại thành công.";
            return detailRes;
        }

        public async Task<ApiResponse<IEnumerable<ReportSummaryResponse>>> GetMyReportsAsync(Guid reporterId, string? status, string? targetType)
        {
            var query = _context.SystemReports
                .Include(r => r.Reporter)
                .Include(r => r.Facility)
                .Include(r => r.TargetUser)
                .Include(r => r.Booking)
                    .ThenInclude(b => b!.CourtSlot)
                        .ThenInclude(cs => cs.Court)
                            .ThenInclude(c => c.Facility)
                .Where(r => r.ReporterId == reporterId)
                .AsQueryable();

            if (!string.IsNullOrWhiteSpace(status) && Enum.TryParse<ReportStatus>(status.Trim(), true, out var parsedStatus))
            {
                query = query.Where(r => r.Status == parsedStatus);
            }

            if (!string.IsNullOrWhiteSpace(targetType) && Enum.TryParse<ReportTargetType>(targetType.Trim(), true, out var parsedTargetType))
            {
                query = query.Where(r => r.TargetType == parsedTargetType);
            }

            var reports = await query
                .OrderByDescending(r => r.CreatedAt)
                .ToListAsync();

            var result = reports.Select(MapToSummaryResponse).ToList();

            return new ApiResponse<IEnumerable<ReportSummaryResponse>>
            {
                StatusCode = 200,
                Message = "My reports retrieved successfully.",
                Data = result
            };
        }

        public async Task<ApiResponse<ReportDetailResponse?>> GetReportDetailAsync(Guid userId, string userRole, Guid reportId)
        {
            var report = await _context.SystemReports
                .Include(r => r.Reporter)
                .Include(r => r.Facility)
                .Include(r => r.TargetUser)
                .Include(r => r.ResolvedByAdmin)
                .Include(r => r.Booking)
                    .ThenInclude(b => b!.CourtSlot)
                        .ThenInclude(cs => cs.Court)
                            .ThenInclude(c => c.Facility)
                .FirstOrDefaultAsync(r => r.Id == reportId);

            if (report == null)
            {
                return new ApiResponse<ReportDetailResponse?>
                {
                    StatusCode = 404,
                    Message = "Không tìm thấy đơn báo cáo/khiếu nại (Report not found)."
                };
            }

            bool isReporter = report.ReporterId == userId;
            bool isAdmin = string.Equals(userRole, "Admin", StringComparison.OrdinalIgnoreCase);
            bool isFacilityOwner = (report.Facility != null && report.Facility.OwnerId == userId) ||
                                   (report.Booking?.CourtSlot?.Court?.Facility != null && report.Booking.CourtSlot.Court.Facility.OwnerId == userId);

            if (!isReporter && !isAdmin && !isFacilityOwner)
            {
                return new ApiResponse<ReportDetailResponse?>
                {
                    StatusCode = 403,
                    Message = "Bạn không có quyền xem chi tiết đơn khiếu nại này."
                };
            }

            var detail = MapToDetailResponse(report);

            return new ApiResponse<ReportDetailResponse?>
            {
                StatusCode = 200,
                Message = "Report detail retrieved successfully.",
                Data = detail
            };
        }

        public async Task<ApiResponse<ReportDetailResponse?>> UpdateReportAsync(Guid reporterId, Guid reportId, UpdateReportRequest request)
        {
            var report = await _context.SystemReports
                .FirstOrDefaultAsync(r => r.Id == reportId);

            if (report == null)
            {
                return new ApiResponse<ReportDetailResponse?>
                {
                    StatusCode = 404,
                    Message = "Không tìm thấy đơn báo cáo/khiếu nại."
                };
            }

            if (report.ReporterId != reporterId)
            {
                return new ApiResponse<ReportDetailResponse?>
                {
                    StatusCode = 403,
                    Message = "Bạn chỉ có thể chỉnh sửa đơn báo cáo do chính mình tạo."
                };
            }

            if (report.Status != ReportStatus.PENDING)
            {
                return new ApiResponse<ReportDetailResponse?>
                {
                    StatusCode = 400,
                    Message = $"Chỉ có thể chỉnh sửa đơn báo cáo khi đang ở trạng thái PENDING (Trạng thái hiện tại: {report.Status})."
                };
            }

            if (!string.IsNullOrWhiteSpace(request.Reason))
                report.Reason = request.Reason.Trim();

            if (!string.IsNullOrWhiteSpace(request.Description))
                report.Description = request.Description.Trim();

            if (request.EvidenceImageUrls != null)
            {
                var cleanUrls = request.EvidenceImageUrls
                    .Where(u => !string.IsNullOrWhiteSpace(u))
                    .Select(u => u.Trim())
                    .ToList();
                report.EvidenceImageUrls = cleanUrls.Any() ? JsonSerializer.Serialize(cleanUrls) : null;
            }

            if (request.RequestedRefundPercentage.HasValue && report.TargetType == ReportTargetType.BOOKING)
            {
                if (request.RequestedRefundPercentage.Value < 0 || request.RequestedRefundPercentage.Value > 100)
                {
                    return new ApiResponse<ReportDetailResponse?>
                    {
                        StatusCode = 400,
                        Message = "RequestedRefundPercentage phải nằm trong khoảng từ 0 đến 100."
                    };
                }
                report.RequestedRefundPercentage = request.RequestedRefundPercentage.Value;
            }

            report.UpdatedAt = DateTimeOffset.UtcNow;
            await _context.SaveChangesAsync();

            var detailRes = await GetReportDetailAsync(reporterId, "Player", report.Id);
            detailRes.Message = "Cập nhật đơn báo cáo / khiếu nại thành công.";
            return detailRes;
        }

        public async Task<ApiResponse<object?>> WithdrawReportAsync(Guid reporterId, Guid reportId, WithdrawReportRequest? request)
        {
            var report = await _context.SystemReports
                .FirstOrDefaultAsync(r => r.Id == reportId);

            if (report == null)
            {
                return new ApiResponse<object?>
                {
                    StatusCode = 404,
                    Message = "Không tìm thấy đơn báo cáo/khiếu nại."
                };
            }

            if (report.ReporterId != reporterId)
            {
                return new ApiResponse<object?>
                {
                    StatusCode = 403,
                    Message = "Bạn chỉ có thể rút đơn báo cáo do chính mình tạo."
                };
            }

            if (report.Status != ReportStatus.PENDING && report.Status != ReportStatus.OWNER_RESPONDED)
            {
                return new ApiResponse<object?>
                {
                    StatusCode = 400,
                    Message = $"Không thể rút đơn khiếu nại ở trạng thái {report.Status}."
                };
            }

            report.Status = ReportStatus.WITHDRAWN;
            if (!string.IsNullOrWhiteSpace(request?.Note))
            {
                report.Description = $"{report.Description} | [Người chơi rút đơn: {request.Note.Trim()}]";
            }
            report.UpdatedAt = DateTimeOffset.UtcNow;

            await _context.SaveChangesAsync();

            return new ApiResponse<object?>
            {
                StatusCode = 200,
                Message = "Đã rút đơn khiếu nại thành công (WITHDRAWN).",
                Data = new
                {
                    ReportId = report.Id,
                    Status = report.Status.ToString(),
                    UpdatedAt = report.UpdatedAt
                }
            };
        }

        private static List<string> DeserializeUrls(string? json)
        {
            if (string.IsNullOrWhiteSpace(json))
                return new List<string>();

            try
            {
                return JsonSerializer.Deserialize<List<string>>(json) ?? new List<string>();
            }
            catch
            {
                return json.Split(';', StringSplitOptions.RemoveEmptyEntries).Select(s => s.Trim()).ToList();
            }
        }

        private static ReportSummaryResponse MapToSummaryResponse(SystemReport r)
        {
            var facility = r.Facility ?? r.Booking?.CourtSlot?.Court?.Facility;
            return new ReportSummaryResponse
            {
                Id = r.Id,
                ReporterId = r.ReporterId,
                ReporterName = r.Reporter?.FullName ?? r.Reporter?.Username ?? "Unknown",
                TargetType = r.TargetType.ToString(),
                BookingId = r.BookingId,
                FacilityId = r.FacilityId ?? facility?.Id,
                FacilityName = facility?.Name,
                CourtName = r.Booking?.CourtSlot?.Court?.Name,
                BookingStartTime = r.Booking?.CourtSlot?.StartTime,
                BookingEndTime = r.Booking?.CourtSlot?.EndTime,
                BookingTotalAmount = r.Booking?.TotalAmount,
                TargetUserId = r.TargetUserId,
                TargetUserName = r.TargetUser != null ? (r.TargetUser.FullName ?? r.TargetUser.Username) : null,
                TargetObjectId = r.TargetObjectId,
                Reason = r.Reason,
                Description = r.Description,
                EvidenceImageUrls = DeserializeUrls(r.EvidenceImageUrls),
                RequestedRefundPercentage = r.RequestedRefundPercentage,
                Status = r.Status.ToString(),
                HasOwnerResponded = !string.IsNullOrWhiteSpace(r.OwnerResponse) || r.OwnerRespondedAt.HasValue,
                AppliedRefundPercentage = r.AppliedRefundPercentage,
                RefundedAmount = r.RefundedAmount,
                CreatedAt = r.CreatedAt,
                UpdatedAt = r.UpdatedAt
            };
        }

        private static ReportDetailResponse MapToDetailResponse(SystemReport r)
        {
            var facility = r.Facility ?? r.Booking?.CourtSlot?.Court?.Facility;
            return new ReportDetailResponse
            {
                Id = r.Id,
                ReporterId = r.ReporterId,
                ReporterName = r.Reporter?.FullName ?? r.Reporter?.Username ?? "Unknown",
                ReporterEmail = r.Reporter?.Email,
                ReporterPhone = r.Reporter?.Phone,
                TargetType = r.TargetType.ToString(),
                BookingId = r.BookingId,
                BookingStatus = r.Booking?.Status.ToString(),
                FacilityId = r.FacilityId ?? facility?.Id,
                FacilityName = facility?.Name,
                FacilityAddress = facility?.Address,
                CourtName = r.Booking?.CourtSlot?.Court?.Name,
                BookingStartTime = r.Booking?.CourtSlot?.StartTime,
                BookingEndTime = r.Booking?.CourtSlot?.EndTime,
                BookingTotalAmount = r.Booking?.TotalAmount,
                TargetUserId = r.TargetUserId,
                TargetUserName = r.TargetUser != null ? (r.TargetUser.FullName ?? r.TargetUser.Username) : null,
                TargetObjectId = r.TargetObjectId,
                Reason = r.Reason,
                Description = r.Description,
                EvidenceImageUrls = DeserializeUrls(r.EvidenceImageUrls),
                RequestedRefundPercentage = r.RequestedRefundPercentage,
                Status = r.Status.ToString(),
                HasOwnerResponded = !string.IsNullOrWhiteSpace(r.OwnerResponse) || r.OwnerRespondedAt.HasValue,
                OwnerResponse = r.OwnerResponse,
                OwnerEvidenceUrls = DeserializeUrls(r.OwnerEvidenceUrls),
                OwnerRespondedAt = r.OwnerRespondedAt,
                AdminNote = r.AdminNote,
                ResolvedByAdminId = r.ResolvedByAdminId,
                ResolvedByAdminName = r.ResolvedByAdmin != null ? (r.ResolvedByAdmin.FullName ?? r.ResolvedByAdmin.Username) : null,
                ResolvedAt = r.ResolvedAt,
                AppliedRefundPercentage = r.AppliedRefundPercentage,
                RefundedAmount = r.RefundedAmount,
                CreatedAt = r.CreatedAt,
                UpdatedAt = r.UpdatedAt
            };
        }
    }
}
