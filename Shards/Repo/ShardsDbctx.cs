using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Shards.Model.DTO;

namespace Shards.Repo
{
    public class ShardsDbctx(DbContextOptions<ShardsDbctx> options) : DbContext(options)
    {
        public virtual DbSet<PlayerDTO> Player => Set<PlayerDTO>();

        public virtual DbSet<PlayerSkillDTO> PlayerSkill => Set<PlayerSkillDTO>();

        public virtual DbSet<MineDTO> Mine => Set<MineDTO>();

        public virtual DbSet<MineVeinDTO> MineVein => Set<MineVeinDTO>();

        public virtual DbSet<InventoryItemDTO> InventoryItem => Set<InventoryItemDTO>();

        public virtual DbSet<PlayerMissionDTO> PlayerMission => Set<PlayerMissionDTO>();

        public virtual DbSet<DailyMissionDTO> DailyMission => Set<DailyMissionDTO>();

        public virtual DbSet<DepositDTO> Deposit => Set<DepositDTO>();

        public virtual DbSet<PotionDTO> Potion => Set<PotionDTO>();

        public virtual DbSet<IncursionDTO> Incursion => Set<IncursionDTO>();

        public virtual DbSet<CollectionCardDTO> CollectionCard => Set<CollectionCardDTO>();

        //migrations
        //no console do gerenciador de pacotes selecione o projeto Shards:
        //EntityFrameworkCore\Add-Migration "15112026" -Context ShardsDbctx
        //EntityFrameworkCore\update-database -Context ShardsDbctx

        //to remove last migration snapshot
        //EntityFrameworkCore\Remove-Migration -Context ShardsDbctx

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);

            modelBuilder.UseIdentityByDefaultColumns();

            modelBuilder.Entity<PlayerDTO>(entity =>
            {
                entity.HasIndex(e => e.UserId)
                    .IsUnique()
                    .HasDatabaseName("IX_Player_UserId");

                entity.HasIndex(e => e.PublicId)
                    .IsUnique()
                    .HasDatabaseName("IX_Player_PublicId");

                // vários nulos são permitidos: só quem escolheu um apelido disputa o índice
                entity.HasIndex(e => e.NicknameKey)
                    .IsUnique()
                    .HasDatabaseName("IX_Player_NicknameKey");

                entity.Property(e => e.Nickname).HasMaxLength(PlayerDTO.NicknameMaxLength);
                entity.Property(e => e.NicknameKey).HasMaxLength(PlayerDTO.NicknameMaxLength);

                ConfigureVersion(entity);
            });

            modelBuilder.Entity<PlayerSkillDTO>(entity =>
            {
                entity.HasOne<PlayerDTO>().WithMany().HasForeignKey(e => e.PlayerId).OnDelete(DeleteBehavior.Cascade);

                entity.HasIndex(e => new { e.PlayerId, e.SkillType })
                    .IsUnique()
                    .HasDatabaseName("IX_PlayerSkill_PlayerId_SkillType");

                ConfigureVersion(entity);
            });

            modelBuilder.Entity<MineDTO>(entity =>
            {
                entity.HasOne(e => e.Owner).WithMany().HasForeignKey(e => e.PlayerId).OnDelete(DeleteBehavior.Cascade);

                entity.HasIndex(e => new { e.PlayerId, e.MineNumber })
                    .IsUnique()
                    .HasDatabaseName("IX_Mine_PlayerId_MineNumber");

                entity.Property(e => e.Name).HasMaxLength(MineDTO.NameMaxLength);

                // o padrão no banco faz as minas já existentes virarem Quartz ao aplicar a migration (CLR default seria 0)
                entity.Property(e => e.ProductionType).HasDefaultValue(OreType.Quartz).HasSentinel(OreType.Quartz);

                ConfigureOres(entity.Property(e => e.StoredOres));

                ConfigureVersion(entity);
            });

            modelBuilder.Entity<MineVeinDTO>(entity =>
            {
                entity.HasOne(e => e.Mine).WithOne(m => m.Vein).HasForeignKey<MineVeinDTO>(e => e.MineId).OnDelete(DeleteBehavior.Cascade);

                entity.HasIndex(e => e.MineId)
                    .IsUnique()
                    .HasDatabaseName("IX_MineVein_MineId");

                entity.HasOne(e => e.Occupant).WithMany().HasForeignKey(e => e.OccupantId).OnDelete(DeleteBehavior.SetNull);

                // uma mina por jogador; as livres têm nulo, que não disputa o índice
                entity.HasIndex(e => e.OccupantId)
                    .IsUnique()
                    .HasDatabaseName("IX_MineVein_OccupantId");

                ConfigureOres(entity.Property(e => e.FeeOres));

                ConfigureVersion(entity);
            });

            modelBuilder.Entity<InventoryItemDTO>(entity =>
            {
                entity.HasOne<PlayerDTO>().WithMany().HasForeignKey(e => e.PlayerId).OnDelete(DeleteBehavior.Cascade);

                entity.HasIndex(e => new { e.PlayerId, e.OreType, e.Stage })
                    .IsUnique()
                    .HasDatabaseName("IX_InventoryItem_PlayerId_OreType_Stage");

                ConfigureVersion(entity);
            });

            modelBuilder.Entity<PlayerMissionDTO>(entity =>
            {
                entity.HasOne<PlayerDTO>().WithMany().HasForeignKey(e => e.PlayerId).OnDelete(DeleteBehavior.Cascade);

                entity.HasIndex(e => new { e.PlayerId, e.MissionType })
                    .IsUnique()
                    .HasDatabaseName("IX_PlayerMission_PlayerId_MissionType");

                ConfigureVersion(entity);
            });

            modelBuilder.Entity<DailyMissionDTO>(entity =>
            {
                entity.HasOne<PlayerDTO>().WithMany().HasForeignKey(e => e.PlayerId).OnDelete(DeleteBehavior.Cascade);

                entity.HasIndex(e => new { e.PlayerId, e.Day, e.DailyType })
                    .IsUnique()
                    .HasDatabaseName("IX_DailyMission_PlayerId_Day_DailyType");

                ConfigureVersion(entity);
            });

            modelBuilder.Entity<PotionDTO>(entity =>
            {
                entity.HasOne<PlayerDTO>().WithMany().HasForeignKey(e => e.PlayerId).OnDelete(DeleteBehavior.Cascade);

                entity.HasIndex(e => new { e.PlayerId, e.PotionType })
                    .IsUnique()
                    .HasDatabaseName("IX_Potion_PlayerId_PotionType");

                ConfigureVersion(entity);
            });

            modelBuilder.Entity<CollectionCardDTO>(entity =>
            {
                entity.HasOne<PlayerDTO>().WithMany().HasForeignKey(e => e.PlayerId).OnDelete(DeleteBehavior.Cascade);

                entity.HasIndex(e => new { e.PlayerId, e.OreType, e.Stage })
                    .IsUnique()
                    .HasDatabaseName("IX_CollectionCard_PlayerId_OreType_Stage");

                ConfigureVersion(entity);
            });

            modelBuilder.Entity<DepositDTO>(entity =>
            {
                entity.HasOne<PlayerDTO>().WithMany().HasForeignKey(e => e.PlayerId).OnDelete(DeleteBehavior.Cascade);

                entity.HasIndex(e => new { e.PlayerId, e.WeekStart, e.Slot })
                    .IsUnique()
                    .HasDatabaseName("IX_Deposit_PlayerId_WeekStart_Slot");

                ConfigureVersion(entity);
            });

            modelBuilder.Entity<IncursionDTO>(entity =>
            {
                entity.HasOne<PlayerDTO>().WithMany().HasForeignKey(e => e.PlayerId).OnDelete(DeleteBehavior.Cascade);

                entity.HasIndex(e => new { e.PlayerId, e.WeekStart, e.Route })
                    .IsUnique()
                    .HasDatabaseName("IX_Incursion_PlayerId_WeekStart_Route");

                // um golem por vez: dois envios simultâneos em rotas diferentes não passam juntos
                entity.HasIndex(e => e.PlayerId)
                    .IsUnique()
                    .HasFilter("\"SentAtUtc\" IS NOT NULL AND \"CollectedAtUtc\" IS NULL")
                    .HasDatabaseName("IX_Incursion_PlayerId_Active");

                // a lista de golens do mundo busca pelo fim: no futuro (em rota) ou nas últimas horas (voltaram)
                entity.HasIndex(e => e.EndsAtUtc)
                    .HasDatabaseName("IX_Incursion_EndsAtUtc");

                ConfigureVersion(entity);
            });

            modelBuilder.Entity<IncursionChamberDTO>(entity =>
            {
                entity.HasOne<IncursionDTO>().WithMany(i => i.Chambers).HasForeignKey(e => e.IncursionId).OnDelete(DeleteBehavior.Cascade);

                entity.HasIndex(e => new { e.IncursionId, e.Number })
                    .IsUnique()
                    .HasDatabaseName("IX_IncursionChamber_IncursionId_Number");

                ConfigureVersion(entity);
            });

            modelBuilder.Entity<IncursionGemDTO>(entity =>
            {
                entity.HasOne<IncursionDTO>().WithMany(i => i.Gems).HasForeignKey(e => e.IncursionId).OnDelete(DeleteBehavior.Cascade);

                ConfigureVersion(entity);
            });
        }

        // minérios por tipo: JSON { "4": 3 } em coluna de texto (portável entre providers)
        private static void ConfigureOres(Microsoft.EntityFrameworkCore.Metadata.Builders.PropertyBuilder<Dictionary<OreType, int>> property) =>
            property
                .HasConversion(
                    v => JsonSerializer.Serialize(v, (JsonSerializerOptions?)null),
                    v => JsonSerializer.Deserialize<Dictionary<OreType, int>>(v, (JsonSerializerOptions?)null) ?? new Dictionary<OreType, int>(),
                    new ValueComparer<Dictionary<OreType, int>>(
                        (a, b) => a!.Count == b!.Count && !a.Except(b).Any(),
                        v => v.Aggregate(0, (h, kv) => HashCode.Combine(h, kv.Key, kv.Value)),
                        v => new Dictionary<OreType, int>(v)))
                .HasColumnType("text")
                .HasDefaultValueSql("'{}'");

        // token de concorrência otimista: coluna de sistema xmin do Postgres (não gera coluna na migration)
        private static void ConfigureVersion<T>(Microsoft.EntityFrameworkCore.Metadata.Builders.EntityTypeBuilder<T> entity) where T : class
        {
            entity.Property<uint>("Version")
                .HasColumnName("xmin")
                .HasColumnType("xid")
                .ValueGeneratedOnAddOrUpdate()
                .IsConcurrencyToken();
        }
    }
}
