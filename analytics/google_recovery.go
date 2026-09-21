package analytics

import (
	"context"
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
