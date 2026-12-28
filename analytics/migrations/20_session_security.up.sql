CREATE TABLE player_access_session (
    token_hash TEXT PRIMARY KEY,
    player_id CHAR(7) NOT NULL REFERENCES player(p_id) ON DELETE CASCADE,
    expires_at TIMESTAMPTZ NOT NULL
);
CREATE INDEX player_access_session_player_idx ON player_access_session(player_id, expires_at);
CREATE INDEX player_access_session_expiry_idx ON player_access_session(expires_at);

CREATE TABLE admin_revoked_session (
    token_hash TEXT PRIMARY KEY,
    expires_at TIMESTAMPTZ NOT NULL
);
CREATE INDEX admin_revoked_session_expiry_idx ON admin_revoked_session(expires_at);

CREATE TABLE google_used_credential (
    token_hash TEXT PRIMARY KEY,
    expires_at TIMESTAMPTZ NOT NULL
);
CREATE INDEX google_used_credential_expiry_idx ON google_used_credential(expires_at);

ALTER TABLE metric ADD COLUMN evidence_source TEXT NOT NULL DEFAULT 'client_reported';
ALTER TABLE metric ADD CONSTRAINT metric_evidence_source_check
    CHECK (evidence_source IN ('client_reported', 'verified'));
