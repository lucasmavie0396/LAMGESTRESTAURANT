using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LAMGestRestaurant.Infrastructure.Dados.Migracoes
{
    /// <inheritdoc />
    public partial class ConsumoInterno : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ChaveConsumo",
                table: "Pedidos",
                type: "nvarchar(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ConsumoBeneficiario",
                table: "Pedidos",
                type: "nvarchar(150)",
                maxLength: 150,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ConsumoFuncionarioId",
                table: "Pedidos",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ConsumoRegistadoPorId",
                table: "Pedidos",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "CustoConsumo",
                table: "Pedidos",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MotivoConsumo",
                table: "Pedidos",
                type: "nvarchar(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TipoConsumo",
                table: "Pedidos",
                type: "nvarchar(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Pedidos_ChaveConsumo",
                table: "Pedidos",
                column: "ChaveConsumo",
                unique: true,
                filter: "[ChaveConsumo] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Pedidos_ConsumoFuncionarioId",
                table: "Pedidos",
                column: "ConsumoFuncionarioId");

            migrationBuilder.CreateIndex(
                name: "IX_Pedidos_ConsumoRegistadoPorId",
                table: "Pedidos",
                column: "ConsumoRegistadoPorId");

            migrationBuilder.AddForeignKey(
                name: "FK_Pedidos_Funcionarios_ConsumoFuncionarioId",
                table: "Pedidos",
                column: "ConsumoFuncionarioId",
                principalTable: "Funcionarios",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Pedidos_Utilizadores_ConsumoRegistadoPorId",
                table: "Pedidos",
                column: "ConsumoRegistadoPorId",
                principalTable: "Utilizadores",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Pedidos_Funcionarios_ConsumoFuncionarioId",
                table: "Pedidos");

            migrationBuilder.DropForeignKey(
                name: "FK_Pedidos_Utilizadores_ConsumoRegistadoPorId",
                table: "Pedidos");

            migrationBuilder.DropIndex(
                name: "IX_Pedidos_ChaveConsumo",
                table: "Pedidos");

            migrationBuilder.DropIndex(
                name: "IX_Pedidos_ConsumoFuncionarioId",
                table: "Pedidos");

            migrationBuilder.DropIndex(
                name: "IX_Pedidos_ConsumoRegistadoPorId",
                table: "Pedidos");

            migrationBuilder.DropColumn(
                name: "ChaveConsumo",
                table: "Pedidos");

            migrationBuilder.DropColumn(
                name: "ConsumoBeneficiario",
                table: "Pedidos");

            migrationBuilder.DropColumn(
                name: "ConsumoFuncionarioId",
                table: "Pedidos");

            migrationBuilder.DropColumn(
                name: "ConsumoRegistadoPorId",
                table: "Pedidos");

            migrationBuilder.DropColumn(
                name: "CustoConsumo",
                table: "Pedidos");

            migrationBuilder.DropColumn(
                name: "MotivoConsumo",
                table: "Pedidos");

            migrationBuilder.DropColumn(
                name: "TipoConsumo",
                table: "Pedidos");
        }
    }
}
