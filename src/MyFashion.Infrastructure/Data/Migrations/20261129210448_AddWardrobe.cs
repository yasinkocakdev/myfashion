using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MyFashion.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddWardrobe : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "StyleReviews",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    CreatedAtUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                    ReferenceAccount = table.Column<string>(type: "TEXT", maxLength: 100, nullable: true),
                    Model = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                    InputTokens = table.Column<long>(type: "INTEGER", nullable: false),
                    OutputTokens = table.Column<long>(type: "INTEGER", nullable: false),
                    ResultJson = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StyleReviews", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "WardrobePhotos",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Sha256 = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                    ImagePath = table.Column<string>(type: "TEXT", maxLength: 300, nullable: false),
                    UploadedAtUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                    AnalysisJson = table.Column<string>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WardrobePhotos", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_StyleReviews_CreatedAtUtc",
                table: "StyleReviews",
                column: "CreatedAtUtc");

            migrationBuilder.CreateIndex(
                name: "IX_WardrobePhotos_Sha256",
                table: "WardrobePhotos",
                column: "Sha256",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "StyleReviews");

            migrationBuilder.DropTable(
                name: "WardrobePhotos");
        }
    }
}
