CREATE TABLE admin_game_status (
 game_cd TEXT PRIMARY KEY,
 status TEXT NOT NULL CHECK (status IN ('需調整','上線')),
 updated_by TEXT NOT NULL DEFAULT '',
 updated_ts TIMESTAMPTZ NOT NULL DEFAULT NOW()
);
-- Preserve the previous global assessment once; future status is manual.
INSERT INTO admin_game_status(game_cd,status)
SELECT s.game_cd, CASE WHEN COALESCE(BOOL_OR(m.valid_yn=FALSE OR m.m_val<60),FALSE)
 OR COALESCE(ROUND(100.0*COUNT(m.m_id) FILTER(WHERE m.valid_yn=TRUE)/NULLIF(COUNT(m.m_id),0)),0)<80
 THEN '需調整' ELSE '上線' END
FROM game_session s LEFT JOIN metric m ON m.s_id=s.s_id AND m.metric_cd='TPI'
GROUP BY s.game_cd;
