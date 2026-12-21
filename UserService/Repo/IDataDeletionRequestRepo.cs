using UserManagementService.Model;

namespace UserManagementService.Repo
{
    public interface IDataDeletionRequestRepo
    {
        Task CreateAsync(DataDeletionRequest request);

        Task<DataDeletionRequest?> GetByConfirmTokenHashAsync(string hash);

        /// <summary>Cancela os pedidos do usuário que ainda não foram executados nem cancelados.</summary>
        Task CancelPendingAsync(int userId, DateTime cancelledAt);

        /// <summary>Cancela um pedido que ainda não foi executado. Retorna false se já estava cancelado ou executado.</summary>
        Task<bool> TryCancelAsync(int id, DateTime cancelledAt);

        /// <summary>Marca o pedido como executado. Retorna false se já estava executado ou cancelado.</summary>
        Task<bool> TryMarkExecutedAsync(int id, DateTime executedAt);
    }
}
