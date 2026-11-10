-- Additive migration: existing clients and all twelve earlier migrations remain valid.
-- Historical timestamps/versions are unknown; do not fabricate evidence.
ALTER TABLE game_session
 ADD COLUMN start_ts TIMESTAMPTZ,
 ADD COLUMN end_ts TIMESTAMPTZ,
 ADD COLUMN state VARCHAR(4) NOT NULL DEFAULT 'DONE' CHECK (state IN ('RUN','DONE','QUIT')),
 ADD COLUMN task_ver VARCHAR(32) NOT NULL DEFAULT 'legacy',
 ADD COLUMN mode VARCHAR(8) NOT NULL DEFAULT 'legacy' CHECK (mode IN ('legacy','test','practice')),
 ADD CONSTRAINT session_time_order CHECK (end_ts IS NULL OR start_ts IS NULL OR end_ts > start_ts);

-- Keep physical trial_test for ON CONFLICT writers in existing deployments.
ALTER TABLE trial_test
 ADD COLUMN event_cd VARCHAR(8),
 ADD COLUMN result_cd VARCHAR(8),
 ADD COLUMN data JSONB NOT NULL DEFAULT '{}'::jsonb;
CREATE VIEW trial AS SELECT * FROM trial_test;
ALTER TABLE metric ADD COLUMN calc_ver VARCHAR(32) NOT NULL DEFAULT 'legacy';
ALTER TABLE item ADD COLUMN active BOOLEAN NOT NULL DEFAULT TRUE;
ALTER TABLE coin_tx ALTER COLUMN op_id TYPE VARCHAR(64) USING TRIM(op_id);
ALTER TABLE coin_tx DROP CONSTRAINT coin_tx_src_cd_check;
ALTER TABLE coin_tx ADD CONSTRAINT coin_tx_src_cd_check CHECK (src_cd IN ('GAM','DAY','BUY','ADJ','PET','TSK'));

CREATE TABLE pet (
 p_id CHAR(7) NOT NULL REFERENCES player(p_id) ON DELETE CASCADE,
 i_id BIGINT NOT NULL REFERENCES item(i_id),
 food INTEGER NOT NULL DEFAULT 0 CHECK (food >= 0),
 fed_ts TIMESTAMPTZ NOT NULL DEFAULT NOW(),
 PRIMARY KEY(p_id,i_id)
);
CREATE TABLE furniture (
 i_id BIGINT PRIMARY KEY REFERENCES item(i_id),
 w SMALLINT NOT NULL CHECK(w > 0),
 h SMALLINT NOT NULL CHECK(h > 0)
);
CREATE TABLE placement (
 id UUID PRIMARY KEY,
 p_id CHAR(7) NOT NULL REFERENCES player(p_id) ON DELETE CASCADE,
 i_id BIGINT NOT NULL REFERENCES furniture(i_id),
 x INTEGER NOT NULL CHECK(x >= 0),
 y INTEGER NOT NULL CHECK(y >= 0),
 rot SMALLINT NOT NULL DEFAULT 0 CHECK(rot BETWEEN 0 AND 3),
 ver INTEGER NOT NULL DEFAULT 1 CHECK(ver > 0),
 FOREIGN KEY(p_id,i_id) REFERENCES inventory(p_id,i_id)
);
CREATE INDEX placement_player ON placement(p_id,i_id);
COMMENT ON TABLE pet IS '每玩家每種類一隻；正式擁有權，不能直接信任本機解鎖';
COMMENT ON TABLE furniture IS '家具占用網格尺寸；例如沙發2x1';
COMMENT ON TABLE placement IS '玩家放置的單件家具；庫存qty為持有總數';
COMMENT ON VIEW trial IS '逐題資料新名稱；舊trial_test保持可寫相容';
COMMENT ON COLUMN game_session.start_ts IS '舊場次沒有精確開始時間時為NULL';
COMMENT ON COLUMN game_session.mode IS 'legacy表示舊客戶端未提供模式，不能假定為正式測驗';
