using Shards.Model.Config;
using Shards.Model.DTO;
using Shards.Model.Res;
using Shards.Model.Rules;

namespace Shards.Service
{
    /// <summary>Converte as entidades do jogo nas respostas da API. Reutilizado por todos os endpoints.</summary>
    public class ShardsMapper(GameRules rules)
    {
        public PlayerRes ToPlayerRes(PlayerDTO player)
        {
            // a barra de exploração sai regenerada até agora (função pura, sem gravar): as respostas de ação nunca trazem valor velho
            EnergyState explore = rules.RegenerateExploreEnergy(player);

            return new()
            {
                PublicId = player.PublicId,
                Name = player.PublicName,
                Nickname = player.Nickname,
                Level = player.Level,
                Experience = player.Experience,
                ExperienceToNextLevel = rules.XpToNextLevel(player.Level, player.Experience),
                SkillPoints = player.SkillPoints,
                Energy = player.Energy,
                MaxEnergy = player.MaxEnergy,
                SecondsPerEnergy = rules.Balance.Energy.SecondsPerPoint,
                NextEnergyAtUtc = rules.NextEnergyAtUtc(player.Energy, player.MaxEnergy, player.LastEnergyUpdateUtc, rules.Balance.Energy.SecondsPerPoint),
                ExploreEnergy = explore.Energy,
                ExploreMaxEnergy = player.ExploreMaxEnergy,
                ExploreSecondsPerEnergy = rules.Balance.Explore.SecondsPerPoint,
                NextExploreEnergyAtUtc = rules.NextEnergyAtUtc(explore.Energy, player.ExploreMaxEnergy, explore.LastUpdateUtc, rules.Balance.Explore.SecondsPerPoint),
            };
        }

        /// <summary>Todas as skills do jogo, com nível 0 para as que o jogador ainda não tem.</summary>
        public List<SkillRes> ToSkillsRes(IEnumerable<PlayerSkillDTO> skills, PlayerDTO player)
        {
            Dictionary<SkillType, int> owned = skills.ToDictionary(s => s.SkillType, s => s.Level);

            return Enum.GetValues<SkillType>()
                .Select(type =>
                {
                    int level = owned.GetValueOrDefault(type);
                    int max = rules.MaxSkillLevel(type);
                    SkillRequirementOptions? next = level < max ? rules.RequirementFor(type, level + 1) : null;

                    return new SkillRes
                    {
                        Type = type,
                        Level = level,
                        MaxLevel = max,
                        PointsPerLevel = type switch
                        {
                            SkillType.MaxEnergy => rules.Balance.MaxEnergySkill.PointsPerLevel,
                            SkillType.MaxExploreEnergy => rules.Balance.MaxExploreEnergySkill.PointsPerLevel,
                            _ => null,
                        },
                        NextRequirement = next is null ? null : new SkillRequirementRes
                        {
                            MinPlayerLevel = next.MinPlayerLevel,
                            RequiresSkill = next.RequiresSkill,
                            RequiresSkillLevel = next.RequiresSkillLevel,
                            Met = GameRules.RequirementMet(next, player.Level, owned),
                        },
                    };
                })
                .ToList();
        }

        /// <summary>Só os minérios brutos que o jogador possui (quantidade maior que zero), em ordem de tipo. Os demais estágios saem em GET /inventory.</summary>
        public List<OreAmountRes> ToInventoryRes(IEnumerable<InventoryItemDTO> inventory) =>
            inventory
                .Where(i => i.Stage == ItemStage.Raw && i.Quantity > 0)
                .OrderBy(i => i.OreType)
                .Select(i => new OreAmountRes { OreType = i.OreType, Quantity = i.Quantity })
                .ToList();

        /// <summary>Inventário completo (todos os estágios), só com quantidade maior que zero, ordenado por minério e depois por estágio.</summary>
        public InventoryRes ToInventoryDetailRes(IEnumerable<InventoryItemDTO> inventory) => new()
        {
            Items = inventory
                .Where(i => i.Quantity > 0)
                .OrderBy(i => i.OreType)
                .ThenBy(i => i.Stage)
                .Select(i => new InventoryItemRes { OreType = i.OreType, Stage = i.Stage, Quantity = i.Quantity })
                .ToList(),
        };

        /// <summary>Saldo em minério bruto por tipo: é o que paga os custos do jogo.</summary>
        private static Dictionary<OreType, int> RawBalance(IEnumerable<InventoryItemDTO> inventory) =>
            inventory.Where(i => i.Stage == ItemStage.Raw).ToDictionary(i => i.OreType, i => i.Quantity);

        public MineStateRes ToMineStateRes(MineDTO mine) => new()
        {
            MineNumber = mine.MineNumber,
            Name = mine.Name,
            Production = mine.ProductionType,
            CartLevel = mine.CartLevel,
            CartCapacity = mine.CartCapacity,
            CartAmount = rules.CartAmount(mine.CartCapacity, mine.OresPerMinute, mine.LastCartCollectionUtc, mine.StoredAmount),
            CartFullAtUtc = rules.CartFullAtUtc(mine.CartCapacity, mine.OresPerMinute, mine.LastCartCollectionUtc, mine.StoredAmount),
            OresPerMinute = mine.OresPerMinute,
            Vein = ToOwnVeinRes(mine.Vein),
        };

        /// <summary>Como os outros jogadores veem este: sem ids internos.</summary>
        public static WorldPlayerRes ToWorldPlayerRes(PlayerDTO player) =>
            new() { PublicId = player.PublicId, Name = player.PublicName, Level = player.Level, IsBot = player.IsBot };

        /// <summary>Uma mina sem a linha do veio vale como cheia e livre: é como a linha nasce.</summary>
        private OwnVeinRes ToOwnVeinRes(MineVeinDTO? row)
        {
            MineVeinDTO vein = row ?? rules.NewVein();

            return new OwnVeinRes
            {
                Remaining = rules.VeinRemaining(vein),
                Capacity = vein.Capacity,
                Level = vein.Level,
                FeePercent = vein.FeePercent,
                Fee = ToOreAmountsRes(vein.FeeOres),
                Occupant = vein.Occupant is { } occupant && rules.IsVeinOccupied(vein) ? ToWorldPlayerRes(occupant) : null,
            };
        }

        /// <summary>Minérios por tipo, sempre na ordem de OreType.</summary>
        public static List<OreAmountRes> ToOreAmountsRes(IEnumerable<KeyValuePair<OreType, int>> ores) =>
            ores.OrderBy(o => o.Key).Select(o => new OreAmountRes { OreType = o.Key, Quantity = o.Value }).ToList();

        /// <summary>A mina ocupada pelo jogador; nula sem ocupação ou com a vaga vencida. Precisa de Mine e Owner carregados.</summary>
        public VeinRes? ToVeinRes(MineVeinDTO? vein) => vein is null || !rules.IsVeinOccupied(vein) ? null : new()
        {
            Owner = ToWorldPlayerRes(vein.Mine!.Owner!),
            MineNumber = vein.Mine.MineNumber,
            OreType = vein.OccupantOre!.Value,
            Remaining = rules.VeinRemaining(vein),
            Capacity = vein.Capacity,
            FeePercent = vein.OccupantFee ?? 0,
            OccupiedAtUtc = vein.OccupiedAtUtc!.Value,
            ExpiresAtUtc = rules.VeinExpiresAtUtc(vein)!.Value,
        };

        public AvailableVeinRes ToAvailableVeinRes(OpenVein open) => new()
        {
            Owner = ToWorldPlayerRes(open.Vein.Mine!.Owner!),
            MineNumber = open.Vein.Mine.MineNumber,
            OreType = open.Vein.Mine.ProductionType,
            Remaining = open.Remaining,
            Capacity = open.Vein.Capacity,
            FeePercent = open.Vein.FeePercent,
        };

        public MissionRes ToMissionRes(PlayerMissionDTO mission)
        {
            MissionDefinition definition = MissionCatalog.Get(mission.MissionType);

            return new MissionRes
            {
                Type = mission.MissionType,
                Name = definition.Name,
                Description = definition.Description,
                Status = mission.Status,
                Progress = mission.Progress,
                Goal = definition.Goal,
                Reward = new MissionRewardRes
                {
                    Xp = definition.Reward.Xp,
                    Ores = definition.Reward.Ores.Select(o => new OreAmountRes { OreType = o.Ore, Quantity = o.Quantity }).ToList(),
                },
            };
        }

        /// <summary>Missões visíveis: ativas, ou concluídas ainda não resgatadas, na ordem do catálogo.</summary>
        public List<MissionRes> ToVisibleMissionsRes(IEnumerable<PlayerMissionDTO> missions) =>
            missions
                .Where(m => m.Status != MissionStatus.Claimed)
                .OrderBy(m => m.MissionType)
                .Select(ToMissionRes)
                .ToList();

        /// <summary>Próxima mina à venda (depois da maior que o jogador possui); nulo se não houver.</summary>
        public NextMineRes? ToNextMineRes(IReadOnlyCollection<MineDTO> mines, IEnumerable<InventoryItemDTO> inventory, IEnumerable<PlayerSkillDTO> skills)
        {
            int highestOwned = mines.Select(m => m.MineNumber).DefaultIfEmpty(0).Max();

            var next = rules.GetNextMine(highestOwned);
            if (next is null) return null;

            Dictionary<OreType, int> owned = RawBalance(inventory);

            return new NextMineRes
            {
                MineNumber = next.MineNumber,
                Cost = next.UnlockCost.Select(c => new OreAmountRes { OreType = c.Ore, Quantity = c.Quantity }).ToList(),
                CanAfford = next.UnlockCost.All(c => owned.GetValueOrDefault(c.Ore) >= c.Quantity),
                HasSlot = mines.Count < rules.MineSlotsFor(SkillLevel(skills, SkillType.MineSlots)),
            };
        }

        private static int SkillLevel(IEnumerable<PlayerSkillDTO> skills, SkillType type) =>
            skills.Where(s => s.SkillType == type).Select(s => s.Level).FirstOrDefault();

        /// <summary>Espaços de mina: o total é o maior entre o que a skill libera e as minas que o jogador já tem.</summary>
        public MineSlotsRes ToMineSlotsRes(IReadOnlyCollection<MineDTO> mines, IEnumerable<PlayerSkillDTO> skills) => new()
        {
            Used = mines.Count,
            Total = Math.Max(rules.MineSlotsFor(SkillLevel(skills, SkillType.MineSlots)), mines.Count),
        };

        /// <summary>Por mina: o nível do vagonete e a próxima melhoria (nula no nível máximo).</summary>
        public List<MineCartUpgradeRes> ToCartUpgradesRes(IEnumerable<MineDTO> mines, IEnumerable<InventoryItemDTO> inventory, IEnumerable<PlayerSkillDTO> skills)
        {
            Dictionary<OreType, int> owned = RawBalance(inventory);
            int skillLevel = SkillLevel(skills, SkillType.CartCapacity);

            return mines.OrderBy(m => m.MineNumber).Select(mine =>
            {
                CartUpgradeOptions? next = rules.NextCartUpgrade(mine.CartLevel);

                return new MineCartUpgradeRes
                {
                    MineNumber = mine.MineNumber,
                    CartLevel = mine.CartLevel,
                    Next = next is null ? null : ToNextUpgradeRes(next.Level, next.Capacity, next.Cost, owned, skillLevel),
                };
            }).ToList();
        }

        /// <summary>Por mina: o nível do veio e a próxima ampliação (nula no nível máximo).</summary>
        public List<MineVeinUpgradeRes> ToVeinUpgradesRes(IEnumerable<MineDTO> mines, IEnumerable<InventoryItemDTO> inventory, IEnumerable<PlayerSkillDTO> skills)
        {
            Dictionary<OreType, int> owned = RawBalance(inventory);
            int skillLevel = SkillLevel(skills, SkillType.VeinCapacity);

            return mines.OrderBy(m => m.MineNumber).Select(mine =>
            {
                int level = mine.Vein?.Level ?? 0;
                VeinUpgradeOptions? next = rules.NextVeinUpgrade(level);

                return new MineVeinUpgradeRes
                {
                    MineNumber = mine.MineNumber,
                    VeinLevel = level,
                    Next = next is null ? null : ToNextUpgradeRes(next.Level, next.Capacity, next.Cost, owned, skillLevel),
                };
            }).ToList();
        }

        private static NextCartUpgradeRes ToNextUpgradeRes(int level, int capacity, List<OreAmount> cost, Dictionary<OreType, int> owned, int skillLevel) => new()
        {
            Level = level,
            Capacity = capacity,
            Cost = cost.Select(c => new OreAmountRes { OreType = c.Ore, Quantity = c.Quantity }).ToList(),
            CanAfford = cost.All(c => owned.GetValueOrDefault(c.Ore) >= c.Quantity),
            SkillAllows = level <= skillLevel,
        };

        /// <summary>As produções configuradas, com as probabilidades normalizadas e se o inventário cobre o custo.</summary>
        public List<ProductionOptionRes> ToProductionsRes(IEnumerable<InventoryItemDTO> inventory)
        {
            Dictionary<OreType, int> owned = RawBalance(inventory);

            return rules.Balance.Productions.Select(p =>
            {
                double total = p.Drops.Sum(d => d.Chance);

                return new ProductionOptionRes
                {
                    Focus = p.Focus,
                    SwitchCost = p.SwitchCost.Select(c => new OreAmountRes { OreType = c.Ore, Quantity = c.Quantity }).ToList(),
                    Drops = p.Drops.Select(d => new DropRes { OreType = d.Ore, Chance = d.Chance / total, Xp = d.Xp }).ToList(),
                    CanAfford = p.SwitchCost.All(c => owned.GetValueOrDefault(c.Ore) >= c.Quantity),
                };
            }).ToList();
        }

        /// <summary>As receitas da oficina na ordem de nível; o saldo por gema considera cada estágio e o quartzo bruto.</summary>
        public List<WorkshopRecipeRes> ToWorkshopRes(IReadOnlyCollection<InventoryItemDTO> inventory, IEnumerable<PlayerSkillDTO> skills)
        {
            int skillLevel = SkillLevel(skills, SkillType.Workshop);
            IReadOnlyCollection<OreType> gems = rules.CraftableOres;

            return rules.Balance.Workshop.OrderBy(s => s.Level).Select(step =>
            {
                ItemStage source = step.Stage - 1;
                bool canPayCost = InventoryItemService.CanAfford(inventory, step.Cost.Select(c => (c.Ore, c.Quantity)));

                return new WorkshopRecipeRes
                {
                    Stage = step.Stage,
                    Level = step.Level,
                    InputQuantity = step.InputQuantity,
                    Cost = step.Cost.Select(c => new OreAmountRes { OreType = c.Ore, Quantity = c.Quantity }).ToList(),
                    SkillAllows = step.Level <= skillLevel,
                    Gems = gems.Select(gem =>
                    {
                        int available = InventoryItemService.QuantityOf(inventory, gem, source);
                        return new WorkshopGemRes { OreType = gem, Available = available, CanAfford = canPayCost && available >= step.InputQuantity };
                    }).ToList(),
                };
            }).ToList();
        }

        /// <summary>O catálogo de minérios na ordem da configuração.</summary>
        public List<OreInfoRes> ToOresRes() => rules.Balance.Ores.Select(o => new OreInfoRes
        {
            OreType = o.Ore,
            Kind = o.Kind,
            Element = o.Element,
            Craftable = o.Craftable,
            Attack = o.Attack.OrderBy(a => a.Key).Select(a => new OreAttackRes { Stage = a.Key, Attack = a.Value }).ToList(),
            Defense = o.Defense.OrderBy(d => d.Key).Select(d => new OreDefenseRes { Stage = d.Key, Defense = d.Value }).ToList(),
            Rarity = o.Deposit?.Tier,
            IncursionRoute = rules.FirstRouteOf(o.Ore),
        }).ToList();

        /// <summary>A coleção, com as cartas na ordem do catálogo, inclusive as que o jogador ainda não tem.</summary>
        public List<CollectionCardRes> ToCollectionRes(IReadOnlyCollection<CollectionCardDTO> cards) => rules.Balance.Ores
            .Select(o => new CollectionCardRes
            {
                OreType = o.Ore,
                Stages = rules.CollectionStagesOf(o.Ore).Select(stage =>
                {
                    CollectionCardDTO? card = cards.FirstOrDefault(c => c.OreType == o.Ore && c.Stage == stage);
                    return new CollectionStageRes
                    {
                        Stage = stage,
                        Obtained = card is not null,
                        ObtainedAtUtc = card?.ObtainedAtUtc,
                        Seen = card?.SeenAtUtc is not null,
                        Claimed = card?.ClaimedAtUtc is not null,
                        Reward = ToRewardRes(rules.CollectionRewardOf(stage)),
                    };
                }).ToList(),
            })
            .Where(c => c.Stages.Count > 0) // a moeda não tem carta
            .ToList();

        public static MissionRewardRes ToRewardRes(CollectionStageRewardOptions reward) => new()
        {
            Xp = reward.Xp,
            Ores = reward.Quartz > 0 ? [new OreAmountRes { OreType = OreType.Quartz, Quantity = reward.Quartz }] : [],
        };

        public CombatRes ToCombatRes() => new()
        {
            EnergyPerCounterPoint = rules.Balance.Combat.EnergyPerCounterPoint,
            GemAttackBonusPerLevel = rules.Balance.GemAttack.BonusPerLevel,
            Effectiveness = rules.Balance.Combat.Effectiveness
                .Select(e => new EffectivenessRes { Attacker = e.Attacker, Defender = e.Defender, Multiplier = e.Multiplier }).ToList(),
        };

        public DailyMissionRes ToDailyMissionRes(DailyMissionDTO mission)
        {
            DailyMissionDefinition definition = DailyMissionCatalog.Get(mission.DailyType);

            return new DailyMissionRes
            {
                Type = mission.DailyType,
                Name = definition.Name,
                Description = definition.Description,
                Status = mission.Status,
                Progress = mission.Progress,
                Goal = definition.Goal,
                Reward = new MissionRewardRes
                {
                    Xp = definition.Reward.Xp,
                    Ores = definition.Reward.Ores.Select(o => new OreAmountRes { OreType = o.Ore, Quantity = o.Quantity }).ToList(),
                },
            };
        }

        /// <summary>Sequência efetiva: vale se o último baú foi hoje ou ontem; senão quebrou.</summary>
        public static int EffectiveStreak(PlayerDTO player, DateOnly day) =>
            player.LastChestDay is { } last && (last == day || last == day.AddDays(-1)) ? player.DailyStreak : 0;

        /// <summary>Dia da sequência que o próximo baú pagaria (hoje, ou amanhã se o de hoje já foi resgatado).</summary>
        public static int NextChestStreakDay(PlayerDTO player, DateOnly day) =>
            player.LastChestDay == day ? player.DailyStreak + 1 : EffectiveStreak(player, day) + 1;

        public DailyStateRes ToDailyStateRes(PlayerDTO player, IEnumerable<DailyMissionDTO> today, DateOnly day)
        {
            List<DailyMissionDTO> rows = today.OrderBy(d => d.DailyType).ToList();
            bool claimed = player.LastChestDay == day;
            (int xp, int quartz) = rules.ChestReward(NextChestStreakDay(player, day));

            return new DailyStateRes
            {
                Day = day.ToString("yyyy-MM-dd"),
                ResetsAtUtc = rules.NextDailyResetUtc,
                Missions = rows.Select(ToDailyMissionRes).ToList(),
                Chest = new DailyChestRes
                {
                    Claimed = claimed,
                    CanClaim = !claimed && rows.Count > 0 && rows.All(r => r.Status == MissionStatus.Claimed),
                    Reward = new MissionRewardRes { Xp = xp, Ores = [new OreAmountRes { OreType = OreType.Quartz, Quantity = quartz }] },
                },
                Streak = new DailyStreakRes { Days = EffectiveStreak(player, day), CycleDays = rules.Balance.Daily.Streak.CycleDays },
            };
        }

        /// <summary>canOpenMore: ainda cabe mais um depósito aberto (MaxOpen). Só importa para o intocado, que precisaria se abrir para ser atacado.</summary>
        public DepositRes ToDepositRes(DepositDTO deposit, bool canOpenMore = true)
        {
            OreDepositOptions? ore = rules.DepositOf(deposit.Ore);
            DepositTierOptions? tier = rules.TierOf(deposit);
            DepositStatus status = rules.EffectiveStatus(deposit);
            int defense = rules.CurrentDefense(deposit);
            (DateTime AtUtc, int Amount)? regen = rules.NextDefenseRegen(deposit);

            return new DepositRes
            {
                Id = deposit.Id,
                Slot = deposit.Slot,
                OreType = deposit.Ore,
                Rarity = ore?.Tier ?? 0,
                Tier = tier?.Name ?? "",
                Element = deposit.Element,
                DefenseCurrent = defense,
                DefenseMax = deposit.DefenseMax,
                NextDefenseRegenAtUtc = regen?.AtUtc,
                NextDefenseRegen = regen?.Amount ?? 0,
                StockRemaining = deposit.StockRemaining,
                StockMax = deposit.StockMax,
                Status = status,
                CanRotate = status == DepositStatus.Sealed,
                CanMine = status == DepositStatus.Open && defense == 0 && deposit.StockRemaining > 0,
                CanAttack = defense > 0 && (status == DepositStatus.Open || (status == DepositStatus.Sealed && canOpenMore)),
                CounterRatio = tier?.CounterRatio ?? 0,
                ExpiresAtUtc = status == DepositStatus.Sealed ? rules.NextWeekResetUtc : null,
                UnitsPerEnergy = ore?.UnitsPerEnergy ?? 1,
                XpPerEnergy = ore?.XpPerEnergy ?? 0,
            };
        }

        /// <summary>
        /// Bloco de depósitos: as ofertas da semana (por slot) e os já atacados de semanas anteriores. Intocado de semana passada some.
        /// As trocas somam as linhas da semana corrente.
        /// </summary>
        public DepositsStateRes ToDepositsStateRes(IEnumerable<DepositDTO> deposits, IEnumerable<InventoryItemDTO> inventory, int unlockedTier)
        {
            DateOnly week = rules.GameWeek;
            List<DepositDTO> rows = deposits.ToList();

            int used = rows.Where(d => d.WeekStart == week).Sum(d => d.RerollCount);
            int freeLeft = Math.Max(0, rules.Balance.Deposits.Reroll.FreePerWeek - used);
            OreAmount? cost = rules.RerollCost(used);
            Dictionary<OreType, int> owned = RawBalance(inventory);
            int openCount = rows.Count(d => d.Status == DepositStatus.Open);
            bool canOpenMore = openCount < rules.Balance.Deposits.MaxOpen;

            return new DepositsStateRes
            {
                WeekStart = week.ToString("yyyy-MM-dd"),
                ResetsAtUtc = rules.NextWeekResetUtc,
                OpenCount = openCount,
                MaxOpen = rules.Balance.Deposits.MaxOpen,
                UnlockedTier = unlockedTier,
                MaxTier = rules.MaxSkillLevel(SkillType.Deposits),
                Rerolls = new DepositRerollsRes
                {
                    Used = used,
                    FreeLeft = freeLeft,
                    NextCost = cost is null ? null : new OreAmountRes { OreType = cost.Ore, Quantity = cost.Quantity },
                    CanAfford = cost is null || owned.GetValueOrDefault(cost.Ore) >= cost.Quantity,
                },
                Items = rows
                    .Where(d => rules.EffectiveStatus(d) != DepositStatus.Expired)
                    .OrderByDescending(d => d.WeekStart)
                    .ThenBy(d => d.Slot)
                    .Select(d => ToDepositRes(d, canOpenMore))
                    .ToList(),
            };
        }

        public static GemStackRes ToGemStackRes(GemStack stack) => new() { OreType = stack.Ore, Stage = stack.Stage, Quantity = stack.Quantity };

        /// <summary>
        /// Bloco de incursões: as rotas da semana, inclusive as que a skill ainda não permite, e a que está com o golem, mesmo de outra semana.
        /// </summary>
        public IncursionsStateRes ToIncursionsStateRes(IReadOnlyCollection<IncursionDTO> incursions, int skillLevel, int capacityLevel)
        {
            int? activeId = incursions.FirstOrDefault(i => i.SentAtUtc is not null && i.CollectedAtUtc is null)?.Id;

            return new IncursionsStateRes
            {
                ResetsAtUtc = rules.NextWeekResetUtc,
                QuartzPerCounterPoint = rules.Balance.Incursions.QuartzPerCounterPoint,
                Capacity = rules.GolemCapacityFor(capacityLevel),
                ActiveId = activeId,
                Items = incursions
                    .OrderByDescending(i => i.WeekStart)
                    .ThenBy(i => i.Route)
                    .Select(i => ToIncursionRes(i, skillLevel, golemFree: activeId is null))
                    .ToList(),
            };
        }

        private IncursionRes ToIncursionRes(IncursionDTO incursion, int skillLevel, bool golemFree)
        {
            IncursionRouteOptions? route = rules.FindRoute(incursion.Route);
            IncursionStatus status = rules.StatusOf(incursion);
            bool skillAllows = incursion.Route <= skillLevel;

            return new IncursionRes
            {
                Id = incursion.Id,
                Route = incursion.Route,
                Name = route?.Name ?? "",
                Status = status,
                SkillAllows = skillAllows,
                CanSend = golemFree && skillAllows && route is not null && status == IncursionStatus.Available,
                ChamberMinutes = route?.ChamberMinutes ?? 0,
                FuelPerChamber = route?.FuelPerChamber ?? 0,
                CounterRatio = route?.CounterRatio ?? 0,
                XpPerChamber = incursion.SentAtUtc is null ? route?.XpPerChamber ?? 0 : incursion.XpPerChamber,
                SentAtUtc = incursion.SentAtUtc,
                EndsAtUtc = incursion.EndsAtUtc,
                EndReason = status is IncursionStatus.Finished or IncursionStatus.Collected ? incursion.EndReason : null,
                Load = incursion.SentAtUtc is null ? null : new IncursionLoadRes { Quartz = incursion.Quartz, Gems = ToGemStacksRes(incursion.Gems) },
                Chambers = incursion.Chambers.OrderBy(c => c.Number).Select(c => new IncursionChamberRes
                {
                    Number = c.Number,
                    OreType = c.Ore,
                    Element = rules.ElementOf(c.Ore),
                    Defense = c.Defense,
                    Reward = c.Reward,
                    Cleared = rules.IsCleared(incursion, c),
                    EndsAtUtc = c.Number <= incursion.ChambersCleared ? c.EndsAtUtc : null,
                    // chamado de volta, o golem perde o custo fixo da câmara em que estava e nada das seguintes
                    Fuel = c.Number <= incursion.ChambersCleared
                        || (incursion.EndReason == IncursionEndReason.Recalled && c.Number == incursion.ChambersCleared + 1) ? c.Fuel : 0,
                    CounterFuel = c.Number <= incursion.ChambersCleared ? c.CounterFuel : 0,
                    GemsUsed = c.Number <= incursion.ChambersCleared ? ToGemStacksRes(incursion.Gems.Where(g => g.Chamber == c.Number)) : [],
                }).ToList(),
            };
        }

        private static List<GemStackRes> ToGemStacksRes(IEnumerable<IncursionGemDTO> gems) =>
            IncursionService.SumByGem(gems.OrderBy(g => g.Ore).ThenBy(g => g.Stage).Select(g => new GemStack(g.Ore, g.Stage, g.Quantity)))
                .Select(ToGemStackRes).ToList();

        /// <summary>Receitas de poção na ordem de nível, com o estoque do jogador e os usos que restam hoje.</summary>
        public PotionsStateRes ToPotionsStateRes(PlayerDTO player, IReadOnlyCollection<PotionDTO> potions, IReadOnlyCollection<InventoryItemDTO> inventory, int skillLevel)
        {
            (int energyLeft, int exploreLeft) = rules.PotionUsesLeft(player);

            return new PotionsStateRes
            {
                EnergyUsesLeft = energyLeft,
                ExploreUsesLeft = exploreLeft,
                ResetsAtUtc = rules.NextDailyResetUtc,
                Items = rules.Balance.Potions.Recipes
                    .OrderBy(r => r.Level)
                    .Select(r => new PotionRes
                    {
                        Type = r.Type,
                        Level = r.Level,
                        Energy = r.Energy,
                        ExploreEnergy = r.ExploreEnergy,
                        Cost = r.Cost.Select(c => new OreAmountRes { OreType = c.Ore, Quantity = c.Quantity }).ToList(),
                        Quantity = potions.Where(p => p.PotionType == r.Type).Sum(p => p.Quantity),
                        SkillAllows = skillLevel >= r.Level,
                        CanAfford = InventoryItemService.CanAfford(inventory, r.Cost.Select(c => (c.Ore, c.Quantity))),
                    })
                    .ToList(),
            };
        }

        public ShardsStateRes ToStateRes(
            PlayerDTO player,
            IReadOnlyCollection<PlayerSkillDTO> skills,
            IReadOnlyCollection<InventoryItemDTO> inventory,
            IReadOnlyCollection<MineDTO> mines,
            IReadOnlyCollection<PlayerMissionDTO> missions,
            PotionsStateRes potions,
            IReadOnlyCollection<CollectionCardDTO> cards,
            MineVeinDTO? currentVein,
            DailyStateRes? daily = null,
            DepositsStateRes? deposits = null,
            IncursionsStateRes? incursions = null) => new()
        {
            ServerTimeUtc = rules.UtcNow,
            Player = ToPlayerRes(player),
            Skills = ToSkillsRes(skills, player),
            Inventory = ToInventoryRes(inventory),
            Mines = mines.OrderBy(m => m.MineNumber).Select(ToMineStateRes).ToList(),
            CurrentVein = ToVeinRes(currentVein),
            Missions = ToVisibleMissionsRes(missions),
            NextMine = ToNextMineRes(mines, inventory, skills),
            MineSlots = ToMineSlotsRes(mines, skills),
            Productions = ToProductionsRes(inventory),
            CartUpgrades = ToCartUpgradesRes(mines, inventory, skills),
            VeinUpgrades = ToVeinUpgradesRes(mines, inventory, skills),
            MaxVeinFeePercent = rules.Balance.Veins.MaxFeePercent,
            Workshop = ToWorkshopRes(inventory, skills),
            Potions = potions,
            Ores = ToOresRes(),
            Collection = ToCollectionRes(cards),
            Combat = ToCombatRes(),
            Daily = daily,
            Deposits = deposits,
            Incursions = incursions,
        };
    }
}
