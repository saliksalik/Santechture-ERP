using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Santechture.Shared.Migrations
{
    /// <inheritdoc />
    public partial class InitialCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                CREATE SCHEMA IF NOT EXISTS iam;
                CREATE SCHEMA IF NOT EXISTS workflow;
                CREATE SCHEMA IF NOT EXISTS audit;
                CREATE SCHEMA IF NOT EXISTS core;
                CREATE SCHEMA IF NOT EXISTS procurement;
                CREATE SCHEMA IF NOT EXISTS inventory;
                CREATE SCHEMA IF NOT EXISTS sales;
                CREATE SCHEMA IF NOT EXISTS production;
                CREATE SCHEMA IF NOT EXISTS maintenance;
                CREATE SCHEMA IF NOT EXISTS finance;
                CREATE SCHEMA IF NOT EXISTS quality;
                CREATE SCHEMA IF NOT EXISTS trace;
                """);

            migrationBuilder.CreateTable(
                name: "company",
                schema: "core",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_company", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "document_sequence",
                schema: "core",
                columns: table => new
                {
                    doc_type = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    year = table.Column<int>(type: "integer", nullable: false),
                    last_number = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_document_sequence", x => new { x.doc_type, x.year });
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "company",
                schema: "core");

            migrationBuilder.DropTable(
                name: "document_sequence",
                schema: "core");

            migrationBuilder.Sql("""
                DROP SCHEMA IF EXISTS iam CASCADE;
                DROP SCHEMA IF EXISTS workflow CASCADE;
                DROP SCHEMA IF EXISTS audit CASCADE;
                DROP SCHEMA IF EXISTS core CASCADE;
                DROP SCHEMA IF EXISTS procurement CASCADE;
                DROP SCHEMA IF EXISTS inventory CASCADE;
                DROP SCHEMA IF EXISTS sales CASCADE;
                DROP SCHEMA IF EXISTS production CASCADE;
                DROP SCHEMA IF EXISTS maintenance CASCADE;
                DROP SCHEMA IF EXISTS finance CASCADE;
                DROP SCHEMA IF EXISTS quality CASCADE;
                DROP SCHEMA IF EXISTS trace CASCADE;
                """);
        }
    }
}
