using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LAMGestRestaurant.Infrastructure.Dados.Migracoes
{
    /// <inheritdoc />
    public partial class EnvioEscPos : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "Colunas",
                table: "Impressoras",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Envio",
                table: "Impressoras",
                type: "nvarchar(30)",
                maxLength: 30,
                nullable: false,
                defaultValue: "Driver");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Colunas",
                table: "Impressoras");

            migrationBuilder.DropColumn(
                name: "Envio",
                table: "Impressoras");
        }
    }
}
