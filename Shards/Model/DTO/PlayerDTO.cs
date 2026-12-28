using System.ComponentModel.DataAnnotations.Schema;

namespace Shards.Model.DTO
{
    [Table("Player")]
    public class PlayerDTO
    {
        public int Id { get; set; }

        public required int UserId { get; set; }

        public required DateTime CreatedAt { get; set; }

        public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

        public int Level { get; set; }

        public int Experience { get; set; }

        public int SkillPoints { get; set; }

        public int Energy { get; set; } = 100;

        public int MaxEnergy { get; set; } = 100;

        public required DateTime LastEnergyUpdateUtc { get; set; }

        /// <summary>Energia de exploração: a segunda barra, só para extrair dos depósitos (regra igual à da energia normal, ritmo próprio).</summary>
        public int ExploreEnergy { get; set; } = 72;

        public int ExploreMaxEnergy { get; set; } = 72;

        public DateTime LastExploreEnergyUpdateUtc { get; set; }

        /// <summary>Dias seguidos com o baú diário resgatado (vale enquanto LastChestDay for hoje ou ontem).</summary>
        public int DailyStreak { get; set; }

        /// <summary>Último dia em que o baú diário foi resgatado.</summary>
        public DateOnly? LastChestDay { get; set; }

        /// <summary>Dia do jogo da última poção usada; nulo se nunca usou. Os usos abaixo só valem neste dia (ver GameRules.PotionUsesLeft).</summary>
        public DateOnly? PotionDay { get; set; }

        /// <summary>Poções que recuperaram a energia normal em PotionDay.</summary>
        public int EnergyPotionUses { get; set; }

        /// <summary>Poções que recuperaram a energia de exploração em PotionDay.</summary>
        public int ExplorePotionUses { get; set; }

        /// <summary>Tamanho do apelido, depois de normalizado. É validação de texto, não balanceamento.</summary>
        public const int NicknameMinLength = 3, NicknameMaxLength = 20;

        /// <summary>Código público do jogador: é o que os outros recebem no lugar de Id e UserId.</summary>
        public Guid PublicId { get; set; } = Guid.NewGuid();

        /// <summary>Apelido escolhido; nulo usa o nome automático.</summary>
        public string? Nickname { get; set; }

        /// <summary>O apelido em maiúsculas, para o índice único não diferenciar maiúsculas de minúsculas.</summary>
        public string? NicknameKey { get; set; }

        /// <summary>Jogador controlado pelo servidor. Nenhuma rota altera.</summary>
        public bool IsBot { get; set; }

        /// <summary>Como os outros o veem: o apelido ou "Mineiro 4F2A", tirado do PublicId (pode se repetir).</summary>
        [NotMapped]
        public string PublicName => Nickname ?? $"{AutomaticNamePrefix} {PublicId.ToString("N")[..4].ToUpperInvariant()}";

        /// <summary>Começo do nome automático; nenhum apelido pode começar com ele.</summary>
        public const string AutomaticNamePrefix = "Mineiro";

        public uint Version { get; set; }
    }
}
