CREATE TABLE admin_user (
    admin_user_id BIGSERIAL PRIMARY KEY,
    google_email VARCHAR(254) NOT NULL,
    email_norm VARCHAR(254) NOT NULL UNIQUE,
    display_name VARCHAR(60) NOT NULL DEFAULT '',
    role_cd VARCHAR(16) NOT NULL DEFAULT 'operator',
    is_active BOOLEAN NOT NULL DEFAULT TRUE,
    created_ts TIMESTAMPTZ(0) NOT NULL DEFAULT NOW(),
    updated_ts TIMESTAMPTZ(0) NOT NULL DEFAULT NOW(),
    CONSTRAINT admin_user_role_check CHECK (role_cd IN ('viewer', 'operator', 'admin')),
    CONSTRAINT admin_user_email_format_check CHECK (POSITION('@' IN email_norm) > 1)
);

CREATE INDEX admin_user_active_updated_idx
    ON admin_user (is_active DESC, updated_ts DESC);

CREATE TABLE admin_audit_log (
    admin_audit_log_id BIGSERIAL PRIMARY KEY,
    action_cd VARCHAR(40) NOT NULL,
    actor_email VARCHAR(254),
    target_email VARCHAR(254) NOT NULL,
    detail JSONB NOT NULL DEFAULT '{}'::jsonb,
    created_ts TIMESTAMPTZ(0) NOT NULL DEFAULT NOW()
);

CREATE INDEX admin_audit_log_created_idx
    ON admin_audit_log (created_ts DESC, admin_audit_log_id DESC);
