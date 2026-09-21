package analytics

import (
	"context"
	"encore.dev/beta/errs"
	"fmt"
	"strings"
	"testing"
	"time"
)

func TestManualGameStatus(t *testing.T) {
	ctx := context.Background()
	old := secrets.AdminSessionKey
	secrets.AdminSessionKey = strings.Repeat("g", 64)
	t.Cleanup(func() { secrets.AdminSessionKey = old })
	prefix := fmt.Sprintf("game-status-%d", time.Now().UnixNano())
	var player, session string
	if err := db.QueryRow(ctx, `INSERT INTO player(auth_uid) VALUES($1) RETURNING p_id`, prefix).Scan(&player); err != nil {
		t.Fatal(err)
	}
	t.Cleanup(func() {
		db.Exec(ctx, `DELETE FROM player WHERE p_id=$1`, player)
		db.Exec(ctx, `DELETE FROM admin_game_status WHERE game_cd='TST'`)
		db.Exec(ctx, `DELETE FROM admin_audit_log WHERE actor_email LIKE $1`, prefix+"%")
		db.Exec(ctx, `DELETE FROM admin_user WHERE email_norm LIKE $1`, prefix+"%")
	})
	if err := db.QueryRow(ctx, `INSERT INTO game_session(p_id,game_cd,done_dt,dur_ms) VALUES($1,'TST',CURRENT_DATE,1000) RETURNING s_id`, player).Scan(&session); err != nil {
		t.Fatal(err)
	}
	if _, err := db.Exec(ctx, `INSERT INTO metric(s_id,dmn_cd,metric_cd,m_val,valid_yn) VALUES($1,'VWM','TPI',10,FALSE)`, session); err != nil {
		t.Fatal(err)
	}
	var adminCookie string
	for _, role := range []string{"admin", "operator", "viewer"} {
		email := prefix + "-" + role + "@example.com"
		if _, err := db.Exec(ctx, `INSERT INTO admin_user(google_email,email_norm,role_cd) VALUES($1,$1,$2)`, email, role); err != nil {
			t.Fatal(err)
		}
		token, err := issueAdminSession(adminSession{Email: email, Subject: email, ExpiresAt: time.Now().Add(time.Hour).Unix()})
		if err != nil {
			t.Fatal(err)
		}
		cookie := adminSessionCookieName + "=" + token
		if role == "admin" {
			adminCookie = cookie
		}
		if role == "viewer" {
			if _, err = SetGameStatus(ctx, &SetGameStatusRequest{Cookie: cookie, GameCode: "TST", Status: "上線"}); errs.Code(err) != errs.PermissionDenied {
				t.Fatalf("viewer write: %v", err)
			}
			continue
		}
		for _, status := range []string{"上線", "需調整"} {
			if _, err = SetGameStatus(ctx, &SetGameStatusRequest{Cookie: cookie, GameCode: "TST", Status: status}); err != nil {
				t.Fatal(err)
			}
			games, err := loadGameStatuses(ctx)
			if err != nil {
				t.Fatal(err)
			}
			found := false
			for _, game := range games {
				if game.ID == "TST" {
					found = true
					if game.Status != status || game.CompletionRate != 0 {
						t.Fatalf("manual status overridden: %+v", game)
					}
				}
			}
			if !found {
				t.Fatal("missing game")
			}
		}
	}
	for _, status := range []string{"", "待優化", "invalid"} {
		if _, err := SetGameStatus(ctx, &SetGameStatusRequest{Cookie: adminCookie, GameCode: "TST", Status: status}); errs.Code(err) != errs.InvalidArgument {
			t.Fatalf("invalid status: %v", err)
		}
	}
	if _, err := SetGameStatus(ctx, &SetGameStatusRequest{Cookie: adminCookie, GameCode: "ZZZ", Status: "上線"}); errs.Code(err) != errs.NotFound {
		t.Fatalf("unknown game: %v", err)
	}
	if _, err := SetGameStatus(ctx, &SetGameStatusRequest{GameCode: "TST", Status: "上線"}); errs.Code(err) != errs.Unauthenticated {
		t.Fatalf("unauthenticated write: %v", err)
	}
	var count int
	if err := db.QueryRow(ctx, `SELECT COUNT(*) FROM admin_audit_log WHERE actor_email LIKE $1 AND action_cd='game.status_updated'`, prefix+"%").Scan(&count); err != nil || count != 4 {
		t.Fatalf("audit count %d: %v", count, err)
	}
}
