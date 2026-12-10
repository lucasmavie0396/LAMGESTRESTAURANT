using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LAMGestRestaurant.Infrastructure.Dados.Migracoes
{
    /// <inheritdoc />
    public partial class VariosPratosDoDia : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "MenusPratosDoDia",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    MenuId = table.Column<int>(type: "int", nullable: false),
                    ProdutoId = table.Column<int>(type: "int", nullable: false),
                    Ordem = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MenusPratosDoDia", x => x.Id);
                    table.ForeignKey(
                        name: "FK_MenusPratosDoDia_Menus_MenuId",
                        column: x => x.MenuId,
                        principalTable: "Menus",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_MenusPratosDoDia_Produtos_ProdutoId",
                        column: x => x.ProdutoId,
                        principalTable: "Produtos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_MenusPratosDoDia_MenuId_ProdutoId",
                table: "MenusPratosDoDia",
                columns: new[] { "MenuId", "ProdutoId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_MenusPratosDoDia_ProdutoId",
                table: "MenusPratosDoDia",
                column: "ProdutoId");

            // O prato do dia que cada menu já tinha passa a ser o primeiro da lista.
            migrationBuilder.Sql(
                "INSERT INTO MenusPratosDoDia (MenuId, ProdutoId, Ordem) SELECT Id, PratoDoDiaId, 0 FROM Menus WHERE PratoDoDiaId IS NOT NULL;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "MenusPratosDoDia");
        }
    }
}
