package analytics

import (
	"context"
	"encore.dev/beta/errs"
	"encore.dev/storage/sqldb"
	"errors"
	"strconv"
)

type AdminPermissions struct {
	Email              string `json:"email"`
	Role               string `json:"role"`
	InstitutionID      int64  `json:"institutionId"`
	ManageUsers        bool   `json:"manageUsers"`
	ManageRoles        bool   `json:"manageRoles"`
	ManageInstitutions bool   `json:"manageInstitutions"`
	QueryPlayers       bool   `json:"queryPlayers"`
}

func denied(message string) error { return &errs.Error{Code: errs.PermissionDenied, Message: message} }

// Resolve authorization from the database on every request. Signed cookies carry
// identity only, so changes to roles, membership and active status take effect immediately.
func adminPermissionsForEmail(ctx context.Context, email string) (*AdminPermissions, error) {
	p := &AdminPermissions{Email: normalizeAdminEmail(email)}
	var active, institutionActive bool
	err := db.QueryRow(ctx, `SELECT u.role_cd,u.is_active,COALESCE(u.institution_id,0),COALESCE(i.is_active,FALSE)
 FROM admin_user u LEFT JOIN institution i ON i.institution_id=u.institution_id WHERE u.email_norm=$1`, p.Email).Scan(&p.Role, &active, &p.InstitutionID, &institutionActive)
	if errors.Is(err, sqldb.ErrNoRows) {
		// Bootstrap access applies only before an explicit account record exists.
		if !isAllowedAdminEmail(email) {
			return nil, denied("帳號未獲授權")
		}
		p.Role = "admin"
		active = true
	} else if err != nil {
		return nil, err
	}
	if !active {
		return nil, denied("帳號已停用")
	}
	switch p.Role {
	case "admin", "operator":
		p.QueryPlayers = true
		p.ManageUsers = true
		p.ManageInstitutions = true
		p.ManageRoles = p.Role == "admin"
	case "viewer":
	case "institution_staff":
		p.QueryPlayers = true
		if p.InstitutionID == 0 || !institutionActive {
			return nil, denied("機構人員需歸屬啟用中的機構，請聯絡系統管理員")
		}
	default:
		return nil, denied("未授權的角色")
	}
	return p, nil
}
func requireAdminPermissions(ctx context.Context, cookie string) (*AdminPermissions, error) {
	session, err := requireAdminCookieHeader(ctx, cookie)
	if err != nil {
		return nil, unauthenticated("admin login required")
	}
	return adminPermissionsForEmail(ctx, session.Email)
}
func requirePlayerQueryPermission(ctx context.Context, cookie string) error {
	p, err := requireAdminPermissions(ctx, cookie)
	if err != nil {
		return err
	}
	if !p.QueryPlayers {
		return denied("此角色無權查詢玩家")
	}
	return nil
}

func authorizedDashboardScope(ctx context.Context, cookie, raw string) (context.Context, error) {
	p, err := requireAdminPermissions(ctx, cookie)
	if err != nil {
		return nil, err
	}
	if p.Role == "institution_staff" {
		own := strconv.FormatInt(p.InstitutionID, 10)
		if raw != "" && raw != own {
			return nil, denied("只能查看所屬機構的資料")
		}
		raw = own
	}
	return withInstitutionScope(ctx, raw)
}

//encore:api public method=GET path=/api/v1/admin/me
func GetAdminPermissions(ctx context.Context, p *DashboardAuthParams) (*AdminPermissions, error) {
	if p == nil {
		return nil, unauthenticated("admin login required")
	}
	return requireAdminPermissions(ctx, p.Cookie)
}
