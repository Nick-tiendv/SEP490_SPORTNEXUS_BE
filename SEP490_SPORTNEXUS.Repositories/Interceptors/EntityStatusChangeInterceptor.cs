using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using System;
using System.Collections.Generic;
using System.Data.Common;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Repositories.Interceptors
{
    /// <summary>Nhận danh sách bản ghi vừa đổi trạng thái (đã lưu / đã commit) để báo realtime cho người đang xem</summary>
    public interface IEntityStatusChangeSink
    {
        void Publish(IReadOnlyCollection<EntityStatusChange> changes);
    }

    /// <summary>Type: tên entity (Booking, LfgCard, Tournament, ProductOrder...). Status: trạng thái mới (null nếu bản ghi cha chỉ có bản ghi con đổi)</summary>
    public readonly record struct EntityStatusChange(string Type, Guid Id, string? Status);

    /// <summary>
    /// Gom mọi bản ghi có cột Status / PaymentStatus được thêm / đổi / xóa trong mỗi lần SaveChanges, kèm bản ghi cha
    /// (BookingId, LfgCardId, TournamentId) để trang chi tiết cha cũng tải lại khi người góp tiền / người tham gia đổi trạng thái.
    /// Không transaction thì báo ngay sau khi lưu; trong transaction thì chờ commit (rollback thì bỏ).
    /// Câu SQL thô (ExecuteUpdate) không đi qua đây: nơi đó gọi Publish trực tiếp
    /// </summary>
    public sealed class EntityStatusChangeTracker
    {
        private static readonly HashSet<string> StatusProps = new() { "Status", "PaymentStatus" };
        private static readonly (string Fk, string Type)[] Parents = { ("BookingId", "Booking"), ("LfgCardId", "LfgCard"), ("TournamentId", "Tournament") };

        private readonly IEntityStatusChangeSink _sink;
        private readonly ConditionalWeakTable<DbContext, List<EntityStatusChange>> _pending = new();

        public EntityStatusChangeTracker(IEntityStatusChangeSink sink) { _sink = sink; }

        public SaveInterceptor Save => new(this);
        public TransactionInterceptor Transaction => new(this);

        /// <summary>Báo ngay (dùng sau ExecuteUpdate, vốn không qua ChangeTracker)</summary>
        public void Publish(params EntityStatusChange[] changes) { if (changes.Length > 0) _sink.Publish(changes); }

        private void Collect(DbContext? context)
        {
            if (context == null) return;
            var changes = new List<EntityStatusChange>();
            foreach (var e in context.ChangeTracker.Entries())
            {
                var statusProps = e.Properties.Where(p => StatusProps.Contains(p.Metadata.Name)).ToList();
                if (statusProps.Count == 0) continue;
                bool changed = e.State is EntityState.Added or EntityState.Deleted
                    || (e.State == EntityState.Modified && (statusProps.Any(p => p.IsModified) || e.Properties.Any(p => p.IsModified && p.Metadata.Name == "IsDeleted")));
                if (!changed || e.Metadata.FindProperty("Id") == null || e.Property("Id").CurrentValue is not Guid id) continue;

                var status = (statusProps.FirstOrDefault(p => p.Metadata.Name == "Status") ?? statusProps[0]).CurrentValue?.ToString();
                changes.Add(new EntityStatusChange(e.Metadata.ClrType.Name, id, status));
                foreach (var (fk, type) in Parents)
                    if (e.Metadata.FindProperty(fk) != null && e.Property(fk).CurrentValue is Guid parentId && parentId != Guid.Empty)
                        changes.Add(new EntityStatusChange(type, parentId, null));
            }
            if (changes.Count == 0) return;
            lock (_pending) _pending.GetOrCreateValue(context).AddRange(changes);
        }

        private void Flush(DbContext? context, bool publish)
        {
            if (context == null) return;
            List<EntityStatusChange>? list;
            lock (_pending)
            {
                if (!_pending.TryGetValue(context, out list) || list.Count == 0) return;
                _pending.Remove(context);
            }
            if (!publish) return;
            // Cùng 1 bản ghi: giữ trạng thái cuối cùng; bản ghi cha (Status null) bỏ nếu chính nó cũng có trong danh sách
            var merged = list.GroupBy(c => (c.Type, c.Id))
                .Select(g => g.Any(c => c.Status != null) ? g.Last(c => c.Status != null) : g.First())
                .ToList();
            _sink.Publish(merged);
        }

        public sealed class SaveInterceptor : SaveChangesInterceptor
        {
            private readonly EntityStatusChangeTracker _t;
            public SaveInterceptor(EntityStatusChangeTracker t) { _t = t; }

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
            private readonly EntityStatusChangeTracker _t;
            public TransactionInterceptor(EntityStatusChangeTracker t) { _t = t; }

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
