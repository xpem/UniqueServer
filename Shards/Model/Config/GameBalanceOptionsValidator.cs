using Microsoft.Extensions.Options;
using Shards.Model.DTO;

namespace Shards.Model.Config
{
    /// <summary>
    /// Valida o balanceamento na subida da API (ValidateOnStart): uma configuração incompleta ou inválida
    /// derruba a inicialização com uma mensagem clara, em vez de estourar 500 no primeiro jogador.
    /// </summary>
    public class GameBalanceOptionsValidator : IValidateOptions<GameBalanceOptions>
    {
        public ValidateOptionsResult Validate(string? name, GameBalanceOptions options)
        {
            List<string> errors = [];

            if (options.Energy.MaxEnergy <= 0) errors.Add("Energy.MaxEnergy deve ser maior que 0.");
            if (options.Energy.CostPerMine <= 0) errors.Add("Energy.CostPerMine deve ser maior que 0.");
            if (options.Energy.SecondsPerPoint <= 0) errors.Add("Energy.SecondsPerPoint deve ser maior que 0.");
            if (options.Energy.MaxMinesPerRequest <= 0) errors.Add("Energy.MaxMinesPerRequest deve ser maior que 0.");

            if (options.Experience.XpFirstLevel <= 0) errors.Add("Experience.XpFirstLevel deve ser maior que 0.");

            if (options.DoubleDrop.MaxLevel < 0) errors.Add("DoubleDrop.MaxLevel não pode ser negativo.");
            if (options.DoubleDrop.ChancePerLevel is < 0 or > 1) errors.Add("DoubleDrop.ChancePerLevel deve ficar entre 0 e 1.");

            if (options.MineSlots.BaseSlots < 1) errors.Add("MineSlots.BaseSlots deve ser pelo menos 1.");
            if (options.MineSlots.MaxLevel < 0) errors.Add("MineSlots.MaxLevel não pode ser negativo.");

            if (options.GemAttack.MaxLevel < 0) errors.Add("GemAttack.MaxLevel não pode ser negativo.");
            if (options.GemAttack.BonusPerLevel is < 0 or > 1) errors.Add("GemAttack.BonusPerLevel deve ficar entre 0 e 1.");

            foreach ((string capSkill, EnergyCapSkillOptions cap) in new[] { ("MaxEnergySkill", options.MaxEnergySkill), ("MaxExploreEnergySkill", options.MaxExploreEnergySkill) })
            {
                if (cap.MaxLevel < 0) errors.Add($"{capSkill}.MaxLevel não pode ser negativo.");
                if (cap.PointsPerLevel <= 0) errors.Add($"{capSkill}.PointsPerLevel deve ser maior que 0.");
            }

            ValidateMines(options, errors);
            ValidateProductions(options, errors);
            ValidateVeins(options, errors);
            ValidateCartUpgrades(options, errors);
            ValidateWorkshop(options, errors);
            ValidatePotions(options, errors);
            ValidateCollection(options, errors);
            ValidateCombat(options, errors);
            ValidateOres(options, errors);

            if (options.Explore.MaxEnergy <= 0) errors.Add("Explore.MaxEnergy deve ser maior que 0.");
            if (options.Explore.SecondsPerPoint <= 0) errors.Add("Explore.SecondsPerPoint deve ser maior que 0.");

            ValidateDeposits(options, errors);
            ValidateIncursions(options, errors);
            ValidateSkillRequirements(options, errors);

            if (options.Daily.ResetHourUtc is < 0 or > 23) errors.Add("Daily.ResetHourUtc deve ficar entre 0 e 23.");
            if (options.Daily.MissionsPerDay is < 1 or > 7) errors.Add("Daily.MissionsPerDay deve ficar entre 1 e 7.");
            if (options.Daily.Chest.Xp < 0 || options.Daily.Chest.Quartz < 0) errors.Add("Daily.Chest não pode ter valores negativos.");
            if (options.Daily.Streak.CycleDays < 1) errors.Add("Daily.Streak.CycleDays deve ser pelo menos 1.");
            if (options.Daily.Streak.QuartzPerDay < 0) errors.Add("Daily.Streak.QuartzPerDay não pode ser negativo.");
            if (options.Daily.Streak.CycleBonusMultiplier < 1) errors.Add("Daily.Streak.CycleBonusMultiplier deve ser pelo menos 1.");

            return errors.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(errors);
        }

        private static void ValidateVeins(GameBalanceOptions options, List<string> errors)
        {
            VeinsOptions veins = options.Veins;

            if (veins.Capacity <= 0) errors.Add("Veins.Capacity deve ser maior que 0.");
            if (veins.RecoveryDays <= 0) errors.Add("Veins.RecoveryDays deve ser maior que 0.");
            if (veins.MaxFeePercent is < 0 or > 100) errors.Add("Veins.MaxFeePercent deve ficar entre 0 e 100.");
            if (veins.DefaultFeePercent < 0 || veins.DefaultFeePercent > veins.MaxFeePercent) errors.Add("Veins.DefaultFeePercent deve ficar entre 0 e MaxFeePercent.");
            if (veins.ReopenPercent is not (> 0 and <= 1)) errors.Add("Veins.ReopenPercent deve ser maior que 0 e no máximo 1.");
            if (veins.VacancyHours <= 0) errors.Add("Veins.VacancyHours deve ser maior que 0.");
            if (veins.MaxItems <= 0) errors.Add("Veins.MaxItems deve ser maior que 0.");
            if (!options.Productions.Any(p => p.Focus == veins.AbandonedProduction)) errors.Add($"Veins.AbandonedProduction: {veins.AbandonedProduction} não existe em Productions.");

            int previous = veins.Capacity, level = 0;
            foreach (VeinUpgradeOptions upgrade in options.VeinUpgrades.OrderBy(u => u.Level))
            {
                if (upgrade.Level != ++level) errors.Add($"VeinUpgrades: os níveis devem ir de 1 a {options.VeinUpgrades.Count} sem repetir nem pular (encontrado {upgrade.Level}).");
                if (upgrade.Capacity <= previous) errors.Add($"VeinUpgrades[{upgrade.Level}]: Capacity deve ser maior que a do nível anterior.");
                if (upgrade.Cost.Any(c => c.Quantity <= 0)) errors.Add($"VeinUpgrades[{upgrade.Level}]: toda Quantity de Cost deve ser maior que 0.");
                previous = upgrade.Capacity;
            }
        }

        private static void ValidateMines(GameBalanceOptions options, List<string> errors)
        {
            if (options.Mines.Count == 0) errors.Add("Mines não pode ser vazio.");
            if (!options.Mines.Any(m => m.MineNumber == 1)) errors.Add("A mina inicial (MineNumber 1) precisa estar configurada.");

            foreach (var duplicated in options.Mines.GroupBy(m => m.MineNumber).Where(g => g.Count() > 1))
                errors.Add($"MineNumber {duplicated.Key} está repetido em Mines.");

            foreach (MineOptions mine in options.Mines)
            {
                string at = $"Mines[{mine.MineNumber}]";

                if (mine.MineNumber < 1) errors.Add($"{at}: MineNumber deve ser maior que 0.");
                if (mine.CartCapacity <= 0) errors.Add($"{at}: CartCapacity deve ser maior que 0.");
                if (mine.OresPerMinute < 0) errors.Add($"{at}: OresPerMinute não pode ser negativo.");

                if (mine.UnlockCost.Any(c => c.Quantity <= 0)) errors.Add($"{at}: toda Quantity de UnlockCost deve ser maior que 0.");
            }
        }

        /// <summary>Os níveis vão de 1 a N sem buracos e a capacidade sempre cresce de um nível para o outro.</summary>
        private static void ValidateCartUpgrades(GameBalanceOptions options, List<string> errors)
        {
            List<CartUpgradeOptions> upgrades = options.CartUpgrades.OrderBy(u => u.Level).ToList();

            for (int i = 0; i < upgrades.Count; i++)
            {
                CartUpgradeOptions upgrade = upgrades[i];

                if (upgrade.Level != i + 1) errors.Add($"CartUpgrades: os níveis devem ir de 1 a {upgrades.Count} sem repetir nem pular (encontrado {upgrade.Level}).");
                if (upgrade.Capacity <= 0) errors.Add($"CartUpgrades[{upgrade.Level}]: Capacity deve ser maior que 0.");
                if (i > 0 && upgrade.Capacity <= upgrades[i - 1].Capacity) errors.Add($"CartUpgrades[{upgrade.Level}]: Capacity deve ser maior que a do nível anterior.");
                if (upgrade.Cost.Any(c => c.Quantity <= 0)) errors.Add($"CartUpgrades[{upgrade.Level}]: toda Quantity de Cost deve ser maior que 0.");
            }
        }

        /// <summary>Todo acabamento possível (Raw e os da oficina) tem exatamente uma recompensa, sem valores negativos.</summary>
        private static void ValidateCollection(GameBalanceOptions options, List<string> errors)
        {
            CollectionOptions collection = options.Collection;

            foreach (ItemStage stage in options.Workshop.Select(s => s.Stage).Append(ItemStage.Raw).Distinct())
                if (collection.Stages.Count(s => s.Stage == stage) != 1) errors.Add($"Collection.Stages: deve haver exatamente uma recompensa para {stage}.");

            if (collection.Stages.Any(r => r.Xp < 0 || r.Quartz < 0)) errors.Add("Collection: as recompensas não podem ter valores negativos.");
        }

        /// <summary>Os níveis vão de 1 a N sem buracos e cada nível produz o estágio de mesmo número (1 = Polished, 2 = Faceted).</summary>
        private static void ValidateWorkshop(GameBalanceOptions options, List<string> errors)
        {
            List<WorkshopStepOptions> steps = options.Workshop.OrderBy(s => s.Level).ToList();

            for (int i = 0; i < steps.Count; i++)
            {
                WorkshopStepOptions step = steps[i];
                string at = $"Workshop[{step.Level}]";

                if (step.Level != i + 1) errors.Add($"Workshop: os níveis devem ir de 1 a {steps.Count} sem repetir nem pular (encontrado {step.Level}).");
                if (step.Stage == ItemStage.Raw || (int)step.Stage != step.Level) errors.Add($"{at}: Stage deve ser o estágio de mesmo número do nível (1 = Polished, 2 = Faceted).");
                if (step.InputQuantity <= 0) errors.Add($"{at}: InputQuantity deve ser maior que 0.");
                if (step.Cost.Any(c => c.Quantity <= 0)) errors.Add($"{at}: toda Quantity de Cost deve ser maior que 0.");
            }
        }

        /// <summary>Uma receita por nível, de 1 a N sem buracos; cada uma mistura pelo menos 2 minérios e recupera alguma energia.</summary>
        private static void ValidatePotions(GameBalanceOptions options, List<string> errors)
        {
            if (options.Potions.UsesPerBarPerDay < 1) errors.Add("Potions.UsesPerBarPerDay deve ser pelo menos 1.");

            List<PotionRecipeOptions> recipes = options.Potions.Recipes.OrderBy(r => r.Level).ToList();
            foreach (var duplicated in recipes.GroupBy(r => r.Type).Where(g => g.Count() > 1))
                errors.Add($"A poção {duplicated.Key} está repetida em Potions.Recipes.");

            for (int i = 0; i < recipes.Count; i++)
            {
                PotionRecipeOptions recipe = recipes[i];
                string at = $"Potions[{recipe.Type}]";

                if (!Enum.IsDefined(recipe.Type)) errors.Add($"{at}: poção inexistente.");
                if (recipe.Level != i + 1) errors.Add($"Potions: os níveis devem ir de 1 a {recipes.Count} sem repetir nem pular (encontrado {recipe.Level}).");
                if (recipe.Energy < 0 || recipe.ExploreEnergy < 0) errors.Add($"{at}: a energia recuperada não pode ser negativa.");
                if (recipe.Energy <= 0 && recipe.ExploreEnergy <= 0) errors.Add($"{at}: a poção precisa recuperar alguma energia.");
                if (recipe.Cost.Any(c => c.Quantity <= 0)) errors.Add($"{at}: toda Quantity de Cost deve ser maior que 0.");
                if (recipe.Cost.Count < 2 || recipe.Cost.Select(c => c.Ore).Distinct().Count() != recipe.Cost.Count)
                    errors.Add($"{at}: Cost precisa de pelo menos 2 minérios diferentes, sem repetir.");
            }
        }

        /// <summary>A matriz não repete pares, não usa Neutral e não tem multiplicador negativo (0 = imune).</summary>
        private static void ValidateCombat(GameBalanceOptions options, List<string> errors)
        {
            foreach (EffectivenessOptions e in options.Combat.Effectiveness)
            {
                string at = $"Combat.Effectiveness[{e.Attacker} x {e.Defender}]";

                if (e.Attacker == Element.Neutral || e.Defender == Element.Neutral) errors.Add($"{at}: Neutral não entra na matriz (só o quartzo é neutro e ele não luta).");
                if (e.Multiplier < 0) errors.Add($"{at}: Multiplier não pode ser negativo (use 0 para imune).");
            }

            if (options.Combat.EnergyPerCounterPoint <= 0) errors.Add("Combat.EnergyPerCounterPoint deve ser maior que 0.");

            foreach (var duplicated in options.Combat.Effectiveness.GroupBy(e => (e.Attacker, e.Defender)).Where(g => g.Count() > 1))
                errors.Add($"Combat.Effectiveness: o par {duplicated.Key.Attacker} x {duplicated.Key.Defender} está repetido.");
        }

        /// <summary>
        /// Todo OreType tem exatamente uma entrada (esquecer uma ao criar um minério novo falha na subida). Só o Quartz é a moeda.
        /// Quem não é moeda precisa de ataque para Polished e Faceted; gema precisa de elemento; o elemento precisa estar no ciclo.
        /// </summary>
        private static void ValidateOres(GameBalanceOptions options, List<string> errors)
        {
            foreach (var duplicated in options.Ores.GroupBy(o => o.Ore).Where(g => g.Count() > 1))
                errors.Add($"Ores: {duplicated.Key} está repetido.");

            foreach (OreType ore in Enum.GetValues<OreType>())
                if (!options.Ores.Any(o => o.Ore == ore))
                    errors.Add($"Ores: falta a entrada de {ore} (todo minério do jogo precisa estar no catálogo).");

            OreOptions? quartz = options.Ores.FirstOrDefault(o => o.Ore == OreType.Quartz);
            if (quartz is not null && quartz.Kind != OreKind.Currency) errors.Add("Ores: Quartz deve ser do tipo Currency (a moeda).");
            if (options.Ores.Count(o => o.Kind == OreKind.Currency) > 1) errors.Add("Ores: só pode haver uma moeda (Currency).");

            foreach (OreOptions ore in options.Ores)
            {
                string at = $"Ores[{ore.Ore}]";

                if (ore.Kind == OreKind.Currency)
                {
                    if (ore.Element != Element.Neutral) errors.Add($"{at}: a moeda não tem elemento.");
                    if (ore.Craftable) errors.Add($"{at}: a moeda não pode ser lapidada (Craftable).");
                    if (ore.Attack.Count > 0) errors.Add($"{at}: a moeda não ataca.");
                    if (ore.Defense.Count > 0) errors.Add($"{at}: a moeda não defende.");
                    continue;
                }

                if (ore.Attack.ContainsKey(ItemStage.Raw)) errors.Add($"{at}: o estágio Raw não ataca (só Polished e Faceted).");
                if (ore.Defense.ContainsKey(ItemStage.Raw)) errors.Add($"{at}: o estágio Raw não defende (só Polished e Faceted).");

                foreach (ItemStage stage in new[] { ItemStage.Polished, ItemStage.Faceted })
                {
                    if (!ore.Attack.TryGetValue(stage, out int attack) || attack <= 0)
                        errors.Add($"{at}: Attack precisa de um valor maior que 0 para {stage}.");
                    if (!ore.Defense.TryGetValue(stage, out int defense) || defense <= 0)
                        errors.Add($"{at}: Defense precisa de um valor maior que 0 para {stage}.");
                }

                // só o quartzo é neutro; todo outro minério tem elemento, e o elemento precisa existir na matriz (como atacante ou defensor)
                if (ore.Element == Element.Neutral)
                    errors.Add($"{at}: só o quartzo (moeda) pode ser Neutral; todo outro minério precisa de um elemento.");
                else if (!options.Combat.Effectiveness.Any(e => e.Attacker == ore.Element || e.Defender == ore.Element))
                    errors.Add($"{at}: o elemento {ore.Element} precisa aparecer em Combat.Effectiveness.");
            }
        }

        /// <summary>
        /// Depósitos: faixas (raridades) de 1 a N sem buracos, cada uma com ao menos um minério; os minérios de depósito precisam de
        /// valores válidos e a moeda não pode ser prêmio (um depósito que paga quartzo cria um laço, já que a munição custa quartzo).
        /// </summary>
        private static void ValidateDeposits(GameBalanceOptions options, List<string> errors)
        {
            DepositsOptions deposits = options.Deposits;

            if (deposits.Slots < 1) errors.Add("Deposits.Slots deve ser pelo menos 1.");
            if (deposits.MaxOpen < 1) errors.Add("Deposits.MaxOpen deve ser pelo menos 1.");
            if (deposits.PrizePerDefense <= 0) errors.Add("Deposits.PrizePerDefense deve ser maior que 0.");
            if (deposits.MaxAttackStacks < 1) errors.Add("Deposits.MaxAttackStacks deve ser pelo menos 1.");

            if (deposits.Reroll.FreePerWeek < 0) errors.Add("Deposits.Reroll.FreePerWeek não pode ser negativo.");
            if (deposits.Reroll.Cost.Quantity <= 0) errors.Add("Deposits.Reroll.Cost.Quantity deve ser maior que 0.");
            if (deposits.Reroll.CostMultiplier < 1) errors.Add("Deposits.Reroll.CostMultiplier deve ser pelo menos 1.");
            if (options.Ores.FirstOrDefault(o => o.Ore == deposits.Reroll.Cost.Ore)?.Kind != OreKind.Currency)
                errors.Add("Deposits.Reroll.Cost deve ser cobrado na moeda (Quartz).");

            if (deposits.Regen.StepHours < 1) errors.Add("Deposits.Regen.StepHours deve ser pelo menos 1.");
            if (deposits.Regen.PercentPerStep is < 0 or > 1) errors.Add("Deposits.Regen.PercentPerStep deve ficar entre 0 e 1.");
            if (deposits.Regen.MaxPercent is < 0 or > 1) errors.Add("Deposits.Regen.MaxPercent deve ficar entre 0 e 1.");

            if (deposits.Tiers.Count == 0) errors.Add("Deposits.Tiers não pode ser vazio.");

            List<DepositTierOptions> tiers = deposits.Tiers.OrderBy(t => t.Tier).ToList();
            for (int i = 0; i < tiers.Count; i++)
            {
                DepositTierOptions tier = tiers[i];
                string at = $"Deposits.Tiers[{tier.Tier}]";

                if (tier.Tier != i + 1) errors.Add($"Deposits.Tiers: as faixas devem ir de 1 a {tiers.Count} sem repetir nem pular (encontrado {tier.Tier}).");
                if (string.IsNullOrWhiteSpace(tier.Name)) errors.Add($"{at}: Name é obrigatório.");
                if (tier.Defense <= 0) errors.Add($"{at}: Defense deve ser maior que 0.");
                if (tier.DefenseVariance is < 0 or >= 1) errors.Add($"{at}: DefenseVariance deve ficar entre 0 (inclusive) e 1 (exclusive).");
                if (tier.CounterRatio is <= 0 or > 5) errors.Add($"{at}: CounterRatio deve ficar entre 0 (exclusive) e 5 (o contra-ataque já existe na faixa mais fácil).");

                if (!options.Ores.Any(o => o.Deposit?.Tier == tier.Tier))
                    errors.Add($"{at}: nenhum minério do catálogo aparece nesta faixa (Ores[].Deposit.Tier).");
            }

            foreach (OreOptions ore in options.Ores.Where(o => o.Deposit is not null))
            {
                OreDepositOptions deposit = ore.Deposit!;
                string at = $"Ores[{ore.Ore}].Deposit";

                if (ore.Kind == OreKind.Currency) errors.Add($"{at}: a moeda ({ore.Ore}) não pode ser prêmio de depósito (criaria um laço de quartzo).");
                if (!tiers.Any(t => t.Tier == deposit.Tier)) errors.Add($"{at}: a faixa {deposit.Tier} não existe em Deposits.Tiers.");
                if (deposit.Weight <= 0) errors.Add($"{at}: Weight deve ser maior que 0.");
                if (deposit.Value <= 0) errors.Add($"{at}: Value deve ser maior que 0.");
                if (deposit.UnitsPerEnergy < 1) errors.Add($"{at}: UnitsPerEnergy deve ser pelo menos 1.");
                if (deposit.XpPerEnergy < 0) errors.Add($"{at}: XpPerEnergy não pode ser negativo.");
            }
        }

        /// <summary>
        /// Incursões: rotas de 1 a N sem buracos, com câmaras, tempo e custo válidos, e ao menos um minério da raridade máxima de cada rota
        /// (a última câmara sorteia só entre eles). Os exclusivos têm bloco Incursion no lugar de Deposit. A moeda não pode ter nenhum dos dois.
        /// </summary>
        private static void ValidateIncursions(GameBalanceOptions options, List<string> errors)
        {
            IncursionsOptions incursions = options.Incursions;

            if (incursions.PrizePerDefense <= 0) errors.Add("Incursions.PrizePerDefense deve ser maior que 0.");
            if (incursions.QuartzPerCounterPoint < 0) errors.Add("Incursions.QuartzPerCounterPoint não pode ser negativo.");
            if (incursions.MaxStacks < 1) errors.Add("Incursions.MaxStacks deve ser pelo menos 1.");
            if (incursions.Capacity.Base < 1) errors.Add("Incursions.Capacity.Base deve ser pelo menos 1.");
            if (incursions.Capacity.PerLevel < 0) errors.Add("Incursions.Capacity.PerLevel não pode ser negativo.");
            if (incursions.Capacity.MaxLevel < 0) errors.Add("Incursions.Capacity.MaxLevel não pode ser negativo.");
            if (incursions.World.MaxItems < 1) errors.Add("Incursions.World.MaxItems deve ser pelo menos 1.");
            if (incursions.World.ReturnedHours < 1) errors.Add("Incursions.World.ReturnedHours deve ser pelo menos 1.");
            if (incursions.Routes.Count == 0) errors.Add("Incursions.Routes não pode ser vazio.");

            List<IncursionRouteOptions> routes = incursions.Routes.OrderBy(r => r.Route).ToList();
            for (int i = 0; i < routes.Count; i++)
            {
                IncursionRouteOptions route = routes[i];
                string at = $"Incursions.Routes[{route.Route}]";

                if (route.Route != i + 1) errors.Add($"Incursions.Routes: as rotas devem ir de 1 a {routes.Count} sem repetir nem pular (encontrada {route.Route}).");
                if (string.IsNullOrWhiteSpace(route.Name)) errors.Add($"{at}: Name é obrigatório.");
                if (route.ChamberMinutes < 1) errors.Add($"{at}: ChamberMinutes deve ser pelo menos 1.");
                if (route.FuelPerChamber < 1) errors.Add($"{at}: FuelPerChamber deve ser pelo menos 1.");
                if (route.CounterRatio < 0) errors.Add($"{at}: CounterRatio não pode ser negativo.");
                if (route.XpPerChamber < 0) errors.Add($"{at}: XpPerChamber não pode ser negativo.");
                if (route.Defenses.Count == 0) errors.Add($"{at}: Defenses não pode ser vazio.");
                if (route.Defenses.Any(d => d < 1)) errors.Add($"{at}: toda defesa deve ser pelo menos 1.");
                if (!options.Deposits.Tiers.Any(t => t.Tier == route.MaxTier)) errors.Add($"{at}: MaxTier {route.MaxTier} não existe em Deposits.Tiers.");
                if (!options.Ores.Any(o => (o.Incursion ?? o.Deposit)?.Tier == route.MaxTier)) errors.Add($"{at}: nenhum minério tem a raridade {route.MaxTier} (Tier em Ores[].Incursion ou Ores[].Deposit).");
            }

            foreach (OreOptions ore in options.Ores.Where(o => o.Incursion is not null))
            {
                OreDrawOptions draw = ore.Incursion!;
                string at = $"Ores[{ore.Ore}].Incursion";

                if (ore.Kind != OreKind.Exclusive) errors.Add($"{at}: só um minério Exclusive pode ser exclusivo das incursões.");
                if (ore.Deposit is not null) errors.Add($"{at}: o minério já tem Deposit, que vale também para as incursões; use só um dos dois.");
                if (!options.Deposits.Tiers.Any(t => t.Tier == draw.Tier)) errors.Add($"{at}: a faixa {draw.Tier} não existe em Deposits.Tiers.");
                if (draw.Weight <= 0) errors.Add($"{at}: Weight deve ser maior que 0.");
                if (draw.Value <= 0) errors.Add($"{at}: Value deve ser maior que 0.");
            }
        }

        /// <summary>
        /// Pré-requisitos de skill: níveis sem repetir, dentro do máximo da skill (quando o máximo vem da configuração), nível do jogador
        /// não negativo e a skill exigida diferente da própria e com nível maior que 0.
        /// </summary>
        private static void ValidateSkillRequirements(GameBalanceOptions options, List<string> errors)
        {
            foreach (var duplicated in options.SkillRequirements.GroupBy(r => (r.Skill, r.Level)).Where(g => g.Count() > 1))
                errors.Add($"SkillRequirements: {duplicated.Key.Skill} nível {duplicated.Key.Level} está repetido.");

            foreach (SkillRequirementOptions requirement in options.SkillRequirements)
            {
                string at = $"SkillRequirements[{requirement.Skill} {requirement.Level}]";

                if (!Enum.IsDefined(requirement.Skill)) errors.Add($"{at}: skill inexistente.");
                if (requirement.Level < 1) errors.Add($"{at}: Level deve ser pelo menos 1.");
                if (requirement.MinPlayerLevel < 0) errors.Add($"{at}: MinPlayerLevel não pode ser negativo.");

                int? max = requirement.Skill switch
                {
                    SkillType.Workshop => options.Workshop.Select(s => s.Level).DefaultIfEmpty(0).Max(),
                    SkillType.Deposits => options.Deposits.Tiers.Select(t => t.Tier).DefaultIfEmpty(0).Max(),
                    SkillType.CartCapacity => options.CartUpgrades.Select(u => u.Level).DefaultIfEmpty(0).Max(),
                    SkillType.MineSlots => options.MineSlots.MaxLevel,
                    SkillType.DoubleDrop => options.DoubleDrop.MaxLevel,
                    SkillType.GemAttack => options.GemAttack.MaxLevel,
                    SkillType.MaxEnergy => options.MaxEnergySkill.MaxLevel,
                    SkillType.MaxExploreEnergy => options.MaxExploreEnergySkill.MaxLevel,
                    SkillType.Alchemy => options.Potions.Recipes.Select(r => r.Level).DefaultIfEmpty(0).Max(),
                    SkillType.Incursions => options.Incursions.Routes.Select(r => r.Route).DefaultIfEmpty(0).Max(),
                    SkillType.GolemCapacity => options.Incursions.Capacity.MaxLevel,
                    SkillType.VeinCapacity => options.VeinUpgrades.Select(u => u.Level).DefaultIfEmpty(0).Max(),
                    _ => null,
                };
                if (max is { } limit && requirement.Level > limit) errors.Add($"{at}: o nível passa do máximo da skill ({limit}).");

                if (requirement.RequiresSkill is { } required)
                {
                    if (required == requirement.Skill) errors.Add($"{at}: uma skill não pode exigir ela mesma.");
                    if (requirement.RequiresSkillLevel < 1) errors.Add($"{at}: RequiresSkillLevel deve ser pelo menos 1 quando há RequiresSkill.");
                }
                else if (requirement.RequiresSkillLevel != 0)
                {
                    errors.Add($"{at}: RequiresSkillLevel só vale com RequiresSkill.");
                }
            }
        }

        /// <summary>Toda mina nasce produzindo Quartzo; as demais produções (gemas) são opções que o jogador compra por mina.</summary>
        private static void ValidateProductions(GameBalanceOptions options, List<string> errors)
        {
            if (options.Productions.Count == 0) errors.Add("Productions não pode ser vazio.");
            if (!options.Productions.Any(p => p.Focus == OreType.Quartz)) errors.Add("A produção Quartz (padrão de toda mina) precisa estar configurada.");

            foreach (var duplicated in options.Productions.GroupBy(p => p.Focus).Where(g => g.Count() > 1))
                errors.Add($"A produção {duplicated.Key} está repetida em Productions.");

            foreach (ProductionOptions production in options.Productions)
            {
                string at = $"Productions[{production.Focus}]";

                if (production.Drops.Count == 0) errors.Add($"{at}: Drops não pode ser vazio.");
                if (production.Drops.Any(d => d.Chance <= 0)) errors.Add($"{at}: toda Chance de Drops deve ser maior que 0.");
                if (production.Drops.Any(d => d.Xp < 0)) errors.Add($"{at}: Xp de Drops não pode ser negativo.");
                if (production.Drops.Count > 0 && !production.Drops.Any(d => d.Ore == production.Focus))
                    errors.Add($"{at}: os Drops precisam incluir o próprio minério da produção.");

                if (production.SwitchCost.Any(c => c.Quantity <= 0)) errors.Add($"{at}: toda Quantity de SwitchCost deve ser maior que 0.");
                if (options.Ores.FirstOrDefault(o => o.Ore == production.Focus)?.Kind == OreKind.Exclusive)
                    errors.Add($"{at}: um minério exclusivo (de depósito) não pode ser o tipo de produção de uma mina.");
            }
        }
    }
}
