using Shards.Model.Config;
using Shards.Model.DTO;
using Shards.Model.Rules;

namespace Shards.Service
{
    /// <summary>Cria e sorteia as rotas semanais de incursão (entidades sem acesso a banco).</summary>
    public static class IncursionTracker
    {
        /// <summary>As incursões só existem para quem investiu ao menos 1 ponto na skill Incursions.</summary>
        public static bool IsUnlocked(int incursionsSkillLevel) => incursionsSkillLevel >= 1;

        /// <summary>
        /// Cria as rotas que faltam na semana, inclusive as que a skill ainda não permite (o jogador as vê travadas).
        /// missingOres: minérios sem nenhuma carta na coleção; a última câmara dá preferência a eles.
        /// </summary>
        public static List<IncursionDTO> CreateMissing(
            IReadOnlyCollection<IncursionDTO> thisWeek, int playerId, DateOnly week, GameRules rules, DateTime nowUtc, IReadOnlySet<OreType> missingOres) =>
            rules.Balance.Incursions.Routes
                .OrderBy(r => r.Route)
                .Where(r => thisWeek.All(i => i.Route != r.Route))
                .Select(route => new IncursionDTO
                {
                    PlayerId = playerId,
                    WeekStart = week,
                    Route = route.Route,
                    CreatedAt = nowUtc,
                    Chambers = RollChambers(rules, playerId, week, route, missingOres),
                })
                .ToList();

        /// <summary>
        /// Sorteia as câmaras, determinístico por (jogador, semana, rota). O minério é ponderado por Weight entre os de raridade até MaxTier
        /// e não repete o da câmara anterior. A última câmara só sorteia entre os da raridade máxima da rota, antes os que faltam na coleção.
        /// </summary>
        public static List<IncursionChamberDTO> RollChambers(GameRules rules, int playerId, DateOnly week, IncursionRouteOptions route, IReadOnlySet<OreType> missingOres)
        {
            // semente fixa e inteira, como em DepositTracker, com um primo próprio para não repetir o sorteio dos depósitos
            var random = new Random(unchecked(playerId * 7919 + week.DayNumber * 104729 + route.Route * 32452843));

            IReadOnlyList<OreOptions> pool = rules.IncursionOres(route.MaxTier);
            List<IncursionChamberDTO> chambers = [];

            for (int i = 0; i < route.Defenses.Count; i++)
            {
                IReadOnlyList<OreOptions> options = pool;

                if (i == route.Defenses.Count - 1)
                {
                    options = OrKeep(options.Where(o => rules.IncursionDrawOf(o.Ore)!.Tier == route.MaxTier), options);
                    options = OrKeep(options.Where(o => missingOres.Contains(o.Ore)), options);
                }

                if (i > 0) options = OrKeep(options.Where(o => o.Ore != chambers[i - 1].Ore), options);

                OreType ore = DepositTracker.PickByWeight(random, options, o => rules.IncursionDrawOf(o.Ore)!.Weight).Ore;
                int defense = route.Defenses[i];
                chambers.Add(new IncursionChamberDTO { Number = i + 1, Ore = ore, Defense = defense, Reward = rules.IncursionReward(ore, defense) });
            }

            return chambers;
        }

        /// <summary>O filtro, ou a lista de antes se ele não deixar nada.</summary>
        private static IReadOnlyList<OreOptions> OrKeep(IEnumerable<OreOptions> filtered, IReadOnlyList<OreOptions> current)
        {
            List<OreOptions> result = filtered.ToList();
            return result.Count > 0 ? result : current;
        }
    }
}
