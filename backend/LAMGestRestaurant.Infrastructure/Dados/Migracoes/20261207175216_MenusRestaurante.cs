using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LAMGestRestaurant.Infrastructure.Dados.Migracoes
{
    /// <inheritdoc />
    public partial class MenusRestaurante : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Menus",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Nome = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Titulo = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: true),
                    Rodape = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    Modelo = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Papel = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    MostrarDescricoes = table.Column<bool>(type: "bit", nullable: false),
                    MostrarFotografias = table.Column<bool>(type: "bit", nullable: false),
                    MostrarQr = table.Column<bool>(type: "bit", nullable: false),
                    EsconderIndisponiveis = table.Column<bool>(type: "bit", nullable: false),
                    TabelaPrecoId = table.Column<int>(type: "int", nullable: true),
                    Publico = table.Column<bool>(type: "bit", nullable: false),
                    ChavePublica = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    Activo = table.Column<bool>(type: "bit", nullable: false),
                    CriadoEmUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CriadoPorId = table.Column<int>(type: "int", nullable: true),
                    AlteradoEmUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    AlteradoPorId = table.Column<int>(type: "int", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Menus", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Menus_TabelasPreco_TabelaPrecoId",
                        column: x => x.TabelaPrecoId,
                        principalTable: "TabelasPreco",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Menus_Utilizadores_AlteradoPorId",
                        column: x => x.AlteradoPorId,
                        principalTable: "Utilizadores",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Menus_Utilizadores_CriadoPorId",
                        column: x => x.CriadoPorId,
                        principalTable: "Utilizadores",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "MenusCategorias",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    MenuId = table.Column<int>(type: "int", nullable: false),
                    CategoriaId = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MenusCategorias", x => x.Id);
                    table.ForeignKey(
                        name: "FK_MenusCategorias_Categorias_CategoriaId",
                        column: x => x.CategoriaId,
                        principalTable: "Categorias",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_MenusCategorias_Menus_MenuId",
                        column: x => x.MenuId,
                        principalTable: "Menus",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "MenusProdutosOcultos",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    MenuId = table.Column<int>(type: "int", nullable: false),
                    ProdutoId = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MenusProdutosOcultos", x => x.Id);
                    table.ForeignKey(
                        name: "FK_MenusProdutosOcultos_Menus_MenuId",
                        column: x => x.MenuId,
                        principalTable: "Menus",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_MenusProdutosOcultos_Produtos_ProdutoId",
                        column: x => x.ProdutoId,
                        principalTable: "Produtos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Menus_AlteradoPorId",
                table: "Menus",
                column: "AlteradoPorId");

            migrationBuilder.CreateIndex(
                name: "IX_Menus_ChavePublica",
                table: "Menus",
                column: "ChavePublica",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Menus_CriadoPorId",
                table: "Menus",
                column: "CriadoPorId");

            migrationBuilder.CreateIndex(
                name: "IX_Menus_Nome",
                table: "Menus",
                column: "Nome",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Menus_TabelaPrecoId",
                table: "Menus",
                column: "TabelaPrecoId");

            migrationBuilder.CreateIndex(
                name: "IX_MenusCategorias_CategoriaId",
                table: "MenusCategorias",
                column: "CategoriaId");

            migrationBuilder.CreateIndex(
                name: "IX_MenusCategorias_MenuId_CategoriaId",
                table: "MenusCategorias",
                columns: new[] { "MenuId", "CategoriaId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_MenusProdutosOcultos_MenuId_ProdutoId",
                table: "MenusProdutosOcultos",
                columns: new[] { "MenuId", "ProdutoId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_MenusProdutosOcultos_ProdutoId",
                table: "MenusProdutosOcultos",
                column: "ProdutoId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "MenusCategorias");

            migrationBuilder.DropTable(
                name: "MenusProdutosOcultos");

            migrationBuilder.DropTable(
                name: "Menus");
        }
    }
}
