using BaseModels;
using Microsoft.Extensions.Logging;
using System.Security.Cryptography;
using System.Text;
using UserManagementService.Model;
using UserManagementService.Model.Request.User;
using UserManagementService.Repo;

namespace UserManagementService.Service
{
    public record ResTestUser(int Id, string Name, string Email, DateTime CreatedAt);

    /// <summary>Status: "deleted", "notFound" ou "failed".</summary>
    public record ResTestUserDeletion(string Email, string Status);

    /// <summary>
    /// Limpeza de contas de teste, feita por quem administra o servidor: não pede senha nem email de confirmação,
    /// por isso a rota que usa este serviço exige a chave de administração.
    /// </summary>
    public interface ITestUserCleanupService
    {
        /// <summary>Lista as contas cujo email contém o trecho. Não apaga nada.</summary>
        Task<BaseResp> SearchAsync(string? emailPart);

        /// <summary>Apaga as contas dos emails informados e os dados delas em todos os sistemas.</summary>
        Task<BaseResp> DeleteAsync(ReqTestUsersDeletion req);
    }

    public class TestUserCleanupService(IUserRepo userRepo, IUserDataRemover userDataRemover,
        ILogger<TestUserCleanupService> logger) : ITestUserCleanupService
    {
        public const int MinSearchLength = 3;
        public const int MaxEmailsPerRequest = 50;
        public const int MinKeyLength = 32;

        /// <summary>A rota só existe quando há uma chave longa o bastante configurada.</summary>
        public static bool IsEnabled(string? configuredKey) => configuredKey?.Length >= MinKeyLength;

        public static bool KeyMatches(string? configuredKey, string? providedKey)
            => IsEnabled(configuredKey) && providedKey is not null
               && CryptographicOperations.FixedTimeEquals(
                   SHA256.HashData(Encoding.UTF8.GetBytes(configuredKey!)),
                   SHA256.HashData(Encoding.UTF8.GetBytes(providedKey)));

        public async Task<BaseResp> SearchAsync(string? emailPart)
        {
            string part = emailPart?.Trim() ?? string.Empty;

            // um trecho curto demais (ou vazio) listaria quase todos os usuários
            if (part.Length < MinSearchLength)
                return new BaseResp(ErrorCode.InvalidObject, $"Informe ao menos {MinSearchLength} caracteres do email");

            List<User> users = await userRepo.SearchByEmailAsync(part);

            return new BaseResp(users.Select(u => new ResTestUser(u.Id, u.Name, u.Email, u.CreatedAt)).ToList());
        }

        public async Task<BaseResp> DeleteAsync(ReqTestUsersDeletion req)
        {
            string? validateError = req.Validate();
            if (!string.IsNullOrEmpty(validateError)) return new BaseResp(ErrorCode.InvalidObject, validateError);

            string[] emails = [.. req.Emails.Where(e => !string.IsNullOrWhiteSpace(e)).Select(e => e.Trim()).Distinct()];

            if (emails.Length is 0 or > MaxEmailsPerRequest)
                return new BaseResp(ErrorCode.InvalidObject, $"Informe de 1 a {MaxEmailsPerRequest} emails");

            List<ResTestUserDeletion> results = [];

            foreach (string email in emails)
            {
                User? user = await userRepo.GetByEmailAsync(email);

                if (user is null)
                {
                    results.Add(new(email, "notFound"));
                    continue;
                }

                try
                {
                    await userDataRemover.DeleteAccountAsync(user.Id);
                    logger.LogInformation("TestUserCleanup: deleted uid {Uid}", user.Id);
                    results.Add(new(email, "deleted"));
                }
                catch (Exception ex)
                {
                    // a conta é a última a ser apagada: o mesmo email pode ser enviado de novo
                    logger.LogError(ex, "TestUserCleanup: failed to delete uid {Uid}", user.Id);
                    results.Add(new(email, "failed"));
                }
            }

            return new BaseResp(results);
        }
    }
}
