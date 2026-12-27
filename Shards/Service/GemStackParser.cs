using Shards.Model.DTO;
using Shards.Model.Errors;
using Shards.Model.Req;
using Shards.Model.Rules;

namespace Shards.Service
{
    /// <summary>Lê as pilhas de gemas do corpo de uma requisição (ataque a depósito e carga do golem).</summary>
    public static class GemStackParser
    {
        /// <summary>
        /// Minério e estágio pelos parsers do jogo (recusam quartzo e gema bruta), quantidade maior que 0, pilhas repetidas somadas
        /// (a ordem da primeira aparição vale) e no máximo maxStacks por lista. invalid é o código dos erros de quantidade.
        /// </summary>
        public static List<GemStack> Parse(List<GemStackReq>? items, int maxStacks, ShardsErrorCode invalid)
        {
            List<GemStack> result = [];

            foreach (GemStackReq item in items ?? [])
            {
                OreType ore = ShardsErrors.ParseGem(item.Ore);
                ItemStage stage = ShardsErrors.ParseCraftStage(item.Stage);
                if (item.Quantity < 1) throw new ShardsException(invalid, "A quantidade de cada pilha deve ser maior que 0.");

                int index = result.FindIndex(g => g.Ore == ore && g.Stage == stage);
                if (index >= 0) result[index] = result[index] with { Quantity = (int)Math.Min(int.MaxValue, (long)result[index].Quantity + item.Quantity) };
                else result.Add(new GemStack(ore, stage, item.Quantity));
            }

            if (result.Count > maxStacks) throw new ShardsException(invalid, $"No máximo {maxStacks} pilhas de gemas por lista.");

            return result;
        }
    }
}
