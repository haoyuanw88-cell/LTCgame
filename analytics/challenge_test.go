package analytics

import (
	"context"
	"fmt"
	"testing"
	"time"

	"encore.dev/beta/auth"
	"encore.dev/et"
)

func TestChallengeResultsAreSeparateFromAssessments(t *testing.T) {
	ctx := context.WithValue(context.Background(), institutionScopeKey{}, int64(-1))
	var playerID string
	if err := db.QueryRow(ctx, `INSERT INTO player (auth_uid) VALUES ($1) RETURNING p_id`,
		fmt.Sprintf("challenge-test-%d", time.Now().UnixNano())).Scan(&playerID); err != nil {
		t.Fatal(err)
	}
	t.Cleanup(func() { _, _ = db.Exec(ctx, `DELETE FROM player WHERE p_id = $1`, playerID) })
	et.OverrideAuthInfo(auth.UID(playerID), &AuthData{PlayerID: playerID})

	before, err := loadDashboardOverview(ctx)
	if err != nil {
		t.Fatal(err)
	}
	finishedAt := time.Now().UTC().Format(time.RFC3339Nano)
	const runID = "ad99a8ec-9e4d-44f4-9c47-a105207529ce"
	for _, result := range []ChallengeResultParams{
		{RunID: legacyChallengeBestID, Score: 900},
		{RunID: legacyChallengeBestID, Score: 100},
		{RunID: runID, Score: 0, FinishedAt: finishedAt},
		{RunID: runID, Score: 999, FinishedAt: finishedAt},
		{RunID: "bf37fabc-e3e6-4241-9272-cbf5856a091e", Score: 400, FinishedAt: "2026-01-01T04:00:00Z"},
	} {
		if err := SubmitChallengeResult(ctx, &result); err != nil {
			t.Fatal(err)
		}
	}

	summary, err := loadAdminPlayerSummary(ctx, playerID)
	if err != nil {
		t.Fatal(err)
	}
	if summary.ChallengeRuns != 2 || summary.ChallengeBest != 900 || summary.SessionCount != 0 || len(summary.RecentSessions) != 0 {
		t.Fatalf("unexpected player summary: %+v", summary)
	}
	after, err := loadDashboardOverview(ctx)
	if err != nil {
		t.Fatal(err)
	}
	if after.ChallengeRuns != before.ChallengeRuns+2 || after.TodayChallenges != before.TodayChallenges+1 ||
		after.CompletedSessions != before.CompletedSessions || len(after.RecentSessions) != len(before.RecentSessions) {
		t.Fatalf("unexpected overview after challenge uploads: %+v", after)
	}
}
