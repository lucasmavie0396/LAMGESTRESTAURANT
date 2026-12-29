using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LAMGestRestaurant.Infrastructure.Dados.Migracoes
{
    /// <inheritdoc />
    public partial class ActualizacaoAppTablets : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ActualizarErro",
                table: "Aparelhos",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ActualizarPedidoEmUtc",
                table: "Aparelhos",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "AppActualizavel",
                table: "Aparelhos",
                type: "bit",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ActualizarErro",
                table: "Aparelhos");

            migrationBuilder.DropColumn(
                name: "ActualizarPedidoEmUtc",
                table: "Aparelhos");

            migrationBuilder.DropColumn(
                name: "AppActualizavel",
                table: "Aparelhos");
        }
    }
}
