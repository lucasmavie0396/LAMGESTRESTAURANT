using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LAMGestRestaurant.Infrastructure.Dados.Migracoes
{
    /// <inheritdoc />
    public partial class ZonasPorPosto : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "ZonaId",
                table: "Pedidos",
                type: "int",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "ZonasPostos",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ZonaId = table.Column<int>(type: "int", nullable: false),
                    TerminalId = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ZonasPostos", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ZonasPostos_Terminais_TerminalId",
                        column: x => x.TerminalId,
                        principalTable: "Terminais",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ZonasPostos_Zonas_ZonaId",
                        column: x => x.ZonaId,
                        principalTable: "Zonas",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Pedidos_ZonaId",
                table: "Pedidos",
                column: "ZonaId");

            migrationBuilder.CreateIndex(
                name: "IX_ZonasPostos_TerminalId",
                table: "ZonasPostos",
                column: "TerminalId");

            migrationBuilder.CreateIndex(
                name: "IX_ZonasPostos_ZonaId_TerminalId",
                table: "ZonasPostos",
                columns: new[] { "ZonaId", "TerminalId" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_Pedidos_Zonas_ZonaId",
                table: "Pedidos",
                column: "ZonaId",
                principalTable: "Zonas",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            // Pedidos de mesa anteriores: a zona é a da mesa actual (o melhor que se sabe).
            migrationBuilder.Sql("UPDATE p SET p.ZonaId = m.ZonaId FROM Pedidos p JOIN Mesas m ON m.Id = p.MesaId WHERE p.ZonaId IS NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Pedidos_Zonas_ZonaId",
                table: "Pedidos");

            migrationBuilder.DropTable(
                name: "ZonasPostos");

            migrationBuilder.DropIndex(
                name: "IX_Pedidos_ZonaId",
                table: "Pedidos");

            migrationBuilder.DropColumn(
                name: "ZonaId",
                table: "Pedidos");
        }
    }
}
