package analytics

import (
	"context"
	"encore.dev/beta/errs"
	"testing"
)

func TestStatisticsFilters(t *testing.T) {
	for _, n := range []int{7, 30, 90} {
		d, g, e := statisticsFilter(&PlayerStatisticsParams{Days: n, GameCode: "number_sum"})
		if e != nil || d != n || g != "SUM" {
			t.Fatal(d, g, e)
		}
	}
	for _, p := range []*PlayerStatisticsParams{{Days: 8}, {GameCode: "malicious"}} {
		if _, _, e := statisticsFilter(p); e == nil {
			t.Fatal("invalid filter accepted")
		}
	}
	_, e := GetPlayerStatistics(context.Background(), nil)
	if typed, ok := e.(*errs.Error); !ok || typed.Code != errs.Unauthenticated {
		t.Fatal("missing auth accepted", e)
	}
}
func TestStatisticsCohortPrivacyAndTies(t *testing.T) {
	c := PlayerCohort{MinimumPlayers: 10, Score: 50, HasScore: true}
	summarizePlayerCohort(&c, []float64{0, 10, 20, 30, 40, 50, 60, 70, 80})
	if c.Status != "small_sample" || c.Players != 9 || len(c.Bins) != 5 || c.Percentile != 0 {
		t.Fatal("small cohort should show descriptive data only", c)
	}
	summarizePlayerCohort(&c, []float64{0, 10, 20, 30, 40, 60, 70, 80, 90, 100})
	if c.Median != 50 || c.Percentile != 50 || c.Players != 10 || c.Bins[4] != 3 {
		t.Fatal(c)
	}
	summarizePlayerCohort(&c, []float64{50, 50, 50, 50, 50, 50, 50, 50, 50, 50})
	if c.Percentile != 50 {
		t.Fatal("tie rank", c)
	}
}
