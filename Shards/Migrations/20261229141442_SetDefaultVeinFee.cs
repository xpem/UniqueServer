using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Shards.Migrations
{
    /// <inheritdoc />
    public partial class SetDefaultVeinFee : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // 5 = Shards:Balance:Veins:DefaultFeePercent. Aplicar junto com AddVeinFeeAndLevel, antes de os donos poderem escolher a taxa:
            // depois disso, apagaria a escolha deles. OccupantFee não muda: quem já está em uma mina continua com a taxa com que entrou
            migrationBuilder.Sql("""UPDATE "MineVein" SET "FeePercent" = 5;""");

            // a mina que o backend anterior criar até a publicação também nasce com a taxa padrão
            migrationBuilder.Sql("""ALTER TABLE "MineVein" ALTER COLUMN "FeePercent" SET DEFAULT 5;""");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // as taxas ficam como estão: 5 também é válido antes, e zerar apagaria o que os donos escolheram
            migrationBuilder.Sql("""ALTER TABLE "MineVein" ALTER COLUMN "FeePercent" SET DEFAULT 0;""");
        }
    }
}
