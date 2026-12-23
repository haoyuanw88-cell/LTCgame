package analytics

import (
	"context"
	"encoding/json"
	"net/http"
	"net/http/httptest"
	"strings"
	"testing"
	"time"

	"encore.dev/beta/errs"
)

const testFeedbackID = "1d20d65b-a3e1-4919-a546-68b7bb950792"

func TestReadFeedback(t *testing.T) {
	for _, tc := range []struct {
		name, id, message string
		valid             bool
	}{
		{"multiline", testFeedbackID, "  無法登入\n請協助  ", true},
		{"max length", testFeedbackID, strings.Repeat("字", 1000), true},
		{"too long", testFeedbackID, strings.Repeat("字", 1001), false},
		{"blank", testFeedbackID, " \n　", false},
		{"invalid id", "invalid", "無法登入", false},
		{"nul", testFeedbackID, "無法登入\x00", false},
	} {
		t.Run(tc.name, func(t *testing.T) {
			body, err := json.Marshal(feedbackSubmission{RequestID: tc.id, Message: tc.message})
			if err != nil {
				t.Fatal(err)
			}
			submission, err := readFeedback(strings.NewReader(string(body)))
			if (err == nil) != tc.valid {
				t.Fatalf("readFeedback valid=%t, want %t (err=%v)", err == nil, tc.valid, err)
			}
			if tc.valid && submission.Message != strings.TrimSpace(tc.message) {
				t.Fatal("feedback text was not preserved")
			}
		})
	}
}

func TestFeedbackRejectsInvalidRequestsAndUnauthenticatedRead(t *testing.T) {
	for _, tc := range []struct {
		body string
		code int
	}{
		{"{}", http.StatusBadRequest},
		{`{"message":"` + strings.Repeat("a", 8500) + `"}`, http.StatusRequestEntityTooLarge},
	} {
		response := httptest.NewRecorder()
		request := httptest.NewRequest(http.MethodPost, "/api/v1/feedback", strings.NewReader(tc.body))
		submitPlayerFeedback(response, request)
		if response.Code != tc.code {
			t.Fatalf("got %d, want %d", response.Code, tc.code)
		}
	}
	if _, err := ListPlayerFeedback(context.Background(), &PlayerFeedbackListParams{}); errs.Code(err) != errs.Unauthenticated {
		t.Fatalf("anonymous feedback list returned %v", err)
	}
}

func TestDashboardFeedbackUsesAdminNavigationAndPlainText(t *testing.T) {
	for _, value := range []string{
		`data-permission="users" hidden data-view="feedback"`,
		`id="feedbackPage"`,
		`/api/v1/admin/feedback`,
		`message.textContent=item.message`,
	} {
		if !strings.Contains(dashboardHTML, value) {
			t.Fatalf("dashboard feedback missing %s", value)
		}
	}
}

// This runs against Encore's disposable PostgreSQL test database.
func TestFeedbackPersistsOnceAndIsVisibleOnlyToManagers(t *testing.T) {
	ctx := context.Background()
	originalKey := secrets.AdminSessionKey
	secrets.AdminSessionKey = strings.Repeat("test-key-", 4)
	t.Cleanup(func() { secrets.AdminSessionKey = originalKey })
	const email = "feedback-test@example.com"
	_, err := db.Exec(ctx, `
		INSERT INTO admin_user (google_email, email_norm, role_cd) VALUES ($1, $1, 'operator')
	`, email)
	if err != nil {
		t.Fatal(err)
	}
	token, err := issueAdminSession(adminSession{
		Email: email, Subject: "fixture", ExpiresAt: time.Now().Add(time.Hour).Unix(),
	})
	if err != nil {
		t.Fatal(err)
	}
	params := &PlayerFeedbackListParams{Cookie: adminSessionCookieName + "=" + token}
	const message = "無法登入\n畫面沒有反應。"
	body, err := json.Marshal(feedbackSubmission{RequestID: testFeedbackID, Message: message})
	if err != nil {
		t.Fatal(err)
	}
	for range 2 {
		response := httptest.NewRecorder()
		request := httptest.NewRequest(http.MethodPost, "/api/v1/feedback", strings.NewReader(string(body)))
		submitPlayerFeedback(response, request)
		if response.Code != http.StatusNoContent {
			t.Fatalf("submit returned %d: %s", response.Code, response.Body.String())
		}
	}
	page, err := ListPlayerFeedback(ctx, params)
	if err != nil {
		t.Fatal(err)
	}
	matches := 0
	for _, item := range page.Items {
		if item.Message == message && !item.SubmittedAt.IsZero() {
			matches++
		}
	}
	if matches != 1 {
		t.Fatalf("expected exactly one stored report, found %d", matches)
	}
	if _, err := db.Exec(ctx, `UPDATE admin_user SET role_cd='viewer' WHERE email_norm=$1`, email); err != nil {
		t.Fatal(err)
	}
	if _, err := ListPlayerFeedback(ctx, params); errs.Code(err) != errs.PermissionDenied {
		t.Fatalf("viewer feedback list returned %v", err)
	}
}
