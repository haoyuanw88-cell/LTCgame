CREATE TABLE level_progress (
    p_id CHAR(7) NOT NULL REFERENCES player(p_id) ON DELETE CASCADE,
    catalog VARCHAR(32) NOT NULL,
    level_id VARCHAR(128) NOT NULL,
    PRIMARY KEY (p_id, catalog, level_id)
);
