using BookshelfServices;
using FinancialService.Repo;
using InventoryServices.Service;
using Shards.Repo;
using UserManagementService.Model;
using UserManagementService.Repo;

namespace UserManagementService.Service
{
    /// <summary>
    /// Apaga os dados de um usuário, por sistema ou junto com a conta. Não confere quem está pedindo:
    /// quem chama (senha no formulário antigo, link do email no pedido de exclusão) é que autoriza.
    /// </summary>
    public interface IUserDataRemover
    {
        /// <summary>Apaga os dados de um sistema (<see cref="DataDeletionSystems"/>) e mantém a conta.</summary>
        Task DeleteSystemAsync(int uid, string system);

        /// <summary>Apaga os dados de todos os sistemas, o Shards incluído, e por último a conta.</summary>
        Task DeleteAccountAsync(int uid);
    }

    public class UserDataRemover(IUserRepo userRepo, IUserHistoricRepo userHistoricRepo,
        IBookService bookService, IBookHistoricService bookHistoricService,
        IdentificationDataRemover identificationDataRemover, InventoryDataRemover inventoryDataRemover,
        IFinancialDataRepo financialDataRepo, IShardsDataRepo shardsDataRepo) : IUserDataRemover
    {
        public async Task DeleteSystemAsync(int uid, string system)
        {
            switch (system)
            {
                case DataDeletionSystems.Bookshelf:
                    await bookHistoricService.DeleteAllAsync(uid);
                    await bookService.DeleteAllAsync(uid);
                    break;
                case DataDeletionSystems.Financial:
                    await financialDataRepo.DeleteAllAsync(uid);
                    break;
                case DataDeletionSystems.Inventory:
                    await identificationDataRemover.DeleteAllAsync(uid);
                    await inventoryDataRemover.DeleteAllAsync(uid);
                    break;
                default:
                    throw new ArgumentException($"Unknown system: {system}", nameof(system));
            }
        }

        public async Task DeleteAccountAsync(int uid)
        {
            foreach (string system in DataDeletionSystems.All)
                await DeleteSystemAsync(uid, system);

            // o Shards não é uma opção da página de exclusão, mas a conta não pode deixar o jogador sem dono
            await shardsDataRepo.DeleteAllAsync(uid);

            // por último: se algo acima falhar, a conta continua existindo e o pedido pode ser repetido
            await userHistoricRepo.DeleteAllAsync(uid);
            await userRepo.DeleteAsync(uid);
        }
    }
}
