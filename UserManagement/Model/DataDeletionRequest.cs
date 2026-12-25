using Microsoft.EntityFrameworkCore;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace UserManagement.Model
{
    /// <summary>
    /// Pedido de exclusão de dados (LGPD, ver docs/lgpd.md). Fluxo: o usuário logado pede, recebe um link
    /// de confirmação por email e, ao confirmar, os dados são apagados na hora. O token nunca é guardado
    /// em texto puro, só o SHA-256 dele.
    /// O registro NÃO tem chave estrangeira para User: precisa sobreviver à exclusão da conta, como prova de quem pediu.
    /// </summary>
    [Table("DataDeletionRequest")]
    [Index(nameof(ConfirmTokenHash), IsUnique = true)]
    [Index(nameof(UserId), IsUnique = false)]
    public class DataDeletionRequest
    {
        public int Id { get; set; }

        public required int UserId { get; set; }

        /// <summary>Email da conta no momento do pedido (a conta pode deixar de existir).</summary>
        [MaxLength(250)]
        public required string Email { get; set; }

        /// <summary>Sistemas separados por vírgula, ex: "bookshelf,financial". Ver <see cref="DataDeletionSystems"/>.</summary>
        [MaxLength(100)]
        public required string Systems { get; set; }

        public required bool DeleteAccount { get; set; }

        public required DateTime RequestedAt { get; set; }

        [MaxLength(64)]
        public required string ConfirmTokenHash { get; set; }

        public required DateTime ConfirmExpiresAt { get; set; }

        /// <summary>Pedido trocado por um mais novo antes de ser confirmado.</summary>
        public DateTime? CancelledAt { get; set; }

        /// <summary>Quando os dados foram apagados. Preenchido só depois que a exclusão terminou.</summary>
        public DateTime? ExecutedAt { get; set; }
    }

    public static class DataDeletionSystems
    {
        public const string Bookshelf = "bookshelf";
        public const string Financial = "financial";
        public const string Inventory = "inventory";

        /// <summary>Os que o usuário pode escolher na página de exclusão.</summary>
        public static readonly IReadOnlyList<string> All = [Bookshelf, Financial, Inventory];

        /// <summary>Não é uma opção da página, mas a conta não pode deixar o jogador sem dono.</summary>
        public const string Shards = "shards";

        /// <summary>Sem um destes registrado, a exclusão da conta é recusada, para não deixar dados para trás.</summary>
        public static readonly IReadOnlyList<string> RequiredForAccount = [.. All, Shards];
    }
}
