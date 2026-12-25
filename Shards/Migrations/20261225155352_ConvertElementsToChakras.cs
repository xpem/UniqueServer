using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Shards.Migrations
{
    /// <summary>
    /// Os elementos viram chacras. Os números gravados continuam valendo (1 Fogo -> Raiz, 2 Água -> Visão, 3 Vento -> Coração);
    /// só os depósitos de ametista (Ore 7) mudam, de Vento para Coroa (4).
    /// </summary>
    public partial class ConvertElementsToChakras : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("UPDATE \"Deposit\" SET \"Element\" = 4 WHERE \"Ore\" = 7;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("UPDATE \"Deposit\" SET \"Element\" = 3 WHERE \"Ore\" = 7;");
        }
    }
}
