using FinancialService.Model.DTO;
using FinancialService.Model.Req;
using FinancialService.Model.Res;
using FinancialService.Repo;

namespace FinancialService.Service
{
    public interface ITransactionService
    {
        Task<TransactionDTO> AddAsync(TransactionReq req, int uid);
        Task UpdateAsync(int id, TransactionReq req, int uid);
        Task<List<TransactionRes>> GetByUpdatedAtAsync(int uid, DateTime updatedAt, int page);
    }

    public class TransactionService(ITransactionRepo transactionRepo, IAccountRepo accountRepo,
        ITransactionCategoryRepo transactionCategoryRepo) : ITransactionService
    {
        public async Task<TransactionDTO> AddAsync(TransactionReq req, int uid)
        {
            string? validateError = req.Validate();

            if (validateError != null)
                throw new ArgumentException(validateError);

            await ValidateAccountsAsync(req, uid);

            // ═══════════════════════════════════════════════════════════════════════
            // UPSERT BY TransactionId: If provided, use Guid-based deduplication
            // ═══════════════════════════════════════════════════════════════════════
            if (req.TransactionId != null && req.TransactionId != Guid.Empty)
            {
                var existing = await transactionRepo.FindByTransactionIdAsync(req.TransactionId.Value, uid);

                if (existing != null)
                {
                    await ValidateCategoryAsync(req.CategoryId, existing.CategoryId, uid);

                    // Update mutable fields on the existing record
                    existing.UpdatedAt = DateTime.UtcNow;
                    existing.Inactive = req.Inactive;
                    existing.Description = req.Description;
                    existing.Date = DateTime.SpecifyKind(req.Date, DateTimeKind.Utc);
                    existing.Amount = req.Amount;
                    existing.Repetition = req.Repetition;
                    existing.TotalInstallments = req.TotalInstallments;
                    existing.InstallmentId = req.InstallmentId;
                    existing.Installment = req.Installment;
                    existing.CategoryId = req.CategoryId;
                    existing.Type = req.Type;
                    existing.Note = req.Note;
                    existing.AccountId = req.AccountId;
                    existing.DestinationAccountId = req.DestinationAccountId;
                    existing.RecurringRuleId = req.RecurringRuleId;
                    existing.IsCustomized = req.IsCustomized;

                    await transactionRepo.UpdateAsync(existing);
                    return existing;
                }

                await ValidateCategoryAsync(req.CategoryId, storedCategoryId: null, uid);

                // Not found — insert with the provided TransactionId
                TransactionDTO newTransaction = new()
                {
                    CreatedAt = DateTime.UtcNow,
                    UpdatedAt = DateTime.UtcNow,
                    Inactive = req.Inactive,
                    Description = req.Description,
                    Date = DateTime.SpecifyKind(req.Date, DateTimeKind.Utc),
                    Amount = req.Amount,
                    Repetition = req.Repetition,
                    TotalInstallments = req.TotalInstallments,
                    InstallmentId = req.InstallmentId,
                    Installment = req.Installment,
                    CategoryId = req.CategoryId,
                    Type = req.Type,
                    Note = req.Note,
                    AccountId = req.AccountId,
                    DestinationAccountId = req.DestinationAccountId,
                    UserId = uid,
                    RecurringRuleId = req.RecurringRuleId,
                    IsCustomized = req.IsCustomized,
                    TransactionId = req.TransactionId.Value,
                };

                await transactionRepo.AddAsync(newTransaction);
                return newTransaction;
            }

            // ═══════════════════════════════════════════════════════════════════════
            // FALLBACK: TransactionId is null or Guid.Empty — use heuristic dedup
            // ═══════════════════════════════════════════════════════════════════════
            var existingTransaction = await transactionRepo.FindDuplicateAsync(uid, req);
            if (existingTransaction != null)
            {
                System.Diagnostics.Debug.WriteLine($"[TransactionService] Duplicate detected - returning existing transaction {existingTransaction.Id}");
                return existingTransaction;
            }

            await ValidateCategoryAsync(req.CategoryId, storedCategoryId: null, uid);

            TransactionDTO transactionDTO = new()
            {
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow,
                Inactive = req.Inactive,
                Description = req.Description,
                Date = DateTime.SpecifyKind(req.Date, DateTimeKind.Utc),
                Amount = req.Amount,
                Repetition = req.Repetition,
                TotalInstallments = req.TotalInstallments,
                InstallmentId = req.InstallmentId,
                Installment = req.Installment,
                CategoryId = req.CategoryId,
                Type = req.Type,
                Note = req.Note,
                AccountId = req.AccountId,
                DestinationAccountId = req.DestinationAccountId,
                UserId = uid,
                RecurringRuleId = req.RecurringRuleId,
                IsCustomized = req.IsCustomized,
                TransactionId = Guid.NewGuid(),
            };

            await transactionRepo.AddAsync(transactionDTO);

            return transactionDTO;
        }

        public async Task UpdateAsync(int id, TransactionReq req, int uid)
        {
            var transaction = await transactionRepo.GetByIdAsync(id, uid)
                ?? throw new KeyNotFoundException($"Transaction {id} not found.");

            await ValidateAccountsAsync(req, uid);
            await ValidateCategoryAsync(req.CategoryId, transaction.CategoryId, uid);

            transaction.UpdatedAt = DateTime.UtcNow;
            transaction.Description = req.Description;
            transaction.Date = DateTime.SpecifyKind(req.Date, DateTimeKind.Utc);
            transaction.Amount = req.Amount;
            transaction.Type = req.Type;
            transaction.CategoryId = req.CategoryId;
            transaction.Note = req.Note;
            transaction.Inactive = req.Inactive;
            transaction.AccountId = req.AccountId;
            transaction.DestinationAccountId = req.DestinationAccountId;
            transaction.RecurringRuleId = req.RecurringRuleId;
            transaction.IsCustomized = req.IsCustomized;

            await transactionRepo.UpdateAsync(transaction);
        }

        /// <summary>
        /// Accounts must always belong to the user. The transfer rules are skipped for deletions
        /// (Inactive), otherwise an invalid transfer saved in the past could never be removed.
        /// </summary>
        private async Task ValidateAccountsAsync(TransactionReq req, int uid)
        {
            if (req.Type == TransactionType.Transfer && !req.Inactive)
            {
                if (req.DestinationAccountId is null)
                    throw new ArgumentException("Transfer must have a destination account.");

                if (req.DestinationAccountId == req.AccountId)
                    throw new ArgumentException("Origin and destination accounts must be different.");

                // The amount leaves the origin account: a positive value would reverse the transfer.
                if (req.Amount >= 0)
                    throw new ArgumentException("Transfer amount must be negative.");
            }

            if (await accountRepo.GetByIdAsync(req.AccountId, uid) is null)
                throw new ArgumentException($"Account {req.AccountId} not found.");

            if (req.DestinationAccountId is int destinationId && await accountRepo.GetByIdAsync(destinationId, uid) is null)
                throw new ArgumentException($"Destination account {destinationId} not found.");
        }

        /// <summary>
        /// The category must belong to the user or to the system. The one already stored is always accepted,
        /// otherwise an old transaction could no longer be edited or deleted.
        /// </summary>
        private async Task ValidateCategoryAsync(int? categoryId, int? storedCategoryId, int uid)
        {
            if (categoryId is int id && id != storedCategoryId && !await transactionCategoryRepo.IsAvailableToUserAsync(id, uid))
                throw new ArgumentException($"Category {id} not found.");
        }

        public async Task<List<TransactionRes>> GetByUpdatedAtAsync(int uid, DateTime updatedAt, int page)
        {
            var transactions = await transactionRepo.GetByUpdatedAtAsync(uid, updatedAt, page, 100);

            return transactions.Select(t => new TransactionRes
            {
                Id = t.Id,
                CreatedAt = t.CreatedAt,
                UpdatedAt = t.UpdatedAt,
                Inactive = t.Inactive,
                Description = t.Description,
                Date = t.Date,
                Amount = t.Amount,
                Repetition = (int)t.Repetition,
                TotalInstallments = t.TotalInstallments,
                InstallmentId = t.InstallmentId,
                Installment = t.Installment,
                CategoryId = t.CategoryId,
                Type = (int)t.Type,
                Note = t.Note,
                AccountId = t.AccountId,
                DestinationAccountId = t.DestinationAccountId,
                TransactionId = t.TransactionId ?? Guid.Empty,
                RecurringRuleId = t.RecurringRuleId,
                IsCustomized = t.IsCustomized,
            }).ToList();
        }
    }
}
