namespace Shards.Model.Res
{
    /// <summary>Resposta de POST /shards/mines/{mineNumber}/mine.</summary>
    public record MineRes
    {
        public List<OreAmountRes> Drops { get; set; } = [];

        /// <summary>Quantas das mineirações renderam drop duplo (skill DoubleDrop).</summary>
        public int DoubleDrops { get; set; }

        public int XpGained { get; set; }

        public bool LevelUp { get; set; }

        public required PlayerRes Player { get; set; }

        /// <summary>Vagonete da mina depois da mineração: os drops vão para ele (cartAmount já os inclui), não para o inventário.</summary>
        public required MineStateRes Cart { get; set; }

        /// <summary>Missões que mudaram nesta ação.</summary>
        public List<MissionRes> Missions { get; set; } = [];

        /// <summary>Missões diárias que mudaram nesta ação.</summary>
        public List<DailyMissionRes> DailyMissions { get; set; } = [];
    }

    /// <summary>Resposta de POST /shards/mines/{mineNumber}/collect-cart.</summary>
    public record CollectCartRes
    {
        public List<OreAmountRes> Collected { get; set; } = [];

        public int Total { get; set; }

        /// <summary>A taxa dos visitantes entregue junto; não entra em Collected nem em Total.</summary>
        public List<OreAmountRes> Fee { get; set; } = [];

        public required MineStateRes Cart { get; set; }

        public List<OreAmountRes> Inventory { get; set; } = [];

        /// <summary>Missões que mudaram nesta ação.</summary>
        public List<MissionRes> Missions { get; set; } = [];

        /// <summary>Missões diárias que mudaram nesta ação.</summary>
        public List<DailyMissionRes> DailyMissions { get; set; } = [];
    }

    /// <summary>Resposta de POST /shards/skills/distribute.</summary>
    public record DistributeSkillRes
    {
        public List<SkillRes> Skills { get; set; } = [];

        public int SkillPoints { get; set; }

        public List<MissionRes> Missions { get; set; } = [];
    }

    /// <summary>Resposta de POST /shards/mines/unlock.</summary>
    public record UnlockMineRes
    {
        public required MineStateRes Mine { get; set; }

        public List<OreAmountRes> Inventory { get; set; } = [];

        public List<MissionRes> Missions { get; set; } = [];
    }

    /// <summary>Resposta de POST /shards/mines/{mineNumber}/rename.</summary>
    public record RenameMineRes
    {
        public required MineStateRes Mine { get; set; }

        /// <summary>Missões que mudaram nesta ação (Batismo).</summary>
        public List<MissionRes> Missions { get; set; } = [];
    }

    /// <summary>Resposta de POST /shards/mines/{mineNumber}/upgrade-cart.</summary>
    public record UpgradeCartRes
    {
        /// <summary>A mina já com o novo nível e a nova capacidade do vagonete.</summary>
        public required MineStateRes Mine { get; set; }

        /// <summary>O que o vagonete entregou antes da melhoria (ele é esvaziado primeiro).</summary>
        public List<OreAmountRes> Collected { get; set; } = [];

        /// <summary>O custo debitado.</summary>
        public List<OreAmountRes> Spent { get; set; } = [];

        public List<OreAmountRes> Inventory { get; set; } = [];

        public List<MissionRes> Missions { get; set; } = [];
    }

    /// <summary>Resposta de POST /shards/mines/{mineNumber}/vein-fee.</summary>
    public record SetVeinFeeRes
    {
        public required MineStateRes Mine { get; set; }
    }

    /// <summary>Resposta de POST /shards/mines/{mineNumber}/upgrade-vein.</summary>
    public record UpgradeVeinRes
    {
        /// <summary>A mina já com o novo nível e o novo tamanho do veio.</summary>
        public required MineStateRes Mine { get; set; }

        /// <summary>O custo debitado.</summary>
        public List<OreAmountRes> Spent { get; set; } = [];

        public List<OreAmountRes> Inventory { get; set; } = [];

        public List<MissionRes> Missions { get; set; } = [];
    }

    /// <summary>Resposta de POST /shards/mines/{mineNumber}/production.</summary>
    public record SetProductionRes
    {
        /// <summary>A mina já com o novo tipo de produção.</summary>
        public required MineStateRes Mine { get; set; }

        /// <summary>O que o vagonete entregou, com a produção antiga, antes da troca.</summary>
        public List<OreAmountRes> Collected { get; set; } = [];

        /// <summary>O custo debitado (vazio quando a troca é de graça).</summary>
        public List<OreAmountRes> Spent { get; set; } = [];

        public List<OreAmountRes> Inventory { get; set; } = [];

        public List<MissionRes> Missions { get; set; } = [];
    }

    /// <summary>Resposta de POST /shards/missions/{missionType}/claim.</summary>
    public record ClaimMissionRes
    {
        public required MissionRewardRes Rewards { get; set; }

        public bool LevelUp { get; set; }

        public required PlayerRes Player { get; set; }

        public List<OreAmountRes> Inventory { get; set; } = [];

        /// <summary>A missão resgatada e a nova missão ativada.</summary>
        public List<MissionRes> Missions { get; set; } = [];
    }
}
