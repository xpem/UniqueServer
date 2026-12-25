using Shards.Model.DTO;

namespace Shards.Model.Res
{
    /// <summary>Uma receita de poção, com o que o jogador tem dela.</summary>
    public record PotionRes
    {
        public PotionType Type { get; set; }

        /// <summary>Nível da skill Alchemy que libera a receita.</summary>
        public int Level { get; set; }

        /// <summary>Energia normal que recupera (0 = não mexe nesta barra).</summary>
        public int Energy { get; set; }

        /// <summary>Energia de exploração que recupera (0 = não mexe nesta barra).</summary>
        public int ExploreEnergy { get; set; }

        /// <summary>Minério bruto gasto por poção.</summary>
        public List<OreAmountRes> Cost { get; set; } = [];

        /// <summary>Poções guardadas.</summary>
        public int Quantity { get; set; }

        /// <summary>A skill Alchemy já permite a receita. Se não, criar dá PotionLocked.</summary>
        public bool SkillAllows { get; set; }

        /// <summary>O inventário cobre 1 poção. Não considera a skill (ver SkillAllows).</summary>
        public bool CanAfford { get; set; }
    }

    /// <summary>Poções: receitas, estoque e usos restantes de hoje em cada barra.</summary>
    public record PotionsStateRes
    {
        /// <summary>Quantas poções ainda podem recuperar a energia normal hoje.</summary>
        public int EnergyUsesLeft { get; set; }

        /// <summary>Quantas poções ainda podem recuperar a energia de exploração hoje.</summary>
        public int ExploreUsesLeft { get; set; }

        /// <summary>Quando os usos voltam (a mesma virada das diárias).</summary>
        public DateTime ResetsAtUtc { get; set; }

        public List<PotionRes> Items { get; set; } = [];
    }

    public record BrewedPotionRes
    {
        public PotionType Type { get; set; }

        public int Quantity { get; set; }
    }

    /// <summary>Resposta de POST /shards/workshop/brew.</summary>
    public record BrewRes
    {
        public required BrewedPotionRes Brewed { get; set; }

        public List<InventoryItemRes> Spent { get; set; } = [];

        /// <summary>Inventário completo depois da criação.</summary>
        public required InventoryRes Inventory { get; set; }

        public required PotionsStateRes Potions { get; set; }

        /// <summary>Missões que mudaram nesta ação.</summary>
        public List<MissionRes> Missions { get; set; } = [];

        /// <summary>Missões diárias que mudaram nesta ação.</summary>
        public List<DailyMissionRes> DailyMissions { get; set; } = [];
    }

    /// <summary>Resposta de POST /shards/potions/{type}/use.</summary>
    public record UsePotionRes
    {
        public PotionType Type { get; set; }

        /// <summary>Energia normal que entrou de fato na barra (o que passa do teto se perde).</summary>
        public int EnergyGained { get; set; }

        /// <summary>Energia de exploração que entrou de fato na barra.</summary>
        public int ExploreEnergyGained { get; set; }

        public required PlayerRes Player { get; set; }

        public required PotionsStateRes Potions { get; set; }

        /// <summary>Missões que mudaram nesta ação.</summary>
        public List<MissionRes> Missions { get; set; } = [];
    }
}
