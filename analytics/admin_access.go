package analytics

import (
	"context"
	"encore.dev/storage/sqldb"
	"errors"
	"net/mail"
	"strings"
	"time"
)

// GetAdminAccess returns the backend web users and the latest audit events.
//
//encore:api public method=GET path=/api/v1/admin/access
func GetAdminAccess(ctx context.Context, p *DashboardAuthParams) (*AdminAccessResponse, error) {
	if p == nil {
		return nil, unauthenticated("admin login required")
	}
	permissions, err := requireAdminPermissions(ctx, p.Cookie)
	if err != nil {
		return nil, err
	}
	if !permissions.ManageUsers {
		return nil, denied("只有系統管理員或營運管理員可查看權限與稽核")
	}
	users, err := loadAdminUsers(ctx)
	if err != nil {
		return nil, err
	}
	logs, err := loadAdminAuditLogs(ctx)
	if err != nil {
		return nil, err
	}
	return &AdminAccessResponse{
		GeneratedAtUTC: time.Now().UTC().Format(time.RFC3339),
		AdminUsers:     users,
		AuditLogs:      logs,
	}, nil
}

// CreateAdminUser adds or reactivates a Google account allowed to use the
// backend web console.
//
//encore:api public method=POST path=/api/v1/admin/users
func CreateAdminUser(ctx context.Context, p *CreateAdminUserRequest) (*CreateAdminUserResponse, error) {
	if p == nil {
		return nil, invalidArgument("request body is required")
	}
	session, err := requireAdminPermissions(ctx, p.Cookie)
	if err != nil {
		return nil, err
	}
	if !session.ManageUsers {
		return nil, denied("只有系統管理員或營運管理員可管理帳號與角色")
	}
	email, err := normalizeAdminGoogleEmail(p.GoogleEmail)
	if err != nil {
		return nil, err
	}
	role, err := normalizeAdminRole(p.Role)
	if err != nil {
		return nil, err
	}
	if p.InstitutionID < 0 || (role == "institution_staff" && p.InstitutionID == 0) {
		return nil, invalidArgument("機構人員必須指定所屬機構")
	}
	if email == session.Email && role != "admin" && role != "operator" {
		return nil, denied("不可移除自己的完整管理權限")
	}
	displayName := cleanText(p.DisplayName, 60)
	actorEmail := session.Email

	tx, err := db.Begin(ctx)
	if err != nil {
		return nil, err
	}
	defer tx.Rollback()

	// Serialize role changes so concurrent demotions cannot remove every admin.
	if _, err = tx.Exec(ctx, `SELECT pg_advisory_xact_lock(7319401)`); err != nil {
		return nil, err
	}
	var lastAdmin bool
	if err = tx.QueryRow(ctx, `SELECT EXISTS(SELECT 1 FROM admin_user WHERE email_norm=$1 AND role_cd IN ('admin','operator') AND is_active) AND (SELECT COUNT(*) FROM admin_user WHERE role_cd IN ('admin','operator') AND is_active)<=1`, email).Scan(&lastAdmin); err != nil {
		return nil, err
	}
	if lastAdmin && role != "admin" && role != "operator" {
		return nil, denied("至少需保留一位啟用中的系統管理員或營運管理員")
	}
	var institutionName string
	if p.InstitutionID > 0 {
		var active bool
		if err = tx.QueryRow(ctx, `SELECT name,is_active FROM institution WHERE institution_id=$1 FOR SHARE`, p.InstitutionID).Scan(&institutionName, &active); err != nil {
			if errors.Is(err, sqldb.ErrNoRows) {
				return nil, invalidArgument("找不到所屬機構")
			}
			return nil, err
		}
		if !active {
			return nil, invalidArgument("請選擇啟用中的機構")
		}
	}
	var user AdminUser
	var created bool
	err = tx.QueryRow(ctx, `
		INSERT INTO admin_user (google_email, email_norm, display_name, role_cd, is_active, institution_id)
		VALUES ($1, $1, $2, $3, TRUE, NULLIF($4,0))
		ON CONFLICT (email_norm) DO UPDATE SET
			google_email = EXCLUDED.google_email,
			display_name = EXCLUDED.display_name,
			role_cd = EXCLUDED.role_cd,
 institution_id = EXCLUDED.institution_id,
			is_active = TRUE,
			updated_ts = NOW()
		RETURNING
			admin_user_id,
			google_email,
			COALESCE(display_name, ''),
			role_cd,
			is_active,
			TO_CHAR(created_ts AT TIME ZONE 'Asia/Taipei', 'YYYY-MM-DD HH24:MI'),
			TO_CHAR(updated_ts AT TIME ZONE 'Asia/Taipei', 'YYYY-MM-DD HH24:MI'),
			(xmax = 0)
	`, email, displayName, role, p.InstitutionID).Scan(
		&user.ID,
		&user.GoogleEmail,
		&user.DisplayName,
		&user.Role,
		&user.Active,
		&user.CreatedAt,
		&user.UpdatedAt,
		&created,
	)
	if err != nil {
		return nil, err
	}
	user.InstitutionID = p.InstitutionID
	user.InstitutionName = institutionName
	user.RoleLabel = adminRoleLabel(user.Role)
	user.Status = adminUserStatus(user.Active)

	action := "admin_user.updated"
	if created {
		action = "admin_user.created"
	}
	if _, err = tx.Exec(ctx, `
		INSERT INTO admin_audit_log (action_cd, actor_email, target_email, detail)
		VALUES ($1, $2, $3, jsonb_build_object('role', $4::text, 'displayName', $5::text,'institutionId',$6::bigint))
	`, action, actorEmail, email, role, displayName, p.InstitutionID); err != nil {
		return nil, err
	}
	if err = tx.Commit(); err != nil {
		return nil, err
	}

	return &CreateAdminUserResponse{Created: created, User: user}, nil
}

func loadAdminUsers(ctx context.Context) ([]AdminUser, error) {
	rows, err := db.Query(ctx, `
		SELECT
			admin_user_id,
			google_email,
			COALESCE(display_name, ''),
			role_cd,
			is_active,
			TO_CHAR(created_ts AT TIME ZONE 'Asia/Taipei', 'YYYY-MM-DD HH24:MI'),
			TO_CHAR(updated_ts AT TIME ZONE 'Asia/Taipei', 'YYYY-MM-DD HH24:MI'),
 COALESCE(institution_id,0),COALESCE((SELECT name FROM institution i WHERE i.institution_id=admin_user.institution_id),'')
		FROM admin_user
		ORDER BY is_active DESC, updated_ts DESC, email_norm ASC
	`)
	if err != nil {
		return nil, err
	}
	defer rows.Close()

	users := make([]AdminUser, 0)
	for rows.Next() {
		var user AdminUser
		if err = rows.Scan(
			&user.ID,
			&user.GoogleEmail,
			&user.DisplayName,
			&user.Role,
			&user.Active,
			&user.CreatedAt,
			&user.UpdatedAt,
			&user.InstitutionID, &user.InstitutionName,
		); err != nil {
			return nil, err
		}
		user.RoleLabel = adminRoleLabel(user.Role)
		user.Status = adminUserStatus(user.Active)
		users = append(users, user)
	}
	return users, rows.Err()
}

type AuditLogParams struct {
	Cookie   string `header:"Cookie"`
	BeforeID int64  `query:"beforeId"`
}
type AuditLogPage struct {
	Logs []AdminAuditLog `json:"logs"`
}

//encore:api public method=GET path=/api/v1/admin/audit-logs
func GetOlderAuditLogs(ctx context.Context, p *AuditLogParams) (*AuditLogPage, error) {
	if p == nil {
		return nil, unauthenticated("admin login required")
	}
	permissions, err := requireAdminPermissions(ctx, p.Cookie)
	if err != nil {
		return nil, err
	}
	if !permissions.ManageUsers {
		return nil, denied("只有管理員可查看稽核紀錄")
	}
	if p.BeforeID <= 0 {
		return nil, invalidArgument("beforeId must be positive")
	}
	logs, err := loadAdminAuditPage(ctx, p.BeforeID)
	if err != nil {
		return nil, err
	}
	return &AuditLogPage{Logs: logs}, nil
}
func loadAdminAuditLogs(ctx context.Context) ([]AdminAuditLog, error) {
	return loadAdminAuditPage(ctx, 0)
}
func loadAdminAuditPage(ctx context.Context, beforeID int64) ([]AdminAuditLog, error) {
	rows, err := db.Query(ctx, `
		SELECT
			admin_audit_log_id,
			action_cd,
			COALESCE(actor_email, ''),
			target_email,
			COALESCE(detail::text, '{}'),
			TO_CHAR(created_ts AT TIME ZONE 'Asia/Taipei', 'YYYY-MM-DD HH24:MI')
		FROM admin_audit_log
		WHERE ($1::bigint=0 OR admin_audit_log_id<$1)
 ORDER BY admin_audit_log_id DESC
		LIMIT 20
	`, beforeID)
	if err != nil {
		return nil, err
	}
	defer rows.Close()

	logs := make([]AdminAuditLog, 0)
	for rows.Next() {
		var log AdminAuditLog
		if err = rows.Scan(
			&log.ID,
			&log.Action,
			&log.ActorEmail,
			&log.TargetEmail,
			&log.Detail,
			&log.CreatedAt,
		); err != nil {
			return nil, err
		}
		log.ActionLabel = adminAuditActionLabel(log.Action)
		logs = append(logs, log)
	}
	return logs, rows.Err()
}

func normalizeAdminGoogleEmail(value string) (string, error) {
	email := strings.ToLower(strings.TrimSpace(value))
	if email == "" {
		return "", invalidArgument("googleEmail is required")
	}
	if len(email) > 254 || strings.ContainsAny(email, " \t\r\n<>") {
		return "", invalidArgument("googleEmail must be a valid email address")
	}
	parsed, err := mail.ParseAddress(email)
	if err != nil || parsed.Address != email {
		return "", invalidArgument("googleEmail must be a valid email address")
	}
	parts := strings.Split(email, "@")
	if len(parts) != 2 || parts[0] == "" || parts[1] == "" {
		return "", invalidArgument("googleEmail must be a valid email address")
	}
	return email, nil
}

func normalizeAdminRole(value string) (string, error) {
	role := strings.ToLower(strings.TrimSpace(value))
	if role == "" {
		return "operator", nil
	}
	switch role {
	case "viewer", "operator", "admin", "institution_staff":
		return role, nil
	default:
		return "", invalidArgument("role must be viewer, operator, admin, or institution_staff")
	}
}

func adminRoleLabel(role string) string {
	switch strings.ToLower(strings.TrimSpace(role)) {
	case "institution_staff":
		return "機構人員"
	case "viewer":
		return "檢視者"
	case "admin":
		return "系統管理員"
	default:
		return "營運管理員"
	}
}

func adminUserStatus(active bool) string {
	if active {
		return "啟用"
	}
	return "停用"
}

func adminAuditActionLabel(action string) string {
	switch strings.ToLower(strings.TrimSpace(action)) {
	case "review.updated":
		return "處理複查事項"
	case "game.status_updated":
		return "調整遊戲狀態"
	case "institution.saved":
		return "儲存機構資料"
	case "institution.assigned":
		return "更新機構歸屬"
	case "admin_user.created":
		return "新增後台使用者"
	case "admin_user.updated":
		return "更新後台使用者"
	default:
		return strings.TrimSpace(action)
	}
}
