package analytics

import (
	"context"
	"net/http"
	"net/http/httptest"
	"strings"
	"testing"
	"time"

	"encore.dev/beta/errs"
	"encore.dev/et"
)

func TestSecurityPlayerAndFriendWorkflow(t *testing.T) {
	ctx := context.Background()
	guest := func(name string) *PlayerSessionResponse {
		t.Helper()
		uid, err := randomURLToken(24)
		if err != nil {
			t.Fatal(err)
		}
		session, err := GuestSignIn(ctx, &GuestSignInRequest{InstallationUID: uid, DisplayName: name})
		if err != nil {
			t.Fatal(err)
		}
		t.Cleanup(func() { _, _ = db.Exec(ctx, `DELETE FROM player WHERE p_id=$1`, session.PlayerID) })
		return session
	}
	a := guest("Security test A")
	b := guest("Security test B")
	as := func(session *PlayerSessionResponse) {
		t.Helper()
		uid, data, err := AuthHandler(ctx, &AuthParams{Authorization: "Bearer " + session.AccessToken})
		if err != nil {
			t.Fatal(err)
		}
		et.OverrideAuthInfo(uid, data)
	}
	expectDenied := func(err error) {
		t.Helper()
		if errs.Code(err) != errs.PermissionDenied {
			t.Fatalf("expected permission denied, got %v", err)
		}
	}

	as(a)
	if _, err := Heartbeat(ctx); err != nil {
		t.Fatal(err)
	}
	directory, err := FindFriends(ctx, &FriendQuery{Name: b.PlayerID})
	if err != nil || len(directory.Players) != 1 || directory.Players[0].ID != b.PlayerID {
		t.Fatalf("friend directory lookup failed: %v", err)
	}
	if err = ChangeFriend(ctx, &FriendAction{ID: b.PlayerID, Action: "invite"}); err != nil {
		t.Fatal(err)
	}
	_, err = FriendStatistics(ctx, b.PlayerID)
	expectDenied(err)
	as(b)
	if err = ChangeFriend(ctx, &FriendAction{ID: a.PlayerID, Action: "accept"}); err != nil {
		t.Fatal(err)
	}
	as(a)
	if stats, err := FriendStatistics(ctx, b.PlayerID); err != nil || len(stats.Week) != 7 {
		t.Fatalf("accepted friend statistics failed: %v", err)
	}
	if err = ChangeFriend(ctx, &FriendAction{ID: b.PlayerID, Action: "remove"}); err != nil {
		t.Fatal(err)
	}
	_, err = GetFriendTrend(ctx, b.PlayerID, &PlayerStatisticsParams{Days: 7, GameCode: "STP"})
	expectDenied(err)

	if err = PlayerLogout(ctx); err != nil {
		t.Fatal(err)
	}
	if _, _, err = AuthHandler(ctx, &AuthParams{Authorization: "Bearer " + a.AccessToken}); errs.Code(err) != errs.Unauthenticated {
		t.Fatalf("logged-out session was accepted: %v", err)
	}
	as(b)
}

func TestSecurityClientScoreDoesNotCreateReviewAlert(t *testing.T) {
	ctx := context.Background()
	uid, err := randomURLToken(24)
	if err != nil {
		t.Fatal(err)
	}
	guest, err := GuestSignIn(ctx, &GuestSignInRequest{InstallationUID: uid, DisplayName: "Synthetic assessment"})
	if err != nil {
		t.Fatal(err)
	}
	t.Cleanup(func() { _, _ = db.Exec(ctx, `DELETE FROM player WHERE p_id=$1`, guest.PlayerID) })
	playerID, data, err := AuthHandler(ctx, &AuthParams{Authorization: "Bearer " + guest.AccessToken})
	if err != nil {
		t.Fatal(err)
	}
	et.OverrideAuthInfo(playerID, data)
	session, err := StartAssessment(ctx, &StartAssessmentRequest{GameCode: "STP"})
	if err != nil {
		t.Fatal(err)
	}
	now := time.Now().UTC()
	result, err := SubmitAssessment(ctx, &AssessmentRequest{
		SessionID: session.SessionID, SessionToken: session.SessionToken, GameCode: "STP",
		StartedAtUTC: now.Add(-time.Minute), EndedAtUTC: now, CompletionStatus: "completed",
		Trials:  []TrialRequest{{EventCode: "RSP", OutcomeCode: "COR"}},
		Metrics: []MetricRequest{{DomainCode: "VWM", MetricCode: "TPI", Value: 40, QualityFlag: "valid"}},
	})
	if err != nil || !result.Created || result.RewardCoins != 1 {
		t.Fatalf("assessment upload failed: %v", err)
	}
	var source string
	if err = db.QueryRow(ctx, `SELECT evidence_source FROM metric WHERE s_id=$1`, session.SessionID).Scan(&source); err != nil || source != "client_reported" {
		t.Fatalf("assessment missing provenance: %q %v", source, err)
	}
	summary, err := loadAdminPlayerSummary(ctx, guest.PlayerID)
	if err != nil || summary.AlertCount != 0 {
		t.Fatalf("unverified metric entered review alerts: %v", err)
	}
	verified := context.WithValue(ctx, verifiedEvidenceKey{}, true)
	var count int
	if err = dashboardQueryRow(verified, `SELECT COUNT(*) FROM metric WHERE s_id=$1`, session.SessionID).Scan(&count); err != nil || count != 0 {
		t.Fatalf("unverified metric entered research scope: %d %v", count, err)
	}
}

func TestSecurityRevokesAdminCookieOnLogout(t *testing.T) {
	ctx := context.Background()
	oldKey := secrets.AdminSessionKey
	secrets.AdminSessionKey = strings.Repeat("test-key", 8)
	t.Cleanup(func() { secrets.AdminSessionKey = oldKey })
	id, err := randomURLToken(32)
	if err != nil {
		t.Fatal(err)
	}
	token, err := issueAdminSession(adminSession{Email: "security-test@example.com", Subject: "synthetic", ID: id, ExpiresAt: time.Now().Add(time.Hour).Unix()})
	if err != nil {
		t.Fatal(err)
	}
	t.Cleanup(func() {
		_, _ = db.Exec(ctx, `DELETE FROM admin_revoked_session WHERE token_hash=$1`, hashIdentifier(token))
	})
	req := httptest.NewRequest(http.MethodPost, "/api/v1/admin/auth/logout", nil)
	req.AddCookie(&http.Cookie{Name: adminSessionCookieName, Value: token})
	if _, err = adminSessionFromRequest(req); err != nil {
		t.Fatal(err)
	}
	response := httptest.NewRecorder()
	adminLogout(response, req)
	if response.Code != http.StatusOK {
		t.Fatalf("logout returned %d", response.Code)
	}
	if _, err = adminSessionFromRequest(req); err == nil {
		t.Fatal("logged-out cookie was accepted")
	}
}

func TestSecurityGoogleCredentialCanBeConsumedOnce(t *testing.T) {
	ctx := context.Background()
	nonce, err := randomURLToken(24)
	if err != nil {
		t.Fatal(err)
	}
	expiry := time.Now().Add(time.Hour)
	if err = consumeGoogleCredential(ctx, "synthetic", "test-audience", nonce, expiry); err != nil {
		t.Fatal(err)
	}
	t.Cleanup(func() {
		_, _ = db.Exec(ctx, `DELETE FROM google_used_credential WHERE token_hash=$1`, hashIdentifier("synthetic\x00test-audience\x00"+nonce))
	})
	if err = consumeGoogleCredential(ctx, "synthetic", "test-audience", nonce, expiry); errs.Code(err) != errs.Unauthenticated {
		t.Fatalf("reused Google credential was accepted: %v", err)
	}
}
