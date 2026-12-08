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
            //
            // ALTER TYPE ... ADD VALUE zde nepsat ručně: Npgsql je vygeneruje sám
            // z anotací AlterDatabase níže (ADD VALUE 'B' AFTER 'A' atd.).
            // Ruční SQL by se provedlo navíc a migrace by spadla na
            // "42710: enum label already exists".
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
