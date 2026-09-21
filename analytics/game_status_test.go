package analytics

import (
	"context"
	"fmt"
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
		if _, err := db.Exec(ctx, `INSERT INTO metric(s_id,dmn_cd,metric_cd,m_val,valid_yn) VALUES($1,'VWM','TPI',$2,FALSE)`, session, sample.score); err != nil {
			t.Fatal(err)
		}
	}
	if _, err := db.Exec(ctx, `INSERT INTO admin_game_status(game_cd,status) VALUES('T01','需調整')`); err != nil {
		t.Fatal(err)
	}
	games, err := loadGameStatuses(ctx)
	if err != nil {
		t.Fatal(err)
	}
	expected := map[string]string{"T01": "正常", "T02": "需調整", "T03": "資料不足", "T04": "正常"}
	for _, game := range games {
		want, ok := expected[game.ID]
		if !ok {
			continue
		}
		if game.Status != want {
			t.Fatalf("%s status %s want %s", game.ID, game.Status, want)
		}
		if game.ID == "T03" {
			if game.RecentAverage != nil {
				t.Fatal("old score included")
			}
		} else if game.RecentAverage == nil {
			t.Fatal("missing average")
		}
		delete(expected, game.ID)
	}
	if len(expected) != 0 {
		t.Fatalf("missing games: %v", expected)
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
		if _, err := db.Exec(ctx, `INSERT INTO metric(s_id,dmn_cd,metric_cd,m_val,valid_yn) VALUES($1,'VWM','TPI',$2,$3)`, session, sample.score, sample.valid); err != nil {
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
