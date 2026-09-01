package analytics

import "testing"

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
