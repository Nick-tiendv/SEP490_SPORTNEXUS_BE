using Microsoft.Extensions.Logging;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Socials;
using SEP490_SPORTNEXUS_BE.Services.Helpers;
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
        private readonly Microsoft.Extensions.Logging.ILogger<ReportService> _logger;

        private static string Truncate(string value, int max) => value.Length <= max ? value : value[..max];

        /// <summary>Báo tác giả bài viết / bình luận bị ẩn do vi phạm</summary>
        private void AddContentNotification(Guid userId, string title, string body, Guid reportId) =>
            _context.NotificationLogs.Add(new NotificationLog
            {
                Id = Guid.NewGuid(), UserId = userId, Title = title, Body = body, Type = "COMMUNITY",
                ReferenceType = "REPORT", ReferenceId = reportId, IsRead = false, CreatedAt = DateTimeOffset.UtcNow
            });

        /// <summary>
        /// Lưu thay đổi, trả về các thông báo vừa ghi trong lần lưu này để đẩy realtime (SignalR / FCM) sau khi lưu / commit.
        /// Mọi thông báo của module Khiếu nại ghi thẳng NotificationLogs nên phải đẩy qua đây
        /// </summary>
        private async Task<List<NotificationLog>> SaveWithNotificationsAsync(System.Threading.CancellationToken ct = default)
        {
            var added = _context.ChangeTracker.Entries<NotificationLog>().Where(e => e.State == EntityState.Added).Select(e => e.Entity).ToList();
            await _context.SaveChangesAsync(ct);
            return added;
        }

        private Task PushAsync(List<NotificationLog> logs) => NotificationPush.PushAsync(_context, _pusher, logs, _logger);
        private readonly IWalletRepository _walletRepo;
        private readonly Microsoft.Extensions.Configuration.IConfiguration _configuration;

        private readonly INotificationPusher _pusher;

        public ReportService(ApplicationDbContext context, IWalletRepository walletRepo, Microsoft.Extensions.Configuration.IConfiguration configuration, Microsoft.Extensions.Logging.ILogger<ReportService> logger,
            INotificationPusher pusher)
        {
            _pusher = pusher;
            _configuration = configuration;
            _logger = logger;
            _context = context;
            _walletRepo = walletRepo;
        }

        private static List<ReportReasonOptionResponse> PresetReasons => new()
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
            new ReportReasonOptionResponse
            {
                Code = "SKILL_MISREPRESENTATION",
                TargetType = "USER",
                Title = "Khai gian trình độ / Elo",
                Description = $"Trình độ thật khác hẳn Elo / khảo sát đã khai (khai thấp để đánh giải dưới cấp hoặc khai cao). Admin xác nhận sẽ đặt lại Elo, trừ {-SkillRatingService.MisrepresentationPenalty:0} điểm Fair Play và khóa khảo sát môn đó.",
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
            // POST_COMMENT reasons
            new ReportReasonOptionResponse
            {
                Code = "INAPPROPRIATE_COMMENT",
                TargetType = "POST_COMMENT",
                Title = "Bình luận xúc phạm / spam / nội dung phản cảm",
                Description = "Bình luận vi phạm tiêu chuẩn cộng đồng. Admin xác nhận có thể ẩn bình luận và trừ điểm Fair Play người viết.",
                SuggestedRefundPercentage = null
            },
            // FACILITY_REVIEW reasons (chủ sân báo cáo đánh giá)
            new ReportReasonOptionResponse
            {
                Code = "FAKE_OR_ABUSIVE_REVIEW",
                TargetType = "FACILITY_REVIEW",
                Title = "Đánh giá sai sự thật / xúc phạm / spam",
                Description = "Đánh giá có nội dung bịa đặt, lời lẽ xúc phạm hoặc quảng cáo. Admin xác nhận sẽ ẩn đánh giá.",
                SuggestedRefundPercentage = null
            },
            // MATCH reasons
            new ReportReasonOptionResponse
            {
                Code = "WRONG_MATCH_RESULT",
                TargetType = "MATCH",
                Title = "Kết quả trận bị nhập sai",
                Description = "Tỉ số / bên thắng được nhập không đúng với diễn biến trận đấu.",
                SuggestedRefundPercentage = null
            },
            new ReportReasonOptionResponse
            {
                Code = "MATCH_MISCONDUCT",
                TargetType = "MATCH",
                Title = "Đối thủ / trọng tài vi phạm trong trận",
                Description = "Đánh thay người, gian lận, xử ép hoặc hành vi phi thể thao trong trận đấu.",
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
            IEnumerable<ReportReasonOptionResponse> query = PresetReasons;
            if (!string.IsNullOrWhiteSpace(targetType))
            {
                var normalized = targetType.Trim().ToUpperInvariant();
                query = PresetReasons.Where(r => r.TargetType == normalized || r.TargetType == "ALL");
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
            // Tác giả bài viết / bình luận bị báo cáo (gắn làm TargetUserId để Admin trừ được Fair Play)
            Guid? contentAuthorId = null;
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

                // Đơn đã chơi: chỉ khiếu nại trong hạn sau khi hết ca; quá hạn thì tiền đã chuyển cho chủ sân
                // Đơn đã hủy: hạn tính từ lúc hủy hoặc giờ kết thúc ca, lấy mốc muộn hơn (tránh khiếu nại đơn hủy sau nhiều tuần)
                var complaintWindow = PlatformSettings.BookingComplaintWindow;
                DateTimeOffset? windowStart = booking.CourtSlot?.EndTime;
                if (booking.Status == BookingStatus.CANCELLED)
                {
                    var cancelledAt = await _context.BookingCancellations.Where(c => c.BookingId == booking.Id)
                        .MinAsync(c => (DateTimeOffset?)c.CreatedAt);
                    if (cancelledAt.HasValue && (windowStart == null || cancelledAt > windowStart)) windowStart = cancelledAt;
                }
                if (windowStart.HasValue && windowStart.Value + complaintWindow <= DateTimeOffset.UtcNow)
                {
                    return new ApiResponse<ReportDetailResponse?>
                    {
                        StatusCode = 400,
                        Message = booking.Status == BookingStatus.CANCELLED
                            ? $"Đã quá hạn khiếu nại đơn đặt sân đã hủy ({complaintWindow.TotalHours:0} giờ sau khi hủy / hết giờ chơi)."
                            : $"Đã quá hạn khiếu nại đơn đặt sân ({complaintWindow.TotalHours:0} giờ sau khi hết giờ chơi)."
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
                    var preset = PresetReasons.FirstOrDefault(r => r.Code.Equals(request.Reason.Trim(), StringComparison.OrdinalIgnoreCase));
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

                var reportedPost = await _context.CommunityPosts.Where(p => p.Id == request.TargetObjectId.Value && !p.IsDeleted)
                    .Select(p => new { p.AuthorId, p.IsHidden }).FirstOrDefaultAsync();
                var postAuthor = reportedPost?.AuthorId;
                if (postAuthor == null)
                {
                    return new ApiResponse<ReportDetailResponse?>
                    {
                        StatusCode = 404,
                        Message = "Không tìm thấy bài viết cộng đồng (Community post not found)."
                    };
                }
                if (postAuthor == reporterId)
                    return new ApiResponse<ReportDetailResponse?> { StatusCode = 400, Message = "Bạn không thể báo cáo bài viết của chính mình." };
                if (reportedPost!.IsHidden)
                    return new ApiResponse<ReportDetailResponse?> { StatusCode = 400, Message = "Bài viết đã bị ẩn do vi phạm, không cần báo cáo thêm." };
                contentAuthorId = postAuthor;

                requestedRefundPct = null;
            }

            else if (parsedTargetType == ReportTargetType.POST_COMMENT)
            {
                if (!request.TargetObjectId.HasValue)
                    return new ApiResponse<ReportDetailResponse?> { StatusCode = 400, Message = "TargetObjectId (id bình luận) là bắt buộc khi báo cáo bình luận." };
                var comment = await _context.PostComments.AsNoTracking()
                    .Where(c => c.Id == request.TargetObjectId.Value && !c.IsDeleted && !c.Post.IsDeleted)
                    .Select(c => new { c.UserId, Hidden = c.IsHidden || c.Post.IsHidden }).FirstOrDefaultAsync();
                if (comment == null)
                    return new ApiResponse<ReportDetailResponse?> { StatusCode = 404, Message = "Không tìm thấy bình luận." };
                if (comment.UserId == reporterId)
                    return new ApiResponse<ReportDetailResponse?> { StatusCode = 400, Message = "Bạn không thể báo cáo bình luận của chính mình." };
                if (comment.Hidden)
                    return new ApiResponse<ReportDetailResponse?> { StatusCode = 400, Message = "Bình luận đã bị ẩn do vi phạm, không cần báo cáo thêm." };
                contentAuthorId = comment.UserId;
                requestedRefundPct = null;
            }

            else if (parsedTargetType == ReportTargetType.FACILITY_REVIEW)
            {
                if (!request.TargetObjectId.HasValue)
                    return new ApiResponse<ReportDetailResponse?> { StatusCode = 400, Message = "TargetObjectId (id đánh giá) là bắt buộc khi báo cáo đánh giá cơ sở." };
                var review = await _context.FacilityReviews.AsNoTracking()
                    .Where(r => r.Id == request.TargetObjectId.Value && !r.IsDeleted && !r.Facility.IsDeleted)
                    .Select(r => new { r.UserId, r.FacilityId, r.IsHidden, r.Facility.OwnerId }).FirstOrDefaultAsync();
                if (review == null)
                    return new ApiResponse<ReportDetailResponse?> { StatusCode = 404, Message = "Không tìm thấy đánh giá." };
                if (review.OwnerId != reporterId)
                    return new ApiResponse<ReportDetailResponse?> { StatusCode = 403, Message = "Chỉ chủ cơ sở được báo cáo đánh giá của cơ sở mình." };
                if (review.IsHidden)
                    return new ApiResponse<ReportDetailResponse?> { StatusCode = 400, Message = "Đánh giá này đã bị ẩn." };
                bool duplicate = await _context.SystemReports.AnyAsync(r => !r.IsDeleted && r.TargetType == ReportTargetType.FACILITY_REVIEW
                    && r.TargetObjectId == request.TargetObjectId && (r.Status == ReportStatus.PENDING || r.Status == ReportStatus.OWNER_RESPONDED));
                if (duplicate)
                    return new ApiResponse<ReportDetailResponse?> { StatusCode = 400, Message = "Đánh giá này đã có báo cáo đang chờ xử lý." };
                contentAuthorId = review.UserId;
                resolvedFacilityId = review.FacilityId;
                requestedRefundPct = null;
            }

            else if (parsedTargetType == ReportTargetType.MATCH)
            {
                if (!request.TargetObjectId.HasValue)
                    return new ApiResponse<ReportDetailResponse?> { StatusCode = 400, Message = "TargetObjectId (id trận đấu) là bắt buộc khi khiếu nại kết quả trận." };
                var match = await _context.BracketMatches.Include(m => m.Tournament)
                    .FirstOrDefaultAsync(m => m.Id == request.TargetObjectId.Value && !m.IsDeleted);
                if (match == null)
                    return new ApiResponse<ReportDetailResponse?> { StatusCode = 404, Message = "Không tìm thấy trận đấu." };
                if (match.Status != "FINISHED" || match.FinishedAt == null)
                    return new ApiResponse<ReportDetailResponse?> { StatusCode = 400, Message = "Trận đấu chưa có kết quả." };

                // Chỉ người thi đấu trận đó (đấu thủ đơn hoặc thành viên đội) được khiếu nại
                var sides = await _context.TournamentParticipants.AsNoTracking()
                    .Where(p => p.Id == match.Participant1Id || p.Id == match.Participant2Id).Select(p => new { p.UserId, p.TeamId }).ToListAsync();
                var teamIds = sides.Where(x => x.TeamId.HasValue).Select(x => x.TeamId!.Value).ToList();
                bool isPlayer = sides.Any(x => x.UserId == reporterId)
                    || await _context.TeamMembers.AnyAsync(m => teamIds.Contains(m.TeamId) && m.AccountId == reporterId && !m.IsDeleted);
                if (!isPlayer)
                    return new ApiResponse<ReportDetailResponse?> { StatusCode = 403, Message = "Chỉ người thi đấu trận này mới được khiếu nại kết quả." };

                int minutes = match.Tournament.MatchComplaintMinutes ?? TournamentRules.MatchComplaintMinutes;
                if (match.FinishedAt.Value.AddMinutes(minutes) <= DateTimeOffset.UtcNow)
                    return new ApiResponse<ReportDetailResponse?> { StatusCode = 400, Message = $"Đã quá hạn khiếu nại kết quả trận ({minutes} phút sau khi trận kết thúc)." };

                resolvedFacilityId = match.Tournament.FacilityId;
                ownerUserIdToNotify = match.Tournament.OrganizerId;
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
                TargetUserId = parsedTargetType == ReportTargetType.USER ? request.TargetUserId : contentAuthorId,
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
                    Body = parsedTargetType == ReportTargetType.MATCH
                        ? $"Có khiếu nại kết quả trận đấu trong giải bạn tổ chức (Mã: {report.Id}, Lý do: {report.Reason}). Hãy kiểm tra và sửa tỉ số nếu cần."
                        : $"Cụm sân của bạn vừa nhận được một báo cáo mới (Mã: {report.Id}, Lý do: {report.Reason}). Vui lòng kiểm tra và gửi phản hồi giải trình.",
                    Type = "REPORT",
                    ReferenceType = "REPORT",
                    ReferenceId = report.Id,
                    IsRead = false,
                    CreatedAt = DateTimeOffset.UtcNow
                });
            }

            await PushAsync(await SaveWithNotificationsAsync());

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
            await PushAsync(await SaveWithNotificationsAsync());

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

            if (await IsSuspensionLockedAsync(report))
                return new ApiResponse<object?> { StatusCode = 400, Message = FacilitySuspensionRules.CloseReportBlockedMessage };

            report.Status = ReportStatus.WITHDRAWN;
            if (!string.IsNullOrWhiteSpace(request?.Note))
            {
                report.Description = $"{report.Description} | [Người chơi rút đơn: {request.Note.Trim()}]";
            }
            report.UpdatedAt = DateTimeOffset.UtcNow;

            await PushAsync(await SaveWithNotificationsAsync());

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

            query = ApplyDateRange(query, filter.FromDate, filter.ToDate);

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

            if (report.TargetType == ReportTargetType.FACILITY_REVIEW)
                return new ApiResponse<ReportDetailResponse?> { StatusCode = 400, Message = "Đây là báo cáo đánh giá do bạn gửi, không cần giải trình. Vui lòng chờ Quản trị viên xử lý." };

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
                ReferenceType = "REPORT",
                ReferenceId = report.Id,
                IsRead = false,
                CreatedAt = DateTimeOffset.UtcNow
            });

            await PushAsync(await SaveWithNotificationsAsync());

            var detailRes = await GetOwnerReportDetailAsync(ownerId, report.Id);
            detailRes.Message = "Gửi phản hồi giải trình khiếu nại thành công (OWNER_RESPONDED).";
            return detailRes;
        }

        public async Task<ApiResponse<object?>> OwnerAcceptRefundAsync(Guid ownerId, Guid reportId, OwnerAcceptRefundReportRequest? request)
        {
            using var tx = await _context.Database.BeginTransactionAsync();
            try
            {
                // Khóa đơn khiếu nại + đơn đặt sân: chủ sân đồng ý hoàn trùng lúc Admin phân xử không hoàn tiền 2 lần
                await LockReportAndBookingAsync(reportId);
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
                        StatusCode = 409,
                        Message = $"Đơn khiếu nại này đã được giải quyết hoặc đóng (Trạng thái hiện tại: {report.Status}). Vui lòng tải lại để xem kết quả."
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

                if (BookingPayoutHelper.IsWalkIn(report.Booking.DynamicQRCode))
                    return new ApiResponse<object?> { StatusCode = 400, Message = WalkInRefundMessage };

                if (await IsSuspensionLockedAsync(report))
                    return new ApiResponse<object?> { StatusCode = 400, Message = FacilitySuspensionRules.CloseReportBlockedMessage };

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
                report.AdminNote = $"[Tự động đóng đơn] Chủ sân đã chủ động đồng ý hoàn {refundPct}% ({refundedAmount:N0} Điểm) cho người chơi.";
                report.UpdatedAt = DateTimeOffset.UtcNow;

                var facilityName = report.Facility?.Name ?? report.Booking?.CourtSlot?.Court?.Facility?.Name ?? "Cụm sân";
                _context.NotificationLogs.Add(new NotificationLog
                {
                    Id = Guid.NewGuid(),
                    UserId = report.ReporterId,
                    Title = "Khiếu nại của bạn đã được chủ sân chấp thuận hoàn tiền",
                    Body = $"Chủ sân '{facilityName}' đã đồng ý giải quyết khiếu nại và hoàn lại {refundPct}% ({refundedAmount:N0} Điểm) vào ví của bạn.",
                    Type = "REPORT",
                    ReferenceType = "REPORT",
                    ReferenceId = report.Id,
                    IsRead = false,
                    CreatedAt = DateTimeOffset.UtcNow
                });

                var notifications = await SaveWithNotificationsAsync();
                await tx.CommitAsync();
                await PushAsync(notifications);

                return new ApiResponse<object?>
                {
                    StatusCode = 200,
                    Message = $"Đã chấp thuận khiếu nại và hoàn {refundPct}% ({refundedAmount:N0} Điểm) về ví khách hàng thành công.",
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
                _logger.LogError(ex, "OwnerAcceptRefundAsync failed");
                return new ApiResponse<object?>
                {
                    StatusCode = 500,
                    Message = "Hệ thống đang gặp sự cố, vui lòng thử lại sau.",
                    Data = null
                };
            }
        }

        // =========================================================================
        // ROLE ADMIN (PART 3)
        // =========================================================================

        public async Task<ApiResponse<AdminReportListResponse>> GetAdminReportsAsync(AdminReportFilterRequest filter)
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
                .AsQueryable();

            if (filter.FacilityId.HasValue)
            {
                var facId = filter.FacilityId.Value;
                query = query.Where(r => r.FacilityId == facId ||
                                         (r.Booking != null && r.Booking.CourtSlot.Court.FacilityId == facId));
            }

            if (filter.OwnerId.HasValue)
            {
                var ownId = filter.OwnerId.Value;
                query = query.Where(r => (r.Facility != null && r.Facility.OwnerId == ownId) ||
                                         (r.Booking != null && r.Booking.CourtSlot.Court.Facility.OwnerId == ownId));
            }

            if (filter.ReporterId.HasValue)
            {
                query = query.Where(r => r.ReporterId == filter.ReporterId.Value);
            }

            if (filter.TargetUserId.HasValue)
            {
                query = query.Where(r => r.TargetUserId == filter.TargetUserId.Value);
            }

            if (!string.IsNullOrWhiteSpace(filter.Status))
            {
                if (!Enum.TryParse<ReportStatus>(filter.Status.Trim(), true, out var parsedStatus))
                {
                    return new ApiResponse<AdminReportListResponse>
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
                    return new ApiResponse<AdminReportListResponse>
                    {
                        StatusCode = 400,
                        Message = $"TargetType không hợp lệ. Hỗ trợ: {string.Join(", ", Enum.GetNames<ReportTargetType>())}"
                    };
                }
                query = query.Where(r => r.TargetType == parsedTargetType);
            }

            if (filter.HasOwnerResponded.HasValue)
            {
                if (filter.HasOwnerResponded.Value)
                {
                    query = query.Where(r => r.OwnerRespondedAt != null || r.OwnerResponse != null);
                }
                else
                {
                    query = query.Where(r => r.OwnerRespondedAt == null && r.OwnerResponse == null);
                }
            }

            query = ApplyDateRange(query, filter.FromDate, filter.ToDate);

            if (filter.FairPlayHold.HasValue)
                query = filter.FairPlayHold.Value ? query.Where(r => r.PendingFairPlayDelta != null) : query.Where(r => r.PendingFairPlayDelta == null);

            if (!string.IsNullOrWhiteSpace(filter.SearchKeyword))
            {
                var kw = filter.SearchKeyword.Trim().ToLower();
                query = query.Where(r =>
                    r.Reason.ToLower().Contains(kw) ||
                    r.Description.ToLower().Contains(kw) ||
                    (r.Facility != null && r.Facility.Name.ToLower().Contains(kw)) ||
                    (r.Booking != null && r.Booking.CourtSlot.Court.Facility.Name.ToLower().Contains(kw)) ||
                    (r.Reporter != null && (
                        r.Reporter.FullName.ToLower().Contains(kw) ||
                        r.Reporter.Username.ToLower().Contains(kw) ||
                        r.Reporter.Phone.ToLower().Contains(kw) ||
                        r.Reporter.Email.ToLower().Contains(kw)
                    )) ||
                    (r.TargetUser != null && (
                        r.TargetUser.FullName.ToLower().Contains(kw) ||
                        r.TargetUser.Username.ToLower().Contains(kw) ||
                        r.TargetUser.Phone.ToLower().Contains(kw)
                    ))
                );
            }

            // Đếm / cộng tiền trên DB, chỉ tải đúng trang cần hiển thị
            var byStatus = await query
                .GroupBy(r => r.Status)
                .Select(g => new { Status = g.Key, Count = g.Count(), Refunded = g.Sum(r => r.RefundedAmount ?? 0m) })
                .ToListAsync();
            int CountOf(ReportStatus s) => byStatus.Where(x => x.Status == s).Sum(x => x.Count);

            var pagedItems = (await query
                .OrderByDescending(r => r.CreatedAt)
                .Skip((pageIndex - 1) * pageSize)
                .Take(pageSize)
                .AsSplitQuery()
                .ToListAsync())
                .Select(MapToDetailResponse)
                .ToList();

            var responseData = new AdminReportListResponse
            {
                TotalCount = byStatus.Sum(x => x.Count),
                PendingCount = CountOf(ReportStatus.PENDING),
                OwnerRespondedCount = CountOf(ReportStatus.OWNER_RESPONDED),
                ResolvedRefundedCount = CountOf(ReportStatus.RESOLVED_REFUNDED),
                ResolvedNoRefundCount = CountOf(ReportStatus.RESOLVED_NO_REFUND),
                RejectedCount = CountOf(ReportStatus.REJECTED),
                WithdrawnCount = CountOf(ReportStatus.WITHDRAWN),
                OpenCount = CountOf(ReportStatus.PENDING) + CountOf(ReportStatus.OWNER_RESPONDED),
                TotalRefundedAmount = byStatus.Sum(x => x.Refunded),
                PageIndex = pageIndex,
                PageSize = pageSize,
                Items = pagedItems
            };

            return new ApiResponse<AdminReportListResponse>
            {
                StatusCode = 200,
                Message = "Danh sách toàn bộ đơn khiếu nại/báo cáo hệ thống đã được tải thành công.",
                Data = responseData
            };
        }

        public async Task<ApiResponse<AdminReportStatisticsResponse>> GetAdminReportStatisticsAsync(AdminReportStatisticsFilterRequest filter)
        {
            var query = _context.SystemReports.AsNoTracking().AsQueryable();

            if (filter.FacilityId.HasValue)
            {
                var facId = filter.FacilityId.Value;
                query = query.Where(r => r.FacilityId == facId ||
                                         (r.Booking != null && r.Booking.CourtSlot.Court.FacilityId == facId));
            }

            query = ApplyDateRange(query, filter.FromDate, filter.ToDate);

            // Chỉ tải các cột cần thống kê (không Include cả cây đơn / cơ sở)
            var reports = await query
                .Select(r => new
                {
                    r.Status, r.TargetType, r.Reason, r.RefundedAmount,
                    FacilityId = r.FacilityId ?? (r.Booking != null ? (Guid?)r.Booking.CourtSlot.Court.FacilityId : null)
                })
                .ToListAsync();
            var facilityIds = reports.Where(r => r.FacilityId.HasValue).Select(r => r.FacilityId!.Value).Distinct().ToList();
            var facilityInfo = await _context.Facilities.AsNoTracking().Where(f => facilityIds.Contains(f.Id))
                .Select(f => new { f.Id, f.Name, f.OwnerId }).ToDictionaryAsync(f => f.Id);

            int total = reports.Count;
            int pending = reports.Count(r => r.Status == ReportStatus.PENDING);
            int ownerResponded = reports.Count(r => r.Status == ReportStatus.OWNER_RESPONDED);
            int resolvedRefunded = reports.Count(r => r.Status == ReportStatus.RESOLVED_REFUNDED);
            int resolvedNoRefund = reports.Count(r => r.Status == ReportStatus.RESOLVED_NO_REFUND);
            int rejected = reports.Count(r => r.Status == ReportStatus.REJECTED);
            int withdrawn = reports.Count(r => r.Status == ReportStatus.WITHDRAWN);

            int closedCount = resolvedRefunded + resolvedNoRefund + rejected + withdrawn;
            decimal resolutionRate = total > 0 ? Math.Round((decimal)closedCount * 100m / total, 2) : 0m;

            var byTargetType = reports
                .GroupBy(r => r.TargetType.ToString())
                .Select(g => new ReportTargetTypeCountDto
                {
                    TargetType = g.Key,
                    Count = g.Count()
                })
                .OrderByDescending(x => x.Count)
                .ToList();

            var byReason = reports
                .GroupBy(r => r.Reason)
                .Select(g => new ReportReasonCountDto
                {
                    Reason = g.Key,
                    Count = g.Count()
                })
                .OrderByDescending(x => x.Count)
                .Take(10)
                .ToList();

            var topFacilities = reports
                .Where(r => r.FacilityId.HasValue && facilityInfo.ContainsKey(r.FacilityId.Value))
                .GroupBy(r => r.FacilityId!.Value)
                .Select(g =>
                {
                    var fac = facilityInfo[g.Key];
                    return new TopReportedFacilityDto
                    {
                        FacilityId = fac.Id,
                        FacilityName = fac.Name,
                        OwnerId = fac.OwnerId,
                        TotalReportCount = g.Count(),
                        PendingOrRespondedCount = g.Count(x => x.Status == ReportStatus.PENDING || x.Status == ReportStatus.OWNER_RESPONDED),
                        ResolvedRefundedCount = g.Count(x => x.Status == ReportStatus.RESOLVED_REFUNDED),
                        TotalRefundedAmount = g.Sum(x => x.RefundedAmount ?? 0m)
                    };
                })
                .OrderByDescending(x => x.TotalReportCount)
                .Take(10)
                .ToList();

            var stats = new AdminReportStatisticsResponse
            {
                TotalReports = total,
                PendingReports = pending,
                OwnerRespondedReports = ownerResponded,
                ResolvedRefundedReports = resolvedRefunded,
                ResolvedNoRefundReports = resolvedNoRefund,
                RejectedReports = rejected,
                WithdrawnReports = withdrawn,
                OpenReports = pending + ownerResponded,
                ResolutionRatePercent = resolutionRate,
                TotalDisputeRefundAmount = reports.Sum(r => r.RefundedAmount ?? 0m),
                ByTargetType = byTargetType,
                ByReason = byReason,
                TopReportedFacilities = topFacilities
            };

            return new ApiResponse<AdminReportStatisticsResponse>
            {
                StatusCode = 200,
                Message = "Thống kê khiếu nại/báo cáo toàn hệ thống đã được tải thành công.",
                Data = stats
            };
        }

        public async Task<ApiResponse<ReportDetailResponse?>> GetAdminReportDetailAsync(Guid reportId)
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

            return new ApiResponse<ReportDetailResponse?>
            {
                StatusCode = 200,
                Message = "Chi tiết đơn khiếu nại đã được tải thành công.",
                Data = MapToDetailResponse(report)
            };
        }

        public async Task<ApiResponse<object?>> AdminResolveReportAsync(Guid adminId, Guid reportId, AdminResolveReportRequest request)
        {
            if (string.IsNullOrWhiteSpace(request.AdminNote))
            {
                return new ApiResponse<object?>
                {
                    StatusCode = 400,
                    Message = "Vui lòng nhập kết luận / ghi chú phân xử của Admin (AdminNote)."
                };
            }

            string decision = (request.Decision ?? "REFUND").Trim().ToUpperInvariant();
            if (decision != "REFUND" && decision != "RESOLVE_NO_REFUND" && decision != "REJECT" && decision != "FORCE_MAJEURE")
            {
                return new ApiResponse<object?>
                {
                    StatusCode = 400,
                    Message = "Decision không hợp lệ. Chỉ hỗ trợ: REFUND, RESOLVE_NO_REFUND, REJECT, FORCE_MAJEURE."
                };
            }

            using var tx = await _context.Database.BeginTransactionAsync();
            try
            {
                await LockReportAndBookingAsync(reportId);
                var report = await _context.SystemReports
                    .Include(r => r.Facility)
                    .Include(r => r.TargetUser)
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

                if (report.Status != ReportStatus.PENDING && report.Status != ReportStatus.OWNER_RESPONDED)
                {
                    return new ApiResponse<object?>
                    {
                        StatusCode = 409,
                        Message = $"Đơn khiếu nại này đã được giải quyết hoặc đã đóng trước đó (Trạng thái hiện tại: {report.Status}). Vui lòng tải lại để xem kết quả."
                    };
                }

                // Khiếu nại trận: Ban tổ chức xử lý trước trong 24 giờ; Admin chỉ phân xử khi đã được chuyển lên hoặc Ban tổ chức quá hạn
                if (report.TargetType == ReportTargetType.MATCH && !report.IsEscalatedToAdmin && DateTimeOffset.UtcNow < report.CreatedAt + MatchEscalationWindow)
                {
                    return new ApiResponse<object?>
                    {
                        StatusCode = 400,
                        Message = $"Khiếu nại trận đang chờ Ban tổ chức xử lý (hạn tới {VietnamTime.Format(report.CreatedAt + MatchEscalationWindow)}) và chưa được chuyển Admin."
                    };
                }

                // Khóa ca bảo trì khi đơn vẫn còn hiệu lực (chưa hủy, chưa tới giờ chơi) mà không hoàn / hủy đơn: khách vẫn tới sân bị khóa
                if (request.LockSlotForMaintenance && decision != "REFUND" && report.Booking?.CourtSlot != null
                    && report.Booking.Status != BookingStatus.CANCELLED && report.Booking.CourtSlot.StartTime > DateTimeOffset.UtcNow)
                {
                    return new ApiResponse<object?>
                    {
                        StatusCode = 400,
                        Message = "Đơn đặt sân vẫn còn hiệu lực, không thể khóa ca bảo trì. Hãy chọn hoàn tiền (REFUND) để hủy đơn trước khi khóa ca."
                    };
                }

                string oldStatus = report.Status.ToString();
                decimal refundedAmount = 0m;
                int appliedRefundPct = 0;
                decimal deductedFairPlay = 0m;
                bool postDeleted = false;
                bool forceMajeureVoucher = false;
                int forceMajeureVoucherPercent = 0;

                if (decision == "FORCE_MAJEURE")
                {
                    if (report.TargetType != ReportTargetType.BOOKING || report.Booking == null)
                    {
                        return new ApiResponse<object?>
                        {
                            StatusCode = 400,
                            Message = "Phán quyết FORCE_MAJEURE (bất khả kháng do thời tiết) chỉ áp dụng cho khiếu nại gắn với đơn đặt sân (TargetType = BOOKING)."
                        };
                    }

                    // Bất khả kháng do thời tiết: chủ sân giữ đủ tiền (không hoàn), không ai bị trừ Fair Play;
                    // hệ thống tặng người khiếu nại 1 mã giảm (mặc định 5%, Admin cấu hình), Ví Nền Tảng bù phần giảm khi mã được dùng
                    report.Status = ReportStatus.RESOLVED_NO_REFUND;
                    report.AppliedRefundPercentage = 0;
                    report.RefundedAmount = 0m;
                    forceMajeureVoucherPercent = await VoucherService.GetForceMajeureVoucherPercentAsync(_context);
                    _context.Vouchers.Add(new Voucher
                    {
                        Id = Guid.NewGuid(),
                        UserId = report.ReporterId,
                        DiscountPercent = forceMajeureVoucherPercent,
                        Status = VoucherStatuses.Active,
                        ExpiredDate = DateTimeOffset.UtcNow + VoucherService.OwnerCancelVoucherValidity,
                        Source = VoucherSources.ForceMajeure,
                        SourceBookingId = report.BookingId
                    });
                    forceMajeureVoucher = true;
                }
                else if (decision == "REFUND")
                {
                    if (report.TargetType != ReportTargetType.BOOKING || report.Booking == null)
                    {
                        return new ApiResponse<object?>
                        {
                            StatusCode = 400,
                            Message = "Phán quyết REFUND (hoàn tiền) chỉ áp dụng cho khiếu nại gắn với đơn đặt sân (TargetType = BOOKING). Với các báo cáo khác vui lòng chọn RESOLVE_NO_REFUND hoặc REJECT."
                        };
                    }

                    if (BookingPayoutHelper.IsWalkIn(report.Booking.DynamicQRCode))
                        return new ApiResponse<object?> { StatusCode = 400, Message = WalkInRefundMessage };

                    appliedRefundPct = request.RefundPercentage ?? report.RequestedRefundPercentage ?? 100;
                    if (appliedRefundPct < 1 || appliedRefundPct > 100)
                    {
                        return new ApiResponse<object?>
                        {
                            StatusCode = 400,
                            Message = "RefundPercentage phải nằm trong khoảng từ 1 đến 100 khi chọn Decision = REFUND."
                        };
                    }

                    // Đơn đã được hoàn bằng hoặc hơn mức này: không có gì để hoàn thêm
                    decimal targetRefund = Math.Round(report.Booking.TotalAmount * appliedRefundPct / 100m, 0);
                    if (report.Booking.TotalAmount > 0 && targetRefund - report.Booking.RefundedAmount <= 0)
                    {
                        return new ApiResponse<object?>
                        {
                            StatusCode = 400,
                            Message = $"Đơn đã được hoàn {report.Booking.RefundedAmount:N0} Điểm, mức {appliedRefundPct}% không hoàn thêm được. Hãy chọn mức cao hơn hoặc xử lý không hoàn tiền (RESOLVE_NO_REFUND)."
                        };
                    }

                    refundedAmount = await ExecuteBookingRefundForReportAsync(
                        report.Booking,
                        adminId,
                        appliedRefundPct,
                        $"[Admin phân xử khiếu nại #{report.Id}] {request.AdminNote.Trim()}",
                        "REFUNDED_BY_ADMIN_REPORT",
                        request.LockSlotForMaintenance
                    );

                    report.Status = ReportStatus.RESOLVED_REFUNDED;
                    report.AppliedRefundPercentage = appliedRefundPct;
                    report.RefundedAmount = refundedAmount;
                }
                else if (decision == "RESOLVE_NO_REFUND")
                {
                    report.Status = ReportStatus.RESOLVED_NO_REFUND;
                    report.AppliedRefundPercentage = 0;
                    report.RefundedAmount = 0m;

                    if (request.LockSlotForMaintenance && report.Booking?.CourtSlot != null)
                    {
                        report.Booking.CourtSlot.Status = CourtSlotStatus.Maintenance;
                    }
                }
                else // REJECT
                {
                    report.Status = ReportStatus.REJECTED;
                    report.AppliedRefundPercentage = 0;
                    report.RefundedAmount = 0m;
                }

                // Ticket nghi review bombing (hệ thống tự tạo): RESOLVE_NO_REFUND = đánh giá hợp lệ, trừ điểm đang treo; REJECT = bỏ, không trừ
                bool fairPlayHold = report.PendingFairPlayDelta.HasValue && report.TargetUserId.HasValue;
                decimal appliedHeldFairPlay = 0m;
                if (fairPlayHold && decision == "RESOLVE_NO_REFUND")
                    appliedHeldFairPlay = await FairPlayRules.ApplyAsync(_context, report.TargetUserId!.Value, report.PendingFairPlayDelta!.Value, FairPlayRules.SourceRating,
                        $"Admin xác nhận đánh giá của trận (ticket #{report.Id}): {request.AdminNote.Trim()}", report.TargetObjectId, adminId);

                // Optional penalty: deduct FairPlayScore from TargetUser if decision != REJECT (FORCE_MAJEURE: không ai bị trừ Fair Play)
                if (decision != "REJECT" && decision != "FORCE_MAJEURE" && request.DeductTargetUserFairPlayPoints.HasValue && request.DeductTargetUserFairPlayPoints.Value > 0 && report.TargetUser != null)
                {
                    deductedFairPlay = -await FairPlayRules.ApplyAsync(_context, report.TargetUser.Id, -request.DeductTargetUserFairPlayPoints.Value,
                        FairPlayRules.SourceReport, $"Phạt khi xử lý khiếu nại: {request.AdminNote?.Trim()}", report.Id, adminId);
                }

                // Báo cáo bình luận: DeleteCommunityPost = true thì ẩn bình luận vi phạm
                if (decision != "REJECT" && request.DeleteCommunityPost && report.TargetType == ReportTargetType.POST_COMMENT && report.TargetObjectId.HasValue)
                {
                    var comment = await _context.PostComments.FirstOrDefaultAsync(c => c.Id == report.TargetObjectId.Value);
                    if (comment != null && !comment.IsHidden && !comment.IsDeleted)
                    {
                        comment.IsHidden = true;
                        comment.HiddenReason = Truncate(request.AdminNote.Trim(), 500);
                        postDeleted = true;
                        AddContentNotification(comment.UserId, "Bình luận của bạn đã bị ẩn",
                            $"Bình luận của bạn bị ẩn do vi phạm tiêu chuẩn cộng đồng. Lý do: {comment.HiddenReason}", report.Id);
                    }
                }

                // Báo cáo bài viết: DeleteCommunityPost = true thì ẩn bài vi phạm kèm lý do (Admin bỏ ẩn được), báo tác giả
                if (decision != "REJECT" && request.DeleteCommunityPost && report.TargetType == ReportTargetType.COMMUNITY_POST && report.TargetObjectId.HasValue)
                {
                    var post = await _context.CommunityPosts.FirstOrDefaultAsync(p => p.Id == report.TargetObjectId.Value);
                    if (post != null && !post.IsDeleted && !post.IsHidden)
                    {
                        post.IsHidden = true;
                        post.HiddenReason = Truncate(request.AdminNote.Trim(), 500);
                        postDeleted = true;
                        AddContentNotification(post.AuthorId, "Bài viết của bạn đã bị ẩn",
                            $"Bài viết của bạn bị ẩn do vi phạm tiêu chuẩn cộng đồng. Lý do: {post.HiddenReason}", report.Id);
                    }
                }

                // Báo cáo đánh giá cơ sở: Admin xác nhận vi phạm (RESOLVE_NO_REFUND) thì ẩn đánh giá, báo người viết
                if (decision == "RESOLVE_NO_REFUND" && report.TargetType == ReportTargetType.FACILITY_REVIEW && report.TargetObjectId.HasValue)
                {
                    var review = await _context.FacilityReviews.Include(r => r.Facility).FirstOrDefaultAsync(r => r.Id == report.TargetObjectId.Value);
                    if (review != null && !review.IsDeleted && !review.IsHidden)
                    {
                        review.IsHidden = true;
                        review.HiddenReason = Truncate(request.AdminNote.Trim(), 500);
                        review.HiddenAt = DateTimeOffset.UtcNow;
                        review.HiddenById = adminId;
                        postDeleted = true;
                        AddContentNotification(review.UserId, "Đánh giá của bạn đã bị ẩn",
                            $"Đánh giá của bạn tại \"{review.Facility.Name}\" đã bị Quản trị viên ẩn theo báo cáo của chủ sân. Lý do: {review.HiddenReason}", report.Id);
                    }
                }

                report.AdminNote = request.AdminNote.Trim();
                report.ResolvedByAdminId = adminId;
                report.ResolvedAt = DateTimeOffset.UtcNow;
                report.UpdatedAt = DateTimeOffset.UtcNow;
                // Khiếu nại trận đã chuyển Admin: đóng yêu cầu phân xử, lần chạy job sau mới tính Elo của trận
                if (report.IsEscalatedToAdmin && report.EscalationClosedAt == null) report.EscalationClosedAt = report.ResolvedAt;

                // Nhả tạm ngưng cơ sở khi không còn khiếu nại lỡ hạn phản hồi nào khác của cơ sở đó
                bool facilityUnsuspended = false;
                if (report.FacilityId.HasValue)
                {
                    var suspended = await _context.Facilities.FirstOrDefaultAsync(f => f.Id == report.FacilityId.Value && f.IsSuspended);
                    if (suspended != null && !await _context.SystemReports.Where(r => r.FacilityId == suspended.Id && r.Id != report.Id)
                            .AnyAsync(FacilitySuspensionRules.MissedOwnerDeadline(DateTimeOffset.UtcNow)))
                    {
                        suspended.IsSuspended = false;
                        suspended.ModifiedAt = DateTimeOffset.UtcNow;
                        facilityUnsuspended = true;
                        _context.NotificationLogs.Add(new NotificationLog
                        {
                            Id = Guid.NewGuid(), UserId = suspended.OwnerId, Title = "Cơ sở đã hoạt động lại",
                            Body = $"Admin đã phân xử xong khiếu nại nên cơ sở \"{suspended.Name}\" được gỡ tạm ngưng: người chơi đặt sân lại được và bạn có thể rút tiền.",
                            Type = "REPORT", ReferenceType = "FACILITY", ReferenceId = suspended.Id, IsRead = false, CreatedAt = DateTimeOffset.UtcNow
                        });
                    }
                }

                // Notify Reporter (Player)
                string reporterNotificationTitle = fairPlayHold
                    ? (decision == "REJECT" ? "Đánh giá Fair Play bất thường đã được gỡ bỏ" : "Admin đã xác nhận đánh giá Fair Play")
                    : decision switch
                {
                    "REFUND" => "Khiếu nại của bạn đã được Admin chấp thuận hoàn tiền",
                    "RESOLVE_NO_REFUND" => "Báo cáo/khiếu nại của bạn đã được Admin xử lý",
                    "FORCE_MAJEURE" => "Khiếu nại của bạn được xác định là bất khả kháng do thời tiết",
                    _ => "Đơn khiếu nại/báo cáo của bạn đã bị từ chối"
                };

                string reporterNotificationBody = fairPlayHold
                    ? (decision == "REJECT"
                        ? $"Admin xác định các đánh giá thấp trong trận là bất thường nên bạn không bị trừ điểm Fair Play. Kết luận: {report.AdminNote}"
                        : $"Admin xác nhận các đánh giá trong trận là hợp lệ, bạn bị trừ {Math.Abs(appliedHeldFairPlay):0.##} điểm Fair Play. Kết luận: {report.AdminNote}")
                    : decision switch
                {
                    "REFUND" => $"Admin đã ra phán quyết hoàn {appliedRefundPct}% ({refundedAmount:N0} Điểm) vào ví của bạn cho đơn khiếu nại #{report.Id}. Kết luận: {report.AdminNote}",
                    "RESOLVE_NO_REFUND" => $"Admin đã xác nhận và xử lý vi phạm cho báo cáo #{report.Id}. Kết luận: {report.AdminNote}",
                    "FORCE_MAJEURE" => $"Admin xác định khiếu nại #{report.Id} là bất khả kháng do thời tiết nên đơn không được hoàn tiền. Hệ thống tặng bạn mã giảm {forceMajeureVoucherPercent}% trong ví để bù đắp. Kết luận: {report.AdminNote}",
                    _ => $"Sau khi đối chiếu bằng chứng, Admin đã bác bỏ đơn khiếu nại #{report.Id}. Lý do: {report.AdminNote}"
                };

                _context.NotificationLogs.Add(new NotificationLog
                {
                    Id = Guid.NewGuid(),
                    // Ticket Fair Play do Hệ thống đứng tên: báo kết quả cho người bị xem xét điểm
                    UserId = fairPlayHold ? report.TargetUserId!.Value : report.ReporterId,
                    Title = reporterNotificationTitle,
                    Body = reporterNotificationBody,
                    Type = "REPORT",
                    ReferenceType = "REPORT",
                    ReferenceId = report.Id,
                    IsRead = false,
                    CreatedAt = DateTimeOffset.UtcNow
                });

                // Notify CourtOwner if applicable
                var facilityOwnerId = report.Facility?.OwnerId ?? report.Booking?.CourtSlot?.Court?.Facility?.OwnerId;
                if (facilityOwnerId.HasValue && facilityOwnerId.Value != report.ReporterId)
                {
                    _context.NotificationLogs.Add(new NotificationLog
                    {
                        Id = Guid.NewGuid(),
                        UserId = facilityOwnerId.Value,
                        Title = $"Kết quả phân xử khiếu nại từ Admin: {StatusLabel(report.Status)}",
                        Body = $"Đơn khiếu nại #{report.Id} tại cụm sân của bạn đã được Admin xử lý: {StatusLabel(report.Status)}"
                            + (report.RefundedAmount > 0 ? $" (hoàn {report.RefundedAmount:N0} Điểm cho khách)" : "") + $". Kết luận: {report.AdminNote}",
                        Type = "REPORT",
                        ReferenceType = "REPORT",
                        ReferenceId = report.Id,
                        IsRead = false,
                        CreatedAt = DateTimeOffset.UtcNow
                    });
                }

                // Record AuditLog
                _context.AuditLogs.Add(new AuditLog
                {
                    Id = Guid.NewGuid(),
                    UserId = adminId,
                    Action = $"ADMIN_RESOLVE_REPORT_{decision}",
                    TableName = "SystemReports",
                    OldValues = JsonSerializer.Serialize(new { ReportId = report.Id, Status = oldStatus }),
                    NewValues = JsonSerializer.Serialize(new
                    {
                        ReportId = report.Id,
                        Status = report.Status.ToString(),
                        AppliedRefundPercentage = report.AppliedRefundPercentage,
                        RefundedAmount = report.RefundedAmount,
                        DeductedFairPlayPoints = deductedFairPlay,
                        CommunityPostDeleted = postDeleted,
                        AdminNote = report.AdminNote
                    }),
                    CreatedAt = DateTimeOffset.UtcNow
                });

                var notifications = await SaveWithNotificationsAsync();
                await tx.CommitAsync();
                await PushAsync(notifications);

                return new ApiResponse<object?>
                {
                    StatusCode = 200,
                    Message = $"Admin đã phân xử đơn khiếu nại thành công (Trạng thái: {report.Status}).",
                    Data = new
                    {
                        ReportId = report.Id,
                        BookingId = report.BookingId,
                        Decision = decision,
                        Status = report.Status.ToString(),
                        AppliedRefundPercentage = report.AppliedRefundPercentage,
                        RefundedAmount = report.RefundedAmount,
                        DeductedFairPlayPoints = deductedFairPlay,
                        AppliedHeldFairPlayPoints = appliedHeldFairPlay,
                        CommunityPostDeleted = postDeleted,
                        FacilityUnsuspended = facilityUnsuspended,
                        VoucherIssuedPercent = forceMajeureVoucher ? forceMajeureVoucherPercent : 0,
                        AdminNote = report.AdminNote,
                        ResolvedByAdminId = adminId,
                        ResolvedAt = report.ResolvedAt
                    }
                };
            }
            catch (Exception ex)
            {
                await tx.RollbackAsync();
                _logger.LogError(ex, "AdminResolveReportAsync failed");
                return new ApiResponse<object?>
                {
                    StatusCode = 500,
                    Message = "Hệ thống đang gặp sự cố, vui lòng thử lại sau.",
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
            bool isWalkIn = BookingPayoutHelper.IsWalkIn(booking.DynamicQRCode);
            decimal targetTotalRefund = isWalkIn ? 0m : Math.Round(booking.TotalAmount * refundPercentage / 100m, 0);

            var existingCancel = await _context.BookingCancellations.FirstOrDefaultAsync(bc => bc.BookingId == booking.Id);

            // Tiền còn giữ: hoàn từ tiền giữ của người đã trả. Tiền đã về ví chủ sân: trừ lại ví chủ sân để hoàn.
            // Đơn đã hủy trước đó (vd hủy sát giờ không được hoàn) thì chỉ hoàn thêm phần chênh lệch
            decimal amount = Math.Max(0m, targetTotalRefund - booking.RefundedAmount);
            decimal actualRefundIssued = isWalkIn ? 0m
                : await BookingPayoutHelper.RefundAsync(_context, _walletRepo, _configuration, booking, amount, transactionStatus, releaseVoucher: false, refundPercent: refundPercentage);
            decimal penaltyAmount = isWalkIn ? 0m : Math.Max(0m, booking.PaidAmount - booking.RefundedAmount);

            // Đơn đã chơi (đã check-in hoặc đã qua giờ ca, chưa từng hủy): chỉ hoàn tiền, giữ nguyên trạng thái đơn và ca
            // để lịch sử / thống kê không coi là đơn hủy
            bool played = existingCancel == null && booking.Status != BookingStatus.CANCELLED
                && (booking.Status == BookingStatus.CHECKED_IN || (booking.CourtSlot != null && booking.CourtSlot.EndTime <= DateTimeOffset.UtcNow));
            if (played) return actualRefundIssued;

            if (existingCancel == null)
            {
                _context.BookingCancellations.Add(new BookingCancellation
                {
                    Id = Guid.NewGuid(),
                    BookingId = booking.Id,
                    CancelledBy = actorId,
                    Reason = reasonText,
                    RefundAmount = booking.RefundedAmount,
                    PenaltyAmount = penaltyAmount
                });
            }
            else
            {
                existingCancel.Reason = $"{existingCancel.Reason} | {reasonText}";
                existingCancel.RefundAmount = booking.RefundedAmount;
                existingCancel.PenaltyAmount = penaltyAmount;
            }
            booking.Status = BookingStatus.CANCELLED;

            if (booking.CourtSlot != null)
            {
                if (lockSlotForMaintenance)
                {
                    await BookingSlotRelease.ReleaseAsync(_context, booking, CourtSlotStatus.Maintenance);
                }
                else if (booking.CourtSlot.Status == CourtSlotStatus.Booked)
                {
                    await BookingSlotRelease.ReleaseAsync(_context, booking, CourtSlotStatus.Available);
                }
            }

            return actualRefundIssued;
        }

        /// <summary>
        /// Lọc theo khoảng ngày tạo. PostgreSQL (timestamptz) chỉ nhận DateTimeOffset UTC nên phải đổi sang UTC;
        /// toDate chỉ có ngày (vd 2026-10-16) thì lấy trọn ngày đó.
        /// </summary>
        private static IQueryable<SystemReport> ApplyDateRange(IQueryable<SystemReport> query, DateTimeOffset? fromDate, DateTimeOffset? toDate)
        {
            if (fromDate.HasValue)
            {
                var from = fromDate.Value.ToUniversalTime();
                query = query.Where(r => r.CreatedAt >= from);
            }

            if (toDate.HasValue)
            {
                if (toDate.Value.TimeOfDay == TimeSpan.Zero)
                {
                    var toExclusive = toDate.Value.AddDays(1).ToUniversalTime();
                    query = query.Where(r => r.CreatedAt < toExclusive);
                }
                else
                {
                    var to = toDate.Value.ToUniversalTime();
                    query = query.Where(r => r.CreatedAt <= to);
                }
            }

            return query;
        }

        #region Khiếu nại trận giải đấu: biên bản trọng tài, quyết định Ban tổ chức, chuyển Admin

        /// <summary>Người khiếu nại được chuyển Admin trong khoảng này sau khi Ban tổ chức ra quyết định; Ban tổ chức quá khoảng này chưa xử lý cũng được chuyển</summary>
        public static TimeSpan MatchEscalationWindow => RuntimeSettings.Hours(SettingKeys.TournamentMatchEscalationHours);

        public async Task<int> SuspendOverdueFacilitiesAsync(DateTimeOffset now, System.Threading.CancellationToken ct = default)
        {
            var cutoff = now.AddHours(-FacilitySuspensionRules.OwnerResponseHours);
            var facilities = await _context.Facilities
                .Where(f => !f.IsDeleted && !f.IsSuspended && _context.SystemReports.Any(r => r.FacilityId == f.Id && !r.IsDeleted
                    && (r.TargetType == ReportTargetType.BOOKING || r.TargetType == ReportTargetType.FACILITY)
                    && r.Status == ReportStatus.PENDING && r.CreatedAt <= cutoff))
                .ToListAsync(ct);
            foreach (var f in facilities)
            {
                f.IsSuspended = true;
                f.ModifiedAt = now;
                _context.NotificationLogs.Add(new NotificationLog
                {
                    Id = Guid.NewGuid(), UserId = f.OwnerId, Title = "Cơ sở bị tạm ngưng",
                    Body = $"Cơ sở \"{f.Name}\" bị tạm ngưng vì có khiếu nại quá {FacilitySuspensionRules.OwnerResponseHours} giờ chưa được phản hồi. "
                        + "Trong thời gian tạm ngưng, người chơi không đặt sân mới được và bạn chưa rút tiền được. Vui lòng phản hồi khiếu nại; cơ sở sẽ hoạt động lại khi Admin phân xử xong.",
                    Type = "REPORT", ReferenceType = "FACILITY", ReferenceId = f.Id, IsRead = false, CreatedAt = now
                });
            }
            if (facilities.Count > 0) await PushAsync(await SaveWithNotificationsAsync(ct));
            return facilities.Count;
        }

        /// <summary>Đơn này lỡ hạn phản hồi và cơ sở của nó đang tạm ngưng: chỉ Admin được đóng đơn</summary>
        private async Task<bool> IsSuspensionLockedAsync(SystemReport report)
        {
            if (report.FacilityId == null || !FacilitySuspensionRules.MissedOwnerDeadline(DateTimeOffset.UtcNow).Compile()(report)) return false;
            return await _context.Facilities.AnyAsync(f => f.Id == report.FacilityId && f.IsSuspended);
        }

        private const string WalkInRefundMessage = "Đơn đặt sân vãng lai trả tiền tại quầy, không hoàn tiền qua ví được. Vui lòng hoàn trực tiếp cho khách rồi chọn xử lý không hoàn tiền.";

        /// <summary>Khóa dòng đơn khiếu nại và đơn đặt sân của nó (gọi trong transaction, trước khi đọc)</summary>
        private async Task LockReportAndBookingAsync(Guid reportId)
        {
            await _context.Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM \"SystemReports\" WHERE \"Id\" = {reportId} FOR UPDATE");
            await _context.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT 1 FROM \"Bookings\" WHERE \"Id\" = (SELECT \"BookingId\" FROM \"SystemReports\" WHERE \"Id\" = {reportId}) FOR UPDATE");
        }

        /// <summary>Nhãn tiếng Việt của trạng thái khiếu nại (dùng trong thông báo)</summary>
        private static string StatusLabel(ReportStatus s) => s switch
        {
            ReportStatus.PENDING => "Chờ xử lý",
            ReportStatus.OWNER_RESPONDED => "Chủ sân đã giải trình",
            ReportStatus.RESOLVED_REFUNDED => "Chấp thuận, hoàn tiền cho khách",
            ReportStatus.RESOLVED_NO_REFUND => "Chấp thuận, không hoàn tiền",
            ReportStatus.REJECTED => "Bác bỏ khiếu nại",
            ReportStatus.WITHDRAWN => "Người khiếu nại đã rút",
            _ => s.ToString()
        };

        private static bool IsOpen(SystemReport r) => r.Status is ReportStatus.PENDING or ReportStatus.OWNER_RESPONDED;

        private async Task<(SystemReport? Report, Repositories.Entities.Tournaments.BracketMatch? Match, ApiResponse<ReportDetailResponse?>? Error)> LoadMatchComplaintAsync(Guid reportId)
        {
            var report = await _context.SystemReports.FirstOrDefaultAsync(r => r.Id == reportId && !r.IsDeleted);
            var match = report?.TargetType == ReportTargetType.MATCH && report.TargetObjectId.HasValue
                ? await _context.BracketMatches.Include(m => m.Tournament).FirstOrDefaultAsync(m => m.Id == report.TargetObjectId.Value)
                : null;
            if (report == null || match == null)
                return (null, null, new ApiResponse<ReportDetailResponse?> { StatusCode = 404, Message = "Không tìm thấy khiếu nại trận đấu." });
            return (report, match, null);
        }

        private void AddReportNotification(Guid userId, string title, string body, Guid reportId) =>
            _context.NotificationLogs.Add(new NotificationLog
            {
                Id = Guid.NewGuid(), UserId = userId, Title = title, Body = body, Type = NotificationTypes.Report,
                ReferenceType = NotificationReferenceTypes.Report, ReferenceId = reportId, IsRead = false, CreatedAt = DateTimeOffset.UtcNow
            });

        private async Task<ApiResponse<ReportDetailResponse?>> MatchComplaintDetailAsync(Guid reportId, string message)
        {
            var res = await GetAdminReportDetailAsync(reportId);
            res.Message = message;
            return res;
        }

        /// <summary>
        /// Trọng tài được phân công cho trận (MatchOfficial, vai trò REFEREE, có tài khoản) gửi / cập nhật biên bản xác nhận sự việc, thẻ phạt.
        /// Chỉ khi khiếu nại đang mở hoặc đang chờ Admin phân xử
        /// </summary>
        public async Task<ApiResponse<ReportDetailResponse?>> SubmitRefereeNoteAsync(Guid userId, Guid reportId, MatchRefereeNoteRequest request)
        {
            var note = request?.Note?.Trim();
            if (string.IsNullOrEmpty(note)) return new() { StatusCode = 400, Message = "Vui lòng nhập nội dung biên bản trọng tài." };
            if (note.Length > 2000) return new() { StatusCode = 400, Message = "Biên bản trọng tài tối đa 2000 ký tự." };

            var (report, match, error) = await LoadMatchComplaintAsync(reportId);
            if (error != null) return error;
            bool isReferee = await _context.MatchOfficials.AnyAsync(o => o.BracketMatchId == match!.Id && !o.IsDeleted
                && !o.Staff.IsDeleted && o.Staff.Role == Repositories.Entities.Tournaments.TournamentStaffRoles.Referee && o.Staff.AccountId == userId);
            if (!isReferee) return new() { StatusCode = 403, Message = "Chỉ trọng tài được phân công cho trận này mới được gửi biên bản." };
            if (!IsOpen(report!)) return new() { StatusCode = 400, Message = "Khiếu nại đã được xử lý xong, không thể gửi biên bản." };

            bool updated = report!.RefereeSubmittedAt.HasValue;
            report.RefereeNote = note;
            report.RefereeSubmittedAt = DateTimeOffset.UtcNow;
            report.RefereeUserId = userId;
            report.UpdatedAt = report.RefereeSubmittedAt;
            var body = $"Trọng tài đã {(updated ? "cập nhật" : "gửi")} biên bản cho khiếu nại trận đấu (Mã: {report.Id}): {note}";
            AddReportNotification(match!.Tournament.OrganizerId, "Có biên bản trọng tài cho khiếu nại trận", body, report.Id);
            AddReportNotification(report.ReporterId, "Có biên bản trọng tài cho khiếu nại của bạn", body, report.Id);
            await PushAsync(await SaveWithNotificationsAsync());
            return await MatchComplaintDetailAsync(report.Id, updated ? "Đã cập nhật biên bản trọng tài." : "Đã gửi biên bản trọng tài.");
        }

        /// <summary>
        /// Ban tổ chức chốt quyết định khiếu nại trận: ACCEPT (chấp nhận, đơn RESOLVED_NO_REFUND; Ban tổ chức tự sửa tỉ số nếu cần)
        /// hoặc REJECT (bác, giữ nguyên kết quả). Người khiếu nại được chuyển Admin trong 24 giờ sau quyết định
        /// </summary>
        public async Task<ApiResponse<ReportDetailResponse?>> DecideMatchComplaintAsync(Guid userId, Guid reportId, MatchComplaintDecisionRequest request)
        {
            var decision = request?.Decision?.Trim().ToUpperInvariant();
            if (decision is not ("ACCEPT" or "REJECT")) return new() { StatusCode = 400, Message = "Decision chỉ nhận: ACCEPT (chấp nhận khiếu nại) hoặc REJECT (bác khiếu nại)." };
            var note = request!.Note?.Trim();
            if (string.IsNullOrEmpty(note)) return new() { StatusCode = 400, Message = "Vui lòng nhập kết luận của Ban tổ chức." };
            if (note.Length > 2000) return new() { StatusCode = 400, Message = "Kết luận tối đa 2000 ký tự." };

            var (report, match, error) = await LoadMatchComplaintAsync(reportId);
            if (error != null) return error;
            if (match!.Tournament.OrganizerId != userId) return new() { StatusCode = 403, Message = "Chỉ Ban tổ chức của giải mới được quyết định khiếu nại trận." };
            if (report!.IsEscalatedToAdmin) return new() { StatusCode = 400, Message = "Khiếu nại đã được chuyển Admin phân xử, Ban tổ chức không thể thay đổi quyết định." };
            if (!IsOpen(report)) return new() { StatusCode = 400, Message = $"Khiếu nại đã được xử lý (Trạng thái hiện tại: {report.Status})." };

            var now = DateTimeOffset.UtcNow;
            report.OrganizerDecisionNote = note;
            report.OrganizerDecidedAt = now;
            report.Status = decision == "ACCEPT" ? ReportStatus.RESOLVED_NO_REFUND : ReportStatus.REJECTED;
            report.UpdatedAt = now;
            AddReportNotification(report.ReporterId, decision == "ACCEPT" ? "Ban tổ chức đã chấp nhận khiếu nại trận của bạn" : "Ban tổ chức đã bác khiếu nại trận của bạn",
                $"Kết luận của Ban tổ chức (khiếu nại {report.Id}): {note}. Nếu không đồng ý, bạn có thể yêu cầu Admin phân xử trước {VietnamTime.Format(now + MatchEscalationWindow)}.", report.Id);
            await PushAsync(await SaveWithNotificationsAsync());
            return await MatchComplaintDetailAsync(report.Id, decision == "ACCEPT"
                ? "Đã chấp nhận khiếu nại. Nếu kết quả trận cần thay đổi, hãy sửa tỉ số trận (Elo sẽ được tính lại)."
                : "Đã bác khiếu nại, giữ nguyên kết quả trận.");
        }

        /// <summary>
        /// Người khiếu nại chuyển khiếu nại trận lên Admin: trong 24 giờ sau khi Ban tổ chức ra quyết định, hoặc khi Ban tổ chức không xử lý quá 24 giờ.
        /// Đơn mở lại chờ Admin (OWNER_RESPONDED nếu Ban tổ chức đã quyết định, PENDING nếu chưa); Elo của trận chờ tới khi Admin đóng
        /// </summary>
        public async Task<ApiResponse<ReportDetailResponse?>> EscalateMatchComplaintAsync(Guid userId, Guid reportId, EscalateMatchComplaintRequest request)
        {
            var reason = request?.Reason?.Trim();
            if (string.IsNullOrEmpty(reason)) return new() { StatusCode = 400, Message = "Vui lòng nhập lý do yêu cầu Admin phân xử." };
            if (reason.Length > 1000) return new() { StatusCode = 400, Message = "Lý do tối đa 1000 ký tự." };

            var (report, match, error) = await LoadMatchComplaintAsync(reportId);
            if (error != null) return error;
            if (report!.ReporterId != userId) return new() { StatusCode = 403, Message = "Chỉ người khiếu nại mới được yêu cầu Admin phân xử." };
            if (report.IsEscalatedToAdmin) return new() { StatusCode = 400, Message = "Khiếu nại đã được chuyển Admin trước đó." };

            var now = DateTimeOffset.UtcNow;
            if (report.OrganizerDecidedAt.HasValue)
            {
                if (now > report.OrganizerDecidedAt.Value + MatchEscalationWindow)
                    return new() { StatusCode = 400, Message = $"Đã quá {MatchEscalationWindow.TotalHours:0} giờ kể từ khi Ban tổ chức ra quyết định, không thể chuyển Admin." };
            }
            else
            {
                if (!IsOpen(report)) return new() { StatusCode = 400, Message = $"Khiếu nại đã đóng (Trạng thái hiện tại: {report.Status}), không thể chuyển Admin." };
                if (now < report.CreatedAt + MatchEscalationWindow)
                    return new() { StatusCode = 400, Message = $"Ban tổ chức còn thời hạn xử lý tới {VietnamTime.Format(report.CreatedAt + MatchEscalationWindow)}. Bạn chỉ chuyển Admin được khi Ban tổ chức đã ra quyết định hoặc quá hạn chưa xử lý." };
            }

            report.IsEscalatedToAdmin = true;
            report.EscalatedReason = reason;
            report.EscalatedAt = now;
            report.Status = report.OrganizerDecidedAt.HasValue ? ReportStatus.OWNER_RESPONDED : ReportStatus.PENDING;
            report.UpdatedAt = now;

            var body = $"Người chơi yêu cầu Admin phân xử khiếu nại trận đấu trong giải \"{match!.Tournament.Name}\" (Mã: {report.Id}). Lý do: {reason}";
            var adminIds = await _context.Accounts.AsNoTracking().Where(a => a.RoleId == Repositories.Entities.Identities.RoleIds.Admin && a.IsActive && !a.IsDeleted)
                .Select(a => a.Id).ToListAsync();
            foreach (var id in adminIds) AddReportNotification(id, "Khiếu nại trận cần Admin phân xử", body, report.Id);
            AddReportNotification(match.Tournament.OrganizerId, "Khiếu nại trận đã được chuyển Admin", body, report.Id);
            await PushAsync(await SaveWithNotificationsAsync());
            return await MatchComplaintDetailAsync(report.Id, "Đã chuyển khiếu nại lên Admin phân xử. Elo của trận sẽ được tính sau khi Admin đóng khiếu nại.");
        }

        #endregion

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
            }.WithDeadline(r);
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
                FacilityAddress = facility?.StreetAddress,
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
                UpdatedAt = r.UpdatedAt,
                RefereeNote = r.RefereeNote,
                RefereeSubmittedAt = r.RefereeSubmittedAt,
                RefereeUserId = r.RefereeUserId,
                OrganizerDecisionNote = r.OrganizerDecisionNote,
                OrganizerDecidedAt = r.OrganizerDecidedAt,
                IsEscalatedToAdmin = r.IsEscalatedToAdmin,
                EscalatedReason = r.EscalatedReason,
                EscalatedAt = r.EscalatedAt,
                EscalationClosedAt = r.EscalationClosedAt,
                PendingFairPlayDelta = r.PendingFairPlayDelta
            }.WithDeadline(r);
        }
    }
}

