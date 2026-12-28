package analytics

import (
	"context"
	"database/sql"
	"errors"
	"fmt"
	"html/template"
	"net/http"
	"strings"
	"time"

	"encore.dev/beta/errs"
	"encore.dev/storage/sqldb"
)

// GetDashboardOverview returns the aggregate data used by the admin page.
// It intentionally exposes no player names, auth identifiers, or raw answers.
//
//encore:api public method=GET path=/api/v1/admin/overview
func GetDashboardOverview(ctx context.Context, p *DashboardAuthParams) (*DashboardOverview, error) {
	if p == nil {
		return nil, unauthenticated("admin login required")
	}
	ctx, scopeErr := authorizedDashboardScope(ctx, p.Cookie, p.InstitutionID)
	if scopeErr != nil {
		return nil, scopeErr
	}
	return loadDashboardOverview(ctx)
}

// GetAdminPlayerSummary returns one player's admin-safe summary for the dashboard.
// It does not expose auth identifiers, player names, or raw trial answers.
//
//encore:api public method=GET path=/api/v1/admin/player
func GetAdminPlayerSummary(ctx context.Context, p *AdminPlayerLookupParams) (*AdminPlayerSummary, error) {
	if p == nil {
		return nil, invalidArgument("playerID is required")
	}
	if err := requirePlayerQueryPermission(ctx, p.Cookie); err != nil {
		return nil, err
	}
	playerID := strings.ToUpper(strings.TrimSpace(p.PlayerID))
	if !validPlayerID(playerID) {
		return nil, invalidArgument("playerID must use the P000000 format")
	}
	ctx, scopeErr := authorizedDashboardScope(ctx, p.Cookie, p.InstitutionID)
	if scopeErr != nil {
		return nil, scopeErr
	}
	return loadAdminPlayerSummary(ctx, playerID)
}

// ListAdminPlayerIDs returns player codes available for dashboard lookup.
//
//encore:api public method=GET path=/api/v1/admin/player-ids
func ListAdminPlayerIDs(ctx context.Context, p *DashboardAuthParams) (*AdminPlayerIDsResponse, error) {
	if p == nil {
		return nil, unauthenticated("admin login required")
	}
	if err := requirePlayerQueryPermission(ctx, p.Cookie); err != nil {
		return nil, err
	}
	ctx, scopeErr := authorizedDashboardScope(ctx, p.Cookie, p.InstitutionID)
	if scopeErr != nil {
		return nil, scopeErr
	}
	playerIDs, err := loadAdminPlayerIDs(ctx)
	if err != nil {
		return nil, err
	}
	return &AdminPlayerIDsResponse{
		GeneratedAtUTC: time.Now().UTC().Format(time.RFC3339),
		PlayerIDs:      playerIDs,
	}, nil
}

func loadDashboardOverview(ctx context.Context) (*DashboardOverview, error) {
	overview := &DashboardOverview{
		GeneratedAtUTC:    time.Now().UTC().Format(time.RFC3339),
		CognitiveAverages: make([]DomainAverage, 0),
		AgeGroupAverages:  make([]AgeGroupAverage, 0),
		AgeGroupDomains:   make([]AgeGroupDomainAverages, 0),
		WeeklyTrend:       make([]DashboardTrendPoint, 0),
		Tasks:             make([]DashboardTask, 0),
		Games:             make([]DashboardGameStatus, 0),
		RecentSessions:    make([]DashboardRecentSession, 0),
	}
	if err := dashboardQueryRow(ctx, `
		SELECT
			COUNT(*) FILTER (WHERE last_seen_ts >= NOW() - INTERVAL '5 minutes'),
			COUNT(*)
		FROM player
	`).Scan(&overview.OnlineUsers, &overview.TotalPlayers); err != nil {
		return nil, err
	}
	if err := dashboardQueryRow(ctx, `
		SELECT
			COUNT(*),
			COUNT(*) FILTER (WHERE done_dt = CURRENT_DATE)
		FROM game_session
	`).Scan(&overview.CompletedSessions, &overview.TodaySessions); err != nil {
		return nil, err
	}
	if err := dashboardQueryRow(ctx, `
		SELECT COUNT(c.done_dt),
			COUNT(*) FILTER (WHERE c.done_dt = (NOW() AT TIME ZONE 'Asia/Taipei')::date)
		FROM challenge_run c JOIN player p ON p.p_id = c.p_id
	`).Scan(&overview.ChallengeRuns, &overview.TodayChallenges); err != nil {
		return nil, err
	}
	if err := dashboardQueryRow(ctx, `
		SELECT
			COALESCE(ROUND(AVG(m_val))::int, 0),
			COALESCE(ROUND((100.0 * COUNT(*) FILTER (WHERE valid_yn = TRUE) / NULLIF(COUNT(*), 0))::numeric, 1)::float8, 0)
		FROM metric
		WHERE metric_cd = 'TPI'
	`).Scan(&overview.AverageScore, &overview.CompletionRate); err != nil {
		return nil, err
	}

	if err := dashboardQueryRow(ctx, `SELECT COUNT(*) FILTER (WHERE NOT COALESCE(r.resolved,FALSE) AND q.score<60), COUNT(*) FILTER (WHERE r.resolved=TRUE)
 FROM (SELECT s.s_id, ROUND(AVG(m.m_val)) AS score FROM game_session s LEFT JOIN metric m ON m.s_id=s.s_id AND m.metric_cd='TPI' AND m.evidence_source='verified' AND m.valid_yn GROUP BY s.s_id) q
 LEFT JOIN admin_review_task r ON r.s_id=q.s_id`).Scan(&overview.ActiveAlerts, &overview.ResolvedAlerts); err != nil {
		return nil, err
	}
	var err error
	overview.CognitiveAverages, err = loadDomainAverages(ctx)
	if err != nil {
		return nil, err
	}
	overview.AgeGroupAverages, err = loadAgeGroupAverages(ctx)
	if err != nil {
		return nil, err
	}
	overview.AgeGroupDomains, err = loadAgeGroupDomainAverages(ctx)
	if err != nil {
		return nil, err
	}
	overview.WeeklyTrend, err = loadWeeklyTrend(ctx)
	if err != nil {
		return nil, err
	}
	overview.ResolvedTasks, err = loadDashboardTaskList(ctx, true)
	if err != nil {
		return nil, err
	}
	overview.Tasks, err = loadDashboardTasks(ctx)
	if err != nil {
		return nil, err
	}
	overview.Games, err = loadGameStatuses(ctx)
	if err != nil {
		return nil, err
	}
	overview.RecentSessions, err = loadRecentSessions(ctx)
	if err != nil {
		return nil, err
	}
	return overview, nil
}

func loadAdminPlayerIDs(ctx context.Context) ([]string, error) {
	rows, err := dashboardQuery(ctx, `
		SELECT TRIM(p_id)
		FROM player
		ORDER BY p_id ASC
	`)
	if err != nil {
		return nil, err
	}
	defer rows.Close()

	playerIDs := make([]string, 0)
	for rows.Next() {
		var playerID string
		if err = rows.Scan(&playerID); err != nil {
			return nil, err
		}
		playerID = strings.TrimSpace(playerID)
		if validPlayerID(playerID) {
			playerIDs = append(playerIDs, playerID)
		}
	}
	return playerIDs, rows.Err()
}

func loadAdminPlayerSummary(ctx context.Context, playerID string) (*AdminPlayerSummary, error) {
	var response AdminPlayerSummary
	var ageGroupCode, sexCode string
	if err := dashboardQueryRow(ctx, `
		SELECT
			TRIM(p.p_id),
			COALESCE(EXTRACT(YEAR FROM AGE(CURRENT_DATE, p.birth_dt))::int, 0),
			CASE
				WHEN p.birth_dt IS NULL THEN 'unknown'
				WHEN EXTRACT(YEAR FROM AGE(CURRENT_DATE, p.birth_dt)) <= 65 THEN 'under65'
				WHEN EXTRACT(YEAR FROM AGE(CURRENT_DATE, p.birth_dt)) <= 75 THEN '65_75'
				WHEN EXTRACT(YEAR FROM AGE(CURRENT_DATE, p.birth_dt)) <= 85 THEN '75_85'
				WHEN EXTRACT(YEAR FROM AGE(CURRENT_DATE, p.birth_dt)) <= 95 THEN '85_95'
				ELSE '95plus'
			END,
			COALESCE(TRIM(p.sex_cd), ''),
			COALESCE(p.edu_yrs, 0)::int,
			COALESCE(w.bal, 0)::int,
			COUNT(DISTINCT s.s_id)::int,
			COALESCE(ROUND(AVG(m.m_val)::numeric, 1)::float8, 0),
			(COUNT(m.m_id) FILTER (WHERE m.m_val < 60 AND m.evidence_source='verified' AND m.valid_yn))::int,
			TO_CHAR(p.create_dt, 'YYYY-MM-DD'),
			TO_CHAR(p.last_seen_ts AT TIME ZONE 'Asia/Taipei', 'YYYY-MM-DD HH24:MI'),
			COALESCE(TO_CHAR(MAX(s.done_dt), 'YYYY-MM-DD'), '')
		FROM player p
		LEFT JOIN wallet w ON w.p_id = p.p_id
		LEFT JOIN game_session s ON s.p_id = p.p_id
		LEFT JOIN metric m
			ON m.s_id = s.s_id
			AND m.metric_cd = 'TPI'
		WHERE p.p_id = $1
		GROUP BY p.p_id, p.birth_dt, p.sex_cd, p.edu_yrs, p.create_dt, p.last_seen_ts, w.bal
	`, playerID).Scan(
		&response.PlayerID,
		&response.Age,
		&ageGroupCode,
		&sexCode,
		&response.EducationYears,
		&response.WalletBalance,
		&response.SessionCount,
		&response.AverageScore,
		&response.AlertCount,
		&response.CreatedAt,
		&response.LastSeenAt,
		&response.LastPlayedAt,
	); err != nil {
		if errors.Is(err, sqldb.ErrNoRows) {
			return nil, &errs.Error{Code: errs.NotFound, Message: "player not found"}
		}
		return nil, err
	}
	response.AgeGroup = dashboardAgeGroupLabel(ageGroupCode)
	// The scoped player lookup above authorizes access. Challenge totals and
	// personal best are lifetime stats, independent of the cognitive date range.
	if err := db.QueryRow(ctx, `
		SELECT COUNT(done_dt), COALESCE(MAX(score), 0)
		FROM challenge_run WHERE p_id = $1
	`, playerID).Scan(&response.ChallengeRuns, &response.ChallengeBest); err != nil {
		return nil, err
	}
	response.Sex = dashboardSexLabel(sexCode)
	response.DomainAverages = make([]DomainAverage, 0)
	response.RecentSessions = make([]DashboardRecentSession, 0)

	var err error
	response.DomainAverages, err = loadPlayerDomainAverages(ctx, playerID)
	if err != nil {
		return nil, err
	}
	response.RecentSessions, err = loadPlayerRecentSessions(ctx, playerID)
	if err != nil {
		return nil, err
	}
	return &response, nil
}

func loadDomainAverages(ctx context.Context) ([]DomainAverage, error) {
	rows, err := dashboardQuery(ctx, `
		SELECT
			m.dmn_cd,
			ROUND(AVG(m.m_val)::numeric, 1)::float8,
			COUNT(*),
			BOOL_OR(m.m_val < 60)
		FROM metric m
		WHERE m.metric_cd = 'TPI'
		GROUP BY m.dmn_cd
		ORDER BY m.dmn_cd
	`)
	if err != nil {
		return nil, err
	}
	defer rows.Close()

	items := make([]DomainAverage, 0)
	for rows.Next() {
		var item DomainAverage
		if err = rows.Scan(&item.Domain, &item.AverageScore, &item.RecordCount, &item.HasInvalid); err != nil {
			return nil, err
		}
		item.Label = dashboardDomainLabel(item.Domain)
		item.Trend = "實際資料"
		item.Status = dashboardScoreStatus(item.AverageScore)
		items = append(items, item)
	}
	return items, rows.Err()
}

func loadPlayerDomainAverages(ctx context.Context, playerID string) ([]DomainAverage, error) {
	rows, err := dashboardQuery(ctx, `
		SELECT
			m.dmn_cd,
			ROUND(AVG(m.m_val)::numeric, 1)::float8,
			COUNT(*)::int,
			BOOL_OR(m.m_val < 60)
		FROM metric m
		JOIN game_session s ON s.s_id = m.s_id
		WHERE s.p_id = $1
		  AND m.metric_cd = 'TPI'
		GROUP BY m.dmn_cd
		ORDER BY m.dmn_cd
	`, playerID)
	if err != nil {
		return nil, err
	}
	defer rows.Close()

	items := make([]DomainAverage, 0)
	for rows.Next() {
		var item DomainAverage
		if err = rows.Scan(&item.Domain, &item.AverageScore, &item.RecordCount, &item.HasInvalid); err != nil {
			return nil, err
		}
		item.Label = dashboardDomainLabel(item.Domain)
		item.Trend = "玩家資料"
		item.Status = dashboardScoreStatus(item.AverageScore)
		items = append(items, item)
	}
	return items, rows.Err()
}

func loadAgeGroupAverages(ctx context.Context) ([]AgeGroupAverage, error) {
	rows, err := dashboardQuery(ctx, `
		WITH scored AS (
			SELECT
				CASE
					WHEN p.birth_dt IS NULL THEN 'unknown'
					WHEN EXTRACT(YEAR FROM AGE(CURRENT_DATE, p.birth_dt)) <= 65 THEN 'under65'
					WHEN EXTRACT(YEAR FROM AGE(CURRENT_DATE, p.birth_dt)) <= 75 THEN '65_75'
					WHEN EXTRACT(YEAR FROM AGE(CURRENT_DATE, p.birth_dt)) <= 85 THEN '75_85'
					WHEN EXTRACT(YEAR FROM AGE(CURRENT_DATE, p.birth_dt)) <= 95 THEN '85_95'
					ELSE '95plus'
				END AS age_group,
				CASE
					WHEN p.birth_dt IS NULL THEN 6
					WHEN EXTRACT(YEAR FROM AGE(CURRENT_DATE, p.birth_dt)) <= 65 THEN 1
					WHEN EXTRACT(YEAR FROM AGE(CURRENT_DATE, p.birth_dt)) <= 75 THEN 2
					WHEN EXTRACT(YEAR FROM AGE(CURRENT_DATE, p.birth_dt)) <= 85 THEN 3
					WHEN EXTRACT(YEAR FROM AGE(CURRENT_DATE, p.birth_dt)) <= 95 THEN 4
					ELSE 5
				END AS sort_order,
				m.m_val
			FROM metric m
			JOIN game_session s ON s.s_id = m.s_id
			JOIN player p ON p.p_id = s.p_id
			WHERE m.metric_cd = 'TPI'
		)
		SELECT
			age_group,
			ROUND(AVG(m_val)::numeric, 1)::float8,
			COUNT(*)::int
		FROM scored
		GROUP BY age_group, sort_order
		ORDER BY sort_order
	`)
	if err != nil {
		return nil, err
	}
	defer rows.Close()

	items := make([]AgeGroupAverage, 0)
	for rows.Next() {
		var item AgeGroupAverage
		if err = rows.Scan(&item.AgeGroup, &item.AverageScore, &item.RecordCount); err != nil {
			return nil, err
		}
		item.Label = dashboardAgeGroupLabel(item.AgeGroup)
		item.Status = dashboardScoreStatus(item.AverageScore)
		items = append(items, item)
	}
	return items, rows.Err()
}

func loadAgeGroupDomainAverages(ctx context.Context) ([]AgeGroupDomainAverages, error) {
	rows, err := dashboardQuery(ctx, `
		WITH scored AS (
			SELECT
				CASE
					WHEN p.birth_dt IS NULL THEN 'unknown'
					WHEN EXTRACT(YEAR FROM AGE(CURRENT_DATE, p.birth_dt)) <= 65 THEN 'under65'
					WHEN EXTRACT(YEAR FROM AGE(CURRENT_DATE, p.birth_dt)) <= 75 THEN '65_75'
					WHEN EXTRACT(YEAR FROM AGE(CURRENT_DATE, p.birth_dt)) <= 85 THEN '75_85'
					WHEN EXTRACT(YEAR FROM AGE(CURRENT_DATE, p.birth_dt)) <= 95 THEN '85_95'
					ELSE '95plus'
				END AS age_group,
				CASE
					WHEN p.birth_dt IS NULL THEN 6
					WHEN EXTRACT(YEAR FROM AGE(CURRENT_DATE, p.birth_dt)) <= 65 THEN 1
					WHEN EXTRACT(YEAR FROM AGE(CURRENT_DATE, p.birth_dt)) <= 75 THEN 2
					WHEN EXTRACT(YEAR FROM AGE(CURRENT_DATE, p.birth_dt)) <= 85 THEN 3
					WHEN EXTRACT(YEAR FROM AGE(CURRENT_DATE, p.birth_dt)) <= 95 THEN 4
					ELSE 5
				END AS sort_order,
				m.dmn_cd,
				m.m_val,
				m.valid_yn
			FROM metric m
			JOIN game_session s ON s.s_id = m.s_id
			JOIN player p ON p.p_id = s.p_id
			WHERE m.metric_cd = 'TPI'
		)
		SELECT
			age_group,
			dmn_cd,
			ROUND(AVG(m_val)::numeric, 1)::float8,
			COUNT(*)::int,
			BOOL_OR(m_val < 60)
		FROM scored
		GROUP BY age_group, sort_order, dmn_cd
		ORDER BY sort_order, dmn_cd
	`)
	if err != nil {
		return nil, err
	}
	defer rows.Close()

	groups := make([]AgeGroupDomainAverages, 0)
	groupIndex := make(map[string]int)
	for rows.Next() {
		var ageGroup, domain string
		var item DomainAverage
		if err = rows.Scan(&ageGroup, &domain, &item.AverageScore, &item.RecordCount, &item.HasInvalid); err != nil {
			return nil, err
		}
		index, exists := groupIndex[ageGroup]
		if !exists {
			index = len(groups)
			groupIndex[ageGroup] = index
			groups = append(groups, AgeGroupDomainAverages{
				AgeGroup:       ageGroup,
				Label:          dashboardAgeGroupLabel(ageGroup),
				DomainAverages: make([]DomainAverage, 0),
			})
		}
		item.Domain = domain
		item.Label = dashboardDomainLabel(domain)
		item.Trend = "年齡分布"
		item.Status = dashboardScoreStatus(item.AverageScore)
		groups[index].DomainAverages = append(groups[index].DomainAverages, item)
	}
	return groups, rows.Err()
}

func loadWeeklyTrend(ctx context.Context) ([]DashboardTrendPoint, error) {
	rows, err := dashboardQuery(ctx, `
		SELECT
			TO_CHAR(done_dt, 'MM/DD') AS label,
			session_count,
			score
		FROM (
			SELECT
				s.done_dt,
				COUNT(DISTINCT s.s_id)::int AS session_count,
				COALESCE(ROUND(AVG(m.m_val))::int, 0) AS score
			FROM game_session s
			LEFT JOIN metric m
				ON m.s_id = s.s_id
				AND m.metric_cd = 'TPI'
			GROUP BY s.done_dt
			ORDER BY s.done_dt DESC
			LIMIT 7
		) recent_days
		ORDER BY done_dt ASC
	`)
	if err != nil {
		return nil, err
	}
	defer rows.Close()

	points := make([]DashboardTrendPoint, 0)
	for rows.Next() {
		var point DashboardTrendPoint
		if err = rows.Scan(&point.Date, &point.Sessions, &point.Score); err != nil {
			return nil, err
		}
		points = append(points, point)
	}
	return points, rows.Err()
}

func loadDashboardTasks(ctx context.Context) ([]DashboardTask, error) {
	return loadDashboardTaskList(ctx, false)
}
func loadDashboardTaskList(ctx context.Context, resolved bool) ([]DashboardTask, error) {
	rows, err := dashboardQuery(ctx, `
		SELECT s.s_id, s.game_cd, MAX(m.dmn_cd), TRIM(s.p_id), ROUND(AVG(m.m_val))::int, TO_CHAR(s.done_dt,'YYYY-MM-DD'), COALESCE(r.owner_email,'未指派'), COALESCE(r.notes,''), COALESCE(TO_CHAR(r.updated_ts AT TIME ZONE 'Asia/Taipei','YYYY-MM-DD HH24:MI'),'')
		FROM metric m
		JOIN game_session s ON s.s_id = m.s_id
 LEFT JOIN admin_review_task r ON r.s_id=s.s_id
		WHERE m.metric_cd = 'TPI' AND COALESCE(r.resolved,FALSE)=$1
		  AND ($1 OR (m.evidence_source='verified' AND m.valid_yn))
		  GROUP BY s.s_id, s.game_cd, s.done_dt, s.p_id, r.owner_email, r.notes, r.updated_ts
 HAVING $1::boolean OR ROUND(AVG(m.m_val)) < 60
		ORDER BY CASE WHEN $1 THEN r.updated_ts END DESC, s.done_dt DESC, s.s_id ASC
		LIMIT CASE WHEN $1 THEN NULL ELSE 4 END
	`, resolved)
	if err != nil {
		return nil, err
	}
	defer rows.Close()

	tasks := make([]DashboardTask, 0)
	for rows.Next() {
		var sessionID, gameName, domain, playerID, date, owner, notes, processedAt string
		var score int
		if err = rows.Scan(&sessionID, &gameName, &domain, &playerID, &score, &date, &owner, &notes, &processedAt); err != nil {
			return nil, err
		}
		title := fmt.Sprintf("複查 %s 的 %s 指標", dashboardGameLabel(gameName), dashboardDomainLabel(domain))
		priority := "高"
		status := "需複查"
		if resolved {
			status = "已處理"
		}
		tasks = append(tasks, DashboardTask{
			ID:        "T-" + shortDashboardID(sessionID),
			Title:     title,
			Owner:     owner,
			SessionID: strings.TrimSpace(sessionID), PlayerID: playerID, Score: score, Notes: notes, ProcessedAt: processedAt,
			Priority: priority,
			Due:      date,
			Status:   status,
		})
	}
	if err = rows.Err(); err != nil {
		return nil, err
	}
	return tasks, nil
}

func loadGameStatuses(ctx context.Context) ([]DashboardGameStatus, error) {
	rows, err := dashboardQuery(ctx, `
		WITH played_dates AS (
			SELECT game_cd, done_dt,
				DENSE_RANK() OVER (PARTITION BY game_cd ORDER BY done_dt DESC) AS date_rank
			FROM game_session
			WHERE done_dt <= (CURRENT_TIMESTAMP AT TIME ZONE 'Asia/Taipei')::date
			GROUP BY game_cd, done_dt
		)
		SELECT
			s.game_cd,
			COUNT(DISTINCT s.s_id)::int AS sessions,
			COALESCE(ROUND((100.0 * COUNT(m.m_id) FILTER (WHERE m.valid_yn = TRUE) / NULLIF(COUNT(m.m_id), 0))::numeric)::int, 0) AS valid_rate,
			AVG(m.m_val) FILTER (WHERE d.date_rank <= 30) AS recent_average,
			COALESCE(MAX(m.dmn_cd), 'UNK') AS domain
		FROM game_session s
		LEFT JOIN played_dates d ON d.game_cd = s.game_cd AND d.done_dt = s.done_dt
		LEFT JOIN metric m
			ON m.s_id = s.s_id
			AND m.metric_cd = 'TPI'
		GROUP BY s.game_cd
		ORDER BY sessions DESC, s.game_cd ASC
	`)
	if err != nil {
		return nil, err
	}
	defer rows.Close()

	games := make([]DashboardGameStatus, 0)
	for rows.Next() {
		var gameName, domain string
		var sessions, validRate int
		var average sql.NullFloat64
		if err = rows.Scan(&gameName, &sessions, &validRate, &average, &domain); err != nil {
			return nil, err
		}
		status := "資料不足"
		var recentAverage *float64
		if average.Valid {
			recentAverage = &average.Float64
			status = "正常"
			if average.Float64 < 60 {
				status = "需調整"
			}
		}
		nextAction := dashboardGameNextAction(gameName, status == "需調整")
		if !average.Valid {
			nextAction = "最近 30 個遊玩日期內尚無分數"
		}
		games = append(games, DashboardGameStatus{
			ID:             gameName,
			Name:           dashboardGameLabel(gameName),
			Domain:         dashboardDomainLabel(domain),
			Sessions:       sessions,
			CompletionRate: validRate,
			RecentAverage:  recentAverage,
			Status:         status,
			NextAction:     nextAction,
		})
	}
	return games, rows.Err()
}

func dashboardGameNextAction(gameName string, needsAdjustment bool) string {
	if !needsAdjustment {
		return "維持追蹤"
	}

	switch strings.ToUpper(strings.TrimSpace(gameName)) {
	case "PIP", "PIPE_CONNECTION", "PIPE_PUZZLE":
		return "減少管線段數，增加旋轉提示與成功判定檢查"
	case "STP", "STROOP_COLOR_MATCH", "STROOP_COLOR":
		return "放慢題目切換，先用 2 色版本降低干擾"
	case "SUP", "SUPERMARKET_SHOPPING", "SUPERMARKET":
		return "清單先降到 1-2 項，加入貨架分類提示"
	case "CRD", "CARD_MEMORY_BATTLE", "MEMORY_CARDS":
		return "減少卡片數，延長翻牌記憶時間"
	case "ORD", "NUMBER_ORDER", "TRAIL_MAKING":
		return "減少數字節點，放大按鈕與路徑提示"
	case "SUM", "NUMBER_SUM":
		return "降低數字範圍，增加步驟提示"
	case "GOP", "GOPHER_REACTION", "BODY_WHACK_A_MOLE":
		return "放慢出現速度，放大目標點擊範圍"
	case "QIZ", "TRUE_FALSE_LIFE_QUIZ", "LIFE_QUIZ":
		return "簡化題目文字，補上生活情境提示"
	case "VPT", "VIRTUAL_PET":
		return "減少同時任務，加入下一步提醒"
	default:
		return "降低難度，檢查提示、時間與有效資料判定"
	}
}

func loadRecentSessions(ctx context.Context) ([]DashboardRecentSession, error) {
	rows, err := dashboardQuery(ctx, `
		SELECT
			s.p_id,
			s.game_cd,
			COALESCE(ROUND(AVG(m.m_val))::int, 0) AS score,
			s.dur_ms,
			TO_CHAR(s.done_dt, 'MM/DD') AS played_at,
			COALESCE(ROUND(AVG(m.m_val)) < 60, FALSE) AS has_alert
		FROM game_session s
		LEFT JOIN metric m
			ON m.s_id = s.s_id
			AND m.metric_cd = 'TPI'
		GROUP BY s.s_id, s.p_id, s.game_cd, s.dur_ms, s.done_dt
		ORDER BY s.done_dt DESC, s.s_id DESC
		LIMIT 6
	`)
	if err != nil {
		return nil, err
	}
	defer rows.Close()

	sessions := make([]DashboardRecentSession, 0)
	for rows.Next() {
		var score, durationMS int
		var playerID string
		var gameName, playedAt string
		var hasAlert bool
		if err = rows.Scan(&playerID, &gameName, &score, &durationMS, &playedAt, &hasAlert); err != nil {
			return nil, err
		}
		status := "完成"
		if hasAlert {
			status = "需複查"
		}
		sessions = append(sessions, DashboardRecentSession{
			PlayerID: strings.TrimSpace(playerID),
			Game:     dashboardGameLabel(gameName),
			Score:    score,
			Duration: formatDashboardDuration(durationMS),
			PlayedAt: playedAt,
			Status:   status,
		})
	}
	return sessions, rows.Err()
}

func loadPlayerRecentSessions(ctx context.Context, playerID string) ([]DashboardRecentSession, error) {
	rows, err := dashboardQuery(ctx, `
		SELECT
			s.p_id,
			s.game_cd,
			COALESCE(ROUND(AVG(m.m_val))::int, 0) AS score,
			s.dur_ms,
			TO_CHAR(s.done_dt, 'MM/DD') AS played_at,
			COALESCE(ROUND(AVG(m.m_val)) < 60, FALSE) AS has_alert
		FROM game_session s
		LEFT JOIN metric m
			ON m.s_id = s.s_id
			AND m.metric_cd = 'TPI'
		WHERE s.p_id = $1
		GROUP BY s.s_id, s.p_id, s.game_cd, s.dur_ms, s.done_dt
		ORDER BY s.done_dt DESC, s.s_id DESC
		LIMIT 6
	`, playerID)
	if err != nil {
		return nil, err
	}
	defer rows.Close()

	sessions := make([]DashboardRecentSession, 0)
	for rows.Next() {
		var score, durationMS int
		var sessionPlayerID string
		var gameName, playedAt string
		var hasAlert bool
		if err = rows.Scan(&sessionPlayerID, &gameName, &score, &durationMS, &playedAt, &hasAlert); err != nil {
			return nil, err
		}
		status := "完成"
		if hasAlert {
			status = "需複查"
		}
		sessions = append(sessions, DashboardRecentSession{
			PlayerID: strings.TrimSpace(sessionPlayerID),
			Game:     dashboardGameLabel(gameName),
			Score:    score,
			Duration: formatDashboardDuration(durationMS),
			PlayedAt: playedAt,
			Status:   status,
		})
	}
	return sessions, rows.Err()
}

func dashboardDomainLabel(domain string) string {
	switch strings.ToUpper(strings.TrimSpace(domain)) {
	case "ATT", "ATTENTION_INHIBITION":
		return "注意力與抑制控制"
	case "SPD", "PROCESSING_SPEED":
		return "處理速度"
	case "EXE", "EXECUTIVE_REASONING", "EXECUTIVE_FUNCTION":
		return "執行功能"
	case "MEM", "MEMORY":
		return "記憶與日常任務"
	case "VWM", "VISUAL_WORKING_MEMORY":
		return "視覺工作記憶"
	case "VSP", "VISUOSPATIAL_PLANNING":
		return "視覺空間規劃"
	case "EPM", "EPISODIC_MEMORY":
		return "情節記憶"
	case "LNG", "LANGUAGE":
		return "語言能力"
	case "ORI", "ORIENTATION":
		return "定向能力"
	case "SPR", "SPATIAL_REASONING":
		return "空間推理"
	case "MOT", "MOTOR_COORDINATION":
		return "動作協調"
	case "WEL", "WELLBEING":
		return "參與與情緒回饋"
	case "UNK", "UNKNOWN", "":
		return "未分類"
	default:
		return strings.ReplaceAll(domain, "_", " ")
	}
}

func dashboardSexLabel(sex string) string {
	switch strings.ToUpper(strings.TrimSpace(sex)) {
	case "M":
		return "男"
	case "F":
		return "女"
	case "X":
		return "其他"
	case "N", "":
		return "未填"
	default:
		return strings.TrimSpace(sex)
	}
}

func dashboardAgeGroupLabel(ageGroup string) string {
	switch strings.ToLower(strings.TrimSpace(ageGroup)) {
	case "under65":
		return "65 歲以下"
	case "65_75":
		return "65～75 歲"
	case "75_85":
		return "75～85 歲"
	case "85_95":
		return "85～95 歲"
	case "95plus":
		return "95 歲以上"
	case "unknown", "":
		return "未填年齡"
	default:
		return strings.ReplaceAll(ageGroup, "_", "-")
	}
}

func dashboardGameLabel(gameName string) string {
	switch strings.ToUpper(strings.TrimSpace(gameName)) {
	case "STP", "STROOP_COLOR_MATCH", "STROOP_COLOR":
		return "顏色文字判斷"
	case "ORD", "NUMBER_ORDER", "TRAIL_MAKING":
		return "數字由小到大"
	case "SUM", "NUMBER_SUM":
		return "數字加總"
	case "GOP", "GOPHER_REACTION", "BODY_WHACK_A_MOLE":
		return "動作打地鼠"
	case "CRD", "CARD_MEMORY_BATTLE", "MEMORY_CARDS":
		return "翻牌記憶"
	case "PIP", "PIPE_CONNECTION", "PIPE_PUZZLE":
		return "旋轉接水管"
	case "QIZ", "TRUE_FALSE_LIFE_QUIZ", "LIFE_QUIZ":
		return "生活常識判斷"
	case "SUP", "SUPERMARKET_SHOPPING", "SUPERMARKET":
		return "超市購物"
	case "VPT", "VIRTUAL_PET":
		return "虛擬寵物"
	default:
		return strings.ReplaceAll(gameName, "_", " ")
	}
}

func dashboardScoreStatus(score float64) string {
	switch {
	case score < 60:
		return "高風險"
	case score < 75:
		return "整體偏低"
	default:
		return "表現良好"
	}
}

func shortDashboardID(value string) string {
	value = strings.TrimSpace(value)
	if len(value) <= 6 {
		return strings.ToUpper(value)
	}
	return strings.ToUpper(value[len(value)-6:])
}

func formatDashboardDuration(value int) string {
	if value <= 0 {
		return "-"
	}
	totalSeconds := value / 1000
	minutes := totalSeconds / 60
	seconds := totalSeconds % 60
	if minutes == 0 {
		return fmt.Sprintf("%d秒", seconds)
	}
	return fmt.Sprintf("%d分%02d秒", minutes, seconds)
}

// Dashboard serves a no-build, same-origin dashboard for the graduation demo.
//
//encore:api public raw method=GET path=/admin/dashboard
func Dashboard(w http.ResponseWriter, req *http.Request) {
	session, err := adminSessionFromRequest(req)
	if err != nil {
		http.Redirect(w, req, "/admin/login", http.StatusSeeOther)
		return
	}
	if _, err := adminPermissionsForEmail(req.Context(), session.Email); err != nil {
		setAdminSecurityHeaders(w, false)
		http.Error(w, "帳號或機構未獲授權，請聯絡系統管理員", http.StatusForbidden)
		return
	}
	w.Header().Set("Content-Type", "text/html; charset=utf-8")
	setAdminSecurityHeaders(w, false)
	w.Header().Set("Content-Security-Policy", "default-src 'self'; style-src 'unsafe-inline'; script-src 'unsafe-inline'; connect-src 'self' http://127.0.0.1:11435; frame-ancestors 'none'; base-uri 'none'")
	if err := dashboardTemplate.Execute(w, DashboardPageData{AdminEmail: session.Email}); err != nil {
		http.Error(w, "dashboard render failed", http.StatusInternalServerError)
	}
}

type DashboardPageData struct {
	AdminEmail string
}

var dashboardTemplate = template.Must(template.New("dashboard").Parse(dashboardHTML))

const dashboardHTML = `<!doctype html>
<html lang="zh-Hant">
<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width,initial-scale=1">
<title>LTC 認知遊戲後台管理系統</title>
<style>
:root{--bg:#f4f6f8;--surface:#fff;--ink:#1d2935;--muted:#63717c;--line:#dce3e8;--primary:#24786f;--primary-dark:#195c55;--blue:#3b72a7;--amber:#b7791f;--red:#b04444;--sidebar:#1f3438;--shadow:0 14px 38px rgba(23,38,51,.08)}
*{box-sizing:border-box}body{margin:0;background:var(--bg);color:var(--ink);font-family:"Microsoft JhengHei","Noto Sans TC",system-ui,sans-serif}button,select,input{font:inherit}.shell{min-height:100vh;display:grid;grid-template-columns:248px minmax(0,1fr)}.sidebar{background:var(--sidebar);color:#eef7f5;padding:24px 18px;position:sticky;top:0;height:100vh}.brand{font-size:20px;font-weight:900;line-height:1.25;margin-bottom:24px}.brand span{display:block;color:#9fd2c9;font-size:12px;letter-spacing:.12em;margin-top:5px}.nav{display:grid;gap:6px}.nav button{width:100%;display:flex;align-items:center;gap:10px;color:#dbe9e7;background:transparent;border:0;border-radius:8px;padding:11px 12px;text-align:left;cursor:pointer}.nav button:hover,.nav button.active{background:#31555a;color:#fff}.mark{width:8px;height:8px;border-radius:50%;background:#79c7bb;flex:0 0 auto}.side-foot{position:absolute;left:18px;right:18px;bottom:20px;border-top:1px solid rgba(255,255,255,.14);padding-top:16px;color:#b6cfcb;font-size:13px;line-height:1.55}.main{padding:26px 30px 48px;min-width:0}.topbar{display:flex;align-items:center;justify-content:space-between;gap:18px;margin-bottom:22px}.eyebrow{color:var(--primary);font-size:12px;font-weight:900;letter-spacing:.12em}h1{margin:5px 0 0;font-size:30px;letter-spacing:0}.actions{display:flex;align-items:center;gap:10px;flex-wrap:wrap}.control,.player-input{border:1px solid var(--line);background:#fff;border-radius:8px;padding:10px 12px;color:var(--ink);min-height:42px}.player-search{display:flex;align-items:center;gap:8px;position:relative}.player-input{width:132px;text-transform:uppercase}.player-picker{position:absolute;top:calc(100% + 8px);left:0;width:372px;z-index:30;background:#fff;border:1px solid var(--line);border-radius:8px;box-shadow:0 18px 44px rgba(23,38,51,.14);padding:12px}.player-picker[hidden]{display:none}.player-picker-grid{display:grid;grid-template-columns:repeat(3,minmax(0,1fr));grid-template-rows:repeat(4,36px);gap:8px}.player-id-option,.player-id-placeholder,.pager-btn{border-radius:8px}.player-id-option{border:1px solid var(--line);background:#fbfcfd;color:var(--ink);font-size:13px;font-weight:900;cursor:pointer}.player-id-option:hover,.player-id-option:focus{border-color:var(--primary);color:var(--primary-dark);background:#edf7f5}.player-id-placeholder{border:1px dashed transparent}.player-picker-foot{display:flex;align-items:center;justify-content:space-between;gap:8px;margin-top:10px}.pager-btn{width:36px;height:34px;border:1px solid var(--line);background:#fff;color:var(--primary-dark);font-size:20px;font-weight:900;cursor:pointer}.pager-btn:disabled{opacity:.35;cursor:not-allowed}.player-page{font-size:12px;color:var(--muted);font-weight:900}.player-picker-empty{display:none;text-align:center;color:var(--muted);font-size:13px;font-weight:800;padding:18px 4px}.icon-btn,.primary-btn,.secondary-btn{border:0;border-radius:8px;min-height:42px;cursor:pointer;font-weight:800}.icon-btn{width:42px;background:#fff;border:1px solid var(--line);color:var(--ink)}.icon-btn:hover{background:#f7fafb;border-color:#b8c6ce}.primary-btn{background:var(--primary);color:#fff;padding:10px 15px}.primary-btn:hover{background:var(--primary-dark)}.secondary-btn{background:#fff;border:1px solid var(--line);color:var(--primary-dark);padding:10px 12px}.secondary-btn:hover{background:#f7fafb;border-color:#b8c6ce}.live{display:inline-flex;align-items:center;gap:9px;font-weight:800;color:var(--primary-dark)}.dot{width:10px;height:10px;border-radius:50%;background:#28a16d;box-shadow:0 0 0 5px rgba(40,161,109,.14)}.grid{display:grid;gap:16px}.stats{grid-template-columns:repeat(5,minmax(0,1fr))}.card,.panel{background:var(--surface);border:1px solid var(--line);border-radius:8px;box-shadow:var(--shadow)}.stat{padding:18px;min-width:0;overflow:hidden}.label{color:var(--muted);font-size:13px;font-weight:800}.value{font-size:31px;font-weight:950;margin-top:9px}.delta{display:block;max-width:100%;font-size:13px;color:var(--primary);font-weight:800;line-height:1.35;margin-top:6px;white-space:normal;overflow-wrap:anywhere}.layout{grid-template-columns:minmax(0,1.55fr) minmax(330px,.9fr);align-items:start;margin-top:16px}.panel{padding:20px}.panel.is-focus{outline:3px solid rgba(36,120,111,.24);outline-offset:3px}.panel-head{display:flex;align-items:flex-start;justify-content:space-between;gap:14px;margin-bottom:16px}h2{font-size:19px;margin:0}.muted{color:var(--muted)}.player-result{margin-bottom:16px}.player-result[hidden]{display:none}.player-summary-grid{display:grid;grid-template-columns:repeat(5,minmax(0,1fr));gap:10px}.player-summary-item{border:1px solid var(--line);border-radius:8px;padding:11px;background:#fbfcfd}.player-summary-item strong{display:block;font-size:18px;margin-top:4px}.player-detail-grid{display:grid;grid-template-columns:minmax(0,1fr) minmax(0,1fr);gap:16px;margin-top:14px}.compact-list{display:grid;gap:8px}.compact-row{display:grid;grid-template-columns:1fr auto;gap:10px;border-bottom:1px solid var(--line);padding:7px 0}.close-btn{border:0;background:transparent;color:var(--muted);cursor:pointer;font-size:20px;line-height:1}.tabs{display:flex;gap:8px;flex-wrap:wrap}.tab{border:1px solid var(--line);background:#fff;color:var(--ink);border-radius:8px;padding:8px 10px;font-size:13px;font-weight:800;cursor:pointer}.tab.active{background:var(--primary);border-color:var(--primary);color:#fff}.domain-list{display:grid;gap:10px}.age-section{margin-top:18px;padding-top:16px;border-top:1px solid var(--line)}.age-chart-head{display:flex;align-items:flex-end;justify-content:space-between;gap:12px;margin-bottom:10px}.age-chart-head h3{font-size:15px;margin:0}.age-chart{height:178px;display:grid;grid-template-columns:repeat(auto-fit,minmax(70px,1fr));align-items:end;gap:12px;border-left:1px solid var(--line);border-bottom:1px solid var(--line);padding:10px 8px 0}.age-col{display:flex;min-width:0;height:100%;flex-direction:column;align-items:center;justify-content:flex-end;gap:6px}.age-score{font-size:12px;font-weight:950;color:var(--ink)}.age-bar{width:100%;max-width:38px;min-height:6px;border-radius:6px 6px 0 0;background:linear-gradient(180deg,var(--blue),var(--primary));transition:height .35s}.age-bar.warn{background:var(--amber)}.age-bar.risk{background:var(--red)}.age-count{font-size:11px;color:var(--muted);white-space:nowrap}.domain-row{display:grid;grid-template-columns:minmax(155px,1fr) minmax(130px,1.2fr) 92px;gap:12px;align-items:center;padding:12px;border:1px solid var(--line);border-radius:8px;background:#fbfcfd}.bar-track{height:10px;border-radius:999px;background:#e8edf1;overflow:hidden}.bar-fill{height:100%;border-radius:999px;background:var(--primary);width:0;transition:width .35s}.domain-row.warn .bar-fill{background:var(--amber)}.domain-row.risk .bar-fill{background:var(--red)}.score{font-weight:950;text-align:right}.pill{display:inline-flex;align-items:center;justify-content:center;border-radius:999px;padding:5px 9px;font-size:12px;font-weight:900;background:#e9f4f1;color:var(--primary-dark);white-space:nowrap}.pill.warn{background:#fff5df;color:#8a5a13}.pill.risk{background:#fdebea;color:#9c3333}.pill.neutral{background:#edf1f6;color:#4d6275}.trend-scroll{overflow-x:auto;max-width:100%}.trend-wrap{height:232px;min-width:304px;display:flex;gap:6px;padding:8px 4px 0;margin-top:8px}.trend-col{flex:1;display:grid;grid-template-rows:24px minmax(0,1fr) 22px;gap:6px;min-width:0;text-align:center}.trend-score{font-size:12px;line-height:24px;color:var(--muted);white-space:nowrap;font-variant-numeric:tabular-nums}.trend-plot{position:relative;border-bottom:1px solid var(--line)}.trend-bar{position:absolute;bottom:0;left:50%;transform:translateX(-50%);width:100%;max-width:34px;background:linear-gradient(180deg,var(--blue),var(--primary));border-radius:6px 6px 0 0}.trend-bar.zero{background:transparent}.trend-label{font-size:11px;line-height:22px;color:var(--muted);white-space:nowrap;font-variant-numeric:tabular-nums}#cognitiveTrends .panel-head{flex-wrap:wrap}#cognitiveTrends .live{white-space:nowrap;font-size:14px}#cognitiveTrends .dot{flex-shrink:0}table{width:100%;border-collapse:collapse;font-size:14px}th,td{text-align:left;padding:12px 10px;border-bottom:1px solid var(--line);vertical-align:middle}th{color:var(--muted);font-size:12px;letter-spacing:.04em}tbody tr:hover{background:#f8fafb}.task-list{display:grid;gap:10px}.task{display:grid;grid-template-columns:1fr auto;gap:12px;border:1px solid var(--line);border-radius:8px;padding:12px;background:#fbfcfd}.task strong{display:block;margin-bottom:5px}.task-meta{color:var(--muted);font-size:13px}.view{display:block}.view[hidden]{display:none}.ai-page{margin-top:16px}.ai-scope{display:flex;gap:8px;flex-wrap:wrap;margin:14px 0 0}.ai-list{display:grid;grid-template-columns:repeat(2,minmax(0,1fr));gap:16px}.ai-card{padding:16px;display:grid;gap:10px}.ai-card-head{display:flex;align-items:center;justify-content:space-between;gap:10px}.ai-card h3{margin:0;font-size:17px}.ai-card p{margin:0;color:var(--muted);line-height:1.7}.ai-source{font-size:12px;font-weight:900;color:var(--primary);letter-spacing:.04em}.empty,.error{display:none;text-align:center;color:var(--muted);padding:30px 10px;font-weight:800}.error{color:var(--red)}
.access-form{display:grid;grid-template-columns:minmax(220px,1.2fr) minmax(150px,.8fr) 150px auto;gap:10px;align-items:center;margin-bottom:12px}.access-message{border-radius:8px;padding:10px 12px;margin:0 0 12px;font-weight:800;background:#e9f4f1;color:var(--primary-dark)}.access-message.warn{background:#fff5df;color:#8a5a13}.access-message.risk{background:#fdebea;color:#9c3333}.access-message[hidden]{display:none}.access-subhead{font-size:15px;margin:18px 0 8px}.audit-list{display:grid;gap:8px;overflow-y:auto;overscroll-behavior:contain;scrollbar-gutter:stable;max-height:400px}.audit-item{min-width:0;overflow-wrap:anywhere}.audit-item{display:grid;grid-template-columns:1fr auto;gap:12px;border:1px solid var(--line);border-radius:8px;padding:10px;background:#fbfcfd}.audit-item strong{display:block;margin-bottom:4px}.audit-meta{color:var(--muted);font-size:13px;line-height:1.45}
.admin-account{max-width:190px;overflow:hidden;text-overflow:ellipsis;white-space:nowrap;color:var(--muted);font-size:13px;font-weight:800}.logout-btn{border:1px solid var(--line);border-radius:8px;min-height:42px;background:#fff;color:var(--ink);padding:10px 13px;cursor:pointer;font-weight:800}.logout-btn:hover{background:#f7fafb;border-color:#b8c6ce}
.mobile-bar,.menu-backdrop,.menu-close{display:none}.sidebar{overflow-y:auto;display:flex;flex-direction:column}.side-foot{position:static;margin-top:auto;padding-top:16px}.nav{margin-bottom:24px}.main,.layout>.grid{min-width:0}
@media(min-width:681px) and (max-width:1180px){.shell{grid-template-columns:176px minmax(0,1fr)}.sidebar{padding:20px 12px}.brand{font-size:18px}.nav button{padding:11px 8px;font-size:14px}.main{padding:20px 14px 36px}.topbar{flex-wrap:wrap}.layout{grid-template-columns:minmax(0,1.2fr) minmax(0,1fr);gap:12px}.panel,.stat{padding:12px}.stats{gap:8px;grid-template-columns:repeat(3,minmax(0,1fr))}.value{font-size:25px}.panel-head{flex-wrap:wrap}.domain-row{grid-template-columns:minmax(0,1fr) auto;gap:8px}.domain-row>div:first-child{grid-column:1/-1}.domain-row .bar-track{min-width:0}.trend-wrap{gap:5px;padding-left:4px;padding-right:4px}.trend-label{font-size:10px}.task{grid-template-columns:minmax(0,1fr)}.player-summary-grid{grid-template-columns:repeat(2,minmax(0,1fr))}.player-detail-grid{grid-template-columns:1fr}}
@media(max-width:680px){.shell{grid-template-columns:minmax(0,1fr)}.mobile-bar{display:flex;position:sticky;top:0;z-index:40;align-items:center;gap:12px;background:var(--sidebar);color:#eef7f5;padding:10px 14px;min-height:64px}.menu-toggle,.menu-close{border:1px solid #527075;background:transparent;color:inherit;border-radius:8px;min-width:44px;min-height:44px;cursor:pointer;font:inherit}.menu-toggle{font-size:23px}.sidebar{position:fixed;top:0;bottom:0;left:0;z-index:60;width:min(320px,86vw);height:100dvh;visibility:hidden;transform:translateX(-100%);padding:20px 18px;overscroll-behavior:contain}.sidebar.menu-open{visibility:visible;transform:translateX(0)}.menu-close{display:block;align-self:flex-end;margin-bottom:14px}.menu-backdrop:not([hidden]){display:block;position:fixed;inset:0;background:rgba(15,28,32,.5);z-index:50;border:0}.main{padding:18px 14px 36px}.layout,.stats,.ai-list,.player-detail-grid,.player-summary-grid,.access-form{grid-template-columns:1fr}.side-foot{margin-top:auto}.menu-open-body{overflow:hidden}}
@media(max-width:680px){.topbar,.panel-head{flex-direction:column;align-items:stretch}.actions,.player-search{width:100%}.player-search{flex-wrap:wrap}.player-picker{position:static;width:100%;flex-basis:100%;box-shadow:var(--shadow)}.control,.primary-btn,.player-input,.secondary-btn{width:100%}.domain-row,.audit-item{grid-template-columns:1fr}.score{text-align:left}.hide-sm{display:none}h1{font-size:25px}.value{font-size:28px}}
` + comparisonCSS + `
@media(min-width:681px) and (max-width:1180px){.domain-row.compared{grid-template-columns:minmax(0,1fr) auto}.domain-row.compared .bar-track{grid-column:1/-1;grid-row:2}.domain-row.compared .score{grid-column:2;grid-row:3}.panel table{min-width:460px}.panel{overflow-wrap:anywhere}}
[data-permission][hidden]{display:none!important}.access-form{grid-template-columns:repeat(auto-fit,minmax(160px,1fr))!important}
</style>
</head>
<body>
<header class="mobile-bar"><button class="menu-toggle" id="menuToggle" type="button" aria-label="開啟功能選單" aria-expanded="false" aria-controls="sidebar">☰</button><strong>LTC 認知遊戲</strong></header>
<button class="menu-backdrop" id="menuBackdrop" type="button" aria-label="關閉功能選單" tabindex="-1" hidden></button>
<div class="shell">
  <aside class="sidebar" id="sidebar" tabindex="-1" aria-label="功能選單">
    <button class="menu-close" id="menuClose" type="button" aria-label="關閉功能選單">✕</button>
    <div class="brand">LTC 認知遊戲<span>ADMIN OPERATIONS</span></div>
    <nav class="nav" aria-label="後台模組">
      <button class="active" type="button" data-section="dashboardStats"><span class="mark"></span>營運儀表板</button>
      <button type="button" data-permission="institutions" hidden data-view="institutions"><span class="mark"></span>機構管理</button>
      <button type="button" data-section="gameManagement"><span class="mark"></span>遊戲內容管理</button>
      <button type="button" data-section="cognitiveTrends"><span class="mark"></span>認知趨勢分析</button>
      <button type="button" data-view="ai"><span class="mark"></span>AI 數據分析</button>
      <button type="button" data-section="taskPanel"><span class="mark"></span>照護追蹤任務</button>
      <button type="button" data-permission="users" hidden data-view="feedback"><span class="mark"></span>玩家意見</button>
      <button type="button" data-permission="users" hidden data-section="adminAccess"><span class="mark"></span>權限與稽核</button>
    </nav>
    <div class="side-foot"><div>資料範圍：staging</div><div>個資顯示：已遮蔽</div><div>更新頻率：30 秒</div></div>
  </aside>
  <main class="main" id="mainContent">
    <header class="topbar">
      <div><div class="eyebrow" id="pageEyebrow">LONG-TERM CARE GAME ANALYTICS</div><h1 id="pageTitle">後台管理系統</h1></div>
      <div class="actions">
        <select class="control" id="institutionFilter" aria-label="機構篩選"><option value="">全部機構</option><option value="unassigned">未分配</option></select>
        <form class="player-search" id="playerSearchForm" autocomplete="off" data-permission="players" hidden>
          <input class="player-input" id="playerIdInput" name="playerID" placeholder="玩家 ID" aria-label="玩家 ID">
          <button class="secondary-btn" id="playerSearchButton" type="submit">查詢玩家</button>
          <div class="player-picker" id="playerPicker" hidden>
            <div class="player-picker-grid" id="playerPickerGrid"></div>
            <div class="player-picker-empty" id="playerPickerEmpty"></div>
            <div class="player-picker-foot">
              <button class="pager-btn" id="playerPrevButton" type="button" aria-label="上一頁">&lsaquo;</button>
              <span class="player-page" id="playerPageLabel">0 / 0</span>
              <button class="pager-btn" id="playerNextButton" type="button" aria-label="下一頁">&rsaquo;</button>
            </div>
          </div>
        </form>
        <span class="admin-account" title="目前登入帳號">{{.AdminEmail}}</span>
        <button class="icon-btn" id="refreshButton" type="button" title="重新整理" aria-label="重新整理">↻</button>
        <button class="logout-btn" id="logoutButton" type="button">登出</button>
      </div>
    </header>
    <section class="panel player-result" id="playerResult" hidden></section>
    <div class="view" id="dashboardPage">
    <section class="grid stats" id="dashboardStats" aria-label="營運摘要">
      <article class="card stat"><div class="label">目前在線人數</div><div class="value" id="online">-</div><div class="delta">近 5 分鐘的玩家人數</div></article>
      <article class="card stat"><div class="label">完成遊戲紀錄</div><div class="value" id="sessions">-</div><div class="delta"><span id="todaySessions">-</span> 筆今日新增</div></article>
      <article class="card stat"><div class="label">挑戰模式遊戲紀錄</div><div class="value" id="challengeRuns">-</div><div class="delta"><span id="todayChallengeRuns">-</span> 筆今日新增</div></article>
      <article class="card stat"><div class="label">待追蹤警示</div><div class="value" id="alerts">-</div><div class="delta">尚未處理的低分紀錄</div></article>
 <button type="button" class="card stat" id="resolvedAlertsCard" style="text-align:left;color:inherit;cursor:pointer"><div class="label">已處理警示資料</div><div class="value" id="resolvedAlerts">0</div><div class="delta">點擊查看處理紀錄</div></button>
    </section>
    <section class="grid layout">
      <div class="grid">
        <article class="panel">
          <div class="panel-head comparison-head"><div><h2>認知能力分布</h2><div class="muted" id="domainSubtitle">平均分數與樣本數</div></div><div id="domainDateControls"></div></div><div id="domainPeriod" class="period-caption"></div><div id="domainComparisonError" class="comparison-error" role="status"></div>
          <div class="domain-list" id="domainList"></div><div class="empty" id="domainEmpty">目前沒有符合條件的認知資料</div>
        </article>
        <article class="panel" id="gameManagement">
          <div class="panel-head"><div><h2>遊戲內容管理</h2></div></div>
          <p class="muted">各遊戲取最近 30 個有遊玩紀錄的日期，計算這些日期內所有紀錄的平均分數；不足 30 天則採全部已有日期。</p>
          <div style="overflow:auto"><table><thead><tr><th>遊戲</th><th>領域</th><th>最近 30 個遊玩日期平均分數</th><th>狀態</th><th>下一步</th></tr></thead><tbody id="gamesBody"></tbody></table></div>
        </article>
        <article class="panel" id="adminAccess" data-permission="users" hidden>
          <div class="panel-head"><div><h2>權限與稽核</h2><div class="muted">新增或編輯可登入後台的 Google 帳號及權限</div></div></div>
          <form class="access-form" id="adminUserForm" data-permission="roles" hidden autocomplete="off">
            <input class="control" id="adminGoogleEmail" name="googleEmail" type="email" placeholder="Google 帳號 email" aria-label="Google 帳號 email" required>
            <input class="control" id="adminDisplayName" name="displayName" placeholder="顯示名稱" aria-label="顯示名稱">
            <select class="control" id="adminRole" name="role" aria-label="後台角色"><option value="operator">營運管理員</option><option value="viewer">檢視者</option><option value="admin">系統管理員</option><option value="institution_staff">機構人員</option></select>
 <select class="control" id="adminInstitution" aria-label="使用者所屬機構"><option value="0">未分配機構</option></select>
            <button class="primary-btn" id="adminCreateButton" type="submit">儲存使用者</button>
          </form>

 <div class="access-message" id="adminAccessMessage" hidden></div>
          <div style="overflow:auto"><table><thead><tr><th>Google 帳號</th><th>角色</th><th>所屬機構</th><th>狀態</th><th>更新時間</th><th>操作</th></tr></thead><tbody id="adminUsersBody"></tbody></table></div>
          <div class="empty" id="adminUsersEmpty">尚未新增後台使用者</div>
          <h3 class="access-subhead">最近稽核紀錄</h3>
          <div class="audit-list" id="adminAuditList" tabindex="0" role="region" aria-label="稽核紀錄，可上下捲動查看"></div><div id="auditLoadMessage" class="muted" role="status"></div><div class="empty" id="adminAuditEmpty">尚無稽核紀錄</div>
        </article>
      </div>
      <aside class="grid">
        <article class="panel" id="cognitiveTrends">
          <div class="panel-head"><div><h2>最近 7 個有紀錄日期</h2><div class="muted">每日完成次數與平均分</div></div><span class="live"><span class="dot"></span><span id="updated">連線中</span></span></div>
          <div class="trend-scroll"><div class="trend-wrap" id="trendChart"></div></div><div class="empty" id="trendEmpty">尚無趨勢資料</div><div class="error" id="loadError">暫時無法取得 dashboard 資料</div>
        </article>
        <article class="panel" id="taskPanel">
          <div class="panel-head"><div><h2>待處理事項</h2><div class="muted">依優先度排序</div></div></div><div class="task-list" id="taskList"></div>
<dialog id="taskDialog" style="border:1px solid var(--line);border-radius:12px;width:min(520px,90vw);padding:24px;color:var(--ink)"><h2 id="taskDialogTitle">處理事項</h2><p id="taskDialogDetails"></p><label for="taskNotes">處理備註</label><textarea id="taskNotes" class="control" maxlength="2000" rows="4" style="width:100%;margin:12px 0"></textarea><p id="taskDialogMessage" role="status"></p><div class="actions"><button type="button" class="secondary-btn" id="taskClose">關閉</button><button type="button" class="secondary-btn" id="taskTake">接手並儲存備註</button><button type="button" class="primary-btn" id="taskResolve">標記已處理</button></div></dialog>
        </article>
        <article class="panel">
          <div class="panel-head"><div><h2>最近遊戲紀錄</h2><div class="muted">依完成時間排序</div></div></div>
          <div style="overflow:auto"><table><thead><tr><th>時間</th><th>遊戲</th><th>分數</th><th>狀態</th></tr></thead><tbody id="recentBody"></tbody></table></div>
        </article>
      </aside>
    </section>
    </div>
    ` + institutionHTML + `
    <section class="view ai-page" id="aiPage" hidden>
      <article class="panel">
        <div class="panel-head">
          <div>
            <h2>AI 數據分析</h2>
            <div class="muted">依目前後台資料產生簡短建議</div>
            <div class="ai-scope" aria-label="分析範圍">
              <span class="pill neutral">認知能力分布</span>
              <span class="pill neutral">年齡分類平均</span>
              <span class="pill neutral">遊戲內容管理</span>
              <span class="pill neutral">最近 7 個有紀錄日期</span>
              <span class="pill neutral">待處理事項</span>
            </div>
          </div>
          <span class="live"><span class="dot"></span><span id="aiUpdated">等待資料</span></span>
        </div>
        <form id="ltcLocalAnalysis" class="card ai-card" style="margin-bottom:16px">
          <label for="ltcLocalQuestion"><strong>詢問地端 AI</strong></label>
          <textarea id="ltcLocalQuestion" rows="3" maxlength="400" required
                    style="display:block;width:100%;margin:8px 0;font:inherit;padding:8px"
                    placeholder="例如：目前完成遊戲和待追蹤警示各有幾筆？"></textarea>
          <button id="ltcLocalAnalyze" class="secondary-btn" type="submit">分析</button>
          <p id="ltcLocalResult" role="status" style="white-space:pre-wrap" hidden></p>
        </form>
        <div class="ai-list" id="aiInsightList"></div>
        <div class="empty" id="aiEmpty">目前資料不足，暫時沒有建議</div>
      </article>
    </section>
    ` + feedbackHTML + `
  </main>
</div>
<dialog id="resolvedDialog" aria-labelledby="resolvedTitle" style="border:1px solid var(--line);border-radius:12px;width:min(760px,92vw);max-height:80vh;padding:24px;color:var(--ink)"><div class="panel-head"><h2 id="resolvedTitle">已處理警示資料</h2><button type="button" class="secondary-btn" onclick="document.getElementById('resolvedDialog').close()">關閉</button></div><div id="resolvedList" class="task-list"></div></dialog>
<script>
const state={data:null,access:null,playerIDs:[],playerIDsLoaded:false,playerIDsLoading:false,playerIDsError:'',playerPage:0};const formatter=new Intl.NumberFormat('zh-TW');const playerIDsPerPage=12;function byId(id){return document.getElementById(id)}function setText(id,value){byId(id).textContent=value}
function esc(value){return String(value??'').replace(/[&<>"']/g,ch=>({'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;'}[ch]))}
function tone(item){if(item.averageScore<60)return 'risk';if(item.averageScore<75)return 'warn';return ''}
function renderStats(data){setText('online',formatter.format(data.onlineUsers||0));setText('sessions',formatter.format(data.completedSessions||0));setText('todaySessions',formatter.format(data.todaySessions||0));setText('challengeRuns',formatter.format(data.challengeRuns||0));setText('todayChallengeRuns',formatter.format(data.todayChallengeRuns||0));setText('alerts',formatter.format(data.activeAlerts||0));setText('resolvedAlerts',formatter.format(data.resolvedAlerts||0));const stamp=data.generatedAtUtc?new Date(data.generatedAtUtc):new Date();const updated='已更新 '+stamp.toLocaleTimeString('zh-TW',{hour:'2-digit',minute:'2-digit'});setText('updated',updated);setText('aiUpdated',updated)}
function showPlayerMessage(title,body,level){const panel=byId('playerResult');panel.hidden=false;const t=level==='risk'?'risk':level==='warn'?'warn':'neutral';panel.innerHTML='<div class="panel-head"><div><h2>'+esc(title)+'</h2><div class="muted">'+esc(body)+'</div></div><button class="close-btn" data-close-player type="button" aria-label="關閉">×</button></div><span class="pill '+t+'">'+(t==='risk'?'查詢失敗':t==='warn'?'請確認':'已同步')+'</span>'}
function renderPlayerSummary(player){const domains=(player.domainAverages||[]).map(item=>'<div class="compact-row"><span>'+esc(item.label||item.domain)+'</span><strong>'+Number(item.averageScore||0).toFixed(1)+'分</strong></div>').join('')||'<div class="muted">尚無領域分數</div>';const recent=(player.recentSessions||[]).map(item=>'<div class="compact-row"><span>'+esc(item.playedAt)+' · '+esc(item.game)+'</span><strong>'+esc(item.score)+'分</strong></div>').join('')||'<div class="muted">尚無遊戲紀錄</div>';const score=Number(player.averageScore||0);const scoreTone=score<60?'risk':score<75?'warn':'neutral';const age=player.age?player.age+' 歲':'未填';byId('playerResult').hidden=false;byId('playerResult').innerHTML='<div class="panel-head"><div><h2>玩家資料查詢</h2><div class="muted">'+esc(player.playerId)+' · '+esc(player.ageGroup||'未填年齡')+' · 最近遊玩 '+esc(player.lastPlayedAt||'尚無紀錄')+'</div></div><button class="close-btn" data-close-player type="button" aria-label="關閉">×</button></div><div class="player-summary-grid"><div class="player-summary-item"><div class="label">平均分</div><strong>'+score.toFixed(1)+'</strong><span class="pill '+scoreTone+'">'+esc(score<60?'高風險':score<75?'整體偏低':'表現良好')+'</span></div><div class="player-summary-item"><div class="label">完成遊戲</div><strong>'+formatter.format(player.sessionCount||0)+'</strong><div class="muted">警示 '+formatter.format(player.alertCount||0)+' 筆</div></div><div class="player-summary-item"><div class="label">挑戰模式（累計）</div><strong>'+formatter.format(player.challengeRuns||0)+' 次</strong><div class="muted">最高分 '+(player.challengeRuns||player.challengeBestScore?formatter.format(player.challengeBestScore)+' 分':'—')+'</div></div><div class="player-summary-item"><div class="label">基本資料</div><strong>'+esc(age)+'</strong><div class="muted">'+esc(player.sex||'未填')+' · 教育 '+formatter.format(player.educationYears||0)+' 年</div></div><div class="player-summary-item"><div class="label">錢包餘額</div><strong>'+formatter.format(player.walletBalance||0)+'</strong><div class="muted">建立 '+esc(player.createdAt||'-')+'</div></div></div><div class="player-detail-grid"><div><h3>認知領域平均</h3><div class="compact-list">'+domains+'</div></div><div><h3>最近遊戲紀錄</h3><div class="compact-list">'+recent+'</div></div></div>'}
function renderPlayerPicker(){const grid=byId('playerPickerGrid');const empty=byId('playerPickerEmpty');const count=state.playerIDs.length;const totalPages=count?Math.ceil(count/playerIDsPerPage):0;state.playerPage=Math.min(Math.max(0,state.playerPage),Math.max(0,totalPages-1));grid.innerHTML='';const pageIDs=state.playerIDs.slice(state.playerPage*playerIDsPerPage,state.playerPage*playerIDsPerPage+playerIDsPerPage);for(let index=0;index<playerIDsPerPage;index++){const playerID=pageIDs[index];if(playerID){const button=document.createElement('button');button.className='player-id-option';button.type='button';button.dataset.playerId=playerID;button.textContent=playerID;grid.append(button)}else{const slot=document.createElement('div');slot.className='player-id-placeholder';grid.append(slot)}}empty.style.display=count?'none':'block';empty.textContent=state.playerIDsLoading?'載入中':state.playerIDsError||'目前沒有玩家 ID';setText('playerPageLabel',count?(state.playerPage+1)+' / '+totalPages:'0 / 0');byId('playerPrevButton').disabled=state.playerPage<=0;byId('playerNextButton').disabled=!count||state.playerPage>=totalPages-1}
async function loadPlayerIDs(){if(state.playerIDsLoaded||state.playerIDsLoading)return;state.playerIDsLoading=true;const version=scopeVersion;state.playerIDsError='';renderPlayerPicker();try{const response=await fetch(scopedURL('/api/v1/admin/player-ids'),{cache:'no-store',credentials:'same-origin'});if(!response.ok)throw new Error('HTTP '+response.status);const body=await response.json();if(version!==scopeVersion)return;state.playerIDs=(body.playerIds||[]).filter(id=>/^P\d{6}$/.test(String(id)));state.playerIDsLoaded=true;state.playerPage=0}catch(error){if(version!==scopeVersion)return;state.playerIDs=[];state.playerIDsError='暫時無法取得玩家 ID'}finally{if(version===scopeVersion){state.playerIDsLoading=false;renderPlayerPicker()}}}
async function openPlayerPicker(){if(!currentPermissions?.queryPlayers)return;byId('playerPicker').hidden=false;renderPlayerPicker();await loadPlayerIDs()}
function closePlayerPicker(){byId('playerPicker').hidden=true}
async function searchPlayer(event){event.preventDefault();if(!currentPermissions?.queryPlayers)return;comparisons.player.version++;comparisons.player.pending=false;closePlayerPicker();const input=byId('playerIdInput');const playerID=input.value.trim().toUpperCase();input.value=playerID;if(!/^P\d{6}$/.test(playerID)){showPlayerMessage('玩家資料查詢','請輸入 P000000 格式的玩家 ID。','warn');return}comparisons.player.playerID=playerID;comparisons.player.result=null;playerComparisonShell(playerID);await loadComparison('player')}

function showAccessMessage(body,level){const box=byId('adminAccessMessage');box.hidden=false;box.className='access-message '+(level==='risk'?'risk':level==='warn'?'warn':'');box.textContent=body}
function renderAdminAccess(data){state.access=data;const message=byId('adminAccessMessage');if(message.classList.contains('risk'))message.hidden=true;const users=data.adminUsers||[];byId('adminUsersEmpty').style.display=users.length?'none':'block';byId('adminUsersBody').innerHTML=users.map(user=>'<tr><td><strong>'+esc(user.googleEmail)+'</strong><div class="muted">'+esc(user.displayName||'未填顯示名稱')+'</div></td><td>'+esc(user.roleLabel||user.role)+'</td><td>'+esc(user.institutionName||'未分配')+'</td><td><span class="pill '+(user.active?'neutral':'warn')+'">'+esc(user.status||'啟用')+'</span></td><td>'+esc(user.updatedAt||'-')+'</td><td><button class="secondary-btn" type="button" data-edit-admin="'+user.id+'"'+(currentPermissions?.manageRoles?'':' hidden')+'>編輯</button></td></tr>').join('');if(byId('adminAuditList').scrollTop===0&&!auditHistory.loading){auditHistory.version++;auditHistory.logs=data.auditLogs||[];auditHistory.hasMore=auditHistory.logs.length===20;renderAuditHistory()}}
async function readAPIError(response,fallback){try{const body=await response.json();return body.message||body.error||fallback}catch(error){return fallback}}
const auditHistory={logs:[],loading:false,hasMore:false,version:0};
function sizeAuditHistory(){const list=byId('adminAuditList'),items=[...list.children].slice(0,5);if(items.length)list.style.maxHeight=(items.reduce((n,item)=>n+item.getBoundingClientRect().height,0)+8*(items.length-1))+'px'}
function renderAuditHistory(){const list=byId('adminAuditList'),top=list.scrollTop;byId('adminAuditEmpty').style.display=auditHistory.logs.length?'none':'block';list.innerHTML=auditHistory.logs.map(log=>'<div class="audit-item"><div><strong>'+esc(log.actionLabel||log.action)+'</strong><div class="audit-meta">'+esc(log.actorEmail||'dashboard')+' → '+esc(log.targetEmail)+'</div></div><div class="audit-meta">'+esc(log.createdAt||'-')+'</div></div>').join('');list.scrollTop=top;requestAnimationFrame(sizeAuditHistory);setText('auditLoadMessage','')}
async function loadOlderAudit(){const list=byId('adminAuditList');if(!auditHistory.hasMore||auditHistory.loading||!auditHistory.logs.length)return;auditHistory.loading=true;const version=auditHistory.version;setText('auditLoadMessage','載入較早紀錄中…');try{const beforeId=auditHistory.logs[auditHistory.logs.length-1].id;const response=await fetch('/api/v1/admin/audit-logs?beforeId='+encodeURIComponent(beforeId),{credentials:'same-origin',cache:'no-store'});if(!response.ok)throw new Error(await readAPIError(response,'無法載入較早紀錄，請再次捲動重試'));const data=await response.json();if(version!==auditHistory.version)return;auditHistory.logs.push(...data.logs);auditHistory.hasMore=data.logs.length===20;renderAuditHistory()}catch(error){if(version===auditHistory.version)setText('auditLoadMessage',error.message)}finally{auditHistory.loading=false}}
byId('adminAuditList').addEventListener('scroll',()=>{const list=byId('adminAuditList');if(list.scrollTop>0&&list.scrollTop+list.clientHeight>=list.scrollHeight-80)loadOlderAudit()});window.addEventListener('resize',sizeAuditHistory);

async function loadAdminAccess(){if(!currentPermissions?.manageUsers)return;try{const response=await fetch('/api/v1/admin/access',{cache:'no-store',credentials:'same-origin'});if(!response.ok)throw new Error(await readAPIError(response,'HTTP '+response.status));renderAdminAccess(await response.json())}catch(error){showAccessMessage(error.message||'暫時無法取得權限與稽核資料。','risk')}}
async function createAdminUser(event){event.preventDefault();const email=byId('adminGoogleEmail').value.trim();const displayName=byId('adminDisplayName').value.trim();const role=byId('adminRole').value;const button=byId('adminCreateButton');if(!email){showAccessMessage('請輸入 Google 帳號 email。','warn');return}button.disabled=true;button.textContent='新增中';try{const response=await fetch('/api/v1/admin/users',{method:'POST',credentials:'same-origin',headers:{'Content-Type':'application/json'},body:JSON.stringify({googleEmail:email,displayName,role,institutionId:Number(byId('adminInstitution').value)})});if(!response.ok){const fallback=response.status===401?'登入狀態已過期，請重新登入後再試。':response.status===400?'新增失敗，請確認欄位格式後再試。':'新增失敗，請稍後再試。';throw new Error(await readAPIError(response,fallback))}const result=await response.json();byId('adminGoogleEmail').value='';byId('adminDisplayName').value='';showAccessMessage((result.created?'已新增 ':'已更新 ')+(result.user?.googleEmail||email)+'。','');await loadAdminAccess();await loadInstitutions()}catch(error){showAccessMessage(error.message||'新增失敗，請稍後再試。','risk')}finally{button.disabled=false;button.textContent='儲存使用者'}}
function renderDomains(){renderDomainComparison()}
function renderTrend(data){const chart=byId('trendChart');chart.innerHTML='';const points=data.weeklyTrend||[];byId('trendEmpty').style.display=points.length?'none':'block';for(const point of points){const score=Math.max(0,Math.min(100,Number(point.score)||0));const height=score;const col=document.createElement('div');col.className='trend-col';col.innerHTML='<div class="trend-score">'+score+'分</div><div class="trend-plot"><div class="trend-bar '+(score===0?'zero':'')+'" title="'+point.sessions+' 筆完成" style="height:'+height+'%"></div></div><div class="trend-label">'+esc(point.date)+'</div>';chart.append(col)}}
let selectedTask=null;
function renderTasks(data){byId('taskList').innerHTML=(data.tasks||[]).map(task=>'<button type="button" class="task" data-task-id="'+esc(task.sessionId)+'" style="width:100%;text-align:left;color:inherit;font:inherit;cursor:pointer"><div><strong>'+esc(task.title)+'</strong><div class="task-meta">'+esc(task.playerId)+' · '+task.score+' 分 · '+esc(task.owner)+' · '+esc(task.due)+'</div></div><span class="pill risk">'+esc(task.status)+'</span></button>').join('')||'<div class="muted">目前沒有待處理事項</div>'}
byId('taskList').addEventListener('click',event=>{const button=event.target.closest('[data-task-id]');if(!button)return;selectedTask=state.data.tasks.find(t=>t.sessionId===button.dataset.taskId);if(!selectedTask)return;setText('taskDialogTitle',selectedTask.title);setText('taskDialogDetails','玩家 '+selectedTask.playerId+' · '+selectedTask.score+' 分 · 紀錄日期 '+selectedTask.due+' · '+selectedTask.owner);byId('taskNotes').value=selectedTask.notes||'';byId('taskNotes').readOnly=!currentPermissions?.manageUsers;byId('taskTake').hidden=!currentPermissions?.manageUsers;byId('taskResolve').hidden=!currentPermissions?.manageUsers;setText('taskDialogMessage',currentPermissions?.manageUsers?'儲存後會由您接手此事項。':'僅管理員可處理此事項。');byId('taskDialog').showModal()});
byId('taskClose').addEventListener('click',()=>byId('taskDialog').close());
async function saveTask(resolved){if(!selectedTask)return;byId('taskTake').disabled=true;byId('taskResolve').disabled=true;try{const response=await fetch('/api/v1/admin/review-task',{method:'POST',credentials:'same-origin',headers:{'Content-Type':'application/json'},body:JSON.stringify({sessionId:selectedTask.sessionId,notes:byId('taskNotes').value,resolved})});if(!response.ok)throw new Error(await readAPIError(response,'儲存失敗'));byId('taskDialog').close();await refresh()}catch(error){setText('taskDialogMessage',error.message)}finally{byId('taskTake').disabled=false;byId('taskResolve').disabled=false}}
byId('taskTake').addEventListener('click',()=>saveTask(false));byId('taskResolve').addEventListener('click',()=>saveTask(true));
function renderGames(data){byId('gamesBody').innerHTML=(data.games||[]).map(game=>'<tr><td><strong>'+esc(game.name)+'</strong><div class="muted">'+game.sessions+' 次完成</div></td><td>'+esc(game.domain)+'</td><td>'+(game.recentAverage==null?'—':Number(game.recentAverage).toFixed(1))+'</td><td><span class="pill '+(game.status==='需調整'?'risk':game.status==='資料不足'?'neutral':'')+'">'+esc(game.status)+'</span></td><td>'+esc(game.nextAction)+'</td></tr>').join('')}
function renderRecent(data){byId('recentBody').innerHTML=(data.recentSessions||[]).map(item=>'<tr><td>'+item.playedAt+'</td><td>'+item.game+'</td><td><strong>'+item.score+'</strong></td><td><span class="pill '+(item.status==='需複查'?'risk':'')+'">'+item.status+'</span></td></tr>').join('')}
function insightTone(level){if(level==='risk')return 'risk';if(level==='warn')return 'warn';return 'neutral'}
function domainAdvice(item){if((item.averageScore||0)<60)return (item.label||item.domain)+'整體分數偏低，建議檢查反應速度與錯誤次數。';if((item.averageScore||0)<75)return (item.label||item.domain)+'整體略低，建議持續比較後續資料。';return (item.label||item.domain)+'表現穩定，維持目前訓練。'}
function trendInsight(trend){const scores=trend.map(point=>Number(point.score)||0);const latest=scores[scores.length-1];const previous=scores[scores.length-2];const average=scores.reduce((sum,score)=>sum+score,0)/scores.length;const diff=latest-previous;if(latest<60||average<60)return{body:'最近分數偏低，建議優先檢查低分紀錄。',level:'risk'};if(latest<75||average<75)return{body:'最近平均低於 75 分，建議持續追蹤。',level:'warn'};if(diff<=-10&&latest<85)return{body:'最近分數有明顯下降，建議觀察下一筆資料。',level:'warn'};return{body:'最近 '+trend.length+' 個有紀錄日期平均 '+average.toFixed(1)+' 分，整體表現穩定。',level:'normal'}}
function buildAIInsights(data){const insights=[];const domains=[...(data.cognitiveAverages||[])].sort((a,b)=>(a.averageScore||0)-(b.averageScore||0));if(domains.length){const lowest=domains[0];insights.push({source:'認知能力分布',title:lowest.label||lowest.domain,body:domainAdvice(lowest),level:(lowest.averageScore||0)<60?'risk':(lowest.averageScore||0)<75?'warn':'normal'})}const game=(data.games||[]).find(item=>item.status==='需調整'||item.completionRate<70)||(data.games||[]).find(item=>item.status==='待優化'||item.completionRate<80);if(game){insights.push({source:'遊戲內容管理',title:game.name,body:game.nextAction||'降低難度，檢查提示、時間與有效資料判定。',level:game.status==='需調整'||game.completionRate<70?'risk':'warn'})}else{insights.push({source:'遊戲內容管理',title:'遊戲狀態',body:'遊戲內容目前穩定，維持追蹤即可。',level:'normal'})}const trend=data.weeklyTrend||[];if(trend.length>=2){const trendSummary=trendInsight(trend);insights.push({source:'最近 7 個有紀錄日期',title:'分數趨勢',body:trendSummary.body,level:trendSummary.level})}const tasks=data.tasks||[];const urgent=tasks.filter(task=>task.priority==='高'||task.status==='需複查').length;insights.push({source:'待處理事項',title:'追蹤任務',body:tasks.length?('目前有 '+tasks.length+' 件待處理，優先複核低分資料。'):'目前沒有待處理事項。',level:urgent?'risk':tasks.length?'warn':'normal'});return insights}
function renderAIInsights(data){const list=byId('aiInsightList');list.innerHTML='';const insights=buildAIInsights(data);byId('aiEmpty').style.display=insights.length?'none':'block';for(const insight of insights){const item=document.createElement('article');item.className='card ai-card';item.innerHTML='<div class="ai-card-head"><div class="ai-source">'+insight.source+'</div></div><h3>'+insight.title+'</h3><p>'+insight.body+'</p>';list.append(item)}}
function renderResolved(data){byId('resolvedList').innerHTML=(data.resolvedTasks||[]).map(task=>'<article class="task" style="display:block;overflow-wrap:anywhere"><strong>'+esc(task.title)+'</strong><div class="task-meta">'+esc(task.playerId)+' · '+task.score+' 分 · 紀錄日期 '+esc(task.due)+'</div><div class="task-meta">處理人：'+esc(task.owner)+' · 處理時間：'+esc(task.processedAt)+'</div><div style="white-space:pre-wrap;margin-top:8px">'+esc(task.notes||'未填備註')+'</div><span class="pill">已處理</span></article>').join('')||'<div class="muted">目前沒有已處理警示資料</div>'}
byId('resolvedAlertsCard').addEventListener('click',()=>{renderResolved(state.data||{});byId('resolvedDialog').showModal()});
function renderAll(data){renderResolved(data);state.data=data;renderStats(data);renderDomains();renderTrend(data);renderTasks(data);renderGames(data);renderRecent(data);renderAIInsights(data)}
async function refresh(){const version=++refreshVersion;loadComparison('domain');byId('loadError').style.display='none';try{const response=await fetch(scopedURL('/api/v1/admin/overview'),{cache:'no-store'});if(!response.ok)throw new Error('HTTP '+response.status);const data=await response.json();if(version===refreshVersion)renderAll(data)}catch(error){if(version===refreshVersion){byId('loadError').style.display='block';setText('updated','連線失敗')}}loadAdminAccess()}
byId('playerSearchForm').addEventListener('submit',searchPlayer);byId('playerIdInput').addEventListener('focus',openPlayerPicker);byId('playerIdInput').addEventListener('click',openPlayerPicker);byId('playerPickerGrid').addEventListener('click',event=>{const button=event.target.closest('[data-player-id]');if(!button)return;byId('playerIdInput').value=button.dataset.playerId;closePlayerPicker()});byId('playerPrevButton').addEventListener('click',()=>{if(state.playerPage>0){state.playerPage--;renderPlayerPicker()}});byId('playerNextButton').addEventListener('click',()=>{const totalPages=Math.ceil(state.playerIDs.length/playerIDsPerPage);if(state.playerPage<totalPages-1){state.playerPage++;renderPlayerPicker()}});document.addEventListener('click',event=>{if(!event.target.closest('#playerSearchForm'))closePlayerPicker()});byId('playerResult').addEventListener('click',event=>{if(event.target.closest('[data-close-player]')){comparisons.player.version++;comparisons.player.pending=false;byId('playerResult').hidden=true}});byId('adminUserForm').addEventListener('submit',createAdminUser);
document.querySelector('.nav').addEventListener('click',event=>{const button=event.target.closest('button');if(!button)return;closeMobileMenu();if(button.dataset.view){setView(button.dataset.view);for(const item of document.querySelectorAll('.nav button'))item.classList.toggle('active',item===button);return}const section=byId(button.dataset.section);if(!section)return;setView('dashboard');for(const item of document.querySelectorAll('.nav button'))item.classList.toggle('active',item===button);section.scrollIntoView({behavior:'smooth',block:'start'});if(section.classList.contains('panel')){section.classList.add('is-focus');setTimeout(()=>section.classList.remove('is-focus'),1200)}});
function setView(view){const isAI=view==='ai';const isFeedback=view==='feedback';byId('dashboardPage').hidden=view!=='dashboard';byId('aiPage').hidden=!isAI;byId('institutionPage').hidden=view!=='institutions';byId('feedbackPage').hidden=!isFeedback;byId('institutionFilter').hidden=isFeedback;setText('pageTitle',isAI?'AI 數據分析':view==='institutions'?'機構管理':isFeedback?'玩家意見':'後台管理系統');setText('pageEyebrow',isAI?'AI DATA ANALYSIS':'LONG-TERM CARE GAME ANALYTICS');if(isFeedback)loadFeedback();window.scrollTo({top:0,behavior:'smooth'})}
` + mobileNavigationJS + permissionsJS + institutionJS + comparisonJS + feedbackJS + localAnalysisJS + `
byId('refreshButton').addEventListener('click',()=>window.location.reload());byId('logoutButton').addEventListener('click',async()=>{await fetch('/api/v1/admin/auth/logout',{method:'POST',credentials:'same-origin'});window.location.replace('/admin/login')});initAdminConsole();setInterval(()=>{if(currentPermissions)refresh()},30000);
</script>

</body>
</html>`
