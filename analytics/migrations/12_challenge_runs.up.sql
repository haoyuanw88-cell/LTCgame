CREATE TABLE challenge_run (
    p_id CHAR(7) NOT NULL REFERENCES player (p_id) ON DELETE CASCADE,
    run_id UUID NOT NULL,
    score INTEGER NOT NULL CHECK (score >= 0),
    done_dt DATE,
    PRIMARY KEY (p_id, run_id),
    CHECK ((done_dt IS NULL) = (run_id = '00000000-0000-0000-0000-000000000000'::uuid))
);
