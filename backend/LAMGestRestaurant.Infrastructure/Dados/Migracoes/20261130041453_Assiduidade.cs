using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LAMGestRestaurant.Infrastructure.Dados.Migracoes
{
    /// <inheritdoc />
    public partial class Assiduidade : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "NumeroLeitor",
                table: "Funcionarios",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ToleranciaMinutos",
                table: "Funcionarios",
                type: "int",
                nullable: false,
                defaultValue: 10); // tolerância de atraso dos funcionários que já existem

            migrationBuilder.CreateTable(
                name: "HorariosFuncionarios",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    FuncionarioId = table.Column<int>(type: "int", nullable: false),
                    DiaSemana = table.Column<int>(type: "int", nullable: false),
                    Entrada = table.Column<TimeOnly>(type: "time", nullable: false),
                    Saida = table.Column<TimeOnly>(type: "time", nullable: false),
                    IntervaloMinutos = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_HorariosFuncionarios", x => x.Id);
                    table.CheckConstraint("CK_HorariosFuncionarios_Dia", "[DiaSemana] BETWEEN 0 AND 6");
                    table.ForeignKey(
                        name: "FK_HorariosFuncionarios_Funcionarios_FuncionarioId",
                        column: x => x.FuncionarioId,
                        principalTable: "Funcionarios",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "JustificacoesAusencia",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    FuncionarioId = table.Column<int>(type: "int", nullable: false),
                    Data = table.Column<DateOnly>(type: "date", nullable: false),
                    Tipo = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Motivo = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    UtilizadorId = table.Column<int>(type: "int", nullable: false),
                    CriadoEmUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Anulada = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_JustificacoesAusencia", x => x.Id);
                    table.ForeignKey(
                        name: "FK_JustificacoesAusencia_Funcionarios_FuncionarioId",
                        column: x => x.FuncionarioId,
                        principalTable: "Funcionarios",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_JustificacoesAusencia_Utilizadores_UtilizadorId",
                        column: x => x.UtilizadorId,
                        principalTable: "Utilizadores",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "LeitoresAssiduidade",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    NumeroSerie = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    Nome = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Activo = table.Column<bool>(type: "bit", nullable: false),
                    CriadoEmUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UltimoContactoUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    EnderecoIp = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LeitoresAssiduidade", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "MarcacoesAssiduidade",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    NumeroLeitor = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    FuncionarioId = table.Column<int>(type: "int", nullable: true),
                    DataUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    LeitorAssiduidadeId = table.Column<int>(type: "int", nullable: true),
                    Origem = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Motivo = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    UtilizadorId = table.Column<int>(type: "int", nullable: true),
                    CriadoEmUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Anulada = table.Column<bool>(type: "bit", nullable: false),
                    AnuladaEmUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    AnuladaPorId = table.Column<int>(type: "int", nullable: true),
                    MotivoAnulacao = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MarcacoesAssiduidade", x => x.Id);
                    table.ForeignKey(
                        name: "FK_MarcacoesAssiduidade_Funcionarios_FuncionarioId",
                        column: x => x.FuncionarioId,
                        principalTable: "Funcionarios",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_MarcacoesAssiduidade_LeitoresAssiduidade_LeitorAssiduidadeId",
                        column: x => x.LeitorAssiduidadeId,
                        principalTable: "LeitoresAssiduidade",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_MarcacoesAssiduidade_Utilizadores_AnuladaPorId",
                        column: x => x.AnuladaPorId,
                        principalTable: "Utilizadores",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_MarcacoesAssiduidade_Utilizadores_UtilizadorId",
                        column: x => x.UtilizadorId,
                        principalTable: "Utilizadores",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Funcionarios_NumeroLeitor",
                table: "Funcionarios",
                column: "NumeroLeitor",
                unique: true,
                filter: "[NumeroLeitor] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_HorariosFuncionarios_FuncionarioId_DiaSemana",
                table: "HorariosFuncionarios",
                columns: new[] { "FuncionarioId", "DiaSemana" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_JustificacoesAusencia_FuncionarioId_Data",
                table: "JustificacoesAusencia",
                columns: new[] { "FuncionarioId", "Data" });

            migrationBuilder.CreateIndex(
                name: "IX_JustificacoesAusencia_UtilizadorId",
                table: "JustificacoesAusencia",
                column: "UtilizadorId");

            migrationBuilder.CreateIndex(
                name: "IX_LeitoresAssiduidade_NumeroSerie",
                table: "LeitoresAssiduidade",
                column: "NumeroSerie",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_MarcacoesAssiduidade_AnuladaPorId",
                table: "MarcacoesAssiduidade",
                column: "AnuladaPorId");

            migrationBuilder.CreateIndex(
                name: "IX_MarcacoesAssiduidade_FuncionarioId_DataUtc",
                table: "MarcacoesAssiduidade",
                columns: new[] { "FuncionarioId", "DataUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_MarcacoesAssiduidade_LeitorAssiduidadeId",
                table: "MarcacoesAssiduidade",
                column: "LeitorAssiduidadeId");

            migrationBuilder.CreateIndex(
                name: "IX_MarcacoesAssiduidade_NumeroLeitor_DataUtc_LeitorAssiduidadeId",
                table: "MarcacoesAssiduidade",
                columns: new[] { "NumeroLeitor", "DataUtc", "LeitorAssiduidadeId" },
                unique: true,
                filter: "[LeitorAssiduidadeId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_MarcacoesAssiduidade_UtilizadorId",
                table: "MarcacoesAssiduidade",
                column: "UtilizadorId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "HorariosFuncionarios");

            migrationBuilder.DropTable(
                name: "JustificacoesAusencia");

            migrationBuilder.DropTable(
                name: "MarcacoesAssiduidade");

            migrationBuilder.DropTable(
                name: "LeitoresAssiduidade");

            migrationBuilder.DropIndex(
                name: "IX_Funcionarios_NumeroLeitor",
                table: "Funcionarios");

            migrationBuilder.DropColumn(
                name: "NumeroLeitor",
                table: "Funcionarios");

            migrationBuilder.DropColumn(
                name: "ToleranciaMinutos",
                table: "Funcionarios");
        }
    }
}
