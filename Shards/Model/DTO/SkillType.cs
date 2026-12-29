using System.Text.Json.Serialization;

namespace Shards.Model.DTO
{
    [JsonConverter(typeof(JsonStringEnumConverter))]
    public enum SkillType
    {
        DoubleDrop = 1,
        MineSlots = 2,
        CartCapacity = 3,

        /// <summary>Oficina de Lapidação: cada nível libera um estágio (1 = polido, 2 = facetado).</summary>
        Workshop = 4,

        /// <summary>Depósitos (minas finitas): cada nível libera os minérios de uma raridade a mais nas ofertas semanais.</summary>
        Deposits = 5,

        /// <summary>Ataque das gemas: cada nível aumenta o dano das gemas atacantes nos depósitos (GemAttack.BonusPerLevel).</summary>
        GemAttack = 6,

        /// <summary>Teto da energia normal: cada nível soma MaxEnergySkill.PointsPerLevel. Não muda o ritmo de regeneração.</summary>
        MaxEnergy = 7,

        /// <summary>Teto da energia de exploração: cada nível soma MaxExploreEnergySkill.PointsPerLevel. Não muda o ritmo de regeneração.</summary>
        MaxExploreEnergy = 8,

        /// <summary>Alquimia: cada nível libera uma poção da oficina (Potions.Recipes[].Level).</summary>
        Alchemy = 9,

        /// <summary>Incursões do golem: cada nível libera uma rota semanal (Incursions.Routes[].Route).</summary>
        Incursions = 10,

        /// <summary>Carga do golem: cada nível aumenta quantas gemas ele leva (Incursions.Capacity).</summary>
        GolemCapacity = 11,

        /// <summary>Veio Profundo: teto do nível do veio de cada mina (VeinUpgrades[].Level). A ampliação é paga por mina.</summary>
        VeinCapacity = 12,
    }
}
