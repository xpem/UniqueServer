using Microsoft.EntityFrameworkCore;
using Shards.Model.Config;
using Shards.Model.DTO;
using Shards.Model.Errors;
using Shards.Model.Res;
using Shards.Model.Rules;
using Shards.Repo;

namespace Shards.Service
{
    public interface ICollectionService
    {
        /// <summary>Marca como vistos todos os acabamentos já obtidos da carta de um minério (o jogador abriu a carta).</summary>
        Task<List<CollectionCardRes>> MarkSeenAsync(int uid, string? oreType);

        /// <summary>Resgata a recompensa de um acabamento obtido. Uma vez só por (minério, estágio).</summary>
        Task<CollectionClaimRes> ClaimAsync(int uid, string? oreType, string? stage);
    }

    public class CollectionService(IDbContextFactory<ShardsDbctx> dbFactory, GameRules rules, ShardsMapper mapper) : ICollectionService
    {
        public Task<List<CollectionCardRes>> MarkSeenAsync(int uid, string? oreType)
        {
            OreType ore = ParseOre(oreType);

            return ConcurrencyRetry.RunAsync(async () =>
            {
                await using ShardsDbctx ctx = await dbFactory.CreateDbContextAsync();

                PlayerDTO player = await ShardsQueries.GetPlayerAsync(ctx, uid);
                List<CollectionCardDTO> cards = await ShardsQueries.GetCollectionAsync(ctx, player.Id);

                List<CollectionCardDTO> obtained = cards.Where(c => c.OreType == ore).ToList();
                if (obtained.Count == 0) throw new ShardsException(ShardsErrorCode.CardNotObtained);

                foreach (CollectionCardDTO card in obtained) card.SeenAtUtc ??= rules.UtcNow;
                await ctx.SaveChangesAsync();

                return mapper.ToCollectionRes(cards);
            });
        }

        public Task<CollectionClaimRes> ClaimAsync(int uid, string? oreType, string? stage)
        {
            OreType ore = ParseOre(oreType);
            ItemStage cardStage = ShardsErrors.ParseCardStage(stage);
            if (!rules.CollectionStagesOf(ore).Contains(cardStage)) throw new ShardsException(ShardsErrorCode.InvalidCard);

            CollectionStageRewardOptions reward = rules.CollectionRewardOf(cardStage);

            return ConcurrencyRetry.RunAsync(async () =>
            {
                await using ShardsDbctx ctx = await dbFactory.CreateDbContextAsync();
                DateTime now = rules.UtcNow;

                PlayerDTO player = await ShardsQueries.GetPlayerAsync(ctx, uid);
                List<CollectionCardDTO> cards = await ShardsQueries.GetCollectionAsync(ctx, player.Id);

                CollectionCardDTO card = cards.FirstOrDefault(c => c.OreType == ore && c.Stage == cardStage)
                    ?? throw new ShardsException(ShardsErrorCode.CardNotObtained);
                if (card.ClaimedAtUtc is not null) throw new ShardsException(ShardsErrorCode.CardAlreadyClaimed);

                // o token xmin da carta garante que dois resgates simultâneos paguem uma vez só
                card.ClaimedAtUtc = now;

                XpResult xp = rules.AddExperience(player.Level, player.Experience, reward.Xp);
                player.Level = xp.Level;
                player.Experience = xp.Experience;
                player.SkillPoints += xp.LevelsGained;
                player.UpdatedAt = now;

                List<InventoryItemDTO> inventory = await ShardsQueries.GetInventoryAsync(ctx, player.Id);
                InventoryItemService.Add(ctx, inventory, player.Id, OreType.Quartz, reward.Quartz);

                await ctx.SaveChangesAsync();

                return new CollectionClaimRes
                {
                    Rewards = ShardsMapper.ToRewardRes(reward),
                    LevelUp = xp.LevelsGained > 0,
                    Player = mapper.ToPlayerRes(player),
                    Inventory = mapper.ToInventoryRes(inventory),
                    Collection = mapper.ToCollectionRes(cards),
                };
            });
        }

        private OreType ParseOre(string? oreType)
        {
            OreType ore = ShardsErrors.ParseCardOre(oreType);
            return rules.CollectionStagesOf(ore).Count > 0 ? ore : throw new ShardsException(ShardsErrorCode.InvalidCard);
        }
    }
}
