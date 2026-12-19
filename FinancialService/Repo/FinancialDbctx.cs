using FinancialService.Model.DTO;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace FinancialService.Repo
{
    public class FinancialDbctx(DbContextOptions<FinancialDbctx> options) : DbContext(options)
    {
        public virtual DbSet<TransactionCategoryDTO> TransactionCategory => Set<TransactionCategoryDTO>();

        public virtual DbSet<TransactionDTO> Transaction => Set<TransactionDTO>();

        public virtual DbSet<AccountDTO> Account => Set<AccountDTO>();

        public virtual DbSet<RecurringRuleDTO> RecurringRule => Set<RecurringRuleDTO>();

        public virtual DbSet<FinancialHistoricDTO> FinancialHistoric => Set<FinancialHistoricDTO>();

        //migrations
        //no console do gerenciador de pacotes selecione o dal referente:
        //EntityFrameworkCore\Add-Migration "202607221" -Context FinancialDbctx
        //EntityFrameworkCore\update-database -Context FinancialDbctx

        //to remove last migration snapshot
        //EntityFrameworkCore\Remove-Migration -Context FinancialDbctx 

        // Both overloads without parameters end up in these, so no repository can save without the historic.
        // It goes in the same SaveChanges: the data and its historic are saved together or not at all.
        public override int SaveChanges(bool acceptAllChangesOnSuccess)
        {
            foreach (EntityEntry entry in GetHistoricEntries())
                AddHistoric(entry, entry.State == EntityState.Added ? null : entry.GetDatabaseValues());

            return base.SaveChanges(acceptAllChangesOnSuccess);
        }

        public override async Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
        {
            foreach (EntityEntry entry in GetHistoricEntries())
                AddHistoric(entry, entry.State == EntityState.Added ? null : await entry.GetDatabaseValuesAsync(cancellationToken));

            return await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
        }

        private List<EntityEntry> GetHistoricEntries()
        {
            if (ChangeTracker.Entries<FinancialHistoricDTO>().Any(e => e.State is EntityState.Modified or EntityState.Deleted))
                throw new InvalidOperationException("The financial historic is append-only.");

            return [.. ChangeTracker.Entries().Where(FinancialHistoricBuilder.IsTracked)];
        }

        private void AddHistoric(EntityEntry entry, PropertyValues? stored)
        {
            if (FinancialHistoricBuilder.Build(entry, stored) is FinancialHistoricDTO historic)
                FinancialHistoric.Add(historic);
        }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);

            modelBuilder.UseIdentityByDefaultColumns();

            modelBuilder.Entity<TransactionDTO>(entity =>
            {
                entity.HasIndex(e => new { e.TransactionId, e.UserId })
                    .IsUnique()
                    .HasFilter("\"TransactionId\" IS NOT NULL")
                    .HasDatabaseName("IX_Transaction_TransactionId_UserId");

                entity.Property(e => e.Amount)
                    .HasPrecision(18, 2);
            });

            modelBuilder.Entity<TransactionCategoryDTO>(entity =>
            {
                entity.HasIndex(e => new { e.CategoryId, e.UserId })
                    .IsUnique()
                    .HasFilter("\"CategoryId\" IS NOT NULL")
                    .HasDatabaseName("IX_TransactionCategory_CategoryId_UserId");
            });

            modelBuilder.Entity<AccountDTO>(entity =>
            {
                entity.HasIndex(e => new { e.AccountId, e.UserId })
                    .IsUnique()
                    .HasFilter("\"AccountId\" IS NOT NULL")
                    .HasDatabaseName("IX_Account_AccountId_UserId");

                entity.Property(e => e.CurrentBalance)
                    .HasPrecision(18, 2);
            });

            modelBuilder.Entity<FinancialHistoricDTO>(entity =>
            {
                // history of one record
                entity.HasIndex(e => new { e.UserId, e.EntityType, e.EntityGuid });

                // latest changes of a user
                entity.HasIndex(e => new { e.UserId, e.CreatedAt });
            });

            modelBuilder.Entity<RecurringRuleDTO>(entity =>
            {
                entity.Property(e => e.Amount)
                    .HasPrecision(18, 2);
            });
        }
    }
}
