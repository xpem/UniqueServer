using Microsoft.Extensions.Options;
using Shards.Model.Config;
using Shards.Model.DTO;

namespace Shards.Model.Rules
{
    public record EnergyState(int Energy, DateTime LastUpdateUtc);

    /// <summary>Um veio que pode ser ocupado e o que resta nele.</summary>
    public class OpenVein
    {
        public required MineVeinDTO Vein { get; set; }

        public int Remaining { get; set; }
    }

    public record XpResult(int Level, int Experience, int LevelsGained);

    /// <summary>
    /// Regras determinísticas do jogo, sem acesso a banco. Tempo e sorteio são injetados
    /// (TimeProvider e Random) para os testes não dependerem do relógio nem do acaso.
    /// </summary>
    public class GameRules(IOptions<GameBalanceOptions> options, TimeProvider time, Random random)
    {
        private readonly GameBalanceOptions _balance = options.Value;

        public GameBalanceOptions Balance => _balance;

        public DateTime UtcNow => time.GetUtcNow().UtcDateTime;

        #region Energia

        /// <summary>
        /// Regenera a energia desde lastUpdateUtc. Ao regenerar N pontos o timestamp avança só N * secondsPerPoint,
        /// preservando o resto parcial. Com a energia cheia o timestamp passa a ser agora (a contagem recomeça ao gastar).
        /// Serve às duas barras (normal e de exploração): só mudam o máximo e os segundos por ponto.
        /// </summary>
        public EnergyState RegenerateEnergy(int energy, int maxEnergy, DateTime lastUpdateUtc, int secondsPerPoint)
        {
            DateTime now = UtcNow;

            if (energy >= maxEnergy) return new EnergyState(maxEnergy, now);

            double seconds = (now - lastUpdateUtc).TotalSeconds;

            long points = seconds <= 0 ? 0 : (long)(seconds / secondsPerPoint);
            if (points == 0) return new EnergyState(energy, lastUpdateUtc);

            if (energy + points >= maxEnergy) return new EnergyState(maxEnergy, now);

            return new EnergyState((int)(energy + points), lastUpdateUtc.AddSeconds(points * secondsPerPoint));
        }

        /// <summary>Instante em que o próximo ponto de energia chega; null se a energia está cheia.</summary>
        public DateTime? NextEnergyAtUtc(int energy, int maxEnergy, DateTime lastUpdateUtc, int secondsPerPoint) =>
            energy >= maxEnergy ? null : lastUpdateUtc.AddSeconds(secondsPerPoint);

        /// <summary>Energia normal regenerada até agora.</summary>
        public EnergyState RegenerateMainEnergy(PlayerDTO player) =>
            RegenerateEnergy(player.Energy, player.MaxEnergy, player.LastEnergyUpdateUtc, _balance.Energy.SecondsPerPoint);

        /// <summary>Energia de exploração regenerada até agora (barra própria, ritmo de Explore.SecondsPerPoint).</summary>
        public EnergyState RegenerateExploreEnergy(PlayerDTO player) =>
            RegenerateEnergy(player.ExploreEnergy, player.ExploreMaxEnergy, player.LastExploreEnergyUpdateUtc, _balance.Explore.SecondsPerPoint);

        /// <summary>Usos de poção que restam hoje em cada barra. Os usos gravados só valem no dia em que foram feitos.</summary>
        public (int Energy, int Explore) PotionUsesLeft(PlayerDTO player)
        {
            int limit = _balance.Potions.UsesPerBarPerDay;
            return player.PotionDay == DailyDay
                ? (Math.Max(0, limit - player.EnergyPotionUses), Math.Max(0, limit - player.ExplorePotionUses))
                : (limit, limit);
        }

        /// <summary>Gasta o uso de hoje de cada barra que a poção recupera, mesmo que a barra já estivesse cheia.</summary>
        public void SpendPotionUses(PlayerDTO player, PotionRecipeOptions recipe)
        {
            if (player.PotionDay != DailyDay)
            {
                player.PotionDay = DailyDay;
                player.EnergyPotionUses = 0;
                player.ExplorePotionUses = 0;
            }

            if (recipe.Energy > 0) player.EnergyPotionUses++;
            if (recipe.ExploreEnergy > 0) player.ExplorePotionUses++;
        }

        #endregion

        #region Experiência e nível

        /// <summary>XP acumulado necessário para alcançar o nível informado (nível 0 = 0 XP).</summary>
        public long XpForLevel(int level) =>
            level <= 0 ? 0 : (long)_balance.Experience.XpFirstLevel * level * (level + 1) / 2;

        public int LevelForXp(int experience)
        {
            int level = 0;
            while (XpForLevel(level + 1) <= experience) level++;
            return level;
        }

        public int XpToNextLevel(int level, int experience) => (int)Math.Clamp(XpForLevel(level + 1) - experience, 0, int.MaxValue);

        /// <summary>Soma XP e recalcula o nível. Cada nível ganho vale 1 ponto de habilidade; pode subir mais de um por vez.</summary>
        public XpResult AddExperience(int level, int experience, int gained)
        {
            int newExperience = (int)Math.Min(int.MaxValue, (long)experience + Math.Max(0, gained));
            int newLevel = Math.Max(level, LevelForXp(newExperience));

            return new XpResult(newLevel, newExperience, newLevel - level);
        }

        #endregion

        #region Vagonete

        /// <summary>
        /// Produção automática acumulada: min(espaço livre, minutos * taxa), arredondado para baixo. O espaço livre é a capacidade
        /// menos o minério já guardado da mineração ativa (<paramref name="stored"/>), então o tempo com o vagonete cheio não rende.
        /// </summary>
        public int AutoCartAmount(int capacity, double oresPerMinute, DateTime lastCollectionUtc, int stored = 0)
        {
            double minutes = (UtcNow - lastCollectionUtc).TotalMinutes;
            if (minutes <= 0 || oresPerMinute <= 0) return 0;

            // pequena tolerância para não perder 1 minério por erro de ponto flutuante (ex.: 100 * 0.33)
            double generated = Math.Floor(minutes * oresPerMinute + 1e-9);

            return (int)Math.Min(Math.Max(0, capacity - stored), generated);
        }

        /// <summary>
        /// Minérios no vagonete: guardados da mineração ativa + produção automática. O automático respeita a capacidade, mas
        /// o guardado pode passar dela (o extra do drop em dobro não ocupa espaço).
        /// </summary>
        public int CartAmount(int capacity, double oresPerMinute, DateTime lastCollectionUtc, int stored = 0) =>
            stored + AutoCartAmount(capacity, oresPerMinute, lastCollectionUtc, stored);

        /// <summary>Espaço livre no vagonete para novas minerações ativas (1 por mineração); nunca negativo.</summary>
        public int CartSpace(int capacity, double oresPerMinute, DateTime lastCollectionUtc, int stored = 0) =>
            Math.Max(0, capacity - CartAmount(capacity, oresPerMinute, lastCollectionUtc, stored));

        /// <summary>Instante em que o vagonete enche (a produção automática completa o espaço que o guardado deixou); null se a mina não gera minérios.</summary>
        public DateTime? CartFullAtUtc(int capacity, double oresPerMinute, DateTime lastCollectionUtc, int stored = 0) =>
            oresPerMinute <= 0 ? null : lastCollectionUtc.AddMinutes(Math.Max(0, capacity - stored) / oresPerMinute);

        #endregion

        #region Minas e drops

        public MineOptions GetMine(int mineNumber) =>
            _balance.Mines.FirstOrDefault(m => m.MineNumber == mineNumber)
            ?? throw new KeyNotFoundException($"Mina {mineNumber} não configurada.");

        /// <summary>Próxima mina configurada depois da maior que o jogador já possui; null se não houver.</summary>
        public MineOptions? GetNextMine(int highestOwnedMineNumber) =>
            _balance.Mines.Where(m => m.MineNumber > highestOwnedMineNumber).OrderBy(m => m.MineNumber).FirstOrDefault();

        public ProductionOptions? FindProduction(OreType focus) => _balance.Productions.FirstOrDefault(p => p.Focus == focus);

        public ProductionOptions GetProduction(OreType focus) =>
            FindProduction(focus) ?? throw new KeyNotFoundException($"Produção {focus} não configurada.");

        /// <summary>Sorteia um drop da tabela da produção da mina (pesos normalizados pela soma).</summary>
        public DropOptions RollDrop(ProductionOptions production) => RollDrop(production.Drops);

        /// <summary>Sorteia um drop de qualquer tabela (produção da mina ou faixa de depósito); pesos normalizados pela soma.</summary>
        public DropOptions RollDrop(IReadOnlyList<DropOptions> drops)
        {
            double total = drops.Sum(d => d.Chance);
            double roll = random.NextDouble() * total;

            double accumulated = 0;
            foreach (DropOptions drop in drops)
            {
                accumulated += drop.Chance;
                if (roll < accumulated) return drop;
            }

            return drops[^1];
        }

        #endregion

        #region Veios

        /// <summary>Tempo livre para um veio vazio encher, igual para todo tamanho: o maior recupera mais por dia.</summary>
        private double VeinRecoverySeconds => _balance.Veins.RecoveryDays * 86400.0;

        /// <summary>O veio tem o bastante (ReopenPercent do tamanho dele) para a mina poder ser ocupada?</summary>
        public bool CanReopenVein(MineVeinDTO vein) => VeinRemaining(vein) >= vein.Capacity * _balance.Veins.ReopenPercent - 1e-9;

        /// <summary>Um veio cheio, do tamanho inicial e com a taxa padrão, como nasce com a mina.</summary>
        public MineVeinDTO NewVein() => new()
        {
            Capacity = _balance.Veins.Capacity,
            Remaining = _balance.Veins.Capacity,
            FeePercent = _balance.Veins.DefaultFeePercent,
            UpdatedAtUtc = UtcNow,
        };

        /// <summary>A próxima ampliação do veio depois do nível informado; null se já está no máximo.</summary>
        public VeinUpgradeOptions? NextVeinUpgrade(int currentLevel) =>
            _balance.VeinUpgrades.Where(u => u.Level > currentLevel).OrderBy(u => u.Level).FirstOrDefault();

        /// <summary>Quando a vaga do ocupante gravado termina, se ele não minerar mais; nulo se não há ocupante.</summary>
        public DateTime? VeinExpiresAtUtc(MineVeinDTO vein) =>
            vein.OccupantId is null ? null : (vein.LastMinedAtUtc ?? vein.OccupiedAtUtc)?.AddHours(_balance.Veins.VacancyHours);

        /// <summary>Há alguém na mina agora? A vaga vencida vale como livre, mesmo com OccupantId preenchido.</summary>
        public bool IsVeinOccupied(MineVeinDTO vein) => VeinExpiresAtUtc(vein) > UtcNow;

        /// <summary>O que resta do veio agora, com a recuperação. Não grava nada.</summary>
        public int VeinRemaining(MineVeinDTO vein) => RecoverVein(vein).Remaining;

        /// <summary>
        /// Ocupa a mina: fixa o minério e a taxa e grava o que o veio recuperou até agora. Quem chama confere antes se ela pode ser ocupada.
        /// </summary>
        public void OccupyVein(MineVeinDTO vein, int playerId, OreType ore)
        {
            (vein.Remaining, vein.UpdatedAtUtc) = RecoverVein(vein);
            vein.OccupantId = playerId;
            vein.OccupantOre = ore;
            vein.OccupantFee = vein.FeePercent;
            vein.OccupiedAtUtc = UtcNow;
            vein.LastMinedAtUtc = null;
        }

        /// <summary>Gasta o veio da mina ocupada e renova o prazo da vaga.</summary>
        public void SpendVein(MineVeinDTO vein, int amount)
        {
            DateTime now = UtcNow;

            vein.Remaining = VeinRemaining(vein) - amount;
            vein.UpdatedAtUtc += now - LastVeinActivity(vein);
            vein.LastMinedAtUtc = now;
        }

        /// <summary>Libera a mina. A recuperação conta de agora ou, se a vaga já tinha vencido, de quando venceu.</summary>
        public void ReleaseVein(MineVeinDTO vein)
        {
            if (VeinExpiresAtUtc(vein) is { } expiresAt)
                vein.UpdatedAtUtc += (expiresAt < UtcNow ? expiresAt : UtcNow) - LastVeinActivity(vein);

            vein.OccupantId = null;
            vein.OccupantOre = null;
            vein.OccupantFee = null;
            vein.OccupiedAtUtc = null;
            vein.LastMinedAtUtc = null;
        }

        /// <summary>
        /// Cobra a taxa fixada na ocupação: cada minério base soma a porcentagem a FeeProgress, e o que completa 100 vai para o dono.
        /// Guarda a parte dele no veio e a devolve. baseOres não inclui o extra do drop em dobro, que não paga taxa.
        /// </summary>
        public SortedDictionary<OreType, int> ChargeVeinFee(MineVeinDTO vein, IEnumerable<OreType> baseOres)
        {
            SortedDictionary<OreType, int> fee = [];

            foreach (OreType ore in baseOres)
            {
                vein.FeeProgress += vein.OccupantFee ?? 0;
                if (vein.FeeProgress < 100) continue;

                vein.FeeProgress -= 100;
                fee[ore] = fee.GetValueOrDefault(ore) + 1;
            }

            if (fee.Count > 0)
            {
                Dictionary<OreType, int> stored = new(vein.FeeOres);
                foreach ((OreType ore, int quantity) in fee) stored[ore] = stored.GetValueOrDefault(ore) + quantity;
                vein.FeeOres = stored;
            }

            return fee;
        }

        /// <summary>
        /// Amplia o veio, somando a diferença de tamanho ao que resta. Grava antes o que voltou no ritmo antigo, para o novo não valer sobre
        /// o tempo passado; do minério que estava voltando, conserva a fração. Não interrompe quem está minerando.
        /// </summary>
        public void UpgradeVein(MineVeinDTO vein, VeinUpgradeOptions upgrade)
        {
            bool occupied = IsVeinOccupied(vein);
            if (!occupied) ReleaseVein(vein); // a vaga vencida somaria VacancyHours de novo na próxima leitura

            (vein.Remaining, vein.UpdatedAtUtc) = RecoverVein(vein);

            DateTime countedUntil = occupied ? LastVeinActivity(vein) : UtcNow;
            vein.UpdatedAtUtc = countedUntil - (countedUntil - vein.UpdatedAtUtc) * ((double)vein.Capacity / upgrade.Capacity);
            vein.Remaining += upgrade.Capacity - vein.Capacity;
            vein.Capacity = upgrade.Capacity;
            vein.Level = upgrade.Level;
        }

        /// <summary>
        /// Os veios que podem ser ocupados agora (livres ou com a vaga vencida, e com pelo menos ReopenPercent do tamanho), com o que resta de cada um.
        /// É a mesma conta de IsVeinOccupied, VeinRemaining e CanReopenVein, escrita para rodar no banco.
        /// </summary>
        public IQueryable<OpenVein> OpenVeins(IQueryable<MineVeinDTO> veins)
        {
            DateTime now = UtcNow;
            DateTime expired = now.AddHours(-_balance.Veins.VacancyHours);
            double vacancySeconds = _balance.Veins.VacancyHours * 3600.0, recoverySeconds = VeinRecoverySeconds, reopenPercent = _balance.Veins.ReopenPercent;

            return veins
                .Where(v => v.OccupantId == null || (v.LastMinedAtUtc ?? v.OccupiedAtUtc) <= expired)
                .Select(v => new OpenVein
                {
                    Vein = v,
                    Remaining = Math.Min(v.Capacity, v.Remaining + (int)Math.Floor(((now - v.UpdatedAtUtc).TotalSeconds - (v.OccupantId == null ? 0 : vacancySeconds)) * v.Capacity / recoverySeconds + 1e-9)),
                })
                .Where(v => v.Remaining >= v.Vein.Capacity * reopenPercent - 1e-9);
        }

        private DateTime LastVeinActivity(MineVeinDTO vein) => vein.LastMinedAtUtc ?? vein.OccupiedAtUtc ?? vein.UpdatedAtUtc;

        /// <summary>
        /// O veio recuperado até agora e o novo início da contagem, que preserva o resto parcial como na energia. Durante a ocupação nada
        /// volta. Na vaga vencida a contagem começa no vencimento, que fica VacancyHours depois da última atividade.
        /// </summary>
        private (int Remaining, DateTime UpdatedAtUtc) RecoverVein(MineVeinDTO vein)
        {
            int capacity = vein.Capacity;
            if (IsVeinOccupied(vein)) return (Math.Min(capacity, vein.Remaining), vein.UpdatedAtUtc);
            if (vein.Remaining >= capacity) return (capacity, UtcNow);

            DateTime from = vein.OccupantId is null ? vein.UpdatedAtUtc : vein.UpdatedAtUtc.AddHours(_balance.Veins.VacancyHours);
            double points = Math.Max(0, Math.Floor((UtcNow - from).TotalSeconds * capacity / VeinRecoverySeconds + 1e-9));

            return vein.Remaining + points >= capacity
                ? (capacity, UtcNow)
                : (vein.Remaining + (int)points, from.AddSeconds(points * VeinRecoverySeconds / capacity));
        }

        #endregion

        #region Missões diárias

        /// <summary>Dia do jogo atual: o dia vira em Daily.ResetHourUtc (não à meia-noite UTC).</summary>
        public DateOnly DailyDay => DateOnly.FromDateTime(UtcNow.AddHours(-_balance.Daily.ResetHourUtc));

        /// <summary>Instante da próxima virada do dia.</summary>
        public DateTime NextDailyResetUtc => DateTime.SpecifyKind(DailyDay.AddDays(1).ToDateTime(TimeOnly.MinValue).AddHours(_balance.Daily.ResetHourUtc), DateTimeKind.Utc);

        /// <summary>Recompensa do baú para o dia N da sequência (1 = primeiro): Quartz + (N do ciclo - 1) * QuartzPerDay, multiplicado no último dia do ciclo.</summary>
        public (int Xp, int Quartz) ChestReward(int streakDay)
        {
            DailyStreakOptions streak = _balance.Daily.Streak;
            int position = (Math.Max(1, streakDay) - 1) % streak.CycleDays + 1;

            int quartz = _balance.Daily.Chest.Quartz + (position - 1) * streak.QuartzPerDay;
            if (position == streak.CycleDays) quartz *= streak.CycleBonusMultiplier;

            return (_balance.Daily.Chest.Xp, quartz);
        }

        #endregion

        #region Depósitos

        /// <summary>
        /// Semana do jogo atual: o dia de início da semana (Deposits.WeekStartDay, sábado) da semana a que o DailyDay pertence.
        /// Vira na hora das diárias (com reset às 03:00 UTC, sábado 02:59 UTC ainda é a semana anterior).
        /// </summary>
        public DateOnly GameWeek => WeekOf(DailyDay);

        /// <summary>Dia de início da semana (Deposits.WeekStartDay) em que um dia do jogo cai.</summary>
        public DateOnly WeekOf(DateOnly day) => day.AddDays(-(((int)day.DayOfWeek - (int)_balance.Deposits.WeekStartDay + 7) % 7));

        /// <summary>Instante da próxima virada de semana (o próximo dia de início, na hora de reset das diárias).</summary>
        public DateTime NextWeekResetUtc =>
            DateTime.SpecifyKind(GameWeek.AddDays(7).ToDateTime(TimeOnly.MinValue).AddHours(_balance.Daily.ResetHourUtc), DateTimeKind.Utc);

        /// <summary>Faixa de dificuldade pela raridade (Tier).</summary>
        public DepositTierOptions? FindTier(int tier) => _balance.Deposits.Tiers.FirstOrDefault(t => t.Tier == tier);

        /// <summary>Como o minério aparece em depósitos; nulo se não aparece (quartzo e exclusivos das incursões).</summary>
        public OreDepositOptions? DepositOf(OreType ore) => FindOre(ore)?.Deposit;

        /// <summary>A faixa de um depósito, pela raridade do minério dele.</summary>
        public DepositTierOptions? TierOf(DepositDTO deposit) => DepositOf(deposit.Ore) is { } d ? FindTier(d.Tier) : null;

        /// <summary>Minérios que podem aparecer em ofertas para quem tem a skill Deposits neste nível (raridade até o nível).</summary>
        public IReadOnlyList<OreOptions> DepositOres(int maxTier) =>
            _balance.Ores.Where(o => o.Deposit is { } d && d.Tier <= maxTier).ToList();

        /// <summary>Estoque inicial, em unidades do minério: defesa x PrizePerDefense / valor do minério (no mínimo 1).</summary>
        public int StockFor(OreType ore, int defense)
        {
            OreDepositOptions deposit = DepositOf(ore) ?? throw new KeyNotFoundException($"{ore} não aparece em depósitos.");
            return Math.Max(1, (int)Math.Round(defense * _balance.Deposits.PrizePerDefense / deposit.Value, MidpointRounding.AwayFromZero));
        }

        /// <summary>O jogador atende o pré-requisito (nível mínimo e, se houver, a outra skill no nível exigido)?</summary>
        public static bool RequirementMet(SkillRequirementOptions requirement, int playerLevel, IReadOnlyDictionary<SkillType, int> skillLevels) =>
            playerLevel >= requirement.MinPlayerLevel
            && (requirement.RequiresSkill is not { } required || skillLevels.GetValueOrDefault(required) >= requirement.RequiresSkillLevel);

        /// <summary>Pré-requisito para subir a skill ao nível informado; nulo se não houver.</summary>
        public SkillRequirementOptions? RequirementFor(SkillType skill, int level) =>
            _balance.SkillRequirements.FirstOrDefault(r => r.Skill == skill && r.Level == level);

        /// <summary>
        /// Custo da próxima troca, dado quantas já foram feitas na semana (somando todos os slots).
        /// As primeiras FreePerWeek são grátis (null); depois a k-ésima paga custa Cost x CostMultiplier^(k-1).
        /// </summary>
        public OreAmount? RerollCost(int rerollsUsedThisWeek)
        {
            DepositRerollOptions reroll = _balance.Deposits.Reroll;
            int paid = rerollsUsedThisWeek - reroll.FreePerWeek;
            if (paid < 0) return null;

            long quantity = reroll.Cost.Quantity;
            for (int i = 0; i < paid && quantity < int.MaxValue; i++) quantity *= reroll.CostMultiplier;

            return new OreAmount { Ore = reroll.Cost.Ore, Quantity = (int)Math.Min(quantity, int.MaxValue) };
        }

        /// <summary>
        /// Situação para o jogador: um depósito intocado (Sealed) de semana passada conta como Expired, sem gravar nada.
        /// Um depósito já atacado (Open) persiste, e Depleted e Expired gravados valem como estão.
        /// </summary>
        public DepositStatus EffectiveStatus(DepositDTO deposit) =>
            deposit.Status == DepositStatus.Sealed && deposit.WeekStart < GameWeek ? DepositStatus.Expired : deposit.Status;

        /// <summary>Defesa do depósito agora: a gravada mais o que regenerou desde a derrubada (Deposits.Regen). Não grava nada.</summary>
        public int CurrentDefense(DepositDTO deposit) => DefenseAfterSteps(deposit, RegenSteps(deposit));

        /// <summary>O depósito pode ser extraído agora (aberto e com a defesa em zero) e ainda tem estoque para gastar os pontos de energia informados.</summary>
        public bool CanExtractPoints(DepositDTO deposit, int points) =>
            deposit.Status == DepositStatus.Open
            && CurrentDefense(deposit) == 0
            && DepositOf(deposit.Ore) is { } ore
            && deposit.StockRemaining >= points * ore.UnitsPerEnergy;

        /// <summary>Próximo passo da regeneração: quando vem e quantos pontos volta; nulo se a defesa não vai mais subir.</summary>
        public (DateTime AtUtc, int Amount)? NextDefenseRegen(DepositDTO deposit)
        {
            if (deposit.Status != DepositStatus.Open || deposit.DefenseRegenFromUtc is not { } from) return null;

            long steps = RegenSteps(deposit);
            int current = DefenseAfterSteps(deposit, steps);
            if (current >= RegenCap(deposit)) return null;

            // numa defesa muito baixa um passo pode arredondar para 0: procura o primeiro que de fato sobe
            for (long next = steps + 1; ; next++)
            {
                int amount = DefenseAfterSteps(deposit, next) - current;
                if (amount > 0) return (from.AddHours(next * _balance.Deposits.Regen.StepHours), amount);
                if (_balance.Deposits.Regen.PercentPerStep <= 0) return null;
            }
        }

        private long RegenSteps(DepositDTO deposit) =>
            deposit.DefenseRegenFromUtc is { } from && UtcNow > from
                ? (long)((UtcNow - from).TotalHours / _balance.Deposits.Regen.StepHours)
                : 0;

        private int RegenCap(DepositDTO deposit) =>
            (int)Math.Round(deposit.DefenseMax * _balance.Deposits.Regen.MaxPercent, MidpointRounding.AwayFromZero);

        private int DefenseAfterSteps(DepositDTO deposit, long steps)
        {
            if (deposit.Status != DepositStatus.Open || deposit.DefenseRegenFromUtc is null) return deposit.DefenseCurrent;

            double gained = Math.Round(deposit.DefenseMax * _balance.Deposits.Regen.PercentPerStep * steps, MidpointRounding.AwayFromZero);

            // o teto limita só o que regenera: nunca baixa uma defesa que já estava acima dele
            return Math.Max(deposit.DefenseCurrent, (int)Math.Min(RegenCap(deposit), deposit.DefenseCurrent + gained));
        }

        #endregion

        #region Incursões

        public IncursionRouteOptions? FindRoute(int route) => _balance.Incursions.Routes.FirstOrDefault(r => r.Route == route);

        /// <summary>Como o minério é sorteado nas câmaras: o bloco Incursion dos exclusivos ou o do depósito; nulo se não sai em incursões (quartzo).</summary>
        public OreDrawOptions? IncursionDrawOf(OreType ore) => FindOre(ore) is { } entry ? entry.Incursion ?? entry.Deposit : null;

        /// <summary>Minérios que podem sair nas câmaras de uma rota (raridade até maxTier).</summary>
        public IReadOnlyList<OreOptions> IncursionOres(int maxTier) =>
            _balance.Ores.Where(o => IncursionDrawOf(o.Ore) is { } d && d.Tier <= maxTier).ToList();

        /// <summary>Prêmio de uma câmara, em unidades brutas do minério (no mínimo 1).</summary>
        public int IncursionReward(OreType ore, int defense)
        {
            OreDrawOptions draw = IncursionDrawOf(ore) ?? throw new KeyNotFoundException($"{ore} não é sorteado em incursões.");
            return Math.Max(1, (int)Math.Round(defense * _balance.Incursions.PrizePerDefense / draw.Value, MidpointRounding.AwayFromZero));
        }

        /// <summary>Situação da rota agora, pelas datas gravadas e pelo relógio.</summary>
        public IncursionStatus StatusOf(IncursionDTO incursion)
        {
            if (incursion.CollectedAtUtc is not null) return IncursionStatus.Collected;
            if (incursion.SentAtUtc is null) return incursion.WeekStart < GameWeek ? IncursionStatus.Expired : IncursionStatus.Available;

            return incursion.EndsAtUtc <= UtcNow ? IncursionStatus.Finished : IncursionStatus.Running;
        }

        /// <summary>A câmara já foi vencida neste momento?</summary>
        public bool IsCleared(IncursionDTO incursion, IncursionChamberDTO chamber) =>
            chamber.Number <= incursion.ChambersCleared && chamber.EndsAtUtc <= UtcNow;

        /// <summary>A primeira rota em que o minério pode ser sorteado; nulo se em nenhuma.</summary>
        public int? FirstRouteOf(OreType ore) => IncursionDrawOf(ore) is { } draw
            ? _balance.Incursions.Routes.Where(r => r.MaxTier >= draw.Tier).Select(r => (int?)r.Route).Min()
            : null;

        /// <summary>Quantas gemas o golem carrega com a skill GolemCapacity no nível informado.</summary>
        public int GolemCapacityFor(int skillLevel) =>
            _balance.Incursions.Capacity.Base + Math.Clamp(skillLevel, 0, _balance.Incursions.Capacity.MaxLevel) * _balance.Incursions.Capacity.PerLevel;

        #endregion

        #region Catálogo de minérios e combate

        public OreOptions? FindOre(OreType ore) => _balance.Ores.FirstOrDefault(o => o.Ore == ore);

        /// <summary>Gemas de mina comum (Kind Gem): contam para a diária Gems. Cresce com o catálogo.</summary>
        public IReadOnlyCollection<OreType> GemOres => _balance.Ores.Where(o => o.Kind == OreKind.Gem).Select(o => o.Ore).ToList();

        /// <summary>Minérios que a oficina aceita lapidar, na ordem do catálogo.</summary>
        public IReadOnlyCollection<OreType> CraftableOres => _balance.Ores.Where(o => o.Craftable).Select(o => o.Ore).ToList();

        /// <summary>Os acabamentos possíveis da carta de um minério: Raw e, se ele é lapidável, os da oficina. Vazio para a moeda, que não tem carta.</summary>
        public IReadOnlyList<ItemStage> CollectionStagesOf(OreType ore)
        {
            OreOptions? entry = FindOre(ore);
            if (entry is null || entry.Kind == OreKind.Currency) return [];

            return entry.Craftable ? [ItemStage.Raw, .. _balance.Workshop.OrderBy(s => s.Level).Select(s => s.Stage)] : [ItemStage.Raw];
        }

        public CollectionStageRewardOptions CollectionRewardOf(ItemStage stage) =>
            _balance.Collection.Stages.FirstOrDefault(s => s.Stage == stage)
            ?? throw new InvalidOperationException($"Collection.Stages sem recompensa para {stage}.");

        public bool IsCraftable(OreType ore) => FindOre(ore)?.Craftable == true;

        public Element ElementOf(OreType ore) => FindOre(ore)?.Element ?? Element.Neutral;

        /// <summary>Ataque do minério no estágio informado (0 se não ataca: bruto, quartzo ou sem entrada).</summary>
        public int AttackOf(OreType ore, ItemStage stage) => FindOre(ore)?.Attack.GetValueOrDefault(stage) ?? 0;

        /// <summary>Defesa do minério no estágio informado (0 se não defende: bruto, quartzo ou sem entrada).</summary>
        public int DefenseOf(OreType ore, ItemStage stage) => FindOre(ore)?.Defense.GetValueOrDefault(stage) ?? 0;

        /// <summary>
        /// Multiplicador do ataque de um elemento contra a defesa de outro, pela matriz de efetividade
        /// (1,5 = vantagem, 0,75 = desvantagem, 0 = imune). Par ausente na matriz, ou Neutral, vale 1.
        /// </summary>
        public double ElementMultiplier(Element attacker, Element defender) =>
            _balance.Combat.Effectiveness.FirstOrDefault(e => e.Attacker == attacker && e.Defender == defender)?.Multiplier ?? 1.0;

        #endregion

        #region Skills

        public int MaxSkillLevel(SkillType type) => type switch
        {
            Model.DTO.SkillType.DoubleDrop => _balance.DoubleDrop.MaxLevel,
            Model.DTO.SkillType.MineSlots => _balance.MineSlots.MaxLevel,
            Model.DTO.SkillType.CartCapacity => _balance.CartUpgrades.Select(u => u.Level).DefaultIfEmpty(0).Max(),
            Model.DTO.SkillType.Workshop => _balance.Workshop.Select(s => s.Level).DefaultIfEmpty(0).Max(),
            Model.DTO.SkillType.Deposits => _balance.Deposits.Tiers.Select(t => t.Tier).DefaultIfEmpty(0).Max(),
            Model.DTO.SkillType.GemAttack => _balance.GemAttack.MaxLevel,
            Model.DTO.SkillType.MaxEnergy => _balance.MaxEnergySkill.MaxLevel,
            Model.DTO.SkillType.MaxExploreEnergy => _balance.MaxExploreEnergySkill.MaxLevel,
            Model.DTO.SkillType.Alchemy => _balance.Potions.Recipes.Select(r => r.Level).DefaultIfEmpty(0).Max(),
            Model.DTO.SkillType.Incursions => _balance.Incursions.Routes.Select(r => r.Route).DefaultIfEmpty(0).Max(),
            Model.DTO.SkillType.GolemCapacity => _balance.Incursions.Capacity.MaxLevel,
            Model.DTO.SkillType.VeinCapacity => _balance.VeinUpgrades.Select(u => u.Level).DefaultIfEmpty(0).Max(),
            _ => 0,
        };

        /// <summary>A receita da oficina que produz o estágio informado; null se não houver.</summary>
        public WorkshopStepOptions? FindWorkshopStep(ItemStage target) => _balance.Workshop.FirstOrDefault(s => s.Stage == target);

        /// <summary>A próxima melhoria do vagonete depois do nível informado; null se já está no máximo.</summary>
        public CartUpgradeOptions? NextCartUpgrade(int currentLevel) =>
            _balance.CartUpgrades.Where(u => u.Level > currentLevel).OrderBy(u => u.Level).FirstOrDefault();

        /// <summary>Quantas minas o jogador pode ter: espaços base + nível da skill MineSlots.</summary>
        public int MineSlotsFor(int skillLevel) =>
            _balance.MineSlots.BaseSlots + Math.Clamp(skillLevel, 0, _balance.MineSlots.MaxLevel);

        public double DoubleDropChance(int skillLevel)
        {
            int level = Math.Clamp(skillLevel, 0, _balance.DoubleDrop.MaxLevel);
            return Math.Min(1.0, level * _balance.DoubleDrop.ChancePerLevel);
        }

        /// <summary>Teto da energia normal com a skill MaxEnergy no nível informado.</summary>
        public int MaxEnergyFor(int skillLevel) =>
            _balance.Energy.MaxEnergy + Math.Clamp(skillLevel, 0, _balance.MaxEnergySkill.MaxLevel) * _balance.MaxEnergySkill.PointsPerLevel;

        /// <summary>Teto da energia de exploração com a skill MaxExploreEnergy no nível informado.</summary>
        public int MaxExploreEnergyFor(int skillLevel) =>
            _balance.Explore.MaxEnergy + Math.Clamp(skillLevel, 0, _balance.MaxExploreEnergySkill.MaxLevel) * _balance.MaxExploreEnergySkill.PointsPerLevel;

        /// <summary>
        /// Aplica o efeito imediato de subir uma skill de teto de energia. Regenera antes com o teto ANTIGO: sem isso, o tempo em que a
        /// barra ficou cheia contaria para o espaço novo. O espaço novo nasce vazio.
        /// </summary>
        public void ApplyEnergyCap(PlayerDTO player, SkillType type, int newLevel)
        {
            if (type == SkillType.MaxEnergy)
            {
                EnergyState energy = RegenerateMainEnergy(player);
                player.Energy = energy.Energy;
                player.LastEnergyUpdateUtc = energy.LastUpdateUtc;
                player.MaxEnergy = MaxEnergyFor(newLevel);
            }
            else if (type == SkillType.MaxExploreEnergy)
            {
                EnergyState explore = RegenerateExploreEnergy(player);
                player.ExploreEnergy = explore.Energy;
                player.LastExploreEnergyUpdateUtc = explore.LastUpdateUtc;
                player.ExploreMaxEnergy = MaxExploreEnergyFor(newLevel);
            }
        }

        /// <summary>Multiplicador do dano das gemas atacantes pela skill GemAttack (nível 0 = 1).</summary>
        public double GemAttackMultiplier(int skillLevel) =>
            1 + Math.Clamp(skillLevel, 0, _balance.GemAttack.MaxLevel) * _balance.GemAttack.BonusPerLevel;

        public bool RollDoubleDrop(int skillLevel)
        {
            double chance = DoubleDropChance(skillLevel);
            return chance > 0 && random.NextDouble() < chance;
        }

        #endregion
    }
}
