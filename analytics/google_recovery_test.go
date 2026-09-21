package analytics

import (
	"testing"
	"time"
)

func TestLegacyRepairApproval(t *testing.T) {
	now := time.Date(2026, 9, 21, 0, 0, 0, 0, time.UTC)
	ok := map[string]interface{}{"email": "haoyuanw88@gmail.com", "email_verified": true}
	if !approvedLegacyGoogleRepair("P000003", legacyP3Placeholder, ok, now) {
		t.Fatal("approved repair rejected")
	}
	for _, c := range []map[string]interface{}{nil, {"email": "haoyuanw88@gmail.com", "email_verified": false}, {"email": "other@gmail.com", "email_verified": true}, {"email": "haoyuanw88@gmail.com", "email_verified": "true"}} {
		if approvedLegacyGoogleRepair("P000003", legacyP3Placeholder, c, now) {
			t.Fatal("unverified/wrong claim accepted")
		}
	}
	if approvedLegacyGoogleRepair("P000039", legacyP3Placeholder, ok, now) || approvedLegacyGoogleRepair("P000003", "already-bound", ok, now) || approvedLegacyGoogleRepair("P000003", legacyP3Placeholder, ok, now.AddDate(0, 0, 7)) {
		t.Fatal("scope/expiry check failed")
	}
}
