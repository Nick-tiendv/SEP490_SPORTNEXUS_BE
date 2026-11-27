using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Facilities;
using System;
using System.Collections.Generic;
using System.Data.Common;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Repositories.Interceptors
{
    /// <summary>Nhận danh sách ca sân vừa đổi (đã lưu / đã commit) để báo realtime cho người đang xem lịch sân</summary>
    public interface ICourtSlotChangeSink
    {
        void Publish(IReadOnlyCollection<CourtSlotChange> changes);
    }

    public readonly record struct CourtSlotChange(Guid CourtId, DateTimeOffset StartTime);

    /// <summary>
    /// Gom các ca sân được thêm / xóa / đổi trạng thái / đổi giờ trong mỗi lần SaveChanges. Không có transaction thì báo ngay sau khi lưu;
    /// đang trong transaction thì chờ commit (rollback thì bỏ) để người xem không tải lại thấy dữ liệu cũ.
    /// Không bắt được thay đổi bằng câu SQL thô (ExecuteSql / ExecuteUpdate)
    /// </summary>
    public sealed class CourtSlotChangeTracker
    {
        private static readonly HashSet<string> WatchedProps = new() { nameof(CourtSlot.Status), nameof(CourtSlot.IsDeleted), nameof(CourtSlot.StartTime), nameof(CourtSlot.EndTime), nameof(CourtSlot.Price) };
        private readonly ICourtSlotChangeSink _sink;
        private readonly ConditionalWeakTable<DbContext, List<CourtSlotChange>> _pending = new();

        public CourtSlotChangeTracker(ICourtSlotChangeSink sink) { _sink = sink; }

        public SaveInterceptor Save => new(this);
        public TransactionInterceptor Transaction => new(this);

        private void Collect(DbContext? context)
        {
            if (context == null) return;
            var changes = context.ChangeTracker.Entries<CourtSlot>()
                .Where(e => e.State is EntityState.Added or EntityState.Deleted
                    || (e.State == EntityState.Modified && e.Properties.Any(p => p.IsModified && WatchedProps.Contains(p.Metadata.Name))))
                .Select(e => new CourtSlotChange(e.Entity.CourtId, e.Entity.StartTime))
                .ToList();
            if (changes.Count == 0) return;
            lock (_pending) _pending.GetOrCreateValue(context).AddRange(changes);
        }

        private void Flush(DbContext? context, bool publish)
        {
            if (context == null) return;
            List<CourtSlotChange>? list;
            lock (_pending)
            {
                if (!_pending.TryGetValue(context, out list) || list.Count == 0) return;
                _pending.Remove(context);
            }
            if (publish) _sink.Publish(list.Distinct().ToList());
        }

        public sealed class SaveInterceptor : SaveChangesInterceptor
        {
            private readonly CourtSlotChangeTracker _t;
            public SaveInterceptor(CourtSlotChangeTracker t) { _t = t; }

            public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
            { _t.Collect(eventData.Context); return result; }

            public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
            { _t.Collect(eventData.Context); return ValueTask.FromResult(result); }

            public override int SavedChanges(SaveChangesCompletedEventData eventData, int result)
            { AfterSave(eventData.Context); return result; }

            public override ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData eventData, int result, CancellationToken cancellationToken = default)
            { AfterSave(eventData.Context); return ValueTask.FromResult(result); }

            public override void SaveChangesFailed(DbContextErrorEventData eventData)
            { if (eventData.Context?.Database.CurrentTransaction == null) _t.Flush(eventData.Context, publish: false); }

            public override Task SaveChangesFailedAsync(DbContextErrorEventData eventData, CancellationToken cancellationToken = default)
            { SaveChangesFailed(eventData); return Task.CompletedTask; }

            private void AfterSave(DbContext? context)
            {
                if (context != null && context.Database.CurrentTransaction == null) _t.Flush(context, publish: true);
            }
        }

        public sealed class TransactionInterceptor : DbTransactionInterceptor
        {
            private readonly CourtSlotChangeTracker _t;
            public TransactionInterceptor(CourtSlotChangeTracker t) { _t = t; }

            // Transaction trước bị dispose mà không commit / rollback tường minh: bỏ phần còn treo
            public override DbTransaction TransactionStarted(DbConnection connection, TransactionEndEventData eventData, DbTransaction result)
            { _t.Flush(eventData.Context, publish: false); return result; }

            public override ValueTask<DbTransaction> TransactionStartedAsync(DbConnection connection, TransactionEndEventData eventData, DbTransaction result, CancellationToken cancellationToken = default)
            { _t.Flush(eventData.Context, publish: false); return ValueTask.FromResult(result); }

            public override void TransactionCommitted(DbTransaction transaction, TransactionEndEventData eventData) => _t.Flush(eventData.Context, publish: true);

            public override Task TransactionCommittedAsync(DbTransaction transaction, TransactionEndEventData eventData, CancellationToken cancellationToken = default)
            { _t.Flush(eventData.Context, publish: true); return Task.CompletedTask; }

            public override void TransactionRolledBack(DbTransaction transaction, TransactionEndEventData eventData) => _t.Flush(eventData.Context, publish: false);

            public override Task TransactionRolledBackAsync(DbTransaction transaction, TransactionEndEventData eventData, CancellationToken cancellationToken = default)
            { _t.Flush(eventData.Context, publish: false); return Task.CompletedTask; }
        }
    }
}
