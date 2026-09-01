package analytics

import (
	"strings"
	"testing"
	"time"
)

func TestAdminSessionRoundTrip(t *testing.T) {
	original := secrets.AdminSessionKey
	secrets.AdminSessionKey = strings.Repeat("k", 64)
	t.Cleanup(func() { secrets.AdminSessionKey = original })

	now := time.Now().UTC()
	token, err := issueAdminSession(adminSession{
		Email:     "haoyuanw88@gmail.com",
		Subject:   "google-subject-123",
		ExpiresAt: now.Add(time.Hour).Unix(),
	})
	if err != nil {
		t.Fatalf("issueAdminSession() error = %v", err)
	}
	session, err := verifyAdminSession(token, now)
	if err != nil {
		t.Fatalf("verifyAdminSession() error = %v", err)
	}
	if session.Email != "haoyuanw88@gmail.com" || session.Subject != "google-subject-123" {
		t.Fatalf("unexpected session: %#v", session)
	}
}

func TestAdminSessionRejectsTamperingAndExpiry(t *testing.T) {
	original := secrets.AdminSessionKey
	secrets.AdminSessionKey = strings.Repeat("s", 64)
	t.Cleanup(func() { secrets.AdminSessionKey = original })

	now := time.Now().UTC()
	token, err := issueAdminSession(adminSession{
		Email:     "lizhangyi01@gmail.com",
		Subject:   "google-subject-456",
		ExpiresAt: now.Add(time.Minute).Unix(),
	})
	if err != nil {
		t.Fatal(err)
	}
	if _, err = verifyAdminSession(token+"x", now); err == nil {
		t.Fatal("tampered session was accepted")
	}
	if _, err = verifyAdminSession(token, now.Add(2*time.Minute)); err == nil {
		t.Fatal("expired session was accepted")
	}
}

func TestAdminEmailAllowList(t *testing.T) {
	for _, email := range []string{"haoyuanw88@gmail.com", " LIZHANGYI01@GMAIL.COM "} {
		if !isAllowedAdminEmail(email) {
			t.Fatalf("expected %q to be allowed", email)
		}
	}
	if isAllowedAdminEmail("someone-else@gmail.com") {
		t.Fatal("unexpected email was allowed")
	}
}
