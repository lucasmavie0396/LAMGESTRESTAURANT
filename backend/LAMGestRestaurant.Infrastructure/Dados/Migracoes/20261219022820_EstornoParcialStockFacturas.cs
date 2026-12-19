using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LAMGestRestaurant.Infrastructure.Dados.Migracoes
{
    /// <inheritdoc />
    public partial class EstornoParcialStockFacturas : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "PedidoOrigemId",
                table: "Pedidos",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ItemOrigemId",
                table: "PedidoItens",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "StockBaixado",
                table: "Documentos",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateIndex(
                name: "IX_Pedidos_PedidoOrigemId",
                table: "Pedidos",
                column: "PedidoOrigemId",
                filter: "[PedidoOrigemId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_PedidoItens_ItemOrigemId",
                table: "PedidoItens",
                column: "ItemOrigemId",
                filter: "[ItemOrigemId] IS NOT NULL");

            migrationBuilder.AddForeignKey(
                name: "FK_PedidoItens_PedidoItens_ItemOrigemId",
                table: "PedidoItens",
                column: "ItemOrigemId",
                principalTable: "PedidoItens",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Pedidos_Pedidos_PedidoOrigemId",
                table: "Pedidos",
                column: "PedidoOrigemId",
                principalTable: "Pedidos",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_PedidoItens_PedidoItens_ItemOrigemId",
                table: "PedidoItens");

            migrationBuilder.DropForeignKey(
                name: "FK_Pedidos_Pedidos_PedidoOrigemId",
                table: "Pedidos");

            migrationBuilder.DropIndex(
                name: "IX_Pedidos_PedidoOrigemId",
                table: "Pedidos");

            migrationBuilder.DropIndex(
                name: "IX_PedidoItens_ItemOrigemId",
                table: "PedidoItens");

            migrationBuilder.DropColumn(
                name: "PedidoOrigemId",
                table: "Pedidos");

            migrationBuilder.DropColumn(
                name: "ItemOrigemId",
                table: "PedidoItens");

            migrationBuilder.DropColumn(
                name: "StockBaixado",
                table: "Documentos");
        }
    }
}
