using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LAMGestRestaurant.Infrastructure.Dados.Migracoes
{
    /// <inheritdoc />
    public partial class MesasZonasRetiradas : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Zonas_Nome",
                table: "Zonas");

            migrationBuilder.DropIndex(
                name: "IX_Mesas_Nome",
                table: "Mesas");

            migrationBuilder.AddColumn<bool>(
                name: "Retirada",
                table: "Zonas",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "Retirada",
                table: "Mesas",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateIndex(
                name: "IX_Zonas_Nome",
                table: "Zonas",
                column: "Nome",
                unique: true,
                filter: "[Retirada] = 0");

            migrationBuilder.CreateIndex(
                name: "IX_Mesas_Nome",
                table: "Mesas",
                column: "Nome",
                unique: true,
                filter: "[Retirada] = 0");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Zonas_Nome",
                table: "Zonas");

            migrationBuilder.DropIndex(
                name: "IX_Mesas_Nome",
                table: "Mesas");

            migrationBuilder.DropColumn(
                name: "Retirada",
                table: "Zonas");

            migrationBuilder.DropColumn(
                name: "Retirada",
                table: "Mesas");

            migrationBuilder.CreateIndex(
                name: "IX_Zonas_Nome",
                table: "Zonas",
                column: "Nome",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Mesas_Nome",
                table: "Mesas",
                column: "Nome",
                unique: true);
        }
    }
}
