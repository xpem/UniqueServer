using UserManagementService.Model;

namespace UserManagementService.Repo
{
    public interface IUserSessionRepo
    {
        Task CreateAsync(UserSession userSession);

        /// <summary>
        /// Busca a sessão cujo hash atual OU hash anterior seja <paramref name="refreshTokenHash"/>.
        /// </summary>
        Task<UserSession?> GetByAnyHashAsync(string refreshTokenHash);

        /// <summary>
        /// Rotaciona o token da sessão de forma atômica: só grava se o hash atual ainda for
        /// <paramref name="expectedCurrentHash"/> (outro refresh concorrente não é sobrescrito).
        /// Retorna false se a sessão mudou nesse meio tempo.
        /// </summary>
        Task<bool> TryRotateAsync(int sessionId, string expectedCurrentHash, string newHash, DateTime newExpiresAt,
            string? previousHash, DateTime? previousValidUntil, DateTime lastUsedAt);

        /// <summary>Revoga todas as sessões ativas do usuário. Retorna quantas foram revogadas.</summary>
        Task<int> RevokeAllAsync(int userId, DateTime revokedAt);

        /// <summary>Apaga as sessões vencidas ou revogadas do usuário.</summary>
        Task<int> DeleteStaleAsync(int userId, DateTime now);
    }
}
