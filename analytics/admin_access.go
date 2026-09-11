package analytics

import (
	"context"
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
	if _, err := requireAdminCookieHeader(p.Cookie); err != nil {
		return nil, unauthenticated("admin login required")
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
	session, err := requireAdminCookieHeader(p.Cookie)
	if err != nil {
		return nil, unauthenticated("admin login required")
	}
	email, err := normalizeAdminGoogleEmail(p.GoogleEmail)
	if err != nil {
		return nil, err
	}
	role, err := normalizeAdminRole(p.Role)
	if err != nil {
		return nil, err
	}
	displayName := cleanText(p.DisplayName, 60)
	actorEmail := session.Email

	tx, err := db.Begin(ctx)
	if err != nil {
		return nil, err
	}
	defer tx.Rollback()

	var user AdminUser
	var created bool
	err = tx.QueryRow(ctx, `
		INSERT INTO admin_user (google_email, email_norm, display_name, role_cd, is_active)
		VALUES ($1, $1, $2, $3, TRUE)
		ON CONFLICT (email_norm) DO UPDATE SET
			google_email = EXCLUDED.google_email,
			display_name = EXCLUDED.display_name,
			role_cd = EXCLUDED.role_cd,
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
	`, email, displayName, role).Scan(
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
	user.RoleLabel = adminRoleLabel(user.Role)
	user.Status = adminUserStatus(user.Active)

	action := "admin_user.updated"
	if created {
		action = "admin_user.created"
	}
	if _, err = tx.Exec(ctx, `
		INSERT INTO admin_audit_log (action_cd, actor_email, target_email, detail)
		VALUES ($1, $2, $3, jsonb_build_object('role', $4::text, 'displayName', $5::text))
	`, action, actorEmail, email, role, displayName); err != nil {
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
			TO_CHAR(updated_ts AT TIME ZONE 'Asia/Taipei', 'YYYY-MM-DD HH24:MI')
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
		); err != nil {
			return nil, err
		}
		user.RoleLabel = adminRoleLabel(user.Role)
		user.Status = adminUserStatus(user.Active)
		users = append(users, user)
	}
	return users, rows.Err()
}

func loadAdminAuditLogs(ctx context.Context) ([]AdminAuditLog, error) {
	rows, err := db.Query(ctx, `
		SELECT
			admin_audit_log_id,
			action_cd,
			COALESCE(actor_email, ''),
			target_email,
			COALESCE(detail::text, '{}'),
			TO_CHAR(created_ts AT TIME ZONE 'Asia/Taipei', 'YYYY-MM-DD HH24:MI')
		FROM admin_audit_log
		ORDER BY created_ts DESC, admin_audit_log_id DESC
		LIMIT 20
	`)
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
	case "viewer", "operator", "admin":
		return role, nil
	default:
		return "", invalidArgument("role must be viewer, operator, or admin")
	}
}

func adminRoleLabel(role string) string {
	switch strings.ToLower(strings.TrimSpace(role)) {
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
