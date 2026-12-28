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

func TestInstitutionWorkflow(t *testing.T) {
	ctx := context.Background()
	old := secrets.AdminSessionKey
	secrets.AdminSessionKey = strings.Repeat("t", 64)
	t.Cleanup(func() { secrets.AdminSessionKey = old })
	token, err := issueAdminSession(adminSession{Email: "lizhangyi01@gmail.com", Subject: "institution-test", ExpiresAt: time.Now().Add(time.Hour).Unix()})
	if err != nil {
		t.Fatal(err)
	}
	cookie := adminSessionCookieName + "=" + token
	code := fmt.Sprintf("TEST-%d", time.Now().UnixNano())
	p := &SaveInstitutionRequest{Cookie: cookie, Code: code, Name: "測試機構", Address: "測試地址", ContactName: "聯絡人", Notes: "備註", Active: true}
	saved, err := SaveInstitution(ctx, p)
	if err != nil {
		t.Fatal(err)
	}
	t.Cleanup(func() {
		db.Exec(ctx, `DELETE FROM institution WHERE institution_id=$1`, saved.ID)
		db.Exec(ctx, `DELETE FROM admin_audit_log WHERE target_email=$1`, code)
	})
	if _, err = SaveInstitution(ctx, p); errs.Code(err) != errs.AlreadyExists {
		t.Fatalf("duplicate code: %v", err)
	}
	p.ID = saved.ID
	p.Name = "更新機構"
	if _, err = SaveInstitution(ctx, p); err != nil {
		t.Fatal(err)
	}
	var player, other, staff string
	if err = db.QueryRow(ctx, `INSERT INTO player(auth_uid) VALUES($1) RETURNING p_id`, code+"-player").Scan(&player); err != nil {
		t.Fatal(err)
	}
	if err = db.QueryRow(ctx, `INSERT INTO player(auth_uid) VALUES($1) RETURNING p_id`, code+"-other").Scan(&other); err != nil {
		t.Fatal(err)
	}
	email := strings.ToLower(code) + "@example.com"
	if err = db.QueryRow(ctx, `INSERT INTO admin_user(google_email,email_norm) VALUES($1,$1) RETURNING admin_user_id::text`, email).Scan(&staff); err != nil {
		t.Fatal(err)
	}
	t.Cleanup(func() {
		db.Exec(ctx, `DELETE FROM player WHERE p_id=$1 OR p_id=$2`, player, other)
		db.Exec(ctx, `DELETE FROM admin_user WHERE admin_user_id=$1::bigint`, staff)
		db.Exec(ctx, `DELETE FROM admin_audit_log WHERE target_email=$1 OR target_email=$2`, player, staff)
	})
	for _, m := range []struct{ kind, id string }{{"player", player}, {"staff", staff}} {
		if _, err = AssignInstitution(ctx, &AssignInstitutionRequest{Cookie: cookie, Kind: m.kind, MemberID: m.id, InstitutionID: saved.ID}); err != nil {
			t.Fatal(err)
		}
	}
	var session string
	if err = db.QueryRow(ctx, `INSERT INTO game_session(p_id,game_cd,done_dt,dur_ms) VALUES($1,'SUP',CURRENT_DATE,1000) RETURNING s_id`, player).Scan(&session); err != nil {
		t.Fatal(err)
	}
	if _, err = db.Exec(ctx, `INSERT INTO metric(s_id,dmn_cd,metric_cd,m_val,valid_yn,evidence_source) VALUES($1,'VWM','TPI',50,TRUE,'verified')`, session); err != nil {
		t.Fatal(err)
	}
	result, err := GetInstitutions(ctx, &DashboardAuthParams{Cookie: cookie})
	if err != nil {
		t.Fatal(err)
	}
	var found bool
	for _, i := range result.Institutions {
		if i.ID == saved.ID {
			found = true
			if i.Name != "更新機構" || i.PlayerCount != 1 || i.StaffCount != 1 || i.Notes != "備註" {
				t.Fatalf("unexpected institution: %+v", i)
			}
		}
	}
	if !found {
		t.Fatal("saved institution missing")
	}
	scope := strconv.FormatInt(saved.ID, 10)
	overview, err := GetDashboardOverview(ctx, &DashboardAuthParams{Cookie: cookie, InstitutionID: scope})
	if err != nil {
		t.Fatal(err)
	}
	if overview.TotalPlayers != 1 || overview.CompletedSessions != 1 || overview.ActiveAlerts != 1 || len(overview.RecentSessions) != 1 || len(overview.WeeklyTrend) != 1 || len(overview.Games) != 1 {
		t.Fatalf("incorrect scoped overview: %+v", overview)
	}
	ids, err := ListAdminPlayerIDs(ctx, &DashboardAuthParams{Cookie: cookie, InstitutionID: scope})
	if err != nil || len(ids.PlayerIDs) != 1 || ids.PlayerIDs[0] != player {
		t.Fatalf("player scope: %+v %v", ids, err)
	}
	if _, err = GetAdminPlayerSummary(ctx, &AdminPlayerLookupParams{Cookie: cookie, InstitutionID: scope, PlayerID: other}); errs.Code(err) != errs.NotFound {
		t.Fatalf("cross institution player visible: %v", err)
	}
	if _, err = GetAdminPlayerSummary(ctx, &AdminPlayerLookupParams{Cookie: cookie, InstitutionID: scope, PlayerID: player}); err != nil {
		t.Fatal(err)
	}
	p.Active = false
	if _, err = SaveInstitution(ctx, p); err != nil {
		t.Fatal(err)
	}
	if _, err = AssignInstitution(ctx, &AssignInstitutionRequest{Cookie: cookie, Kind: "player", MemberID: other, InstitutionID: saved.ID}); errs.Code(err) != errs.InvalidArgument {
		t.Fatalf("inactive assignment: %v", err)
	}
	if _, err = AssignInstitution(ctx, &AssignInstitutionRequest{Cookie: cookie, Kind: "player", MemberID: player, InstitutionID: 0}); err != nil {
		t.Fatal(err)
	}
	overview, err = GetDashboardOverview(ctx, &DashboardAuthParams{Cookie: cookie, InstitutionID: scope})
	if err != nil || overview.TotalPlayers != 0 || overview.CompletedSessions != 0 || len(overview.RecentSessions) != 0 {
		t.Fatalf("empty scope: %+v %v", overview, err)
	}
	unassigned, err := ListAdminPlayerIDs(ctx, &DashboardAuthParams{Cookie: cookie, InstitutionID: "unassigned"})
	if err != nil {
		t.Fatal(err)
	}
	found = false
	for _, id := range unassigned.PlayerIDs {
		if id == player {
			found = true
		}
	}
	if !found {
		t.Fatal("unassignment not persisted")
	}
	for _, raw := range []string{"-1", "0", "bad"} {
		if _, err = GetDashboardOverview(ctx, &DashboardAuthParams{Cookie: cookie, InstitutionID: raw}); errs.Code(err) != errs.InvalidArgument {
			t.Fatalf("invalid scope %s: %v", raw, err)
		}
	}
}
func TestInstitutionRejectsUnauthenticated(t *testing.T) {
	ctx := context.Background()
	if _, err := SaveInstitution(ctx, &SaveInstitutionRequest{Name: "test", Code: "TEST"}); errs.Code(err) != errs.Unauthenticated {
		t.Fatal(err)
	}
	if _, err := AssignInstitution(ctx, &AssignInstitutionRequest{}); errs.Code(err) != errs.Unauthenticated {
		t.Fatal(err)
	}
	if _, err := GetInstitutions(ctx, &DashboardAuthParams{}); errs.Code(err) != errs.Unauthenticated {
		t.Fatal(err)
	}
}
func TestInstitutionValidation(t *testing.T) {
	for _, p := range []SaveInstitutionRequest{{Code: "A"}, {Name: "A"}, {Code: "BAD CODE", Name: "A"}, {Code: "A", Name: strings.Repeat("長", 121)}, {Code: "A", Name: "A", Notes: strings.Repeat("長", 2001)}} {
		if validateInstitution(&p) == nil {
			t.Fatalf("accepted invalid input %+v", p)
		}
	}
}
