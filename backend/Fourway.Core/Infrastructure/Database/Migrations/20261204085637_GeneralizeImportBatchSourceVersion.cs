using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Fourway.Core.Infrastructure.Database.Migrations
{
    /// <inheritdoc />
    public partial class GeneralizeImportBatchSourceVersion : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameColumn(
                name: "jdf_version",
                table: "import_batches",
                newName: "source_version");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameColumn(
                name: "source_version",
                table: "import_batches",
                newName: "jdf_version");
        }
    }
}
