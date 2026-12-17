using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LAMGestRestaurant.Infrastructure.Dados.Migracoes
{
    /// <inheritdoc />
    public partial class DiaFechadoEmAtrasoReaberto : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "FechadoEmAtraso",
                table: "DiasOperacao",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "MotivoReabertura",
                table: "DiasOperacao",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ReabertoEmUtc",
                table: "DiasOperacao",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Reaberturas",
                table: "DiasOperacao",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "UtilizadorReaberturaId",
                table: "DiasOperacao",
                type: "int",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "FechosDiaAnteriores",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    DiaOperacaoId = table.Column<int>(type: "int", nullable: false),
                    Numero = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: true),
                    Resumo = table.Column<string>(type: "nvarchar(max)", maxLength: 200, nullable: true),
                    FechadoEmUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    UtilizadorFechoId = table.Column<int>(type: "int", nullable: true),
                    ObservacoesFecho = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    ReabertoEmUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UtilizadorReaberturaId = table.Column<int>(type: "int", nullable: false),
                    MotivoReabertura = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FechosDiaAnteriores", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FechosDiaAnteriores_DiasOperacao_DiaOperacaoId",
                        column: x => x.DiaOperacaoId,
                        principalTable: "DiasOperacao",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FechosDiaAnteriores_Utilizadores_UtilizadorFechoId",
                        column: x => x.UtilizadorFechoId,
                        principalTable: "Utilizadores",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FechosDiaAnteriores_Utilizadores_UtilizadorReaberturaId",
                        column: x => x.UtilizadorReaberturaId,
                        principalTable: "Utilizadores",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_DiasOperacao_UtilizadorReaberturaId",
                table: "DiasOperacao",
                column: "UtilizadorReaberturaId");

            migrationBuilder.CreateIndex(
                name: "IX_FechosDiaAnteriores_DiaOperacaoId",
                table: "FechosDiaAnteriores",
                column: "DiaOperacaoId");

            migrationBuilder.CreateIndex(
                name: "IX_FechosDiaAnteriores_UtilizadorFechoId",
                table: "FechosDiaAnteriores",
                column: "UtilizadorFechoId");

            migrationBuilder.CreateIndex(
                name: "IX_FechosDiaAnteriores_UtilizadorReaberturaId",
                table: "FechosDiaAnteriores",
                column: "UtilizadorReaberturaId");

            migrationBuilder.AddForeignKey(
                name: "FK_DiasOperacao_Utilizadores_UtilizadorReaberturaId",
                table: "DiasOperacao",
                column: "UtilizadorReaberturaId",
                principalTable: "Utilizadores",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_DiasOperacao_Utilizadores_UtilizadorReaberturaId",
                table: "DiasOperacao");

            migrationBuilder.DropTable(
                name: "FechosDiaAnteriores");

            migrationBuilder.DropIndex(
                name: "IX_DiasOperacao_UtilizadorReaberturaId",
                table: "DiasOperacao");

            migrationBuilder.DropColumn(
                name: "FechadoEmAtraso",
                table: "DiasOperacao");

            migrationBuilder.DropColumn(
                name: "MotivoReabertura",
                table: "DiasOperacao");

            migrationBuilder.DropColumn(
                name: "ReabertoEmUtc",
                table: "DiasOperacao");

            migrationBuilder.DropColumn(
                name: "Reaberturas",
                table: "DiasOperacao");

            migrationBuilder.DropColumn(
                name: "UtilizadorReaberturaId",
                table: "DiasOperacao");
        }
    }
}
