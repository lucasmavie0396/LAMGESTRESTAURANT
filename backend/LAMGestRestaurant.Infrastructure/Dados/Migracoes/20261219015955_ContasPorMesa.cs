using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LAMGestRestaurant.Infrastructure.Dados.Migracoes
{
    /// <inheritdoc />
    public partial class ContasPorMesa : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "UX_Pedidos_MesaAberta",
                table: "Pedidos");

            migrationBuilder.AddColumn<int>(
                name: "ContaMesa",
                table: "Pedidos",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateIndex(
                name: "UX_Pedidos_MesaAberta",
                table: "Pedidos",
                columns: new[] { "MesaId", "ContaMesa" },
                unique: true,
                filter: "[MesaId] IS NOT NULL AND [Estado] = 'Aberto'");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "UX_Pedidos_MesaAberta",
                table: "Pedidos");

            migrationBuilder.DropColumn(
                name: "ContaMesa",
                table: "Pedidos");

            migrationBuilder.CreateIndex(
                name: "UX_Pedidos_MesaAberta",
                table: "Pedidos",
                column: "MesaId",
                unique: true,
                filter: "[MesaId] IS NOT NULL AND [Estado] = 'Aberto'");
        }
    }
}
