using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LAMGestRestaurant.Infrastructure.Dados.Migracoes
{
    /// <inheritdoc />
    public partial class Promocoes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "PromocaoId",
                table: "PedidoItens",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "PromocaoLeve",
                table: "PedidoItens",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "PromocaoPague",
                table: "PedidoItens",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PromocaoTipo",
                table: "PedidoItens",
                type: "nvarchar(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "PromocaoValor",
                table: "PedidoItens",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "Promocoes",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Nome = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Tipo = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Valor = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    Leve = table.Column<int>(type: "int", nullable: true),
                    Pague = table.Column<int>(type: "int", nullable: true),
                    DataInicio = table.Column<DateOnly>(type: "date", nullable: false),
                    DataFim = table.Column<DateOnly>(type: "date", nullable: false),
                    HoraInicio = table.Column<TimeOnly>(type: "time", nullable: false),
                    HoraFim = table.Column<TimeOnly>(type: "time", nullable: false),
                    DiasSemana = table.Column<int>(type: "int", nullable: false),
                    Modos = table.Column<int>(type: "int", nullable: false),
                    Activo = table.Column<bool>(type: "bit", nullable: false),
                    CriadoEmUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CriadoPorId = table.Column<int>(type: "int", nullable: true),
                    AlteradoEmUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    AlteradoPorId = table.Column<int>(type: "int", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Promocoes", x => x.Id);
                    table.CheckConstraint("CK_Promocoes_Datas", "[DataFim] >= [DataInicio]");
                    table.ForeignKey(
                        name: "FK_Promocoes_Utilizadores_AlteradoPorId",
                        column: x => x.AlteradoPorId,
                        principalTable: "Utilizadores",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Promocoes_Utilizadores_CriadoPorId",
                        column: x => x.CriadoPorId,
                        principalTable: "Utilizadores",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PromocoesAlvos",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    PromocaoId = table.Column<int>(type: "int", nullable: false),
                    ProdutoId = table.Column<int>(type: "int", nullable: true),
                    CategoriaId = table.Column<int>(type: "int", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PromocoesAlvos", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PromocoesAlvos_Categorias_CategoriaId",
                        column: x => x.CategoriaId,
                        principalTable: "Categorias",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PromocoesAlvos_Produtos_ProdutoId",
                        column: x => x.ProdutoId,
                        principalTable: "Produtos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PromocoesAlvos_Promocoes_PromocaoId",
                        column: x => x.PromocaoId,
                        principalTable: "Promocoes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PromocoesZonas",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    PromocaoId = table.Column<int>(type: "int", nullable: false),
                    ZonaId = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PromocoesZonas", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PromocoesZonas_Promocoes_PromocaoId",
                        column: x => x.PromocaoId,
                        principalTable: "Promocoes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PromocoesZonas_Zonas_ZonaId",
                        column: x => x.ZonaId,
                        principalTable: "Zonas",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_PedidoItens_PromocaoId",
                table: "PedidoItens",
                column: "PromocaoId",
                filter: "[PromocaoId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Promocoes_Activo_DataInicio_DataFim",
                table: "Promocoes",
                columns: new[] { "Activo", "DataInicio", "DataFim" });

            migrationBuilder.CreateIndex(
                name: "IX_Promocoes_AlteradoPorId",
                table: "Promocoes",
                column: "AlteradoPorId");

            migrationBuilder.CreateIndex(
                name: "IX_Promocoes_CriadoPorId",
                table: "Promocoes",
                column: "CriadoPorId");

            migrationBuilder.CreateIndex(
                name: "IX_PromocoesAlvos_CategoriaId",
                table: "PromocoesAlvos",
                column: "CategoriaId");

            migrationBuilder.CreateIndex(
                name: "IX_PromocoesAlvos_ProdutoId",
                table: "PromocoesAlvos",
                column: "ProdutoId");

            migrationBuilder.CreateIndex(
                name: "IX_PromocoesAlvos_PromocaoId",
                table: "PromocoesAlvos",
                column: "PromocaoId");

            migrationBuilder.CreateIndex(
                name: "IX_PromocoesZonas_PromocaoId_ZonaId",
                table: "PromocoesZonas",
                columns: new[] { "PromocaoId", "ZonaId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PromocoesZonas_ZonaId",
                table: "PromocoesZonas",
                column: "ZonaId");

            migrationBuilder.AddForeignKey(
                name: "FK_PedidoItens_Promocoes_PromocaoId",
                table: "PedidoItens",
                column: "PromocaoId",
                principalTable: "Promocoes",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_PedidoItens_Promocoes_PromocaoId",
                table: "PedidoItens");

            migrationBuilder.DropTable(
                name: "PromocoesAlvos");

            migrationBuilder.DropTable(
                name: "PromocoesZonas");

            migrationBuilder.DropTable(
                name: "Promocoes");

            migrationBuilder.DropIndex(
                name: "IX_PedidoItens_PromocaoId",
                table: "PedidoItens");

            migrationBuilder.DropColumn(
                name: "PromocaoId",
                table: "PedidoItens");

            migrationBuilder.DropColumn(
                name: "PromocaoLeve",
                table: "PedidoItens");

            migrationBuilder.DropColumn(
                name: "PromocaoPague",
                table: "PedidoItens");

            migrationBuilder.DropColumn(
                name: "PromocaoTipo",
                table: "PedidoItens");

            migrationBuilder.DropColumn(
                name: "PromocaoValor",
                table: "PedidoItens");
        }
    }
}
