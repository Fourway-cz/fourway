using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Fourway.Core.Infrastructure.Database.Migrations
{
    /// <inheritdoc />
    public partial class JdfLineTypeAndVehicleModeEnumValues : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Nové hodnoty PG enumů: B = městská s obsluhou příměstských oblastí,
            // M = metro. Existující hodnoty se nemění.
            migrationBuilder.Sql("ALTER TYPE route_line_type ADD VALUE IF NOT EXISTS 'B';");
            migrationBuilder.Sql("ALTER TYPE vehicle_mode ADD VALUE IF NOT EXISTS 'M';");

            migrationBuilder.AlterDatabase()
                .Annotation("Npgsql:Enum:agency_legal_form", "legal_person,natural_person")
                .Annotation("Npgsql:Enum:example_status", "active,archived")
                .Annotation("Npgsql:Enum:route_line_type", "A,B,V,Z,D,M,N,P")
                .Annotation("Npgsql:Enum:service_exception_type", "runs,does_not_run")
                .Annotation("Npgsql:Enum:stop_kind", "stops,passes_through")
                .Annotation("Npgsql:Enum:vehicle_mode", "A,T,E,V,M,L,P")
                .Annotation("Npgsql:Enum:week_parity", "all,odd,even")
                .Annotation("Npgsql:PostgresExtension:postgis", ",,")
                .Annotation("Npgsql:PostgresExtension:unaccent", ",,")
                .OldAnnotation("Npgsql:Enum:agency_legal_form", "legal_person,natural_person")
                .OldAnnotation("Npgsql:Enum:example_status", "active,archived")
                .OldAnnotation("Npgsql:Enum:route_line_type", "V,A,D,M,Z,P,N")
                .OldAnnotation("Npgsql:Enum:service_exception_type", "runs,does_not_run")
                .OldAnnotation("Npgsql:Enum:stop_kind", "stops,passes_through")
                .OldAnnotation("Npgsql:Enum:vehicle_mode", "A,T,E,V,L,P")
                .OldAnnotation("Npgsql:Enum:week_parity", "all,odd,even")
                .OldAnnotation("Npgsql:PostgresExtension:postgis", ",,")
                .OldAnnotation("Npgsql:PostgresExtension:unaccent", ",,");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterDatabase()
                .Annotation("Npgsql:Enum:agency_legal_form", "legal_person,natural_person")
                .Annotation("Npgsql:Enum:example_status", "active,archived")
                .Annotation("Npgsql:Enum:route_line_type", "V,A,D,M,Z,P,N")
                .Annotation("Npgsql:Enum:service_exception_type", "runs,does_not_run")
                .Annotation("Npgsql:Enum:stop_kind", "stops,passes_through")
                .Annotation("Npgsql:Enum:vehicle_mode", "A,T,E,V,L,P")
                .Annotation("Npgsql:Enum:week_parity", "all,odd,even")
                .Annotation("Npgsql:PostgresExtension:postgis", ",,")
                .Annotation("Npgsql:PostgresExtension:unaccent", ",,")
                .OldAnnotation("Npgsql:Enum:agency_legal_form", "legal_person,natural_person")
                .OldAnnotation("Npgsql:Enum:example_status", "active,archived")
                .OldAnnotation("Npgsql:Enum:route_line_type", "A,B,V,Z,D,M,N,P")
                .OldAnnotation("Npgsql:Enum:service_exception_type", "runs,does_not_run")
                .OldAnnotation("Npgsql:Enum:stop_kind", "stops,passes_through")
                .OldAnnotation("Npgsql:Enum:vehicle_mode", "A,T,E,V,M,L,P")
                .OldAnnotation("Npgsql:Enum:week_parity", "all,odd,even")
                .OldAnnotation("Npgsql:PostgresExtension:postgis", ",,")
                .OldAnnotation("Npgsql:PostgresExtension:unaccent", ",,");
        }
    }
}
