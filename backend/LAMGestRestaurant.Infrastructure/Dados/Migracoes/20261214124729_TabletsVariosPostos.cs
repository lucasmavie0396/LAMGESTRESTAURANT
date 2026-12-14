using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LAMGestRestaurant.Infrastructure.Dados.Migracoes
{
    /// <inheritdoc />
    public partial class TabletsVariosPostos : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "UX_Terminais_LigacaoTablets",
                table: "Terminais");

            migrationBuilder.CreateIndex(
                name: "UX_Terminais_TabletsCodigoHash",
                table: "Terminais",
                column: "TabletsCodigoHash",
                unique: true,
                filter: "[TabletsCodigoHash] IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "UX_Terminais_TabletsCodigoHash",
                table: "Terminais");

            migrationBuilder.CreateIndex(
                name: "UX_Terminais_LigacaoTablets",
                table: "Terminais",
                column: "LigacaoTablets",
                unique: true,
                filter: "[LigacaoTablets] = 1");
        }
    }
}
