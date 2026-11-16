using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Shards.Migrations
{
    /// <inheritdoc />
    public partial class AddMineStoredOres : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // minério da mineração ativa guardado no vagonete, por tipo (JSON); minas existentes começam com o vagonete sem minério guardado
            migrationBuilder.AddColumn<string>(
                name: "StoredOres",
                table: "Mine",
                type: "text",
                nullable: false,
                defaultValueSql: "'{}'");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "StoredOres",
                table: "Mine");
        }
    }
}
