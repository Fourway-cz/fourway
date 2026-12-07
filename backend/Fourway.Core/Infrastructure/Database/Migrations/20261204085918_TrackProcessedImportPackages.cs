using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Fourway.Core.Infrastructure.Database.Migrations
{
    /// <inheritdoc />
    public partial class TrackProcessedImportPackages : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "processed_packages",
                table: "import_runs",
                type: "integer",
                nullable: false,
                defaultValue: 0);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "processed_packages",
                table: "import_runs");
        }
    }
}
