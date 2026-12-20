using FinancialService.Model.DTO;

namespace FinancialService.Model.Res
{
    public record FinancialHistoricPageRes
    {
        public required List<FinancialHistoricRes> Items { get; init; }

        /// <summary>Send as beforeId to get the next page. Null when there is nothing older.</summary>
        public long? NextBeforeId { get; init; }
    }

    public record FinancialHistoricRes
    {
        public long Id { get; init; }

        /// <summary>When the server saved the change (UTC), which for offline changes is the time they were synced.</summary>
        public DateTime CreatedAt { get; init; }

        public FinancialHistoricEntity EntityType { get; init; }

        public FinancialHistoricAction Action { get; init; }

        /// <summary>Name or description of the record.</summary>
        public string? Title { get; init; }

        /// <summary>
        /// Updates have only what changed. The other actions have the values of the record, all of them in After.
        /// </summary>
        public required List<FinancialHistoricFieldRes> Fields { get; init; }
    }

    /// <summary>
    /// Values are culture independent: yyyy-MM-dd, 0.00, true/false, enum names. Accounts and categories come as names.
    /// </summary>
    public record FinancialHistoricFieldRes(string Field, string? Before, string? After);
}
