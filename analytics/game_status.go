package analytics

import (
	"context"
	"encore.dev/beta/errs"
	"strings"
)

type SetGameStatusRequest struct {
	Cookie   string `header:"Cookie"`
	GameCode string `json:"gameCode"`
	Status   string `json:"status"`
}
type SetGameStatusResponse struct {
	GameCode string `json:"gameCode"`
	Status   string `json:"status"`
}

// SetGameStatus stores a global, manual status independently of reporting filters.
//encore:api public method=POST path=/api/v1/admin/game-status
func SetGameStatus(ctx context.Context, p *SetGameStatusRequest) (*SetGameStatusResponse, error) {
	if p == nil {
		return nil, invalidArgument("request body is required")
	}
	permissions, err := requireAdminPermissions(ctx, p.Cookie)
	if err != nil {
		return nil, err
	}
	if !permissions.ManageUsers {
		return nil, denied("只有系統管理員或營運管理員可調整遊戲狀態")
	}
	code := strings.ToUpper(strings.TrimSpace(p.GameCode))
	if code == "" || (p.Status != "需調整" && p.Status != "上線") {
		return nil, invalidArgument("請指定遊戲及有效狀態（需調整／上線）")
	}
	tx, err := db.Begin(ctx)
	if err != nil {
		return nil, err
	}
	defer tx.Rollback()
	var exists bool
	if err = tx.QueryRow(ctx, `SELECT EXISTS(SELECT 1 FROM game_session WHERE game_cd=$1)`, code).Scan(&exists); err != nil {
		return nil, err
	}
	if !exists {
		return nil, &errs.Error{Code: errs.NotFound, Message: "找不到遊戲"}
	}
	if _, err = tx.Exec(ctx, `INSERT INTO admin_game_status(game_cd,status,updated_by) VALUES($1,$2,$3)
 ON CONFLICT(game_cd) DO UPDATE SET status=EXCLUDED.status,updated_by=EXCLUDED.updated_by,updated_ts=NOW()`, code, p.Status, permissions.Email); err != nil {
		return nil, err
	}
	if _, err = tx.Exec(ctx, `INSERT INTO admin_audit_log(action_cd,actor_email,target_email,detail)
 VALUES('game.status_updated',$1,$2,jsonb_build_object('status',$3::text))`, permissions.Email, code, p.Status); err != nil {
		return nil, err
	}
	if err = tx.Commit(); err != nil {
		return nil, err
	}
	return &SetGameStatusResponse{GameCode: code, Status: p.Status}, nil
}
