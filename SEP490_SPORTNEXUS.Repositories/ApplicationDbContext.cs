using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Query.SqlExpressions;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Bookings;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Finances;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Facilities;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Socials;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Tournaments;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.AiAssistant;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.System;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Identities;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.MasterData;

namespace SEP490_SPORTNEXUS_BE.Repositories
{
    public class ApplicationDbContext : DbContext
    {
        public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options) : base(options)
        {
        }

        public DbSet<Account> Accounts { get; set; }
        public DbSet<Role> Roles { get; set; }
        public DbSet<OtpVerification> OtpVerifications { get; set; }
        public DbSet<RefreshToken> RefreshTokens { get; set; }
        public DbSet<DeviceToken> DeviceTokens { get; set; }
        public DbSet<Court> Courts { get; set; }
        public DbSet<CourtSlot> CourtSlots { get; set; }
        public DbSet<Booking> Bookings { get; set; }
        public DbSet<BookingParticipant> BookingParticipants { get; set; }
        public DbSet<Wallet> Wallets { get; set; }
        public DbSet<Transaction> Transactions { get; set; }
        public DbSet<LfgCard> LfgCards { get; set; }
        public DbSet<LfgParticipant> LfgParticipants { get; set; }
        public DbSet<CommunityPost> CommunityPosts { get; set; }
        public DbSet<PostComment> PostComments { get; set; }
        public DbSet<ContentEditHistory> ContentEditHistories { get; set; }
        public DbSet<PostReaction> PostReactions { get; set; }
        public DbSet<Tournament> Tournaments { get; set; }
        public DbSet<TournamentPrize> TournamentPrizes { get; set; }
        public DbSet<TournamentParticipant> TournamentParticipants { get; set; }
        public DbSet<TournamentInvitation> TournamentInvitations { get; set; }
        public DbSet<BracketMatch> BracketMatches { get; set; }
        public DbSet<MatchScoreDetail> MatchScoreDetails { get; set; }
        public DbSet<MatchScoreSubmission> MatchScoreSubmissions { get; set; }
        public DbSet<MatchLiveEvent> MatchLiveEvents { get; set; }
        public DbSet<TournamentIncident> TournamentIncidents { get; set; }
        public DbSet<RefereeRating> RefereeRatings { get; set; }
        public DbSet<TournamentFacility> TournamentFacilities { get; set; }
        public DbSet<TournamentFestival> TournamentFestivals { get; set; }
        public DbSet<FestivalUnitMember> FestivalUnitMembers { get; set; }
        public DbSet<CheckInLog> CheckInLogs { get; set; }
        public DbSet<FairPlayRating> FairPlayRatings { get; set; }
        public DbSet<FairPlayAdjustment> FairPlayAdjustments { get; set; }
        public DbSet<FairPlayContextSettlement> FairPlayContextSettlements { get; set; }
        public DbSet<AiChatSession> AiChatSessions { get; set; }
        public DbSet<AiPromptLog> AiPromptLogs { get; set; }
        public DbSet<AiKnowledgeEntry> AiKnowledgeEntries { get; set; }
        public DbSet<PaymentGatewayLog> PaymentGatewayLogs { get; set; }
        public DbSet<SystemSetting> SystemSettings { get; set; }
        public DbSet<UserSportProfile> UserSportProfiles { get; set; }
        public DbSet<UserAvailability> UserAvailabilities { get; set; }
        public DbSet<UserPreference> UserPreferences { get; set; }
        public DbSet<SportRating> SportRatings { get; set; }
        public DbSet<SportRatingHistory> SportRatingHistories { get; set; }
        public DbSet<SkillAssessment> SkillAssessments { get; set; }
        public DbSet<SkillFeedback> SkillFeedbacks { get; set; }
        public DbSet<SkillQuestion> SkillQuestions { get; set; }
        public DbSet<SkillQuestionOption> SkillQuestionOptions { get; set; }
        public DbSet<TournamentStaff> TournamentStaffs { get; set; }
        public DbSet<MatchOfficial> MatchOfficials { get; set; }
        public DbSet<TournamentCourtRental> TournamentCourtRentals { get; set; }
        public DbSet<UserActivityLog> UserActivityLogs { get; set; }
        public DbSet<Product> Products { get; set; }
        public DbSet<ProductOrder> ProductOrders { get; set; }
        public DbSet<OwnerVerification> OwnerVerifications { get; set; }
        public DbSet<WithdrawalRequest> WithdrawalRequests { get; set; }
        public DbSet<Voucher> Vouchers { get; set; }
        public DbSet<PromotionPackage> PromotionPackages { get; set; }
        public DbSet<Promotion> Promotions { get; set; }
        public DbSet<PromotionRecommendation> PromotionRecommendations { get; set; }
        public DbSet<BookingCancellation> BookingCancellations { get; set; }
        public DbSet<NotificationLog> NotificationLogs { get; set; }
        public DbSet<NotificationBroadcast> NotificationBroadcasts { get; set; }
        public DbSet<PolicyDocument> PolicyDocuments { get; set; }
        public DbSet<AuditLog> AuditLogs { get; set; }
        public DbSet<SystemReport> SystemReports { get; set; }





        public DbSet<Team> Teams { get; set; }
        public DbSet<TeamMember> TeamMembers { get; set; }
        public DbSet<TeamInvitation> TeamInvitations { get; set; }
        public DbSet<SportCategory> SportCategories { get; set; }
        public DbSet<SportFormat> SportFormats { get; set; }
        public DbSet<Amenity> Amenities { get; set; }
        public DbSet<Province> Provinces { get; set; }
        public DbSet<Ward> Wards { get; set; }
        public DbSet<Facility> Facilities { get; set; }
        public DbSet<FacilityPricePeriod> FacilityPricePeriods { get; set; }
        public DbSet<FacilityImage> FacilityImages { get; set; }
        public DbSet<FacilityAmenity> FacilityAmenities { get; set; }
        public DbSet<FacilityReview> FacilityReviews { get; set; }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);
            // Đọc vĩ độ / kinh độ của cột geography trong truy vấn: ST_Y / ST_X(geometry(x))
            modelBuilder.HasDbFunction(typeof(GeoSql).GetMethod(nameof(GeoSql.Latitude))!).HasTranslation(args => GeoCoordinate("ST_Y", args[0]));
            modelBuilder.HasDbFunction(typeof(GeoSql).GetMethod(nameof(GeoSql.Longitude))!).HasTranslation(args => GeoCoordinate("ST_X", args[0]));
            modelBuilder.HasDbFunction(typeof(GeoSql).GetMethod(nameof(GeoSql.DistanceMeters))!).HasTranslation(args => GeoDistance(args[0], args[1], args[2]));
            modelBuilder.Entity<Role>()
                .HasIndex(r => r.Name)
                .IsUnique();
            modelBuilder.Entity<NotificationLog>()
                .HasIndex(n => new { n.UserId, n.IsRead, n.CreatedAt });

            modelBuilder.Entity<NotificationLog>()
                .HasIndex(n => n.BroadcastId);

            modelBuilder.Entity<NotificationBroadcast>()
                .HasOne(b => b.CreatedBy)
                .WithMany()
                .HasForeignKey(b => b.CreatedById)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<NotificationBroadcast>()
                .HasIndex(b => new { b.Status, b.ScheduledAt });

            // Điều khoản dịch vụ và chính sách bảo mật mỗi loại chỉ có 1 văn bản
            modelBuilder.Entity<AiKnowledgeEntry>().HasIndex(e => e.DefaultKey).IsUnique();
            modelBuilder.Entity<PolicyDocument>().HasIndex(d => d.Type).IsUnique().HasFilter("\"Type\" <> 'OTHER' AND \"IsDeleted\" = false");

            modelBuilder.Entity<Account>()
                .HasIndex(a => a.Username)
                .IsUnique();
            modelBuilder.Entity<RefreshToken>().HasIndex(r => new { r.AccountId, r.SessionId });
            modelBuilder.Entity<DeviceToken>().HasIndex(t => t.Token).IsUnique();
            modelBuilder.Entity<FairPlayContextSettlement>().HasIndex(s => s.ContextId).IsUnique();
            modelBuilder.Entity<FairPlayAdjustment>().HasIndex(a => new { a.UserId, a.CreatedAt });
            modelBuilder.Entity<Account>().HasIndex(a => a.GoogleId).IsUnique().HasFilter("\"GoogleId\" IS NOT NULL");
            modelBuilder.Entity<Account>().HasIndex(a => a.FacebookId).IsUnique().HasFilter("\"FacebookId\" IS NOT NULL");
            modelBuilder.Entity<Account>()
                .HasOne(a => a.Role)
                .WithMany(r => r.Accounts)
                .HasForeignKey(a => a.RoleId)
                .OnDelete(DeleteBehavior.Restrict);
            
            

            modelBuilder.Entity<Team>()
                .HasOne(t => t.CreatedBy)
                .WithMany()
                .HasForeignKey(t => t.CreatedById)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<TeamMember>()
                .HasOne(tm => tm.Team)
                .WithMany(t => t.Members)
                .HasForeignKey(tm => tm.TeamId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<TeamMember>()
                .HasOne(tm => tm.Account)
                .WithMany()
                .HasForeignKey(tm => tm.AccountId)
                .OnDelete(DeleteBehavior.Cascade);

            // 1 tài khoản chỉ có 1 dòng thành viên đang hoạt động trong 1 đội (chống chấp nhận lời mời 2 lần cùng lúc)
            modelBuilder.Entity<TeamMember>()
                .HasIndex(tm => new { tm.TeamId, tm.AccountId })
                .IsUnique()
                .HasFilter("\"IsDeleted\" = false")
                .HasDatabaseName("UX_TeamMembers_Team_Account_Active");

            modelBuilder.Entity<TeamInvitation>()
                .HasOne(ti => ti.Team)
                .WithMany()
                .HasForeignKey(ti => ti.TeamId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<TeamInvitation>()
                .HasOne(ti => ti.Invitee)
                .WithMany()
                .HasForeignKey(ti => ti.InviteeId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<TeamInvitation>()
                .HasOne(ti => ti.InvitedBy)
                .WithMany()
                .HasForeignKey(ti => ti.InvitedById)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<TeamInvitation>()
                .HasIndex(ti => new { ti.InviteeId, ti.Status });

            modelBuilder.Entity<TournamentInvitation>(e =>
            {
                e.HasOne(i => i.Tournament).WithMany().HasForeignKey(i => i.TournamentId).OnDelete(DeleteBehavior.Cascade);
                e.HasOne(i => i.Invitee).WithMany().HasForeignKey(i => i.InviteeId).OnDelete(DeleteBehavior.Restrict);
                e.HasOne(i => i.InvitedBy).WithMany().HasForeignKey(i => i.InvitedById).OnDelete(DeleteBehavior.Restrict);
                e.HasOne(i => i.Team).WithMany().HasForeignKey(i => i.TeamId).OnDelete(DeleteBehavior.Restrict);
                e.HasIndex(i => new { i.InviteeId, i.Status });
                e.HasIndex(i => new { i.TournamentId, i.Status });
            });
            modelBuilder.Entity<FacilityAmenity>()
                .HasKey(fa => new { fa.FacilityId, fa.AmenityId });

            // ===== Provinces & Wards =====
            modelBuilder.Entity<Province>(entity =>
            {
                entity.ToTable("Provinces");
                entity.HasKey(e => e.Code);
                entity.Property(e => e.Code).HasMaxLength(10);
                entity.Property(e => e.Name).HasMaxLength(100).IsRequired();
            });

            modelBuilder.Entity<Ward>(entity =>
            {
                entity.ToTable("Wards");
                entity.HasKey(e => e.Code);
                entity.Property(e => e.Code).HasMaxLength(10);
                entity.Property(e => e.ProvinceCode).HasMaxLength(10).IsRequired();
                entity.Property(e => e.Name).HasMaxLength(100).IsRequired();

                entity.HasOne(e => e.Province)
                      .WithMany(p => p.Wards)
                      .HasForeignKey(e => e.ProvinceCode)
                      .OnDelete(DeleteBehavior.Restrict);

                entity.HasIndex(e => e.ProvinceCode);
            });

            // Facility – quan hệ mới

            modelBuilder.Entity<Facility>(entity =>
            {
                // Address properties
                entity.Property(e => e.ProvinceCode)
                      .HasMaxLength(10)
                      .IsRequired();

                entity.Property(e => e.WardCode)
                      .HasMaxLength(10)
                      .IsRequired();

                entity.Property(e => e.StreetAddress)
                      .HasMaxLength(250);

                // Province relationship
                entity.HasOne(e => e.Province)
                      .WithMany()
                      .HasForeignKey(e => e.ProvinceCode)
                      .OnDelete(DeleteBehavior.Restrict);

                // Ward relationship
                entity.HasOne(e => e.Ward)
                      .WithMany()
                      .HasForeignKey(e => e.WardCode)
                      .OnDelete(DeleteBehavior.Restrict);

                // Owner relationship
                entity.HasOne(e => e.Owner)
                      .WithMany()
                      .HasForeignKey(e => e.OwnerId)
                      .OnDelete(DeleteBehavior.Restrict);

                // PostgreSQL PostGIS spatial index
                entity.HasIndex(e => e.Location)
                      .HasMethod("gist");
            });


            modelBuilder.Entity<FacilityReview>()
                .HasOne(fr => fr.User)
                .WithMany()
                .HasForeignKey(fr => fr.UserId)
                .OnDelete(DeleteBehavior.Restrict);
            // Mỗi lượt chơi chỉ được đánh giá 1 lần (tính cả đánh giá đã xóa)
            modelBuilder.Entity<FacilityReview>().HasIndex(r => new { r.UserId, r.BookingId }).IsUnique().HasFilter("\"BookingId\" IS NOT NULL");
            modelBuilder.Entity<FacilityReview>().HasIndex(r => new { r.UserId, r.LfgCardId }).IsUnique().HasFilter("\"LfgCardId\" IS NOT NULL");
            modelBuilder.Entity<FacilityReview>().HasIndex(r => new { r.UserId, r.TournamentId }).IsUnique().HasFilter("\"TournamentId\" IS NOT NULL");

            modelBuilder.Entity<Court>()
                .HasOne(c => c.Facility)
                .WithMany(f => f.Courts)
                .HasForeignKey(c => c.FacilityId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<Court>()
                .HasOne(c => c.Category)
                .WithMany()
                .HasForeignKey(c => c.CategoryId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<CourtSlot>()
                .Property(c => c.Status)
                .HasConversion<string>();

            modelBuilder.Entity<CheckInLog>()
                .Property(c => c.CheckOutType)
                .HasConversion<string>();

            // Job tự check-out chỉ quét các lượt còn mở
            modelBuilder.Entity<CheckInLog>()
                .HasIndex(c => c.CheckedOutAt);

            modelBuilder.Entity<CourtSlot>()
                .HasOne(s => s.Tournament)
                .WithMany()
                .HasForeignKey(s => s.TournamentId)
                .OnDelete(DeleteBehavior.SetNull);

            modelBuilder.Entity<CourtSlot>()
                .HasIndex(s => new { s.CourtId, s.StartTime })
                .IsUnique()
                .HasFilter("\"IsDeleted\" = false");

            modelBuilder.Entity<CourtSlot>()
                .HasOne(c => c.Court)
                .WithMany()
                .HasForeignKey(c => c.CourtId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<FacilityPricePeriod>()
                .HasOne(p => p.Facility)
                .WithMany()
                .HasForeignKey(p => p.FacilityId)
                .OnDelete(DeleteBehavior.Restrict);
            modelBuilder.Entity<FacilityPricePeriod>().HasIndex(p => new { p.FacilityId, p.FromDate });

            // Cơ sở / sân con / ca sân chỉ xóa mềm: không bao giờ để DB tự xóa dây chuyền xuống lịch sử đặt sân
            modelBuilder.Entity<Booking>().HasIndex(b => b.RecurringGroupId);

            modelBuilder.Entity<PromotionRecommendation>().HasOne(r => r.Facility).WithMany().HasForeignKey(r => r.FacilityId).OnDelete(DeleteBehavior.Restrict);
            modelBuilder.Entity<PromotionRecommendation>().HasOne(r => r.Package).WithMany().HasForeignKey(r => r.PackageId).OnDelete(DeleteBehavior.Restrict);
            modelBuilder.Entity<PromotionRecommendation>().HasIndex(r => new { r.FacilityId, r.CreatedAt });

            modelBuilder.Entity<Booking>()
                .HasOne(b => b.CourtSlot)
                .WithMany()
                .HasForeignKey(b => b.CourtSlotId)
                .OnDelete(DeleteBehavior.Restrict);


            modelBuilder.Entity<Booking>()
                .Property(b => b.Status)
                .HasConversion<string>();

            modelBuilder.Entity<BookingParticipant>()
                .Property(bp => bp.PaymentStatus)
                .HasConversion<string>();

            modelBuilder.Entity<Transaction>()
                .Property(t => t.Type)
                .HasConversion<string>();

            modelBuilder.Entity<Wallet>()
                .HasIndex(w => w.UserId)
                .IsUnique();

            // Mã đơn PayOS (orderCode) để webhook tìm đúng giao dịch nạp tiền
            modelBuilder.Entity<Transaction>()
                .HasIndex(t => t.ExternalRef)
                .IsUnique()
                .HasFilter("\"ExternalRef\" IS NOT NULL");

            modelBuilder.Entity<FairPlayAdjustment>().HasIndex(a => a.UserId);
            modelBuilder.Entity<FairPlayRating>().HasIndex(r => r.RevieweeId);

            modelBuilder.Entity<UserSportProfile>()
                .HasIndex(p => new { p.UserId, p.SportCategoryId })
                .IsUnique()
                .HasFilter("\"IsDeleted\" = false");

            modelBuilder.Entity<UserAvailability>()
                .HasIndex(a => a.UserId);

            modelBuilder.Entity<UserPreference>()
                .HasIndex(p => p.UserId)
                .IsUnique();

            modelBuilder.Entity<SportRating>()
                .HasIndex(r => new { r.OwnerType, r.OwnerId, r.SportCategoryId, r.RatingType })
                .IsUnique();
            modelBuilder.Entity<SportRating>()
                .HasIndex(r => new { r.SportCategoryId, r.RatingType, r.Rating });
            modelBuilder.Entity<SkillAssessment>()
                .HasIndex(a => new { a.UserId, a.SportCategoryId, a.CreatedAt });
            modelBuilder.Entity<SkillAssessment>()
                .HasIndex(a => a.EvidenceStatus);
            modelBuilder.Entity<SkillFeedback>()
                .HasIndex(f => new { f.ReviewerId, f.RevieweeId, f.ContextId })
                .IsUnique();
            modelBuilder.Entity<SkillFeedback>()
                .HasIndex(f => new { f.RevieweeId, f.SportCategoryId, f.AppliedAt });
            modelBuilder.Entity<SkillQuestion>()
                .HasIndex(q => new { q.ScoringRule, q.Code });
            modelBuilder.Entity<ContentEditHistory>()
                .HasIndex(h => new { h.TargetType, h.TargetId, h.EditedAt });
            modelBuilder.Entity<SkillQuestionOption>()
                .HasOne(o => o.Question).WithMany(q => q.Options).HasForeignKey(o => o.QuestionId).OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<UserActivityLog>()
                .HasIndex(l => new { l.UserId, l.CreatedAt });

            modelBuilder.Entity<OwnerVerification>()
                .HasIndex(v => new { v.UserId, v.CreatedAt });
            modelBuilder.Entity<OwnerVerification>()
                .HasIndex(v => v.Status);

            modelBuilder.Entity<WithdrawalRequest>()
                .HasIndex(w => new { w.Status, w.CreatedAt });

            modelBuilder.Entity<Voucher>()
                .HasIndex(v => new { v.UserId, v.Status, v.ExpiredDate });
            modelBuilder.Entity<Voucher>()
                .HasOne(v => v.User).WithMany().HasForeignKey(v => v.UserId).OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<Promotion>()
                .HasIndex(p => new { p.TargetType, p.TargetId, p.EndAt });

            modelBuilder.Entity<LfgCard>()
                .Property(c => c.Status)
                .HasConversion<string>();

            modelBuilder.Entity<LfgParticipant>()
                .Property(p => p.Status)
                .HasConversion<string>();

            modelBuilder.Entity<LfgParticipant>()
                .Property(p => p.PaymentStatus)
                .HasConversion<string>();

            modelBuilder.Entity<LfgCard>()
                .HasOne(c => c.Host)
                .WithMany()
                .HasForeignKey(c => c.HostId)
                .OnDelete(DeleteBehavior.Restrict);

            // Kèo đội: đội chủ kèo (HostTeamId) và đội thách đấu (ChallengerTeamId)
            modelBuilder.Entity<LfgCard>()
                .HasOne(c => c.HostTeam).WithMany().HasForeignKey(c => c.HostTeamId).OnDelete(DeleteBehavior.Restrict);
            modelBuilder.Entity<LfgCard>()
                .HasOne(c => c.ChallengerTeam).WithMany().HasForeignKey(c => c.ChallengerTeamId).OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<LfgParticipant>()
                .HasOne(p => p.LfgCard)
                .WithMany(c => c.Participants)
                .HasForeignKey(p => p.LfgCardId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<PostComment>()
                .HasOne(c => c.Post)
                .WithMany(p => p.Comments)
                .HasForeignKey(c => c.PostId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<PostComment>()
                .HasOne(c => c.ParentComment)
                .WithMany()
                .HasForeignKey(c => c.ParentCommentId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<PostReaction>()
                .HasOne(r => r.Post)
                .WithMany(p => p.Reactions)
                .HasForeignKey(r => r.PostId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<PostReaction>()
                .HasOne(r => r.User)
                .WithMany()
                .HasForeignKey(r => r.UserId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<PostReaction>()
                .HasIndex(r => new { r.PostId, r.UserId })
                .IsUnique();

            modelBuilder.Entity<CommunityPost>()
                .HasOne(p => p.LfgCard)
                .WithMany()
                .HasForeignKey(p => p.LfgCardId)
                .OnDelete(DeleteBehavior.SetNull);

            modelBuilder.Entity<CommunityPost>()
                .HasOne(p => p.Tournament)
                .WithMany()
                .HasForeignKey(p => p.TournamentId)
                .OnDelete(DeleteBehavior.SetNull);

            modelBuilder.Entity<CommunityPost>()
                .HasOne(p => p.SportCategory)
                .WithMany()
                .HasForeignKey(p => p.SportCategoryId)
                .OnDelete(DeleteBehavior.SetNull);

            modelBuilder.Entity<CommunityPost>()
                .HasIndex(p => p.CreatedAt);

            modelBuilder.Entity<Tournament>()
                .Property(t => t.CategoryType)
                .HasConversion<string>();

            modelBuilder.Entity<Tournament>()
                .Property(t => t.Status)
                .HasConversion<string>();

            modelBuilder.Entity<TournamentParticipant>()
                .Property(tp => tp.PaymentStatus)
                .HasConversion<string>();
                
            modelBuilder.Entity<BracketMatch>()
                .HasOne(bm => bm.Participant1)
                .WithMany()
                .HasForeignKey(bm => bm.Participant1Id)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<BracketMatch>()
                .HasOne(bm => bm.Participant2)
                .WithMany()
                .HasForeignKey(bm => bm.Participant2Id)
                .OnDelete(DeleteBehavior.Restrict);
                
            modelBuilder.Entity<BracketMatch>()
                .HasOne(bm => bm.Winner)
                .WithMany()
                .HasForeignKey(bm => bm.WinnerId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<MatchScoreSubmission>()
                .HasOne(s => s.Participant)
                .WithMany()
                .HasForeignKey(s => s.ParticipantId)
                .OnDelete(DeleteBehavior.Restrict);

            // 2 người bấm điểm cùng lúc không ra 2 dòng cùng thứ tự
            modelBuilder.Entity<MatchLiveEvent>()
                .HasIndex(e => new { e.BracketMatchId, e.Sequence })
                .IsUnique();

            modelBuilder.Entity<RefereeRating>()
                .HasIndex(r => new { r.BracketMatchId, r.TournamentStaffId, r.RaterId })
                .IsUnique();

            modelBuilder.Entity<RefereeRating>()
                .HasOne(r => r.Staff)
                .WithMany()
                .HasForeignKey(r => r.TournamentStaffId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<Tournament>().Property(t => t.ClosedCourtIds).HasDefaultValueSql("'{}'");
            modelBuilder.Entity<TournamentFacility>()
                .HasOne(f => f.Facility)
                .WithMany()
                .HasForeignKey(f => f.FacilityId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<Tournament>()
                .HasOne(t => t.Festival)
                .WithMany(f => f.Tournaments)
                .HasForeignKey(t => t.FestivalId)
                .OnDelete(DeleteBehavior.SetNull);

            modelBuilder.Entity<TournamentFestival>()
                .HasOne(f => f.Organizer)
                .WithMany()
                .HasForeignKey(f => f.OrganizerId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<FestivalUnitMember>()
                .HasIndex(m => new { m.FestivalId, m.AccountId })
                .IsUnique();

            modelBuilder.Entity<BookingCancellation>()
                .HasIndex(bc => bc.BookingId)
                .IsUnique();

            modelBuilder.Entity<SystemReport>()
                .Property(sr => sr.TargetType)
                .HasConversion<string>();

            modelBuilder.Entity<SystemReport>()
                .Property(sr => sr.Status)
                .HasConversion<string>();

            modelBuilder.Entity<SystemReport>()
                .HasOne(sr => sr.Reporter)
                .WithMany()
                .HasForeignKey(sr => sr.ReporterId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<SystemReport>()
                .HasOne(sr => sr.TargetUser)
                .WithMany()
                .HasForeignKey(sr => sr.TargetUserId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<SystemReport>()
                .HasOne(sr => sr.ResolvedByAdmin)
                .WithMany()
                .HasForeignKey(sr => sr.ResolvedByAdminId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<SystemReport>()
                .HasOne(sr => sr.Booking)
                .WithMany()
                .HasForeignKey(sr => sr.BookingId)
                .OnDelete(DeleteBehavior.SetNull);

            modelBuilder.Entity<SystemReport>()
                .HasOne(sr => sr.Facility)
                .WithMany()
                .HasForeignKey(sr => sr.FacilityId)
                .OnDelete(DeleteBehavior.SetNull);

            modelBuilder.Entity<Role>().HasData(
                new Role { Id = RoleIds.Player, Name = "Player" },
                new Role { Id = RoleIds.Owner, Name = "Owner" },
                new Role { Id = RoleIds.Admin, Name = "Admin" }
            );
        }

        private static SqlExpression GeoDistance(SqlExpression location, SqlExpression latitude, SqlExpression longitude)
        {
            var geometryType = typeof(NetTopologySuite.Geometries.Geometry);
            var point = new SqlFunctionExpression("ST_MakePoint", new[] { longitude, latitude }, true, new[] { true, true }, geometryType, location.TypeMapping);
            var withSrid = new SqlFunctionExpression("ST_SetSRID", new SqlExpression[] { point, new SqlFragmentExpression("4326") }, true, new[] { true, false }, geometryType, location.TypeMapping);
            var geography = new SqlFunctionExpression("geography", new SqlExpression[] { withSrid }, true, new[] { true }, geometryType, location.TypeMapping);
            return new SqlFunctionExpression("ST_Distance", new SqlExpression[] { location, geography }, true, new[] { true, true }, typeof(double), null);
        }

        private static SqlExpression GeoCoordinate(string function, SqlExpression point) =>
            new SqlFunctionExpression(function,
                new SqlExpression[] { new SqlFunctionExpression("geometry", new[] { point }, true, new[] { true }, typeof(NetTopologySuite.Geometries.Geometry), point.TypeMapping) },
                true, new[] { true }, typeof(double), null);
    }
}
