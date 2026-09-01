package analytics

import (
	"context"
	"strings"
	"testing"
	"time"
)

func TestNormalizeAdminGoogleEmail(t *testing.T) {
	got, err := normalizeAdminGoogleEmail("  Admin.User+Ops@Gmail.COM  ")
	if err != nil {
		t.Fatalf("normalizeAdminGoogleEmail() unexpected error: %v", err)
	}
	if got != "admin.user+ops@gmail.com" {
		t.Fatalf("normalizeAdminGoogleEmail() = %q, want admin.user+ops@gmail.com", got)
	}
}

func TestNormalizeAdminGoogleEmailRejectsDisplayAddress(t *testing.T) {
	if _, err := normalizeAdminGoogleEmail("Admin <admin@gmail.com>"); err == nil {
		t.Fatal("normalizeAdminGoogleEmail() should reject display-name addresses")
	}
}

func TestNormalizeAdminRoleDefaultsToOperator(t *testing.T) {
	got, err := normalizeAdminRole("")
	if err != nil {
		t.Fatalf("normalizeAdminRole() unexpected error: %v", err)
	}
	if got != "operator" {
		t.Fatalf("normalizeAdminRole() = %q, want operator", got)
	}
}

func TestCreateAdminUserWithSessionCookie(t *testing.T) {
	ctx := context.Background()
	original := secrets.AdminSessionKey
	secrets.AdminSessionKey = strings.Repeat("a", 64)
	t.Cleanup(func() { secrets.AdminSessionKey = original })

	_, _ = db.Exec(ctx, "DELETE FROM admin_audit_log WHERE target_email = $1", "new-admin@gmail.com")
	_, _ = db.Exec(ctx, "DELETE FROM admin_user WHERE email_norm = $1", "new-admin@gmail.com")
	t.Cleanup(func() {
		_, _ = db.Exec(ctx, "DELETE FROM admin_audit_log WHERE target_email = $1", "new-admin@gmail.com")
		_, _ = db.Exec(ctx, "DELETE FROM admin_user WHERE email_norm = $1", "new-admin@gmail.com")
	})

	token, err := issueAdminSession(adminSession{
		Email:     "lizhangyi01@gmail.com",
		Subject:   "google-subject-admin",
		ExpiresAt: time.Now().UTC().Add(time.Hour).Unix(),
	})
	if err != nil {
		t.Fatalf("issueAdminSession() error = %v", err)
	}

	resp, err := CreateAdminUser(ctx, &CreateAdminUserRequest{
		GoogleEmail: "new-admin@gmail.com",
		DisplayName: "New Admin",
		Role:        "admin",
		Cookie:      adminSessionCookieName + "=" + token,
	})
	if err != nil {
		t.Fatalf("CreateAdminUser() error = %v", err)
	}
	if !resp.Created {
		t.Fatal("CreateAdminUser() should report a newly created user")
	}
	if resp.User.GoogleEmail != "new-admin@gmail.com" || resp.User.Role != "admin" || resp.User.RoleLabel != "系統管理員" {
		t.Fatalf("unexpected created admin user: %#v", resp.User)
	}
}
