using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LAMGestRestaurant.Infrastructure.Dados.Migracoes
{
    /// <inheritdoc />
    public partial class PlantaSala : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "PlantaColunas",
                table: "Zonas",
                type: "int",
                nullable: false,
                defaultValue: 24);

            migrationBuilder.AddColumn<int>(
                name: "PlantaLinhas",
                table: "Zonas",
                type: "int",
                nullable: false,
                defaultValue: 16);

            migrationBuilder.AddColumn<int>(
                name: "PlantaVersao",
                table: "Zonas",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "PlantaAltura",
                table: "Mesas",
                type: "int",
                nullable: false,
                defaultValue: 2);

            migrationBuilder.AddColumn<int>(
                name: "PlantaLargura",
                table: "Mesas",
                type: "int",
                nullable: false,
                defaultValue: 2);

            migrationBuilder.AddColumn<bool>(
                name: "PlantaRedonda",
                table: "Mesas",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "PlantaX",
                table: "Mesas",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "PlantaY",
                table: "Mesas",
                type: "int",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "PlantaColunas",
                table: "Zonas");

            migrationBuilder.DropColumn(
                name: "PlantaLinhas",
                table: "Zonas");

            migrationBuilder.DropColumn(
                name: "PlantaVersao",
                table: "Zonas");

            migrationBuilder.DropColumn(
                name: "PlantaAltura",
                table: "Mesas");

            migrationBuilder.DropColumn(
                name: "PlantaLargura",
                table: "Mesas");

            migrationBuilder.DropColumn(
                name: "PlantaRedonda",
                table: "Mesas");

            migrationBuilder.DropColumn(
                name: "PlantaX",
                table: "Mesas");

            migrationBuilder.DropColumn(
                name: "PlantaY",
                table: "Mesas");
        }
    }
}
