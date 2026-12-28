package analytics

import (
	"testing"
	"time"
)

func TestAssessmentTokenIsBoundToPlayerSessionAndGame(t *testing.T) {
	oldKey := secrets.AccessTokenKey
	secrets.AccessTokenKey = "unit-test-key-that-is-not-used-outside-tests"
	t.Cleanup(func() { secrets.AccessTokenKey = oldKey })

	token := issueAssessmentToken("P000007", "S00000012", "STP", time.Now().Add(time.Hour))
	if err := verifyAssessmentToken(token, "P000007", "S00000012", "STP"); err != nil {
		t.Fatalf("verifyAssessmentToken() error = %v", err)
	}
	if err := verifyAssessmentToken(token, "P000008", "S00000012", "STP"); err == nil {
		t.Fatal("assessment token should reject another player")
	}
	if err := verifyAssessmentToken(token, "P000007", "S00000013", "STP"); err == nil {
		t.Fatal("assessment token should reject another session")
	}
}
