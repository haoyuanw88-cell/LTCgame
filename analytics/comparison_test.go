package analytics

import (
	"context"
	"encore.dev/beta/errs"
	"fmt"
	"strconv"
	"strings"
	"testing"
	"time"
)

func TestComparisonPeriod(t *testing.T) {
	now := time.Date(2026, 3, 1, 17, 0, 0, 0, time.UTC) // March 2 in Taiwan.
	for _, tt := range []struct {
		p                              CognitiveComparisonParams
		start, end, prevStart, prevEnd string
		days                           int
	}{
		{CognitiveComparisonParams{RangeDays: 7}, "2026-02-24", "2026-03-02", "2026-02-17", "2026-02-23", 7},
		{CognitiveComparisonParams{StartDate: "2024-02-28", EndDate: "2024-03-01"}, "2024-02-28", "2024-03-01", "2024-02-25", "2024-02-27", 3},
		{CognitiveComparisonParams{StartDate: "2025-01-01", EndDate: "2025-01-01"}, "2025-01-01", "2025-01-01", "2024-12-31", "2024-12-31", 1},
	} {
		got, err := comparisonPeriod(&tt.p, now)
		if err != nil {
			t.Fatal(err)
		}
		if got.StartDate != tt.start || got.EndDate != tt.end || got.PreviousStartDate != tt.prevStart || got.PreviousEndDate != tt.prevEnd || got.Days != tt.days {
			t.Fatalf("unexpected period %+v", got)
		}
	}
	for _, p := range []CognitiveComparisonParams{{RangeDays: 3}, {StartDate: "bad", EndDate: "2026-03-01"}, {StartDate: "2026-02-30", EndDate: "2026-03-01"}, {StartDate: "2026-03-02", EndDate: "2026-03-01"}, {StartDate: "2026-03-01"}, {StartDate: "2026-03-01", EndDate: "2026-03-03"}, {StartDate: "2020-01-01", EndDate: "2026-03-01"}, {RangeDays: 7, StartDate: "2026-03-01", EndDate: "2026-03-02"}} {
		if _, err := comparisonPeriod(&p, now); errs.Code(err) != errs.InvalidArgument {
			t.Fatalf("invalid dates accepted: %+v %v", p, err)
		}
	}
}

func TestCognitiveComparisonBoundariesAndScope(t *testing.T) {
	ctx := context.Background()
	old := secrets.AdminSessionKey
	secrets.AdminSessionKey = strings.Repeat("c", 64)
	t.Cleanup(func() { secrets.AdminSessionKey = old })
	token, err := issueAdminSession(adminSession{Email: "lizhangyi01@gmail.com", Subject: "comparison-test", ExpiresAt: time.Now().Add(time.Hour).Unix()})
	if err != nil {
		t.Fatal(err)
	}
	code := fmt.Sprintf("COMPARE-%d", time.Now().UnixNano())
	var institution int64
	if err = db.QueryRow(ctx, `INSERT INTO institution(code,name) VALUES($1,'Comparison test') RETURNING institution_id`, code).Scan(&institution); err != nil {
		t.Fatal(err)
	}
	t.Cleanup(func() { db.Exec(ctx, `DELETE FROM institution WHERE institution_id=$1`, institution) })
	var player, other string
	if err = db.QueryRow(ctx, `INSERT INTO player(auth_uid,institution_id) VALUES($1,$2) RETURNING p_id`, code, institution).Scan(&player); err != nil {
		t.Fatal(err)
	}
	if err = db.QueryRow(ctx, `INSERT INTO player(auth_uid) VALUES($1) RETURNING p_id`, code+"-other").Scan(&other); err != nil {
		t.Fatal(err)
	}
	t.Cleanup(func() { db.Exec(ctx, `DELETE FROM player WHERE p_id=$1 OR p_id=$2`, player, other) })
	for _, sample := range []struct {
		date   string
		score  int
		player string
	}{
		{"2026-03-29", 100, player}, {"2026-03-30", 40, player}, {"2026-03-31", 60, player}, {"2026-04-01", 70, player}, {"2026-04-02", 90, player}, {"2026-04-03", 10, player}, {"2026-04-01", 1, other},
	} {
		var session string
		if err = db.QueryRow(ctx, `INSERT INTO game_session(p_id,game_cd,done_dt,dur_ms) VALUES($1,'SUP',$2::date,1000) RETURNING s_id`, sample.player, sample.date).Scan(&session); err != nil {
			t.Fatal(err)
		}
		if _, err = db.Exec(ctx, `INSERT INTO metric(s_id,dmn_cd,metric_cd,m_val,valid_yn,evidence_source) VALUES($1,'VWM','TPI',$2,TRUE,'verified')`, session, sample.score); err != nil {
			t.Fatal(err)
		}
	}
	p := &CognitiveComparisonParams{Cookie: adminSessionCookieName + "=" + token, InstitutionID: strconv.FormatInt(institution, 10), StartDate: "2026-04-01", EndDate: "2026-04-02"}
	got, err := GetCognitiveComparison(ctx, p)
	if err != nil {
		t.Fatal(err)
	}
	if len(got.CurrentDomains) != 1 || len(got.PreviousDomains) != 1 || got.CurrentDomains[0].AverageScore != 80 || got.PreviousDomains[0].AverageScore != 50 || got.CurrentDomains[0].RecordCount != 2 || got.PreviousDomains[0].RecordCount != 2 {
		t.Fatalf("incorrect boundaries or institution scope: %+v", got)
	}
	p.PlayerID = player
	got, err = GetCognitiveComparison(ctx, p)
	if err != nil {
		t.Fatal(err)
	}
	if got.CurrentPlayer.AverageScore != 80 || got.PreviousPlayer.AverageScore != 50 || got.CurrentPlayer.SessionCount != 2 || got.PreviousPlayer.SessionCount != 2 || len(got.CurrentPlayer.RecentSessions) != 2 {
		t.Fatalf("player comparison: %+v", got)
	}
	p.PlayerID = other
	if _, err = GetCognitiveComparison(ctx, p); errs.Code(err) != errs.NotFound {
		t.Fatalf("other institution visible: %v", err)
	}
	p.PlayerID = player
	p.StartDate = "2026-05-01"
	p.EndDate = "2026-05-02"
	got, err = GetCognitiveComparison(ctx, p)
	if err != nil {
		t.Fatal(err)
	}
	if len(got.CurrentDomains) != 0 || len(got.PreviousDomains) != 0 || got.CurrentPlayer.SessionCount != 0 || len(got.CurrentPlayer.RecentSessions) != 0 {
		t.Fatalf("empty periods leak records: %+v", got)
	}
	p.StartDate = "2026-03-30"
	p.EndDate = "2026-03-30"
	p.InstitutionID = ""
	got, err = GetCognitiveComparison(ctx, p)
	if err != nil || got.CurrentPlayer.SessionCount != 1 {
		t.Fatalf("date-only scope: %+v %v", got, err)
	}
	p.AllHistory = true
	p.StartDate = ""
	p.EndDate = ""
	p.InstitutionID = strconv.FormatInt(institution, 10)
	got, err = GetCognitiveComparison(ctx, p)
	if err != nil {
		t.Fatal(err)
	}
	if !got.Period.AllHistory || got.CurrentPlayer.SessionCount != 6 || got.CurrentDomains[0].RecordCount != 6 || got.PreviousPlayer != nil || len(got.PreviousDomains) != 0 {
		t.Fatalf("all-history player: %+v", got)
	}
	p.PlayerID = ""
	got, err = GetCognitiveComparison(ctx, p)
	if err != nil || got.CurrentDomains[0].RecordCount != 6 {
		t.Fatalf("all-history institution: %+v %v", got, err)
	}
	p.StartDate = "2026-01-01"
	if _, err = GetCognitiveComparison(ctx, p); errs.Code(err) != errs.InvalidArgument {
		t.Fatalf("mixed all/date scope: %v", err)
	}
	if _, err = GetCognitiveComparison(ctx, &CognitiveComparisonParams{}); errs.Code(err) != errs.Unauthenticated {
		t.Fatalf("unauthenticated: %v", err)
	}
}
