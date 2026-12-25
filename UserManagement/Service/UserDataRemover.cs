using BaseModels;
using UserManagement.Model;
using UserManagement.Repo;

namespace UserManagement.Service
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
        IEnumerable<IUserDataEraser> erasers) : IUserDataRemover
    {
        private readonly List<IUserDataEraser> _erasers = [.. erasers];

        public async Task DeleteSystemAsync(int uid, string system)
        {
            if (!DataDeletionSystems.All.Contains(system))
                throw new ArgumentException($"Unknown system: {system}", nameof(system));

            EnsureRegistered([system]);

            foreach (IUserDataEraser eraser in _erasers.Where(e => e.System == system))
                await eraser.DeleteAllAsync(uid);
        }

        public async Task DeleteAccountAsync(int uid)
        {
            // antes de apagar qualquer coisa: um módulo sem registro deixaria os dados dele para trás em silêncio
            EnsureRegistered(DataDeletionSystems.RequiredForAccount);

            foreach (IUserDataEraser eraser in _erasers)
                await eraser.DeleteAllAsync(uid);

            // por último: se algo acima falhar, a conta continua existindo e o pedido pode ser repetido
            await userHistoricRepo.DeleteAllAsync(uid);
            await userRepo.DeleteAsync(uid);
        }

        private void EnsureRegistered(IEnumerable<string> systems)
        {
            string[] missing = [.. systems.Where(s => !_erasers.Any(e => e.System == s))];
            if (missing.Length > 0)
                throw new InvalidOperationException($"No {nameof(IUserDataEraser)} registered for: {string.Join(", ", missing)}");
        }
    }
}
