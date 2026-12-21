using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Santechture.Shared.Migrations
{
    /// <inheritdoc />
    public partial class AuditLogSchema : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                CREATE TABLE audit.audit_events (
                    id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
                    occurred_at timestamptz NOT NULL DEFAULT now(),
                    actor_user_id uuid NULL,
                    actor_role text NULL,
                    action text NOT NULL,
                    entity_type text NOT NULL,
                    entity_id text NOT NULL,
                    correlation_id uuid NOT NULL,
                    ip inet NULL,
                    user_agent text NULL,
                    before_state jsonb NULL,
                    after_state jsonb NULL,
                    prev_hash bytea NOT NULL,
                    event_hash bytea NOT NULL
                );

                CREATE INDEX ix_audit_events_occurred_at ON audit.audit_events (occurred_at DESC);
                CREATE INDEX ix_audit_events_actor_user_id ON audit.audit_events (actor_user_id);
                CREATE INDEX ix_audit_events_entity ON audit.audit_events (entity_type, entity_id);
                CREATE INDEX ix_audit_events_action ON audit.audit_events (action);

                CREATE TABLE audit.audit_checkpoints (
                    id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
                    upto_event_id bigint NOT NULL,
                    chain_hash bytea NOT NULL,
                    created_at timestamptz NOT NULL DEFAULT now()
                );

                CREATE OR REPLACE FUNCTION audit.append_event(payload jsonb)
                RETURNS bigint
                LANGUAGE plpgsql
                AS $$
                DECLARE
                    v_prev bytea;
                    v_actor uuid := NULLIF(payload->>'actorUserId', '')::uuid;
                    v_role text := NULLIF(payload->>'actorRole', '');
                    v_action text := payload->>'action';
                    v_entity_type text := payload->>'entityType';
                    v_entity_id text := payload->>'entityId';
                    v_correlation uuid := (payload->>'correlationId')::uuid;
                    v_ip inet := NULLIF(payload->>'ip', '')::inet;
                    v_agent text := NULLIF(payload->>'userAgent', '');
                    v_before jsonb := CASE WHEN payload->'before' IS NULL OR jsonb_typeof(payload->'before') = 'null' THEN NULL ELSE payload->'before' END;
                    v_after jsonb := CASE WHEN payload->'after' IS NULL OR jsonb_typeof(payload->'after') = 'null' THEN NULL ELSE payload->'after' END;
                    v_event jsonb;
                    v_hash bytea;
                    v_id bigint;
                BEGIN
                    PERFORM pg_advisory_xact_lock(hashtextextended('audit.chain', 0));
                    SELECT event_hash INTO v_prev FROM audit.audit_events ORDER BY id DESC LIMIT 1;
                    IF v_prev IS NULL THEN
                        v_prev := decode(repeat('00', 32), 'hex');
                    END IF;

                    v_event := jsonb_build_object(
                        'actorUserId', v_actor,
                        'actorRole', v_role,
                        'action', v_action,
                        'entityType', v_entity_type,
                        'entityId', v_entity_id,
                        'correlationId', v_correlation,
                        'ip', v_ip,
                        'userAgent', v_agent,
                        'before', v_before,
                        'after', v_after);
                    v_hash := sha256(v_prev || convert_to(jsonb_build_object('prev', encode(v_prev, 'hex'), 'event', v_event)::text, 'UTF8'));

                    INSERT INTO audit.audit_events (
                        actor_user_id, actor_role, action, entity_type, entity_id, correlation_id,
                        ip, user_agent, before_state, after_state, prev_hash, event_hash)
                    VALUES (
                        v_actor, v_role, v_action, v_entity_type, v_entity_id, v_correlation,
                        v_ip, v_agent, v_before, v_after, v_prev, v_hash)
                    RETURNING id INTO v_id;
                    RETURN v_id;
                END;
                $$;

                CREATE OR REPLACE FUNCTION audit.forbid_mutation()
                RETURNS trigger
                LANGUAGE plpgsql
                AS $$
                BEGIN
                    RAISE EXCEPTION 'audit.audit_events is append-only (% rejected)', TG_OP USING ERRCODE = '42501';
                END;
                $$;

                CREATE TRIGGER trg_audit_events_forbid_mutation
                BEFORE UPDATE OR DELETE ON audit.audit_events
                FOR EACH ROW EXECUTE FUNCTION audit.forbid_mutation();

                CREATE TRIGGER trg_audit_events_forbid_truncate
                BEFORE TRUNCATE ON audit.audit_events
                FOR EACH STATEMENT EXECUTE FUNCTION audit.forbid_mutation();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP TRIGGER IF EXISTS trg_audit_events_forbid_truncate ON audit.audit_events;
                DROP TRIGGER IF EXISTS trg_audit_events_forbid_mutation ON audit.audit_events;
                DROP FUNCTION IF EXISTS audit.forbid_mutation();
                DROP FUNCTION IF EXISTS audit.append_event(jsonb);
                DROP TABLE IF EXISTS audit.audit_checkpoints;
                DROP TABLE IF EXISTS audit.audit_events;
                """);
        }
    }
}
