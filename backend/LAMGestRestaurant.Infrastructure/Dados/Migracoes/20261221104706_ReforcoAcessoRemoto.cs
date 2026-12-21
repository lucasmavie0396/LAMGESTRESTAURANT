using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LAMGestRestaurant.Infrastructure.Dados.Migracoes
{
    /// <inheritdoc />
    public partial class ReforcoAcessoRemoto : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "AparelhosRemotos",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    UtilizadorId = table.Column<int>(type: "int", nullable: false),
                    TokenHash = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    Descricao = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    EnderecoIp = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    PrimeiraEntradaUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UltimaEntradaUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    VistoEmUtc = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AparelhosRemotos", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AparelhosRemotos_Utilizadores_UtilizadorId",
                        column: x => x.UtilizadorId,
                        principalTable: "Utilizadores",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "UtilizadoresRemotos",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    UtilizadorId = table.Column<int>(type: "int", nullable: false),
                    SegredoCifrado = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    SegredoPorConfirmar = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    CodigoActivoDesdeUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    UltimoPasso = table.Column<long>(type: "bigint", nullable: false),
                    CodigosReserva = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    SoConsulta = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_UtilizadoresRemotos", x => x.Id);
                    table.ForeignKey(
                        name: "FK_UtilizadoresRemotos_Utilizadores_UtilizadorId",
                        column: x => x.UtilizadorId,
                        principalTable: "Utilizadores",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AparelhosRemotos_UtilizadorId_TokenHash",
                table: "AparelhosRemotos",
                columns: new[] { "UtilizadorId", "TokenHash" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_UtilizadoresRemotos_UtilizadorId",
                table: "UtilizadoresRemotos",
                column: "UtilizadorId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AparelhosRemotos");

            migrationBuilder.DropTable(
                name: "UtilizadoresRemotos");
        }
    }
}
