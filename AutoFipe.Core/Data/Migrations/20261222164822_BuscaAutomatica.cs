using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AutoFipe.Core.Data.Migrations
{
    /// <inheritdoc />
    public partial class BuscaAutomatica : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "BuscaAutomatica",
                table: "Veiculos",
                type: "INTEGER",
                nullable: false,
                // Veículos existentes continuam com a busca mensal ativa.
                defaultValue: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "BuscaAutomatica",
                table: "Veiculos");
        }
    }
}
