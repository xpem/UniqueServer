using Microsoft.EntityFrameworkCore;
using Shards.Model.Errors;
using Shards.Model.DTO;
using Shards.Model.Errors;
using Shards.Repo;

namespace Shards.Service
{
    /// <summary>Buscas comuns dos comandos do jogo. As entidades voltam rastreadas, para o comando alterá-las e gravar.</summary>
    public static class ShardsQueries
    {
        public static async Task<PlayerDTO> GetPlayerAsync(ShardsDbctx ctx, int uid) =>
            await ctx.Player.FirstOrDefaultAsync(p => p.UserId == uid)
            ?? throw new ShardsException(ShardsErrorCode.PlayerNotFound);

        public static async Task<MineDTO> GetMineAsync(ShardsDbctx ctx, int playerId, int mineNumber) =>
            await ctx.Mine.Include(m => m.Vein!.Occupant).FirstOrDefaultAsync(m => m.PlayerId == playerId && m.MineNumber == mineNumber)
            ?? throw new ShardsException(ShardsErrorCode.MineNotFound);

        /// <summary>
        /// O veio em que o jogador está gravado, com a mina e o dono; nulo se em nenhum. A vaga pode já ter vencido (GameRules.IsVeinOccupied).
        /// </summary>
        public static Task<MineVeinDTO?> GetPlayerVeinAsync(ShardsDbctx ctx, int playerId) =>
            ctx.MineVein.Include(v => v.Mine!.Owner).FirstOrDefaultAsync(v => v.OccupantId == playerId);

        public static Task<List<InventoryItemDTO>> GetInventoryAsync(ShardsDbctx ctx, int playerId) =>
            ctx.InventoryItem.Where(i => i.PlayerId == playerId).ToListAsync();

        public static Task<List<PlayerMissionDTO>> GetMissionsAsync(ShardsDbctx ctx, int playerId) =>
            ctx.PlayerMission.Where(m => m.PlayerId == playerId).ToListAsync();

        public static Task<List<DailyMissionDTO>> GetDailyAsync(ShardsDbctx ctx, int playerId, DateOnly day) =>
            ctx.DailyMission.Where(d => d.PlayerId == playerId && d.Day == day).ToListAsync();

        /// <summary>Os depósitos que o jogador enxerga: as ofertas da semana corrente e os já atacados (abertos) de semanas anteriores.</summary>
        public static Task<List<DepositDTO>> GetDepositsAsync(ShardsDbctx ctx, int playerId, DateOnly week) =>
            ctx.Deposit.Where(d => d.PlayerId == playerId && (d.WeekStart == week || d.Status == DepositStatus.Open)).ToListAsync();

        /// <summary>As incursões que o jogador enxerga: as rotas da semana e a que ele enviou e ainda não coletou, de qualquer semana.</summary>
        public static Task<List<IncursionDTO>> GetIncursionsAsync(ShardsDbctx ctx, int playerId, DateOnly week) =>
            ctx.Incursion.Include(i => i.Chambers).Include(i => i.Gems)
                .Where(i => i.PlayerId == playerId && (i.WeekStart == week || (i.SentAtUtc != null && i.CollectedAtUtc == null)))
                .ToListAsync();

        /// <summary>As incursões já enviadas (de qualquer semana), sem câmaras e sem rastrear: é só o que as condições das missões leem.</summary>
        public static Task<List<IncursionDTO>> GetSentIncursionsAsync(ShardsDbctx ctx, int playerId) =>
            ctx.Incursion.AsNoTracking().Where(i => i.PlayerId == playerId && i.SentAtUtc != null).ToListAsync();

        /// <summary>Os depósitos que já foram atacados (de qualquer semana), sem rastrear: é só o que as condições das missões leem.</summary>
        public static Task<List<DepositDTO>> GetAttackedDepositsAsync(ShardsDbctx ctx, int playerId) =>
            ctx.Deposit.AsNoTracking().Where(d => d.PlayerId == playerId && (d.Status != DepositStatus.Sealed || d.DefenseCurrent < d.DefenseMax)).ToListAsync();

        public static Task<List<PotionDTO>> GetPotionsAsync(ShardsDbctx ctx, int playerId) =>
            ctx.Potion.Where(p => p.PlayerId == playerId).ToListAsync();

        public static Task<List<CollectionCardDTO>> GetCollectionAsync(ShardsDbctx ctx, int playerId) =>
            ctx.CollectionCard.Where(c => c.PlayerId == playerId).ToListAsync();

        public static async Task<int> GetSkillLevelAsync(ShardsDbctx ctx, int playerId, SkillType type) =>
            await ctx.PlayerSkill
                .Where(s => s.PlayerId == playerId && s.SkillType == type)
                .Select(s => s.Level)
                .FirstOrDefaultAsync();
    }
}
