using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Fourway.Core.Infrastructure.Database.Migrations
{
    /// <inheritdoc />
    public partial class ImportRunsAndSourceEntityReferences : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "import_run_id",
                table: "import_batches",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "import_runs",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    source_name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    started_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    completed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    imported_packages = table.Column<int>(type: "integer", nullable: false),
                    skipped_packages = table.Column<int>(type: "integer", nullable: false),
                    failed_packages = table.Column<int>(type: "integer", nullable: false),
                    error_summary = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_import_runs", x => x.id);
                    table.CheckConstraint("ck_import_runs_status", "status IN ('running', 'succeeded', 'partial', 'failed')");
                });

            migrationBuilder.CreateTable(
                name: "source_entity_refs",
                columns: table => new
                {
                    import_batch_id = table.Column<Guid>(type: "uuid", nullable: false),
                    entity_type = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    external_id = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    entity_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_source_entity_refs", x => new { x.import_batch_id, x.entity_type, x.external_id });
                    table.ForeignKey(
                        name: "fk_source_entity_refs_import_batches_import_batch_id",
                        column: x => x.import_batch_id,
                        principalTable: "import_batches",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_import_batches_import_run_id",
                table: "import_batches",
                column: "import_run_id");

            migrationBuilder.CreateIndex(
                name: "ix_import_runs_started_at",
                table: "import_runs",
                column: "started_at");

            migrationBuilder.CreateIndex(
                name: "ix_source_entity_refs_entity_type_entity_id",
                table: "source_entity_refs",
                columns: new[] { "entity_type", "entity_id" });

            migrationBuilder.AddForeignKey(
                name: "fk_import_batches_import_runs_import_run_id",
                table: "import_batches",
                column: "import_run_id",
                principalTable: "import_runs",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_import_batches_import_runs_import_run_id",
                table: "import_batches");

            migrationBuilder.DropTable(
                name: "import_runs");

            migrationBuilder.DropTable(
                name: "source_entity_refs");

            migrationBuilder.DropIndex(
                name: "ix_import_batches_import_run_id",
                table: "import_batches");

            migrationBuilder.DropColumn(
                name: "import_run_id",
                table: "import_batches");
        }
    }
}
