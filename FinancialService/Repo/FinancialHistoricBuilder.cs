using FinancialService.Model.DTO;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace FinancialService.Repo
{
    /// <summary>Builds the historic row of a tracked change, or null when nothing relevant changed.</summary>
    internal static class FinancialHistoricBuilder
    {
        private static readonly JsonSerializerOptions _jsonOptions = new() { Converters = { new JsonStringEnumConverter() } };

        // Still saved in Before/After, but a change only in these is not a user action:
        // the app touches accounts whenever their calculated balance changes.
        private static readonly HashSet<string> _notRelevant =
            [nameof(AccountDTO.UpdatedAt), nameof(AccountDTO.CreatedAt), nameof(AccountDTO.CurrentBalance)];

        public static bool IsTracked(EntityEntry entry) =>
            entry.Entity is TransactionDTO or AccountDTO or RecurringRuleDTO or TransactionCategoryDTO
            && entry.State is EntityState.Added or EntityState.Modified or EntityState.Deleted;

        /// <param name="stored">
        /// The values currently in the database. They cannot come from entry.OriginalValues: the repositories
        /// save detached entities, so EF only knows the new values. Null for creations.
        /// </param>
        public static FinancialHistoricDTO? Build(EntityEntry entry, PropertyValues? stored)
        {
            bool isNew = entry.State == EntityState.Added;

            // Row removed by someone else: let EF raise its own concurrency error.
            if (!isNew && stored is null) return null;

            Dictionary<string, object?>? before = isNew ? null : ToValues(stored!);
            Dictionary<string, object?>? after = entry.State == EntityState.Deleted ? null : ToValues(entry.CurrentValues);

            if (before is not null && after is not null
                && after.All(a => _notRelevant.Contains(a.Key) || Equals(a.Value, before[a.Key])))
                return null;

            // The database generates the id: before that EF only has a temporary one.
            if (isNew) after!.Remove(nameof(TransactionDTO.Id));

            (FinancialHistoricEntity type, int id, Guid? guid, int? userId) = entry.Entity switch
            {
                TransactionDTO t => (FinancialHistoricEntity.Transaction, t.Id, t.TransactionId, t.UserId),
                AccountDTO a => (FinancialHistoricEntity.Account, a.Id, a.AccountId, a.UserId),
                RecurringRuleDTO r => (FinancialHistoricEntity.RecurringRule, r.Id, r.RecurringRuleId, r.UserId),
                TransactionCategoryDTO c => (FinancialHistoricEntity.TransactionCategory, c.Id, c.CategoryId, c.UserId),
                _ => throw new InvalidOperationException($"{entry.Entity.GetType().Name} has no historic."),
            };

            return new FinancialHistoricDTO
            {
                CreatedAt = DateTime.UtcNow,
                UserId = userId,
                EntityType = type,
                EntityId = isNew ? null : id,
                EntityGuid = guid,
                Action = GetAction(before, after),
                Before = ToJson(before),
                After = ToJson(after),
            };
        }

        private static FinancialHistoricAction GetAction(Dictionary<string, object?>? before, Dictionary<string, object?>? after)
        {
            if (before is null) return FinancialHistoricAction.Created;
            if (after is null) return FinancialHistoricAction.Deleted;

            // Records are soft-deleted: Inactive is what the user sees as deleting.
            return ((bool)before[nameof(TransactionDTO.Inactive)]!, (bool)after[nameof(TransactionDTO.Inactive)]!) switch
            {
                (false, true) => FinancialHistoricAction.Deleted,
                (true, false) => FinancialHistoricAction.Restored,
                _ => FinancialHistoricAction.Updated,
            };
        }

        private static Dictionary<string, object?> ToValues(PropertyValues values) =>
            values.Properties.ToDictionary(p => p.Name, p => Normalize(values[p]));

        // PostgreSQL keeps microseconds and .NET has 100 ns ticks: without this, saving the same date again looks like a change.
        private static object? Normalize(object? value) =>
            value is DateTime date ? new DateTime(date.Ticks - date.Ticks % TimeSpan.TicksPerMicrosecond, date.Kind) : value;

        private static string? ToJson(Dictionary<string, object?>? values) =>
            values is null ? null : JsonSerializer.Serialize(values, _jsonOptions);
    }
}
