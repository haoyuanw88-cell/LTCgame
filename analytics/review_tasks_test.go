package analytics

import (
	"context"
	"encore.dev/beta/errs"
	"fmt"
	"strings"
	"testing"
	"time"
)

func TestReviewTaskWorkflow(t *testing.T) {
	ctx := context.Background()
	old := secrets.AdminSessionKey
	secrets.AdminSessionKey = strings.Repeat("r", 64)
	t.Cleanup(func() { secrets.AdminSessionKey = old })
	prefix := fmt.Sprintf("review-task-%d", time.Now().UnixNano())
	var player, session string
	if err := db.QueryRow(ctx, `INSERT INTO player(auth_uid) VALUES($1) RETURNING p_id`, prefix).Scan(&player); err != nil {
		t.Fatal(err)
	}
	t.Cleanup(func() {
		db.Exec(ctx, `DELETE FROM player WHERE p_id=$1`, player)
		db.Exec(ctx, `DELETE FROM admin_user WHERE email_norm LIKE $1`, prefix+"%")
		db.Exec(ctx, `DELETE FROM admin_audit_log WHERE actor_email LIKE $1`, prefix+"%")
	})
	if err := db.QueryRow(ctx, `INSERT INTO game_session(p_id,game_cd,done_dt,dur_ms) VALUES($1,'TST',CURRENT_DATE,1000) RETURNING s_id`, player).Scan(&session); err != nil {
		t.Fatal(err)
	}
	if _, err := db.Exec(ctx, `INSERT INTO metric(s_id,dmn_cd,metric_cd,m_val,valid_yn,evidence_source) VALUES($1,'VWM','TPI',40,TRUE,'verified')`, session); err != nil {
		t.Fatal(err)
	}
	find := func() *DashboardTask {
		t.Helper()
		tasks, err := loadDashboardTasks(ctx)
		if err != nil {
			t.Fatal(err)
		}
		for _, task := range tasks {
			if task.SessionID == session {
				return &task
			}
		}
		return nil
	}
	task := find()
	if task == nil || task.Owner != "未指派" || task.Due == "今天" || task.PlayerID != player || task.Score != 40 {
		t.Fatalf("initial task: %+v", task)
	}
	for _, role := range []string{"viewer", "operator", "admin"} {
		email := prefix + "-" + role + "@example.com"
		if _, err := db.Exec(ctx, `INSERT INTO admin_user(google_email,email_norm,role_cd) VALUES($1,$1,$2)`, email, role); err != nil {
			t.Fatal(err)
		}
		token, err := issueAdminSession(adminSession{Email: email, Subject: email, ExpiresAt: time.Now().Add(time.Hour).Unix()})
		if err != nil {
			t.Fatal(err)
		}
		req := &ReviewTaskRequest{Cookie: adminSessionCookieName + "=" + token, SessionID: session, Notes: "確認後追蹤"}
		_, err = SaveReviewTask(ctx, req)
		if role == "viewer" {
			if errs.Code(err) != errs.PermissionDenied {
				t.Fatalf("viewer: %v", err)
			}
			continue
		}
		if err != nil {
			t.Fatal(err)
		}
		task = find()
		if task == nil || task.Owner != email || task.Notes != req.Notes {
			t.Fatalf("assignment not saved: %+v", task)
		}
		before, err := loadDashboardOverview(ctx)
		if err != nil {
			t.Fatal(err)
		}
		req.Resolved = true
		if _, err = SaveReviewTask(ctx, req); err != nil {
			t.Fatal(err)
		}
		if find() != nil {
			t.Fatal("resolved task still pending")
		}
		after, err := loadDashboardOverview(ctx)
		if err != nil {
			t.Fatal(err)
		}
		if after.ActiveAlerts != before.ActiveAlerts-1 || after.ResolvedAlerts != before.ResolvedAlerts+1 {
			t.Fatalf("counts did not transfer: before %d/%d after %d/%d", before.ActiveAlerts, before.ResolvedAlerts, after.ActiveAlerts, after.ResolvedAlerts)
		}
		found := false
		for _, item := range after.ResolvedTasks {
			if item.SessionID == session {
				found = true
				if item.Notes != req.Notes || item.Owner != email || item.ProcessedAt == "" || item.Status != "已處理" {
					t.Fatalf("resolved detail: %+v", item)
				}
			}
		}
		if !found {
			t.Fatal("resolved record missing from archive")
		}
		otherScope := context.WithValue(ctx, institutionScopeKey{}, int64(999999999))
		scoped, err := loadDashboardOverview(otherScope)
		if err != nil {
			t.Fatal(err)
		}
		if scoped.ResolvedAlerts != 0 || len(scoped.ResolvedTasks) != 0 {
			t.Fatal("resolved history leaked across institution scope")
		}

	}
	var count int
	if err := db.QueryRow(ctx, `SELECT COUNT(*) FROM admin_audit_log WHERE action_cd='review.updated' AND target_email=$1`, session).Scan(&count); err != nil || count != 4 {
		t.Fatalf("audit: %d %v", count, err)
	}
}
