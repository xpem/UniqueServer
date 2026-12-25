using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Inventory.Repo.Migrations
{
    /// <inheritdoc />
    public partial class AddItemInactive : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "Inactive",
                table: "Item",
                type: "boolean",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Inactive",
                table: "Item");
        }
    }
}
