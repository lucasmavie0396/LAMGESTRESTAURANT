using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LAMGestRestaurant.Infrastructure.Dados.Migracoes
{
    /// <inheritdoc />
    public partial class LeitoresRede : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ChaveCifrada",
                table: "LeitoresAssiduidade",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Modelo",
                table: "LeitoresAssiduidade",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Modo",
                table: "LeitoresAssiduidade",
                type: "nvarchar(30)",
                maxLength: 30,
                nullable: false,
                defaultValue: "Envio");

            migrationBuilder.AddColumn<int>(
                name: "Porta",
                table: "LeitoresAssiduidade",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "UltimaLeituraUtc",
                table: "LeitoresAssiduidade",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "UltimaMarcacaoUtc",
                table: "LeitoresAssiduidade",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "UltimoErro",
                table: "LeitoresAssiduidade",
                type: "nvarchar(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "UltimoErroUtc",
                table: "LeitoresAssiduidade",
                type: "datetime2",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ChaveCifrada",
                table: "LeitoresAssiduidade");

            migrationBuilder.DropColumn(
                name: "Modelo",
                table: "LeitoresAssiduidade");

            migrationBuilder.DropColumn(
                name: "Modo",
                table: "LeitoresAssiduidade");

            migrationBuilder.DropColumn(
                name: "Porta",
                table: "LeitoresAssiduidade");

            migrationBuilder.DropColumn(
                name: "UltimaLeituraUtc",
                table: "LeitoresAssiduidade");

            migrationBuilder.DropColumn(
                name: "UltimaMarcacaoUtc",
                table: "LeitoresAssiduidade");

            migrationBuilder.DropColumn(
                name: "UltimoErro",
                table: "LeitoresAssiduidade");

            migrationBuilder.DropColumn(
                name: "UltimoErroUtc",
                table: "LeitoresAssiduidade");
        }
    }
}
