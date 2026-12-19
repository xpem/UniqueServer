using FinancialService.Model.DTO;
using FinancialService.Model.Req;
using FinancialService.Model.Res;
using FinancialService.Repo;

namespace FinancialService.Service
{
    public interface IRecurringRuleService
    {
        Task<RecurringRuleRes> AddOrUpdateAsync(RecurringRuleReq req, int uid);
        Task<List<RecurringRuleRes>> GetByUpdatedAtAsync(int uid, DateTime updatedAt, int page);
    }

    public class RecurringRuleService(IRecurringRuleRepo recurringRuleRepo, IAccountRepo accountRepo,
        ITransactionCategoryRepo transactionCategoryRepo) : IRecurringRuleService
    {
        public async Task<RecurringRuleRes> AddOrUpdateAsync(RecurringRuleReq req, int uid)
        {
            string? validationError = req.Validate();
            if (validationError != null)
                throw new ArgumentException(validationError);

            if (req.EndDate.HasValue && req.EndDate.Value < req.StartDate)
                throw new ArgumentException("End date must be on or after the start date.");

            // Check if the rule already exists by RecurringRuleId
            var existing = await recurringRuleRepo.GetByRecurringRuleIdAsync(req.RecurringRuleId, uid);

            // What the rule already used is always accepted, otherwise an old rule could not be edited or deleted.
            if (req.AccountId is int accountId && accountId != existing?.AccountId
                && await accountRepo.GetByIdAsync(accountId, uid) is null)
                throw new ArgumentException($"Account {accountId} not found.");

            if (req.CategoryId is int categoryId && categoryId != existing?.CategoryId
                && !await transactionCategoryRepo.IsAvailableToUserAsync(categoryId, uid))
                throw new ArgumentException($"Category {categoryId} not found.");

            if (existing != null)
            {
                // Update existing rule
                existing.Description = req.Description;
                existing.Amount = req.Amount;
                existing.Type = req.Type;
                existing.CategoryId = req.CategoryId;
                existing.AccountId = req.AccountId;
                existing.Frequency = req.Frequency;
                existing.StartDate = DateTime.SpecifyKind(req.StartDate, DateTimeKind.Utc);
                existing.EndDate = req.EndDate.HasValue ? DateTime.SpecifyKind(req.EndDate.Value, DateTimeKind.Utc) : null;
                existing.Inactive = req.Inactive;
                // Preserve CreatedAt from the existing record
                // Use UpdatedAt from the request to maintain sync consistency
                existing.UpdatedAt = req.UpdatedAt != default 
                    ? DateTime.SpecifyKind(req.UpdatedAt, DateTimeKind.Utc) 
                    : DateTime.UtcNow;

                await recurringRuleRepo.UpdateAsync(existing);
                return ToRes(existing);
            }
            else
            {
                // Create new rule
                RecurringRuleDTO dto = new()
                {
                    RecurringRuleId = req.RecurringRuleId,
                    Description = req.Description,
                    Amount = req.Amount,
                    Type = req.Type,
                    CategoryId = req.CategoryId,
                    AccountId = req.AccountId,
                    Frequency = req.Frequency,
                    StartDate = DateTime.SpecifyKind(req.StartDate, DateTimeKind.Utc),
                    EndDate = req.EndDate.HasValue ? DateTime.SpecifyKind(req.EndDate.Value, DateTimeKind.Utc) : null,
                    Inactive = req.Inactive,
                    CreatedAt = DateTime.UtcNow,
                    UpdatedAt = req.UpdatedAt != default 
                        ? DateTime.SpecifyKind(req.UpdatedAt, DateTimeKind.Utc) 
                        : DateTime.UtcNow,
                    UserId = uid,
                };

                await recurringRuleRepo.AddAsync(dto);
                return ToRes(dto);
            }
        }

        public async Task<List<RecurringRuleRes>> GetByUpdatedAtAsync(int uid, DateTime updatedAt, int page)
        {
            var rules = await recurringRuleRepo.GetByUpdatedAtAsync(uid, updatedAt, page, 100);
            return rules.Select(ToRes).ToList();
        }

        private static RecurringRuleRes ToRes(RecurringRuleDTO dto) => new()
        {
            Id = dto.Id,
            RecurringRuleId = dto.RecurringRuleId,
            Description = dto.Description,
            Amount = dto.Amount,
            Type = (int)dto.Type,
            CategoryId = dto.CategoryId,
            AccountId = dto.AccountId,
            Frequency = (int)dto.Frequency,
            StartDate = dto.StartDate,
            EndDate = dto.EndDate,
            Inactive = dto.Inactive,
            CreatedAt = dto.CreatedAt,
            UpdatedAt = dto.UpdatedAt,
        };
    }
}
