package analytics

import (
	"context"
	"encore.dev/beta/errs"
	"strings"
	"time"
)

// Only called after Google signature, audience, expiration and nonce validation.
// No writes: recovering an existing identity must not convert or merge a guest.
func restoreGooglePlayer(ctx context.Context, authUID, expected string) (*PlayerSessionResponse, error) {
	if !validPlayerID(expected) {
		return nil, invalidArgument("invalid expectedPlayerId")
	}
	var id, name string
	err := db.QueryRow(ctx, `SELECT p_id, COALESCE(p_name,'') FROM player WHERE p_id=$1 AND auth_uid=$2`, expected, authUID).Scan(&id, &name)
	if err != nil {
		return nil, unauthenticated("Google account does not match the existing player; no data changed")
	}
	expires := time.Now().UTC().Add(accessTokenLifetime)
	return &PlayerSessionResponse{PlayerID: strings.TrimSpace(id), PlayerCode: strings.TrimSpace(id), DisplayName: name, AccessToken: issueAccessToken(strings.TrimSpace(id), expires), ExpiresAtUTC: expires.Format(time.RFC3339), IsNewPlayer: false}, nil
}

// Project-owner approved legacy repair. This is not an email supplied by the
// client: claims must come from idtoken.Validate in GoogleSignIn above.
// Scope: one restored row, one verified Google email, one known placeholder,
// expires 2026-09-28 UTC. Once replaced, the placeholder cannot be used again.
const legacyP3Placeholder = "1b024b3eeb331c062521dfd80062463fe97469fbc64f93bff36bcae5c50fca2d"

func approvedLegacyGoogleRepair(expected, stored string, claims map[string]interface{}, now time.Time) bool {
	email, _ := claims["email"].(string)
	verified, _ := claims["email_verified"].(bool)
	return expected == "P000003" && stored == legacyP3Placeholder && verified &&
		strings.EqualFold(strings.TrimSpace(email), "haoyuanw88@gmail.com") &&
		now.Before(time.Date(2026, 9, 28, 0, 0, 0, 0, time.UTC))
}

func recoverApprovedGooglePlayer(ctx context.Context, authUID, expected string, claims map[string]interface{}, now time.Time) (*PlayerSessionResponse, error) {
	if !validPlayerID(expected) {
		return nil, invalidArgument("invalid expectedPlayerId")
	}
	tx, err := db.Begin(ctx)
	if err != nil {
		return nil, err
	}
	defer tx.Rollback()
	var stored string
	err = tx.QueryRow(ctx, `SELECT auth_uid FROM player WHERE p_id=$1 FOR UPDATE`, expected).Scan(&stored)
	if err != nil {
		return nil, unauthenticated("existing player unavailable; no data changed")
	}
	if strings.TrimSpace(stored) == authUID {
		if err = tx.Commit(); err != nil {
			return nil, err
		}
		return restoreGooglePlayer(ctx, authUID, expected)
	}
	if !approvedLegacyGoogleRepair(expected, strings.TrimSpace(stored), claims, now) {
		return nil, unauthenticated("Google account is not authorized for this legacy recovery; no data changed")
	}
	var conflict bool
	if err = tx.QueryRow(ctx, `SELECT EXISTS(SELECT 1 FROM player WHERE auth_uid=$1 AND p_id<>$2)`, authUID, expected).Scan(&conflict); err != nil {
		return nil, err
	}
	if conflict {
		return nil, &errs.Error{Code: errs.FailedPrecondition, Message: "Google account already belongs to another player; no data merged or changed"}
	}
	// Unique auth_uid plus row lock prevents double binding and racing repairs.
	if _, err = tx.Exec(ctx, `UPDATE player SET auth_uid=$1 WHERE p_id=$2 AND auth_uid=$3`, authUID, expected, legacyP3Placeholder); err != nil {
		return nil, err
	}
	email := strings.ToLower(strings.TrimSpace(claims["email"].(string)))
	if _, err = tx.Exec(ctx, `INSERT INTO admin_audit_log(action_cd,actor_email,target_email,detail) VALUES('player_identity_recovery',$1,$1,jsonb_build_object('playerId',$2::text,'method','verified_google_legacy_repair','merged',false))`, email, expected); err != nil {
		return nil, err
	}
	if err = tx.Commit(); err != nil {
		return nil, err
	}
	return restoreGooglePlayer(ctx, authUID, expected)
}
