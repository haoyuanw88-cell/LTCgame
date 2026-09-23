package analytics

import (
	"context"
	"strings"
	"time"
)

type CognitiveComparisonParams struct {
	AllHistory    bool   `query:"allHistory"`
	Cookie        string `header:"Cookie"`
	InstitutionID string `query:"institutionId"`
	PlayerID      string `query:"playerId"`
	RangeDays     int    `query:"rangeDays"`
	StartDate     string `query:"startDate"`
	EndDate       string `query:"endDate"`
}

type ComparisonPeriod struct {
	AllHistory        bool   `json:"allHistory"`
	StartDate         string `json:"startDate"`
	EndDate           string `json:"endDate"`
	PreviousStartDate string `json:"previousStartDate"`
	PreviousEndDate   string `json:"previousEndDate"`
	Days              int    `json:"days"`
}

type CognitiveComparisonResponse struct {
	Period          ComparisonPeriod    `json:"period"`
	CurrentDomains  []DomainAverage     `json:"currentDomains"`
	PreviousDomains []DomainAverage     `json:"previousDomains"`
	CurrentPlayer   *AdminPlayerSummary `json:"currentPlayer,omitempty"`
	PreviousPlayer  *AdminPlayerSummary `json:"previousPlayer,omitempty"`
}

type dashboardDateKey struct{}
type dashboardDates struct{ start, end string }

// Dates refer to game_session.done_dt. Presets include today in Asia/Taipei;
// the comparison is the immediately preceding non-overlapping equal-length period.
func comparisonPeriod(p *CognitiveComparisonParams, now time.Time) (ComparisonPeriod, error) {
	if p.AllHistory {
		if p.RangeDays != 0 || p.StartDate != "" || p.EndDate != "" {
			return ComparisonPeriod{}, invalidArgument("全部不可與其他日期範圍同時使用")
		}
		return ComparisonPeriod{AllHistory: true}, nil
	}
	var start, end time.Time
	var err error
	todayString := now.In(time.FixedZone("Asia/Taipei", 8*60*60)).Format("2006-01-02")
	today, _ := time.Parse("2006-01-02", todayString)
	if p.StartDate != "" || p.EndDate != "" {
		if p.RangeDays != 0 {
			return ComparisonPeriod{}, invalidArgument("自訂日期與快捷期間不可同時使用")
		}
		start, err = time.Parse("2006-01-02", p.StartDate)
		if err != nil {
			return ComparisonPeriod{}, invalidArgument("請選擇有效的開始日期")
		}
		end, err = time.Parse("2006-01-02", p.EndDate)
		if err != nil {
			return ComparisonPeriod{}, invalidArgument("請選擇有效的結束日期")
		}
	} else {
		days := p.RangeDays
		if days == 0 {
			days = 30
		}
		if days != 7 && days != 30 && days != 90 {
			return ComparisonPeriod{}, invalidArgument("快捷期間限 7、30 或 90 天")
		}
		end = today
		start = end.AddDate(0, 0, -days+1)
	}
	if start.After(end) || end.After(today) || start.Year() < 1900 {
		return ComparisonPeriod{}, invalidArgument("開始日期不可晚於結束日期，且日期不可超過今天或早於 1900 年")
	}
	days := int(end.Sub(start).Hours()/24) + 1
	if days > 366 {
		return ComparisonPeriod{}, invalidArgument("日期範圍最多 366 天")
	}
	return ComparisonPeriod{StartDate: start.Format("2006-01-02"), EndDate: end.Format("2006-01-02"), PreviousStartDate: start.AddDate(0, 0, -days).Format("2006-01-02"), PreviousEndDate: start.AddDate(0, 0, -1).Format("2006-01-02"), Days: days}, nil
}

//encore:api public method=GET path=/api/v1/admin/cognitive-comparison
func GetCognitiveComparison(ctx context.Context, p *CognitiveComparisonParams) (*CognitiveComparisonResponse, error) {
	if p == nil {
		return nil, unauthenticated("admin login required")
	}
	if _, err := requireAdminCookieHeader(p.Cookie); err != nil {
		return nil, unauthenticated("admin login required")
	}
	period, err := comparisonPeriod(p, time.Now())
	if err != nil {
		return nil, err
	}
	ctx, err = authorizedDashboardScope(ctx, p.Cookie, p.InstitutionID)
	if err != nil {
		return nil, err
	}
	currentCtx := context.WithValue(ctx, dashboardDateKey{}, dashboardDates{period.StartDate, period.EndDate})
	previousCtx := context.WithValue(ctx, dashboardDateKey{}, dashboardDates{period.PreviousStartDate, period.PreviousEndDate})
	if period.AllHistory {
		currentCtx = ctx
	}
	result := &CognitiveComparisonResponse{Period: period, PreviousDomains: []DomainAverage{}}
	playerID := strings.ToUpper(strings.TrimSpace(p.PlayerID))
	if playerID != "" {
		if err := requirePlayerQueryPermission(ctx, p.Cookie); err != nil {
			return nil, err
		}
		if !validPlayerID(playerID) {
			return nil, invalidArgument("playerID must use the P000000 format")
		}
		result.CurrentPlayer, err = loadAdminPlayerSummary(currentCtx, playerID)
		if err != nil {
			return nil, err
		}
		result.CurrentDomains = result.CurrentPlayer.DomainAverages
		if period.AllHistory {
			return result, nil
		}
		result.PreviousPlayer, err = loadAdminPlayerSummary(previousCtx, playerID)
		if err != nil {
			return nil, err
		}
		result.CurrentDomains = result.CurrentPlayer.DomainAverages
		result.PreviousDomains = result.PreviousPlayer.DomainAverages
	} else {
		result.CurrentDomains, err = loadDomainAverages(currentCtx)
		if err != nil {
			return nil, err
		}
		if period.AllHistory {
			return result, nil
		}
		result.PreviousDomains, err = loadDomainAverages(previousCtx)
		if err != nil {
			return nil, err
		}
	}
	return result, nil
}
