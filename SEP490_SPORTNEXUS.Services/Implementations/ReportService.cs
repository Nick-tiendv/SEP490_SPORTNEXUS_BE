using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Bookings;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Finances;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.System;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using SEP490_SPORTNEXUS_BE.Repositories.Repository;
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
        private readonly IWalletRepository _walletRepo;

        public ReportService(ApplicationDbContext context, IWalletRepository walletRepo)
        {
            _context = context;
            _walletRepo = walletRepo;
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
            bool isFacilityOwner = IsReportOwnedByCourtOwner(report, userId);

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

        // =========================================================================
        // ROLE COURTOWNER (PART 2)
        // =========================================================================

        public async Task<ApiResponse<OwnerReportListResponse>> GetOwnerReportsAsync(Guid ownerId, OwnerReportFilterRequest filter)
        {
            int pageIndex = filter.PageIndex < 1 ? 1 : filter.PageIndex;
            int pageSize = filter.PageSize < 1 ? 20 : (filter.PageSize > 100 ? 100 : filter.PageSize);

            var query = _context.SystemReports
                .AsNoTracking()
                .Include(r => r.Reporter)
                .Include(r => r.Facility)
                .Include(r => r.TargetUser)
                .Include(r => r.ResolvedByAdmin)
                .Include(r => r.Booking)
                    .ThenInclude(b => b!.CourtSlot)
                        .ThenInclude(cs => cs.Court)
                            .ThenInclude(c => c.Facility)
                .Where(r => (r.Facility != null && r.Facility.OwnerId == ownerId) ||
                            (r.Booking != null && r.Booking.CourtSlot.Court.Facility.OwnerId == ownerId))
                .AsQueryable();

            if (filter.FacilityId.HasValue)
            {
                var facId = filter.FacilityId.Value;
                query = query.Where(r => r.FacilityId == facId ||
                                         (r.Booking != null && r.Booking.CourtSlot.Court.FacilityId == facId));
            }

            if (filter.CourtId.HasValue)
            {
                var courtId = filter.CourtId.Value;
                query = query.Where(r => r.Booking != null && r.Booking.CourtSlot.CourtId == courtId);
            }

            if (!string.IsNullOrWhiteSpace(filter.Status))
            {
                if (!Enum.TryParse<ReportStatus>(filter.Status.Trim(), true, out var parsedStatus))
                {
                    return new ApiResponse<OwnerReportListResponse>
                    {
                        StatusCode = 400,
                        Message = $"Trạng thái lọc không hợp lệ. Hỗ trợ: {string.Join(", ", Enum.GetNames<ReportStatus>())}"
                    };
                }
                query = query.Where(r => r.Status == parsedStatus);
            }

            if (!string.IsNullOrWhiteSpace(filter.TargetType))
            {
                if (!Enum.TryParse<ReportTargetType>(filter.TargetType.Trim(), true, out var parsedTargetType))
                {
                    return new ApiResponse<OwnerReportListResponse>
                    {
                        StatusCode = 400,
                        Message = $"TargetType không hợp lệ. Hỗ trợ: {string.Join(", ", Enum.GetNames<ReportTargetType>())}"
                    };
                }
                query = query.Where(r => r.TargetType == parsedTargetType);
            }

            if (filter.FromDate.HasValue)
            {
                query = query.Where(r => r.CreatedAt >= filter.FromDate.Value);
            }

            if (filter.ToDate.HasValue)
            {
                query = query.Where(r => r.CreatedAt <= filter.ToDate.Value);
            }

            if (!string.IsNullOrWhiteSpace(filter.SearchKeyword))
            {
                var kw = filter.SearchKeyword.Trim().ToLower();
                query = query.Where(r =>
                    r.Reason.ToLower().Contains(kw) ||
                    r.Description.ToLower().Contains(kw) ||
                    (r.Reporter != null && (
                        r.Reporter.FullName.ToLower().Contains(kw) ||
                        r.Reporter.Username.ToLower().Contains(kw) ||
                        r.Reporter.Phone.ToLower().Contains(kw) ||
                        r.Reporter.Email.ToLower().Contains(kw)
                    ))
                );
            }

            var allMatching = await query
                .OrderByDescending(r => r.CreatedAt)
                .ToListAsync();

            var pagedItems = allMatching
                .Skip((pageIndex - 1) * pageSize)
                .Take(pageSize)
                .Select(MapToDetailResponse)
                .ToList();

            var responseData = new OwnerReportListResponse
            {
                TotalCount = allMatching.Count,
                PendingCount = allMatching.Count(r => r.Status == ReportStatus.PENDING),
                OwnerRespondedCount = allMatching.Count(r => r.Status == ReportStatus.OWNER_RESPONDED),
                ResolvedRefundedCount = allMatching.Count(r => r.Status == ReportStatus.RESOLVED_REFUNDED),
                ResolvedNoRefundCount = allMatching.Count(r => r.Status == ReportStatus.RESOLVED_NO_REFUND),
                RejectedOrWithdrawnCount = allMatching.Count(r => r.Status == ReportStatus.REJECTED || r.Status == ReportStatus.WITHDRAWN),
                PageIndex = pageIndex,
                PageSize = pageSize,
                Items = pagedItems
            };

            return new ApiResponse<OwnerReportListResponse>
            {
                StatusCode = 200,
                Message = "Danh sách khiếu nại/báo cáo tại cụm sân của bạn đã được tải thành công.",
                Data = responseData
            };
        }

        public async Task<ApiResponse<ReportDetailResponse?>> GetOwnerReportDetailAsync(Guid ownerId, Guid reportId)
        {
            var report = await _context.SystemReports
                .AsNoTracking()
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
                    Message = "Không tìm thấy đơn báo cáo/khiếu nại."
                };
            }

            if (!IsReportOwnedByCourtOwner(report, ownerId))
            {
                return new ApiResponse<ReportDetailResponse?>
                {
                    StatusCode = 403,
                    Message = "Đơn khiếu nại này không thuộc cụm sân do bạn quản lý."
                };
            }

            return new ApiResponse<ReportDetailResponse?>
            {
                StatusCode = 200,
                Message = "Chi tiết đơn khiếu nại đã được tải thành công.",
                Data = MapToDetailResponse(report)
            };
        }

        public async Task<ApiResponse<ReportDetailResponse?>> RespondToReportAsync(Guid ownerId, Guid reportId, OwnerRespondReportRequest request)
        {
            if (string.IsNullOrWhiteSpace(request.OwnerResponse))
            {
                return new ApiResponse<ReportDetailResponse?>
                {
                    StatusCode = 400,
                    Message = "Vui lòng nhập nội dung phản hồi / giải trình của chủ sân (OwnerResponse)."
                };
            }

            var report = await _context.SystemReports
                .Include(r => r.Facility)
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
                    Message = "Không tìm thấy đơn báo cáo/khiếu nại."
                };
            }

            if (!IsReportOwnedByCourtOwner(report, ownerId))
            {
                return new ApiResponse<ReportDetailResponse?>
                {
                    StatusCode = 403,
                    Message = "Bạn không có quyền gửi giải trình cho đơn khiếu nại không thuộc cụm sân của mình."
                };
            }

            if (report.Status != ReportStatus.PENDING && report.Status != ReportStatus.OWNER_RESPONDED)
            {
                return new ApiResponse<ReportDetailResponse?>
                {
                    StatusCode = 400,
                    Message = $"Chỉ có thể gửi hoặc cập nhật giải trình khi đơn đang ở trạng thái PENDING hoặc OWNER_RESPONDED (Trạng thái hiện tại: {report.Status})."
                };
            }

            var cleanUrls = request.OwnerEvidenceUrls?
                .Where(u => !string.IsNullOrWhiteSpace(u))
                .Select(u => u.Trim())
                .ToList() ?? new List<string>();

            report.OwnerResponse = request.OwnerResponse.Trim();
            if (request.OwnerEvidenceUrls != null)
            {
                report.OwnerEvidenceUrls = cleanUrls.Any() ? JsonSerializer.Serialize(cleanUrls) : null;
            }
            report.OwnerRespondedAt = DateTimeOffset.UtcNow;
            report.Status = ReportStatus.OWNER_RESPONDED;
            report.UpdatedAt = DateTimeOffset.UtcNow;

            var facilityName = report.Facility?.Name ?? report.Booking?.CourtSlot?.Court?.Facility?.Name ?? "Cụm sân";
            _context.NotificationLogs.Add(new NotificationLog
            {
                Id = Guid.NewGuid(),
                UserId = report.ReporterId,
                Title = "Chủ sân đã phản hồi đơn khiếu nại của bạn",
                Body = $"Chủ sân '{facilityName}' đã gửi phản hồi giải trình cho đơn khiếu nại (Mã: {report.Id}). Ban quản trị sẽ xem xét và đưa ra quyết định sớm nhất.",
                Type = "REPORT",
                IsRead = false,
                CreatedAt = DateTimeOffset.UtcNow
            });

            await _context.SaveChangesAsync();

            var detailRes = await GetOwnerReportDetailAsync(ownerId, report.Id);
            detailRes.Message = "Gửi phản hồi giải trình khiếu nại thành công (OWNER_RESPONDED).";
            return detailRes;
        }

        public async Task<ApiResponse<object?>> OwnerAcceptRefundAsync(Guid ownerId, Guid reportId, OwnerAcceptRefundReportRequest? request)
        {
            using var tx = await _context.Database.BeginTransactionAsync();
            try
            {
                var report = await _context.SystemReports
                    .Include(r => r.Facility)
                    .Include(r => r.Booking)
                        .ThenInclude(b => b!.CourtSlot)
                            .ThenInclude(cs => cs.Court)
                                .ThenInclude(c => c.Facility)
                    .Include(r => r.Booking)
                        .ThenInclude(b => b!.Participants)
                    .FirstOrDefaultAsync(r => r.Id == reportId);

                if (report == null)
                {
                    return new ApiResponse<object?>
                    {
                        StatusCode = 404,
                        Message = "Không tìm thấy đơn báo cáo/khiếu nại."
                    };
                }

                if (!IsReportOwnedByCourtOwner(report, ownerId))
                {
                    return new ApiResponse<object?>
                    {
                        StatusCode = 403,
                        Message = "Bạn không có quyền xử lý đơn khiếu nại không thuộc cụm sân của mình."
                    };
                }

                if (report.Status != ReportStatus.PENDING && report.Status != ReportStatus.OWNER_RESPONDED)
                {
                    return new ApiResponse<object?>
                    {
                        StatusCode = 400,
                        Message = $"Đơn khiếu nại này đã được giải quyết hoặc đóng (Trạng thái hiện tại: {report.Status})."
                    };
                }

                if (report.TargetType != ReportTargetType.BOOKING || report.Booking == null)
                {
                    return new ApiResponse<object?>
                    {
                        StatusCode = 400,
                        Message = "Chức năng đồng ý hoàn tiền chỉ áp dụng cho khiếu nại gắn với đơn đặt sân (TargetType = BOOKING)."
                    };
                }

                int refundPct = request?.RefundPercentage ?? report.RequestedRefundPercentage ?? 100;
                if (refundPct < 1 || refundPct > 100)
                {
                    return new ApiResponse<object?>
                    {
                        StatusCode = 400,
                        Message = "Mức phần trăm hoàn tiền (RefundPercentage) phải nằm trong khoảng từ 1 đến 100."
                    };
                }

                string ownerNote = !string.IsNullOrWhiteSpace(request?.OwnerResponse)
                    ? request!.OwnerResponse!.Trim()
                    : $"Chủ sân đồng ý giải quyết khiếu nại và hoàn {refundPct}% tiền đặt sân cho khách hàng.";

                var cleanUrls = request?.OwnerEvidenceUrls?
                    .Where(u => !string.IsNullOrWhiteSpace(u))
                    .Select(u => u.Trim())
                    .ToList() ?? new List<string>();

                decimal refundedAmount = await ExecuteBookingRefundForReportAsync(
                    report.Booking,
                    ownerId,
                    refundPct,
                    $"[Chủ sân chấp thuận khiếu nại #{report.Id}] {ownerNote}",
                    "REFUNDED_BY_OWNER_REPORT",
                    request?.LockSlotForMaintenance == true
                );

                report.OwnerResponse = ownerNote;
                if (request?.OwnerEvidenceUrls != null)
                {
                    report.OwnerEvidenceUrls = cleanUrls.Any() ? JsonSerializer.Serialize(cleanUrls) : null;
                }
                report.OwnerRespondedAt = DateTimeOffset.UtcNow;
                report.Status = ReportStatus.RESOLVED_REFUNDED;
                report.AppliedRefundPercentage = refundPct;
                report.RefundedAmount = refundedAmount;
                report.ResolvedAt = DateTimeOffset.UtcNow;
                report.AdminNote = $"[Tự động đóng đơn] Chủ sân đã chủ động đồng ý hoàn {refundPct}% ({refundedAmount:N0}đ) cho người chơi.";
                report.UpdatedAt = DateTimeOffset.UtcNow;

                var facilityName = report.Facility?.Name ?? report.Booking?.CourtSlot?.Court?.Facility?.Name ?? "Cụm sân";
                _context.NotificationLogs.Add(new NotificationLog
                {
                    Id = Guid.NewGuid(),
                    UserId = report.ReporterId,
                    Title = "Khiếu nại của bạn đã được chủ sân chấp thuận hoàn tiền",
                    Body = $"Chủ sân '{facilityName}' đã đồng ý giải quyết khiếu nại và hoàn lại {refundPct}% ({refundedAmount:N0}đ) vào ví của bạn.",
                    Type = "REPORT",
                    IsRead = false,
                    CreatedAt = DateTimeOffset.UtcNow
                });

                await _context.SaveChangesAsync();
                await tx.CommitAsync();

                return new ApiResponse<object?>
                {
                    StatusCode = 200,
                    Message = $"Đã chấp thuận khiếu nại và hoàn {refundPct}% ({refundedAmount:N0}đ) về ví khách hàng thành công.",
                    Data = new
                    {
                        ReportId = report.Id,
                        BookingId = report.BookingId,
                        Status = report.Status.ToString(),
                        BookingStatus = report.Booking?.Status.ToString(),
                        SlotStatus = report.Booking?.CourtSlot?.Status.ToString(),
                        AppliedRefundPercentage = refundPct,
                        RefundedAmount = refundedAmount,
                        ResolvedAt = report.ResolvedAt
                    }
                };
            }
            catch (Exception ex)
            {
                await tx.RollbackAsync();
                return new ApiResponse<object?>
                {
                    StatusCode = 500,
                    Message = "Lỗi hệ thống khi xử lý hoàn tiền khiếu nại: " + ex.Message,
                    Data = null
                };
            }
        }

        private async Task<decimal> ExecuteBookingRefundForReportAsync(
            Booking booking,
            Guid actorId,
            int refundPercentage,
            string reasonText,
            string transactionStatus,
            bool lockSlotForMaintenance)
        {
            bool isWalkIn = !string.IsNullOrWhiteSpace(booking.DynamicQRCode) &&
                            booking.DynamicQRCode.StartsWith("WALKIN|", StringComparison.OrdinalIgnoreCase);

            decimal refundRatio = refundPercentage / 100m;
            decimal targetTotalRefund = isWalkIn ? 0m : Math.Round(booking.TotalAmount * refundRatio, 0);

            var existingCancel = await _context.BookingCancellations
                .FirstOrDefaultAsync(bc => bc.BookingId == booking.Id);

            decimal actualRefundIssued = 0m;

            if (booking.Status != BookingStatus.CANCELLED)
            {
                decimal penaltyAmount = isWalkIn ? 0m : Math.Max(0m, booking.TotalAmount - targetTotalRefund);

                if (existingCancel == null)
                {
                    _context.BookingCancellations.Add(new BookingCancellation
                    {
                        Id = Guid.NewGuid(),
                        BookingId = booking.Id,
                        CancelledBy = actorId,
                        Reason = reasonText,
                        RefundAmount = targetTotalRefund,
                        PenaltyAmount = penaltyAmount
                    });
                }
                else
                {
                    existingCancel.Reason = reasonText;
                    existingCancel.RefundAmount = targetTotalRefund;
                    existingCancel.PenaltyAmount = penaltyAmount;
                }

                if (!isWalkIn && targetTotalRefund > 0)
                {
                    decimal totalRefundedToFriends = 0m;
                    var paidFriends = booking.Participants
                        .Where(p => p.UserId != booking.HostId && p.PaymentStatus == PaymentStatus.PAID && p.AmountContributed > 0)
                        .ToList();

                    foreach (var friendPart in paidFriends)
                    {
                        decimal friendRefund = Math.Round(friendPart.AmountContributed * refundRatio, 0);
                        if (friendRefund > 0)
                        {
                            var friendWallet = await _walletRepo.GetOrCreateWalletAsync(friendPart.UserId);
                            friendWallet.Balance += friendRefund;
                            _context.Wallets.Update(friendWallet);

                            var friendAcc = await _context.Accounts.FirstOrDefaultAsync(a => a.Id == friendPart.UserId);
                            if (friendAcc != null)
                            {
                                friendAcc.WalletBalance = friendWallet.Balance;
                            }

                            _context.Transactions.Add(new Transaction
                            {
                                Id = Guid.NewGuid(),
                                WalletId = friendWallet.Id,
                                Type = TransactionType.REFUND,
                                Amount = friendRefund,
                                Status = transactionStatus,
                                ReferenceId = booking.Id
                            });

                            totalRefundedToFriends += friendRefund;
                        }
                        friendPart.PaymentStatus = PaymentStatus.REFUNDED;
                    }

                    decimal hostRefundAmount = Math.Max(0m, targetTotalRefund - totalRefundedToFriends);
                    if (hostRefundAmount > 0)
                    {
                        var hostWallet = await _walletRepo.GetOrCreateWalletAsync(booking.HostId);
                        hostWallet.Balance += hostRefundAmount;
                        _context.Wallets.Update(hostWallet);

                        var hostAcc = await _context.Accounts.FirstOrDefaultAsync(a => a.Id == booking.HostId);
                        if (hostAcc != null)
                        {
                            hostAcc.WalletBalance = hostWallet.Balance;
                        }

                        _context.Transactions.Add(new Transaction
                        {
                            Id = Guid.NewGuid(),
                            WalletId = hostWallet.Id,
                            Type = TransactionType.REFUND,
                            Amount = hostRefundAmount,
                            Status = transactionStatus,
                            ReferenceId = booking.Id
                        });
                    }

                    var hostPart = booking.Participants.FirstOrDefault(p => p.UserId == booking.HostId);
                    if (hostPart != null)
                    {
                        hostPart.PaymentStatus = PaymentStatus.REFUNDED;
                    }

                    actualRefundIssued = targetTotalRefund;
                }

                booking.Status = BookingStatus.CANCELLED;
            }
            else
            {
                // Booking was already cancelled earlier (e.g. player cancelled late with 0% or 50% refund),
                // so issue the remaining difference up to targetTotalRefund
                decimal alreadyRefunded = existingCancel?.RefundAmount ?? 0m;
                decimal additionalRefund = Math.Max(0m, targetTotalRefund - alreadyRefunded);

                if (!isWalkIn && additionalRefund > 0)
                {
                    var hostWallet = await _walletRepo.GetOrCreateWalletAsync(booking.HostId);
                    hostWallet.Balance += additionalRefund;
                    _context.Wallets.Update(hostWallet);

                    var hostAcc = await _context.Accounts.FirstOrDefaultAsync(a => a.Id == booking.HostId);
                    if (hostAcc != null)
                    {
                        hostAcc.WalletBalance = hostWallet.Balance;
                    }

                    _context.Transactions.Add(new Transaction
                    {
                        Id = Guid.NewGuid(),
                        WalletId = hostWallet.Id,
                        Type = TransactionType.REFUND,
                        Amount = additionalRefund,
                        Status = transactionStatus,
                        ReferenceId = booking.Id
                    });

                    if (existingCancel != null)
                    {
                        existingCancel.RefundAmount += additionalRefund;
                        existingCancel.PenaltyAmount = Math.Max(0m, booking.TotalAmount - existingCancel.RefundAmount);
                        existingCancel.Reason = $"{existingCancel.Reason} | {reasonText}";
                    }

                    actualRefundIssued = additionalRefund;
                }
            }

            if (booking.CourtSlot != null)
            {
                if (lockSlotForMaintenance)
                {
                    booking.CourtSlot.Status = CourtSlotStatus.Maintenance;
                }
                else if (booking.CourtSlot.Status == CourtSlotStatus.Booked)
                {
                    booking.CourtSlot.Status = CourtSlotStatus.Available;
                }
            }

            return actualRefundIssued;
        }

        private static bool IsReportOwnedByCourtOwner(SystemReport report, Guid ownerId)
        {
            if (report.Facility != null && report.Facility.OwnerId == ownerId)
                return true;

            if (report.Booking?.CourtSlot?.Court?.Facility != null &&
                report.Booking.CourtSlot.Court.Facility.OwnerId == ownerId)
                return true;

            return false;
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

