using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LAMGestRestaurant.Infrastructure.Dados.Migracoes
{
    /// <inheritdoc />
    public partial class MenusMaisModelos : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "CorDestaque",
                table: "Menus",
                type: "nvarchar(7)",
                maxLength: 7,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "LetraGrande",
                table: "Menus",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "PratoDoDiaId",
                table: "Menus",
                type: "int",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Menus_PratoDoDiaId",
                table: "Menus",
                column: "PratoDoDiaId");

            migrationBuilder.AddForeignKey(
                name: "FK_Menus_Produtos_PratoDoDiaId",
                table: "Menus",
                column: "PratoDoDiaId",
                principalTable: "Produtos",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Menus_Produtos_PratoDoDiaId",
                table: "Menus");

            migrationBuilder.DropIndex(
                name: "IX_Menus_PratoDoDiaId",
                table: "Menus");

            migrationBuilder.DropColumn(
                name: "CorDestaque",
                table: "Menus");

            migrationBuilder.DropColumn(
                name: "LetraGrande",
                table: "Menus");

            migrationBuilder.DropColumn(
                name: "PratoDoDiaId",
                table: "Menus");
        }
    }
}
