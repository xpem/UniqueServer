using Shards.Model.DTO;

namespace Shards.Model.Errors
{
    public static class ShardsErrors
    {
        /// <summary>Status HTTP de cada código: conflito de concorrência é 409, o resto é erro de regra (400).</summary>
        public static int StatusCodeOf(ShardsErrorCode code) => code switch
        {
            ShardsErrorCode.ConcurrencyConflict => 409,
            _ => 400,
        };

        public static string DefaultMessage(ShardsErrorCode code) => code switch
        {
            ShardsErrorCode.PlayerNotFound => "Jogador não encontrado.",
            ShardsErrorCode.MineNotFound => "Mina não encontrada.",
            ShardsErrorCode.NotEnoughEnergy => "Energia insuficiente.",
            ShardsErrorCode.CartEmpty => "O vagonete está vazio.",
            ShardsErrorCode.NoSkillPoints => "Sem pontos de habilidade disponíveis.",
            ShardsErrorCode.SkillMaxLevel => "A habilidade já está no nível máximo.",
            ShardsErrorCode.InvalidSkill => "Habilidade inválida.",
            ShardsErrorCode.NotEnoughResources => "Recursos insuficientes.",
            ShardsErrorCode.NoMoreMines => "Não há mais minas para desbloquear.",
            ShardsErrorCode.MissionNotCompleted => "A missão ainda não foi concluída.",
            ShardsErrorCode.MissionNotFound => "Missão não encontrada.",
            ShardsErrorCode.MissionAlreadyClaimed => "A recompensa desta missão já foi resgatada.",
            ShardsErrorCode.InvalidProduction => "Tipo de produção inválido.",
            ShardsErrorCode.SameProduction => "A mina já está produzindo este minério.",
            ShardsErrorCode.MineSlotsFull => "Sem espaço para uma nova mina. Distribua um ponto de habilidade em MineSlots.",
            ShardsErrorCode.CartUpgradeLocked => "A habilidade CartCapacity ainda não permite este nível do vagonete.",
            ShardsErrorCode.CartMaxLevel => "O vagonete desta mina já está no nível máximo.",
            ShardsErrorCode.InvalidGem => "Gema inválida: informe uma gema lapidável do catálogo.",
            ShardsErrorCode.InvalidStage => "Estágio inválido. A oficina produz Polished ou Faceted.",
            ShardsErrorCode.WorkshopLocked => "A habilidade Workshop ainda não permite este estágio.",
            ShardsErrorCode.DailyNotFound => "Missão diária não encontrada para hoje.",
            ShardsErrorCode.DailyNotCompleted => "A missão diária ainda não foi concluída.",
            ShardsErrorCode.DailyAlreadyClaimed => "A recompensa desta missão diária já foi resgatada.",
            ShardsErrorCode.ChestNotReady => "Resgate todas as missões diárias de hoje para abrir o baú.",
            ShardsErrorCode.ChestAlreadyClaimed => "O baú de hoje já foi resgatado.",
            ShardsErrorCode.DepositNotFound => "Depósito não encontrado.",
            ShardsErrorCode.DepositNotRotatable => "Só um depósito intocado pode ser trocado.",
            ShardsErrorCode.DepositExpired => "A oferta deste depósito expirou.",
            ShardsErrorCode.DepositDefenseBroken => "A defesa deste depósito já foi derrubada.",
            ShardsErrorCode.DepositDepleted => "Este depósito já se esgotou.",
            ShardsErrorCode.TooManyOpenDeposits => "Você já tem o máximo de depósitos abertos. Esgote um antes de atacar outro.",
            ShardsErrorCode.NotEnoughExploreEnergy => "Energia de exploração insuficiente para o contra-ataque. Leve gemas de defesa ou espere regenerar.",
            ShardsErrorCode.SkillLocked => "Esta habilidade ainda não está liberada: falta nível do jogador ou outra habilidade.",
            ShardsErrorCode.DepositDefenseActive => "Derrube a defesa do depósito antes de extrair.",
            ShardsErrorCode.InvalidAttack => "Ataque inválido: informe gemas atacantes que causem dano.",
            ShardsErrorCode.CartFull => "O vagonete está cheio. Colete antes de minerar.",
            ShardsErrorCode.InvalidMineName => $"Nome inválido: use até {MineDTO.NameMaxLength} caracteres.",
            ShardsErrorCode.InvalidPotion => "Poção inválida.",
            ShardsErrorCode.PotionLocked => "A habilidade Alchemy ainda não permite esta poção.",
            ShardsErrorCode.PotionNotOwned => "Você não tem esta poção.",
            ShardsErrorCode.PotionDailyLimit => "Você já usou todas as poções de hoje.",
            ShardsErrorCode.EnergyFull => "A energia já está cheia.",
            ShardsErrorCode.InvalidCard => "Carta inválida.",
            ShardsErrorCode.CardNotObtained => "Você ainda não obteve esta carta.",
            ShardsErrorCode.CardAlreadyClaimed => "A recompensa desta carta já foi resgatada.",
            ShardsErrorCode.IncursionNotFound => "Incursão não encontrada.",
            ShardsErrorCode.IncursionExpired => "Esta rota já expirou.",
            ShardsErrorCode.IncursionLocked => "Libere esta rota com a habilidade Incursões.",
            ShardsErrorCode.IncursionAlreadyDone => "Você já fez esta rota nesta semana.",
            ShardsErrorCode.GolemBusy => "O golem está ocupado.",
            ShardsErrorCode.IncursionNotRunning => "O golem não está em incursão.",
            ShardsErrorCode.IncursionNotFinished => "O golem ainda não voltou.",
            ShardsErrorCode.InvalidSupplies => "O golem não vence nem a primeira câmara com essa carga.",
            ShardsErrorCode.GolemOverloaded => "O golem não aguenta tantas gemas.",
            ShardsErrorCode.InvalidNickname => $"Apelido inválido: use de {PlayerDTO.NicknameMinLength} a {PlayerDTO.NicknameMaxLength} letras ou números.",
            ShardsErrorCode.NicknameTaken => "Este apelido já está em uso.",
            ShardsErrorCode.VeinNotFound => "Mina não encontrada.",
            ShardsErrorCode.VeinOccupied => "Outro minerador chegou primeiro.",
            ShardsErrorCode.VeinRecovering => "O veio ainda está se recuperando.",
            ShardsErrorCode.OwnVein => "Você não pode minerar o veio da sua própria mina.",
            ShardsErrorCode.NoVein => "Escolha uma mina para minerar.",
            ShardsErrorCode.AbandonedMineClosed => "A mina abandonada está fechada: há outra mina para você minerar.",
            ShardsErrorCode.InvalidVeinFee => "A taxa deve ficar entre 0% e o limite do jogo.",
            ShardsErrorCode.VeinFeeChanged => "O dono mudou a taxa desta mina. Confira o novo valor.",
            ShardsErrorCode.VeinUpgradeLocked => "A habilidade VeinCapacity ainda não permite este nível do veio.",
            ShardsErrorCode.VeinMaxLevel => "O veio desta mina já está no nível máximo.",
            ShardsErrorCode.InvalidTimes => "Quantidade de ações inválida.",
            ShardsErrorCode.ConcurrencyConflict => "A operação conflitou com outra em andamento. Tente novamente.",
            _ => "Erro de regra do jogo.",
        };

        /// <summary>
        /// Entradas que podem vir inválidas (skill no corpo, missão na rota) chegam como texto e são convertidas aqui,
        /// para o erro sair no formato { code, message } e não no ProblemDetails automático do ASP.NET.
        /// Aceita só o nome do valor (sem número) e ignora maiúsculas.
        /// </summary>
        public static SkillType ParseSkillType(string? value) =>
            TryParseName(value, out SkillType result) ? result : throw new ShardsException(ShardsErrorCode.InvalidSkill);

        public static MissionType ParseMissionType(string? value) =>
            TryParseName(value, out MissionType result) ? result : throw new ShardsException(ShardsErrorCode.MissionNotFound);

        public static OreType ParseProduction(string? value) =>
            TryParseName(value, out OreType result) ? result : throw new ShardsException(ShardsErrorCode.InvalidProduction);

        public static DailyMissionType ParseDailyType(string? value) =>
            TryParseName(value, out DailyMissionType result) ? result : throw new ShardsException(ShardsErrorCode.DailyNotFound);

        public static PotionType ParsePotion(string? value) =>
            TryParseName(value, out PotionType result) ? result : throw new ShardsException(ShardsErrorCode.InvalidPotion);

        public static OreType ParseCardOre(string? value) =>
            TryParseName(value, out OreType result) ? result : throw new ShardsException(ShardsErrorCode.InvalidCard);

        public static ItemStage ParseCardStage(string? value) =>
            TryParseName(value, out ItemStage result) ? result : throw new ShardsException(ShardsErrorCode.InvalidCard);

        /// <summary>Gema da oficina: qualquer minério menos o quartzo (moeda, sem estágios).</summary>
        public static OreType ParseGem(string? value) =>
            TryParseName(value, out OreType result) && result != OreType.Quartz ? result : throw new ShardsException(ShardsErrorCode.InvalidGem);

        /// <summary>Estágio que a oficina produz: Polished ou Faceted (Raw não se fabrica).</summary>
        public static ItemStage ParseCraftStage(string? value) =>
            TryParseName(value, out ItemStage result) && result != ItemStage.Raw ? result : throw new ShardsException(ShardsErrorCode.InvalidStage);

        /// <summary>
        /// Nome da mina: sem espaços nas pontas nem repetidos; vazio vira nulo (volta ao padrão).
        /// Recusa caracteres de controle (quebra de linha, tabulação) e mais de MineDTO.NameMaxLength caracteres.
        /// </summary>
        public static string? ParseMineName(string? value)
        {
            if (value is null) return null;
            if (value.Any(char.IsControl)) throw new ShardsException(ShardsErrorCode.InvalidMineName);

            // sem separador informado, Split corta em qualquer espaço em branco
            string name = string.Join(' ', value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
            if (name.Length > MineDTO.NameMaxLength) throw new ShardsException(ShardsErrorCode.InvalidMineName);

            return name.Length == 0 ? null : name;
        }

        private static bool TryParseName<T>(string? value, out T result) where T : struct, Enum
        {
            result = default;

            // começa com letra e só tem letras e números (ex.: CartLevel3): Enum.TryParse também aceita número ("1") e lista com vírgula ("A,B", que vira o OR dos valores)
            string name = value?.Trim() ?? "";
            if (name.Length == 0 || !char.IsLetter(name[0]) || !name.All(char.IsLetterOrDigit)) return false;

            return Enum.TryParse(name, ignoreCase: true, out result) && Enum.IsDefined(result);
        }
    }
}
