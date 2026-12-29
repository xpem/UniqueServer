using Microsoft.EntityFrameworkCore;
using Shards.Model.Errors;
using Shards.Model.Config;
using Shards.Model.DTO;
using Shards.Model.Errors;
using Shards.Model.Res;
using Shards.Model.Rules;
using Shards.Repo;

namespace Shards.Service
{
    public interface IMineService
    {
        /// <summary>Mineração ativa: gasta energia, sorteia drops e dá XP, N vezes numa só transação.</summary>
        Task<MineRes> MineAsync(int uid, int mineNumber, int times);

        /// <summary>
        /// Esvazia o vagonete: passa os minérios acumulados para o inventário e zera o relógio dele. Entrega junto a taxa dos visitantes;
        /// CartEmpty só quando não há nenhum dos dois.
        /// </summary>
        Task<CollectCartRes> CollectCartAsync(int uid, int mineNumber);

        /// <summary>Compra a próxima mina configurada, debitando o custo do inventário.</summary>
        Task<UnlockMineRes> UnlockNextAsync(int uid);

        /// <summary>
        /// Muda o tipo de produção da mina (ex.: "Sapphire"), pagando o custo da nova produção em minério.
        /// Voltar para Quartz é de graça. O vagonete é esvaziado antes, com a produção antiga.
        /// </summary>
        Task<SetProductionRes> SetProductionAsync(int uid, int mineNumber, string? focus);

        /// <summary>
        /// Sobe o vagonete da mina para o próximo nível, pagando o custo em minério. Exige a skill CartCapacity no nível (teto).
        /// O vagonete é esvaziado antes, para a capacidade nova não valer retroativamente sobre o tempo em que ele já estava cheio.
        /// </summary>
        Task<UpgradeCartRes> UpgradeCartAsync(int uid, int mineNumber);

        /// <summary>
        /// Amplia o veio da mina para o próximo nível, pagando o custo em minério. Exige a skill VeinCapacity no nível (teto). Pode ser feito
        /// com alguém minerando nela.
        /// </summary>
        Task<UpgradeVeinRes> UpgradeVeinAsync(int uid, int mineNumber);

        /// <summary>Define a taxa cobrada dos visitantes, em %, de graça. Só vale para o próximo.</summary>
        Task<SetVeinFeeRes> SetVeinFeeAsync(int uid, int mineNumber, int? feePercent);

        /// <summary>Dá um nome à mina, de graça. Nulo ou vazio volta ao padrão. Não mexe em mais nada da mina; só pode concluir a missão Batismo.</summary>
        Task<RenameMineRes> RenameAsync(int uid, int mineNumber, string? name);
    }

    public class MineService(IDbContextFactory<ShardsDbctx> dbFactory, GameRules rules, ShardsMapper mapper) : IMineService
    {
        public Task<MineRes> MineAsync(int uid, int mineNumber, int times)
        {
            EnergyOptions energyConfig = rules.Balance.Energy;

            if (times < 1 || times > energyConfig.MaxMinesPerRequest)
                throw new ShardsException(ShardsErrorCode.InvalidTimes, $"times deve ficar entre 1 e {energyConfig.MaxMinesPerRequest}.");

            return ConcurrencyRetry.RunAsync(async () =>
            {
                await using ShardsDbctx ctx = await dbFactory.CreateDbContextAsync();
                DateTime now = rules.UtcNow;

                PlayerDTO player = await ShardsQueries.GetPlayerAsync(ctx, uid);
                MineDTO mine = await ShardsQueries.GetMineAsync(ctx, player.Id, mineNumber);
                ProductionOptions production = rules.GetProduction(mine.ProductionType);

                // cada mineração ocupa 1 espaço do vagonete (a produção automática divide o mesmo teto); sem espaço, nada é gasto
                int space = rules.CartSpace(mine.CartCapacity, mine.OresPerMinute, mine.LastCartCollectionUtc, mine.StoredAmount);
                if (times > space) throw new ShardsException(ShardsErrorCode.CartFull);

                int cost = times * energyConfig.CostPerMine;
                DigResult dig = await ActiveMining.DigAsync(ctx, rules, player, production, times);

                // os drops vão para o vagonete (inclusive o extra do drop em dobro); o inventário só os recebe na coleta
                Dictionary<OreType, int> stored = new(mine.StoredOres);
                foreach ((OreType ore, int quantity) in dig.Drops)
                    stored[ore] = stored.GetValueOrDefault(ore) + quantity;
                mine.StoredOres = stored;

                // Missão 1 conta a energia gasta
                List<PlayerMissionDTO> missions = await ShardsQueries.GetMissionsAsync(ctx, player.Id);
                List<PlayerMissionDTO> changedMissions = MissionTracker.AdvanceChanged(missions, MissionType.FirstPickaxe, cost, now);

                // diária: só a energia gasta. Minérios obtidos (diárias Quartz/Gems, missão Collector) contam na coleta,
                // quando entram no inventário, para não contar duas vezes
                List<DailyMissionDTO> today = await ShardsQueries.GetDailyAsync(ctx, player.Id, rules.DailyDay);
                List<DailyMissionDTO> changedDaily = DailyTracker.AdvanceChanged(today, [(DailyMissionType.Energy, cost)], now);

                await ctx.SaveChangesAsync();

                return new MineRes
                {
                    Drops = dig.Drops.Select(d => new OreAmountRes { OreType = d.Key, Quantity = d.Value }).ToList(),
                    DoubleDrops = dig.DoubleDrops,
                    XpGained = dig.XpGained,
                    LevelUp = dig.LevelUp,
                    Player = mapper.ToPlayerRes(player),
                    Cart = mapper.ToMineStateRes(mine),
                    Missions = changedMissions.Select(mapper.ToMissionRes).ToList(),
                    DailyMissions = changedDaily.Select(mapper.ToDailyMissionRes).ToList(),
                };
            });
        }

        public Task<UnlockMineRes> UnlockNextAsync(int uid) => ConcurrencyRetry.RunAsync(async () =>
        {
            await using ShardsDbctx ctx = await dbFactory.CreateDbContextAsync();
            DateTime now = rules.UtcNow;

            PlayerDTO player = await ShardsQueries.GetPlayerAsync(ctx, uid);
            List<MineDTO> mines = await ctx.Mine.Where(m => m.PlayerId == player.Id).ToListAsync();

            MineOptions next = rules.GetNextMine(mines.Select(m => m.MineNumber).DefaultIfEmpty(0).Max())
                ?? throw new ShardsException(ShardsErrorCode.NoMoreMines);

            // espaço (skill MineSlots) e quartzo são requisitos separados: sem espaço livre, nem chega a cobrar
            int slotsLevel = await ShardsQueries.GetSkillLevelAsync(ctx, player.Id, SkillType.MineSlots);
            if (mines.Count >= rules.MineSlotsFor(slotsLevel)) throw new ShardsException(ShardsErrorCode.MineSlotsFull);

            // custo: Remove falha com NotEnoughResources, sem alterar nada, se faltar qualquer minério
            List<InventoryItemDTO> inventory = await ShardsQueries.GetInventoryAsync(ctx, player.Id);
            InventoryItemService.Remove(inventory, next.UnlockCost.Select(c => (c.Ore, c.Quantity)).ToList());

            var mine = new MineDTO
            {
                PlayerId = player.Id,
                MineNumber = next.MineNumber,
                CreatedAt = now,
                CartCapacity = next.CartCapacity,
                OresPerMinute = next.OresPerMinute,
                ProductionType = OreType.Quartz,
                LastCartCollectionUtc = now,
                Vein = rules.NewVein(),
            };
            ctx.Mine.Add(mine);

            // Missão 3: desbloquear a segunda mina
            List<PlayerMissionDTO> missions = await ShardsQueries.GetMissionsAsync(ctx, player.Id);
            List<PlayerMissionDTO> changedMissions = MissionTracker.AdvanceChanged(missions, MissionType.OperationalExpansion, 1, now);

            // Terceira Mina: conta com a mina recém-comprada
            changedMissions.AddRange(MissionTracker.CompleteSatisfiedChanged(missions, [MissionType.ThirdMine], new MissionFacts(Mines: [.. mines, mine]), now));

            await ctx.SaveChangesAsync();

            return new UnlockMineRes
            {
                Mine = mapper.ToMineStateRes(mine),
                Inventory = mapper.ToInventoryRes(inventory),
                Missions = changedMissions.Select(mapper.ToMissionRes).ToList(),
            };
        });

        public Task<CollectCartRes> CollectCartAsync(int uid, int mineNumber) => ConcurrencyRetry.RunAsync(async () =>
        {
            await using ShardsDbctx ctx = await dbFactory.CreateDbContextAsync();
            DateTime now = rules.UtcNow;

            PlayerDTO player = await ShardsQueries.GetPlayerAsync(ctx, uid);
            MineDTO mine = await ShardsQueries.GetMineAsync(ctx, player.Id, mineNumber);

            int amount = rules.CartAmount(mine.CartCapacity, mine.OresPerMinute, mine.LastCartCollectionUtc, mine.StoredAmount);
            Dictionary<OreType, int> fee = mine.Vein?.FeeOres ?? [];
            if (amount <= 0 && fee.Count == 0) throw new ShardsException(ShardsErrorCode.CartEmpty);

            List<InventoryItemDTO> inventory = await ShardsQueries.GetInventoryAsync(ctx, player.Id);
            bool wasFull = amount >= mine.CartCapacity;
            SortedDictionary<OreType, int> collected = await EmptyCartAsync(ctx, mine, player.Id, inventory, now);

            // a taxa dos visitantes. Só mexe no veio quando há o que entregar, para não disputar a linha com quem está minerando
            if (fee.Count > 0)
            {
                foreach ((OreType ore, int quantity) in fee)
                    InventoryItemService.Add(ctx, inventory, player.Id, ore, quantity);

                await CollectionTracker.RecordRawAsync(ctx, rules, player.Id, fee.Keys.Except(collected.Keys), now);
                mine.Vein!.FeeOres = [];
            }

            // Vagonete Cheio (coletou na capacidade máxima) e Colecionador (a coleta pode trazer uma gema nova)
            List<PlayerMissionDTO> missions = await ShardsQueries.GetMissionsAsync(ctx, player.Id);
            List<PlayerMissionDTO> changedMissions = wasFull ? MissionTracker.AdvanceChanged(missions, MissionType.FullCart, 1, now) : [];
            changedMissions.AddRange(MissionTracker.CompleteSatisfiedChanged(missions, [MissionType.Collector], new MissionFacts(Inventory: inventory), now));

            // diárias: minérios obtidos, com os da taxa, e vagonete esvaziado (só se havia algo nele)
            IEnumerable<(DailyMissionType, int)> progress = DailyTracker.OreProgress(collected.Concat(fee), rules.GemOres);
            if (amount > 0) progress = progress.Append((DailyMissionType.Cart, 1));
            List<DailyMissionDTO> today = await ShardsQueries.GetDailyAsync(ctx, player.Id, rules.DailyDay);
            List<DailyMissionDTO> changedDaily = DailyTracker.AdvanceChanged(today, progress, now);

            await ctx.SaveChangesAsync();

            return new CollectCartRes
            {
                Collected = collected.Select(c => new OreAmountRes { OreType = c.Key, Quantity = c.Value }).ToList(),
                Total = amount,
                Fee = ShardsMapper.ToOreAmountsRes(fee),
                Cart = mapper.ToMineStateRes(mine),
                Inventory = mapper.ToInventoryRes(inventory),
                Missions = changedMissions.Select(mapper.ToMissionRes).ToList(),
                DailyMissions = changedDaily.Select(mapper.ToDailyMissionRes).ToList(),
            };
        });

        public Task<SetProductionRes> SetProductionAsync(int uid, int mineNumber, string? focus)
        {
            OreType target = ShardsErrors.ParseProduction(focus);
            ProductionOptions targetProduction = rules.FindProduction(target) ?? throw new ShardsException(ShardsErrorCode.InvalidProduction);

            return ConcurrencyRetry.RunAsync(async () =>
            {
                await using ShardsDbctx ctx = await dbFactory.CreateDbContextAsync();
                DateTime now = rules.UtcNow;

                PlayerDTO player = await ShardsQueries.GetPlayerAsync(ctx, uid);
                MineDTO mine = await ShardsQueries.GetMineAsync(ctx, player.Id, mineNumber);

                if (mine.ProductionType == target) throw new ShardsException(ShardsErrorCode.SameProduction);

                List<InventoryItemDTO> inventory = await ShardsQueries.GetInventoryAsync(ctx, player.Id);

                // 1) esvazia o vagonete com a produção ANTIGA: o tempo acumulado foi trabalhado nela
                SortedDictionary<OreType, int> collected = await EmptyCartAsync(ctx, mine, player.Id, inventory, now);

                // 2) paga a nova produção. O que acabou de sair do vagonete já conta para pagar; sem recursos
                //    suficientes lançamos antes do SaveChanges e nada, nem a coleta, é gravado
                List<(OreType Ore, int Quantity)> cost = targetProduction.SwitchCost.Select(c => (c.Ore, c.Quantity)).ToList();
                InventoryItemService.Remove(inventory, cost);

                mine.ProductionType = target;

                // Missão 4: pôr uma mina para produzir uma gema (voltar ao quartzo não conta)
                List<PlayerMissionDTO> changedMissions = [];
                if (target != OreType.Quartz)
                {
                    List<PlayerMissionDTO> missions = await ShardsQueries.GetMissionsAsync(ctx, player.Id);
                    changedMissions = MissionTracker.AdvanceChanged(missions, MissionType.FirstGem, 1, now);

                    // Diversificação (duas minas em gemas diferentes) e Colecionador (a coleta antes da troca pode trazer uma gema nova)
                    List<MineDTO> mines = await ctx.Mine.Where(m => m.PlayerId == player.Id).ToListAsync();
                    changedMissions.AddRange(MissionTracker.CompleteSatisfiedChanged(
                        missions, [MissionType.Diversification, MissionType.Collector], new MissionFacts(Mines: mines, Inventory: inventory), now));
                }

                await ctx.SaveChangesAsync();

                return new SetProductionRes
                {
                    Mine = mapper.ToMineStateRes(mine),
                    Collected = collected.Select(c => new OreAmountRes { OreType = c.Key, Quantity = c.Value }).ToList(),
                    Spent = cost.Select(c => new OreAmountRes { OreType = c.Ore, Quantity = c.Quantity }).ToList(),
                    Inventory = mapper.ToInventoryRes(inventory),
                    Missions = changedMissions.Select(mapper.ToMissionRes).ToList(),
                };
            });
        }

        public Task<RenameMineRes> RenameAsync(int uid, int mineNumber, string? name)
        {
            string? newName = ShardsErrors.ParseMineName(name);

            return ConcurrencyRetry.RunAsync(async () =>
            {
                await using ShardsDbctx ctx = await dbFactory.CreateDbContextAsync();

                PlayerDTO player = await ShardsQueries.GetPlayerAsync(ctx, uid);
                MineDTO mine = await ShardsQueries.GetMineAsync(ctx, player.Id, mineNumber);

                mine.Name = newName;

                // Batismo
                List<PlayerMissionDTO> missions = await ShardsQueries.GetMissionsAsync(ctx, player.Id);
                List<PlayerMissionDTO> changedMissions = MissionTracker.CompleteSatisfiedChanged(missions, [MissionType.NameMine], new MissionFacts(Mines: [mine]), rules.UtcNow);

                await ctx.SaveChangesAsync();

                return new RenameMineRes
                {
                    Mine = mapper.ToMineStateRes(mine),
                    Missions = changedMissions.Select(mapper.ToMissionRes).ToList(),
                };
            });
        }

        public Task<UpgradeCartRes> UpgradeCartAsync(int uid, int mineNumber) => ConcurrencyRetry.RunAsync(async () =>
        {
            await using ShardsDbctx ctx = await dbFactory.CreateDbContextAsync();
            DateTime now = rules.UtcNow;

            PlayerDTO player = await ShardsQueries.GetPlayerAsync(ctx, uid);
            MineDTO mine = await ShardsQueries.GetMineAsync(ctx, player.Id, mineNumber);

            CartUpgradeOptions next = rules.NextCartUpgrade(mine.CartLevel) ?? throw new ShardsException(ShardsErrorCode.CartMaxLevel);

            // a skill é o teto do nível de qualquer mina; sem permissão, nem chega a cobrar
            int skillLevel = await ShardsQueries.GetSkillLevelAsync(ctx, player.Id, SkillType.CartCapacity);
            if (next.Level > skillLevel) throw new ShardsException(ShardsErrorCode.CartUpgradeLocked);

            List<InventoryItemDTO> inventory = await ShardsQueries.GetInventoryAsync(ctx, player.Id);

            // esvazia antes: sem isso, a capacidade nova contaria o tempo em que o vagonete já estava cheio (produção parada)
            SortedDictionary<OreType, int> collected = await EmptyCartAsync(ctx, mine, player.Id, inventory, now);

            // o que saiu do vagonete já conta para pagar; sem recursos, lançamos antes do SaveChanges e nada é gravado
            List<(OreType Ore, int Quantity)> cost = next.Cost.Select(c => (c.Ore, c.Quantity)).ToList();
            InventoryItemService.Remove(inventory, cost);

            mine.CartLevel = next.Level;
            mine.CartCapacity = next.Capacity;

            // missões de nível do vagonete
            List<PlayerMissionDTO> missions = await ShardsQueries.GetMissionsAsync(ctx, player.Id);
            List<PlayerMissionDTO> changedMissions = MissionTracker.CompleteSatisfiedChanged(missions, [MissionType.CartUpgrade, MissionType.CartLevel2, MissionType.CartLevel3, MissionType.CartLevel6], new MissionFacts(Mines: [mine]), now);

            await ctx.SaveChangesAsync();

            return new UpgradeCartRes
            {
                Mine = mapper.ToMineStateRes(mine),
                Collected = collected.Select(c => new OreAmountRes { OreType = c.Key, Quantity = c.Value }).ToList(),
                Spent = cost.Select(c => new OreAmountRes { OreType = c.Ore, Quantity = c.Quantity }).ToList(),
                Inventory = mapper.ToInventoryRes(inventory),
                Missions = changedMissions.Select(mapper.ToMissionRes).ToList(),
            };
        });

        public Task<UpgradeVeinRes> UpgradeVeinAsync(int uid, int mineNumber) => ConcurrencyRetry.RunAsync(async () =>
        {
            await using ShardsDbctx ctx = await dbFactory.CreateDbContextAsync();

            PlayerDTO player = await ShardsQueries.GetPlayerAsync(ctx, uid);
            MineDTO mine = await ShardsQueries.GetMineAsync(ctx, player.Id, mineNumber);
            MineVeinDTO vein = mine.Vein ??= rules.NewVein();

            VeinUpgradeOptions next = rules.NextVeinUpgrade(vein.Level) ?? throw new ShardsException(ShardsErrorCode.VeinMaxLevel);

            // a skill é o teto do nível de qualquer mina; sem permissão, nem chega a cobrar
            int skillLevel = await ShardsQueries.GetSkillLevelAsync(ctx, player.Id, SkillType.VeinCapacity);
            if (next.Level > skillLevel) throw new ShardsException(ShardsErrorCode.VeinUpgradeLocked);

            List<InventoryItemDTO> inventory = await ShardsQueries.GetInventoryAsync(ctx, player.Id);
            InventoryItemService.Remove(inventory, next.Cost.Select(c => (c.Ore, c.Quantity)).ToList());

            rules.UpgradeVein(vein, next);

            List<PlayerMissionDTO> missions = await ShardsQueries.GetMissionsAsync(ctx, player.Id);
            List<PlayerMissionDTO> changedMissions = MissionTracker.CompleteSatisfiedChanged(missions, [MissionType.VeinUpgrade], new MissionFacts(Mines: [mine]), rules.UtcNow);

            await ctx.SaveChangesAsync();

            return new UpgradeVeinRes
            {
                Mine = mapper.ToMineStateRes(mine),
                Spent = next.Cost.Select(c => new OreAmountRes { OreType = c.Ore, Quantity = c.Quantity }).ToList(),
                Inventory = mapper.ToInventoryRes(inventory),
                Missions = changedMissions.Select(mapper.ToMissionRes).ToList(),
            };
        });

        public Task<SetVeinFeeRes> SetVeinFeeAsync(int uid, int mineNumber, int? feePercent)
        {
            if (feePercent is not { } fee || fee < 0 || fee > rules.Balance.Veins.MaxFeePercent)
                throw new ShardsException(ShardsErrorCode.InvalidVeinFee);

            return ConcurrencyRetry.RunAsync(async () =>
            {
                await using ShardsDbctx ctx = await dbFactory.CreateDbContextAsync();

                PlayerDTO player = await ShardsQueries.GetPlayerAsync(ctx, uid);
                MineDTO mine = await ShardsQueries.GetMineAsync(ctx, player.Id, mineNumber);

                (mine.Vein ??= rules.NewVein()).FeePercent = fee;
                await ctx.SaveChangesAsync();

                return new SetVeinFeeRes { Mine = mapper.ToMineStateRes(mine) };
            });
        }

        /// <summary>
        /// Passa o conteúdo do vagonete para o inventário e zera os dois lados dele: o minério guardado da mineração ativa
        /// (por tipo, sem sortear de novo) e a produção automática (sorteando a tabela da produção atual da mina, sem XP
        /// nem drop duplo). O relógio volta para agora. Se não há nada, não altera nada.
        /// </summary>
        private async Task<SortedDictionary<OreType, int>> EmptyCartAsync(ShardsDbctx ctx, MineDTO mine, int playerId, List<InventoryItemDTO> inventory, DateTime now)
        {
            SortedDictionary<OreType, int> collected = [];

            int stored = mine.StoredAmount;
            int auto = rules.AutoCartAmount(mine.CartCapacity, mine.OresPerMinute, mine.LastCartCollectionUtc, stored);
            if (stored + auto <= 0) return collected;

            foreach ((OreType ore, int quantity) in mine.StoredOres)
                if (quantity > 0) collected[ore] = collected.GetValueOrDefault(ore) + quantity;

            ProductionOptions production = rules.GetProduction(mine.ProductionType);
            for (int i = 0; i < auto; i++)
            {
                OreType ore = rules.RollDrop(production).Ore;
                collected[ore] = collected.GetValueOrDefault(ore) + 1;
            }

            foreach ((OreType ore, int quantity) in collected)
                InventoryItemService.Add(ctx, inventory, playerId, ore, quantity);

            await CollectionTracker.RecordRawAsync(ctx, rules, playerId, collected.Keys, now);

            mine.StoredOres = [];
            mine.LastCartCollectionUtc = now;

            return collected;
        }
    }
}
