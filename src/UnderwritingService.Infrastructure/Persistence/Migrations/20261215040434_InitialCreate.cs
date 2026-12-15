using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace UnderwritingService.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "underwriting");

            migrationBuilder.CreateTable(
                name: "inbox_messages",
                schema: "underwriting",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    type = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    source = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: true),
                    received_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    outcome = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    error = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_inbox_messages", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "outbox_messages",
                schema: "underwriting",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    type = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    payload = table.Column<string>(type: "jsonb", nullable: false),
                    occurred_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    processed_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    attempt_count = table.Column<int>(type: "integer", nullable: false),
                    last_error = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_outbox_messages", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "underwriting_cases",
                schema: "underwriting",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    quotation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    application_id = table.Column<Guid>(type: "uuid", nullable: true),
                    application_number = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    customer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    product_id = table.Column<Guid>(type: "uuid", nullable: false),
                    attempt_number = table.Column<int>(type: "integer", nullable: false),
                    status = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    channel = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    idempotency_key = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    current_assessment_id = table.Column<Guid>(type: "uuid", nullable: true),
                    current_decision_id = table.Column<Guid>(type: "uuid", nullable: true),
                    submitted_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    completed_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    created_by = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    row_version = table.Column<long>(type: "bigint", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_underwriting_cases", x => x.id);
                    table.CheckConstraint("ck_underwriting_cases_status", "status IN ('draft', 'submitted', 'assessing', 'pending_information', 'referred', 'completed', 'cancelled')");
                });

            migrationBuilder.CreateTable(
                name: "underwriting_rule_sets",
                schema: "underwriting",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    product_id = table.Column<Guid>(type: "uuid", nullable: true),
                    version_number = table.Column<int>(type: "integer", nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    description = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    status = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    effective_from = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    effective_to = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    row_version = table.Column<long>(type: "bigint", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_underwriting_rule_sets", x => x.id);
                    table.CheckConstraint("ck_underwriting_rule_sets_status", "status IN ('draft', 'active', 'retired')");
                });

            migrationBuilder.CreateTable(
                name: "case_snapshots",
                schema: "underwriting",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false),
                    channel = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    data = table.Column<string>(type: "jsonb", nullable: false),
                    received_by = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    received_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    underwriting_case_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_case_snapshots", x => x.id);
                    table.CheckConstraint("ck_case_snapshots_channel", "channel IN ('api', 'event')");
                    table.ForeignKey(
                        name: "fk_case_snapshots_underwriting_cases_underwriting_case_id",
                        column: x => x.underwriting_case_id,
                        principalSchema: "underwriting",
                        principalTable: "underwriting_cases",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "risk_assessments",
                schema: "underwriting",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    assessment_number = table.Column<int>(type: "integer", nullable: false),
                    snapshot_version = table.Column<int>(type: "integer", nullable: false),
                    rule_set_id = table.Column<Guid>(type: "uuid", nullable: true),
                    rule_set_version = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    risk_score = table.Column<decimal>(type: "numeric(9,2)", precision: 9, scale: 2, nullable: false),
                    risk_level = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    outcome = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    assessment_status = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    evaluated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    completed_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    underwriting_case_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_risk_assessments", x => x.id);
                    table.CheckConstraint("ck_risk_assessments_outcome", "outcome IN ('approved', 'approved_with_conditions', 'declined', 'more_information_required', 'referred')");
                    table.CheckConstraint("ck_risk_assessments_risk_level", "risk_level IN ('low', 'moderate', 'high', 'very_high')");
                    table.ForeignKey(
                        name: "fk_risk_assessments_underwriting_cases_underwriting_case_id",
                        column: x => x.underwriting_case_id,
                        principalSchema: "underwriting",
                        principalTable: "underwriting_cases",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "underwriting_case_histories",
                schema: "underwriting",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    from_status = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    to_status = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    action = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    actor_id = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    occurred_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    underwriting_case_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_underwriting_case_histories", x => x.id);
                    table.CheckConstraint("ck_underwriting_case_histories_to_status", "to_status IN ('draft', 'submitted', 'assessing', 'pending_information', 'referred', 'completed', 'cancelled')");
                    table.ForeignKey(
                        name: "fk_underwriting_case_histories_underwriting_cases_underwriting",
                        column: x => x.underwriting_case_id,
                        principalSchema: "underwriting",
                        principalTable: "underwriting_cases",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "underwriting_decisions",
                schema: "underwriting",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    assessment_id = table.Column<Guid>(type: "uuid", nullable: true),
                    decision_type = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    decision_source = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    decided_by = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    reason_codes = table.Column<string>(type: "jsonb", nullable: false),
                    requested_items = table.Column<string>(type: "jsonb", nullable: false),
                    note = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    decided_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    underwriting_case_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_underwriting_decisions", x => x.id);
                    table.CheckConstraint("ck_underwriting_decisions_decision_source", "decision_source IN ('automated', 'manual')");
                    table.CheckConstraint("ck_underwriting_decisions_decision_type", "decision_type IN ('approved', 'approved_with_conditions', 'declined', 'more_information_required', 'referred')");
                    table.ForeignKey(
                        name: "fk_underwriting_decisions_underwriting_cases_underwriting_case",
                        column: x => x.underwriting_case_id,
                        principalSchema: "underwriting",
                        principalTable: "underwriting_cases",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "underwriting_referrals",
                schema: "underwriting",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    assessment_id = table.Column<Guid>(type: "uuid", nullable: true),
                    referral_reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    reason_codes = table.Column<string>(type: "jsonb", nullable: false),
                    assigned_underwriter_id = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    assigned_by = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    review_status = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    referred_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    assigned_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    completed_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    underwriting_case_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_underwriting_referrals", x => x.id);
                    table.CheckConstraint("ck_underwriting_referrals_review_status", "review_status IN ('pending_assignment', 'assigned', 'completed', 'withdrawn')");
                    table.ForeignKey(
                        name: "fk_underwriting_referrals_underwriting_cases_underwriting_case",
                        column: x => x.underwriting_case_id,
                        principalSchema: "underwriting",
                        principalTable: "underwriting_cases",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "underwriting_rules",
                schema: "underwriting",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    description = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    rule_type = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    priority = table.Column<int>(type: "integer", nullable: false),
                    rule_definition = table.Column<string>(type: "jsonb", nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    rule_set_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_underwriting_rules", x => x.id);
                    table.ForeignKey(
                        name: "fk_underwriting_rules_underwriting_rule_sets_rule_set_id",
                        column: x => x.rule_set_id,
                        principalSchema: "underwriting",
                        principalTable: "underwriting_rule_sets",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "assessment_rule_results",
                schema: "underwriting",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    rule_id = table.Column<Guid>(type: "uuid", nullable: true),
                    rule_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    rule_type = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    rule_version = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    result = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    result_code = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    score = table.Column<int>(type: "integer", nullable: false),
                    details = table.Column<string>(type: "jsonb", nullable: false),
                    evaluated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    assessment_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_assessment_rule_results", x => x.id);
                    table.CheckConstraint("ck_assessment_rule_results_result", "result IN ('pass', 'not_applicable', 'condition', 'refer', 'more_information', 'decline')");
                    table.ForeignKey(
                        name: "fk_assessment_rule_results_risk_assessments_assessment_id",
                        column: x => x.assessment_id,
                        principalSchema: "underwriting",
                        principalTable: "risk_assessments",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "underwriting_conditions",
                schema: "underwriting",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    condition_type = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    code = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    description = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    metadata = table.Column<string>(type: "jsonb", nullable: false),
                    decision_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_underwriting_conditions", x => x.id);
                    table.CheckConstraint("ck_underwriting_conditions_condition_type", "condition_type IN ('exclusion', 'premium_loading', 'reduced_coverage', 'additional_documentation')");
                    table.ForeignKey(
                        name: "fk_underwriting_conditions_underwriting_decisions_decision_id",
                        column: x => x.decision_id,
                        principalSchema: "underwriting",
                        principalTable: "underwriting_decisions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_assessment_rule_results_assessment_id",
                schema: "underwriting",
                table: "assessment_rule_results",
                column: "assessment_id");

            migrationBuilder.CreateIndex(
                name: "ux_case_snapshots_case_id_version",
                schema: "underwriting",
                table: "case_snapshots",
                columns: new[] { "underwriting_case_id", "version" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_outbox_messages_unprocessed",
                schema: "underwriting",
                table: "outbox_messages",
                columns: new[] { "occurred_at", "id" },
                filter: "processed_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "ux_risk_assessments_case_id_assessment_number",
                schema: "underwriting",
                table: "risk_assessments",
                columns: new[] { "underwriting_case_id", "assessment_number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_underwriting_case_histories_underwriting_case_id",
                schema: "underwriting",
                table: "underwriting_case_histories",
                column: "underwriting_case_id");

            migrationBuilder.CreateIndex(
                name: "ix_underwriting_cases_tenant_id_application_id",
                schema: "underwriting",
                table: "underwriting_cases",
                columns: new[] { "tenant_id", "application_id" });

            migrationBuilder.CreateIndex(
                name: "ix_underwriting_cases_tenant_id_customer_id",
                schema: "underwriting",
                table: "underwriting_cases",
                columns: new[] { "tenant_id", "customer_id" });

            migrationBuilder.CreateIndex(
                name: "ix_underwriting_cases_tenant_id_status",
                schema: "underwriting",
                table: "underwriting_cases",
                columns: new[] { "tenant_id", "status" });

            migrationBuilder.CreateIndex(
                name: "ux_underwriting_cases_tenant_id_idempotency_key",
                schema: "underwriting",
                table: "underwriting_cases",
                columns: new[] { "tenant_id", "idempotency_key" },
                unique: true,
                filter: "idempotency_key IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ux_underwriting_cases_tenant_id_quotation_id_attempt_number",
                schema: "underwriting",
                table: "underwriting_cases",
                columns: new[] { "tenant_id", "quotation_id", "attempt_number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_underwriting_cases_tenant_id_quotation_id_open",
                schema: "underwriting",
                table: "underwriting_cases",
                columns: new[] { "tenant_id", "quotation_id" },
                unique: true,
                filter: "status IN ('draft', 'submitted', 'assessing', 'pending_information', 'referred')");

            migrationBuilder.CreateIndex(
                name: "ix_underwriting_conditions_decision_id",
                schema: "underwriting",
                table: "underwriting_conditions",
                column: "decision_id");

            migrationBuilder.CreateIndex(
                name: "ix_underwriting_decisions_underwriting_case_id",
                schema: "underwriting",
                table: "underwriting_decisions",
                column: "underwriting_case_id");

            migrationBuilder.CreateIndex(
                name: "ix_underwriting_referrals_underwriter_status",
                schema: "underwriting",
                table: "underwriting_referrals",
                columns: new[] { "assigned_underwriter_id", "review_status" });

            migrationBuilder.CreateIndex(
                name: "ix_underwriting_referrals_underwriting_case_id",
                schema: "underwriting",
                table: "underwriting_referrals",
                column: "underwriting_case_id");

            migrationBuilder.CreateIndex(
                name: "ix_underwriting_rule_sets_tenant_product_status",
                schema: "underwriting",
                table: "underwriting_rule_sets",
                columns: new[] { "tenant_id", "product_id", "status" });

            migrationBuilder.CreateIndex(
                name: "ux_underwriting_rule_sets_tenant_id_product_id_version_number",
                schema: "underwriting",
                table: "underwriting_rule_sets",
                columns: new[] { "tenant_id", "product_id", "version_number" },
                unique: true)
                .Annotation("Npgsql:NullsDistinct", false);

            migrationBuilder.CreateIndex(
                name: "ux_underwriting_rules_rule_set_id_code",
                schema: "underwriting",
                table: "underwriting_rules",
                columns: new[] { "rule_set_id", "code" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "assessment_rule_results",
                schema: "underwriting");

            migrationBuilder.DropTable(
                name: "case_snapshots",
                schema: "underwriting");

            migrationBuilder.DropTable(
                name: "inbox_messages",
                schema: "underwriting");

            migrationBuilder.DropTable(
                name: "outbox_messages",
                schema: "underwriting");

            migrationBuilder.DropTable(
                name: "underwriting_case_histories",
                schema: "underwriting");

            migrationBuilder.DropTable(
                name: "underwriting_conditions",
                schema: "underwriting");

            migrationBuilder.DropTable(
                name: "underwriting_referrals",
                schema: "underwriting");

            migrationBuilder.DropTable(
                name: "underwriting_rules",
                schema: "underwriting");

            migrationBuilder.DropTable(
                name: "risk_assessments",
                schema: "underwriting");

            migrationBuilder.DropTable(
                name: "underwriting_decisions",
                schema: "underwriting");

            migrationBuilder.DropTable(
                name: "underwriting_rule_sets",
                schema: "underwriting");

            migrationBuilder.DropTable(
                name: "underwriting_cases",
                schema: "underwriting");
        }
    }
}
