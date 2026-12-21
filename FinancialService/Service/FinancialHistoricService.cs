using FinancialService.Model.DTO;
using FinancialService.Model.Res;
using FinancialService.Repo;
using System.Globalization;
using System.Text.Json;

namespace FinancialService.Service
{
    public interface IFinancialHistoricService
    {
        /// <summary>Latest changes first. Without entityType and entityGuid, the changes of every record of the user.</summary>
        Task<FinancialHistoricPageRes> GetAsync(int uid, FinancialHistoricEntity? entityType, Guid? entityGuid, long? beforeId);
    }

    public class FinancialHistoricService(IFinancialHistoricRepo historicRepo) : IFinancialHistoricService
    {
        public const int PageSize = 50;

        // Only what the user knows about. Ids, sync dates and the calculated balance stay in the database.
        private static readonly Dictionary<FinancialHistoricEntity, string[]> _fields = new()
        {
            [FinancialHistoricEntity.Transaction] =
            [
                nameof(TransactionDTO.Description), nameof(TransactionDTO.Type), nameof(TransactionDTO.Amount), nameof(TransactionDTO.Date),
                nameof(TransactionDTO.AccountId), nameof(TransactionDTO.DestinationAccountId), nameof(TransactionDTO.CategoryId),
                nameof(TransactionDTO.Repetition), nameof(TransactionDTO.Installment), nameof(TransactionDTO.TotalInstallments), nameof(TransactionDTO.Note),
            ],
            [FinancialHistoricEntity.Account] =
                [nameof(AccountDTO.Name), nameof(AccountDTO.Type), nameof(AccountDTO.BankName), nameof(AccountDTO.IncludeInGeneralBalance)],
            [FinancialHistoricEntity.RecurringRule] =
            [
                nameof(RecurringRuleDTO.Description), nameof(RecurringRuleDTO.Type), nameof(RecurringRuleDTO.Amount), nameof(RecurringRuleDTO.StartDate),
                nameof(RecurringRuleDTO.EndDate), nameof(RecurringRuleDTO.AccountId), nameof(RecurringRuleDTO.CategoryId),
            ],
            [FinancialHistoricEntity.TransactionCategory] =
            [
                nameof(TransactionCategoryDTO.Name), nameof(TransactionCategoryDTO.Type), nameof(TransactionCategoryDTO.Color),
                nameof(TransactionCategoryDTO.ParentTransactionCategoryId),
            ],
        };

        public async Task<FinancialHistoricPageRes> GetAsync(int uid, FinancialHistoricEntity? entityType, Guid? entityGuid, long? beforeId)
        {
            List<FinancialHistoricDTO> rows = await historicRepo.GetAsync(uid, entityType, entityGuid, beforeId, PageSize);
            if (rows.Count == 0) return new FinancialHistoricPageRes { Items = [] };

            Names names = new(await historicRepo.GetAccountNamesAsync(uid), await historicRepo.GetCategoryNamesAsync(uid));

            return new FinancialHistoricPageRes
            {
                // An update without fields changed only internal data, which means nothing to the user.
                Items = [.. rows.Select(r => ToRes(r, names)).Where(r => r.Action != FinancialHistoricAction.Updated || r.Fields.Count > 0)],
                NextBeforeId = rows.Count == PageSize ? rows[^1].Id : null,
            };
        }

        private static FinancialHistoricRes ToRes(FinancialHistoricDTO row, Names names)
        {
            Dictionary<string, string?> before = Read(row.EntityType, row.Before, names);
            Dictionary<string, string?> after = Read(row.EntityType, row.After, names);
            Dictionary<string, string?> current = row.After is null ? before : after;

            return new FinancialHistoricRes
            {
                Id = row.Id,
                CreatedAt = row.CreatedAt,
                EntityType = row.EntityType,
                Action = row.Action,
                Title = current.GetValueOrDefault("Description") ?? current.GetValueOrDefault("Name"),
                Fields = row.Action == FinancialHistoricAction.Updated
                    ? [.. _fields[row.EntityType]
                        .Where(f => before.GetValueOrDefault(f) != after.GetValueOrDefault(f))
                        .Select(f => new FinancialHistoricFieldRes(f, before.GetValueOrDefault(f), after.GetValueOrDefault(f)))]
                    : [.. current.Where(v => v.Value is not null).Select(v => new FinancialHistoricFieldRes(v.Key, null, v.Value))],
            };
        }

        private static Dictionary<string, string?> Read(FinancialHistoricEntity type, string? json, Names names)
        {
            Dictionary<string, string?> values = [];
            if (json is null) return values;

            using JsonDocument document = JsonDocument.Parse(json);

            // Old rows may not have columns created later.
            foreach (string field in _fields[type])
                if (document.RootElement.TryGetProperty(field, out JsonElement value))
                    values[field] = Format(field, value, names);

            return values;
        }

        // The same value may have been saved in different ways (100 and 100.00, dates with and without time zone).
        private static string? Format(string field, JsonElement value, Names names)
        {
            if (value.ValueKind == JsonValueKind.Null) return null;

            return field switch
            {
                nameof(TransactionDTO.Amount) => value.GetDecimal().ToString("0.00", CultureInfo.InvariantCulture),
                nameof(TransactionDTO.Date) or nameof(RecurringRuleDTO.StartDate) or nameof(RecurringRuleDTO.EndDate) => value.GetString()![..10],
                nameof(TransactionDTO.AccountId) or nameof(TransactionDTO.DestinationAccountId) => Name(names.Accounts, value),
                nameof(TransactionDTO.CategoryId) or nameof(TransactionCategoryDTO.ParentTransactionCategoryId) => Name(names.Categories, value),
                _ when value.ValueKind == JsonValueKind.String => string.IsNullOrWhiteSpace(value.GetString()) ? null : value.GetString(),
                _ => value.GetRawText(),
            };
        }

        private static string Name(Dictionary<int, string> names, JsonElement id) =>
            names.TryGetValue(id.GetInt32(), out string? name) ? name : $"#{id.GetInt32()}";

        private sealed record Names(Dictionary<int, string> Accounts, Dictionary<int, string> Categories);
    }
}
