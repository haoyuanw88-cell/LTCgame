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

func TestAdminRoleAuthorization(t *testing.T) {
	ctx := context.Background()
	old := secrets.AdminSessionKey
	secrets.AdminSessionKey = strings.Repeat("r", 64)
	t.Cleanup(func() { secrets.AdminSessionKey = old })
	prefix := fmt.Sprintf("roles-%d", time.Now().UnixNano())
	var institution int64
	if err := db.QueryRow(ctx, `INSERT INTO institution(code,name) VALUES($1,'Role test') RETURNING institution_id`, prefix).Scan(&institution); err != nil {
		t.Fatal(err)
	}
	t.Cleanup(func() {
		db.Exec(ctx, `DELETE FROM admin_audit_log WHERE target_email LIKE $1 OR actor_email LIKE $1`, prefix+"%")
		db.Exec(ctx, `DELETE FROM admin_user WHERE email_norm LIKE $1`, prefix+"%")
		db.Exec(ctx, `DELETE FROM player WHERE auth_uid LIKE $1`, prefix+"%")
		db.Exec(ctx, `DELETE FROM institution WHERE institution_id=$1`, institution)
	})
	cookieFor := func(email string) string {
		token, err := issueAdminSession(adminSession{Email: email, Subject: email, ExpiresAt: time.Now().Add(time.Hour).Unix()})
		if err != nil {
			t.Fatal(err)
		}
		return adminSessionCookieName + "=" + token
	}
	cookies := map[string]string{}
	for _, role := range []string{"admin", "operator", "viewer", "institution_staff"} {
		email := prefix + "-" + role + "@example.com"
		if _, err := db.Exec(ctx, `INSERT INTO admin_user(google_email,email_norm,role_cd,institution_id) VALUES($1,$1,$2,$3)`, email, role, institution); err != nil {
			t.Fatal(err)
		}
		cookies[role] = cookieFor(email)
	}
	var own, other string
	for _, item := range []struct {
		id     *string
		suffix string
		inst   int64
	}{{&own, "-own", institution}, {&other, "-other", 0}} {
		if err := db.QueryRow(ctx, `INSERT INTO player(auth_uid,institution_id) VALUES($1,NULLIF($2,0)) RETURNING p_id`, prefix+item.suffix, item.inst).Scan(item.id); err != nil {
			t.Fatal(err)
		}
	}
	deny := func(err error) {
		t.Helper()
		if errs.Code(err) != errs.PermissionDenied {
			t.Fatalf("expected permission denied, got %v", err)
		}
	}
	viewer := cookies["viewer"]
	permissions, err := GetAdminPermissions(ctx, &DashboardAuthParams{Cookie: viewer})
	if err != nil || permissions.QueryPlayers {
		t.Fatalf("viewer player permission: %+v %v", permissions, err)
	}
	_, err = ListAdminPlayerIDs(ctx, &DashboardAuthParams{Cookie: viewer})
	deny(err)
	_, err = GetAdminPlayerSummary(ctx, &AdminPlayerLookupParams{Cookie: viewer, PlayerID: own})
	deny(err)
	for _, allHistory := range []bool{false, true} {
		_, err = GetCognitiveComparison(ctx, &CognitiveComparisonParams{Cookie: viewer, PlayerID: own, AllHistory: allHistory})
		deny(err)
	}
	viewerInstitutions, err := GetInstitutions(ctx, &DashboardAuthParams{Cookie: viewer})
	if err != nil || len(viewerInstitutions.Players) != 0 || len(viewerInstitutions.Staff) != 0 {
		t.Fatalf("viewer member leak: %+v %v", viewerInstitutions, err)
	}
	if _, err = GetDashboardOverview(ctx, &DashboardAuthParams{Cookie: viewer}); err != nil {
		t.Fatal(err)
	}
	if _, err = GetCognitiveComparison(ctx, &CognitiveComparisonParams{Cookie: viewer, AllHistory: true}); err != nil {
		t.Fatal(err)
	}
	for _, role := range []string{"viewer", "institution_staff"} {
		cookie := cookies[role]
		_, err := GetAdminAccess(ctx, &DashboardAuthParams{Cookie: cookie})
		deny(err)
		_, err = CreateAdminUser(ctx, &CreateAdminUserRequest{Cookie: cookie, GoogleEmail: prefix + "-new@example.com", Role: "admin"})
		deny(err)
		_, err = AssignInstitution(ctx, &AssignInstitutionRequest{Cookie: cookie, Kind: "staff", MemberID: "1", InstitutionID: institution})
		deny(err)
		_, err = SaveInstitution(ctx, &SaveInstitutionRequest{Cookie: cookie})
		deny(err)
		_, err = AssignInstitution(ctx, &AssignInstitutionRequest{Cookie: cookie, Kind: "player", MemberID: own})
		deny(err)
	}
	if _, err := AssignInstitution(ctx, &AssignInstitutionRequest{Cookie: cookies["operator"], Kind: "player", MemberID: own, InstitutionID: institution}); err != nil {
		t.Fatal(err)
	}
	for _, role := range []string{"admin", "operator"} {
		cookie := cookies[role]
		permissions, err := GetAdminPermissions(ctx, &DashboardAuthParams{Cookie: cookie})
		if err != nil || !permissions.ManageUsers || !permissions.ManageInstitutions || !permissions.QueryPlayers || permissions.ManageRoles != (role == "admin") {
			t.Fatalf("%s lacks full access: %+v %v", role, permissions, err)
		}
		if _, err = GetAdminAccess(ctx, &DashboardAuthParams{Cookie: cookie}); err != nil {
			t.Fatal(err)
		}
		user, err := CreateAdminUser(ctx, &CreateAdminUserRequest{Cookie: cookie, GoogleEmail: prefix + "-managed-" + role + "@example.com", Role: "admin"})
		if role == "operator" {
			deny(err)
			_, err = AssignInstitution(ctx, &AssignInstitutionRequest{Cookie: cookie, Kind: "staff", MemberID: "1", InstitutionID: institution})
			deny(err)
			continue
		}
		if err != nil {
			t.Fatal(err)
		}
		if _, err = AssignInstitution(ctx, &AssignInstitutionRequest{Cookie: cookie, Kind: "staff", MemberID: fmt.Sprint(user.User.ID), InstitutionID: institution}); err != nil {
			t.Fatal(err)
		}
		if _, err = SaveInstitution(ctx, &SaveInstitutionRequest{Cookie: cookie, ID: institution, Code: prefix, Name: "Role test", Active: true}); err != nil {
			t.Fatal(err)
		}
		if _, err = GetAdminPlayerSummary(ctx, &AdminPlayerLookupParams{Cookie: cookie, PlayerID: other}); err != nil {
			t.Fatal(err)
		}
		_, err = CreateAdminUser(ctx, &CreateAdminUserRequest{Cookie: cookie, GoogleEmail: prefix + "-" + role + "@example.com", Role: "viewer"})
		deny(err)
	}
	staff := cookies["institution_staff"]
	ids, err := ListAdminPlayerIDs(ctx, &DashboardAuthParams{Cookie: staff})
	if err != nil || len(ids.PlayerIDs) != 1 || ids.PlayerIDs[0] != own {
		t.Fatalf("scoped IDs: %+v %v", ids, err)
	}
	for _, scope := range []string{"unassigned", strconv.FormatInt(institution+1, 10)} {
		_, err = GetDashboardOverview(ctx, &DashboardAuthParams{Cookie: staff, InstitutionID: scope})
		deny(err)
		_, err = GetCognitiveComparison(ctx, &CognitiveComparisonParams{Cookie: staff, InstitutionID: scope, AllHistory: true})
		deny(err)
	}
	if _, err = GetAdminPlayerSummary(ctx, &AdminPlayerLookupParams{Cookie: staff, PlayerID: other}); errs.Code(err) != errs.NotFound {
		t.Fatalf("other player visible: %v", err)
	}
	if _, err = GetCognitiveComparison(ctx, &CognitiveComparisonParams{Cookie: staff, PlayerID: other, AllHistory: true}); errs.Code(err) != errs.NotFound {
		t.Fatalf("other comparison visible: %v", err)
	}
	institutions, err := GetInstitutions(ctx, &DashboardAuthParams{Cookie: staff})
	if err != nil || len(institutions.Institutions) != 1 || len(institutions.Staff) != 0 || len(institutions.Players) != 1 {
		t.Fatalf("institutions leak: %+v %v", institutions, err)
	}
	overview, err := GetDashboardOverview(ctx, &DashboardAuthParams{Cookie: staff})
	if err != nil || overview.TotalPlayers != 1 {
		t.Fatalf("overview scope: %+v %v", overview, err)
	}
	target := prefix + "-new@example.com"
	req := &CreateAdminUserRequest{Cookie: cookies["admin"], GoogleEmail: target, Role: "institution_staff"}
	if _, err = CreateAdminUser(ctx, req); errs.Code(err) != errs.InvalidArgument {
		t.Fatalf("missing institution accepted: %v", err)
	}
	req.InstitutionID = institution
	created, err := CreateAdminUser(ctx, req)
	if err != nil {
		t.Fatal(err)
	}
	if created.User.InstitutionID != institution || created.User.RoleLabel != "機構人員" {
		t.Fatalf("incorrect created user: %+v", created)
	}
	_, err = AssignInstitution(ctx, &AssignInstitutionRequest{Cookie: cookies["admin"], Kind: "staff", MemberID: fmt.Sprint(created.User.ID)})
	if errs.Code(err) != errs.InvalidArgument {
		t.Fatalf("staff unassignment accepted: %v", err)
	}
	token := cookieFor(target)
	req.Role = "viewer"
	req.InstitutionID = 0
	if _, err = CreateAdminUser(ctx, req); err != nil {
		t.Fatal(err)
	}
	perms, err := GetAdminPermissions(ctx, &DashboardAuthParams{Cookie: token})
	if err != nil || perms.Role != "viewer" || perms.ManageUsers || perms.QueryPlayers {
		t.Fatalf("stale role: %+v %v", perms, err)
	}
	_, err = GetAdminPlayerSummary(ctx, &AdminPlayerLookupParams{Cookie: token, PlayerID: own})
	deny(err)
	if _, err = db.Exec(ctx, `UPDATE admin_user SET is_active=FALSE WHERE email_norm=$1`, target); err != nil {
		t.Fatal(err)
	}
	_, err = GetAdminPermissions(ctx, &DashboardAuthParams{Cookie: token})
	deny(err)
	if allowed, err := isAllowedAdminSignIn(ctx, target); err != nil || allowed {
		t.Fatalf("disabled login: %v %v", allowed, err)
	}
	_, err = CreateAdminUser(ctx, &CreateAdminUserRequest{Cookie: cookies["admin"], GoogleEmail: prefix + "-admin@example.com", Role: "viewer"})
	deny(err)
	if _, err = db.Exec(ctx, `UPDATE institution SET is_active=FALSE WHERE institution_id=$1`, institution); err != nil {
		t.Fatal(err)
	}
	_, err = GetDashboardOverview(ctx, &DashboardAuthParams{Cookie: staff})
	deny(err)
	if _, err = GetAdminPermissions(ctx, &DashboardAuthParams{}); errs.Code(err) != errs.Unauthenticated {
		t.Fatal(err)
	}
}
