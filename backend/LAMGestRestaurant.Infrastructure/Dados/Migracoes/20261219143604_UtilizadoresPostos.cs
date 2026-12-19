using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LAMGestRestaurant.Infrastructure.Dados.Migracoes
{
    /// <inheritdoc />
    public partial class UtilizadoresPostos : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "PinTamanho",
                table: "Utilizadores",
                type: "int",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "UtilizadoresPostos",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    UtilizadorId = table.Column<int>(type: "int", nullable: false),
                    TerminalId = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_UtilizadoresPostos", x => x.Id);
                    table.ForeignKey(
                        name: "FK_UtilizadoresPostos_Terminais_TerminalId",
                        column: x => x.TerminalId,
                        principalTable: "Terminais",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_UtilizadoresPostos_Utilizadores_UtilizadorId",
                        column: x => x.UtilizadorId,
                        principalTable: "Utilizadores",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_UtilizadoresPostos_TerminalId",
                table: "UtilizadoresPostos",
                column: "TerminalId");

            migrationBuilder.CreateIndex(
                name: "IX_UtilizadoresPostos_UtilizadorId_TerminalId",
                table: "UtilizadoresPostos",
                columns: new[] { "UtilizadorId", "TerminalId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "UtilizadoresPostos");

            migrationBuilder.DropColumn(
                name: "PinTamanho",
                table: "Utilizadores");
        }
    }
}
