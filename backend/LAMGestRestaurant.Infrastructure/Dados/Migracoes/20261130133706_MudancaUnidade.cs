using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LAMGestRestaurant.Infrastructure.Dados.Migracoes
{
    /// <inheritdoc />
    public partial class MudancaUnidade : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Unidade",
                table: "PedidoItens",
                type: "nvarchar(10)",
                maxLength: 10,
                nullable: false,
                defaultValue: "un");

            // Vendas já feitas: a unidade actual do produto (até aqui as vendas não guardavam a unidade).
            migrationBuilder.Sql(
                "UPDATE i SET Unidade = u.Codigo FROM PedidoItens i JOIN Produtos p ON p.Id = i.ProdutoId JOIN UnidadesMedida u ON u.Id = p.UnidadeMedidaId");

            migrationBuilder.AddColumn<int>(
                name: "ArtigoAnteriorId",
                table: "Artigos",
                type: "int",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Artigos_ArtigoAnteriorId",
                table: "Artigos",
                column: "ArtigoAnteriorId");

            migrationBuilder.AddForeignKey(
                name: "FK_Artigos_Artigos_ArtigoAnteriorId",
                table: "Artigos",
                column: "ArtigoAnteriorId",
                principalTable: "Artigos",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Artigos_Artigos_ArtigoAnteriorId",
                table: "Artigos");

            migrationBuilder.DropIndex(
                name: "IX_Artigos_ArtigoAnteriorId",
                table: "Artigos");

            migrationBuilder.DropColumn(
                name: "Unidade",
                table: "PedidoItens");

            migrationBuilder.DropColumn(
                name: "ArtigoAnteriorId",
                table: "Artigos");
        }
    }
}
