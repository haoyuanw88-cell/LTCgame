package analytics

import (
	"context"
	"fmt"
	"math"
	"testing"
	"time"
)

func TestRecentGameStatus(t *testing.T) {
	ctx := context.Background()
	var player string
	if err := db.QueryRow(ctx, `INSERT INTO player(auth_uid) VALUES($1) RETURNING p_id`, fmt.Sprintf("recent-status-%d", time.Now().UnixNano())).Scan(&player); err != nil {
		t.Fatal(err)
	}
	t.Cleanup(func() {
		db.Exec(ctx, `DELETE FROM player WHERE p_id=$1`, player)
		db.Exec(ctx, `DELETE FROM admin_game_status WHERE game_cd='T01'`)
	})
	for _, sample := range []struct {
		code  string
		days  int
		score float64
	}{{"T01", 0, 60}, {"T01", 30, 0}, {"T02", 29, 59.99}, {"T03", 30, 100}, {"T04", 0, 40}, {"T04", 1, 80}, {"T04", -1, 0}} {
		var session string
		if err := db.QueryRow(ctx, `INSERT INTO game_session(p_id,game_cd,done_dt,dur_ms) VALUES($1,$2,(CURRENT_TIMESTAMP AT TIME ZONE 'Asia/Taipei')::date-$3::int,1000) RETURNING s_id`, player, sample.code, sample.days).Scan(&session); err != nil {
			t.Fatal(err)
		}
		if _, err := db.Exec(ctx, `INSERT INTO metric(s_id,dmn_cd,metric_cd,m_val,valid_yn,evidence_source) VALUES($1,'VWM','TPI',$2,FALSE,'verified')`, session, sample.score); err != nil {
			t.Fatal(err)
		}
	}
	if _, err := db.Exec(ctx, `INSERT INTO admin_game_status(game_cd,status) VALUES('T01','需調整')`); err != nil {
		t.Fatal(err)
	}
	// Thirty-one distinct played dates span sixty days. The oldest date is excluded,
	// while a second session on the newest date remains part of the weighted average.
	for i := 0; i < 32; i++ {
		days, score := i*2, 60
		if i == 30 {
			score = 0
		}
		if i == 31 {
			days = 0
			score = 0
		}
		var session string
		if err := db.QueryRow(ctx, `INSERT INTO game_session(p_id,game_cd,done_dt,dur_ms) VALUES($1,'T05',(CURRENT_TIMESTAMP AT TIME ZONE 'Asia/Taipei')::date-$2::int,1000) RETURNING s_id`, player, days).Scan(&session); err != nil {
			t.Fatal(err)
		}
		if _, err := db.Exec(ctx, `INSERT INTO metric(s_id,dmn_cd,metric_cd,m_val,valid_yn,evidence_source) VALUES($1,'VWM','TPI',$2,TRUE,'verified')`, session, score); err != nil {
			t.Fatal(err)
		}
	}
	if _, err := db.Exec(ctx, `INSERT INTO game_session(p_id,game_cd,done_dt,dur_ms) VALUES($1,'T06',CURRENT_DATE,1000)`, player); err != nil {
		t.Fatal(err)
	}
	games, err := loadGameStatuses(ctx)
	if err != nil {
		t.Fatal(err)
	}
	expected := map[string]string{"T01": "需調整", "T02": "需調整", "T03": "正常", "T04": "正常", "T05": "需調整", "T06": "資料不足"}
	averages := map[string]float64{"T01": 30, "T02": 59.99, "T03": 100, "T04": 60, "T05": 1800.0 / 31}
	for _, game := range games {
		want, ok := expected[game.ID]
		if !ok {
			continue
		}
		if game.Status != want {
			t.Fatalf("%s status %s want %s", game.ID, game.Status, want)
		}
		if wantAverage, ok := averages[game.ID]; ok {
			if game.RecentAverage == nil || math.Abs(*game.RecentAverage-wantAverage) > 0.001 {
				t.Fatalf("%s average %v want %v", game.ID, game.RecentAverage, wantAverage)
			}
		} else if game.RecentAverage != nil {
			t.Fatalf("missing metrics must not become zero: %+v", game)
		}

		delete(expected, game.ID)
	}
	if len(expected) != 0 {
		t.Fatalf("missing games: %v", expected)
	}
	// Dates from another institution must not displace this player's older dates.
	var institution int64
	if err := db.QueryRow(ctx, `INSERT INTO institution(code,name) VALUES($1,'Played dates test') RETURNING institution_id`, fmt.Sprintf("dates-%d", time.Now().UnixNano())).Scan(&institution); err != nil {
		t.Fatal(err)
	}
	t.Cleanup(func() {
		db.Exec(ctx, `UPDATE player SET institution_id=NULL WHERE p_id=$1`, player)
		db.Exec(ctx, `DELETE FROM institution WHERE institution_id=$1`, institution)
	})
	if _, err := db.Exec(ctx, `UPDATE player SET institution_id=$2 WHERE p_id=$1`, player, institution); err != nil {
		t.Fatal(err)
	}
	var other string
	if err := db.QueryRow(ctx, `INSERT INTO player(auth_uid) VALUES($1) RETURNING p_id`, fmt.Sprintf("other-dates-%d", time.Now().UnixNano())).Scan(&other); err != nil {
		t.Fatal(err)
	}
	t.Cleanup(func() { db.Exec(ctx, `DELETE FROM player WHERE p_id=$1`, other) })
	if _, err := db.Exec(ctx, `WITH inserted AS (
	 INSERT INTO game_session(p_id,game_cd,done_dt,dur_ms)
	 SELECT $1,'T03',(CURRENT_TIMESTAMP AT TIME ZONE 'Asia/Taipei')::date-day,1000 FROM generate_series(0,29) day RETURNING s_id)
	 INSERT INTO metric(s_id,dmn_cd,metric_cd,m_val,valid_yn,evidence_source) SELECT s_id,'VWM','TPI',0,TRUE,'verified' FROM inserted`, other); err != nil {
		t.Fatal(err)
	}
	scoped, err := withInstitutionScope(ctx, fmt.Sprint(institution))
	if err != nil {
		t.Fatal(err)
	}
	games, err = loadGameStatuses(scoped)
	if err != nil {
		t.Fatal(err)
	}
	found := false
	for _, game := range games {
		if game.ID == "T03" {
			found = true
			if game.RecentAverage == nil || *game.RecentAverage != 100 || game.Status != "正常" {
				t.Fatalf("institution dates leaked: %+v", game)
			}
		}
	}
	if !found {
		t.Fatal("scoped game missing")
	}
}

func TestReviewRequiresLowGameScore(t *testing.T) {
	ctx := context.Background()
	var player string
	if err := db.QueryRow(ctx, `INSERT INTO player(auth_uid) VALUES($1) RETURNING p_id`, fmt.Sprintf("review-score-%d", time.Now().UnixNano())).Scan(&player); err != nil {
		t.Fatal(err)
	}
	t.Cleanup(func() { db.Exec(ctx, `DELETE FROM player WHERE p_id=$1`, player) })
	lowID := ""
	for _, sample := range []struct {
		score int
		valid bool
	}{{100, false}, {60, false}, {59, true}} {
		var session string
		if err := db.QueryRow(ctx, `INSERT INTO game_session(p_id,game_cd,done_dt,dur_ms) VALUES($1,'TST',CURRENT_DATE,1000) RETURNING s_id`, player).Scan(&session); err != nil {
			t.Fatal(err)
		}
		if _, err := db.Exec(ctx, `INSERT INTO metric(s_id,dmn_cd,metric_cd,m_val,valid_yn,evidence_source) VALUES($1,'VWM','TPI',$2,$3,'verified')`, session, sample.score, sample.valid); err != nil {
			t.Fatal(err)
		}
		if sample.score < 60 {
			lowID = "T-" + shortDashboardID(session)
		}
	}
	sessions, err := loadPlayerRecentSessions(ctx, player)
	if err != nil {
		t.Fatal(err)
	}
	if len(sessions) != 3 {
		t.Fatalf("sessions: %d", len(sessions))
	}
	for _, session := range sessions {
		want := "完成"
		if session.Score < 60 {
			want = "需複查"
		}
		if session.Status != want {
			t.Fatalf("score %d status %s", session.Score, session.Status)
		}
	}
	tasks, err := loadDashboardTasks(ctx)
	if err != nil {
		t.Fatal(err)
	}
	found := false
	for _, task := range tasks {
		if task.ID == lowID {
			found = true
			if task.Status != "需複查" {
				t.Fatalf("low score not flagged: %+v", task)
			}
		}
	}
	if !found {
		t.Fatal("low-score review task missing")
	}
}
