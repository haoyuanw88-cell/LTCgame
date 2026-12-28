package analytics

import (
	"context"
	"errors"
	"fmt"
	"strconv"
	"strings"
	"unicode/utf8"

	"encore.dev/beta/errs"
	"encore.dev/storage/sqldb"
	"encore.dev/storage/sqldb/sqlerr"
)

type Institution struct {
	ID          int64  `json:"id"`
	Code        string `json:"code"`
	Name        string `json:"name"`
	Address     string `json:"address"`
	ContactName string `json:"contactName"`
	Notes       string `json:"notes"`
	Active      bool   `json:"active"`
	PlayerCount int    `json:"playerCount"`
	StaffCount  int    `json:"staffCount"`
}
type SaveInstitutionRequest struct {
	Cookie      string `header:"Cookie"`
	ID          int64  `json:"id"`
	Code        string `json:"code"`
	Name        string `json:"name"`
	Address     string `json:"address"`
	ContactName string `json:"contactName"`
	Notes       string `json:"notes"`
	Active      bool   `json:"active"`
}
type InstitutionMember struct {
	ID            string `json:"id"`
	Label         string `json:"label"`
	Role          string `json:"role"`
	InstitutionID int64  `json:"institutionId"`
}
type InstitutionsResponse struct {
	Institutions []Institution       `json:"institutions"`
	Players      []InstitutionMember `json:"players"`
	Staff        []InstitutionMember `json:"staff"`
}
type AssignInstitutionRequest struct {
	Cookie        string `header:"Cookie"`
	Kind          string `json:"kind"`
	MemberID      string `json:"memberId"`
	InstitutionID int64  `json:"institutionId"`
}
type InstitutionSaved struct {
	ID int64 `json:"id"`
}

//encore:api public method=GET path=/api/v1/admin/institutions
func GetInstitutions(ctx context.Context, p *DashboardAuthParams) (*InstitutionsResponse, error) {
	if p == nil {
		return nil, unauthenticated("admin login required")
	}
	permissions, err := requireAdminPermissions(ctx, p.Cookie)
	if err != nil {
		return nil, err
	}
	var scope int64
	if permissions.Role == "institution_staff" {
		scope = permissions.InstitutionID
	}
	result := &InstitutionsResponse{Institutions: []Institution{}, Players: []InstitutionMember{}, Staff: []InstitutionMember{}}
	rows, err := db.Query(ctx, `SELECT i.institution_id, i.code, i.name, i.address, i.contact_name, i.notes, i.is_active,
 (SELECT COUNT(*) FROM player p WHERE p.institution_id=i.institution_id),
 (SELECT COUNT(*) FROM admin_user u WHERE u.institution_id=i.institution_id)
 FROM institution i WHERE ($1::bigint=0 OR i.institution_id=$1) ORDER BY i.is_active DESC, i.code`, scope)
	if err != nil {
		return nil, err
	}
	defer rows.Close()
	for rows.Next() {
		var i Institution
		if err := rows.Scan(&i.ID, &i.Code, &i.Name, &i.Address, &i.ContactName, &i.Notes, &i.Active, &i.PlayerCount, &i.StaffCount); err != nil {
			return nil, err
		}
		result.Institutions = append(result.Institutions, i)
	}
	if err := rows.Err(); err != nil {
		return nil, err
	}
	rows.Close()
	if !permissions.QueryPlayers {
		return result, nil
	}
	players, err := db.Query(ctx, `SELECT TRIM(p_id), COALESCE(institution_id,0) FROM player WHERE ($1::bigint=0 OR institution_id=$1) ORDER BY p_id`, scope)
	if err != nil {
		return nil, err
	}
	defer players.Close()
	for players.Next() {
		var m InstitutionMember
		if err := players.Scan(&m.ID, &m.InstitutionID); err != nil {
			return nil, err
		}
		m.Label = m.ID
		result.Players = append(result.Players, m)
	}
	if err := players.Err(); err != nil {
		return nil, err
	}
	players.Close()
	if !permissions.ManageUsers {
		return result, nil
	}
	staff, err := db.Query(ctx, `SELECT admin_user_id::text, COALESCE(NULLIF(display_name,'') || ' · ','') || google_email, role_cd, COALESCE(institution_id,0) FROM admin_user ORDER BY email_norm`)
	if err != nil {
		return nil, err
	}
	defer staff.Close()
	for staff.Next() {
		var m InstitutionMember
		if err := staff.Scan(&m.ID, &m.Label, &m.Role, &m.InstitutionID); err != nil {
			return nil, err
		}
		m.Role = adminRoleLabel(m.Role)
		result.Staff = append(result.Staff, m)
	}
	return result, staff.Err()
}

func validateInstitution(p *SaveInstitutionRequest) error {
	p.Code = strings.ToUpper(strings.TrimSpace(p.Code))
	p.Name = strings.TrimSpace(p.Name)
	p.Address = strings.TrimSpace(p.Address)
	p.ContactName = strings.TrimSpace(p.ContactName)
	p.Notes = strings.TrimSpace(p.Notes)
	if p.ID < 0 || p.Code == "" || p.Name == "" {
		return invalidArgument("請填寫機構代碼與名稱")
	}
	for _, c := range p.Code {
		if !(c >= 'A' && c <= 'Z' || c >= '0' && c <= '9' || c == '-' || c == '_') {
			return invalidArgument("機構代碼限英文字母、數字、連字號與底線")
		}
	}
	for _, f := range []struct {
		value string
		limit int
	}{{p.Code, 32}, {p.Name, 120}, {p.Address, 300}, {p.ContactName, 80}, {p.Notes, 2000}} {
		if utf8.RuneCountInString(f.value) > f.limit {
			return invalidArgument("欄位長度超過限制")
		}
	}
	return nil
}

//encore:api public method=POST path=/api/v1/admin/institutions
func SaveInstitution(ctx context.Context, p *SaveInstitutionRequest) (*InstitutionSaved, error) {
	if p == nil {
		return nil, invalidArgument("request body is required")
	}
	session, err := requireAdminPermissions(ctx, p.Cookie)
	if err != nil {
		return nil, err
	}
	if !session.ManageInstitutions {
		return nil, denied("此角色不可修改機構或歸屬")
	}
	if err = validateInstitution(p); err != nil {
		return nil, err
	}
	tx, err := db.Begin(ctx)
	if err != nil {
		return nil, err
	}
	defer tx.Rollback()
	var id int64
	if p.ID == 0 {
		err = tx.QueryRow(ctx, `INSERT INTO institution(code,name,address,contact_name,notes,is_active) VALUES($1,$2,$3,$4,$5,$6) RETURNING institution_id`, p.Code, p.Name, p.Address, p.ContactName, p.Notes, p.Active).Scan(&id)
	} else {
		err = tx.QueryRow(ctx, `UPDATE institution SET code=$1,name=$2,address=$3,contact_name=$4,notes=$5,is_active=$6,updated_ts=NOW() WHERE institution_id=$7 RETURNING institution_id`, p.Code, p.Name, p.Address, p.ContactName, p.Notes, p.Active, p.ID).Scan(&id)
	}
	if errors.Is(err, sqldb.ErrNoRows) {
		return nil, &errs.Error{Code: errs.NotFound, Message: "找不到機構"}
	}
	if err != nil {
		if sqldb.ErrCode(err) == sqlerr.UniqueViolation {
			return nil, &errs.Error{Code: errs.AlreadyExists, Message: "機構代碼已存在"}
		}
		return nil, err
	}
	_, err = tx.Exec(ctx, `INSERT INTO admin_audit_log(action_cd,actor_email,target_email,detail) VALUES('institution.saved',$1,$2,jsonb_build_object('institutionId',$3::bigint,'name',$4::text))`, session.Email, p.Code, id, p.Name)
	if err != nil {
		return nil, err
	}
	if err = tx.Commit(); err != nil {
		return nil, err
	}
	return &InstitutionSaved{ID: id}, nil
}

//encore:api public method=POST path=/api/v1/admin/institution-membership
func AssignInstitution(ctx context.Context, p *AssignInstitutionRequest) (*InstitutionSaved, error) {
	if p == nil {
		return nil, invalidArgument("request body is required")
	}
	session, err := requireAdminPermissions(ctx, p.Cookie)
	if err != nil {
		return nil, err
	}
	if !session.ManageInstitutions {
		return nil, denied("此角色不可修改機構或歸屬")
	}
	if p.Kind == "staff" && !session.ManageRoles {
		return nil, denied("只有系統管理員可變更人員歸屬")
	}
	if p.InstitutionID < 0 {
		return nil, invalidArgument("invalid institution")
	}
	p.MemberID = strings.TrimSpace(p.MemberID)
	if p.Kind != "player" && p.Kind != "staff" {
		return nil, invalidArgument("invalid member kind")
	}
	if p.Kind == "player" && !validPlayerID(p.MemberID) {
		return nil, invalidArgument("invalid player ID")
	}
	if p.Kind == "staff" {
		id, e := strconv.ParseInt(p.MemberID, 10, 64)
		if e != nil || id <= 0 {
			return nil, invalidArgument("invalid staff ID")
		}
	}
	tx, err := db.Begin(ctx)
	if err != nil {
		return nil, err
	}
	defer tx.Rollback()
	if p.InstitutionID > 0 {
		var active bool
		err = tx.QueryRow(ctx, `SELECT is_active FROM institution WHERE institution_id=$1 FOR SHARE`, p.InstitutionID).Scan(&active)
		if errors.Is(err, sqldb.ErrNoRows) {
			return nil, &errs.Error{Code: errs.NotFound, Message: "找不到機構"}
		}
		if err != nil {
			return nil, err
		}
		if !active {
			return nil, invalidArgument("停用機構不可新增歸屬，請先啟用機構")
		}
	}
	query := `UPDATE player SET institution_id=NULLIF($1,0) WHERE p_id=$2 RETURNING TRIM(p_id)`
	if p.Kind == "staff" {
		query = `UPDATE admin_user SET institution_id=NULLIF($1,0),updated_ts=NOW() WHERE admin_user_id=$2::bigint RETURNING admin_user_id::text`
	}
	if p.Kind == "staff" && p.InstitutionID == 0 {
		var role string
		if err = tx.QueryRow(ctx, `SELECT role_cd FROM admin_user WHERE admin_user_id=$1::bigint FOR UPDATE`, p.MemberID).Scan(&role); err != nil {
			return nil, err
		}
		if role == "institution_staff" {
			return nil, invalidArgument("機構人員不可解除機構歸屬，請先變更角色")
		}
	}
	var member string
	if err = tx.QueryRow(ctx, query, p.InstitutionID, p.MemberID).Scan(&member); err != nil {
		if errors.Is(err, sqldb.ErrNoRows) {
			return nil, &errs.Error{Code: errs.NotFound, Message: "找不到個案或人員"}
		}
		return nil, err
	}
	_, err = tx.Exec(ctx, `INSERT INTO admin_audit_log(action_cd,actor_email,target_email,detail) VALUES('institution.assigned',$1,$2,jsonb_build_object('institutionId',$3::bigint,'kind',$4::text))`, session.Email, member, p.InstitutionID, p.Kind)
	if err != nil {
		return nil, err
	}
	if err = tx.Commit(); err != nil {
		return nil, err
	}
	return &InstitutionSaved{ID: p.InstitutionID}, nil
}

type institutionScopeKey struct{}
type verifiedEvidenceKey struct{}

func withInstitutionScope(ctx context.Context, raw string) (context.Context, error) {
	var id int64
	if raw == "unassigned" {
		id = -1
	} else if raw != "" {
		var err error
		id, err = strconv.ParseInt(raw, 10, 64)
		if err != nil || id <= 0 {
			return nil, invalidArgument("invalid institution filter")
		}
		var found bool
		if err = db.QueryRow(ctx, `SELECT EXISTS(SELECT 1 FROM institution WHERE institution_id=$1)`, id).Scan(&found); err != nil {
			return nil, err
		}
		if !found {
			return nil, &errs.Error{Code: errs.NotFound, Message: "找不到機構"}
		}
	}
	return context.WithValue(ctx, institutionScopeKey{}, id), nil
}

// Scope the source tables before aggregation and LIMIT, including nested trend
// queries. Only dashboard reads use this helper; gameplay writes are unchanged.
func scopedDashboardSQL(ctx context.Context, query string, args []interface{}) (string, []interface{}) {
	id, _ := ctx.Value(institutionScopeKey{}).(int64)
	dates, hasDates := ctx.Value(dashboardDateKey{}).(dashboardDates)
	verified, _ := ctx.Value(verifiedEvidenceKey{}).(bool)
	if id == 0 && !hasDates && !verified {
		return query, args
	}
	playerFilter, sessionFilter := "TRUE", "TRUE"
	if id != 0 {
		args = append(args, id)
		playerFilter = fmt.Sprintf("institution_id=$%d OR ($%d=-1 AND institution_id IS NULL)", len(args), len(args))
	}
	if hasDates {
		args = append(args, dates.start, dates.end)
		sessionFilter = fmt.Sprintf("s.done_dt >= $%d::date AND s.done_dt <= $%d::date", len(args)-1, len(args))
	}
	metricFilter := "TRUE"
	if verified {
		metricFilter = "m.evidence_source='verified' AND m.valid_yn=TRUE"
	}
	prefix := fmt.Sprintf(`WITH player AS (SELECT * FROM public.player WHERE %s),
 game_session AS (SELECT s.* FROM public.game_session s JOIN player p ON p.p_id=s.p_id WHERE %s),
 metric AS (SELECT m.* FROM public.metric m JOIN game_session s ON s.s_id=m.s_id WHERE %s) `, playerFilter, sessionFilter, metricFilter)
	query = strings.TrimSpace(query)
	if strings.HasPrefix(query, "WITH ") {
		query = ", " + strings.TrimPrefix(query, "WITH ")
	}
	return prefix + query, args
}
func dashboardQuery(ctx context.Context, query string, args ...interface{}) (*sqldb.Rows, error) {
	query, args = scopedDashboardSQL(ctx, query, args)
	return db.Query(ctx, query, args...)
}
func dashboardQueryRow(ctx context.Context, query string, args ...interface{}) *sqldb.Row {
	query, args = scopedDashboardSQL(ctx, query, args)
	return db.QueryRow(ctx, query, args...)
}
