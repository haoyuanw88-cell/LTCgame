package analytics

import (
	"context"
	"regexp"
	"time"
)

const legacyChallengeBestID = "00000000-0000-0000-0000-000000000000"

var challengeRunIDPattern = regexp.MustCompile(`^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$`)

type ChallengeResultParams struct {
	RunID      string `json:"runId"`
	Score      int32  `json:"score"`
	FinishedAt string `json:"finishedAt,omitempty"`
}

// SubmitChallengeResult stores a RUSH result or imports the player's old local best.
// The legacy best has no completion date because old clients only saved the score.
//
//encore:api auth method=POST path=/api/v1/challenge-results
func SubmitChallengeResult(ctx context.Context, p *ChallengeResultParams) error {
	playerID, err := currentPlayerID()
	if err != nil {
		return err
	}
	if p == nil || !challengeRunIDPattern.MatchString(p.RunID) || p.Score < 0 {
		return invalidArgument("invalid challenge result")
	}
	if p.RunID == legacyChallengeBestID {
		if p.FinishedAt != "" || p.Score == 0 {
			return invalidArgument("invalid legacy challenge best")
		}
		_, err = db.Exec(ctx, `
			INSERT INTO challenge_run (p_id, run_id, score) VALUES ($1, $2, $3)
			ON CONFLICT (p_id, run_id) DO UPDATE SET score = GREATEST(challenge_run.score, EXCLUDED.score)
		`, playerID, p.RunID, p.Score)
		return err
	}
	finishedAt, err := time.Parse(time.RFC3339Nano, p.FinishedAt)
	if err != nil || finishedAt.IsZero() {
		return invalidArgument("invalid challenge finish time")
	}
	_, err = db.Exec(ctx, `
		INSERT INTO challenge_run (p_id, run_id, score, done_dt)
		VALUES ($1, $2, $3, ($4::timestamptz AT TIME ZONE 'Asia/Taipei')::date)
		ON CONFLICT (p_id, run_id) DO NOTHING
	`, playerID, p.RunID, p.Score, finishedAt)
	return err
}
