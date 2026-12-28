package analytics

import (
	"context"
	"encore.dev/beta/errs"
	"strings"
	"unicode/utf8"
)

type ReviewTaskRequest struct {
	Cookie    string `header:"Cookie"`
	SessionID string `json:"sessionId"`
	Notes     string `json:"notes"`
	Resolved  bool   `json:"resolved"`
}
type ReviewTaskResult struct {
	Owner    string `json:"owner"`
	Resolved bool   `json:"resolved"`
}

//encore:api public method=POST path=/api/v1/admin/review-task
func SaveReviewTask(ctx context.Context, p *ReviewTaskRequest) (*ReviewTaskResult, error) {
	if p == nil {
		return nil, invalidArgument("request body is required")
	}
	permissions, err := requireAdminPermissions(ctx, p.Cookie)
	if err != nil {
		return nil, err
	}
	if !permissions.ManageUsers {
		return nil, denied("只有系統管理員或營運管理員可處理事項")
	}
	p.SessionID = strings.TrimSpace(p.SessionID)
	p.Notes = strings.TrimSpace(p.Notes)
	if !validSessionID(p.SessionID) || utf8.RuneCountInString(p.Notes) > 2000 {
		return nil, invalidArgument("紀錄編號或備註格式錯誤（最多 2000 字）")
	}
	tx, err := db.Begin(ctx)
	if err != nil {
		return nil, err
	}
	defer tx.Rollback()
	var eligible bool
	if err = tx.QueryRow(ctx, `SELECT COALESCE(ROUND(AVG(m_val))<60,FALSE) FROM metric WHERE s_id=$1 AND metric_cd='TPI' AND evidence_source='verified' AND valid_yn`, p.SessionID).Scan(&eligible); err != nil {
		return nil, err
	}
	if !eligible {
		return nil, &errs.Error{Code: errs.NotFound, Message: "找不到需要複查的低分紀錄"}
	}
	if _, err = tx.Exec(ctx, `INSERT INTO admin_review_task(s_id,owner_email,notes,resolved) VALUES($1,$2,$3,$4)
 ON CONFLICT(s_id) DO UPDATE SET owner_email=EXCLUDED.owner_email,notes=EXCLUDED.notes,resolved=EXCLUDED.resolved,updated_ts=NOW()`, p.SessionID, permissions.Email, p.Notes, p.Resolved); err != nil {
		return nil, err
	}
	if _, err = tx.Exec(ctx, `INSERT INTO admin_audit_log(action_cd,actor_email,target_email,detail) VALUES('review.updated',$1,$2,jsonb_build_object('resolved',$3::boolean,'notes',$4::text))`, permissions.Email, p.SessionID, p.Resolved, p.Notes); err != nil {
		return nil, err
	}
	if err = tx.Commit(); err != nil {
		return nil, err
	}
	return &ReviewTaskResult{Owner: permissions.Email, Resolved: p.Resolved}, nil
}
