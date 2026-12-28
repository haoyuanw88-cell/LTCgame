package analytics

import (
	"context"
	"errors"
	"strings"
	"time"

	encoreauth "encore.dev/beta/auth"
	"encore.dev/storage/sqldb"
)

const accessTokenLifetime = 8 * time.Hour
const maxActivePlayerSessions = 20

func createPlayerSession(ctx context.Context, playerID, authUID, name string, isNew bool) (*PlayerSessionResponse, error) {
	token, err := randomURLToken(32)
	if err != nil {
		return nil, err
	}
	expiresAt := time.Now().UTC().Add(accessTokenLifetime)
	tx, err := db.Begin(ctx)
	if err != nil {
		return nil, err
	}
	defer tx.Rollback()
	var owner string
	if err = tx.QueryRow(ctx, `SELECT auth_uid FROM player WHERE p_id=$1 FOR UPDATE`, playerID).Scan(&owner); err != nil {
		return nil, err
	}
	if owner != authUID {
		return nil, unauthenticated("player identity changed; sign in again")
	}
	if _, err = tx.Exec(ctx, `DELETE FROM player_access_session WHERE token_hash IN (SELECT token_hash FROM player_access_session WHERE expires_at<=NOW() LIMIT 100)`); err != nil {
		return nil, err
	}
	if _, err = tx.Exec(ctx, `DELETE FROM player_access_session WHERE token_hash IN
		(SELECT token_hash FROM player_access_session WHERE player_id=$1 ORDER BY expires_at DESC OFFSET $2)`, playerID, maxActivePlayerSessions-1); err != nil {
		return nil, err
	}
	if _, err = tx.Exec(ctx, `INSERT INTO player_access_session(token_hash,player_id,expires_at) VALUES($1,$2,$3)`, hashIdentifier(token), playerID, expiresAt); err != nil {
		return nil, err
	}
	if err = tx.Commit(); err != nil {
		return nil, err
	}
	return &PlayerSessionResponse{PlayerID: playerID, PlayerCode: playerCode(playerID), DisplayName: name, AccessToken: token, ExpiresAtUTC: expiresAt.Format(time.RFC3339), IsNewPlayer: isNew}, nil
}

func lookupPlayerSession(ctx context.Context, token string) (*AuthData, error) {
	if len(token) != 43 {
		return nil, unauthenticated("invalid or expired player session")
	}
	session := &AuthData{SessionHash: hashIdentifier(token)}
	err := db.QueryRow(ctx, `SELECT TRIM(player_id) FROM player_access_session WHERE token_hash=$1 AND expires_at>NOW()`, session.SessionHash).Scan(&session.PlayerID)
	if errors.Is(err, sqldb.ErrNoRows) {
		return nil, unauthenticated("invalid or expired player session")
	}
	return session, err
}

//encore:api auth method=POST path=/api/v2/auth/logout
func PlayerLogout(ctx context.Context) error {
	session, ok := encoreauth.Data().(*AuthData)
	if !ok || session == nil || strings.TrimSpace(session.SessionHash) == "" {
		return unauthenticated("player session is unavailable")
	}
	_, err := db.Exec(ctx, `DELETE FROM player_access_session WHERE token_hash=$1 AND player_id=$2`, session.SessionHash, session.PlayerID)
	return err
}
