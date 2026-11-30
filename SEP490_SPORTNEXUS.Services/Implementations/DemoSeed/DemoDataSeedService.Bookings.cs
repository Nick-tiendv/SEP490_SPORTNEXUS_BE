using SEP490_SPORTNEXUS_BE.Repositories.Entities.Bookings;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Facilities;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Identities;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Socials;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Tournaments;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using SEP490_SPORTNEXUS_BE.Services.Helpers;
using System;
using System.Collections.Generic;
using System.Linq;
using static SEP490_SPORTNEXUS_BE.Services.Implementations.DemoSeed.DemoSeedContent;

namespace SEP490_SPORTNEXUS_BE.Services.Implementations.DemoSeed
{
    /// <summary>Đặt sân: lịch sử đã chơi / đã hủy, đơn sắp tới, gói định kỳ, kèo LFG</summary>
    public partial class DemoDataSeedService
    {
        private sealed class SeedBooking
        {
            public Booking Booking = null!;
            public CourtSlot Slot = null!;
            public SeedCourt Court = null!;
            public List<BookingParticipant> Participants = new();
        }

        private readonly List<SeedBooking> _played = new();
        private readonly List<SeedBooking> _upcoming = new();

        // ---------- Ca sân ----------

        private int SlotsPerDay(SeedCourt c) => (int)((c.Facility.Def.Close - c.Facility.Def.Open).TotalMinutes / c.Group.SlotMinutes);

        private decimal PriceAt(SeedCourt c, DateTime day, TimeSpan t) =>
            SlotPriceRules.PriceFor(SlotPriceRules.Parse(c.Entity.PriceRulesJson), day.DayOfWeek, t, c.Entity.DefaultPrice);

        /// <summary>Chọn ca (thứ tự trong ngày) ưu tiên giờ đông khách: sáng sớm và chiều tối</summary>
        private int PopularIndex(SeedCourt c)
        {
            int n = SlotsPerDay(c);
            double hour = _rnd.NextDouble() < 0.7 ? 17 + _rnd.NextDouble() * 4 : 5.5 + _rnd.NextDouble() * 12;
            int k = (int)Math.Floor((hour - c.Facility.Def.Open.TotalHours) * 60 / c.Group.SlotMinutes);
            return Math.Clamp(k, 0, n - 1);
        }

        /// <summary>Tạo ca trong quá khứ (đúng lưới giờ mở cửa + thời lượng ca), null nếu ca đó đã dùng</summary>
        private CourtSlot? PastSlot(SeedCourt c, DateTime day, int index, CourtSlotStatus status = CourtSlotStatus.Booked)
        {
            var t = c.Facility.Def.Open + TimeSpan.FromMinutes(index * c.Group.SlotMinutes);
            var start = VietnamTime.ToUtc(day, t);
            if (start >= _now || !c.PastTaken.Add(start)) return null;
            var slot = new CourtSlot
            {
                Id = Guid.NewGuid(), CourtId = c.Entity.Id, StartTime = start, EndTime = start.AddMinutes(c.Group.SlotMinutes),
                Price = PriceAt(c, day, t), Status = status
            };
            _context.CourtSlots.Add(slot);
            return slot;
        }

        /// <summary>Lấy 1 ca trống sắp tới của sân (đã sinh tự động) trong khoảng ngày cho trước</summary>
        private CourtSlot? TakeUpcoming(SeedCourt c, double minDays, double maxDays, bool evening = true)
        {
            var from = _now.AddDays(minDays);
            var to = _now.AddDays(maxDays);
            var candidates = c.Upcoming.Where(s => s.StartTime >= from && s.StartTime <= to
                && (!evening || VietnamTime.ToVietnam(s.StartTime).Hour is >= 17 and <= 20 || VietnamTime.ToVietnam(s.StartTime).DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday)).ToList();
            if (candidates.Count == 0) candidates = c.Upcoming.Where(s => s.StartTime >= from && s.StartTime <= to).ToList();
            if (candidates.Count == 0) return null;
            var slot = Pick(candidates);
            c.Upcoming.Remove(slot);
            return slot;
        }

        // ---------- Đơn đặt ----------

        /// <summary>Đơn đã thanh toán (tiền đang tạm giữ). Có bạn góp tiền thì chia đều, phần lẻ người đặt trả</summary>
        private SeedBooking Book(SeedCourt c, CourtSlot slot, Guid hostId, DateTimeOffset createdAt, IList<Guid>? friends = null, decimal? amount = null, Guid? groupId = null)
        {
            decimal total = amount ?? slot.Price;
            var b = new Booking
            {
                Id = Guid.NewGuid(), HostId = hostId, CourtSlotId = slot.Id, OriginalAmount = slot.Price, TotalAmount = total, PaidAmount = total,
                Status = BookingStatus.PAID, CreatedAt = createdAt, RecurringGroupId = groupId,
                DiscountType = groupId.HasValue && total < slot.Price ? "BULK_BOOKING" : null
            };
            _context.Bookings.Add(b);
            slot.Status = CourtSlotStatus.Booked;
            var sb = new SeedBooking { Booking = b, Slot = slot, Court = c };

            var payers = new List<Guid> { hostId };
            if (friends != null) payers.AddRange(friends.Where(f => f != hostId));
            decimal share = Math.Floor(total / payers.Count);
            for (int i = 0; i < payers.Count; i++)
            {
                decimal part = i == 0 ? total - share * (payers.Count - 1) : share;
                var p = new BookingParticipant
                {
                    Id = Guid.NewGuid(), BookingId = b.Id, UserId = payers[i], AmountContributed = part, PaymentStatus = PaymentStatus.HELD,
                    QrCode = QrTokens.New(QrTokens.BookingPrefix)
                };
                _context.BookingParticipants.Add(p);
                sb.Participants.Add(p);
                _ledger.Hold(payers[i], part, BookingPayoutHelper.HoldStatus, b.Id, createdAt.AddMinutes(i));
            }
            Count("Bookings");
            return sb;
        }

        /// <summary>Đã chơi: check-in; hết hạn khiếu nại (24h) thì tiền chuyển chủ sân (trừ phí nền tảng)</summary>
        private void Complete(SeedBooking sb)
        {
            var b = sb.Booking;
            b.Status = BookingStatus.CHECKED_IN;
            var ownerId = sb.Court.Facility.OwnerId;
            foreach (var p in sb.Participants)
            {
                p.IsCheckedIn = true;
                _context.CheckInLogs.Add(new CheckInLog
                {
                    Id = Guid.NewGuid(), FacilityId = sb.Court.Facility.Entity.Id, BookingParticipantId = p.Id, ScannedById = ownerId,
                    CheckedInAt = sb.Slot.StartTime.AddMinutes(-5 - _rnd.Next(0, 15)), CheckedOutAt = sb.Slot.EndTime, CheckOutType = CheckOutType.AUTO
                });
            }
            var settleAt = sb.Slot.EndTime.AddHours(24);
            if (settleAt < _now)
            {
                foreach (var p in sb.Participants)
                {
                    _ledger.Release(p.UserId, p.AmountContributed, BookingPayoutHelper.ReleaseStatus, b.Id, settleAt);
                    p.PaymentStatus = PaymentStatus.RELEASED;
                }
                SettleOwner(b, ownerId, b.TotalAmount, settleAt);
                _context.FairPlayContextSettlements.Add(new FairPlayContextSettlement
                {
                    Id = Guid.NewGuid(), ContextId = b.Id, ContextType = "BOOKING", ReminderSentAt = sb.Slot.EndTime.AddMinutes(30),
                    NoShowProcessedAt = sb.Slot.EndTime.AddHours(1), RatingsSettledAt = settleAt
                });
            }
            _played.Add(sb);
        }

        private void SettleOwner(Booking b, Guid ownerId, decimal toOwner, DateTimeOffset at)
        {
            decimal fee = toOwner > 0 ? Math.Min(toOwner, BookingPayoutHelper.FeeOf(b, _feePercent)) : 0m;
            b.PlatformFee = fee;
            b.OwnerEarning = toOwner - fee;
            b.SettledAt = at;
            _ledger.Deposit(ownerId, toOwner - fee, BookingPayoutHelper.EarningStatus, b.Id, at);
        }

        /// <summary>Người đặt tự hủy trước giờ chơi theo chính sách hoàn tiền</summary>
        private void CancelByHost(SeedBooking sb, DateTimeOffset cancelAt)
        {
            var b = sb.Booking;
            var (_, percent, tier) = BookingCancelPolicy.Evaluate(sb.Slot.StartTime - cancelAt, false, false);
            decimal refund = Math.Round(b.TotalAmount * percent / 100m, 0);
            var host = sb.Participants[0];
            _ledger.Unhold(host.UserId, refund, percent > 0 ? "REFUNDED" : "NO_REFUND_LATE_CANCEL", b.Id, cancelAt);
            _ledger.Release(host.UserId, b.TotalAmount - refund, BookingPayoutHelper.ReleaseStatus, b.Id, cancelAt);
            host.PaymentStatus = b.TotalAmount - refund > 0 ? PaymentStatus.RELEASED : PaymentStatus.REFUNDED;
            b.Status = BookingStatus.CANCELLED;
            b.RefundedAmount = refund;
            sb.Slot.Status = CourtSlotStatus.Available;
            if (b.TotalAmount - refund > 0) SettleOwner(b, sb.Court.Facility.OwnerId, b.TotalAmount - refund, cancelAt);
            else b.SettledAt = cancelAt;
            _context.BookingCancellations.Add(new BookingCancellation
            {
                Id = Guid.NewGuid(), BookingId = b.Id, CancelledBy = b.HostId, RefundAmount = refund, PenaltyAmount = b.TotalAmount - refund,
                PolicyTier = tier, CreatedAt = cancelAt,
                Reason = Pick(new[] { "Bận việc đột xuất", "Đội không đủ người", "Trời mưa, đổi lịch khác", "Đặt nhầm giờ" })
            });
            Count("Bookings (đã hủy)");
        }

        // ---------- Lịch sử 45 ngày ----------

        private void SeedBookingHistory()
        {
            foreach (var f in _facilities.Where(f => f.Approved))
            {
                var locals = PlayersIn(f.City);
                foreach (var c in f.Courts)
                {
                    int n = 7 + _rnd.Next(0, 6);
                    for (int i = 0; i < n; i++)
                    {
                        var day = _today.AddDays(-(1 + _rnd.Next(0, HistoryDays)));
                        var slot = PastSlot(c, day, PopularIndex(c));
                        if (slot == null) continue;
                        var host = Pick(locals);
                        var friends = _rnd.NextDouble() < 0.35 ? PickMany(locals, 1 + _rnd.Next(0, 2), new[] { host }).Select(a => a.Id).ToList() : null;
                        var sb = Book(c, slot, host.Id, slot.StartTime.AddDays(-(1 + _rnd.Next(0, 6))).AddHours(-_rnd.Next(1, 10)), friends);
                        if (_rnd.NextDouble() < 0.08 && friends == null)
                            CancelByHost(sb, slot.StartTime.AddDays(-(2 + _rnd.Next(0, 9))) > sb.Booking.CreatedAt ? slot.StartTime.AddDays(-(2 + _rnd.Next(0, 9))) : sb.Booking.CreatedAt.AddHours(1));
                        else
                            Complete(sb);
                    }
                }
            }
        }

        // ---------- Đơn sắp tới ----------

        private void SeedUpcomingBookings()
        {
            foreach (var f in _facilities.Where(f => f.Approved))
            {
                var locals = PlayersIn(f.City);
                int n = 8 + _rnd.Next(0, 6);
                for (int i = 0; i < n; i++)
                {
                    var c = Pick(f.Courts);
                    var slot = TakeUpcoming(c, 0.2, 10);
                    if (slot == null) continue;
                    var host = Pick(locals);
                    var friends = _rnd.NextDouble() < 0.3 ? PickMany(locals, 1, new[] { host }).Select(a => a.Id).ToList() : null;
                    var created = _now.AddHours(-_rnd.Next(2, 72));
                    _upcoming.Add(Book(c, slot, host.Id, created, friends));
                }
            }
        }

        /// <summary>Gói định kỳ 4 buổi cùng sân, cùng giờ: 2 buổi đã chơi, 2 buổi sắp tới, giảm theo % của cơ sở</summary>
        private void SeedRecurringPackages()
        {
            foreach (var f in _facilities.Where(f => f.Approved && f.Def.RecurringDiscount > 0).Take(3))
            {
                var c = f.Courts[0];
                var host = Pick(PlayersIn(f.City));
                var groupId = Guid.NewGuid();
                // Buổi sắp tới đầu tiên trong 2-7 ngày, các buổi cách nhau đúng 7 ngày
                var anchor = c.Upcoming.Where(s => s.StartTime > _now.AddDays(2) && s.StartTime < _now.AddDays(7)
                    && VietnamTime.ToVietnam(s.StartTime).Hour is >= 18 and <= 19).OrderBy(s => s.StartTime).FirstOrDefault();
                if (anchor == null) continue;
                var third = anchor.StartTime;
                var fourth = c.Upcoming.FirstOrDefault(s => s.StartTime == third.AddDays(7));
                if (fourth == null) continue;
                var vnT = VietnamTime.ToVietnam(third);
                int index = (int)((vnT.TimeOfDay - f.Def.Open).TotalMinutes / c.Group.SlotMinutes);
                var s1 = PastSlot(c, vnT.Date.AddDays(-14), index);
                var s2 = PastSlot(c, vnT.Date.AddDays(-7), index);
                if (s1 == null || s2 == null) continue;
                c.Upcoming.Remove(anchor); c.Upcoming.Remove(fourth);
                var created = s1.StartTime.AddDays(-3);
                foreach (var s in new[] { s1, s2, anchor, fourth })
                {
                    decimal price = Math.Round(s.Price * (100 - f.Def.RecurringDiscount) / 100m / 1000m, 0) * 1000m;
                    var sb = Book(c, s, host.Id, created, amount: price, groupId: groupId);
                    if (s.StartTime < _now) Complete(sb); else _upcoming.Add(sb);
                }
                Count("Gói định kỳ");
            }
        }

        // ---------- Kèo LFG ----------

        private LfgParticipant LfgJoin(LfgCard card, Guid userId, LfgParticipantStatus status, DateTimeOffset at, string? side = null, bool paid = true)
        {
            var p = new LfgParticipant
            {
                Id = Guid.NewGuid(), LfgCardId = card.Id, UserId = userId, Status = status, Side = side, JoinedAt = at,
                QrCode = status == LfgParticipantStatus.ACCEPTED ? QrTokens.New(QrTokens.LfgPrefix) : null,
                AmountPaid = paid ? card.PricePerPerson : 0, PaymentStatus = paid ? PaymentStatus.HELD : PaymentStatus.PENDING,
                RespondedAt = card.RequireApproval && status != LfgParticipantStatus.PENDING ? at.AddHours(1) : null
            };
            _context.LfgParticipants.Add(p);
            if (paid) _ledger.Hold(userId, card.PricePerPerson, LfgEscrowHelper.HoldStatus, card.Id, at);
            return p;
        }

        private LfgCard NewCard(SeedBooking sb, int totalSlots, int? sideSize, bool requireApproval, string level)
        {
            var card = new LfgCard
            {
                Id = Guid.NewGuid(), HostId = sb.Booking.HostId, BookingId = sb.Booking.Id, TotalSlots = totalSlots, SlotsNeeded = totalSlots, SideSize = sideSize,
                PricePerPerson = Math.Floor(sb.Booking.TotalAmount / (1 + totalSlots) / 1000m) * 1000m, RequireApproval = requireApproval,
                SkillLevelTag = level, Description = Pick(LfgDescriptions), CreatedAt = sb.Booking.CreatedAt.AddMinutes(2), Status = LfgCardStatus.PENDING
            };
            _context.LfgCards.Add(card);
            Count("LfgCards");
            return card;
        }

        private static string Level(int i) => (i % 4) switch { 0 => "BEGINNER", 1 => "INTERMEDIATE", 2 => "INTERMEDIATE", _ => "ADVANCED" };

        private readonly List<LfgCard> _openCards = new();

        private void SeedLfg()
        {
            // 1. Kèo đã chơi: đủ người, tiền đã chuyển cho chủ kèo, có đánh giá Fair Play
            var pastCandidates = _played.Where(p => p.Participants.Count == 1 && p.Booking.Status == BookingStatus.CHECKED_IN && p.Booking.SettledAt != null
                && p.Slot.StartTime > p.Booking.CreatedAt.AddDays(2) && p.Booking.RecurringGroupId == null).OrderBy(_ => _rnd.Next()).Take(24).ToList();
            int idx = 0;
            foreach (var sb in pastCandidates)
            {
                var g = sb.Court.Group;
                bool versus = g.Sport == Football && idx % 3 == 0;
                int total = versus ? 2 * g.TeamSize!.Value - 1 : g.Sport is Football or Basketball or Volleyball ? 5 + _rnd.Next(0, 4) : 3;
                var card = NewCard(sb, total, versus ? g.TeamSize : null, false, Level(idx++));
                var locals = PlayersIn(sb.Court.Facility.City);
                var joiners = PickMany(locals, Math.Min(total, locals.Count - 1), new[] { locals.First(a => a.Id == sb.Booking.HostId) });
                var members = new List<Guid> { sb.Booking.HostId };
                for (int j = 0; j < joiners.Count; j++)
                {
                    var p = LfgJoin(card, joiners[j].Id, LfgParticipantStatus.ACCEPTED, card.CreatedAt.AddHours(3 + j * 5),
                        versus ? (j < g.TeamSize!.Value - 1 ? "A" : "B") : null);
                    p.IsCheckedIn = true;
                    p.PaymentStatus = PaymentStatus.RELEASED;
                    p.SettledAt = sb.Slot.StartTime;
                    _ledger.Release(joiners[j].Id, p.AmountPaid, LfgEscrowHelper.ReleaseStatus, card.Id, sb.Slot.StartTime);
                    _ledger.Deposit(sb.Booking.HostId, p.AmountPaid, LfgEscrowHelper.ReleaseStatus, card.Id, sb.Slot.StartTime);
                    _context.CheckInLogs.Add(new CheckInLog
                    {
                        Id = Guid.NewGuid(), FacilityId = sb.Court.Facility.Entity.Id, LfgParticipantId = p.Id, ScannedById = sb.Court.Facility.OwnerId,
                        CheckedInAt = sb.Slot.StartTime.AddMinutes(-_rnd.Next(3, 15)), CheckedOutAt = sb.Slot.EndTime, CheckOutType = CheckOutType.AUTO
                    });
                    members.Add(joiners[j].Id);
                }
                card.SlotsNeeded = total - joiners.Count;
                card.Status = LfgCardStatus.FILLED;
                if (card.SlotsNeeded > 0) card.HostAbsorbedAt = sb.Slot.StartTime.AddHours(-6);
                SeedFairPlay(card.Id, members, sb.Slot.EndTime);
            }

            // 2. Kèo sắp tới: đang gom người / đã đủ / cần duyệt / đối kháng
            var upcomingCandidates = _upcoming.Where(u => u.Participants.Count == 1 && u.Booking.RecurringGroupId == null
                && u.Slot.StartTime > _now.AddDays(1.2)).OrderBy(_ => _rnd.Next()).Take(18).ToList();
            idx = 0;
            foreach (var sb in upcomingCandidates)
            {
                // Kèo phải tạo trước giờ chơi ít nhất 2 ngày
                var created = sb.Slot.StartTime.AddDays(-2).AddHours(-_rnd.Next(1, 24));
                if (created > _now.AddHours(-1)) created = _now.AddHours(-1 - _rnd.Next(0, 5));
                if (sb.Slot.StartTime - created < TimeSpan.FromDays(2)) continue;
                sb.Booking.CreatedAt = created.AddMinutes(-2);
                foreach (var t in _context.ChangeTracker.Entries<Repositories.Entities.Finances.Transaction>()
                    .Where(e => e.Entity.ReferenceId == sb.Booking.Id)) t.Entity.CreatedAt = sb.Booking.CreatedAt;

                var g = sb.Court.Group;
                bool versus = g.Sport == Football && idx % 3 == 0;
                bool approval = idx % 4 == 1;
                int total = versus ? 2 * g.TeamSize!.Value - 1 : g.Sport is Football or Basketball or Volleyball ? 6 : 3;
                var card = NewCard(sb, total, versus ? g.TeamSize : null, approval, Level(idx));
                var locals = PlayersIn(sb.Court.Facility.City);
                int accepted = idx % 3 == 2 ? total : Math.Max(1, total - 1 - _rnd.Next(0, Math.Max(1, total - 1)));
                var joiners = PickMany(locals, Math.Min(accepted, locals.Count - 1), new[] { locals.First(a => a.Id == sb.Booking.HostId) });
                for (int j = 0; j < joiners.Count; j++)
                {
                    var at = card.CreatedAt.AddHours(2 + j * 3);
                    if (at > _now) at = _now.AddMinutes(-10 * (j + 1));
                    LfgJoin(card, joiners[j].Id, LfgParticipantStatus.ACCEPTED, at, versus ? (j % 2 == 0 ? "B" : "A") : null);
                }
                card.SlotsNeeded = total - joiners.Count;
                card.Status = card.SlotsNeeded == 0 ? LfgCardStatus.FILLED : LfgCardStatus.PENDING;
                if (approval && card.SlotsNeeded > 0)
                {
                    var waiting = PickMany(locals, 1, joiners.Append(locals.First(a => a.Id == sb.Booking.HostId))).FirstOrDefault();
                    if (waiting != null) LfgJoin(card, waiting.Id, LfgParticipantStatus.PENDING, _now.AddHours(-2), paid: false);
                }
                if (card.Status == LfgCardStatus.PENDING) _openCards.Add(card);
                idx++;
            }

            // 3. Kèo bị hệ thống hủy vì không đủ người: hoàn tiền cho mọi người, trả ca
            foreach (var f in _facilities.Where(f => f.Approved && f.Def.Courts.Any(c => c.Sport is Badminton or Pickleball)).Take(3))
                CancelExpiredLfg(f.Courts[0]);
        }

        /// <summary>Kèo đã qua mốc chốt mà chưa đủ người: hệ thống hủy kèo, hủy đơn sân, hoàn 100% cho chủ kèo và người đã nhận suất</summary>
        private void CancelExpiredLfg(SeedCourt c)
        {
            CourtSlot? slot = null;
            for (int t = 0; t < 10 && slot == null; t++) slot = PastSlot(c, _today.AddDays(-(3 + _rnd.Next(0, 20))), PopularIndex(c));
            if (slot == null) return;
            var hostAcc = Pick(PlayersIn(c.Facility.City));
            var sb = Book(c, slot, hostAcc.Id, slot.StartTime.AddDays(-4));
            var b = sb.Booking;
            var host = sb.Participants[0];
            var cancelAt = slot.StartTime.AddHours(-6);
            var card = NewCard(sb, 3, null, false, "INTERMEDIATE");
            var joiner = PickMany(PlayersIn(c.Facility.City), 1, new[] { hostAcc }).First();
            var p1 = LfgJoin(card, joiner.Id, LfgParticipantStatus.ACCEPTED, card.CreatedAt.AddHours(5));
            _ledger.Unhold(joiner.Id, p1.AmountPaid, LfgEscrowHelper.RefundStatus, card.Id, cancelAt);
            p1.Status = LfgParticipantStatus.CANCELLED;
            p1.PaymentStatus = PaymentStatus.REFUNDED;
            p1.SettledAt = cancelAt;
            card.SlotsNeeded = 2;
            card.Status = LfgCardStatus.CANCELLED;
            card.CancelledAt = cancelAt;
            card.CancelReason = "Kèo chưa đủ người tới mốc chốt, hệ thống tự hủy và hoàn tiền.";

            _ledger.Unhold(b.HostId, b.TotalAmount, "LFG_EXPIRED", b.Id, cancelAt);
            host.PaymentStatus = PaymentStatus.REFUNDED;
            b.Status = BookingStatus.CANCELLED;
            b.RefundedAmount = b.TotalAmount;
            b.SettledAt = cancelAt;
            slot.Status = CourtSlotStatus.Available;
            _context.BookingCancellations.Add(new BookingCancellation
            {
                Id = Guid.NewGuid(), BookingId = b.Id, CancelledBy = SystemAccount.Id, RefundAmount = b.TotalAmount, PenaltyAmount = 0,
                Reason = "Kèo không đủ người, hệ thống tự hủy đơn sân và hoàn tiền", CreatedAt = cancelAt
            });
            Count("LfgCards (đã hủy)");
        }

        /// <summary>Mọi người trong trận chấm điểm Fair Play cho nhau (đa số 4-5 sao)</summary>
        private void SeedFairPlay(Guid contextId, List<Guid> members, DateTimeOffset after)
        {
            foreach (var reviewer in members)
            {
                foreach (var reviewee in members.Where(m => m != reviewer).OrderBy(_ => _rnd.Next()).Take(2))
                {
                    if (_rnd.NextDouble() < 0.4) continue;
                    int score = _rnd.NextDouble() < 0.8 ? 5 : _rnd.NextDouble() < 0.8 ? 4 : 3;
                    _context.FairPlayRatings.Add(new FairPlayRating
                    {
                        Id = Guid.NewGuid(), ReviewerId = reviewer, RevieweeId = reviewee, ContextId = contextId, Score = score,
                        Comment = score == 5 ? Pick(new[] { "Chơi đẹp, vui vẻ", "Đúng giờ, thân thiện", "Rất fair play" }) : score == 4 ? "Ổn, hơi trễ giờ một chút" : "Hơi nóng tính",
                        CreatedAt = after.AddHours(1 + _rnd.Next(0, 20))
                    });
                    Count("FairPlayRatings");
                }
            }
            _context.FairPlayContextSettlements.Add(new FairPlayContextSettlement
            {
                Id = Guid.NewGuid(), ContextId = contextId, ContextType = "LFG", ReminderSentAt = after.AddMinutes(30),
                NoShowProcessedAt = after.AddHours(1), RatingsSettledAt = after.AddHours(24)
            });
        }
    }
}
