using Microsoft.EntityFrameworkCore;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Text.Json.Serialization;

namespace UserManagementService.Model
{
    /// <summary>
    /// Uma sessão de refresh token por login (dispositivo/app). Cada login cria uma sessão nova
    /// e o refresh rotaciona o token apenas da sessão a que ele pertence, então logins e refreshes
    /// em outros dispositivos/apps não se invalidam mutuamente.
    /// O token nunca é guardado em texto puro: só o SHA-256 (hex minúsculo) dele.
    /// </summary>
    [Table("UserSession")]
    [Index(nameof(RefreshTokenHash), IsUnique = true)]
    [Index(nameof(PreviousRefreshTokenHash), IsUnique = false)]
    [Index(nameof(UserId), IsUnique = false)]
    public class UserSession
    {
        public int Id { get; set; }

        public required int UserId { get; set; }

        [JsonIgnore]
        public User? User { get; set; }

        /// <summary>SHA-256 (hex minúsculo, 64 caracteres) do refresh token atual.</summary>
        [MaxLength(64)]
        public required string RefreshTokenHash { get; set; }

        public required DateTime ExpiresAt { get; set; }

        public required DateTime CreatedAt { get; set; }

        public required DateTime LastUsedAt { get; set; }

        public DateTime? RevokedAt { get; set; }

        /// <summary>Origem opcional do login (ex: "Source" enviado pelo app, "google").</summary>
        [MaxLength(100)]
        public string? ClientInfo { get; set; }

        /// <summary>
        /// Hash do token anterior à última rotação. Continua aceito até <see cref="PreviousValidUntil"/>
        /// para tolerar a perda da resposta do refresh (o cliente reenvia o token antigo).
        /// </summary>
        [MaxLength(64)]
        public string? PreviousRefreshTokenHash { get; set; }

        public DateTime? PreviousValidUntil { get; set; }
    }
}
