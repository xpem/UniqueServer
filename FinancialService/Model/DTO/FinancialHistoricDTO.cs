using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace FinancialService.Model.DTO
{
    /// <summary>
    /// Append-only record of what changed in the financial data. Written by FinancialDbctx in the same
    /// operation that saves the record; rows are never edited.
    /// </summary>
    [Table("FinancialHistoric")]
    public class FinancialHistoricDTO
    {
        public long Id { get; set; }

        public required DateTime CreatedAt { get; set; }

        /// <summary>Owner of the record. Null only for system default categories.</summary>
        public int? UserId { get; set; }

        public required FinancialHistoricEntity EntityType { get; set; }

        /// <summary>Server id. Null for creations, when the database has not generated it yet: use EntityGuid.</summary>
        public int? EntityId { get; set; }

        /// <summary>Cross-device identifier. Null only for legacy records that never received one.</summary>
        public Guid? EntityGuid { get; set; }

        public required FinancialHistoricAction Action { get; set; }

        /// <summary>All the columns before the change, as JSON. Null for creations.</summary>
        [Column(TypeName = "jsonb")]
        public string? Before { get; set; }

        /// <summary>All the columns after the change, as JSON. Null when the row was physically removed.</summary>
        [Column(TypeName = "jsonb")]
        public string? After { get; set; }
    }

    // Values are stored in the database: do not renumber.
    public enum FinancialHistoricEntity
    {
        Transaction = 1,
        Account = 2,
        RecurringRule = 3,
        TransactionCategory = 4,
    }

    public enum FinancialHistoricAction
    {
        Created = 1,
        Updated = 2,
        Deleted = 3,
        Restored = 4,
    }
}
