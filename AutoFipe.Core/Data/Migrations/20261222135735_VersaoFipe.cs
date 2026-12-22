using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AutoFipe.Core.Data.Migrations
{
    /// <inheritdoc />
    public partial class VersaoFipe : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "CodigoAnoFipe",
                table: "Veiculos",
                type: "TEXT",
                maxLength: 12,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "VersaoFipe",
                table: "Veiculos",
                type: "TEXT",
                maxLength: 40,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CodigoAnoFipe",
                table: "Veiculos");

            migrationBuilder.DropColumn(
                name: "VersaoFipe",
                table: "Veiculos");
        }
    }
}
