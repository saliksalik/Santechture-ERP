using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Santechture.Shared.Migrations
{
    /// <inheritdoc />
    public partial class Phase3ProductionCostingMaintenance : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "maintenance");

            migrationBuilder.EnsureSchema(
                name: "production");

            migrationBuilder.CreateTable(
                name: "assets",
                schema: "maintenance",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    type = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    parent_id = table.Column<Guid>(type: "uuid", nullable: true),
                    criticality = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    manufacturer = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    model = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    serial_no = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    installed_at = table.Column<DateOnly>(type: "date", nullable: true),
                    operating_hours = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    monitored_metric = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    alert_threshold = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: true),
                    threshold_direction = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                    notes = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_assets", x => x.id);
                    table.ForeignKey(
                        name: "fk_assets_assets_parent_id",
                        column: x => x.parent_id,
                        principalSchema: "maintenance",
                        principalTable: "assets",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "boms",
                schema: "production",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    product_item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    route = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    project_type = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    scrap_percent = table.Column<decimal>(type: "numeric(6,2)", precision: 6, scale: 2, nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    standard_material_cost = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    standard_labour_cost = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    standard_overhead_cost = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    standard_total_cost = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    rolled_up_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_boms", x => x.id);
                    table.ForeignKey(
                        name: "fk_boms_items_product_item_id",
                        column: x => x.product_item_id,
                        principalSchema: "inventory",
                        principalTable: "items",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "mes_postbacks",
                schema: "production",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    production_order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    order_no = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    crew = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    work_centre = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    good_count = table.Column<int>(type: "integer", nullable: false),
                    reject_count = table.Column<int>(type: "integer", nullable: false),
                    downtime_minutes = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    recorded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_mes_postbacks", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "sensor_readings",
                schema: "maintenance",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    asset_id = table.Column<Guid>(type: "uuid", nullable: false),
                    metric = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    value = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    unit = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    threshold = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: true),
                    direction = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                    breached = table.Column<bool>(type: "boolean", nullable: false),
                    work_order_id = table.Column<Guid>(type: "uuid", nullable: true),
                    recorded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_sensor_readings", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "work_centres",
                schema: "production",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    name = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    hourly_rate = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    overhead_rate_per_hour = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_work_centres", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "preventive_schedules",
                schema: "maintenance",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    asset_id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    task_description = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    frequency_days = table.Column<int>(type: "integer", nullable: false),
                    priority = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    next_due_at = table.Column<DateOnly>(type: "date", nullable: false),
                    last_generated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_preventive_schedules", x => x.id);
                    table.ForeignKey(
                        name: "fk_preventive_schedules_assets_asset_id",
                        column: x => x.asset_id,
                        principalSchema: "maintenance",
                        principalTable: "assets",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "work_orders",
                schema: "maintenance",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    work_order_no = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    asset_id = table.Column<Guid>(type: "uuid", nullable: false),
                    type = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    description = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    priority = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false, defaultValue: "open"),
                    scheduled_date = table.Column<DateOnly>(type: "date", nullable: true),
                    started_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    completed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    closed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    actual_hours = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    downtime_minutes = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    failure_code = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    cause_code = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    rca_text = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    assigned_to = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    parts_cost = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    labour_cost = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    source = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    notes = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    created_by = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_work_orders", x => x.id);
                    table.ForeignKey(
                        name: "fk_work_orders_assets_asset_id",
                        column: x => x.asset_id,
                        principalSchema: "maintenance",
                        principalTable: "assets",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "bom_lines",
                schema: "production",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    bom_id = table.Column<Guid>(type: "uuid", nullable: false),
                    item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    quantity = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_bom_lines", x => x.id);
                    table.ForeignKey(
                        name: "fk_bom_lines_boms_bom_id",
                        column: x => x.bom_id,
                        principalSchema: "production",
                        principalTable: "boms",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_bom_lines_items_item_id",
                        column: x => x.item_id,
                        principalSchema: "inventory",
                        principalTable: "items",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "production_orders",
                schema: "production",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    order_no = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    bom_id = table.Column<Guid>(type: "uuid", nullable: false),
                    item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    route = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    project_type = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    quantity_planned = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    quantity_good = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    quantity_scrap = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false, defaultValue: "planned"),
                    store_id = table.Column<Guid>(type: "uuid", nullable: false),
                    bin_id = table.Column<Guid>(type: "uuid", nullable: false),
                    cost_centre = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    due_date = table.Column<DateOnly>(type: "date", nullable: true),
                    notes = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    requested_by = table.Column<Guid>(type: "uuid", nullable: false),
                    released_by = table.Column<Guid>(type: "uuid", nullable: true),
                    released_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    received_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    closed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    scrap_allowance_percent = table.Column<decimal>(type: "numeric(6,2)", precision: 6, scale: 2, nullable: false),
                    standard_material_cost = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    standard_labour_cost = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    standard_overhead_cost = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    standard_total_cost = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    actual_material_cost = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    actual_labour_cost = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    actual_overhead_cost = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    actual_total_cost = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_production_orders", x => x.id);
                    table.ForeignKey(
                        name: "fk_production_orders_bins_bin_id",
                        column: x => x.bin_id,
                        principalSchema: "inventory",
                        principalTable: "bins",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_production_orders_boms_bom_id",
                        column: x => x.bom_id,
                        principalSchema: "production",
                        principalTable: "boms",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_production_orders_items_item_id",
                        column: x => x.item_id,
                        principalSchema: "inventory",
                        principalTable: "items",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_production_orders_stores_store_id",
                        column: x => x.store_id,
                        principalSchema: "inventory",
                        principalTable: "stores",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "bom_operations",
                schema: "production",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    bom_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sequence = table.Column<int>(type: "integer", nullable: false),
                    name = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    work_centre_id = table.Column<Guid>(type: "uuid", nullable: false),
                    standard_minutes = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_bom_operations", x => x.id);
                    table.ForeignKey(
                        name: "fk_bom_operations_boms_bom_id",
                        column: x => x.bom_id,
                        principalSchema: "production",
                        principalTable: "boms",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_bom_operations_work_centre_work_centre_id",
                        column: x => x.work_centre_id,
                        principalSchema: "production",
                        principalTable: "work_centres",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "work_order_parts",
                schema: "maintenance",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    work_order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    store_id = table.Column<Guid>(type: "uuid", nullable: false),
                    bin_id = table.Column<Guid>(type: "uuid", nullable: false),
                    quantity = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    unit_cost = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    total_cost = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    issue_no = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    issued_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    issued_by = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_work_order_parts", x => x.id);
                    table.ForeignKey(
                        name: "fk_work_order_parts_items_item_id",
                        column: x => x.item_id,
                        principalSchema: "inventory",
                        principalTable: "items",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_work_order_parts_work_orders_work_order_id",
                        column: x => x.work_order_id,
                        principalSchema: "maintenance",
                        principalTable: "work_orders",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "order_materials",
                schema: "production",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    quantity_per_unit = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    required_quantity = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    issued_quantity = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    standard_unit_cost = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    issued_cost = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_order_materials", x => x.id);
                    table.ForeignKey(
                        name: "fk_order_materials_items_item_id",
                        column: x => x.item_id,
                        principalSchema: "inventory",
                        principalTable: "items",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_order_materials_production_orders_order_id",
                        column: x => x.order_id,
                        principalSchema: "production",
                        principalTable: "production_orders",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "order_operations",
                schema: "production",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sequence = table.Column<int>(type: "integer", nullable: false),
                    name = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    work_centre_id = table.Column<Guid>(type: "uuid", nullable: false),
                    work_centre_code = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    standard_minutes = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    labour_rate = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    overhead_rate = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    actual_minutes = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    labour_cost = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    overhead_cost = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false, defaultValue: "pending"),
                    confirmed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    confirmed_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_order_operations", x => x.id);
                    table.ForeignKey(
                        name: "fk_order_operations_production_orders_order_id",
                        column: x => x.order_id,
                        principalSchema: "production",
                        principalTable: "production_orders",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_assets_code",
                schema: "maintenance",
                table: "assets",
                column: "code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_assets_parent_id",
                schema: "maintenance",
                table: "assets",
                column: "parent_id");

            migrationBuilder.CreateIndex(
                name: "ix_assets_type_parent_id",
                schema: "maintenance",
                table: "assets",
                columns: new[] { "type", "parent_id" });

            migrationBuilder.CreateIndex(
                name: "ix_bom_lines_bom_id",
                schema: "production",
                table: "bom_lines",
                column: "bom_id");

            migrationBuilder.CreateIndex(
                name: "ix_bom_lines_item_id",
                schema: "production",
                table: "bom_lines",
                column: "item_id");

            migrationBuilder.CreateIndex(
                name: "ix_bom_operations_bom_id",
                schema: "production",
                table: "bom_operations",
                column: "bom_id");

            migrationBuilder.CreateIndex(
                name: "ix_bom_operations_work_centre_id",
                schema: "production",
                table: "bom_operations",
                column: "work_centre_id");

            migrationBuilder.CreateIndex(
                name: "ix_boms_code",
                schema: "production",
                table: "boms",
                column: "code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_boms_product_item_id_is_active",
                schema: "production",
                table: "boms",
                columns: new[] { "product_item_id", "is_active" });

            migrationBuilder.CreateIndex(
                name: "ix_mes_postbacks_production_order_id",
                schema: "production",
                table: "mes_postbacks",
                column: "production_order_id");

            migrationBuilder.CreateIndex(
                name: "ix_mes_postbacks_recorded_at",
                schema: "production",
                table: "mes_postbacks",
                column: "recorded_at");

            migrationBuilder.CreateIndex(
                name: "ix_order_materials_item_id",
                schema: "production",
                table: "order_materials",
                column: "item_id");

            migrationBuilder.CreateIndex(
                name: "ix_order_materials_order_id",
                schema: "production",
                table: "order_materials",
                column: "order_id");

            migrationBuilder.CreateIndex(
                name: "ix_order_operations_order_id",
                schema: "production",
                table: "order_operations",
                column: "order_id");

            migrationBuilder.CreateIndex(
                name: "ix_preventive_schedules_asset_id",
                schema: "maintenance",
                table: "preventive_schedules",
                column: "asset_id");

            migrationBuilder.CreateIndex(
                name: "ix_preventive_schedules_is_active_next_due_at",
                schema: "maintenance",
                table: "preventive_schedules",
                columns: new[] { "is_active", "next_due_at" });

            migrationBuilder.CreateIndex(
                name: "ix_production_orders_bin_id",
                schema: "production",
                table: "production_orders",
                column: "bin_id");

            migrationBuilder.CreateIndex(
                name: "ix_production_orders_bom_id",
                schema: "production",
                table: "production_orders",
                column: "bom_id");

            migrationBuilder.CreateIndex(
                name: "ix_production_orders_item_id",
                schema: "production",
                table: "production_orders",
                column: "item_id");

            migrationBuilder.CreateIndex(
                name: "ix_production_orders_order_no",
                schema: "production",
                table: "production_orders",
                column: "order_no",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_production_orders_status_item_id",
                schema: "production",
                table: "production_orders",
                columns: new[] { "status", "item_id" });

            migrationBuilder.CreateIndex(
                name: "ix_production_orders_store_id",
                schema: "production",
                table: "production_orders",
                column: "store_id");

            migrationBuilder.CreateIndex(
                name: "ix_sensor_readings_asset_id_recorded_at",
                schema: "maintenance",
                table: "sensor_readings",
                columns: new[] { "asset_id", "recorded_at" });

            migrationBuilder.CreateIndex(
                name: "ix_work_centres_code",
                schema: "production",
                table: "work_centres",
                column: "code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_work_order_parts_item_id",
                schema: "maintenance",
                table: "work_order_parts",
                column: "item_id");

            migrationBuilder.CreateIndex(
                name: "ix_work_order_parts_work_order_id",
                schema: "maintenance",
                table: "work_order_parts",
                column: "work_order_id");

            migrationBuilder.CreateIndex(
                name: "ix_work_orders_asset_id",
                schema: "maintenance",
                table: "work_orders",
                column: "asset_id");

            migrationBuilder.CreateIndex(
                name: "ix_work_orders_status_asset_id",
                schema: "maintenance",
                table: "work_orders",
                columns: new[] { "status", "asset_id" });

            migrationBuilder.CreateIndex(
                name: "ix_work_orders_work_order_no",
                schema: "maintenance",
                table: "work_orders",
                column: "work_order_no",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "bom_lines",
                schema: "production");

            migrationBuilder.DropTable(
                name: "bom_operations",
                schema: "production");

            migrationBuilder.DropTable(
                name: "mes_postbacks",
                schema: "production");

            migrationBuilder.DropTable(
                name: "order_materials",
                schema: "production");

            migrationBuilder.DropTable(
                name: "order_operations",
                schema: "production");

            migrationBuilder.DropTable(
                name: "preventive_schedules",
                schema: "maintenance");

            migrationBuilder.DropTable(
                name: "sensor_readings",
                schema: "maintenance");

            migrationBuilder.DropTable(
                name: "work_order_parts",
                schema: "maintenance");

            migrationBuilder.DropTable(
                name: "work_centres",
                schema: "production");

            migrationBuilder.DropTable(
                name: "production_orders",
                schema: "production");

            migrationBuilder.DropTable(
                name: "work_orders",
                schema: "maintenance");

            migrationBuilder.DropTable(
                name: "boms",
                schema: "production");

            migrationBuilder.DropTable(
                name: "assets",
                schema: "maintenance");
        }
    }
}
