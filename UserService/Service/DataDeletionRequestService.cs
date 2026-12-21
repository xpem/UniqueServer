using BaseModels;
using Microsoft.Extensions.Logging;
using System.Security.Cryptography;
using UserManagementService.Model;
using UserManagementService.Model.Request.User;
using UserManagementService.Repo;

namespace UserManagementService.Service
{
    public record ResDataDeletionRequested(DateTime ConfirmationExpiresUtc);

    /// <summary>O que o link do email vai apagar, para a página de confirmação mostrar antes do clique.</summary>
    public record ResDataDeletionPreview(IReadOnlyList<string> Systems, bool DeleteAccount);

    public interface IDataDeletionRequestService
    {
        /// <summary>Registra o pedido do usuário logado e envia o link de confirmação por email.</summary>
        Task<BaseResp> RequestAsync(int uid, ReqDataDeletion req);

        /// <summary>Mostra o que o link apagaria, sem apagar nada. Falha se o link for inválido ou já cancelado.</summary>
        Task<BaseResp> PreviewAsync(string token);

        /// <summary>Confirma o pedido pelo link do email e apaga os dados na hora.</summary>
        Task<BaseResp> ConfirmAsync(string token);
    }

    public class DataDeletionRequestService(IDataDeletionRequestRepo repo, IUserRepo userRepo,
        IDataDeletionEmailService emailService, IUserDataRemover userDataRemover, TimeProvider timeProvider,
        ILogger<DataDeletionRequestService> logger) : IDataDeletionRequestService
    {
        /// <summary>Por quanto tempo o link de confirmação vale.</summary>
        public static readonly TimeSpan ConfirmLifetime = TimeSpan.FromHours(48);

        const string InvalidLink = "Link inválido ou expirado";

        DateTime UtcNow => timeProvider.GetUtcNow().UtcDateTime;

        static string NewToken() => Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));

        static string Hash(string token) => UserSessionService.HashToken(token);

        public async Task<BaseResp> RequestAsync(int uid, ReqDataDeletion req)
        {
            string? validateError = req.Validate();
            if (!string.IsNullOrEmpty(validateError)) return new BaseResp(ErrorCode.InvalidObject, validateError);

            string[] systems = req.DeleteAccount
                ? [.. DataDeletionSystems.All]
                : [.. req.Systems.Select(s => s.Trim().ToLowerInvariant()).Distinct()];

            if (systems.Length == 0 || systems.Any(s => !DataDeletionSystems.All.Contains(s)))
                return new BaseResp(ErrorCode.InvalidObject, "Invalid systems");

            User? user = await userRepo.GetByIdAsync(uid);
            if (user is null) return new BaseResp(ErrorCode.InvalidId, "User not found");

            DateTime now = UtcNow;
            DateTime expiresAt = now.Add(ConfirmLifetime);
            string token = NewToken();

            // um pedido novo substitui os que ainda esperavam confirmação
            await repo.CancelPendingAsync(uid, now);

            DataDeletionRequest request = new()
            {
                UserId = uid,
                Email = user.Email,
                Systems = string.Join(',', systems),
                DeleteAccount = req.DeleteAccount,
                RequestedAt = now,
                ConfirmTokenHash = Hash(token),
                ConfirmExpiresAt = expiresAt,
            };
            await repo.CreateAsync(request);

            try
            {
                await emailService.SendConfirmationAsync(user.Email, token, expiresAt);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "DataDeletion: confirmation email failed for uid {Uid}", uid);
                await repo.TryCancelAsync(request.Id, now);
                return new BaseResp(ErrorCode.SendEmailError, "Ocorreu um erro tentando enviar o email!");
            }

            return new BaseResp(new ResDataDeletionRequested(expiresAt));
        }

        public async Task<BaseResp> PreviewAsync(string token)
        {
            DataDeletionRequest? request = await repo.GetByConfirmTokenHashAsync(Hash(token));

            if (request is null || request.CancelledAt is not null || request.ExecutedAt is null && request.ConfirmExpiresAt < UtcNow)
                return new BaseResp(ErrorCode.InvalidObject, InvalidLink);

            return new BaseResp(new ResDataDeletionPreview(request.Systems.Split(','), request.DeleteAccount));
        }

        public async Task<BaseResp> ConfirmAsync(string token)
        {
            DataDeletionRequest? request = await repo.GetByConfirmTokenHashAsync(Hash(token));

            if (request is null || request.CancelledAt is not null) return new BaseResp(ErrorCode.InvalidObject, InvalidLink);

            // quem clica de novo depois de terminar vê o mesmo resultado
            if (request.ExecutedAt is not null) return new BaseResp("Deleted.");

            if (request.ConfirmExpiresAt < UtcNow) return new BaseResp(ErrorCode.InvalidObject, InvalidLink);

            try
            {
                if (request.DeleteAccount)
                {
                    await userDataRemover.DeleteAccountAsync(request.UserId);
                }
                else
                {
                    foreach (string system in request.Systems.Split(','))
                        await userDataRemover.DeleteSystemAsync(request.UserId, system);
                }
            }
            catch (Exception ex)
            {
                // o pedido continua pendente: o mesmo link pode ser usado de novo, e apagar duas vezes não causa mal
                logger.LogError(ex, "DataDeletion: failed to delete data of uid {Uid}", request.UserId);
                return new BaseResp(ErrorCode.ErrorDeletingObject, "Não foi possível excluir agora. Tente de novo pelo mesmo link.");
            }

            await repo.TryMarkExecutedAsync(request.Id, UtcNow);

            return new BaseResp("Deleted.");
        }
    }
}
