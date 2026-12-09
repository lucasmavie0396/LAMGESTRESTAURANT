using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LAMGestRestaurant.Infrastructure.Dados.Migracoes
{
    /// <inheritdoc />
    public partial class BipImpressoraPedidos : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "BipPedido",
                table: "Impressoras",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "TipoBip",
                table: "Impressoras",
                type: "nvarchar(30)",
                maxLength: 30,
                nullable: false,
                defaultValue: "Interno");

            migrationBuilder.AddColumn<int>(
                name: "VezesBip",
                table: "Impressoras",
                type: "int",
                nullable: false,
                defaultValue: 3);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "BipPedido",
                table: "Impressoras");

            migrationBuilder.DropColumn(
                name: "TipoBip",
                table: "Impressoras");

            migrationBuilder.DropColumn(
                name: "VezesBip",
                table: "Impressoras");
        }
    }
}
