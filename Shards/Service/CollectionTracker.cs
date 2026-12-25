using Shards.Model.DTO;
using Shards.Model.Rules;
using Shards.Repo;

namespace Shards.Service
{
    /// <summary>
    /// Registra na coleção o que o jogador acabou de obter. Quem entrega minério ou gema chama isto no mesmo comando (e no mesmo
    /// SaveChanges); assim, uma origem que não deva contar para a coleção simplesmente não chama.
    /// </summary>
    public static class CollectionTracker
    {
        /// <summary>Cria as cartas que ainda faltam entre os itens obtidos. Moeda e estágio impossível são ignorados.</summary>
        public static async Task RecordAsync(ShardsDbctx ctx, GameRules rules, int playerId, IEnumerable<(OreType Ore, ItemStage Stage)> obtained, DateTime now)
        {
            List<(OreType Ore, ItemStage Stage)> items = obtained.Distinct().Where(i => rules.CollectionStagesOf(i.Ore).Contains(i.Stage)).ToList();
            if (items.Count == 0) return;

            List<CollectionCardDTO> cards = await ShardsQueries.GetCollectionAsync(ctx, playerId);
            foreach ((OreType ore, ItemStage stage) in items)
                if (!cards.Any(c => c.OreType == ore && c.Stage == stage))
                    ctx.CollectionCard.Add(new CollectionCardDTO { PlayerId = playerId, OreType = ore, Stage = stage, ObtainedAtUtc = now });
        }

        public static Task RecordRawAsync(ShardsDbctx ctx, GameRules rules, int playerId, IEnumerable<OreType> obtained, DateTime now) =>
            RecordAsync(ctx, rules, playerId, obtained.Select(ore => (ore, ItemStage.Raw)), now);
    }
}
