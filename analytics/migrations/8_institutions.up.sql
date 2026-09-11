CREATE TABLE institution (
    institution_id BIGSERIAL PRIMARY KEY,
    code VARCHAR(32) NOT NULL UNIQUE,
    name VARCHAR(120) NOT NULL,
    address VARCHAR(300) NOT NULL DEFAULT '',
    contact_name VARCHAR(80) NOT NULL DEFAULT '',
    notes VARCHAR(2000) NOT NULL DEFAULT '',
    is_active BOOLEAN NOT NULL DEFAULT TRUE,
    created_ts TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    updated_ts TIMESTAMPTZ NOT NULL DEFAULT NOW()
);
ALTER TABLE player ADD COLUMN institution_id BIGINT REFERENCES institution(institution_id);
ALTER TABLE admin_user ADD COLUMN institution_id BIGINT REFERENCES institution(institution_id);
CREATE INDEX player_institution_idx ON player(institution_id);
CREATE INDEX admin_user_institution_idx ON admin_user(institution_id);
