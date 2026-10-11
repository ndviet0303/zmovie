using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ZMovie.Infrastructure.Catalog.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddBilingualGenreAndEpisode : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "english_name",
                schema: "public",
                table: "genres",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "english_name",
                schema: "public",
                table: "episodes",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "english_name",
                schema: "public",
                table: "genres");

            migrationBuilder.DropColumn(
                name: "english_name",
                schema: "public",
                table: "episodes");
        }
    }
}
