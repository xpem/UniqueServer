using System.Security.Cryptography;
using System.Text;
using UserManagementService.Model;
using UserManagementService.Repo;

namespace UserManagementService.Service
{
    public record UserSessionRotation(int UserId, string RefreshToken);

    public interface IUserSessionService
    {
        /// <summary>Cria uma sessão nova (sem tocar nas outras do usuário) e devolve o refresh token em texto puro.</summary>
        Task<string> CreateSessionAsync(int userId, string? clientInfo);

        /// <summary>
        /// Valida o refresh token e rotaciona o token APENAS da sessão a que ele pertence.
        /// Retorna null se o token for inválido, vencido ou revogado.
        /// </summary>
        Task<UserSessionRotation?> RotateAsync(string refreshToken);

        /// <summary>Revoga todas as sessões do usuário (ex: troca de senha).</summary>
        Task RevokeAllAsync(int userId);
    }

    public class UserSessionService(IUserSessionRepo userSessionRepo, TimeProvider timeProvider) : IUserSessionService
    {
        public static readonly TimeSpan SessionLifetime = TimeSpan.FromDays(90);

        /// <summary>Por quanto tempo o token anterior à rotação continua aceito (resposta do refresh perdida).</summary>
        public static readonly TimeSpan PreviousTokenGracePeriod = TimeSpan.FromMinutes(1);

        const int ClientInfoMaxLength = 100;
        const int MaxRotateAttempts = 3;

        public static string HashToken(string refreshToken)
            => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(refreshToken)));

        static string NewToken() => Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));

        DateTime UtcNow => timeProvider.GetUtcNow().UtcDateTime;

        public async Task<string> CreateSessionAsync(int userId, string? clientInfo)
        {
            DateTime now = UtcNow;

            await userSessionRepo.DeleteStaleAsync(userId, now);

            string refreshToken = NewToken();

            if (clientInfo is not null && clientInfo.Length > ClientInfoMaxLength)
                clientInfo = clientInfo[..ClientInfoMaxLength];

            await userSessionRepo.CreateAsync(new UserSession
            {
                UserId = userId,
                RefreshTokenHash = HashToken(refreshToken),
                ExpiresAt = now.Add(SessionLifetime),
                CreatedAt = now,
                LastUsedAt = now,
                ClientInfo = string.IsNullOrWhiteSpace(clientInfo) ? null : clientInfo,
            });

            return refreshToken;
        }

        public async Task<UserSessionRotation?> RotateAsync(string refreshToken)
        {
            if (string.IsNullOrEmpty(refreshToken)) return null;

            string presentedHash = HashToken(refreshToken);

            // Mais de uma tentativa só quando outro refresh da MESMA sessão gravou primeiro: na releitura,
            // o token apresentado passa a ser o "anterior" e é aceito se ainda estiver na janela de graça.
            for (int attempt = 0; attempt < MaxRotateAttempts; attempt++)
            {
                DateTime now = UtcNow;

                UserSession? session = await userSessionRepo.GetByAnyHashAsync(presentedHash);

                if (session is null || session.RevokedAt is not null || session.ExpiresAt <= now)
                    return null;

                bool isCurrent = session.RefreshTokenHash == presentedHash;

                if (!isCurrent && (session.PreviousValidUntil is null || session.PreviousValidUntil < now))
                    return null;

                string newToken = NewToken();

                // Token atual: ele vira o "anterior" com a janela de graça.
                // Token anterior (resposta perdida/retentativa): mantém o anterior e a janela originais,
                // sem estender a validade dele; o token emitido na rotação perdida é descartado.
                string? previousHash = isCurrent ? presentedHash : session.PreviousRefreshTokenHash;
                DateTime? previousValidUntil = isCurrent ? now.Add(PreviousTokenGracePeriod) : session.PreviousValidUntil;

                bool rotated = await userSessionRepo.TryRotateAsync(session.Id, session.RefreshTokenHash, HashToken(newToken),
                    now.Add(SessionLifetime), previousHash, previousValidUntil, now);

                if (rotated)
                {
                    await userSessionRepo.DeleteStaleAsync(session.UserId, now);
                    return new UserSessionRotation(session.UserId, newToken);
                }
            }

            return null;
        }

        public async Task RevokeAllAsync(int userId) => await userSessionRepo.RevokeAllAsync(userId, UtcNow);
    }
}
