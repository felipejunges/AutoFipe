using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AutoFipe.Core.Data.Migrations
{
    /// <inheritdoc />
    public partial class ModificadoEm : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "ModificadoEm",
                table: "Cotacoes",
                type: "TEXT",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ModificadoEm",
                table: "Cotacoes");
        }
    }
}
