using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LAMGestRestaurant.Infrastructure.Dados.Migracoes
{
    /// <inheritdoc />
    public partial class ReservasZonaSinal : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Ambito",
                table: "Reservas",
                type: "nvarchar(30)",
                maxLength: 30,
                nullable: false,
                defaultValue: "Mesa");

            migrationBuilder.AddColumn<string>(
                name: "Evento",
                table: "Reservas",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "SaldoSinal",
                table: "Reservas",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "ValorCombinado",
                table: "Reservas",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ZonaId",
                table: "Reservas",
                type: "int",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "MovimentosSinal",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ReservaId = table.Column<int>(type: "int", nullable: false),
                    Tipo = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Valor = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    SaldoApos = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    Numero = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: true),
                    MetodoPagamentoId = table.Column<int>(type: "int", nullable: true),
                    Referencia = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    SessaoCaixaId = table.Column<int>(type: "int", nullable: true),
                    MovimentoCaixaId = table.Column<int>(type: "int", nullable: true),
                    PagamentoId = table.Column<int>(type: "int", nullable: true),
                    Motivo = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    UtilizadorId = table.Column<int>(type: "int", nullable: false),
                    DataUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    IdempotencyKey = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MovimentosSinal", x => x.Id);
                    table.ForeignKey(
                        name: "FK_MovimentosSinal_MetodosPagamento_MetodoPagamentoId",
                        column: x => x.MetodoPagamentoId,
                        principalTable: "MetodosPagamento",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_MovimentosSinal_MovimentosCaixa_MovimentoCaixaId",
                        column: x => x.MovimentoCaixaId,
                        principalTable: "MovimentosCaixa",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_MovimentosSinal_Pagamentos_PagamentoId",
                        column: x => x.PagamentoId,
                        principalTable: "Pagamentos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_MovimentosSinal_Reservas_ReservaId",
                        column: x => x.ReservaId,
                        principalTable: "Reservas",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_MovimentosSinal_SessoesCaixa_SessaoCaixaId",
                        column: x => x.SessaoCaixaId,
                        principalTable: "SessoesCaixa",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_MovimentosSinal_Utilizadores_UtilizadorId",
                        column: x => x.UtilizadorId,
                        principalTable: "Utilizadores",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Reservas_ZonaId_InicioUtc",
                table: "Reservas",
                columns: new[] { "ZonaId", "InicioUtc" });

            migrationBuilder.AddCheckConstraint(
                name: "CK_Reservas_SaldoSinal",
                table: "Reservas",
                sql: "[SaldoSinal] >= 0");

            migrationBuilder.CreateIndex(
                name: "IX_MovimentosSinal_DataUtc",
                table: "MovimentosSinal",
                column: "DataUtc");

            migrationBuilder.CreateIndex(
                name: "IX_MovimentosSinal_IdempotencyKey",
                table: "MovimentosSinal",
                column: "IdempotencyKey",
                unique: true,
                filter: "[IdempotencyKey] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_MovimentosSinal_MetodoPagamentoId",
                table: "MovimentosSinal",
                column: "MetodoPagamentoId");

            migrationBuilder.CreateIndex(
                name: "IX_MovimentosSinal_MovimentoCaixaId",
                table: "MovimentosSinal",
                column: "MovimentoCaixaId");

            migrationBuilder.CreateIndex(
                name: "IX_MovimentosSinal_Numero",
                table: "MovimentosSinal",
                column: "Numero",
                unique: true,
                filter: "[Numero] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_MovimentosSinal_PagamentoId",
                table: "MovimentosSinal",
                column: "PagamentoId");

            migrationBuilder.CreateIndex(
                name: "IX_MovimentosSinal_ReservaId_Id",
                table: "MovimentosSinal",
                columns: new[] { "ReservaId", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_MovimentosSinal_SessaoCaixaId",
                table: "MovimentosSinal",
                column: "SessaoCaixaId");

            migrationBuilder.CreateIndex(
                name: "IX_MovimentosSinal_UtilizadorId",
                table: "MovimentosSinal",
                column: "UtilizadorId");

            migrationBuilder.AddForeignKey(
                name: "FK_Reservas_Zonas_ZonaId",
                table: "Reservas",
                column: "ZonaId",
                principalTable: "Zonas",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Reservas_Zonas_ZonaId",
                table: "Reservas");

            migrationBuilder.DropTable(
                name: "MovimentosSinal");

            migrationBuilder.DropIndex(
                name: "IX_Reservas_ZonaId_InicioUtc",
                table: "Reservas");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Reservas_SaldoSinal",
                table: "Reservas");

            migrationBuilder.DropColumn(
                name: "Ambito",
                table: "Reservas");

            migrationBuilder.DropColumn(
                name: "Evento",
                table: "Reservas");

            migrationBuilder.DropColumn(
                name: "SaldoSinal",
                table: "Reservas");

            migrationBuilder.DropColumn(
                name: "ValorCombinado",
                table: "Reservas");

            migrationBuilder.DropColumn(
                name: "ZonaId",
                table: "Reservas");
        }
    }
}
