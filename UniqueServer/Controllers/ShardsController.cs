using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.RateLimiting;
using Shards.Model.Errors;
using Shards.Model.Req;
using Shards.Model.Res;
using Shards.Service;

namespace UniqueServer.Controllers
{
    [Route("[Controller]")]
    [ApiController]
    [Authorize]
    [EnableRateLimiting(ShardsRateLimit.PolicyName)]
    public class ShardsController(IPlayerService playerService, IMineService mineService, IVeinService veinService, IPlayerSkillService playerSkillService, IPlayerMissionService playerMissionService, IInventoryService inventoryService, IWorkshopService workshopService, IPotionService potionService, IDailyService dailyService, IDepositService depositService, ICollectionService collectionService, IIncursionService incursionService, IGolemWorldService golemWorldService, INicknameService nicknameService) : BaseController
    {
        /// <summary>
        /// Troca uma oferta de depósito intocada da semana por outra no mesmo slot. A primeira troca da semana é grátis;
        /// as seguintes custam quartzo (500, 1.000, 2.000...). Depósito já atacado ou expirado não pode ser trocado.
        /// </summary>
        [HttpPost("deposits/{id:int}/rotate")]
        [ProducesResponseType<RotateDepositRes>(StatusCodes.Status200OK)]
        [ProducesResponseType<ShardsErrorRes>(StatusCodes.Status400BadRequest)]
        [ProducesResponseType<ShardsErrorRes>(StatusCodes.Status409Conflict)]
        public Task<IActionResult> RotateDeposit(int id) => RunAsync(() => depositService.RotateAsync(Uid, id));

        /// <summary>
        /// Ataca um depósito com gemas lapidadas (Polished ou Faceted), que são consumidas. O depósito contra-ataca: o que as gemas de
        /// defesa não absorvem tira energia de exploração. Com "preview": true só calcula (dano, gemas, contra-ataque, energia) e não grava.
        /// </summary>
        [HttpPost("deposits/{id:int}/attack")]
        [ProducesResponseType<AttackDepositRes>(StatusCodes.Status200OK)]
        [ProducesResponseType<ShardsErrorRes>(StatusCodes.Status400BadRequest)]
        [ProducesResponseType<ShardsErrorRes>(StatusCodes.Status409Conflict)]
        public Task<IActionResult> AttackDeposit(int id, [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] AttackDepositReq? req) =>
            RunAsync(() => depositService.AttackAsync(Uid, id, req));

        /// <summary>
        /// Extrai ametista de um depósito de defesa já derrubada: 1 ponto de energia de exploração por unidade. O body é opcional
        /// (sem ele, 1 unidade); extrai no máximo o estoque restante e, ao zerar, o depósito se esgota.
        /// </summary>
        [HttpPost("deposits/{id:int}/mine")]
        [ProducesResponseType<MineDepositRes>(StatusCodes.Status200OK)]
        [ProducesResponseType<ShardsErrorRes>(StatusCodes.Status400BadRequest)]
        [ProducesResponseType<ShardsErrorRes>(StatusCodes.Status409Conflict)]
        public Task<IActionResult> MineDeposit(int id, [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] MineReq? req) =>
            RunAsync(() => depositService.MineAsync(Uid, id, req?.Times ?? 1));

        /// <summary>
        /// Envia o golem numa rota com a carga informada (quartzo, gemas de ataque e de defesa), que sai do inventário. Os prêmios e as sobras
        /// vêm na coleta. Com "preview": true só calcula o resultado e não grava; o que impediria o envio vem em "blocker".
        /// </summary>
        [HttpPost("incursions/{id:int}/send")]
        [ProducesResponseType<SendIncursionRes>(StatusCodes.Status200OK)]
        [ProducesResponseType<ShardsErrorRes>(StatusCodes.Status400BadRequest)]
        [ProducesResponseType<ShardsErrorRes>(StatusCodes.Status409Conflict)]
        public Task<IActionResult> SendIncursion(int id, [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] SendIncursionReq? req) =>
            RunAsync(() => incursionService.SendAsync(Uid, id, req));

        /// <summary>Sugere uma carga para a rota com o que o jogador tem, no formato do send. Vazia se não der para vencer a primeira câmara.</summary>
        [HttpPost("incursions/{id:int}/suggest")]
        [ProducesResponseType<SuggestIncursionRes>(StatusCodes.Status200OK)]
        [ProducesResponseType<ShardsErrorRes>(StatusCodes.Status400BadRequest)]
        public Task<IActionResult> SuggestIncursion(int id) => RunAsync(() => incursionService.SuggestAsync(Uid, id));

        /// <summary>
        /// Chama o golem de volta. Valem as câmaras já concluídas; da câmara em andamento perde-se só o custo fixo de quartzo.
        /// Os prêmios e as sobras são entregues em seguida, na coleta.
        /// </summary>
        [HttpPost("incursions/{id:int}/recall")]
        [ProducesResponseType<RecallIncursionRes>(StatusCodes.Status200OK)]
        [ProducesResponseType<ShardsErrorRes>(StatusCodes.Status400BadRequest)]
        [ProducesResponseType<ShardsErrorRes>(StatusCodes.Status409Conflict)]
        public Task<IActionResult> RecallIncursion(int id) => RunAsync(() => incursionService.RecallAsync(Uid, id));

        /// <summary>Coleta uma incursão terminada: prêmios, XP e o que o golem não usou. Libera o golem para outra rota.</summary>
        [HttpPost("incursions/{id:int}/collect")]
        [ProducesResponseType<CollectIncursionRes>(StatusCodes.Status200OK)]
        [ProducesResponseType<ShardsErrorRes>(StatusCodes.Status400BadRequest)]
        [ProducesResponseType<ShardsErrorRes>(StatusCodes.Status409Conflict)]
        public Task<IActionResult> CollectIncursion(int id) => RunAsync(() => incursionService.CollectAsync(Uid, id));

        /// <summary>
        /// Os golens dos outros jogadores: em rota agora e os que voltaram há pouco. Só leitura; exige a skill Incursions.
        /// De uma rota em andamento vêm só as câmaras já vencidas, sem a carga nem a hora da volta.
        /// </summary>
        [HttpGet("golems/world")]
        [ProducesResponseType<GolemsWorldRes>(StatusCodes.Status200OK)]
        [ProducesResponseType<ShardsErrorRes>(StatusCodes.Status400BadRequest)]
        public Task<IActionResult> GetGolemsWorld() => RunAsync(() => golemWorldService.GetAsync(Uid));

        /// <summary>Troca o apelido que os outros jogadores veem (3 a 20 caracteres, único), de graça. Nulo ou vazio volta ao nome automático.</summary>
        [HttpPost("player/nickname")]
        [ProducesResponseType<SetNicknameRes>(StatusCodes.Status200OK)]
        [ProducesResponseType<ShardsErrorRes>(StatusCodes.Status400BadRequest)]
        [ProducesResponseType<ShardsErrorRes>(StatusCodes.Status409Conflict)]
        public Task<IActionResult> SetNickname([FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] SetNicknameReq? req) =>
            RunAsync(() => nicknameService.SetAsync(Uid, req?.Nickname));

        /// <summary>Resgata o baú de hoje (exige todas as missões diárias resgatadas) e atualiza a sequência de dias.</summary>
        [HttpPost("daily/chest/claim")]
        [ProducesResponseType<DailyClaimRes>(StatusCodes.Status200OK)]
        [ProducesResponseType<ShardsErrorRes>(StatusCodes.Status400BadRequest)]
        [ProducesResponseType<ShardsErrorRes>(StatusCodes.Status409Conflict)]
        public Task<IActionResult> ClaimDailyChest() => RunAsync(() => dailyService.ClaimChestAsync(Uid));

        /// <summary>Resgata a recompensa de uma missão diária concluída hoje (ex.: Energy).</summary>
        [HttpPost("daily/{type}/claim")]
        [ProducesResponseType<DailyClaimRes>(StatusCodes.Status200OK)]
        [ProducesResponseType<ShardsErrorRes>(StatusCodes.Status400BadRequest)]
        [ProducesResponseType<ShardsErrorRes>(StatusCodes.Status409Conflict)]
        public Task<IActionResult> ClaimDaily(string type) => RunAsync(() => dailyService.ClaimAsync(Uid, type));

        /// <summary>
        /// Oficina de Lapidação: gasta gemas do estágio anterior e minério bruto e produz gemas Polished ou Faceted
        /// (instantâneo, sem risco). Exige a skill Workshop (nível 1 = Polished, nível 2 = Faceted).
        /// </summary>
        [HttpPost("workshop/craft")]
        [ProducesResponseType<CraftRes>(StatusCodes.Status200OK)]
        [ProducesResponseType<ShardsErrorRes>(StatusCodes.Status400BadRequest)]
        [ProducesResponseType<ShardsErrorRes>(StatusCodes.Status409Conflict)]
        public Task<IActionResult> Craft([FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] CraftReq? req) =>
            RunAsync(() => workshopService.CraftAsync(Uid, req?.Gem, req?.Stage, req?.Times ?? 1));

        /// <summary>Cria poções de energia misturando gemas brutas (instantâneo). Exige a skill Alchemy no nível da receita.</summary>
        [HttpPost("workshop/brew")]
        [ProducesResponseType<BrewRes>(StatusCodes.Status200OK)]
        [ProducesResponseType<ShardsErrorRes>(StatusCodes.Status400BadRequest)]
        [ProducesResponseType<ShardsErrorRes>(StatusCodes.Status409Conflict)]
        public Task<IActionResult> Brew([FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] BrewReq? req) =>
            RunAsync(() => potionService.BrewAsync(Uid, req?.Type, req?.Times ?? 1));

        /// <summary>Usa 1 poção guardada (ex.: Mining): soma energia até o teto da barra. Há um limite de usos por barra por dia do jogo.</summary>
        [HttpPost("potions/{type}/use")]
        [ProducesResponseType<UsePotionRes>(StatusCodes.Status200OK)]
        [ProducesResponseType<ShardsErrorRes>(StatusCodes.Status400BadRequest)]
        [ProducesResponseType<ShardsErrorRes>(StatusCodes.Status409Conflict)]
        public Task<IActionResult> UsePotion(string type) => RunAsync(() => potionService.UseAsync(Uid, type));

        /// <summary>Marca a carta de um minério (ex.: Ruby) como vista: os acabamentos já obtidos deixam de ser novidade.</summary>
        [HttpPost("collection/{oreType}/seen")]
        [ProducesResponseType<List<CollectionCardRes>>(StatusCodes.Status200OK)]
        [ProducesResponseType<ShardsErrorRes>(StatusCodes.Status400BadRequest)]
        [ProducesResponseType<ShardsErrorRes>(StatusCodes.Status409Conflict)]
        public Task<IActionResult> MarkCardSeen(string oreType) => RunAsync(() => collectionService.MarkSeenAsync(Uid, oreType));

        /// <summary>Resgata a recompensa de um acabamento obtido (ex.: Ruby, Polished). Uma vez só por acabamento.</summary>
        [HttpPost("collection/{oreType}/{stage}/claim")]
        [ProducesResponseType<CollectionClaimRes>(StatusCodes.Status200OK)]
        [ProducesResponseType<ShardsErrorRes>(StatusCodes.Status400BadRequest)]
        [ProducesResponseType<ShardsErrorRes>(StatusCodes.Status409Conflict)]
        public Task<IActionResult> ClaimCard(string oreType, string stage) => RunAsync(() => collectionService.ClaimAsync(Uid, oreType, stage));

        /// <summary>Inventário completo por minério e estágio (bruto, polido, facetado); só itens com quantidade maior que zero.</summary>
        [HttpGet("inventory")]
        [ProducesResponseType<InventoryRes>(StatusCodes.Status200OK)]
        public Task<IActionResult> GetInventory() => RunAsync(() => inventoryService.GetAsync(Uid));

        /// <summary>Estado completo do jogador. Cria o jogador (Mina 1 e Missão 1) no primeiro acesso.</summary>
        [HttpGet("state")]
        [ProducesResponseType<ShardsStateRes>(StatusCodes.Status200OK)]
        public Task<IActionResult> GetState() => RunAsync(() => playerService.GetStateAsync(Uid));

        /// <summary>Mineração ativa. O body é opcional: sem ele, 1 mineração. Com times, até o máximo configurado.</summary>
        [HttpPost("mines/{mineNumber:int}/mine")]
        [ProducesResponseType<MineRes>(StatusCodes.Status200OK)]
        [ProducesResponseType<ShardsErrorRes>(StatusCodes.Status400BadRequest)]
        [ProducesResponseType<ShardsErrorRes>(StatusCodes.Status409Conflict)]
        public Task<IActionResult> Mine(int mineNumber, [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] MineReq? req) =>
            RunAsync(() => mineService.MineAsync(Uid, mineNumber, req?.Times ?? 1));

        /// <summary>
        /// Os veios, onde a energia é gasta: a mina que o jogador ocupa, até 20 minas de outros jogadores que ele pode ocupar e a mina abandonada,
        /// que só aparece quando não há nenhuma. oreType (ex.: Ruby) filtra as disponíveis. sort=fee põe a menor
        /// taxa primeiro; sem ele, vem primeiro o veio mais cheio. Só leitura.
        /// </summary>
        [HttpGet("veins")]
        [ProducesResponseType<VeinsRes>(StatusCodes.Status200OK)]
        [ProducesResponseType<ShardsErrorRes>(StatusCodes.Status400BadRequest)]
        public Task<IActionResult> GetVeins([FromQuery] string? oreType, [FromQuery] string? sort) => RunAsync(() => veinService.GetAsync(Uid, oreType, sort));

        /// <summary>
        /// Ocupa a mina de outro jogador (ownerId é o publicId do dono), saindo da atual. Uma mina por jogador, um minerador por mina,
        /// e só com pelo menos metade do veio. feePercent é a taxa vista na tela (ausente = 0); se for outra, VeinFeeChanged.
        /// O minério e a taxa ficam fixados; 72 h sem minerar e a vaga termina.
        /// </summary>
        [HttpPost("veins/occupy")]
        [ProducesResponseType<OccupyVeinRes>(StatusCodes.Status200OK)]
        [ProducesResponseType<ShardsErrorRes>(StatusCodes.Status400BadRequest)]
        [ProducesResponseType<ShardsErrorRes>(StatusCodes.Status409Conflict)]
        public Task<IActionResult> OccupyVein([FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] OccupyVeinReq? req) =>
            RunAsync(() => veinService.OccupyAsync(Uid, req));

        /// <summary>
        /// Minera o veio da mina ocupada. O minério vai direto para o inventário. Se times passar do que resta, minera e cobra só o que resta.
        /// </summary>
        [HttpPost("veins/mine")]
        [ProducesResponseType<MineVeinRes>(StatusCodes.Status200OK)]
        [ProducesResponseType<ShardsErrorRes>(StatusCodes.Status400BadRequest)]
        [ProducesResponseType<ShardsErrorRes>(StatusCodes.Status409Conflict)]
        public Task<IActionResult> MineVein([FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] MineReq? req) =>
            RunAsync(() => veinService.MineAsync(Uid, req?.Times ?? 1));

        /// <summary>Minera na mina abandonada (quartzo). Fechada (AbandonedMineClosed) se o jogador ocupa uma mina ou há uma que ele pode ocupar.</summary>
        [HttpPost("veins/abandoned/mine")]
        [ProducesResponseType<MineVeinRes>(StatusCodes.Status200OK)]
        [ProducesResponseType<ShardsErrorRes>(StatusCodes.Status400BadRequest)]
        [ProducesResponseType<ShardsErrorRes>(StatusCodes.Status409Conflict)]
        public Task<IActionResult> MineAbandoned([FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] MineReq? req) =>
            RunAsync(() => veinService.MineAbandonedAsync(Uid, req?.Times ?? 1));

        /// <summary>Sai da mina ocupada. Sem ocupação, não faz nada.</summary>
        [HttpPost("veins/leave")]
        [ProducesResponseType(StatusCodes.Status204NoContent)]
        [ProducesResponseType<ShardsErrorRes>(StatusCodes.Status400BadRequest)]
        [ProducesResponseType<ShardsErrorRes>(StatusCodes.Status409Conflict)]
        public async Task<IActionResult> LeaveVein() =>
            await RunAsync(() => veinService.LeaveAsync(Uid)) is { } result and not OkObjectResult ? result : NoContent();

        /// <summary>Esvazia o vagonete da mina, passando os minérios acumulados para o inventário, e entrega a taxa paga pelos visitantes.</summary>
        [HttpPost("mines/{mineNumber:int}/collect-cart")]
        [ProducesResponseType<CollectCartRes>(StatusCodes.Status200OK)]
        [ProducesResponseType<ShardsErrorRes>(StatusCodes.Status400BadRequest)]
        [ProducesResponseType<ShardsErrorRes>(StatusCodes.Status409Conflict)]
        public Task<IActionResult> CollectCart(int mineNumber) => RunAsync(() => mineService.CollectCartAsync(Uid, mineNumber));

        /// <summary>
        /// Muda o tipo de produção da mina (ex.: Sapphire), pagando o custo em minério. Voltar para Quartz é de graça.
        /// O vagonete é esvaziado antes, com a produção antiga.
        /// </summary>
        [HttpPost("mines/{mineNumber:int}/production")]
        [ProducesResponseType<SetProductionRes>(StatusCodes.Status200OK)]
        [ProducesResponseType<ShardsErrorRes>(StatusCodes.Status400BadRequest)]
        [ProducesResponseType<ShardsErrorRes>(StatusCodes.Status409Conflict)]
        public Task<IActionResult> SetProduction(int mineNumber, [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] SetProductionReq? req) =>
            RunAsync(() => mineService.SetProductionAsync(Uid, mineNumber, req?.Focus));

        /// <summary>Dá um nome à mina (até 20 caracteres), de graça. Nulo ou vazio volta ao padrão.</summary>
        [HttpPost("mines/{mineNumber:int}/rename")]
        [ProducesResponseType<RenameMineRes>(StatusCodes.Status200OK)]
        [ProducesResponseType<ShardsErrorRes>(StatusCodes.Status400BadRequest)]
        [ProducesResponseType<ShardsErrorRes>(StatusCodes.Status409Conflict)]
        public Task<IActionResult> RenameMine(int mineNumber, [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] RenameMineReq? req) =>
            RunAsync(() => mineService.RenameAsync(Uid, mineNumber, req?.Name));

        /// <summary>
        /// Sobe o vagonete da mina para o próximo nível, pagando o custo em minério. Exige a skill CartCapacity no nível (teto).
        /// O vagonete é esvaziado antes.
        /// </summary>
        [HttpPost("mines/{mineNumber:int}/upgrade-cart")]
        [ProducesResponseType<UpgradeCartRes>(StatusCodes.Status200OK)]
        [ProducesResponseType<ShardsErrorRes>(StatusCodes.Status400BadRequest)]
        [ProducesResponseType<ShardsErrorRes>(StatusCodes.Status409Conflict)]
        public Task<IActionResult> UpgradeCart(int mineNumber) => RunAsync(() => mineService.UpgradeCartAsync(Uid, mineNumber));

        /// <summary>
        /// Amplia o veio da mina para o próximo nível, pagando o custo em minério. Exige a skill VeinCapacity no nível (teto).
        /// Funciona também com alguém minerando nela.
        /// </summary>
        [HttpPost("mines/{mineNumber:int}/upgrade-vein")]
        [ProducesResponseType<UpgradeVeinRes>(StatusCodes.Status200OK)]
        [ProducesResponseType<ShardsErrorRes>(StatusCodes.Status400BadRequest)]
        [ProducesResponseType<ShardsErrorRes>(StatusCodes.Status409Conflict)]
        public Task<IActionResult> UpgradeVein(int mineNumber) => RunAsync(() => mineService.UpgradeVeinAsync(Uid, mineNumber));

        /// <summary>Define a taxa da mina, de 0 a 10% do minério base dos visitantes. De graça; só vale para o próximo visitante.</summary>
        [HttpPost("mines/{mineNumber:int}/vein-fee")]
        [ProducesResponseType<SetVeinFeeRes>(StatusCodes.Status200OK)]
        [ProducesResponseType<ShardsErrorRes>(StatusCodes.Status400BadRequest)]
        [ProducesResponseType<ShardsErrorRes>(StatusCodes.Status409Conflict)]
        public Task<IActionResult> SetVeinFee(int mineNumber, [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] SetVeinFeeReq? req) =>
            RunAsync(() => mineService.SetVeinFeeAsync(Uid, mineNumber, req?.FeePercent));

        /// <summary>Compra a próxima mina, debitando o custo (150 Bronze + 30 Prata para a Mina 2).</summary>
        [HttpPost("mines/unlock")]
        [ProducesResponseType<UnlockMineRes>(StatusCodes.Status200OK)]
        [ProducesResponseType<ShardsErrorRes>(StatusCodes.Status400BadRequest)]
        [ProducesResponseType<ShardsErrorRes>(StatusCodes.Status409Conflict)]
        public Task<IActionResult> UnlockMine() => RunAsync(() => mineService.UnlockNextAsync(Uid));

        /// <summary>Gasta 1 ponto de habilidade na skill informada (ex.: "DoubleDrop").</summary>
        [HttpPost("skills/distribute")]
        [ProducesResponseType<DistributeSkillRes>(StatusCodes.Status200OK)]
        [ProducesResponseType<ShardsErrorRes>(StatusCodes.Status400BadRequest)]
        [ProducesResponseType<ShardsErrorRes>(StatusCodes.Status409Conflict)]
        public Task<IActionResult> DistributeSkill([FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] DistributeSkillReq? req) =>
            RunAsync(() => playerSkillService.DistributeAsync(Uid, req?.SkillType));

        /// <summary>Resgata a recompensa de uma missão concluída e libera a próxima.</summary>
        [HttpPost("missions/{missionType}/claim")]
        [ProducesResponseType<ClaimMissionRes>(StatusCodes.Status200OK)]
        [ProducesResponseType<ShardsErrorRes>(StatusCodes.Status400BadRequest)]
        [ProducesResponseType<ShardsErrorRes>(StatusCodes.Status409Conflict)]
        public Task<IActionResult> ClaimMission(string missionType) => RunAsync(() => playerMissionService.ClaimAsync(Uid, missionType));

        /// <summary>
        /// Executa uma ação do jogo e traduz ShardsException para { code, message } com o status HTTP do código
        /// (400 para regra de negócio, 409 para conflito de concorrência).
        /// </summary>
        protected async Task<IActionResult> RunAsync<T>(Func<Task<T>> action)
        {
            try
            {
                return Ok(await action());
            }
            catch (ShardsException ex)
            {
                return StatusCode(ShardsErrors.StatusCodeOf(ex.Code), ex.ToResponse());
            }
        }
    }
}
