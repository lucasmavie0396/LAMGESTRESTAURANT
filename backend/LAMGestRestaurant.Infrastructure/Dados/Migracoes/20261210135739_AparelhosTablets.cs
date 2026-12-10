using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LAMGestRestaurant.Infrastructure.Dados.Migracoes
{
    /// <inheritdoc />
    public partial class AparelhosTablets : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "TabletsMaximo",
                table: "Terminais",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "Aparelhos",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TerminalId = table.Column<int>(type: "int", nullable: false),
                    Nome = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: false),
                    Modelo = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    VersaoApp = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: true),
                    TokenHash = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    Estado = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    EmparelhadoEmUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    VistoEmUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    VistoEndereco = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    VistoUtilizadorId = table.Column<int>(type: "int", nullable: true),
                    BloqueadoEmUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    BloqueadoPorId = table.Column<int>(type: "int", nullable: true),
                    MotivoBloqueio = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    Zonas = table.Column<string>(type: "nvarchar(400)", maxLength: 400, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Aparelhos", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Aparelhos_Terminais_TerminalId",
                        column: x => x.TerminalId,
                        principalTable: "Terminais",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Aparelhos_Utilizadores_BloqueadoPorId",
                        column: x => x.BloqueadoPorId,
                        principalTable: "Utilizadores",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Aparelhos_BloqueadoPorId",
                table: "Aparelhos",
                column: "BloqueadoPorId");

            migrationBuilder.CreateIndex(
                name: "IX_Aparelhos_TerminalId_Estado",
                table: "Aparelhos",
                columns: new[] { "TerminalId", "Estado" });

            migrationBuilder.CreateIndex(
                name: "IX_Aparelhos_TokenHash",
                table: "Aparelhos",
                column: "TokenHash",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Aparelhos");

            migrationBuilder.DropColumn(
                name: "TabletsMaximo",
                table: "Terminais");
        }
    }
}
