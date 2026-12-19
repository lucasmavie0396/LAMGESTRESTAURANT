using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LAMGestRestaurant.Infrastructure.Dados.Migracoes
{
    /// <inheritdoc />
    public partial class AgendaMarcacoes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Tipo",
                table: "Zonas",
                type: "nvarchar(30)",
                maxLength: 30,
                nullable: false,
                defaultValue: "Restaurante");

            migrationBuilder.AddColumn<string>(
                name: "NotasSaude",
                table: "Clientes",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "Marcacoes",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ClienteId = table.Column<int>(type: "int", nullable: true),
                    NomeCliente = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Telefone = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    InicioUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    FimUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Estado = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    ChegouEmUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    Observacoes = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    MotivoCancelamento = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    PedidoId = table.Column<int>(type: "int", nullable: true),
                    IdempotencyKey = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    CriadoEmUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CriadoPorId = table.Column<int>(type: "int", nullable: true),
                    AlteradoEmUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    AlteradoPorId = table.Column<int>(type: "int", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Marcacoes", x => x.Id);
                    table.CheckConstraint("CK_Marcacoes_Periodo", "[FimUtc] > [InicioUtc]");
                    table.ForeignKey(
                        name: "FK_Marcacoes_Clientes_ClienteId",
                        column: x => x.ClienteId,
                        principalTable: "Clientes",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_Marcacoes_Pedidos_PedidoId",
                        column: x => x.PedidoId,
                        principalTable: "Pedidos",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_Marcacoes_Utilizadores_AlteradoPorId",
                        column: x => x.AlteradoPorId,
                        principalTable: "Utilizadores",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Marcacoes_Utilizadores_CriadoPorId",
                        column: x => x.CriadoPorId,
                        principalTable: "Utilizadores",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Profissionais",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Nome = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    FuncionarioId = table.Column<int>(type: "int", nullable: true),
                    Ordem = table.Column<int>(type: "int", nullable: false),
                    Activo = table.Column<bool>(type: "bit", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    CriadoEmUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CriadoPorId = table.Column<int>(type: "int", nullable: true),
                    AlteradoEmUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    AlteradoPorId = table.Column<int>(type: "int", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Profissionais", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Profissionais_Funcionarios_FuncionarioId",
                        column: x => x.FuncionarioId,
                        principalTable: "Funcionarios",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_Profissionais_Utilizadores_AlteradoPorId",
                        column: x => x.AlteradoPorId,
                        principalTable: "Utilizadores",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Profissionais_Utilizadores_CriadoPorId",
                        column: x => x.CriadoPorId,
                        principalTable: "Utilizadores",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ServicosAgenda",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ProdutoId = table.Column<int>(type: "int", nullable: false),
                    DuracaoMinutos = table.Column<int>(type: "int", nullable: false),
                    Activo = table.Column<bool>(type: "bit", nullable: false),
                    CriadoEmUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CriadoPorId = table.Column<int>(type: "int", nullable: true),
                    AlteradoEmUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    AlteradoPorId = table.Column<int>(type: "int", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ServicosAgenda", x => x.Id);
                    table.CheckConstraint("CK_ServicosAgenda_Duracao", "[DuracaoMinutos] > 0");
                    table.ForeignKey(
                        name: "FK_ServicosAgenda_Produtos_ProdutoId",
                        column: x => x.ProdutoId,
                        principalTable: "Produtos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ServicosAgenda_Utilizadores_AlteradoPorId",
                        column: x => x.AlteradoPorId,
                        principalTable: "Utilizadores",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ServicosAgenda_Utilizadores_CriadoPorId",
                        column: x => x.CriadoPorId,
                        principalTable: "Utilizadores",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "BloqueiosAgenda",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ProfissionalId = table.Column<int>(type: "int", nullable: false),
                    InicioUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    FimUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Motivo = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    Anulado = table.Column<bool>(type: "bit", nullable: false),
                    CriadoEmUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CriadoPorId = table.Column<int>(type: "int", nullable: true),
                    AlteradoEmUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    AlteradoPorId = table.Column<int>(type: "int", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BloqueiosAgenda", x => x.Id);
                    table.CheckConstraint("CK_BloqueiosAgenda_Periodo", "[FimUtc] > [InicioUtc]");
                    table.ForeignKey(
                        name: "FK_BloqueiosAgenda_Profissionais_ProfissionalId",
                        column: x => x.ProfissionalId,
                        principalTable: "Profissionais",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_BloqueiosAgenda_Utilizadores_AlteradoPorId",
                        column: x => x.AlteradoPorId,
                        principalTable: "Utilizadores",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_BloqueiosAgenda_Utilizadores_CriadoPorId",
                        column: x => x.CriadoPorId,
                        principalTable: "Utilizadores",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "HorariosProfissionais",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ProfissionalId = table.Column<int>(type: "int", nullable: false),
                    DiaSemana = table.Column<int>(type: "int", nullable: false),
                    Inicio = table.Column<TimeOnly>(type: "time", nullable: false),
                    Fim = table.Column<TimeOnly>(type: "time", nullable: false),
                    PausaInicio = table.Column<TimeOnly>(type: "time", nullable: true),
                    PausaFim = table.Column<TimeOnly>(type: "time", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_HorariosProfissionais", x => x.Id);
                    table.CheckConstraint("CK_HorariosProfissionais_Horas", "[Fim] > [Inicio]");
                    table.ForeignKey(
                        name: "FK_HorariosProfissionais_Profissionais_ProfissionalId",
                        column: x => x.ProfissionalId,
                        principalTable: "Profissionais",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "MarcacoesServicos",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    MarcacaoId = table.Column<int>(type: "int", nullable: false),
                    Ordem = table.Column<int>(type: "int", nullable: false),
                    ProdutoId = table.Column<int>(type: "int", nullable: false),
                    NomeServico = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    PrecoPrevisto = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    ProfissionalId = table.Column<int>(type: "int", nullable: false),
                    ProfissionalEscolhido = table.Column<bool>(type: "bit", nullable: false),
                    MesaId = table.Column<int>(type: "int", nullable: true),
                    InicioUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    FimUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    PedidoItemId = table.Column<int>(type: "int", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MarcacoesServicos", x => x.Id);
                    table.CheckConstraint("CK_MarcacoesServicos_Periodo", "[FimUtc] > [InicioUtc]");
                    table.ForeignKey(
                        name: "FK_MarcacoesServicos_Marcacoes_MarcacaoId",
                        column: x => x.MarcacaoId,
                        principalTable: "Marcacoes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_MarcacoesServicos_Mesas_MesaId",
                        column: x => x.MesaId,
                        principalTable: "Mesas",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_MarcacoesServicos_PedidoItens_PedidoItemId",
                        column: x => x.PedidoItemId,
                        principalTable: "PedidoItens",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_MarcacoesServicos_Produtos_ProdutoId",
                        column: x => x.ProdutoId,
                        principalTable: "Produtos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_MarcacoesServicos_Profissionais_ProfissionalId",
                        column: x => x.ProfissionalId,
                        principalTable: "Profissionais",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ProfissionaisServicos",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ProfissionalId = table.Column<int>(type: "int", nullable: false),
                    ServicoAgendaId = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProfissionaisServicos", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ProfissionaisServicos_Profissionais_ProfissionalId",
                        column: x => x.ProfissionalId,
                        principalTable: "Profissionais",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ProfissionaisServicos_ServicosAgenda_ServicoAgendaId",
                        column: x => x.ServicoAgendaId,
                        principalTable: "ServicosAgenda",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ServicosAgendaLugares",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ServicoAgendaId = table.Column<int>(type: "int", nullable: false),
                    MesaId = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ServicosAgendaLugares", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ServicosAgendaLugares_Mesas_MesaId",
                        column: x => x.MesaId,
                        principalTable: "Mesas",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ServicosAgendaLugares_ServicosAgenda_ServicoAgendaId",
                        column: x => x.ServicoAgendaId,
                        principalTable: "ServicosAgenda",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_BloqueiosAgenda_AlteradoPorId",
                table: "BloqueiosAgenda",
                column: "AlteradoPorId");

            migrationBuilder.CreateIndex(
                name: "IX_BloqueiosAgenda_CriadoPorId",
                table: "BloqueiosAgenda",
                column: "CriadoPorId");

            migrationBuilder.CreateIndex(
                name: "IX_BloqueiosAgenda_ProfissionalId_InicioUtc",
                table: "BloqueiosAgenda",
                columns: new[] { "ProfissionalId", "InicioUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_HorariosProfissionais_ProfissionalId_DiaSemana",
                table: "HorariosProfissionais",
                columns: new[] { "ProfissionalId", "DiaSemana" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Marcacoes_AlteradoPorId",
                table: "Marcacoes",
                column: "AlteradoPorId");

            migrationBuilder.CreateIndex(
                name: "IX_Marcacoes_ClienteId_InicioUtc",
                table: "Marcacoes",
                columns: new[] { "ClienteId", "InicioUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_Marcacoes_CriadoPorId",
                table: "Marcacoes",
                column: "CriadoPorId");

            migrationBuilder.CreateIndex(
                name: "IX_Marcacoes_IdempotencyKey",
                table: "Marcacoes",
                column: "IdempotencyKey",
                unique: true,
                filter: "[IdempotencyKey] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Marcacoes_InicioUtc",
                table: "Marcacoes",
                column: "InicioUtc");

            migrationBuilder.CreateIndex(
                name: "IX_Marcacoes_PedidoId",
                table: "Marcacoes",
                column: "PedidoId");

            migrationBuilder.CreateIndex(
                name: "IX_MarcacoesServicos_MarcacaoId",
                table: "MarcacoesServicos",
                column: "MarcacaoId");

            migrationBuilder.CreateIndex(
                name: "IX_MarcacoesServicos_MesaId_InicioUtc",
                table: "MarcacoesServicos",
                columns: new[] { "MesaId", "InicioUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_MarcacoesServicos_PedidoItemId",
                table: "MarcacoesServicos",
                column: "PedidoItemId");

            migrationBuilder.CreateIndex(
                name: "IX_MarcacoesServicos_ProdutoId",
                table: "MarcacoesServicos",
                column: "ProdutoId");

            migrationBuilder.CreateIndex(
                name: "IX_MarcacoesServicos_ProfissionalId_InicioUtc",
                table: "MarcacoesServicos",
                columns: new[] { "ProfissionalId", "InicioUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_Profissionais_AlteradoPorId",
                table: "Profissionais",
                column: "AlteradoPorId");

            migrationBuilder.CreateIndex(
                name: "IX_Profissionais_CriadoPorId",
                table: "Profissionais",
                column: "CriadoPorId");

            migrationBuilder.CreateIndex(
                name: "IX_Profissionais_FuncionarioId",
                table: "Profissionais",
                column: "FuncionarioId",
                unique: true,
                filter: "[FuncionarioId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Profissionais_Nome",
                table: "Profissionais",
                column: "Nome",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ProfissionaisServicos_ProfissionalId_ServicoAgendaId",
                table: "ProfissionaisServicos",
                columns: new[] { "ProfissionalId", "ServicoAgendaId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ProfissionaisServicos_ServicoAgendaId",
                table: "ProfissionaisServicos",
                column: "ServicoAgendaId");

            migrationBuilder.CreateIndex(
                name: "IX_ServicosAgenda_AlteradoPorId",
                table: "ServicosAgenda",
                column: "AlteradoPorId");

            migrationBuilder.CreateIndex(
                name: "IX_ServicosAgenda_CriadoPorId",
                table: "ServicosAgenda",
                column: "CriadoPorId");

            migrationBuilder.CreateIndex(
                name: "IX_ServicosAgenda_ProdutoId",
                table: "ServicosAgenda",
                column: "ProdutoId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ServicosAgendaLugares_MesaId",
                table: "ServicosAgendaLugares",
                column: "MesaId");

            migrationBuilder.CreateIndex(
                name: "IX_ServicosAgendaLugares_ServicoAgendaId_MesaId",
                table: "ServicosAgendaLugares",
                columns: new[] { "ServicoAgendaId", "MesaId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "BloqueiosAgenda");

            migrationBuilder.DropTable(
                name: "HorariosProfissionais");

            migrationBuilder.DropTable(
                name: "MarcacoesServicos");

            migrationBuilder.DropTable(
                name: "ProfissionaisServicos");

            migrationBuilder.DropTable(
                name: "ServicosAgendaLugares");

            migrationBuilder.DropTable(
                name: "Marcacoes");

            migrationBuilder.DropTable(
                name: "Profissionais");

            migrationBuilder.DropTable(
                name: "ServicosAgenda");

            migrationBuilder.DropColumn(
                name: "Tipo",
                table: "Zonas");

            migrationBuilder.DropColumn(
                name: "NotasSaude",
                table: "Clientes");
        }
    }
}
