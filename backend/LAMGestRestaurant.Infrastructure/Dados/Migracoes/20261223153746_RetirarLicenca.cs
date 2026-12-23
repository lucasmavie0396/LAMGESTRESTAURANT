using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LAMGestRestaurant.Infrastructure.Dados.Migracoes
{
    /// <inheritdoc />
    public partial class RetirarLicenca : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "MotivoRetirada",
                table: "Licencas",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "RetiradaEmUtc",
                table: "Licencas",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "RetiradaPorId",
                table: "Licencas",
                type: "int",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Licencas_RetiradaPorId",
                table: "Licencas",
                column: "RetiradaPorId");

            migrationBuilder.AddForeignKey(
                name: "FK_Licencas_Utilizadores_RetiradaPorId",
                table: "Licencas",
                column: "RetiradaPorId",
                principalTable: "Utilizadores",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Licencas_Utilizadores_RetiradaPorId",
                table: "Licencas");

            migrationBuilder.DropIndex(
                name: "IX_Licencas_RetiradaPorId",
                table: "Licencas");

            migrationBuilder.DropColumn(
                name: "MotivoRetirada",
                table: "Licencas");

            migrationBuilder.DropColumn(
                name: "RetiradaEmUtc",
                table: "Licencas");

            migrationBuilder.DropColumn(
                name: "RetiradaPorId",
                table: "Licencas");
        }
    }
}
