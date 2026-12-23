using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Santechture.Shared.Migrations
{
    /// <inheritdoc />
    public partial class Phase4TraceQuality : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "quality");

            migrationBuilder.EnsureSchema(
                name: "trace");

            migrationBuilder.CreateTable(
                name: "decommission_records",
                schema: "trace",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    unit_id = table.Column<Guid>(type: "uuid", nullable: false),
                    unit_serial = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    witness_name = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    approver_email = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    approved_by = table.Column<Guid>(type: "uuid", nullable: false),
                    reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    disposition = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    notes = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    decommissioned_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_decommission_records", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "defect_codes",
                schema: "quality",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    name = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    category = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    severity = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_defect_codes", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "exceptions",
                schema: "trace",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    exception_no = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    unit_serial = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    stage_code = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    exception_type = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    message = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    device_id = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    resolution_notes = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    resolved_by = table.Column<Guid>(type: "uuid", nullable: true),
                    resolved_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_exceptions", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "holds",
                schema: "trace",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    unit_serial = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    stage_code = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    hold_type = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    released_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    released_by = table.Column<Guid>(type: "uuid", nullable: true),
                    release_reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_holds", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "inspection_templates",
                schema: "quality",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    name = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    stage_code = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_inspection_templates", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "overrides",
                schema: "trace",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    unit_serial = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    stage_code = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    scan_type = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    outcome = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    reason = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    second_approver_email = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    requested_by = table.Column<Guid>(type: "uuid", nullable: false),
                    requested_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    scan_event_id = table.Column<long>(type: "bigint", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_overrides", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "routes",
                schema: "trace",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    name = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_routes", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "sampling_plans",
                schema: "quality",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    name = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    lot_size_from = table.Column<int>(type: "integer", nullable: false),
                    lot_size_to = table.Column<int>(type: "integer", nullable: false),
                    sample_size = table.Column<int>(type: "integer", nullable: false),
                    accept_number = table.Column<int>(type: "integer", nullable: false),
                    reject_number = table.Column<int>(type: "integer", nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_sampling_plans", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "serial_patterns",
                schema: "trace",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    unit_type = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    prefix = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    type_code = table.Column<string>(type: "character varying(4)", maxLength: 4, nullable: false),
                    next_sequence = table.Column<int>(type: "integer", nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_serial_patterns", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "serial_ranges",
                schema: "trace",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    prefix = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    year = table.Column<int>(type: "integer", nullable: false),
                    from_serial = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    to_serial = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    from_sequence = table.Column<int>(type: "integer", nullable: false),
                    to_sequence = table.Column<int>(type: "integer", nullable: false),
                    count = table.Column<int>(type: "integer", nullable: false),
                    product_item_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_serial_ranges", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "stage_reconciliation",
                schema: "trace",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    route_id = table.Column<Guid>(type: "uuid", nullable: false),
                    stage_code = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    in_count = table.Column<int>(type: "integer", nullable: false),
                    out_count = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_stage_reconciliation", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "inspection_template_items",
                schema: "quality",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    template_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sequence = table.Column<int>(type: "integer", nullable: false),
                    check_point = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    required = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_inspection_template_items", x => x.id);
                    table.ForeignKey(
                        name: "fk_inspection_template_items_inspection_templates_template_id",
                        column: x => x.template_id,
                        principalSchema: "quality",
                        principalTable: "inspection_templates",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "inspections",
                schema: "quality",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    inspection_no = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    template_id = table.Column<Guid>(type: "uuid", nullable: true),
                    template_code = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    unit_serial = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    stage_code = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false, defaultValue: "completed"),
                    disposition = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    defect_code_id = table.Column<Guid>(type: "uuid", nullable: true),
                    ncm_id = table.Column<Guid>(type: "uuid", nullable: true),
                    ncm_no = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    notes = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    evidence_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    inspector_id = table.Column<Guid>(type: "uuid", nullable: false),
                    inspected_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_inspections", x => x.id);
                    table.ForeignKey(
                        name: "fk_inspections_defect_codes_defect_code_id",
                        column: x => x.defect_code_id,
                        principalSchema: "quality",
                        principalTable: "defect_codes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_inspections_inspection_template_template_id",
                        column: x => x.template_id,
                        principalSchema: "quality",
                        principalTable: "inspection_templates",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "product_routes",
                schema: "trace",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    product_item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    route_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_product_routes", x => x.id);
                    table.ForeignKey(
                        name: "fk_product_routes_trace_route_route_id",
                        column: x => x.route_id,
                        principalSchema: "trace",
                        principalTable: "routes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "route_stages",
                schema: "trace",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    route_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sequence = table.Column<int>(type: "integer", nullable: false),
                    code = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    name = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    requires_inspection = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_route_stages", x => x.id);
                    table.ForeignKey(
                        name: "fk_route_stages_routes_route_id",
                        column: x => x.route_id,
                        principalSchema: "trace",
                        principalTable: "routes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "trace_units",
                schema: "trace",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    unit_type = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    serial = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    serial_year = table.Column<int>(type: "integer", nullable: false),
                    sequence_number = table.Column<int>(type: "integer", nullable: false),
                    product_item_id = table.Column<Guid>(type: "uuid", nullable: true),
                    parent_id = table.Column<Guid>(type: "uuid", nullable: true),
                    route_id = table.Column<Guid>(type: "uuid", nullable: true),
                    stage_code = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    quantity = table.Column<decimal>(type: "numeric", nullable: false),
                    uom = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    asset_tag = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    declared_quantity = table.Column<int>(type: "integer", nullable: true),
                    counted_quantity = table.Column<int>(type: "integer", nullable: true),
                    label_print_count = table.Column<int>(type: "integer", nullable: false),
                    label_printed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    stage_entered_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_trace_units", x => x.id);
                    table.ForeignKey(
                        name: "fk_trace_units_routes_route_id",
                        column: x => x.route_id,
                        principalSchema: "trace",
                        principalTable: "routes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "inspection_results",
                schema: "quality",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    inspection_id = table.Column<Guid>(type: "uuid", nullable: false),
                    check_point = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    result = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    measured_value = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    notes = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_inspection_results", x => x.id);
                    table.ForeignKey(
                        name: "fk_inspection_results_inspections_inspection_id",
                        column: x => x.inspection_id,
                        principalSchema: "quality",
                        principalTable: "inspections",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ncms",
                schema: "quality",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    ncm_no = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    inspection_id = table.Column<Guid>(type: "uuid", nullable: true),
                    inspection_no = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    unit_serial = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    stage_code = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    defect_code_id = table.Column<Guid>(type: "uuid", nullable: true),
                    title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    description = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    root_cause = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false, defaultValue: "open"),
                    owner = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    raised_by = table.Column<Guid>(type: "uuid", nullable: false),
                    raised_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    closed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_ncms", x => x.id);
                    table.ForeignKey(
                        name: "fk_ncms_defect_codes_defect_code_id",
                        column: x => x.defect_code_id,
                        principalSchema: "quality",
                        principalTable: "defect_codes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_ncms_inspections_inspection_id",
                        column: x => x.inspection_id,
                        principalSchema: "quality",
                        principalTable: "inspections",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "scan_events",
                schema: "trace",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    unit_id = table.Column<Guid>(type: "uuid", nullable: false),
                    unit_serial = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    stage_code = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    scan_type = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    qty = table.Column<decimal>(type: "numeric", nullable: false),
                    device_id = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    location = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    operator_id = table.Column<Guid>(type: "uuid", nullable: true),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    override_reason = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    override_id = table.Column<Guid>(type: "uuid", nullable: true),
                    idempotency_key = table.Column<string>(type: "character varying(240)", maxLength: 240, nullable: false),
                    payload = table.Column<string>(type: "jsonb", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_scan_events", x => x.id);
                    table.ForeignKey(
                        name: "fk_scan_events_trace_unit_unit_id",
                        column: x => x.unit_id,
                        principalSchema: "trace",
                        principalTable: "trace_units",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "capa_actions",
                schema: "quality",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    capa_no = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    ncm_id = table.Column<Guid>(type: "uuid", nullable: false),
                    action_type = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    description = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    root_cause = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    owner = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    due_date = table.Column<DateOnly>(type: "date", nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    completed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    closed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    evidence_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    closure_notes = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_capa_actions", x => x.id);
                    table.ForeignKey(
                        name: "fk_capa_actions_ncms_ncm_id",
                        column: x => x.ncm_id,
                        principalSchema: "quality",
                        principalTable: "ncms",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_capa_actions_capa_no",
                schema: "quality",
                table: "capa_actions",
                column: "capa_no",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_capa_actions_ncm_id",
                schema: "quality",
                table: "capa_actions",
                column: "ncm_id");

            migrationBuilder.CreateIndex(
                name: "ix_capa_actions_status",
                schema: "quality",
                table: "capa_actions",
                column: "status");

            migrationBuilder.CreateIndex(
                name: "ix_decommission_records_unit_id",
                schema: "trace",
                table: "decommission_records",
                column: "unit_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_decommission_records_unit_serial",
                schema: "trace",
                table: "decommission_records",
                column: "unit_serial");

            migrationBuilder.CreateIndex(
                name: "ix_defect_codes_code",
                schema: "quality",
                table: "defect_codes",
                column: "code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_exceptions_exception_no",
                schema: "trace",
                table: "exceptions",
                column: "exception_no",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_exceptions_exception_type",
                schema: "trace",
                table: "exceptions",
                column: "exception_type");

            migrationBuilder.CreateIndex(
                name: "ix_exceptions_status_created_at",
                schema: "trace",
                table: "exceptions",
                columns: new[] { "status", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ix_holds_stage_code",
                schema: "trace",
                table: "holds",
                column: "stage_code");

            migrationBuilder.CreateIndex(
                name: "ix_holds_status",
                schema: "trace",
                table: "holds",
                column: "status");

            migrationBuilder.CreateIndex(
                name: "ix_holds_unit_serial",
                schema: "trace",
                table: "holds",
                column: "unit_serial");

            migrationBuilder.CreateIndex(
                name: "ix_inspection_results_inspection_id",
                schema: "quality",
                table: "inspection_results",
                column: "inspection_id");

            migrationBuilder.CreateIndex(
                name: "ix_inspection_template_items_template_id",
                schema: "quality",
                table: "inspection_template_items",
                column: "template_id");

            migrationBuilder.CreateIndex(
                name: "ix_inspection_templates_code",
                schema: "quality",
                table: "inspection_templates",
                column: "code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_inspections_defect_code_id",
                schema: "quality",
                table: "inspections",
                column: "defect_code_id");

            migrationBuilder.CreateIndex(
                name: "ix_inspections_inspected_at",
                schema: "quality",
                table: "inspections",
                column: "inspected_at");

            migrationBuilder.CreateIndex(
                name: "ix_inspections_inspection_no",
                schema: "quality",
                table: "inspections",
                column: "inspection_no",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_inspections_template_id",
                schema: "quality",
                table: "inspections",
                column: "template_id");

            migrationBuilder.CreateIndex(
                name: "ix_inspections_unit_serial_stage_code_inspected_at",
                schema: "quality",
                table: "inspections",
                columns: new[] { "unit_serial", "stage_code", "inspected_at" });

            migrationBuilder.CreateIndex(
                name: "ix_ncms_defect_code_id",
                schema: "quality",
                table: "ncms",
                column: "defect_code_id");

            migrationBuilder.CreateIndex(
                name: "ix_ncms_inspection_id",
                schema: "quality",
                table: "ncms",
                column: "inspection_id");

            migrationBuilder.CreateIndex(
                name: "ix_ncms_ncm_no",
                schema: "quality",
                table: "ncms",
                column: "ncm_no",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_ncms_raised_at",
                schema: "quality",
                table: "ncms",
                column: "raised_at");

            migrationBuilder.CreateIndex(
                name: "ix_ncms_status_raised_at",
                schema: "quality",
                table: "ncms",
                columns: new[] { "status", "raised_at" });

            migrationBuilder.CreateIndex(
                name: "ix_overrides_unit_serial",
                schema: "trace",
                table: "overrides",
                column: "unit_serial");

            migrationBuilder.CreateIndex(
                name: "ix_product_routes_product_item_id",
                schema: "trace",
                table: "product_routes",
                column: "product_item_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_product_routes_route_id",
                schema: "trace",
                table: "product_routes",
                column: "route_id");

            migrationBuilder.CreateIndex(
                name: "ix_route_stages_route_id_code",
                schema: "trace",
                table: "route_stages",
                columns: new[] { "route_id", "code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_route_stages_route_id_sequence",
                schema: "trace",
                table: "route_stages",
                columns: new[] { "route_id", "sequence" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_routes_code",
                schema: "trace",
                table: "routes",
                column: "code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_sampling_plans_code",
                schema: "quality",
                table: "sampling_plans",
                column: "code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_sampling_plans_lot_size_from_lot_size_to",
                schema: "quality",
                table: "sampling_plans",
                columns: new[] { "lot_size_from", "lot_size_to" });

            migrationBuilder.CreateIndex(
                name: "ix_scan_events_idempotency_key",
                schema: "trace",
                table: "scan_events",
                column: "idempotency_key",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_scan_events_occurred_at",
                schema: "trace",
                table: "scan_events",
                column: "occurred_at");

            migrationBuilder.CreateIndex(
                name: "ix_scan_events_stage_code_occurred_at",
                schema: "trace",
                table: "scan_events",
                columns: new[] { "stage_code", "occurred_at" });

            migrationBuilder.CreateIndex(
                name: "ix_scan_events_unit_id_occurred_at",
                schema: "trace",
                table: "scan_events",
                columns: new[] { "unit_id", "occurred_at" });

            migrationBuilder.CreateIndex(
                name: "uq_unit_consumed_once",
                schema: "trace",
                table: "scan_events",
                column: "unit_id",
                unique: true,
                filter: "scan_type = 'consume' AND status = 'ok'");

            migrationBuilder.CreateIndex(
                name: "ix_serial_patterns_unit_type",
                schema: "trace",
                table: "serial_patterns",
                column: "unit_type",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_serial_ranges_prefix_year",
                schema: "trace",
                table: "serial_ranges",
                columns: new[] { "prefix", "year" });

            migrationBuilder.CreateIndex(
                name: "ix_stage_reconciliation_route_id_stage_code",
                schema: "trace",
                table: "stage_reconciliation",
                columns: new[] { "route_id", "stage_code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_trace_units_parent_id",
                schema: "trace",
                table: "trace_units",
                column: "parent_id");

            migrationBuilder.CreateIndex(
                name: "ix_trace_units_product_item_id",
                schema: "trace",
                table: "trace_units",
                column: "product_item_id");

            migrationBuilder.CreateIndex(
                name: "ix_trace_units_route_id",
                schema: "trace",
                table: "trace_units",
                column: "route_id");

            migrationBuilder.CreateIndex(
                name: "ix_trace_units_serial_serial_year",
                schema: "trace",
                table: "trace_units",
                columns: new[] { "serial", "serial_year" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_trace_units_stage_code_status",
                schema: "trace",
                table: "trace_units",
                columns: new[] { "stage_code", "status" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "capa_actions",
                schema: "quality");

            migrationBuilder.DropTable(
                name: "decommission_records",
                schema: "trace");

            migrationBuilder.DropTable(
                name: "exceptions",
                schema: "trace");

            migrationBuilder.DropTable(
                name: "holds",
                schema: "trace");

            migrationBuilder.DropTable(
                name: "inspection_results",
                schema: "quality");

            migrationBuilder.DropTable(
                name: "inspection_template_items",
                schema: "quality");

            migrationBuilder.DropTable(
                name: "overrides",
                schema: "trace");

            migrationBuilder.DropTable(
                name: "product_routes",
                schema: "trace");

            migrationBuilder.DropTable(
                name: "route_stages",
                schema: "trace");

            migrationBuilder.DropTable(
                name: "sampling_plans",
                schema: "quality");

            migrationBuilder.DropTable(
                name: "scan_events",
                schema: "trace");

            migrationBuilder.DropTable(
                name: "serial_patterns",
                schema: "trace");

            migrationBuilder.DropTable(
                name: "serial_ranges",
                schema: "trace");

            migrationBuilder.DropTable(
                name: "stage_reconciliation",
                schema: "trace");

            migrationBuilder.DropTable(
                name: "ncms",
                schema: "quality");

            migrationBuilder.DropTable(
                name: "trace_units",
                schema: "trace");

            migrationBuilder.DropTable(
                name: "inspections",
                schema: "quality");

            migrationBuilder.DropTable(
                name: "routes",
                schema: "trace");

            migrationBuilder.DropTable(
                name: "defect_codes",
                schema: "quality");

            migrationBuilder.DropTable(
                name: "inspection_templates",
                schema: "quality");
        }
    }
}
