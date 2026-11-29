using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MyFashion.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddGarmentModelAndText : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Model",
                table: "Garments",
                type: "TEXT",
                maxLength: 60,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "VisibleText",
                table: "Garments",
                type: "TEXT",
                maxLength: 60,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Model",
                table: "Garments");

            migrationBuilder.DropColumn(
                name: "VisibleText",
                table: "Garments");
        }
    }
}
