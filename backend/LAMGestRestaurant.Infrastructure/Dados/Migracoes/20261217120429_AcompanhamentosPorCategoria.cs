using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LAMGestRestaurant.Infrastructure.Dados.Migracoes
{
    /// <inheritdoc />
    public partial class AcompanhamentosPorCategoria : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "CategoriasGruposAcompanhamentos",
                columns: table => new
                {
                    CategoriaId = table.Column<int>(type: "int", nullable: false),
                    GrupoId = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CategoriasGruposAcompanhamentos", x => new { x.CategoriaId, x.GrupoId });
                    table.ForeignKey(
                        name: "FK_CategoriasGruposAcompanhamentos_Categorias_CategoriaId",
                        column: x => x.CategoriaId,
                        principalTable: "Categorias",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CategoriasGruposAcompanhamentos_GruposAcompanhamentos_GrupoId",
                        column: x => x.GrupoId,
                        principalTable: "GruposAcompanhamentos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ExcepcoesGruposAcompanhamentos",
                columns: table => new
                {
                    ProdutoId = table.Column<int>(type: "int", nullable: false),
                    GrupoId = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ExcepcoesGruposAcompanhamentos", x => new { x.ProdutoId, x.GrupoId });
                    table.ForeignKey(
                        name: "FK_ExcepcoesGruposAcompanhamentos_GruposAcompanhamentos_GrupoId",
                        column: x => x.GrupoId,
                        principalTable: "GruposAcompanhamentos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ExcepcoesGruposAcompanhamentos_Produtos_ProdutoId",
                        column: x => x.ProdutoId,
                        principalTable: "Produtos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_CategoriasGruposAcompanhamentos_GrupoId",
                table: "CategoriasGruposAcompanhamentos",
                column: "GrupoId");

            migrationBuilder.CreateIndex(
                name: "IX_ExcepcoesGruposAcompanhamentos_GrupoId",
                table: "ExcepcoesGruposAcompanhamentos",
                column: "GrupoId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CategoriasGruposAcompanhamentos");

            migrationBuilder.DropTable(
                name: "ExcepcoesGruposAcompanhamentos");
        }
    }
}
