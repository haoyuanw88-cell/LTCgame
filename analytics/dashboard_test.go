package analytics

import (
	"strings"
	"testing"
)

func TestDashboardHTMLIncludesAIAnalysisView(t *testing.T) {
	if !strings.Contains(dashboardHTML, "/api/v1/admin/overview") {
		t.Fatal("dashboard HTML should fetch the admin overview API")
	}
	if !strings.Contains(dashboardHTML, "AI 數據分析") {
		t.Fatal("dashboard HTML should render the AI analysis navigation item")
	}
	if !strings.Contains(dashboardHTML, "aiInsightList") {
		t.Fatal("dashboard HTML should render AI insight cards")
	}
	if !strings.Contains(dashboardHTML, "source:'遊戲內容管理'") {
		t.Fatal("AI insights should include game management cards")
	}
	if !strings.Contains(dashboardHTML, "source:'待處理事項'") {
		t.Fatal("AI insights should include task cards")
	}
	if strings.Contains(dashboardHTML, "t==='warn'?'整體略低'") {
		t.Fatal("AI insight cards should not render right-side status labels")
	}
	if strings.Contains(dashboardHTML, "ageGroupFilter") {
		t.Fatal("dashboard HTML should not render the age group selector")
	}
	if strings.Contains(dashboardHTML, "allDomainsButton") {
		t.Fatal("dashboard HTML should not render the all-domains button")
	}
	if strings.Contains(dashboardHTML, "看年齡分布") {
		t.Fatal("dashboard HTML should not render the age group control label")
	}
	if strings.Contains(dashboardHTML, "id=\"ageGroupChart\"") {
		t.Fatal("dashboard HTML should not render the standalone age group chart")
	}
	if strings.Contains(dashboardHTML, "item.status||'已同步'") {
		t.Fatal("domain rows should not render score status labels on the main dashboard")
	}
	if !strings.Contains(dashboardHTML, "score<60?'高風險':score<75?'整體偏低':'表現良好'") {
		t.Fatal("player lookup should keep score status labels")
	}
	if !strings.Contains(dashboardHTML, "playerSearchForm") {
		t.Fatal("dashboard HTML should render player lookup form")
	}
	if strings.Contains(dashboardHTML, "近 7 天") {
		t.Fatal("dashboard HTML should not render the seven-day range option")
	}
	if strings.Contains(dashboardHTML, "全部資料") {
		t.Fatal("dashboard HTML should not render the all-data range option")
	}
	if !strings.Contains(dashboardHTML, "/api/v1/admin/cognitive-comparison?") {
		t.Fatal("dashboard HTML should fetch the admin player lookup API")
	}
	if !strings.Contains(dashboardHTML, "/api/v1/admin/player-ids") {
		t.Fatal("dashboard HTML should fetch the admin player IDs API")
	}
	if !strings.Contains(dashboardHTML, "playerPickerGrid") {
		t.Fatal("dashboard HTML should render the player ID picker")
	}
	if !strings.Contains(dashboardHTML, "const playerIDsPerPage=12") {
		t.Fatal("player ID picker should show twelve player IDs per page")
	}
	if !strings.Contains(dashboardHTML, "data-section=\"adminAccess\"") {
		t.Fatal("dashboard HTML should wire permissions and audit navigation")
	}
	if !strings.Contains(dashboardHTML, "/api/v1/admin/users") {
		t.Fatal("dashboard HTML should post new admin Google users")
	}
	if !strings.Contains(dashboardHTML, "/api/v1/admin/access") {
		t.Fatal("dashboard HTML should fetch admin access data")
	}
}

func TestDashboardGameNextActionIsSpecific(t *testing.T) {
	tests := []struct {
		game string
		want string
	}{
		{game: "PIP", want: "減少管線段數，增加旋轉提示與成功判定檢查"},
		{game: "STP", want: "放慢題目切換，先用 2 色版本降低干擾"},
		{game: "SUP", want: "清單先降到 1-2 項，加入貨架分類提示"},
	}

	for _, tt := range tests {
		t.Run(tt.game, func(t *testing.T) {
			if got := dashboardGameNextAction(tt.game, true); got != tt.want {
				t.Fatalf("dashboardGameNextAction(%q, true) = %q, want %q", tt.game, got, tt.want)
			}
		})
	}

	if got := dashboardGameNextAction("PIP", false); got != "維持追蹤" {
		t.Fatalf("dashboardGameNextAction(PIP, false) = %q, want 維持追蹤", got)
	}
}

func TestDashboardAgeGroupLabel(t *testing.T) {
	tests := []struct {
		ageGroup string
		want     string
	}{
		{ageGroup: "under65", want: "65 歲以下"},
		{ageGroup: "65_75", want: "65～75 歲"},
		{ageGroup: "75_85", want: "75～85 歲"},
		{ageGroup: "85_95", want: "85～95 歲"},
		{ageGroup: "95plus", want: "95 歲以上"},
		{ageGroup: "unknown", want: "未填年齡"},
	}

	for _, tt := range tests {
		t.Run(tt.ageGroup, func(t *testing.T) {
			if got := dashboardAgeGroupLabel(tt.ageGroup); got != tt.want {
				t.Fatalf("dashboardAgeGroupLabel(%q) = %q, want %q", tt.ageGroup, got, tt.want)
			}
		})
	}
}

func TestDashboardSexLabel(t *testing.T) {
	tests := []struct {
		sex  string
		want string
	}{
		{sex: "M", want: "男"},
		{sex: "F", want: "女"},
		{sex: "X", want: "其他"},
		{sex: "N", want: "未填"},
		{sex: "", want: "未填"},
	}

	for _, tt := range tests {
		t.Run(tt.sex, func(t *testing.T) {
			if got := dashboardSexLabel(tt.sex); got != tt.want {
				t.Fatalf("dashboardSexLabel(%q) = %q, want %q", tt.sex, got, tt.want)
			}
		})
	}
}
